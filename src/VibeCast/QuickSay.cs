using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;
using Path = System.Windows.Shapes.Path;

namespace VibeCast;

/// <summary>
/// What one can say to the party without leaving what is on: an emoji, for everybody or for one of them, something to do to somebody, one of a few ready
/// messages, or a line of one's own. It comes up beside one's own character with the last reaction already chosen, so that two presses are enough, and
/// goes away by itself. A real keyboard writes straight into it.
/// </summary>
public sealed class QuickSay
{
    // Narrow, for in front of a film nothing of it may reach the subtitles in the middle.
    private const double Inner = 320, Pad = 12, Wide = Inner + 2 * Pad + 4, Line = 46, Tail = 14, EmojiHigh = 57, EmojiSize = 42, Large = 1.24;
    /// <summary>It overshoots a little when it comes, and needs room for that.</summary>
    private const double Room = 14;
    private const int StayMs = 6000, SentMs = 3000, ActMs = 700, AfterMs = 250, WriteMs = 60_000, DressMs = 30_000, MostText = 300;
    private const int Across = EmojiGroup.Across, ClothesAcross = 4, ClothesDown = 3, ClothesPage = ClothesAcross * ClothesDown;
    internal const string Target = "\U0001F3AF";
    private const string Bubble = "M4 5H20V16H11.5L7 20V16H4Z";
    private static readonly string[] Watching = ["Love this!", "Wait, what?", "Pause please", "Be right back", "I'm back", "Ready?"], Playing = ["Nice one!", "Oops!", "One sec", "Again?", "Good game", "Ready?"];

    /// <param name="Name">What it is, for the line at the top.</param>
    /// <param name="Emoji">It has an emoji, which comes to life when it is chosen.</param>
    /// <param name="On">Happens as soon as the choice comes to it.</param>
    private sealed record Spot(Border Ring, string Id, string Name, Action Do, string? Emoji = null, Action? On = null)
    {
        /// <summary>Its middle, from the left edge.</summary>
        public double X { get; set; }
        public ScaleTransform Size { get; } = new(1, 1);
        public RotateTransform Sway { get; } = new();
    }
    private enum View { Emojis, Say, Clothes }

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _last = new(), _lines = new(), _top, _all;
    private readonly Border _card, _write;
    private readonly TextBlock _typed = Ui.Label("", 21, maxWidth: Inner - 30);
    private readonly Path _tail = new() { Data = Geometry.Parse("M0 0H28L14 14Z"), Fill = Theming.Foot, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScaleTransform _grow = new(1, 1);
    private readonly Halo _halo = new();
    private readonly Glow _glow = new();
    private readonly Canvas _over = new() { IsHitTestVisible = false };
    private readonly Grid _body;
    private readonly DispatcherTimer _leave = new();

    // Its parts from top to bottom. Each is only made anew when something about it changes.
    private readonly TextBlock _title = Ui.Label("", 19, bold: true, maxWidth: 220), _whom = Ui.Label("", 19, Theming.Accent, true, 140);
    private readonly StackPanel _who = new(), _sent = new(), _grid = new(), _tabs = new(), _foot = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 18, Background = Brushes.Transparent };
    private readonly Dictionary<Panel, List<List<Spot>>> _made = [];
    private List<List<Spot>> _rows = [];
    private (int Row, int At) _at;
    private Spot? _on;
    private string _text = "";
    private static string? _before;

    private View _view;
    private static int _group;
    private int _page;
    private WearOn _place;
    private bool _only; // It was opened for the clothes, so there is nothing to go back to.
    /// <summary>Whom it is for. Null for everybody, as it is each time it opens.</summary>
    private string? _to;
    /// <summary>This is to be done, and only whom to is missing.</summary>
    private PokeKind? _asks;
    private int _whoFrom;
    /// <summary>Where the choice was before it went up to the people.</summary>
    private string? _was;

    private const string Sent = "last/", Do = "do/", Person = "who/", Tab = "tab/";
    /// <summary>What can be done, to somebody or alone, comes after the emojis.</summary>
    private static int Doing => EmojiGroup.All.Count;
    private int Rest => _view == View.Clothes ? DressMs : StayMs;
    /// <summary>What is up now has so many pages, through which left and right lead, and this one is seen.</summary>
    private int Pages => _view switch { View.Emojis => Doing + 1, View.Clothes => (Clothes(_place).Count + ClothesPage - 1) / ClothesPage, _ => 1 };
    private int Now => _view == View.Emojis ? _group : _page;
    /// <summary>The row in which the pages begin.</summary>
    private int First => _view == View.Clothes ? 1 : _made.GetValueOrDefault(_who, []).Count + _made.GetValueOrDefault(_sent, []).Count;

    private Point? _mouse;
    private Point _head;
    private bool _beside, _takes;
    private long _wrote;
    private long _closed = -AfterMs;

    public bool IsOpen { get; private set; }
    /// <summary>Buttons are meant for this, or were a moment ago, so a game leaves them alone. Asked from its own thread.</summary>
    internal bool Takes => Volatile.Read(ref _takes) || Environment.TickCount64 - Volatile.Read(ref _closed) < AfterMs;
    /// <summary>Somebody writes on a real keyboard, so Space is a space.</summary>
    internal bool Writing => IsOpen && _text.Length > 0;
    /// <summary>When it was last open.</summary>
    internal long Used => IsOpen ? Environment.TickCount64 : _closed;
    internal Window Window => _overlay;
    /// <summary>It is at the right edge, not at one's own character.</summary>
    internal bool Beside => _beside;

    private static readonly Brush Soft = Tint(0x12, 0xFF, 0xFF, 0xFF), Chosen = Tint(0x24, 0xFF, 0xFF, 0xFF);
    private static SolidColorBrush Tint(byte a, byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromArgb(a, r, g, b)); s.Freeze(); return s; }
    private static LinearGradientBrush Falling(Color from, Color to) { var b = new LinearGradientBrush(from, to, 90); b.Freeze(); return b; }

    internal QuickSay(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        _top = Ui.Stack(_title, _whom.Margin(8, 0, 0, 0));
        (_top.Orientation, _top.HorizontalAlignment, _top.Height) = (Orientation.Horizontal, HorizontalAlignment.Center, 28);
        foreach (var words in new[] { _title, _whom }) words.TextWrapping = TextWrapping.NoWrap;
        _write = new LookBorder { CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 8, 14, 10), MinHeight = Line, Child = _typed, Background = Soft };
        _body = new Grid { Width = Inner, Children = { new Grid { Children = { _glow }, Margin = new Thickness(-Pad), ClipToBounds = true }, _lines, _halo, _over } };
        _card = new LookBorder { Width = Wide, Background = Theming.Raised, BorderBrush = Theming.Edge, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(28), Padding = new Thickness(Pad), Child = _body };
        _all = Ui.Stack(_last, _card, _tail.Margin(0, -2, 0, 0));
        (_all.VerticalAlignment, _all.HorizontalAlignment, _all.RenderTransform) = (VerticalAlignment.Bottom, HorizontalAlignment.Left, _grow);
        _overlay = new OverlayWindow(window, new Grid { Children = { _all }, Margin = new Thickness(Room) });
        _card.MouseWheel += (_, e) => { e.Handled = true; Stay(Rest); Turn(Now + (e.Delta < 0 ? 1 : -1)); };
        _leave.Tick += (_, _) =>
        {
            if (_text.Length > 0 && Environment.TickCount64 - _wrote < WriteMs || _window.Voice.IsOpen || _card.IsMouseOver) { Stay(Rest); return; } // Somebody is at it.
            Close();
        };
        _body.LayoutUpdated += (_, _) => { if (IsOpen) Show(); };
        InHand.Changed += () => { if (!IsOpen) return; if (_view == View.Emojis) { Foot(); Gather(); Paint(); } else Words(); };
    }

    /// <param name="beside">At the right edge, beside the tab that was clicked, and not at one's own character.</param>
    /// <param name="to">For this person, and not for everybody.</param>
    internal void Open(bool beside = false, bool wardrobe = false, string? to = null)
    {
        if (IsOpen) { Close(); return; }
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        IsOpen = true;
        Volatile.Write(ref _takes, true);
        (_text, _mouse, _beside, _only, _view, _place) = ("", null, beside, wardrobe, wardrobe ? View.Clothes : View.Emojis, WearOn.Head);
        (_to, _asks, _was, _whoFrom) = (to is not null && _together.MayPoke(to) ? to : null, null, null, 0);
        if (_to is not null) _whoFrom = Math.Max(0, _together.Others.FindIndex(p => p.Id == _to) + 2 - Across);
        // It keeps its place while it is open, also when the buttons of a film come up.
        _head = _together.OwnHead ?? new(64, 1080 - 61);
        Calm(true);
        Toys.Ready();
        _halo.Hide();
        _glow.Hide();
        _on = null;
        Begin();
        Last();
        Paint();
        Reposition();
        Come();
        Stay(Rest);
        _window.PartyLog($"reactions open in {System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds:0} ms, {InHand.With}{(_window.InGame ? ", in a game" : "")}");
    }

    /// <summary>The controls of a film or video are not in the way meanwhile.</summary>
    private void Calm(bool on) { _window.Playback.Quiet = on; _window.Web.Quiet(on); }

    // ---- How it moves ----

    private static readonly DependencyProperty[] Both = [ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty];

    /// <summary>It grows out of one's own character, and everything in it pops up from top to bottom. It takes presses from the first moment.</summary>
    private void Come()
    {
        _all.RenderTransformOrigin = _beside ? new Point(1, 0.5) : new Point(_tail.Margin.Left / Wide, 1);
        foreach (var p in Both) _grow.BeginAnimation(p, new DoubleAnimation(0.7, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } });
        foreach (var (row, all) in _rows.Index()) foreach (var (i, s) in all.Index()) Pop(s, 0.2, 320, 10 + row * 26 + i * 16);
    }

    /// <summary>It springs to its size from another one.</summary>
    private void Pop(Spot s, double from, int ms, int after = 0)
    {
        foreach (var p in Both)
        {
            var a = new DoubleAnimation(from, SizeOf(s), TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(after), EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } };
            if (after > 0) { s.Size.BeginAnimation(p, null); s.Size.SetValue(p, from); } // Small until it is its turn.
            s.Size.BeginAnimation(p, a);
        }
    }
    private double SizeOf(Spot s) => s == _on && s.Emoji is not null ? Large : 1;

    /// <summary>What is chosen is larger than the others and moves, as long as it is.</summary>
    private void Wake(Spot s, bool on)
    {
        if (s.Emoji is null) return;
        foreach (var p in Both) s.Size.BeginAnimation(p, new DoubleAnimation(SizeOf(s), TimeSpan.FromMilliseconds(on ? 300 : 160)) { EasingFunction = on ? new BackEase { Amplitude = 1.1, EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseOut } });
        s.Sway.BeginAnimation(RotateTransform.AngleProperty, on
            ? new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(1900), RepeatBehavior = RepeatBehavior.Forever,
                KeyFrames = { Key(0, 0), Key(-9, 220), Key(8, 520), Key(-5, 800), Key(3, 1040), Key(0, 1260), Key(0, 1900) },
            }
            : new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));
        static EasingDoubleKeyFrame Key(double to, int at) => new(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at)), new SineEase { EasingMode = EasingMode.EaseInOut });
    }

    /// <summary>It was pressed: it jumps, and a ring in its colour goes out from it.</summary>
    private void Burst(Spot s)
    {
        if (s.Emoji is not { } emoji) return;
        Pop(s, 1.75, 380);
        if (Place(s) is not { } at) return;
        const double size = 74;
        var (grow, ring) = (new ScaleTransform(0.5, 0.5), new Ellipse { Width = size, Height = size, Stroke = new SolidColorBrush(Emoji.Tone(emoji)), StrokeThickness = 5, RenderTransformOrigin = new Point(0.5, 0.5) });
        ring.RenderTransform = grow;
        Canvas.SetLeft(ring, at.X + at.Width / 2 - size / 2);
        Canvas.SetTop(ring, at.Y + at.Height / 2 - size / 2);
        _over.Children.Add(ring);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var p in Both) grow.BeginAnimation(p, new DoubleAnimation(1.5, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
        ring.BeginAnimation(Shape.StrokeThicknessProperty, new DoubleAnimation(0.5, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
        var fade = new DoubleAnimation(0.9, 0, TimeSpan.FromMilliseconds(420));
        fade.Completed += (_, _) => _over.Children.Remove(ring);
        ring.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // ---- What it shows ----

    /// <summary>Fills it with what is on now, at what is chosen already.</summary>
    private void Begin()
    {
        if (_view == View.Clothes)
        {
            var worn = "wear/" + VibeCast.Core.Wardrobe.On(_together.Clothed, _place)?.Id;
            _page = Math.Max(0, Clothes(_place).FindIndex(g => "wear/" + g?.Id == worn)) / ClothesPage;
            Fill();
            Find(worn);
            return;
        }
        if (_to is not null) _group = Doing;
        var fire = _before == Reaction.Gun && _to is null;
        if (fire) _group = Doing;
        Fill();
        Find(_to is not null ? Do + Pokes.All[0].Id : fire ? Reaction.Gun : _made[_sent] is [[var first, ..], ..] ? first.Id : _rows[First][0].Id);
    }

    /// <summary>The choice goes there. True when that is there.</summary>
    private bool Find(string? id)
    {
        var row = _rows.FindIndex(r => r.Any(s => s.Id == id));
        if (row < 0) { _at = (Math.Min(_at.Row, _rows.Count - 1), 0); return false; }
        _at = (row, _rows[row].FindIndex(s => s.Id == id));
        return true;
    }

    private void Fill()
    {
        foreach (var p in new Panel[] { _who, _sent, _grid, _tabs, _foot }) { p.Children.Clear(); _made[p] = []; }
        _lines.Children.Clear();
        _grid.MinHeight = _view == View.Emojis ? EmojiGroup.Down * EmojiHigh : 0;
        foreach (var e in new UIElement[] { _top, _tabs, _who, _sent, _grid, _dots, _foot })
        {
            if (e == _tabs && _view == View.Emojis || e == _dots && _view != View.Clothes) continue;
            _lines.Children.Add(e);
            if (e == _grid && _view == View.Emojis) _lines.Children.Add(_tabs);
        }
        switch (_view)
        {
            case View.Emojis: Who(); Lately(); Group(); Tabs(); Foot(); break;
            case View.Clothes: Dresses(); break;
            default: Messages(); break;
        }
        Gather();
    }

    /// <summary>The spots of all parts, from top to bottom.</summary>
    private void Gather() => _rows = [.. (_view == View.Clothes ? new Panel[] { _tabs, _grid, _foot } : [_who, _sent, _grid, _tabs, _foot]).SelectMany(p => _made[p])];

    /// <summary>Everybody, or one of them. Without anybody to choose it isn't there.</summary>
    private void Who()
    {
        Clear(_who);
        var others = _together.Others;
        if (others.Count == 0) return;
        if (_to is not null && others.All(p => p.Id != _to)) _to = null;
        const double size = 40;
        _whoFrom = Math.Clamp(_whoFrom, 0, Math.Max(0, others.Count + 1 - Across));
        List<Person?> all = [null, .. others];
        Row(_who, all.Skip(_whoFrom).Take(Across).Select(p =>
        {
            FrameworkElement face = p is null
                ? new LookBorder { Width = size, Height = size, CornerRadius = new CornerRadius(size), Background = Chosen, Child = MenuIcons.Draw(MenuIcons.People, 24, Ui.Text, 2) }
                : Faces.Icon(Avatar.IdOf(p.Avatar, p.Face), p.Colour, size);
            if (face is Border { Child: FrameworkElement sign } && p is null) (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            var here = p?.Id == _to;
            var round = new LookBorder { Width = size + 8, Height = size + 8, CornerRadius = new CornerRadius(size), BorderThickness = new Thickness(3), BorderBrush = here ? Theming.Accent : Brushes.Transparent, Child = face, Opacity = here || _to is null ? 1 : 0.55 };
            return Make(Person + p?.Id, p?.Name ?? "Everyone", round, Inner / Across, size + 14, () => For(p?.Id), 24);
        }), 0);
    }

    /// <summary>More people than fit are beside those that are seen.</summary>
    private bool Shift(int by)
    {
        var from = Math.Clamp(_whoFrom + by, 0, Math.Max(0, _together.Others.Count + 1 - Across));
        if (from == _whoFrom) return false;
        _whoFrom = from;
        Who();
        Gather();
        Slide(_made[_who], by);
        return true;
    }

    /// <summary>What was sent last, apart from the others.</summary>
    private void Lately()
    {
        Clear(_sent);
        if (_together.LastSent.Take(Across).ToList() is not { Count: > 0 } last) return;
        _sent.Children.Add(Ui.Label("Recent", 15, Theming.Dim).Margin(8, 2, 0, 1));
        var line = new LookBorder { Background = Soft, CornerRadius = new CornerRadius(20), Child = new StackPanel(), Margin = new Thickness(0, 0, 0, 6) };
        _sent.Children.Add(line);
        Row((Panel)line.Child, last.Select(e => One(Sent + e, _together.TitleOf(e), e, () => React(e), EmojiHigh - 3)), 0, _sent);
    }

    /// <summary>The page of emojis that is seen, or what can be done.</summary>
    private void Group()
    {
        Clear(_grid);
        List<Spot> all = _group < Doing ? [.. EmojiGroup.All[_group].Emojis.Select(e => One(e, EmojiGroup.NameOf(e), e, () => React(e)))] :
        [
            One(Reaction.Gun, "Fire", Reaction.Gun, () => React(Reaction.Gun)), One("aim", "Aim and fire", Shot.Aiming, _together.TakeAim), One("laser", "Laser pointer", "laser", _together.TakeLaser),
            .. _together.Others.Count == 0 ? [] : Pokes.All.Select(k => One(Do + k.Id, k.Name, k.Id, () => Touch(k))),
        ];
        foreach (var some in all.Chunk(Across)) Row(_grid, some, 0);
    }

    private void Tabs()
    {
        Clear(_tabs);
        IEnumerable<(string Name, string Sign)> all = [.. EmojiGroup.All.Select(g => (g.Name, g.Sign)), ("Actions", Pokes.Slap)];
        Row(_tabs, all.Select((g, i) =>
        {
            var on = i == _group;
            var sign = Emoji.Draw(g.Sign, 26);
            (sign.HorizontalAlignment, sign.VerticalAlignment, sign.Opacity) = (HorizontalAlignment.Center, VerticalAlignment.Center, on ? 1 : 0.45);
            var bar = new LookBorder { Width = 22, Height = 3, CornerRadius = new CornerRadius(2), Background = on ? Theming.Accent : Brushes.Transparent, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
            return Make(Tab + g.Name, g.Name, new Grid { Children = { sign, bar } }, Inner / (Doing + 1), 42, () => Turn(i), 16) with { On = () => Turn(i) };
        }), 4);
    }

    private void Foot()
    {
        Clear(_foot);
        Border Button(string icon, FrameworkElement? key)
        {
            var line = Ui.Stack(MenuIcons.Draw(icon, 25, Ui.Text, 2.1));
            if (key is not null) line.Children.Add(key.Margin(9, 0, 0, 0));
            foreach (FrameworkElement e in line.Children) e.VerticalAlignment = VerticalAlignment.Center;
            (line.Orientation, line.HorizontalAlignment, line.VerticalAlignment) = (Orientation.Horizontal, HorizontalAlignment.Center, VerticalAlignment.Center);
            return new LookBorder { Background = Soft, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = line };
        }
        // The gun to aim with is on every page, for among the actions few would look for it. The last one has a button's name beside its icon.
        const double last = 98, wide = (Inner - last) / 3;
        var aim = new LookBorder { Background = Soft, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = AimSign(38) };
        Row(_foot,
        [
            Make("gun", "Aim and fire", aim, wide, Line, _together.TakeAim, 18), Make("say", "Send a message", Button(Bubble, null), wide, Line, () => Go(View.Say), 18), Make("clothes", "Hats and outfits", Button(MenuIcons.Hat, null), wide, Line, () => Wardrobe(), 18),
            Make("party", "Party", Button(MenuIcons.People, Shortcut()), last, Line, _together.OpenPanel, 18),
        ], 6);
    }

    /// <summary>The gun in a crosshair, so that it isn't taken for the one that only fires into the air.</summary>
    internal static FrameworkElement AimSign(double size)
    {
        var gun = Emoji.Draw(Reaction.Gun, size * 0.8, 3);
        var cross = MenuIcons.Draw("M12 4.5A7.5 7.5 0 1 0 12 19.500A7.5 7.5 0 1 0 12 4.500M12 1V6M12 18V23M1 12H6M18 12H23", size, Ui.Text, 1.6);
        foreach (var e in new FrameworkElement[] { gun, cross }) (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Grid { Width = size, Height = size, Children = { cross, gun }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>The button that leads to the party menu from anywhere in here.</summary>
    private static FrameworkElement? Shortcut() => InHand.With switch
    {
        Hand.Controller => PadGlyph.Draw(InHand.Pad, 26, PadButton.View), Hand.Remote => Ui.Label(InHand.Holds ? "Input" : "Menu", 16, Theming.Dim, true), _ => null,
    };

    /// <summary>The ready messages, and a line of one's own.</summary>
    private void Messages()
    {
        foreach (var some in (_window.InGame ? Playing : Watching).Chunk(2)) Row(_grid, some.Select(t => Make("say/" + t, "", Plain(t), Inner / 2, Line + 4, () => Say(t), 18)), 0);
        if (_write.Parent is Border was) was.Child = null;
        _write.Margin = new Thickness(3);
        Row(_foot, [Make("write", "", _write, Inner, double.NaN, Write, 18)], 0);
        Words();
    }

    private static Border Plain(string text, Brush? colour = null)
    {
        var words = Ui.Label(text, 19, colour);
        (words.HorizontalAlignment, words.VerticalAlignment, words.TextWrapping) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.NoWrap);
        return new LookBorder { Background = Soft, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = words };
    }

    /// <summary>Something else comes up in its place.</summary>
    private void Go(View to)
    {
        (_view, _asks, _on, _page) = (to, null, null, 0);
        _halo.Hide();
        _glow.Hide();
        Begin();
        Paint();
        foreach (var (row, all) in _rows.Index()) foreach (var s in all) Pop(s, 0.85, 240, 1 + row * 18);
        Stay(Rest);
    }

    /// <summary>Hats and outfits instead of the emojis.</summary>
    internal void Wardrobe(WearOn on = WearOn.Head)
    {
        if (!IsOpen) return;
        (_place, _text) = (on, "");
        Go(View.Clothes);
    }

    /// <summary>All there is for one place, and first of all nothing.</summary>
    private static List<Garment?> Clothes(WearOn on) => [null, .. VibeCast.Core.Wardrobe.For(on)];

    private void Dresses()
    {
        foreach (var p in new[] { _tabs, _grid, _foot }) Clear(p);
        Row(_tabs, new[] { (WearOn.Head, "Hats"), (WearOn.Body, "Outfits"), (WearOn.Face, "Face") }.Select(t =>
            Make(Tab + t.Item1, t.Item2, Plain(t.Item2, t.Item1 == _place ? Theming.Accent : null), Inner / 3, Line, () => { if (_place != t.Item1) Wardrobe(t.Item1); _at = (0, (int)t.Item1); Paint(); }, 18)), 0);
        var (look, colour) = (_together.Clothed ?? "", _together.Who(_together.Me)?.Colour ?? 0);
        var who = Avatar.IdOf(look, _together.Who(_together.Me)?.Face ?? "");
        var worn = VibeCast.Core.Wardrobe.On(look, _place)?.Id;
        const double cell = Inner / ClothesAcross;
        foreach (var some in Clothes(_place).Skip(_page * ClothesPage).Take(ClothesPage).Chunk(ClothesAcross))
            Row(_grid, some.Select(g => Make("wear/" + g?.Id, g?.Name ?? "Nothing", WardrobeTile.Of(who, colour, g, cell - 10, worn == g?.Id), cell, cell, () => { _together.Wear(VibeCast.Core.Wardrobe.With(_together.Clothed ?? who, _place, g?.Id)); Again(); }, 20)), 2);
        Dots();
        Row(_foot, [Make("surprise", "", Plain("Surprise me"), Inner / 2, Line, () => { _together.Wear(VibeCast.Core.Wardrobe.Surprise(_together.Clothed ?? who, Random.Shared)); Again(); }, 18),
            Make("bare", "", Plain("Remove all"), Inner / 2, Line, () => { _together.Wear(who); Again(); }, 18)], 0);
    }

    /// <summary>The mark goes to what it wears now, and everything else stays.</summary>
    private void Again()
    {
        if (_view != View.Clothes) return;
        var worn = VibeCast.Core.Wardrobe.On(_together.Clothed, _place)?.Id;
        foreach (var s in _made[_grid].SelectMany(r => r)) if (s.Ring.Child is Border tile) WardrobeTile.Mark(tile, s.Id == "wear/" + worn);
    }

    private void Dots()
    {
        _dots.Children.Clear();
        for (var i = 0; i < Pages; i++)
        {
            var page = i;
            var dot = new LookBorder { Background = Brushes.Transparent, Padding = new Thickness(5, 5, 5, 5), Cursor = Cursors.Hand, Child = new Ellipse { Width = 8, Height = 8, Fill = i == _page ? Ui.Text : Theming.PanelHigh } };
            dot.MouseLeftButtonUp += (_, e) => { e.Handled = true; Stay(Rest); Turn(page); };
            _dots.Children.Add(dot);
        }
    }

    private void Clear(Panel part) { part.Children.Clear(); _made[part] = []; }

    private void Row(Panel into, IEnumerable<Spot> spots, double above, Panel? part = null)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, above, 0, 0) };
        List<Spot> all = [.. spots];
        var x = 0.0;
        foreach (var s in all) { line.Children.Add(s.Ring); s.X = x + s.Ring.Width / 2; x += s.Ring.Width; }
        _made[part ?? into].Add(all);
        into.Children.Add(line);
    }

    private Spot One(string id, string name, string emoji, Action act, double high = EmojiHigh)
    {
        var face = _together.Picture(emoji, EmojiSize);
        (face.HorizontalAlignment, face.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return Make(id, name, face, Inner / Across, high, act, 20, _together.SignOf(emoji));
    }

    private Spot Make(string id, string name, FrameworkElement what, double wide, double high, Action act, double round, string? emoji = null)
    {
        var ring = new LookBorder { Child = what, Width = wide, Height = high, CornerRadius = new CornerRadius(round), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var spot = new Spot(ring, id, name, act, emoji);
        (what.RenderTransformOrigin, what.RenderTransform) = (new Point(0.5, 0.5), new TransformGroup { Children = { spot.Sway, spot.Size } });
        // A copy with something else about it is another one, so it is looked up by its place on the screen.
        ring.MouseMove += (_, e) =>
        {
            // Something that comes up under a mouse that nobody moves is not pointed at.
            var at = e.GetPosition(_overlay);
            var moved = _mouse is { } was && was != at;
            _mouse = at;
            if (moved && !Pointer.Hidden && !id.StartsWith(Tab)) To(ring);
        };
        ring.MouseLeftButtonUp += (_, e) => { e.Handled = true; To(ring); if (_rows.SelectMany(r => r).FirstOrDefault(s => s.Ring == ring) is { } s) Press(s); };
        return spot;
    }

    /// <summary>What the party wrote in the last minutes, for whoever has missed it. Nothing older.</summary>
    internal void Last()
    {
        if (!IsOpen) return;
        _last.Children.Clear();
        foreach (var m in _together.Recent)
        {
            var words = Emoji.Words(m.Text, 20, maxWidth: Wide - 40);
            (words.MaxHeight, words.TextTrimming) = (56, TextTrimming.CharacterEllipsis);
            var tone = new SolidColorBrush(Faces.Tone(_together.Who(m.From)?.Colour ?? 0));
            var bubble = new LookBorder { Background = Theming.Foot, BorderBrush = Theming.Edge, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 5, 16, 8), Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = Wide, Cursor = Cursors.Hand, Child = Ui.Stack(Ui.Label(_together.Name(m.From), 16, tone, true), words) };
            bubble.MouseLeftButtonUp += (_, e) => { e.Handled = true; Write(); };
            _last.Children.Add(bubble);
        }
    }

    private void Words()
    {
        if (_text.Length > 0) WordPad.Write(_typed, _text, "");
        else { _typed.Inlines.Clear(); _typed.Foreground = Theming.Dim; _typed.Text = InHand.With is Hand.Keyboard or Hand.Mouse ? "Type a message" : "Write a message"; }
    }

    // ---- What it does ----

    private void Stay(int ms) { _leave.Stop(); _leave.Interval = TimeSpan.FromMilliseconds(ms); _leave.Start(); }

    private void Press(Spot s) { Stay(Rest); s.Do(); }

    /// <param name="e">An emoji, or a word of the list of what was sent last.</param>
    private void React(string e)
    {
        _before = e;
        if (_on is { } spot) Burst(spot);
        Stay(EmojiAct.All.ContainsKey(e) && _to is null ? ActMs : SentMs); // For as many as somebody likes, but it is not in the way for long. A character that acts something out is right behind it.
        _together.Use(e, _to);
    }

    /// <summary>Does it to whoever is chosen, or asks whom to.</summary>
    private void Touch(PokeKind kind)
    {
        var others = _together.Others;
        if ((_to ?? (others.Count == 1 ? others[0].Id : null)) is not { } to)
        {
            if (others.Count == 0) return;
            (_asks, _whoFrom) = (kind, 0);
            Who();
            Gather();
            _at = (0, 1);
            Sounds.Play(Cue.Move);
            Paint();
            return;
        }
        if (_on is { } spot) Burst(spot);
        Stay(SentMs);
        _together.Poke(kind, to);
    }

    /// <summary>From now on it is for them, and the choice goes back to where it was.</summary>
    private void For(string? who)
    {
        (_to, var kind, _asks) = (who, _asks, null);
        Who();
        Gather();
        if (!Find(kind is not null ? Do + kind.Id : _was)) _at = (1, 0);
        Paint();
        if (who is not null && _made[_who].SelectMany(r => r).FirstOrDefault(s => s.Id == Person + who) is { } face) Pop(face, 1.35, 340);
        if (kind is not null && who is not null) Touch(kind);
    }

    private void Say(string text) { Close(); _together.Say(text); }

    /// <summary>Sends what was written here, or brings up the messages with keys to write on.</summary>
    private void Write()
    {
        if (_text.Trim() is { Length: > 0 } text) { Say(text); return; }
        _together.Write(null);
        Close(); // Only now, so that the keyboard doesn't go to a page in between.
    }

    /// <summary>What somebody spoke is sent at once, after what was already written here.</summary>
    internal void Dictate(string text)
    {
        text = $"{_text.Trim()} {text}".Trim();
        Say(text.Length > MostText ? text[..MostText] : text);
    }

    /// <summary>A real keyboard. The numbers are the emojis until something is written.</summary>
    internal void OnText(string text)
    {
        if (_view == View.Clothes) return;
        if (_view == View.Emojis && text is [>= '0' and <= '9'])
        {
            var id = text switch { "9" => Reaction.Gun, "0" => "aim", _ => Reaction.First[text[0] - '1'] };
            _asks = null;
            Turn(EmojiGroup.All.ToList().FindIndex(g => g.Emojis.Contains(id)) is >= 0 and var g ? g : Doing);
            Find(id);
            Paint();
            Press(_rows[_at.Row][_at.At]);
            return;
        }
        if (_text.Length + text.Length > MostText || text == " " && (_text.Length == 0 || _text.EndsWith(' '))) return;
        _text += text;
        _wrote = Environment.TickCount64;
        if (_view != View.Say) Go(View.Say);
        Words();
        _at = (_rows.Count - 1, 0);
        Paint();
        Stay(StayMs);
    }

    /// <summary>Takes every press while it is open, so that nothing under it pauses or moves.</summary>
    internal void OnNav(Nav key)
    {
        Stay(Rest);
        switch (key)
        {
            case Nav.Select: Press(_rows[_at.Row][_at.At]); return;
            case Nav.Back when _text.Length > 0: _text = _text[..^(_text.Length > 1 && char.IsLowSurrogate(_text[^1]) ? 2 : 1)]; Words(); return;
            case Nav.Back when _asks is { } kind: _asks = null; Find(Do + kind.Id); Paint(); return;
            case Nav.Back when _view != View.Emojis && !_only:
                var from = _view;
                Go(View.Emojis);
                Find(from == View.Say ? "say" : "clothes");
                Paint();
                return;
            case Nav.Back or Nav.Menu or Nav.Escape: Close(); return;
            case Nav.Up or Nav.Down:
                var to = _at.Row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to >= _rows.Count) return;
                var x = _rows[_at.Row][_at.At].X;
                // To what is right above or below, but to the group that is seen and not to another one.
                _at = (to, _view == View.Emojis && _rows[to][0].Id.StartsWith(Tab) ? _group : _rows[to].Index().MinBy(s => Math.Abs(s.Item.X - x)).Index);
                break;
            case Nav.Left or Nav.Right:
                var by = key == Nav.Left ? -1 : 1;
                var at = _at.At + by;
                if (at < 0 || at >= _rows[_at.Row].Count)
                {
                    // Beside the faces are more people, and beside the emojis more of them.
                    if (_rows[_at.Row][0].Id.StartsWith(Person)) { if (!Shift(by)) return; }
                    else if (_at.Row >= First && _at.Row < First + _made[_grid].Count && Now + by >= 0 && Now + by < Pages) { Turn(Now + by, by < 0 ? int.MaxValue : 0); Sounds.Play(Cue.Move); return; }
                    else return;
                    break;
                }
                _at.At = at;
                break;
            default: return;
        }
        Sounds.Play(Cue.Move);
        Paint();
    }

    /// <summary>Other emojis, which come in from their side.</summary>
    /// <param name="at">Where in the line the choice goes, or less than 0 to leave it where it is.</param>
    private void Turn(int page, int at = -1)
    {
        if (page == Now || page < 0 || page >= Pages) return;
        var (by, row, there) = (page > Now ? 1 : -1, _at.Row - First, _rows[_at.Row][_at.At].Id);
        if (_view == View.Emojis) { _group = page; Group(); Tabs(); } else { _page = page; Dresses(); }
        Gather();
        if (at >= 0) { row = Math.Clamp(row, 0, _made[_grid].Count - 1); _at = (First + row, Math.Min(at, _rows[First + row].Count - 1)); }
        else if (!Find(there)) _at = (_at.Row, Math.Min(_at.At, _rows[_at.Row].Count - 1));
        Slide(_made[_grid], by);
        Paint();
    }

    /// <summary>The nearest come first.</summary>
    private static void Slide(List<List<Spot>> rows, int by)
    {
        foreach (var r in rows) foreach (var (i, s) in r.Index())
        {
            var far = by > 0 ? i : r.Count - 1 - i;
            var move = new TranslateTransform();
            s.Ring.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(by * (34 + far * 16), 0, TimeSpan.FromMilliseconds(210 + far * 24)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            s.Ring.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(150 + far * 20)));
        }
    }

    private void To(Border ring)
    {
        var row = _rows.FindIndex(r => r.Any(s => s.Ring == ring));
        if (row < 0 || (row, _rows[row].FindIndex(s => s.Ring == ring)) is var at && at == _at) return;
        _at = at;
        Paint();
    }

    private void Paint()
    {
        var on = _rows[_at.Row][_at.At];
        var was = _on;
        if (!on.Id.StartsWith(Person)) (_was, _asks) = (on.Id, null);
        if (on.On is { } act && _view == View.Emojis) { _on = on; var id = on.Id; act(); Find(id); on = _rows[_at.Row][_at.At]; }
        _on = on;
        if (was != on)
        {
            if (was is not null) { was.Ring.Background = Brushes.Transparent; Wake(was, false); }
            Wake(on, true);
        }
        on.Ring.Background = on.Emoji is null ? Chosen : Brushes.Transparent;
        _glow.Tone(on.Emoji is { } e ? Emoji.Tone(e) : null);
        // What it is, and for whom.
        var person = on.Id.StartsWith(Person);
        _title.Text = _view == View.Say ? "Message to everyone" : _asks is { } kind ? kind.Name : person ? on.Id.Length > Person.Length ? "Only for" : "For" : on.Name;
        _whom.Text = _view != View.Emojis ? "" : person ? on.Name : on.Emoji is not null && on.Id is not (Reaction.Gun or "aim" or "laser") ? _together.PersonOf(on.Id.StartsWith(Sent) ? on.Id[Sent.Length..] : "", _to) : "";
        _whom.Visibility = _whom.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Show();
    }

    /// <summary>Where something is in the card, once that has its place.</summary>
    private Rect? Place(Spot s)
    {
        if (!s.Ring.IsArrangeValid || s.Ring.ActualHeight <= 0 || !s.Ring.IsDescendantOf(_body)) return null;
        var at = new Vector();
        for (Visual? v = s.Ring; v is not null && v != _body; v = VisualTreeHelper.GetParent(v) as Visual) at += VisualTreeHelper.GetOffset(v);
        return new(new Point(at.X, at.Y), s.Ring.RenderSize);
    }

    /// <summary>The frame and the light go to what is chosen.</summary>
    private void Show()
    {
        if (_on is not { } on || Place(on) is not { } at) return;
        _halo.To(at, on.Ring.CornerRadius.TopLeft);
        _glow.To(new(Pad + at.X + at.Width / 2, Pad + at.Y + at.Height / 2));
    }

    // ---- Where it is ----

    public void Reposition()
    {
        if (!IsOpen) return;
        const double high = 860;
        var (s, view) = (_window.UiScale, _window.Frame);
        double x, bottom;
        var wide = view.Width / s; // Less than 1920 where the screen is not as wide as 16:9.
        if (_beside) (x, bottom) = (Math.Max(Room, wide - Wide - 90), 830);
        else
        {
            // Above one's own head, or beside it where there is no room above.
            (x, bottom) = (Math.Clamp(_head.X - 50, Room, Math.Max(Room, wide - Wide - Room)), _head.Y - 45);
            if (bottom < 640) (x, bottom) = (_head.X > wide / 2 ? _head.X - Wide - 70 : _head.X + 70, Math.Max(640, _head.Y + 200));
        }
        var above = !_beside && bottom == _head.Y - 45;
        _tail.Visibility = above ? Visibility.Visible : Visibility.Collapsed;
        _tail.Margin = new Thickness(Math.Clamp(_head.X - x - Tail, 24, Wide - 60), -2, 0, 0);
        _overlay.ShowAt(_window.PointAt(view.Left + (x - Room) * s, view.Bottom - (1080 - bottom + high + Room) * s), (Wide + 2 * Room) * s, (high + 2 * Room) * s, s);
        _overlay.Raise();
    }

    public event Action? Closed;
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Volatile.Write(ref _closed, Environment.TickCount64);
        Volatile.Write(ref _takes, false);
        _leave.Stop();
        Calm(false);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) _grow.BeginAnimation(p, new DoubleAnimation(0.85, TimeSpan.FromMilliseconds(130)));
        _overlay.Vanish(130);
        _window.PartyLog("reactions closed");
        Closed?.Invoke();
    }

    internal string Describe() => $"quick={IsOpen}{(IsOpen ? $" on={_rows[_at.Row][_at.At].Id} for={_to} asks={_asks?.Id} typed={_text} last={_last.Children.Count}" : "")}";
}

/// <summary>A soft light behind the emoji that is chosen, in its colour. It glides along.</summary>
internal sealed class Glow : FrameworkElement
{
    private const double Size = 128;
    private readonly GradientStop _middle = new(Colors.Transparent, 0), _rim = new(Colors.Transparent, 1);
    private readonly TranslateTransform _place = new();
    private Point? _at;
    private bool _on;

    public Glow() => (IsHitTestVisible, RenderTransform, Opacity) = (false, _place, 0);

    protected override void OnRender(DrawingContext dc) => dc.DrawEllipse(new RadialGradientBrush { GradientStops = { _middle, _rim } }, null, default, Size / 2, Size / 2);

    public void Hide() { _at = null; _on = false; BeginAnimation(OpacityProperty, null); Opacity = 0; }

    public void Tone(Color? tone)
    {
        if (tone is { } c)
        {
            _middle.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0x8C, c.R, c.G, c.B), TimeSpan.FromMilliseconds(200)));
            _rim.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0, c.R, c.G, c.B), TimeSpan.FromMilliseconds(200)));
        }
        if (_on == tone is not null) return;
        _on = !_on;
        Ui.Animate(this, OpacityProperty, _on ? 1 : 0, 180);
    }

    public void To(Point at)
    {
        if (at == _at) return;
        foreach (var (p, to, from) in new[] { (TranslateTransform.XProperty, at.X, _at?.X), (TranslateTransform.YProperty, at.Y, _at?.Y) }) Ui.Animate(_place, p, to, from is null ? 0 : 200);
        _at = at;
    }
}
