using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Rows of things below each other, of which one has the focus. Those above it are gone, and the next one looks out from below.</summary>
internal sealed class AnimeRows : Canvas
{
    private sealed class Line(string id)
    {
        public readonly string Id = id;
        public required GlideRow Row { get; init; }
        public required FrameworkElement All { get; init; }
        public readonly TranslateTransform Move = new();
        public double High;
    }

    private const double Head = 52, Gap = 30, Side = 76;
    private readonly List<Line> _lines = [];
    private readonly Spring _at = new(12, rest: 0.05);
    private readonly Movement _movement;
    private readonly TitleColours _colours;
    private readonly CancellationTokenSource _gone = new();
    private bool _active = true, _touched;

    public int Index { get; private set; }
    public int Count => _lines.Count;
    public GlideRow? Row => Index < _lines.Count ? _lines[Index].Row : null;
    public GlideItem? Current => Row?.Current;
    public string? Id => Index < _lines.Count ? _lines[Index].Id : null;
    /// <summary>The focus went to another row.</summary>
    public event Action? Moved;

    public AnimeRows(TitleColours colours)
    {
        _colours = colours;
        _movement = new(Step);
        Unloaded += (_, _) => _movement.Stop();
        Loaded += (_, _) => _movement.Start();
    }

    public void Close() => _gone.Cancel();

    /// <summary>Changes to these rows. The focus stays on the title it was on, or at the top as long as nobody pressed anything.</summary>
    public void Set(IEnumerable<(string Id, string? Title, double High, double Gap, IReadOnlyList<GlideItem> Items)> rows)
    {
        var (row, item) = _touched ? (Id, Current?.Key) : (null, null);
        foreach (var l in _lines) l.Row.Active = false;
        Children.Clear();
        _lines.Clear();
        foreach (var (id, title, high, gap, items) in rows)
        {
            var line = new GlideRow(gap, 0) { Light = Brushes.Transparent, Height = high };
            line.Set(items);
            var words = Ui.Label(title ?? "", 27, bold: true);
            TextOptions.SetTextHintingMode(words, TextHintingMode.Animated);
            var mark = new System.Windows.Shapes.Path { Data = Slants.Panel(15, 25, 2), Fill = _colours.Accent, Margin = new Thickness(0, 8, 11, 0), VerticalAlignment = VerticalAlignment.Top };
            var all = new StackPanel { Children = { line } };
            if (title is not null) all.Children.Insert(0, new StackPanel { Orientation = Orientation.Horizontal, Height = Head, Children = { mark, words } });
            var l = new Line(id) { Row = line, All = all, High = high + (title is null ? 0 : Head) + Gap };
            all.RenderTransform = l.Move;
            SetLeft(all, Side);
            line.Pointed += () => { _touched = true; Go(_lines.IndexOf(l), false); };
            _lines.Add(l);
            Children.Add(all);
        }
        Index = Math.Max(0, _lines.FindIndex(l => l.Id == row));
        if (item is not null && _lines.Count > 0 && _lines[Index].Id == row && _lines[Index].Row.Items.ToList().FindIndex(i => i.Key == item) is >= 0 and var k) _lines[Index].Row.Focus(k);
        Fit();
        _at.Jump(Top(Index));
        Put();
        Go(Index, false);
    }

    protected override Size ArrangeOverride(Size size) { Fit(); return base.ArrangeOverride(size); }
    private void Fit() { foreach (var l in _lines) l.All.Width = Math.Max(0, ActualWidth - Side); }
    private double Top(int index) => _lines.Take(index).Sum(l => l.High);

    public bool Active { get => _active; set { _active = value; if (Row is { } r) r.Active = value; } }

    private void Go(int index, bool sound = true)
    {
        if (index < 0 || index >= _lines.Count) return;
        var other = index != Index;
        Index = index;
        for (var i = 0; i < _lines.Count; i++)
        {
            _lines[i].Row.Active = _active && i == index;
            if (Math.Abs(i - index) <= 1) foreach (var c in _lines[i].Row.Items.OfType<AnimeCard>()) c.Load(_gone.Token);
        }
        _at.Goal = Top(index);
        _movement.Start();
        if (sound && other) Sounds.Play(Cue.Move);
        if (other) Moved?.Invoke();
    }

    private bool Step(double gone) { _at.Step(gone); Put(); return !_at.Resting; }

    private void Put()
    {
        var y = -_at.Value;
        foreach (var l in _lines)
        {
            l.Move.Y = y;
            // A row above fades while it leaves, and those further down wait half lit.
            var shows = y < 0 ? 1 + y / (l.High * 0.55) : 1 - 0.5 * Math.Min(1, y / l.High);
            l.All.Opacity = Math.Clamp(shows, 0, 1);
            l.All.Visibility = l.All.Opacity > 0.01 && y < 700 ? Visibility.Visible : Visibility.Hidden;
            y += l.High;
        }
    }

    public bool OnNav(Nav key)
    {
        _touched = true;
        switch (key)
        {
            case Nav.Up when Index > 0: Go(Index - 1); return true;
            case Nav.Down when Index < _lines.Count - 1: Go(Index + 1); return true;
            case Nav.Up or Nav.Down: return key == Nav.Down;
            case Nav.PageUp or Nav.PageDown when Row is { } r: r.Focus(r.Index + (key == Nav.PageUp ? -5 : 5)); return true;
            case Nav.Left or Nav.Right or Nav.Select: Row?.OnNav(key); return true;
        }
        return false;
    }

    /// <summary>The wheel of a mouse.</summary>
    public void Wheel(Nav way)
    {
        _touched = true;
        if (way is Nav.Left or Nav.Right) Row?.OnNav(way);
        else Go(Math.Clamp(Index + (way == Nav.Up ? -1 : 1), 0, Math.Max(0, _lines.Count - 1)));
    }
}
