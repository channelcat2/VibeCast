using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The party as the menu shows it: who is in it, the way to what it watches, and its queue. What is chosen acts like a line of the menu.</summary>
/// <param name="Side">Small buttons beside the party, with a number on them where something waits.</param>
/// <param name="Now">What it has on, while that is not what this one sees.</param>
/// <param name="Queue">Null while nothing is in it.</param>
internal sealed record PartyLines(IReadOnlyList<Person> Crowd, MenuItem Party, IReadOnlyList<(MenuItem Item, int Count)> Side, (MenuItem Item, PartyItem Of)? Now, MenuItem? Queue, IReadOnlyList<(MenuItem Item, PartyItem Of)> Next);

/// <summary>The party and its queue above the lines of the menu. Up and Down go from row to row, Left and Right along one.</summary>
internal sealed class MenuParty : Border
{
    private const double Pad = 8, Gap = 6, PartyHigh = 66, NowHigh = 60, QueueHigh = 92, QueueWide = 118, SideWide = 78, PictureWide = 104, PictureHigh = 58.5;
    private const int Most = 30;
    private static readonly Brush Back = Clear(0x16), Button = Clear(0x12);
    private static Brush Clear(byte a) { var b = new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)); b.Freeze(); return b; }

    /// <param name="Paint">Shows whether the highlight is on it.</param>
    private sealed record Spot(string Id, MenuItem Item, Border Box, Action<bool> Paint);

    private readonly IShell _shell;
    private readonly Func<PartyLines?> _lines;
    private readonly Action<MenuItem> _choose;
    private readonly double _inner;
    private readonly StackPanel _all = new();
    private readonly CancellationTokenSource _gone = new();
    private readonly Dictionary<string, Grid> _pictures = [];
    private readonly TextBlock _title = Ui.Label("", 17, Ui.Dim);
    private readonly TranslateTransform _slide = new();
    private List<List<Spot>> _rows = [];
    private string? _built;
    private (int Row, int At) _at;
    private bool _active;
    private double _along;

    /// <summary>The pointer went to something in it.</summary>
    public event Action? Pointed;
    /// <summary>Another one is highlighted.</summary>
    public event Action? Moved;
    /// <summary>How much room it takes, with what is under it. None without a party.</summary>
    public double High { get; private set; }

    public MenuParty(IShell shell, double width, Func<PartyLines?> lines, Action<MenuItem> choose)
    {
        (_shell, _lines, _choose, _inner) = (shell, lines, choose, width - 2 * Pad);
        (Background, CornerRadius, Padding, Child) = (Back, new CornerRadius(18), new Thickness(Pad), _all);
        (_title.TextWrapping, _title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        Fill();
    }

    /// <summary>Its pictures need not come any more.</summary>
    public void End() => _gone.Cancel();

    public bool Active
    {
        get => _active;
        set { if (_active != value) { _active = value; Paint(); } }
    }

    public MenuItem? Selected => Focused?.Item;
    /// <summary>What is highlighted, to come back to it.</summary>
    public string? Place { get => _active ? Focused?.Id : null; set { if (value is not null) Find(value); } }
    private Spot? Focused => _at.Row < _rows.Count && _at.At < _rows[_at.Row].Count ? _rows[_at.Row][_at.At] : null;

    /// <summary>Shows how the party is now. True when it takes more or less room than before.</summary>
    public bool Fill()
    {
        var lines = _lines();
        var state = lines is null ? "" : string.Join('|', [$"{string.Join(',', lines.Crowd)}", lines.Party.Value?.Invoke() ?? "", .. lines.Side.Select(s => $"{s.Item.Label} {s.Count}"),
            $"{lines.Now?.Item.Label} {lines.Now?.Of}", lines.Queue?.Value?.Invoke() ?? "", .. lines.Next.Select(n => $"{n.Of} {n.Item.Help}")]);
        if (state == _built) return false;
        _built = state;
        var (was, before) = (Focused?.Id, High);
        foreach (var p in _pictures.Values) (p.Parent as Panel)?.Children.Remove(p);
        _all.Children.Clear();
        _rows = [];
        High = 0;
        if (lines is not null)
        {
            Row(PartyRow(lines), PartyHigh);
            if (lines.Now is { } now) Row(NowRow(now.Item, now.Of), NowHigh);
            if (lines.Queue is { } queue) Row(QueueRow(queue, lines.Next), QueueHigh);
            High += 2 * Pad - Gap + 12;
        }
        Visibility = lines is null ? Visibility.Collapsed : Visibility.Visible;
        Margin = new Thickness(0, 0, 0, lines is null ? 0 : 12);
        Height = lines is null ? 0 : High - 12;
        foreach (var gone in _pictures.Keys.Except(lines is null ? [] : lines.Next.Select(n => n.Of.Id).Append(lines.Now is { } on ? "now/" + on.Of.Id : "")).ToList()) _pictures.Remove(gone);
        // What was taken out of the queue leaves the highlight on the one that took its place.
        if (was is null || !Find(was)) _at = (Math.Clamp(_at.Row, 0, Math.Max(0, _rows.Count - 1)), 0) is var (row, _) && row < _rows.Count ? (row, Math.Clamp(_at.At, 0, _rows[row].Count - 1)) : (0, 0);
        Paint(false);
        return High != before;

        void Row((FrameworkElement What, List<Spot> Spots) row, double high)
        {
            row.What.Height = high;
            row.What.Margin = new Thickness(0, 0, 0, Gap);
            _all.Children.Add(row.What);
            _rows.Add(row.Spots);
            High += high + Gap;
        }
    }

    private bool Find(string id)
    {
        var row = _rows.FindIndex(r => r.Any(s => s.Id == id));
        if (row >= 0) _at = (row, _rows[row].FindIndex(s => s.Id == id));
        return row >= 0;
    }

    // ---- What is in it ----

    private (FrameworkElement, List<Spot>) PartyRow(PartyLines lines)
    {
        var line = new DockPanel();
        var spots = new List<Spot>();
        foreach (var (item, count) in lines.Side.Reverse())
        {
            var icon = MenuIcons.Draw(item.Icon!, 27, Ui.Text);
            var label = One(item.Label, 15);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var body = new Grid { Children = { Middle(Ui.Stack(Middle(icon), label.Margin(0, 3, 0, 0))) } };
            if (count > 0)
            {
                var number = Middle(One(count > 9 ? "9+" : $"{count}", 14, Ui.OnAccent));
                body.Children.Add(new Border { Background = Ui.Accent, CornerRadius = new CornerRadius(11), MinWidth = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 12, 0), Child = number });
            }
            var spot = Make("side/" + item.Label, item, body, on => (icon.Stroke, label.Foreground) = (on ? Ui.OnAccent : Ui.Text, on ? Ui.OnAccent : Ui.Dim));
            (spot.Box.Width, spot.Box.Margin) = (SideWide, new Thickness(Gap, 0, 0, 0));
            DockPanel.SetDock(spot.Box, Dock.Right);
            line.Children.Add(spot.Box);
            spots.Insert(0, spot);
        }
        var (name, detail) = (One(lines.Party.Label, 22), One(lines.Party.Value?.Invoke() ?? "", 17, Ui.Dim, false));
        var faces = PartyLook.Circle(lines.Crowd, 40, 3);
        DockPanel.SetDock(faces, Dock.Left);
        var words = Ui.Stack(name, detail);
        words.VerticalAlignment = VerticalAlignment.Center;
        var party = Make("party", lines.Party, new DockPanel { Margin = new Thickness(10, 0, 8, 0), Children = { faces, words.Margin(12, 0, 0, 2) } }, on => (name.Foreground, detail.Foreground) = (on ? Ui.OnAccent : Ui.Text, on ? Ui.OnAccent : Ui.Dim));
        line.Children.Add(party.Box);
        return (line, [party, .. spots]);
    }

    private (FrameworkElement, List<Spot>) NowRow(MenuItem item, PartyItem of)
    {
        var picture = Picture("now/" + of.Id, of, 80, 45);
        picture.VerticalAlignment = VerticalAlignment.Center;
        var icon = MenuIcons.Draw(item.Icon!, 27, Ui.Text);
        var (name, detail) = (One(item.Label, 21), One(of.Title, 17, Ui.Dim, false));
        var words = Ui.Stack(name, detail);
        words.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(picture, Dock.Left);
        DockPanel.SetDock(icon, Dock.Right);
        var spot = Make("now", item, new DockPanel { Margin = new Thickness(8, 0, 18, 0), Children = { picture, icon, words.Margin(14, 0, 10, 2) } }, on =>
        {
            icon.Stroke = name.Foreground = on ? Ui.OnAccent : Ui.Text;
            detail.Foreground = on ? Ui.OnAccent : Ui.Dim;
        });
        return (spot.Box, [spot]);
    }

    private (FrameworkElement, List<Spot>) QueueRow(MenuItem item, IReadOnlyList<(MenuItem Item, PartyItem Of)> next)
    {
        var icon = MenuIcons.Draw(item.Icon!, 28, Ui.Text);
        var (name, count) = (One(item.Label, 20), One(item.Value?.Invoke() ?? "", 16, Ui.Dim, false));
        name.HorizontalAlignment = count.HorizontalAlignment = HorizontalAlignment.Center;
        var queue = Make("queue", item, Middle(Ui.Stack(Middle(icon), name.Margin(0, 3, 0, 0), count)), on =>
        {
            icon.Stroke = name.Foreground = on ? Ui.OnAccent : Ui.Text;
            count.Foreground = on ? Ui.OnAccent : Ui.Dim;
        });
        queue.Box.Width = QueueWide;
        DockPanel.SetDock(queue.Box, Dock.Left);

        var strip = new StackPanel { Orientation = Orientation.Horizontal, RenderTransform = _slide };
        var spots = new List<Spot> { queue };
        foreach (var (what, of) in next.Take(Most))
        {
            var ring = new Border { BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(12), BorderBrush = Brushes.Transparent, IsHitTestVisible = false };
            var spot = Make("next/" + of.Id, what, new Grid { Children = { Picture(of.Id, of, PictureWide, PictureHigh).Margin(4, 4, 4, 4), ring } }, on => ring.BorderBrush = on ? Brushes.White : Brushes.Transparent, false);
            (spot.Box.Width, spot.Box.Height) = (PictureWide + 8, PictureHigh + 8);
            strip.Children.Add(spot.Box);
            spots.Add(spot);
        }
        var wide = _inner - QueueWide - Gap;
        var view = new Canvas { Width = wide, Height = PictureHigh + 8, ClipToBounds = true, Children = { strip } };
        _title.MaxWidth = wide - 12;
        (_title.Parent as Panel)?.Children.Remove(_title);
        return (new DockPanel { Children = { queue.Box, Ui.Stack(view, _title.Margin(6, 0, 0, 0)).Margin(Gap, 0, 0, 0) } }, spots);
    }

    private Grid Picture(string id, PartyItem of, double wide, double high)
    {
        if (!_pictures.TryGetValue(id, out var p)) _pictures[id] = p = PartyLook.Thumb(_shell, of, wide, high, 9, _gone.Token);
        (p.Parent as Panel)?.Children.Remove(p);
        return p;
    }

    private static TextBlock One(string text, double size, Brush? colour = null, bool bold = true)
    {
        var t = Ui.Label(text, size, colour, bold);
        (t.TextWrapping, t.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        return t;
    }

    private static T Middle<T>(T e) where T : FrameworkElement { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    private Spot Make(string id, MenuItem item, FrameworkElement body, Action<bool> paint, bool filled = true)
    {
        var box = new Border { CornerRadius = new CornerRadius(14), Background = filled ? Button : Brushes.Transparent, Cursor = Cursors.Hand, Child = body };
        var spot = new Spot(id, item, box, on => { if (filled) box.Background = on ? Ui.Accent : Button; paint(on); });
        box.MouseMove += (_, _) =>
        {
            if (_active && Focused == spot) return;
            Find(id);
            Pointed?.Invoke();
            Paint(false); // It must not slide away under the pointer.
            Moved?.Invoke();
        };
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; Find(id); Pointed?.Invoke(); _choose(item); };
        return spot;
    }

    // ---- Moving ----

    /// <summary>The highlight comes in from above or below.</summary>
    public void Enter(bool above)
    {
        _at = (above ? 0 : Math.Max(0, _rows.Count - 1), 0);
        Active = true;
        Paint();
    }

    /// <summary>False when the key leads out of it.</summary>
    public bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Select:
                if (Selected is { } item) _choose(item);
                return true;
            case Nav.Up or Nav.Down:
                var row = _at.Row + (key == Nav.Up ? -1 : 1);
                if (row < 0 || row >= _rows.Count) return false;
                _at = (row, 0);
                break;
            case Nav.Left or Nav.Right:
                var to = _at.At + (key == Nav.Left ? -1 : 1);
                if (_at.Row >= _rows.Count || to < 0 || to >= _rows[_at.Row].Count) return true;
                _at.At = to;
                break;
            default: return true;
        }
        Sounds.Play(Cue.Move);
        Paint();
        Moved?.Invoke();
        return true;
    }

    private void Paint(bool follow = true)
    {
        var on = _active ? Focused : null;
        foreach (var s in _rows.SelectMany(r => r)) s.Paint(s == on);
        if (_rows.LastOrDefault() is not [{ Id: "queue" }, .. var next]) return;
        var at = on is null ? -1 : next.IndexOf(on);
        _title.Text = at >= 0 ? next[at].Item.Label : next.Count > 0 ? $"Next: {next[0].Item.Label}" : "";
        _title.Foreground = at >= 0 ? Ui.Text : Ui.Dim;
        var (wide, view) = (next.Count * (PictureWide + 8), _inner - QueueWide - Gap);
        if (follow) _along = Math.Max(0, at) * (PictureWide + 8) - (view - PictureWide - 8) / 2;
        _along = Math.Clamp(_along, 0, Math.Max(0, wide - view));
        Ui.Animate(_slide, TranslateTransform.XProperty, -_along, 200);
    }

    /// <summary>For checks.</summary>
    internal string Describe() => $"{(_active ? "on" : "off")}:{Focused?.Id} rows={string.Join('/', _rows.Select(r => string.Join(',', r.Select(s => s.Item.Label))))} high={High}";
}
