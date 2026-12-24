using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What one can say to the party without leaving what is on: an emoji, one of a few ready messages, or a line of one's own. It comes up beside one's
/// own character with the last reaction already chosen, so that two presses are enough, and goes away by itself. A real keyboard writes straight into it.
/// </summary>
public sealed class QuickSay
{
    // Narrow, for in front of a film nothing of it may reach the subtitles in the middle.
    private const double Inner = 312, Pad = 12, Wide = Inner + 2 * Pad + 4, Cell = Inner / Across, Line = 46, Tail = 14;
    /// <summary>It overshoots a little when it comes, and needs room for that.</summary>
    private const double Room = 14;
    private const int Across = 4, Down = 3, StayMs = 6000, SentMs = 3000, ActMs = 700, AfterMs = 250, WriteMs = 60_000, MostText = 300;
    /// <summary>So many emojis are seen at once. The panel shows the same.</summary>
    internal const int Page = Across * Down;
    internal const string Target = "\U0001F3AF";
    private static readonly string[] Watching = ["Love this!", "Wait, what?", "Pause please", "Be right back", "I'm back", "Ready?"], Playing = ["Nice one!", "Oops!", "One sec", "Again?", "Good game", "Ready?"];

    private sealed record Spot(Border Ring, string Id, Action Do);

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _last = new(), _lines = new();
    private readonly Border _card, _write;
    private readonly TextBlock _typed = Ui.Label("", 21, maxWidth: Inner - 30);
    private readonly System.Windows.Shapes.Path _tail = new() { Data = Geometry.Parse("M0 0H28L14 14Z"), Fill = Ui.Background, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _all;
    private readonly ScaleTransform _grow = new(1, 1);
    private readonly Halo _halo = new();
    private readonly Grid _body;
    private readonly DispatcherTimer _leave = new();
    private List<List<Spot>> _rows = [];
    private (int Row, int At) _at;
    private string _text = "";
    private static string? _before;
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 18, Background = Brushes.Transparent };
    private int _page;
    private int Pages => ((_dress is { } on ? Clothes(on).Count : _emojis.Count) + Page - 1) / Page;
    /// <summary>The hats, outfits or things for the face are up instead of the emojis.</summary>
    private WearOn? _dress;
    private bool _only; // It was opened for them, so there is nothing to go back to.
    private const int DressMs = 30_000; // Looking through them takes longer.
    /// <summary>What was sent last has a line of its own above the pages, so many at most.</summary>
    private const int MostLast = 6;
    private const string Sent = "last/";
    private List<string> LastSent => [.. _together.LastSent.Take(MostLast)];
    /// <summary>The row in which the pages begin. Above it is the way to the party menu with what was sent last, or what to put on.</summary>
    private int First => _dress is null && _together.LastSent.Count > 0 ? 2 : 1;
    private int Rest => _dress is null ? StayMs : DressMs;
    private readonly TextBlock _called = Ui.Label("", 19, bold: true, maxWidth: Inner);
    private static IReadOnlyList<string> _emojis => Reaction.All;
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

    internal QuickSay(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        _write = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 8, 14, 10), MinHeight = Line, Child = _typed, Background = Ui.Panel };
        _body = new Grid { Width = Inner, Children = { _lines, _halo } };
        _card = new Border { Width = Wide, Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(26), Padding = new Thickness(Pad), Child = _body };
        _all = Ui.Stack(_last, _card, _tail.Margin(0, -2, 0, 0));
        (_all.VerticalAlignment, _all.HorizontalAlignment, _all.RenderTransform) = (VerticalAlignment.Bottom, HorizontalAlignment.Left, _grow);
        _overlay = new OverlayWindow(window, new Grid { Children = { _all }, Margin = new Thickness(Room) });
        _card.MouseWheel += (_, e) => { e.Handled = true; Stay(Rest); Turn(_page + (e.Delta < 0 ? 1 : -1)); };
        _leave.Tick += (_, _) =>
        {
            if (_text.Length > 0 && Environment.TickCount64 - _wrote < WriteMs || _window.Voice.IsOpen || _card.IsMouseOver) { Stay(Rest); return; } // Somebody is at it.
            Close();
        };
        _body.LayoutUpdated += (_, _) => { if (IsOpen) Show(); };
        InHand.Changed += () => { if (!IsOpen) return; if (_dress is null) { Fill(); Paint(); } else Words(); };
    }

    /// <param name="beside">At the right edge, beside the tab that was clicked, and not at one's own character.</param>
    internal void Open(bool beside = false, bool wardrobe = false)
    {
        if (IsOpen) { Close(); return; }
        IsOpen = true;
        Volatile.Write(ref _takes, true);
        (_text, _mouse, _beside, _only, _dress) = ("", null, beside, wardrobe, wardrobe ? WearOn.Head : null);
        // It keeps its place while it is open, also when the buttons of a film come up.
        _head = _together.OwnHead ?? new(64, 1080 - 61);
        Calm(true);
        Toys.Ready();
        _halo.Hide();
        Begin();
        Last();
        Paint();
        Reposition();
        Come();
        Stay(Rest);
        _window.PartyLog($"reactions open, {InHand.With}{(_window.InGame ? ", in a game" : "")}");
    }

    /// <summary>The controls of a film or video are not in the way meanwhile.</summary>
    private void Calm(bool on) { _window.Playback.Quiet = on; _window.Web.Quiet(on); }

    /// <summary>It grows out of one's own character, and the emojis pop up one just after the other.</summary>
    private void Come()
    {
        _all.RenderTransformOrigin = _beside ? new Point(1, 0.5) : new Point(_tail.Margin.Left / Wide, 1);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            _grow.BeginAnimation(p, new DoubleAnimation(0.7, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut } });
        foreach (var (i, s) in _rows.Skip(1).Take(First - 1 + Down).SelectMany(r => r).Index()) Hop(s.Ring.Child, 0.2, 300, 30 + i * 22);
    }

    private static void Hop(UIElement e, double from, int ms, int after = 0)
    {
        var size = new ScaleTransform(from, from);
        (e.RenderTransformOrigin, e.RenderTransform) = (new Point(0.5, 0.5), size);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            size.BeginAnimation(p, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(after), EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Fills it with what is on now, at what is chosen already.</summary>
    private void Begin()
    {
        var chosen = _dress is { } on ? "wear/" + VibeCast.Core.Wardrobe.On(_together.Clothed, on)?.Id : LastSent.Contains(_before ?? "") ? Sent + _before : _before;
        _page = Math.Max(0, _dress is { } at ? Clothes(at).FindIndex(g => "wear/" + g?.Id == chosen) : _emojis.ToList().IndexOf(_before ?? "")) / Page;
        Fill();
        var row = _rows.FindIndex(r => r.Any(s => s.Id == chosen));
        _at = row < 0 ? (1, 0) : (row, _rows[row].FindIndex(s => s.Id == chosen));
    }

    /// <summary>Hats and outfits instead of the emojis.</summary>
    internal void Wardrobe(WearOn on = WearOn.Head)
    {
        if (!IsOpen) return;
        (_dress, _text) = (on, "");
        Begin();
        Paint();
        Stay(Rest);
    }

    /// <summary>All there is for one place, and first of all nothing.</summary>
    private static List<Garment?> Clothes(WearOn on) => [null, .. VibeCast.Core.Wardrobe.For(on)];

    private void Dresses(WearOn on)
    {
        Row(new[] { (WearOn.Head, "Hats"), (WearOn.Body, "Outfits"), (WearOn.Face, "Face") }.Select(t =>
        {
            var words = Ui.Label(t.Item2, 19, t.Item1 == on ? Ui.Accent : Ui.Text, true);
            (words.HorizontalAlignment, words.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            return Make("tab/" + t.Item1, new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = words }, Inner / 3, Line, () => { if (_dress != t.Item1) Wardrobe(t.Item1); _at = (0, (int)t.Item1); Paint(); }, 18);
        }), 0);
        var (look, colour) = (_together.Clothed ?? "", _together.Who(_together.Me)?.Colour ?? 0);
        var who = Avatar.IdOf(look, _together.Who(_together.Me)?.Face ?? "");
        var worn = VibeCast.Core.Wardrobe.On(look, on)?.Id;
        foreach (var some in Clothes(on).Skip(_page * Page).Take(Page).Chunk(Across))
            Row(some.Select(g => Make("wear/" + g?.Id, WardrobeTile.Of(who, colour, g, Cell - 10, worn == g?.Id), Cell, Cell, () => { _together.Wear(VibeCast.Core.Wardrobe.With(_together.Clothed ?? who, on, g?.Id)); Again(); }, 20)), 2);
        Dots();
        (_called.HorizontalAlignment, _called.TextWrapping) = (HorizontalAlignment.Center, TextWrapping.NoWrap);
        if (_called.Parent is Panel was) was.Children.Remove(_called);
        _lines.Children.Add(_called.Margin(0, 0, 0, 6));
        FrameworkElement Plain(string text)
        {
            var words = Ui.Label(text, 19);
            (words.HorizontalAlignment, words.VerticalAlignment, words.TextWrapping) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.NoWrap);
            return new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = words };
        }
        Row([Make("surprise", Plain("Surprise me"), Inner / 2, Line, () => { _together.Wear(VibeCast.Core.Wardrobe.Surprise(_together.Clothed ?? who, Random.Shared)); Again(); }, 18),
            Make("bare", Plain("Remove all"), Inner / 2, Line, () => { _together.Wear(who); Again(); }, 18)], 0);
    }

    /// <summary>The mark goes to what it wears now, and everything else stays.</summary>
    private void Again()
    {
        if (_dress is not { } on) return;
        var worn = VibeCast.Core.Wardrobe.On(_together.Clothed, on)?.Id;
        foreach (var s in _rows.Skip(1).Take(Down).SelectMany(r => r)) if (s.Ring.Child is Border tile) WardrobeTile.Mark(tile, s.Id == "wear/" + worn);
    }

    // ---- What it shows ----

    private void Fill()
    {
        _lines.Children.Clear();
        _rows = [];
        if (_dress is { } on) { Dresses(on); return; }
        Row([Make("party", Tile(MenuIcons.Draw(MenuIcons.People, 26, Ui.Text, 2.2), "Party menu", Shortcut()), Inner, Line, _together.OpenPanel, 18)], 0);
        Spot One(string id, string e, double wide, double high, double size)
        {
            var face = _together.Picture(e, size);
            (face.HorizontalAlignment, face.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            return Make(id, face, wide, high, () => React(e), 18);
        }
        if (LastSent is { Count: > 0 } last)
        {
            _lines.Children.Add(Ui.Label("Recent", 16, Ui.Dim).Margin(8, 2, 0, 0));
            Row(last.Select(e => One(Sent + e, e, Inner / MostLast, 48, 36)), 0);
            _lines.Children.Add(new Border { Height = 1, Background = Ui.PanelHigh, Margin = new Thickness(6, 4, 6, 4) });
        }
        foreach (var some in _emojis.Skip(_page * Page).Take(Page).Chunk(Across)) Row(some.Select(e => One(e, e, Cell, Cell - 6, Cell - 26)), 0);
        Dots();
        FrameworkElement Gun(string emoji, string text)
        {
            var words = Ui.Stack(Emoji.Draw(emoji, 32).Margin(0, 0, 8, 0), Ui.Label(text, 19));
            (words.Orientation, words.HorizontalAlignment, words.VerticalAlignment) = (Orientation.Horizontal, HorizontalAlignment.Center, VerticalAlignment.Center);
            return new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = words };
        }
        Row([Make(Reaction.Gun, Gun(Reaction.Gun, "Fire"), Inner / 2, Line + 4, () => React(Reaction.Gun), 18), Make("aim", Gun(Target, "Aim"), Inner / 2, Line + 4, _together.TakeAim, 18)], 2);
        foreach (var (i, some) in (_window.InGame ? Playing : Watching).Chunk(2).Index())
            Row(some.Select(t =>
            {
                var words = Ui.Label(t, 19);
                (words.HorizontalAlignment, words.VerticalAlignment, words.TextWrapping) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.NoWrap);
                return Make("say/" + t, new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = words }, Inner / 2, Line, () => Say(t), 18);
            }), 0);
        Row([Make("clothes", Tile(MenuIcons.Draw(MenuIcons.Hat, 26, Ui.Text, 2.2), "Hats and outfits", null), Inner, Line, () => Wardrobe(), 18)], 0);
        if (_write.Parent is Border was) was.Child = null;
        _write.Margin = new Thickness(3);
        Row([Make("write", _write, Inner, double.NaN, Write, 18)], 0);
        Words();
    }

    private static Border Tile(FrameworkElement icon, string text, FrameworkElement? key)
    {
        var line = Ui.Stack(icon.Margin(0, 0, 10, 0), Ui.Label(text, 19));
        if (key is not null) line.Children.Add(key.Margin(12, 0, 0, 0));
        foreach (FrameworkElement e in line.Children) e.VerticalAlignment = VerticalAlignment.Center;
        (line.Orientation, line.HorizontalAlignment, line.VerticalAlignment) = (Orientation.Horizontal, HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Border { Background = Ui.Panel, CornerRadius = new CornerRadius(16), Margin = new Thickness(3), Child = line };
    }

    /// <summary>The button that leads to the party menu from anywhere in here.</summary>
    private FrameworkElement? Shortcut() => InHand.With switch
    {
        Hand.Controller => PadGlyph.Draw(InHand.Pad, 28, PadButton.View), Hand.Keyboard => Ui.Label("F3", 17, Ui.Dim, true), Hand.Mouse => null, _ => Ui.Label(InHand.Name(Nav.Menu) ?? "", 17, Ui.Dim, true),
    };

    private void Dots()
    {
        _dots.Children.Clear();
        for (var i = 0; i < Pages; i++)
        {
            var page = i;
            var dot = new Border { Background = Brushes.Transparent, Padding = new Thickness(5, 5, 5, 5), Cursor = Cursors.Hand, Child = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = i == _page ? Ui.Text : Ui.PanelHigh } };
            dot.MouseLeftButtonUp += (_, e) => { e.Handled = true; Stay(Rest); Turn(page); };
            _dots.Children.Add(dot);
        }
        _lines.Children.Add(_dots);
    }

    private void Row(IEnumerable<Spot> spots, double above)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, above, 0, 0) };
        List<Spot> all = [.. spots];
        foreach (var s in all) line.Children.Add(s.Ring);
        _rows.Add(all);
        _lines.Children.Add(line);
    }

    private Spot Make(string id, FrameworkElement what, double wide, double high, Action act, double round)
    {
        var ring = new Border { Child = what, Width = wide, Height = high, CornerRadius = new CornerRadius(round), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var spot = new Spot(ring, id, act);
        ring.MouseMove += (_, e) =>
        {
            // Something that comes up under a mouse that nobody moves is not pointed at.
            var at = e.GetPosition(_overlay);
            var moved = _mouse is { } was && was != at;
            _mouse = at;
            if (moved && !Pointer.Hidden) To(spot);
        };
        ring.MouseLeftButtonUp += (_, e) => { e.Handled = true; To(spot); Press(spot); };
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
            var bubble = new Border { Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 5, 16, 8), Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = Wide, Cursor = Cursors.Hand, Child = Ui.Stack(Ui.Label(_together.Name(m.From), 16, tone, true), words) };
            bubble.MouseLeftButtonUp += (_, e) => { e.Handled = true; Write(); };
            _last.Children.Add(bubble);
        }
    }

    private void Words()
    {
        if (_text.Length > 0) WordPad.Write(_typed, _text, "");
        else { _typed.Inlines.Clear(); _typed.Foreground = Ui.Dim; _typed.Text = InHand.With is Hand.Keyboard or Hand.Mouse ? "Type a message" : "Write a message"; }
    }

    // ---- What it does ----

    private void Stay(int ms) { _leave.Stop(); _leave.Interval = TimeSpan.FromMilliseconds(ms); _leave.Start(); }

    private void Press(Spot s) { Stay(Rest); s.Do(); }

    private void React(string e)
    {
        _before = e;
        if (_rows[_at.Row][_at.At] is { } spot) Hop(spot.Ring.Child, 1.4, 340);
        _together.Use(e);
        Stay(Core.EmojiAct.All.ContainsKey(e) ? ActMs : SentMs); // For as many as somebody likes, but it is not in the way for long. A character that acts something out is right behind it.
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
        if (_dress is not null) return;
        if (_text.Length == 0 && text is [>= '1' and <= '8']) { var e = _emojis[text[0] - '1']; Turn(0); To(_rows.SelectMany(r => r).First(s => s.Id == e)); React(e); return; }
        if (_text.Length == 0 && text is "9" or "0") { var s = _rows.SelectMany(r => r).First(s => s.Id == (text == "9" ? Reaction.Gun : "aim")); To(s); Press(s); return; }
        if (_text.Length + text.Length > MostText || text == " " && (_text.Length == 0 || _text.EndsWith(' '))) return;
        _text += text;
        Wrote();
    }

    private void Wrote()
    {
        _wrote = Environment.TickCount64;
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
            case Nav.Back when _dress is not null && !_only: _dress = null; Begin(); _at = (_rows.Count - 2, 0); Paint(); return;
            case Nav.Back or Nav.Menu or Nav.Escape: Close(); return;
            case Nav.Up or Nav.Down:
                var to = _at.Row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to >= _rows.Count) return;
                _at = (to, _at.At * _rows[to].Count / _rows[_at.Row].Count);
                break;
            case Nav.Left or Nav.Right:
                var at = _at.At + (key == Nav.Left ? -1 : 1);
                if (at < 0 || at >= _rows[_at.Row].Count)
                {
                    // Beside the emojis are more of them.
                    var page = _page + (at < 0 ? -1 : 1);
                    if (_at.Row < First || _at.Row >= First + Down || page < 0 || page >= Pages) return;
                    Turn(page, at < 0 ? Across - 1 : 0);
                    Sounds.Play(Cue.Move);
                    return;
                }
                _at.At = at;
                break;
            default: return;
        }
        Sounds.Play(Cue.Move);
        Paint();
    }

    /// <summary>Other emojis, which come in from their side.</summary>
    private void Turn(int page, int at = -1)
    {
        if (page == _page || page < 0 || page >= Pages) return;
        var from = page > _page ? 26 : -26;
        _page = page;
        Fill();
        if (at >= 0) { var row = Math.Min(_at.Row, _rows.Count - 2); _at = (row, Math.Min(at, _rows[row].Count - 1)); }
        _at = (Math.Min(_at.Row, _rows.Count - 1), Math.Min(_at.At, _rows[Math.Min(_at.Row, _rows.Count - 1)].Count - 1));
        foreach (var (i, s) in _rows.Skip(First).Take(Down).SelectMany(r => r).Index())
        {
            var by = new TranslateTransform(from, 0);
            s.Ring.RenderTransform = by;
            by.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        Paint();
    }

    private void To(Spot spot)
    {
        var row = _rows.FindIndex(r => r.Contains(spot));
        if (row < 0 || (row, _rows[row].IndexOf(spot)) is var at && at == _at) return;
        _at = at;
        Paint();
    }

    private void Paint()
    {
        var on = _rows[_at.Row][_at.At];
        foreach (var s in _rows.SelectMany(r => r)) s.Ring.Background = s == on ? Lit : Brushes.Transparent;
        if ((_emojis.Contains(on.Id) || on.Id.StartsWith(Sent) || on.Id is Reaction.Gun or "aim") && _halo.On != Rect.Empty) Hop(on.Ring.Child, 0.85, 220);
        if (_dress is { } place) _called.Text = on.Id.StartsWith("wear/") ? Clothes(place).Find(g => "wear/" + g?.Id == on.Id)?.Name ?? "Nothing" : "";
        Show();
    }
    private static readonly Brush Lit = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

    /// <summary>The frame goes to what has the focus once that has its place.</summary>
    private void Show()
    {
        var ring = _rows[_at.Row][_at.At].Ring;
        if (!ring.IsArrangeValid || ring.ActualHeight <= 0 || !ring.IsDescendantOf(_body)) return;
        var at = new Vector();
        for (Visual? v = ring; v is not null && v != _body; v = VisualTreeHelper.GetParent(v) as Visual) at += VisualTreeHelper.GetOffset(v);
        _halo.To(new(new Point(at.X, at.Y), ring.RenderSize), ring.CornerRadius.TopLeft);
    }

    // ---- Where it is ----

    public void Reposition()
    {
        if (!IsOpen) return;
        const double high = 920;
        var (s, view) = (_window.UiScale, _window.Frame);
        double x, bottom;
        var wide = view.Width / s; // Less than 1920 where the screen is not as wide as 16:9.
        if (_beside) (x, bottom) = (Math.Max(Room, wide - Wide - 90), 830);
        else
        {
            // Above one's own head, or beside it where there is no room above.
            (x, bottom) = (Math.Clamp(_head.X - 50, Room, Math.Max(Room, wide - Wide - Room)), _head.Y - 45);
            if (bottom < 690) (x, bottom) = (_head.X > wide / 2 ? _head.X - Wide - 70 : _head.X + 70, Math.Max(690, _head.Y + 200));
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

    internal string Describe() => $"quick={IsOpen}{(IsOpen ? $" on={_rows[_at.Row][_at.At].Id} typed={_text} last={_last.Children.Count}" : "")}";
}
