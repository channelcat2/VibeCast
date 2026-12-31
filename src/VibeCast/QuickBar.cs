using System.Windows;
using VibeCast.Core;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>What something on a card looks like.</summary>
internal enum SpotKind
{
    /// <summary>A drawing with its name under it, for what there are a few of.</summary>
    Tile,
    /// <summary>Words, and a drawing before them.</summary>
    Button,
    /// <summary>A picture and nothing else.</summary>
    Emoji,
    /// <summary>Somebody, or an app, with the name under it.</summary>
    Face,
    /// <summary>A picture as wide as a film, with its title.</summary>
    Picture,
    /// <summary>As wide as the card, and Left and Right turn it.</summary>
    Slider,
    /// <summary>A film from its beginning to its end with what happens in it, as wide as the card. Left and Right go from one to the next.</summary>
    Moments,
}

/// <summary>Something to choose on a card. It does what the line of a menu does.</summary>
internal sealed record BarSpot(MenuItem Item, SpotKind Kind = SpotKind.Tile)
{
    /// <summary>What is drawn, for all but tiles and buttons with their line drawing. It is made anew whenever <see cref="Key"/> is another.</summary>
    public Func<FrameworkElement>? Draw { get; init; }
    public string Key { get; init; } = "";
    /// <summary>For <see cref="SpotKind.Moments"/>.</summary>
    public Func<MomentsNow>? Moments { get; init; }
    /// <summary>It is as wide as the card, and Left and Right belong to it.</summary>
    public bool Turns => Kind is SpotKind.Slider or SpotKind.Moments;
    /// <summary>A few words under the name.</summary>
    public string? Note { get; init; }
    /// <summary>What most would want now. It has the highlight from the start.</summary>
    public bool First { get; init; }
    /// <summary>The way up from the bar leads here, and not to what lies right over it.</summary>
    public bool Lands { get; init; }
    /// <summary>New messages and the like.</summary>
    public int Count { get; init; }

    internal string Is => $"{Item.Label}·{Item.Icon}·{Item.Value?.Invoke() is { Length: > 0 }}·{Item.On is null}·{Kind}·{Key}·{Note}·{First}·{Count}";
}

/// <summary>What one part of the bar has to offer, in rows.</summary>
internal sealed record BarCard(string Title, string About, params IReadOnlyList<BarSpot>[] Rows)
{
    /// <summary>Something to look at under the words, such as a code for phones.</summary>
    public Func<FrameworkElement>? Body { get; init; }
    public string BodyKey { get; init; } = "";

    /// <summary>The body says itself what it is about, so nothing stands over it.</summary>
    public bool Untitled { get; init; }
    /// <summary>So many tiles have room beside each other.</summary>
    internal const int Fits = 8;

    /// <summary>All lines as tiles when they fit, those named first before the others. Of more than that the named ones, and everything else is one press further, so that nothing is lost.</summary>
    public static IReadOnlyList<BarSpot> Tiles(Func<IEnumerable<MenuItem>> items, params string[] first)
    {
        const int most = 7;
        var all = items().ToList();
        var some = first.Select(name => all.Find(i => i.Label == name)).OfType<MenuItem>().ToList();
        var rest = all.Except(some).Where(i => !i.IsHeading).ToList();
        if (some.Count + rest.Count <= Fits) return [.. some.Concat(rest).Select(Tile)];
        some = [.. some.Take(most - 1)];
        var shown = some.Select(i => i.Label).ToHashSet();
        // Asked again when the list comes up, for its lines may be others by then.
        some.Add(new("More", () => { }) { Icon = Dots, Sub = () => items().Where(i => !shown.Contains(i.Label)) });
        return [.. some.Select(Tile)];
    }

    /// <summary>In a row Left and Right lead on, so what they turn is turned in a list.</summary>
    private static BarSpot Tile(MenuItem i) => new(i.Adjust is null ? i : i with { Sub = () => [i] }) { Lands = i.Label is "Pause" or "Play", Draw = i.Face is { } face ? () => face(Disc) : null, Key = i.FaceKey };
    /// <summary>The round drawing of a tile.</summary>
    internal const double Disc = 72;

    /// <summary>A short list of choices that each have a drawing is a card as well, and comes in the place of this one. Null for every other.</summary>
    public static BarCard? Of(MenuItem item)
    {
        if (item.Sub?.Invoke().ToList() is not { Count: >= 2 and <= Fits } all || all.Any(i => i.Icon is null || i.IsHeading || i.Pictured || i.Radio || i.Adjust is not null || i.Shift is not null)) return null;
        return new(item.Label, "", [.. all.Select(Tile)]);
    }
    internal const string Dots = "M5 12H5.01M12 12H12.01M19 12H19.01";
}

/// <summary>One round button of the bar, with the card that comes up over it.</summary>
/// <param name="Do">What OK on the button itself does. Null when that leads into the card.</param>
internal sealed record BarSection(string Id, string Name, string Icon, Func<BarCard> Card, MenuItem? Do = null)
{
    /// <summary>Drawn instead of the icon, such as one's own character.</summary>
    public Func<double, FrameworkElement>? Face { get; init; }
    public string FaceKey { get; init; } = "";
    /// <summary>A sign at its corner for what waits there.</summary>
    public string? News { get; init; }
    /// <summary>The colour of its icons, and of the glow behind them.</summary>
    public Color Tint { get; init; } = Color.FromRgb(0xFF, 0x7E, 0x5C);
}

/// <summary>
/// The quick menu: a line of round buttons at the bottom of the screen, and over it a card with what belongs to the one that is highlighted. The
/// film or page above stays in view. <see cref="PopupMenu"/> has it as its first level and shows lists in place of the card. One gold highlight glides
/// along the buttons and another over the card, and the card itself grows into the next one.
/// </summary>
internal sealed class QuickBar : Grid
{
    public const double Tall = 900, MostWide = 1620, Under = 28, Low = Under + BarTall + 16;
    private const double ItemWide = 148, Round = 84, Gap = 8, BarTall = 164, PadX = 28, PadTop = 24, PadBottom = 28, BarX = 24;
    internal static readonly Brush Glass = Fixed(Color.FromArgb(0xF2, 0x0E, 0x10, 0x13)), Edge = Fixed(Color.FromArgb(0x2B, 255, 255, 255));
    private static Brush Fixed(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private static readonly Point Middle = new(0.5, 0.5);

    private sealed record Spot(BarSpot Of, FrameworkElement Box, double Round, Action<bool, bool> Paint, Action Live, ScaleTransform Size);
    private sealed record Item(BarSection Of, FrameworkElement Box, FrameworkElement Disc, Action<bool, bool> Paint, ScaleTransform Size, TranslateTransform Move);

    /// <summary>What is on the card now. The one before leaves while the next one comes.</summary>
    private sealed class Leaf : Grid
    {
        public readonly Gleam Gleam = new();
        public readonly StackPanel Inside = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(PadX, 0, PadX, Low + PadBottom) };
        public readonly TranslateTransform Move = new();
        public List<List<Spot>> Rows = [];
        public FrameworkElement? Body;
        public Leaf() { RenderTransform = Move; Children.Add(Gleam); Children.Add(Inside); }
    }

    private readonly Func<IReadOnlyList<BarSection>> _sections;
    private readonly Action<MenuItem> _choose;
    private readonly StackPanel _line = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Height = BarTall, Margin = new Thickness(0, 0, 0, Under) };
    private readonly Grid _cardLayer = new(), _barLayer = new();
    private readonly Plate _cardPlate = new(36), _barPlate = new(44);
    private readonly Gleam _lit = new();
    private readonly TranslateTransform _cardMove = new(), _barMove = new();
    private Leaf _leaf = new();
    private List<BarSection> _all = [];
    private List<Item> _items = [];
    private string _barIs = "", _cardIs = "";
    private int _at;
    private (int Row, int At)? _in;
    private bool _cardShown = true, _moves;
    private Point? _mouse;
    private readonly List<(Func<BarCard?> Card, Action? Gone, (int Row, int At)? From)> _above = [];

    /// <summary>The highlight moved, or what it is on changed.</summary>
    public event Action? Moved;
    /// <summary>Another part of the bar was clicked, whose card is about to come.</summary>
    public event Action? Asked;

    public QuickBar(Func<IReadOnlyList<BarSection>> sections, string? at, Action<MenuItem> choose, double wide = MostWide)
    {
        (_sections, _choose, Width, Height, VerticalAlignment, HorizontalAlignment) = (sections, choose, wide, Tall, VerticalAlignment.Bottom, HorizontalAlignment.Center);
        (_cardLayer.RenderTransform, _barLayer.RenderTransform) = (_cardMove, _barMove);
        _cardLayer.Children.Add(_cardPlate);
        _cardLayer.Children.Add(_leaf);
        foreach (var part in new UIElement[] { _barPlate, _lit, _line }) _barLayer.Children.Add(part);
        Children.Add(_cardLayer);
        Children.Add(_barLayer);
        // A click on the glass itself does nothing, and one beside it closes the menu.
        MouseLeftButtonUp += (_, e) => { var p = e.GetPosition(this); if (_barPlate.On.Contains(p) || _cardShown && _cardPlate.On.Contains(p)) e.Handled = true; };
        MouseWheel += (_, e) =>
        {
            e.Handled = true;
            for (var steps = _wheel.Turn(e.Delta, Environment.TickCount64); steps != 0; steps -= Math.Sign(steps))
                if (_in is { } on && Rows[on.Row][on.At] is { Of.Turns: true } s) Turn(s, Math.Sign(steps)); else OnNav(steps > 0 ? Nav.Up : Nav.Down);
        };
        Fill();
        if (at is null || !To(at, false)) First();
        _moves = true;
    }

    private readonly WheelSteps _wheel = new();
    private List<List<Spot>> Rows => _leaf.Rows;
    public string Section => _at < _all.Count ? _all[_at].Id : "";
    /// <summary>What is highlighted. Null while that is a button of the bar.</summary>
    public MenuItem? Selected => _in is { } at ? Rows[at.Row][at.At].Of.Item : null;
    /// <summary>The volume can be seen on the card.</summary>
    public bool HasSlider => _cardShown && Rows.Any(r => r.Any(s => s.Of.Kind == SpotKind.Slider));

    /// <summary>Lists take the place of the card.</summary>
    public bool CardShown
    {
        set
        {
            if (_cardShown == value) return;
            _cardShown = value;
            _cardLayer.IsHitTestVisible = value;
            if (value) { _cardLayer.Visibility = Visibility.Visible; Fill(); Ui.Animate(_cardLayer, OpacityProperty, 1, 200); Ui.Move(_cardMove, TranslateTransform.YProperty, 0, 260, from: 18); }
            else FadeCard();
            Paint();
        }
    }

    /// <summary>It goes while the list comes up over it.</summary>
    private async void FadeCard()
    {
        Ui.Animate(_cardLayer, OpacityProperty, 0, 140);
        await Task.Delay(160);
        if (!_cardShown) _cardLayer.Visibility = Visibility.Hidden;
    }

    // ---- What it shows ----

    /// <summary>Only what is another is built again, so that nothing blinks and the highlight stays.</summary>
    public void Fill()
    {
        var was = Section;
        _all = [.. _sections()];
        if (_all.FindIndex(s => s.Id == was) is >= 0 and var same) _at = same; else { DropAside(); (_at, _in) = (Math.Clamp(_at, 0, Math.Max(0, _all.Count - 1)), null); }
        var now = string.Join('|', _all.Select(s => $"{s.Id} {s.Name} {s.Icon} {s.FaceKey} {s.News}"));
        if (now != _barIs)
        {
            _barIs = now;
            _line.Children.Clear();
            _items = [.. _all.Select(Button)];
            foreach (var i in _items) _line.Children.Add(i.Box);
        }
        FillCard(0);
        Paint();
    }

    private Color Tint => _all[_at].Tint;

    /// <param name="way">Where it comes from: 1 from the right, -1 from the left, 2 up from what was chosen, 0 where it is only another one in the same place.</param>
    private void FillCard(int way)
    {
        if (_all.Count == 0) return;
        BarCard? card = null;
        while (_above.Count > 0 && (card = _above[^1].Card()) is null) Off();
        card ??= _all[_at].Card();
        var rows = card.Rows.Where(r => r.Count > 0).ToList();
        var now = $"{Section} {_above.Count} {card.Title}#{card.About}#{card.BodyKey}#{InHand.With == Core.Hand.Keyboard}#{string.Join('#', rows.Select(r => string.Join('|', r.Select(s => s.Is))))}";
        if (now == _cardIs)
        {
            // It looks the same, but what a press does may have been made for how things were then.
            for (var r = 0; r < Rows.Count; r++) for (var i = 0; i < Rows[r].Count; i++) { Rows[r][i] = Rows[r][i] with { Of = rows[r][i] }; Rows[r][i].Live(); }
            (_leaf.Body as IGoesOn)?.GoOn();
            return;
        }
        var on = way == 0 && _in is { } at ? Rows[at.Row][at.At].Of.Item.Label : null;
        _cardIs = now;
        var old = _leaf;
        _leaf = new Leaf();
        _cardLayer.Children.Add(_leaf);
        if (!card.Untitled) _leaf.Inside.Children.Add(Head(card));
        if (card.Body is { } body) _leaf.Inside.Children.Add((_leaf.Body = body()).Margin(0, card.Untitled ? 0 : 18, 0, 0));
        var keys = InHand.With == Core.Hand.Keyboard ? 1 : 0;
        foreach (var row in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
            var noted = row.Any(s => NoteOf(s) is { Length: > 0 });
            var index = Rows.Count;
            var spots = row.Select(s => Make(s, noted, s is { Kind: SpotKind.Emoji } && keys > 0 ? keys++ : 0, row.Count <= 6 ? 236 : 172)).ToList();
            foreach (var s in spots) line.Children.Add(s.Box);
            Rows.Add(spots);
            _leaf.Inside.Children.Add(line);
        }
        Lay();
        // A slider is as wide as the rest of the card.
        if (Rows.SelectMany(r => r).Where(s => s.Of.Turns).ToList() is { Count: > 0 } sliders)
        {
            var wide = Math.Max(820, _leaf.Inside.Children.OfType<StackPanel>().Where(l => !sliders.Any(s => l.Children.Contains(s.Box))).Select(l => l.ActualWidth).DefaultIfEmpty().Max() - 12);
            foreach (var s in sliders) s.Box.Width = wide;
            Lay();
        }
        var size = _leaf.Inside.RenderSize;
        var plate = new Size(Math.Max(560, size.Width + 2 * PadX), size.Height + PadTop + PadBottom);
        _cardPlate.To(new Rect((Width - plate.Width) / 2, Tall - Low - plate.Height, plate.Width, plate.Height), Tint, _moves && way != 0 || _moves && old.Rows.Count > 0);
        Leave(old, way);
        if (way != 0 && _moves) Come(way);
        // The highlight stays on what it was on, or where that was.
        if (on is null) { _in = null; return; }
        var there = Rows.FindIndex(r => r.Any(s => s.Of.Item.Label == on));
        if (there >= 0) _in = (there, Rows[there].FindIndex(s => s.Of.Item.Label == on));
        else if (Rows.Count == 0) _in = null;
        else if (_in is { } gone) { var r = Math.Min(gone.Row, Rows.Count - 1); _in = (r, Math.Min(gone.At, Rows[r].Count - 1)); }
        if (_in is { } still && !old.Gleam.On.IsEmpty) _leaf.Gleam.To(old.Gleam.On, Rows[still.Row][still.At].Round, false);
    }

    /// <summary>Works out all places now, so that what moves knows where to.</summary>
    private void Lay()
    {
        if (!IsLoaded) { Measure(new Size(Width, Tall)); Arrange(new Rect(0, 0, Width, Tall)); }
        UpdateLayout();
    }

    /// <summary>What was on the card goes, to the side when another part of the bar is next.</summary>
    private void Leave(Leaf old, int way)
    {
        if (!_moves || way == 0 || old.Rows.Count == 0 && old.Body is null) { _cardLayer.Children.Remove(old); return; }
        old.IsHitTestVisible = false;
        if (way != 2) Ui.Animate(old.Move, TranslateTransform.XProperty, -way * 60, 160);
        var gone = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
        gone.Completed += (_, _) => _cardLayer.Children.Remove(old);
        old.BeginAnimation(OpacityProperty, gone);
    }

    /// <summary>The next one comes from there, one thing a little after the other.</summary>
    private void Come(int way)
    {
        Ui.Move(_leaf, OpacityProperty, 1, 200, 40, 0);
        if (way == 2) Ui.Move(_leaf.Move, TranslateTransform.YProperty, 0, 320, 0, 26);
        else Ui.Move(_leaf.Move, TranslateTransform.XProperty, 0, 380, 0, way * 70);
        Pop(30);
    }

    private void Pop(int wait)
    {
        foreach (var row in Rows) foreach (var (i, s) in row.Index()) BarMoves.Size(s.Size, 1, 320, s.Of.Turns ? 0.97 : 0.86, wait + i * 22);
    }

    private FrameworkElement Head(BarCard card)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (_above.Count > 0) head.Children.Add(Centred("M14.5 5.5L8 12 14.5 18.5", 28, Theming.Dim, 2.4).Margin(0, 4, 12, 0));
        head.Children.Add(Line(card.Title, 32, Ui.Text, true));
        if (card.About.Length > 0)
        {
            var about = Line(card.About, 22, Theming.Dim, false);
            (about.TextTrimming, about.MaxWidth, about.VerticalAlignment) = (TextTrimming.CharacterEllipsis, 900, VerticalAlignment.Bottom);
            head.Children.Add(about.Margin(18, 0, 0, 3.5)); // On one line with the title.
        }
        return head;
    }

    private static TextBlock Line(string text, double size, Brush ink, bool bold)
    {
        var t = Ui.Label(text, size, ink, bold);
        (t.TextWrapping, t.VerticalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center);
        return t;
    }

    /// <summary>One in the middle, and cut short where it is too long.</summary>
    private static TextBlock Mid(string text, double size, Brush ink, double wide)
    {
        var t = Line(text, size, ink, false);
        (t.HorizontalAlignment, t.TextAlignment, t.TextTrimming, t.MaxWidth) = (HorizontalAlignment.Center, TextAlignment.Center, TextTrimming.CharacterEllipsis, wide);
        return t;
    }

    /// <summary>A line drawing whose middle is the middle of what is drawn. Most of them lie a little to one side on their square.</summary>
    internal static FrameworkElement Centred(string data, double size, Brush ink, double thick)
    {
        var path = MenuIcons.Draw(data, size, ink, thick);
        var box = path.Data.Bounds;
        if (!box.IsEmpty)
        {
            var shape = path.Data.Clone();
            // A triangle looks right a little further to its point.
            shape.Transform = new TranslateTransform(12 - box.X - box.Width / 2 + (data == MenuIcons.Play ? 1 : 0), 12 - box.Y - box.Height / 2);
            shape.Freeze();
            path.Data = shape;
        }
        path.HorizontalAlignment = HorizontalAlignment.Center;
        return path;
    }

    private static SolidColorBrush Ink(Color c) => new(c);
    private static Color White => Theming.Now.Text;
    private static Color Grey => Theming.Now.Dim;
    private static Color Black => Theming.Now.OnAccent;
    private static Color BlackSoft => Thin(Black, 0xC8);
    /// <summary>The same colour with some white in it, for thin lines on dark glass.</summary>
    private static Color Light(Color of) => Theming.Now.Tint(of) is var c ? Color.FromRgb((byte)(c.R + (255 - c.R) * 0.45), (byte)(c.G + (255 - c.G) * 0.45), (byte)(c.B + (255 - c.B) * 0.45)) : default;
    private static Color Thin(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private Item Button(BarSection s, int index)
    {
        var (light, name, back) = (Ink(Light(s.Tint)), Ink(Grey), Ink(Thin(s.Tint, 0x2E)));
        var inside = s.Face is { } face ? face(76) : Centred(s.Icon, 42, light, 2.1);
        Centre(inside);
        var pulse = new ScaleTransform(1, 1);
        (inside.RenderTransform, inside.RenderTransformOrigin) = (pulse, Middle);
        var disc = new LookBorder { Width = Round, Height = Round, CornerRadius = new CornerRadius(Round / 2), Background = back };
        var round = new Grid { Width = Round, Height = Round, HorizontalAlignment = HorizontalAlignment.Center, Children = { disc, inside } };
        if (s.News is { } news) round.Children.Add(Sign(Centred(news, 17, Theming.OnAccent, 2.8)));
        var (size, move) = (new ScaleTransform(1, 1), new TranslateTransform());
        var words = Mid(s.Name, 23, name, ItemWide - 4);
        words.FontWeight = FontWeights.SemiBold;
        var box = new StackPanel
        {
            Width = ItemWide, Height = BarTall, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(index == 0 ? BarX : Gap, 0, index == _all.Count - 1 ? BarX : 0, 0),
            Children = { round.Margin(0, 20, 0, 0), words.Margin(0, 12, 0, 0) }, RenderTransformOrigin = Middle, RenderTransform = new TransformGroup { Children = { size, move } },
        };
        System.Windows.Automation.AutomationProperties.SetName(box, s.Name);
        box.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_at != index || !_cardShown || _above.Count > 0) { Asked?.Invoke(); Show(index); }
            else Press();
        };
        bool? was = null, had = null;
        return new(s, box, round, (on, here) =>
        {
            if (was == on && had == here) return;
            var ms = _moves ? 140 : 0;
            BarMoves.Colour(light, SolidColorBrush.ColorProperty, on ? Black : here ? White : Light(s.Tint), ms);
            BarMoves.Colour(name, SolidColorBrush.ColorProperty, on || here ? White : Grey, ms);
            BarMoves.Colour(back, SolidColorBrush.ColorProperty, on && s.Face is null ? Thin(s.Tint, 0) : Thin(s.Tint, here ? (byte)0x78 : (byte)0x2E), ms);
            if (on && was == false) BarMoves.Size(pulse, 1, 420, 0.72);
            (was, had) = (on, here);
        }, size, move);
    }

    private static Border Sign(FrameworkElement what)
    {
        Centre(what);
        return new()
        {
            MinWidth = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Theming.Accent, BorderBrush = Theming.Ground, BorderThickness = new Thickness(3), Child = what,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -8, 0),
        };
    }

    private static T Centre<T>(T e) where T : FrameworkElement { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    private static string? NoteOf(BarSpot s) => s.Note ?? s.Item.Value?.Invoke() ?? (s.Item.On is { } on ? on() ? "On" : "Off" : null);

    /// <param name="most">How wide the name of a tile may be.</param>
    /// <param name="noted">Something in its row has a note under its name. Then all have room for one, and the drawings stay on one line.</param>
    private Spot Make(BarSpot s, bool noted, int key, double most)
    {
        var tint = Tint;
        var (word, quiet, line, rest, chip) = (Ink(White), Ink(Grey), Ink(Light(tint)), Ink(Color.FromArgb(0x18, 255, 255, 255)), Ink(Thin(tint, 0x38)));
        TextBlock? note = null;
        Rectangle? share = null;
        SliderLine? slider = null;
        MomentsLine? moments = null;
        var pulse = new ScaleTransform(1, 1);

        TextBlock Word(string text, double size, double wide, bool bold = true)
        {
            var t = Mid(text, size, word, wide);
            if (bold) t.FontWeight = FontWeights.SemiBold;
            return t;
        }
        TextBlock Note(double size, double wide) => note = Mid(NoteOf(s) ?? "", size, quiet, wide);
        FrameworkElement Icon(double size)
        {
            var what = s.Draw is { } draw ? draw() : Centred(s.Item.Icon ?? MenuIcons.Play, size, line, 2.1);
            (what.RenderTransform, what.RenderTransformOrigin) = (pulse, Middle);
            return what;
        }
        // In the middle of the room that names and notes have in this row, whichever of them it has.
        FrameworkElement Names(double size, double wide, bool bold)
        {
            var words = Ui.Stack(Word(s.Item.Label, size, wide, bold));
            if (NoteOf(s) is { Length: > 0 }) words.Children.Add(Note(19, wide));
            words.VerticalAlignment = VerticalAlignment.Center;
            return new Grid { Height = noted ? 60 : 34, Children = { words } };
        }

        FrameworkElement inside;
        var (wide, tall, pad, round, bare) = (double.NaN, double.NaN, new Thickness(0), 24.0, false);
        switch (s.Kind)
        {
            case SpotKind.Slider:
                var row = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new(), new() { Width = new(118) } } };
                slider = new SliderLine(line, Ink(Color.FromArgb(0x30, 255, 255, 255))) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 14, 0), Cursor = Cursors.Hand };
                var name = Word(s.Item.Label, 25, 300);
                foreach (var (i, e) in new FrameworkElement[] { Centre(Icon(38)), name.Margin(18, 0, 0, 0), slider, Centre(Note(25, 118)) }.Index()) { SetColumn(e, i); row.Children.Add(e); }
                note!.FontWeight = FontWeights.SemiBold;
                System.Windows.Documents.Typography.SetNumeralAlignment(note, FontNumeralAlignment.Tabular);
                (inside, wide, tall, pad, round) = (row, 820, 84, new Thickness(26, 0, 6, 0), 28);
                break;
            case SpotKind.Moments:
                (inside, wide, tall, pad, round) = (moments = new MomentsLine(word, quiet, line), 820, 132, new Thickness(28, 12, 28, 10), 28);
                break;
            case SpotKind.Button:
                var words = Ui.Stack(Word(s.Item.Label, 25, 460));
                if (NoteOf(s) is { Length: > 0 }) words.Children.Add(Note(19, 460));
                foreach (FrameworkElement w in words.Children) w.HorizontalAlignment = HorizontalAlignment.Left;
                words.VerticalAlignment = VerticalAlignment.Center;
                var both = Centre(new StackPanel { Orientation = Orientation.Horizontal });
                if (s.Draw is not null || s.Item.Icon is not null) both.Children.Add(Centre(Icon(34)).Margin(0, 0, 14, 0));
                both.Children.Add(words);
                (inside, tall, pad) = (both, 92, new Thickness(26, 0, 28, 0));
                break;
            case SpotKind.Emoji:
                (inside, wide, tall) = (Centre(Icon(44)), 98, 92);
                break;
            case SpotKind.Picture:
                (inside, wide, pad, round, bare) = (Ui.Stack(Centre(Icon(80)), Names(22, 200, true).Margin(0, 8, 0, 0)), 218, new Thickness(7, 7, 7, 7), 22, true);
                break;
            case SpotKind.Face:
                (inside, wide, pad, bare) = (Ui.Stack(Centre(Icon(60)), Names(22, 150, true).Margin(0, 8, 0, 0)), 162, new Thickness(4, 14, 4, 8), true);
                break;
            default:
                var disc = new Grid { Width = BarCard.Disc, Height = BarCard.Disc, HorizontalAlignment = HorizontalAlignment.Center, Children = { new Ellipse { Fill = chip }, Centre(Icon(38)) } };
                (inside, wide, pad) = (Ui.Stack(disc, Names(22, most, true).Margin(0, 10, 0, 0)), double.NaN, new Thickness(12, 18, 12, 12));
                break;
        }
        var all = new Grid { Children = { inside } };
        if (s.Item.Progress is not null) all.Children.Add(share = new Rectangle { Fill = line, Height = 4, RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, -4) });
        if (s.Count > 0) all.Children.Add(Sign(Line(s.Count > 9 ? "9+" : $"{s.Count}", 17, Theming.OnAccent, true).Margin(6, 0, 6, 0)));
        if (key > 0) all.Children.Add(new Border { Child = Line($"{key}", 17, quiet, true), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 10, 6) });
        var size = new ScaleTransform(1, 1);
        var box = new LookBorder
        {
            Child = all, Width = wide, MinWidth = s.Kind == SpotKind.Tile ? 184 : 0, Height = tall, Padding = pad, CornerRadius = new CornerRadius(round), Background = bare ? Brushes.Transparent : rest, Margin = new Thickness(6, 0, 6, 0), Cursor = Cursors.Hand, RenderTransform = size, RenderTransformOrigin = Middle,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, s.Item.Label);
        box.MouseMove += (_, e) =>
        {
            // Something that comes up under a mouse that nobody moves is not pointed at.
            var at = e.GetPosition(this);
            var moved = _mouse is { } was && was != at;
            _mouse = at;
            if (moved && !Pointer.Hidden) Point(box);
            if (slider is { IsMouseCaptured: true }) s.Item.Slide?.Invoke(slider.At(e.GetPosition(slider).X));
        };
        if (slider is { } held)
        {
            held.MouseLeftButtonDown += (_, e) => { if (s.Item.Slide is null) return; e.Handled = true; Point(box); held.CaptureMouse(); s.Item.Slide(held.At(e.GetPosition(held).X)); };
            held.MouseLeftButtonUp += (_, e) => { if (!held.IsMouseCaptured) return; e.Handled = true; held.ReleaseMouseCapture(); };
        }
        if (moments is { } film) box.MouseLeftButtonDown += (_, e) => { s.Item.Slide?.Invoke(film.At(e.GetPosition(film).X)); film.To(s.Moments!()); };
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (Point(box)) { Sounds.Play(Cue.Select); Press(); } };

        void Live()
        {
            if (note is not null && NoteOf(s) is { } text && note.Text != text) note.Text = text;
            slider?.To(s.Item.Level?.Invoke() ?? 0, _moves);
            moments?.To(s.Moments!());
            if (share is not null) share.Width = Math.Clamp(s.Item.Progress!() ?? 0, 0, 1) * 152;
        }
        Live();
        bool? was = null;
        var lit = s.Item.On is not null;
        return new(s, box, round, (on, moving) =>
        {
            // White again for one that is off, and in the colour of this part while it is on.
            var icon = on ? Black : lit && !s.Item.On!() ? Grey : Light(tint);
            if (was == on && !lit) return;
            var ms = moving ? 130 : 0;
            BarMoves.Colour(word, SolidColorBrush.ColorProperty, on ? Black : White, ms);
            BarMoves.Colour(quiet, SolidColorBrush.ColorProperty, on ? BlackSoft : Grey, ms);
            BarMoves.Colour(line, SolidColorBrush.ColorProperty, icon, ms);
            BarMoves.Colour(rest, SolidColorBrush.ColorProperty, Color.FromArgb(on ? (byte)0 : (byte)0x18, 255, 255, 255), ms);
            BarMoves.Colour(chip, SolidColorBrush.ColorProperty, on ? Color.FromArgb(0x24, 0, 0, 0) : Thin(tint, 0x38), ms);
            if (moving && on && was == false) BarMoves.Size(pulse, 1, 380, 0.8);
            was = on;
        }, Live, size);
    }

    private bool Point(FrameworkElement box)
    {
        for (var r = 0; r < Rows.Count; r++)
            if (Rows[r].FindIndex(s => s.Box == box) is >= 0 and var i)
            {
                if (_in != (r, i)) { _in = (r, i); Paint(); }
                return true;
            }
        return false;
    }

    /// <summary>Its place in the menu, whatever moves on the way to it.</summary>
    private Rect Place(FrameworkElement e)
    {
        var at = new Vector();
        for (Visual? v = e; v is not null && v != this; v = VisualTreeHelper.GetParent(v) as Visual) at += VisualTreeHelper.GetOffset(v);
        return new(new Point(at.X, at.Y), e.RenderSize);
    }

    private void Paint()
    {
        if (_items.Count == 0) return;
        if (_items[0].Box.RenderSize.Width == 0) Lay();
        var inBar = _in is null && _cardShown;
        for (var i = 0; i < _items.Count; i++) _items[i].Paint(i == _at && inBar, i == _at);
        for (var r = 0; r < Rows.Count; r++) for (var i = 0; i < Rows[r].Count; i++) Rows[r][i].Paint(_in == (r, i), _moves);
        if (inBar) { var on = Rect.Inflate(Place(_items[_at].Disc), _all[_at].Face is null ? 2 : 5, _all[_at].Face is null ? 2 : 5); _lit.To(on, on.Width / 2, _moves); } else _lit.Hide(_moves);
        if (_in is { } at && Rows[at.Row][at.At] is var s) _leaf.Gleam.To(Place(s.Box), s.Round, _moves); else _leaf.Gleam.Hide(_moves);
        var wide = _items.Count * (ItemWide + Gap) - Gap + 2 * BarX;
        _barPlate.To(new Rect((Width - wide) / 2, Tall - Under - BarTall, wide, BarTall), Tint, _moves);
        Moved?.Invoke();
    }

    // ---- Moving in it ----

    /// <summary>To this part of the bar.</summary>
    /// <returns>False when there is none like that now.</returns>
    public bool To(string id, bool moving = true)
    {
        if (_all.FindIndex(s => s.Id == id) is not (>= 0 and var i)) return false;
        if (i != _at || _above.Count > 0) Show(i, moving);
        First();
        return true;
    }

    private void Show(int index, bool moving = true)
    {
        DropAside();
        var way = Math.Sign(index - _at);
        (_at, _in) = (index, null);
        FillCard(moving && way != 0 ? way : 0);
        _in = null;
        Paint();
    }

    /// <summary>What most would want now has the highlight, if there is such a thing.</summary>
    private void First()
    {
        _in = null;
        var row = Rows.FindIndex(r => r.Any(s => s.Of.First));
        if (row >= 0) _in = (row, Rows[row].FindIndex(s => s.Of.First));
        Paint();
    }

    /// <summary>The highlight on the line with this name, wherever that is.</summary>
    public bool Find(string label)
    {
        if (On()) return true;
        foreach (var at in Enumerable.Range(0, _all.Count).OrderBy(i => i != _at).ToList())
        {
            if (!_all[at].Card().Rows.Any(r => r.Any(s => s.Item.Label == label))) continue;
            Show(at, false);
            return On();
        }
        return false;

        bool On()
        {
            var row = Rows.FindIndex(r => r.Any(s => s.Of.Item.Label == label));
            if (row < 0) return false;
            _in = (row, Rows[row].FindIndex(s => s.Of.Item.Label == label));
            Paint();
            return true;
        }
    }

    /// <summary>Another card in place of this one, until Back.</summary>
    /// <param name="card">Null when there is nothing for it any more, and then it goes.</param>
    /// <param name="gone">After it, however it goes.</param>
    /// <param name="alone">Nothing else is over the card that belongs here, so that Back leads there.</param>
    public void Over(Func<BarCard?> card, Action? gone, bool alone = false)
    {
        if (alone) DropAside();
        _above.Add((card, gone, _in));
        FillCard(2);
        _in = Rows.Count > 0 ? (0, 0) : null;
        Paint();
    }

    /// <summary>Back to the card that this one came from. False when none is over the one that belongs here.</summary>
    public bool Back()
    {
        if (_above.Count == 0) return false;
        var from = _above[^1].From;
        Off();
        FillCard(2);
        _in = from is { } f && f.Row < Rows.Count && f.At < Rows[f.Row].Count ? f : null;
        Paint();
        return true;
    }

    private void Off() { var gone = _above[^1].Gone; _above.RemoveAt(_above.Count - 1); gone?.Invoke(); }
    internal void DropAside() { while (_above.Count > 0) Off(); }

    private void Press()
    {
        if (_in is { } at)
        {
            if (Rows[at.Row][at.At].Of.Kind == SpotKind.Moments) Fill(); // What it does belongs to the one it is on now.
            if (_in is not { } still) return;
            var s = Rows[still.Row][still.At];
            BarMoves.Size(s.Size, 1, 260, 0.94);
            _choose(s.Of.Item);
            return;
        }
        BarMoves.Size(_items[_at].Size, 1, 260, 0.92);
        if (_all[_at].Do is { } act) _choose(act); else Enter();
    }

    private void Turn(Spot s, int by) { s.Of.Item.Adjust?.Invoke(by); s.Live(); }

    /// <summary>From the bar up into the card: to its lowest row, right over where one was.</summary>
    private void Enter()
    {
        if (Rows.Count == 0) return;
        _in = (Rows.Count - 1, Rows[^1].FindIndex(s => s.Of.Lands) is >= 0 and var lands ? lands : Nearest(Rows[^1], X(_items[_at].Box)));
        Paint();
    }

    private double X(FrameworkElement e) => Place(e) is var r ? r.X + r.Width / 2 : 0;
    private int Nearest(List<Spot> row, double x) => row.Index().MinBy(s => Math.Abs(X(s.Item.Box) - x)).Index;

    public void OnNav(Nav key)
    {
        if (_all.Count == 0) return;
        if (key == Nav.Select) { Press(); return; }
        var was = (_at, _in);
        if (_in is not { } at)
        {
            if (key == Nav.Up) Enter();
            else if (key is Nav.Left or Nav.Right && _at + (key == Nav.Left ? -1 : 1) is var to && to >= 0 && to < _all.Count) Show(to);
        }
        else if (key is Nav.Left or Nav.Right)
        {
            var by = key == Nav.Left ? -1 : 1;
            if (Rows[at.Row][at.At] is { Of.Turns: true } s) { Turn(s, by); return; }
            _in = (at.Row, Math.Clamp(at.At + by, 0, Rows[at.Row].Count - 1));
        }
        else if (key is Nav.Up or Nav.Down)
        {
            var row = at.Row + (key == Nav.Up ? -1 : 1);
            if (row >= Rows.Count) { if (_above.Count == 0) _in = null; }
            // From something as wide as the card one goes back over the button.
            else if (row >= 0) _in = (row, Nearest(Rows[row], X(Rows[at.Row][at.At] is { Of.Turns: true } ? _items[_at].Box : Rows[at.Row][at.At].Box)));
        }
        if ((_at, _in) == was) return;
        Sounds.Play(Cue.Move);
        Paint();
    }

    /// <summary>A digit sends the emoji that has that number.</summary>
    public bool OnDigit(int digit)
    {
        var all = Rows.SelectMany(r => r).Where(s => s.Of.Kind == SpotKind.Emoji).ToList();
        if (!_cardShown || digit < 1 || digit > all.Count) return false;
        Sounds.Play(Cue.Select);
        _choose(all[digit - 1].Of.Item);
        return true;
    }

    /// <summary>The bar comes up from below and its buttons one after the other, and the card just after it.</summary>
    public void Arrive(int wait = 0)
    {
        Ui.Move(_barMove, TranslateTransform.YProperty, 0, 420, wait, 120, BarMoves.Springy);
        Ui.Move(_barLayer, OpacityProperty, 1, 140, wait, 0);
        Ui.Move(_cardMove, TranslateTransform.YProperty, 0, 420, wait + 50, 70);
        Ui.Move(_cardLayer, OpacityProperty, 1, 180, wait + 50, 0);
        foreach (var (i, item) in _items.Index())
        {
            BarMoves.Size(item.Size, 1, 400, 0.55, wait + 40 + i * 30);
            Ui.Move(item.Move, TranslateTransform.YProperty, 0, 380, wait + 40 + i * 30, 34);
        }
        Pop(wait + 90);
    }

    /// <summary>And down again.</summary>
    public void Depart()
    {
        IsHitTestVisible = false;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        Ui.Move(_barMove, TranslateTransform.YProperty, 90, 190, ease: ease);
        Ui.Move(_cardMove, TranslateTransform.YProperty, 60, 170, ease: ease);
        Ui.Animate(_barLayer, OpacityProperty, 0, 180);
        Ui.Animate(_cardLayer, OpacityProperty, 0, 130);
    }

    public string Describe() => $"bar {string.Join(",", _all.Select(s => s.Id))} at={Section} card=[{string.Join(" / ", Rows.Select(r => string.Join(", ", r.Select(s => s.Of.Item.Label + (s.Of.Kind == SpotKind.Slider ? $" {s.Of.Item.Value?.Invoke()}" : s.Of.Moments?.Invoke() is { } m ? $" {m.On + 1} of {m.All.Count} at {m.Time} {m.Emoji} {m.Text}" : "")))))}] over={_above.Count} on={Selected?.Label ?? "(bar)"}";
}
