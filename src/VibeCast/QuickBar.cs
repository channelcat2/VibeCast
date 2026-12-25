using System.Windows;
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
}

/// <summary>Something to choose on a card. It does what the line of a menu does.</summary>
internal sealed record BarSpot(MenuItem Item, SpotKind Kind = SpotKind.Tile)
{
    /// <summary>What is drawn, for all but tiles and buttons with their line drawing. It is made anew whenever <see cref="Key"/> is another.</summary>
    public Func<FrameworkElement>? Draw { get; init; }
    public string Key { get; init; } = "";
    /// <summary>A few words under the name.</summary>
    public string? Note { get; init; }
    /// <summary>What most would want now. It has the highlight from the start.</summary>
    public bool First { get; init; }
    /// <summary>New messages and the like.</summary>
    public int Count { get; init; }

    internal string Is => $"{Item.Label}·{Item.Icon}·{Item.Value?.Invoke()}·{Item.On?.Invoke()}·{Kind}·{Key}·{Note}·{First}·{Count}";
}

/// <summary>What one part of the bar has to offer, in rows.</summary>
internal sealed record BarCard(string Title, string About, params IReadOnlyList<BarSpot>[] Rows)
{
    /// <summary>Something to look at under the words, such as a code for phones.</summary>
    public Func<FrameworkElement>? Body { get; init; }
    public string BodyKey { get; init; } = "";

    /// <summary>The lines named first, in that order, as tiles. Everything else is one press further, so that nothing is lost.</summary>
    public static IReadOnlyList<BarSpot> Tiles(Func<IEnumerable<MenuItem>> items, params string[] first)
    {
        const int most = 7;
        var all = items().ToList();
        var some = first.Select(name => all.Find(i => i.Label == name)).OfType<MenuItem>().Take(most).ToList();
        if (some.Count == most && all.Count > most) some.RemoveAt(most - 1);
        var rest = all.Except(some).ToList();
        // What is left has room too when it is little.
        if (some.Count + rest.Count(i => !i.IsHeading) <= Math.Max(4, some.Count + 1)) { some.AddRange(rest.Where(i => !i.IsHeading)); rest = []; }
        var shown = some.Select(i => i.Label).ToHashSet();
        // Asked again when the list comes up, for its lines may be others by then.
        if (rest.Count > 0) some.Add(new("More", () => { }) { Icon = Dots, Sub = () => items().Where(i => !shown.Contains(i.Label)) });
        // In a row Left and Right lead on, so what they turn is turned in a list.
        return [.. some.Select(i => new BarSpot(i.Adjust is null ? i : i with { Sub = () => [i] }))];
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
}

/// <summary>
/// The quick menu: a line of round buttons at the bottom of the screen, and over it a card with what belongs to the one that is highlighted. The
/// film or page above stays in view. <see cref="PopupMenu"/> has it as its first level and shows lists in place of the card.
/// </summary>
internal sealed class QuickBar : Grid
{
    public const double Low = 222, MostWide = 1620;
    private const double ItemWide = 140, Round = 84, Gap = 14;
    internal static readonly Brush Glass = Solid(0xF2, 0x0E, 0x10, 0x13), Edge = Solid(0x2B, 0xFF, 0xFF, 0xFF), Soft = Solid(0x1C, 0xFF, 0xFF, 0xFF), Here = Solid(0x40, 0xFF, 0xFF, 0xFF);
    private static readonly Brush Gold = Shine();
    private static readonly Point Middle = new(0.5, 0.5);

    private sealed record Spot(BarSpot Of, Border Box, Action<bool> Paint);
    private sealed record Item(BarSection Of, StackPanel Box, Action<bool, bool> Paint);

    private readonly Func<IReadOnlyList<BarSection>> _sections;
    private readonly Action<MenuItem> _choose;
    private readonly StackPanel _line = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _inside = new();
    private readonly Border _card, _bar;
    private readonly TranslateTransform _cardMove = new();
    private List<BarSection> _all = [];
    private List<Item> _items = [];
    private List<List<Spot>> _rows = [];
    private string _barIs = "", _cardIs = "";
    private int _at;
    private (int Row, int At)? _in;
    private bool _cardShown = true;
    private Point? _mouse;
    private (Func<BarCard> Card, Action? Gone)? _above;

    /// <summary>The highlight moved, or what it is on changed.</summary>
    public event Action? Moved;

    public QuickBar(Func<IReadOnlyList<BarSection>> sections, string? at, Action<MenuItem> choose)
    {
        (_sections, _choose) = (sections, choose);
        _card = Plate(_inside, new Thickness(26, 22, 26, 26));
        (_card.Margin, _card.MaxWidth, _card.RenderTransform) = (new Thickness(0, 0, 0, Low), MostWide - 20, _cardMove);
        _bar = Plate(_line, new Thickness(26, 18, 26, 12));
        _bar.Margin = new Thickness(0, 0, 0, 28);
        Children.Add(_card);
        Children.Add(_bar);
        foreach (var plate in new[] { _card, _bar }) plate.MouseLeftButtonUp += (_, e) => e.Handled = true;
        MouseWheel += (_, e) => { e.Handled = true; OnNav(e.Delta > 0 ? Nav.Up : Nav.Down); };
        Fill();
        if (at is not null) To(at, false);
        else First();
    }

    private static Border Plate(UIElement inside, Thickness pad) => new()
    {
        Background = Glass, BorderBrush = Edge, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(34), Padding = pad, Child = inside,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
    };

    public string Section => _at < _all.Count ? _all[_at].Id : "";
    public string Name_ => _at < _all.Count ? _all[_at].Name : "";
    /// <summary>What is highlighted. Null while that is a button of the bar.</summary>
    public MenuItem? Selected => _in is { } at ? _rows[at.Row][at.At].Of.Item : null;
    /// <summary>A card about something of its own, such as the phones, is up.</summary>
    public bool Aside => _above is not null;

    /// <summary>Lists take the place of the card.</summary>
    public bool CardShown
    {
        set
        {
            if (_cardShown == value) return;
            _cardShown = value;
            _card.Visibility = value ? Visibility.Visible : Visibility.Hidden;
            if (value) { Fill(); Ui.Animate(_card, OpacityProperty, 1, 200, 0); }
            Paint();
        }
    }

    // ---- What it shows ----

    /// <summary>Only what is another is built again, so that nothing blinks and the highlight stays.</summary>
    public void Fill()
    {
        var was = Section;
        _all = [.. _sections()];
        if (_all.FindIndex(s => s.Id == was) is >= 0 and var same) _at = same; else (_at, _in) = (Math.Clamp(_at, 0, Math.Max(0, _all.Count - 1)), null);
        var now = string.Join('|', _all.Select(s => $"{s.Id} {s.Name} {s.Icon} {s.FaceKey} {s.News}"));
        if (now != _barIs)
        {
            _barIs = now;
            _line.Children.Clear();
            _items = [.. _all.Select(Button)];
            foreach (var i in _items) _line.Children.Add(i.Box);
        }
        FillCard();
        Paint();
    }

    private void FillCard()
    {
        if (_all.Count == 0) return;
        var card = _above?.Card() ?? _all[_at].Card();
        var now = $"{Section} {_above is null} {card.Title}#{card.About}#{card.BodyKey}#{InHand.With == Core.Hand.Keyboard}#{string.Join('#', card.Rows.Select(r => string.Join('|', r.Select(s => s.Is))))}";
        if (now == _cardIs)
        {
            // It looks the same, but what a press does may have been made for how things were then.
            var fresh = card.Rows.Where(r => r.Count > 0).ToList();
            for (var r = 0; r < _rows.Count; r++) for (var i = 0; i < _rows[r].Count; i++) _rows[r][i] = _rows[r][i] with { Of = fresh[r][i] };
            return;
        }
        var on = _in is { } at ? _rows[at.Row][at.At].Of.Item.Label : null;
        _cardIs = now;
        _inside.Children.Clear();
        var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        head.Children.Add(Line(card.Title, 34, Ui.Text, true));
        if (card.About.Length > 0)
        {
            var about = Line(card.About, 24, Ui.Dim, false);
            (about.TextTrimming, about.MaxWidth) = (TextTrimming.CharacterEllipsis, 900);
            head.Children.Add(about.Margin(20, 8, 0, 0));
        }
        _inside.Children.Add(head);
        if (card.Body is { } body) _inside.Children.Add(body().Margin(0, 18, 0, 0));
        _rows = [];
        foreach (var row in card.Rows.Where(r => r.Count > 0))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
            var keys = InHand.With == Core.Hand.Keyboard ? 1 : 0;
            var spots = row.Select(s => Make(s, s is { Kind: SpotKind.Emoji } && keys > 0 ? keys++ : 0)).ToList();
            foreach (var s in spots) line.Children.Add(s.Box);
            _rows.Add(spots);
            _inside.Children.Add(line);
        }
        if (on is null) { _in = null; return; }
        var there = _rows.FindIndex(r => r.Any(s => s.Of.Item.Label == on));
        if (there >= 0) _in = (there, _rows[there].FindIndex(s => s.Of.Item.Label == on));
        else if (_rows.Count == 0) _in = null;
        else if (_in is { } old) { var r = Math.Min(old.Row, _rows.Count - 1); _in = (r, Math.Min(old.At, _rows[r].Count - 1)); }
    }

    private static TextBlock Line(string text, double size, Brush ink, bool bold)
    {
        var t = Ui.Label(text, size, ink, bold);
        (t.TextWrapping, t.VerticalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center);
        return t;
    }

    /// <summary>One under a picture: in the middle, and cut short where it is too long.</summary>
    private static TextBlock Under(string text, double size, Brush ink, double wide)
    {
        var t = Line(text, size, ink, false);
        (t.HorizontalAlignment, t.TextTrimming, t.MaxWidth) = (HorizontalAlignment.Center, TextTrimming.CharacterEllipsis, wide);
        return t;
    }

    private Item Button(BarSection s, int index)
    {
        FrameworkElement inside;
        Path? icon = null;
        if (s.Face is { } face) inside = face(76); else inside = icon = MenuIcons.Draw(s.Icon, 42, Ui.Text, 2.1);
        Centre(inside);
        var ring = new Ellipse { Width = Round + 10, Height = Round + 10, StrokeThickness = 5, Margin = new Thickness(-5) };
        var disc = new Ellipse { Width = Round, Height = Round };
        var round = new Grid { Width = Round, Height = Round, HorizontalAlignment = HorizontalAlignment.Center, Children = { ring, disc, inside } };
        if (s.News is { } news) round.Children.Add(Sign(MenuIcons.Draw(news, 17, Ui.OnAccent, 2.8)));
        var size = new ScaleTransform(1, 1);
        (round.RenderTransform, round.RenderTransformOrigin) = (size, Middle);
        var name = Under(s.Name, 29, Ui.Text, ItemWide + 60);
        name.FontWeight = FontWeights.SemiBold;
        // The name may be wider than its button, and still stands in the middle under it.
        var under = new Canvas { Width = ItemWide, Height = 40, Margin = new Thickness(0, 12, 0, 0) };
        under.Children.Add(name);
        name.SizeChanged += (_, _) => Canvas.SetLeft(name, (ItemWide - name.ActualWidth) / 2);
        var box = new StackPanel { Width = ItemWide, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(index == 0 ? 0 : Gap, 0, 0, 0), Children = { round, under } };
        System.Windows.Automation.AutomationProperties.SetName(box, s.Name);
        box.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_at != index || !_cardShown || _above is not null) { Show(index); Moved?.Invoke(); }
            else Press();
        };
        return new(s, box, (on, here) =>
        {
            disc.Fill = on ? Gold : here ? Here : Soft;
            ring.Stroke = on ? Brushes.White : here ? Here : Brushes.Transparent;
            if (icon is not null) icon.Stroke = on ? Ui.OnAccent : Ui.Text;
            Ui.Animate(name, OpacityProperty, on || here ? 1 : 0, 140);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(size, p, on ? 1.06 : 1, 150);
        });
    }

    private static Border Sign(FrameworkElement what)
    {
        Centre(what);
        return new()
        {
            MinWidth = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Ui.Accent, BorderBrush = Ui.Background, BorderThickness = new Thickness(3), Child = what,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -8, 0),
        };
    }

    private static T Centre<T>(T e) where T : FrameworkElement { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    private Spot Make(BarSpot s, int key)
    {
        var inks = new List<Action<Brush>>();
        TextBlock Word(string text, double size, bool bold, double wide)
        {
            var t = Under(text, size, Ui.Text, wide);
            if (bold) t.FontWeight = FontWeights.SemiBold;
            inks.Add(b => t.Foreground = b);
            return t;
        }
        TextBlock Quiet(string text, double wide)
        {
            var t = Under(text, 20, Ui.Dim, wide);
            inks.Add(b => t.Foreground = b == Ui.OnAccent ? b : Ui.Dim);
            return t;
        }
        FrameworkElement Icon(double size)
        {
            if (s.Draw is { } draw) return draw();
            var path = MenuIcons.Draw(s.Item.Icon ?? MenuIcons.Play, size, Ui.Text, 2.1);
            var lit = s.Item.On?.Invoke() == true;
            inks.Add(b => path.Stroke = b == Ui.OnAccent ? b : lit ? Ui.Accent : b);
            return path;
        }
        var note = s.Note ?? s.Item.Value?.Invoke();
        if (note is null && s.Item.On is { } is_) note = is_() ? "On" : "Off";
        FrameworkElement inside;
        var (wide, pad, round) = (double.NaN, new Thickness(12, 14, 12, 14), 22.0);
        switch (s.Kind)
        {
            case SpotKind.Button:
                var words = Ui.Stack(Word(s.Item.Label, 27, true, 520));
                if (note is { Length: > 0 }) words.Children.Add(Quiet(note, 520));
                foreach (FrameworkElement w in words.Children) w.HorizontalAlignment = HorizontalAlignment.Left;
                words.VerticalAlignment = VerticalAlignment.Center;
                var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (s.Draw is not null || s.Item.Icon is not null) line.Children.Add(Icon(32).Margin(0, 0, 14, 0));
                line.Children.Add(words);
                (inside, pad) = (line, new Thickness(24, 14, 26, 14));
                break;
            case SpotKind.Emoji:
                var picture = Centre(Icon(44));
                (inside, wide, pad) = (picture, 98, new Thickness(0, 14, 0, 14));
                break;
            case SpotKind.Picture:
                (inside, wide, pad) = (Ui.Stack(Icon(80), Word(s.Item.Label, 24, false, 200).Margin(0, 8, 0, 0)), 216, new Thickness(6, 6, 6, 8));
                if (note is { Length: > 0 }) ((StackPanel)inside).Children.Add(Quiet(note, 200));
                break;
            default:
                var tile = Ui.Stack(Centre(Icon(46)), Word(s.Item.Label, 24, false, s.Kind == SpotKind.Face ? 152 : 216).Margin(0, 10, 0, 0));
                if (note is { Length: > 0 }) tile.Children.Add(Quiet(note, 168));
                (inside, wide) = (tile, s.Kind == SpotKind.Face ? 160 : double.NaN);
                pad = s.Kind == SpotKind.Face ? new Thickness(4, 14, 4, 12) : new Thickness(12, 14, 12, 12);
                break;
        }
        var all = new Grid { Children = { inside } };
        if (s.Count > 0) all.Children.Add(Sign(Line(s.Count > 9 ? "9+" : $"{s.Count}", 17, Ui.OnAccent, true).Margin(6, 0, 6, 0)));
        if (key > 0) all.Children.Add(new Border { Child = Line($"{key}", 17, Ui.Dim, true), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 10, -6) });
        var plain = s.Kind is SpotKind.Tile or SpotKind.Button or SpotKind.Emoji ? Soft : Brushes.Transparent;
        var box = new Border { Child = all, Width = wide, Padding = pad, MinWidth = s.Kind == SpotKind.Tile ? 186 : 0, CornerRadius = new CornerRadius(round), Background = plain, Margin = new Thickness(6, 0, 6, 0), MinHeight = s.Kind is SpotKind.Button or SpotKind.Emoji ? 96 : 0, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Stretch };
        System.Windows.Automation.AutomationProperties.SetName(box, s.Item.Label);
        box.MouseMove += (_, e) =>
        {
            // Something that comes up under a mouse that nobody moves is not pointed at.
            var at = e.GetPosition(this);
            var moved = _mouse is { } was && was != at;
            _mouse = at;
            if (moved && !Pointer.Hidden) Point(box);
        };
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (Point(box)) { Sounds.Play(Cue.Select); Press(); } };
        // White under a picture, whose colours have their own say, and gold under everything that is drawn in one colour.
        return new(s, box, on =>
        {
            box.Background = !on ? plain : s.Kind is SpotKind.Picture or SpotKind.Face ? Brushes.White : Gold;
            foreach (var ink in inks) ink(on ? Ui.OnAccent : Ui.Text);
        });
    }

    private bool Point(Border box)
    {
        for (var r = 0; r < _rows.Count; r++)
            if (_rows[r].FindIndex(s => s.Box == box) is >= 0 and var i)
            {
                if (_in != (r, i)) { _in = (r, i); Paint(); }
                return true;
            }
        return false;
    }

    private void Paint()
    {
        for (var i = 0; i < _items.Count; i++) _items[i].Paint(i == _at && _in is null && _cardShown, i == _at);
        for (var r = 0; r < _rows.Count; r++) for (var i = 0; i < _rows[r].Count; i++) _rows[r][i].Paint(_in == (r, i));
        Moved?.Invoke();
    }

    // ---- Moving in it ----

    /// <summary>To this part of the bar.</summary>
    /// <returns>False when there is none like that now.</returns>
    public bool To(string id, bool moving = true)
    {
        if (_all.FindIndex(s => s.Id == id) is not (>= 0 and var i)) return false;
        if (i != _at || _above is not null) Show(i, moving);
        First();
        return true;
    }

    private void Show(int index, bool moving = true)
    {
        DropAside();
        var way = Math.Sign(index - _at);
        (_at, _in) = (index, null);
        FillCard();
        Paint();
        if (!moving) return;
        Ui.Animate(_cardMove, TranslateTransform.XProperty, 0, 220, way * 36);
        Ui.Animate(_inside, OpacityProperty, 1, 180, 0.2);
    }

    /// <summary>What most would want now has the highlight, if there is such a thing.</summary>
    private void First()
    {
        _in = null;
        var row = _rows.FindIndex(r => r.Any(s => s.Of.First));
        if (row >= 0) _in = (row, _rows[row].FindIndex(s => s.Of.First));
        Paint();
    }

    /// <summary>The highlight on the line with this name, wherever that is.</summary>
    public bool Find(string label)
    {
        foreach (var at in Enumerable.Range(0, _all.Count).OrderBy(i => i != _at).ToList())
        {
            if (!_all[at].Card().Rows.Any(r => r.Any(s => s.Item.Label == label))) continue;
            if (at != _at) Show(at, false);
            var row = _rows.FindIndex(r => r.Any(s => s.Of.Item.Label == label));
            if (row < 0) return false;
            _in = (row, _rows[row].FindIndex(s => s.Of.Item.Label == label));
            Paint();
            return true;
        }
        return false;
    }

    /// <summary>Another card in place of this one, until Back.</summary>
    /// <param name="gone">After it, however it goes.</param>
    public void Over(Func<BarCard> card, Action? gone)
    {
        DropAside();
        (_above, _in) = ((card, gone), null);
        FillCard();
        if (_rows.Count > 0) _in = (0, 0);
        Paint();
        Ui.Animate(_inside, OpacityProperty, 1, 200, 0);
    }

    /// <summary>Back to the card that belongs here. False when it is that already.</summary>
    public bool Back()
    {
        if (_above is null) return false;
        DropAside();
        _in = null;
        FillCard();
        Paint();
        return true;
    }

    internal void DropAside() { var gone = _above?.Gone; _above = null; gone?.Invoke(); }

    private void Press()
    {
        if (_in is { } at) { _choose(_rows[at.Row][at.At].Of.Item); return; }
        if (_all[_at].Do is { } act) _choose(act); else Enter();
    }

    /// <summary>From the bar up into the card: to its lowest row, right over where one was.</summary>
    private void Enter()
    {
        if (_rows.Count == 0) return;
        _in = (_rows.Count - 1, Nearest(_rows[^1], X(_items[_at].Box)));
        Paint();
    }

    private double X(FrameworkElement e) => e.IsDescendantOf(this) ? e.TranslatePoint(new(e.ActualWidth / 2, 0), this).X : 0;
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
        else if (key is Nav.Left or Nav.Right) _in = (at.Row, Math.Clamp(at.At + (key == Nav.Left ? -1 : 1), 0, _rows[at.Row].Count - 1));
        else if (key is Nav.Up or Nav.Down)
        {
            var row = at.Row + (key == Nav.Up ? -1 : 1);
            if (row >= _rows.Count) { if (_above is null) _in = null; }
            else if (row >= 0) _in = (row, Nearest(_rows[row], X(_rows[at.Row][at.At].Box)));
        }
        if ((_at, _in) == was) return;
        Sounds.Play(Cue.Move);
        Paint();
    }

    /// <summary>A digit sends the emoji that has that number.</summary>
    public bool OnDigit(int digit)
    {
        var all = _rows.SelectMany(r => r).Where(s => s.Of.Kind == SpotKind.Emoji).ToList();
        if (!_cardShown || digit < 1 || digit > all.Count) return false;
        Sounds.Play(Cue.Select);
        _choose(all[digit - 1].Of.Item);
        return true;
    }

    /// <summary>The bar comes up from below, and the card just after it.</summary>
    public void Arrive()
    {
        foreach (var (plate, wait, from) in new[] { (_bar, 0, 70.0), (_card, 60, 46.0) })
        {
            var move = new TranslateTransform();
            plate.RenderTransform = plate == _card ? new TransformGroup { Children = { _cardMove, move } } : move;
            Ui.Move(move, TranslateTransform.YProperty, 0, 340, wait, from);
        }
    }

    public string Describe() => $"bar {string.Join(",", _all.Select(s => s.Id))} at={Section} card=[{string.Join(" / ", _rows.Select(r => string.Join(", ", r.Select(s => s.Of.Item.Label))))}] on={Selected?.Label ?? "(bar)"}";

    private static SolidColorBrush Solid(byte a, byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromArgb(a, r, g, b)); s.Freeze(); return s; }
    private static LinearGradientBrush Shine() { var g = new LinearGradientBrush(Color.FromRgb(0xF7, 0xBC, 0x35), Color.FromRgb(0xE2, 0x98, 0x08), 90); g.Freeze(); return g; }
}
