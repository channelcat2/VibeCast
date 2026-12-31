using System.Windows;
using VibeCast.Core;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast;

public enum Then
{
    /// <summary>Close the menu, then act.</summary>
    Close,
    /// <summary>The same, but the film or page under the menu is going away, so do not return to it first.</summary>
    Leave,
    /// <summary>The action shows another menu in place of this one.</summary>
    Open,
    /// <summary>Act, and leave the menu where it is.</summary>
    Stay,
}

/// <summary>One line of a menu. A current one is the choice in use.</summary>
public sealed record MenuItem(string Label, Action Do, Then Then = Then.Close, bool Current = false)
{
    /// <summary>A drawing from <see cref="MenuIcons"/>.</summary>
    public string? Icon { get; init; }
    /// <summary>Drawn instead of the icon where the lines are tiles, such as somebody's character. It is made anew whenever the key is another.</summary>
    internal Func<double, FrameworkElement>? Face { get; init; }
    internal string FaceKey { get; init; } = "";
    /// <summary>What it is set to now, shown at the right.</summary>
    public Func<string>? Value { get; init; }
    /// <summary>Draws a bar along the bottom, from 0 to 1. None while it is null.</summary>
    public Func<double?>? Progress { get; init; }
    /// <summary>Makes it a switch.</summary>
    public Func<bool>? On { get; init; }
    /// <summary>A list this line leads to. Back returns from it.</summary>
    public Func<IEnumerable<MenuItem>>? Sub { get; init; }
    /// <summary>Left and Right change the value, with -1 and 1.</summary>
    public Action<int>? Adjust { get; init; }
    /// <summary>Draws a slider from 0 to 1, which a mouse can move with <see cref="Slide"/>. The wheel over it does the same as Left and Right.</summary>
    internal Func<double>? Level { get; init; }
    internal Action<double>? Slide { get; init; }
    /// <summary>Left and Right move the line itself up and down its list, with -1 and 1. So does dragging it. False when it can't go there.</summary>
    internal Func<int, bool>? Shift { get; init; }
    /// <summary>A sentence about it, shown while it is highlighted.</summary>
    public string? Help { get; init; }
    /// <summary>One of several choices. Choosing it takes the mark off its neighbours.</summary>
    public bool Radio { get; init; }
    public bool IsHeading { get; init; }
    /// <summary>It changes the moving picture under the menu, so a list with it leaves that picture bright and covers little of it.</summary>
    internal bool Pictured { get; init; }
    /// <summary>Asks for a line of text in the place of the list. Nothing happens while it is null.</summary>
    internal Func<MenuWriting?>? Write { get; init; }
    /// <summary>In a menu with release notes beside it: whose notes are shown while this is highlighted. All of them when it is null.</summary>
    internal string? About { get; init; }
    /// <summary>With Then.Stay: how many lists it goes back once it is done.</summary>
    internal Func<int>? Backs { get; init; }
    /// <summary>With Then.Stay: the list has other lines once it is done, or the same ones in another order.</summary>
    internal bool Relists { get; init; }

    /// <summary>It has no effect now, and is only there to be seen.</summary>
    internal bool Faint { get; init; }

    public static MenuItem Heading(string text) => new(text, () => { }) { IsHeading = true };
}

/// <summary>What a line of a menu asks for. Start is offered: OK takes it, and the first letter replaces it. Done says what is wrong with the text, or null.</summary>
internal sealed record MenuWriting(string Help, string Start, Func<string, string?> Done)
{
    /// <summary>How many lists it goes back once it is done. The first is the keys themselves.</summary>
    public int Backs { get; init; } = 1;
    /// <summary>What stands there while nothing is written, what the last key says, and how long it may be. As for a name, unless said otherwise.</summary>
    public string Empty { get; init; } = "Name";
    public string Enter { get; init; } = "Save";
    public int? Most { get; init; }
}

/// <summary>Line drawings on a 24 by 24 square.</summary>
public static class MenuIcons
{
    public const string
        Hat = "M7 16.5V5.5H17V16.5M7 12.500H17M2.500 16.500C5 18.500 19 18.500 21.500 16.500", People = "M9 5A3.5 3.5 0 1 0 9 12A3.5 3.5 0 1 0 9 5M2.5 20C2.5 16.5 5.5 15 9 15S15.5 16.5 15.5 20M16 5.3A3.4 3.4 0 0 1 16 11.7M18 15.3C20.3 16 21.5 17.500 21.5 20",
        Person = "M12 4A4 4 0 1 0 12 12A4 4 0 1 0 12 4M4 21C4 17 8 15 12 15S20 17 20 21",
        Play = "M7 4.5L19 12 7 19.5Z", Pause = "M8 5V19M16 5V19", Stop = "M6 6H18V18H6Z", Restart = "M4 5V10H9M4.5 10A8 8 0 1 1 4.1 14",
        Subtitles = "M3 5H21V19H3ZM7 12H11M14 12H17M7 15.5H14M17 15.5H17.01", Tracks = "M4 10V14M8 6.5V17.5M12 9V15M16 4.5V19.5M20 10V14",
        Sound = "M4 9.5V14.5H8L13 19V5L8 9.5ZM16.5 9A4.2 4.2 0 0 1 16.5 15M19 6.5A8 8 0 0 1 19 17.5",
        About = "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M12 11V16.5M12 7.5V7.51", Next = "M5 5L14 12 5 19ZM18.5 5V19", Previous = "M19 5L10 12 19 19ZM5.5 5V19",
        Full = "M4 9V4H9M15 4H20V9M20 15V20H15M9 20H4V15", Exit = "M12 3V11M7 6A8 8 0 1 0 17 6", Home = "M4 11L12 4 20 11V20H15V14H9V20H4Z",
        Settings = "M4 7H13M18 7H20M15.5 4.7A2.3 2.3 0 1 0 15.5 9.3A2.3 2.3 0 1 0 15.5 4.7M4 17H6M11 17H20M8.5 14.7A2.3 2.3 0 1 0 8.5 19.3A2.3 2.3 0 1 0 8.5 14.7",
        Reload = "M20 5V10H15M19.5 10A8 8 0 1 0 19.9 14", Rows = "M3 5H14V12H3ZM17 5H21V12H17M3 16H14M3 19.5H9", Update = "M12 4V15M7 10.5L12 15.5 17 10.5M5 20H19",
        Sun = "M12 8A4 4 0 1 0 12 16A4 4 0 1 0 12 8M12 2.5V4.5M12 19.5V21.5M2.5 12H4.5M19.5 12H21.5M5.3 5.3L6.7 6.7M17.3 17.3L18.7 18.7M5.3 18.7L6.7 17.3M17.3 6.7L18.7 5.3",
        Clock = "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M12 7V12L15.5 14", Episodes = "M4 6H4.01M8.5 6H20M4 12H4.01M8.5 12H20M4 18H4.01M8.5 18H20",
        Check = "M5 12.5L10 17.5 19.5 7", Screen = "M3 5H21V16H3ZM9 20H15", Surround = "M12 10A2 2 0 1 0 12 14A2 2 0 1 0 12 10M8 8A5.6 5.6 0 0 0 8 16M16 8A5.6 5.6 0 0 1 16 16M5 5A10 10 0 0 0 5 19M19 5A10 10 0 0 1 19 19",
        Chip = "M7 7H17V17H7ZM10 3.5V7M14 3.5V7M10 17V20.5M14 17V20.5M3.5 10H7M3.5 14H7M17 10H20.5M17 14H20.5", Wifi = "M3 9.5A13 13 0 0 1 21 9.5M6.2 13A8.5 8.5 0 0 1 17.8 13M9.4 16.3A4 4 0 0 1 14.6 16.3M12 19.5V19.51",
        Skip = "M4 6L11 12 4 18ZM12.5 6L19.5 12 12.5 18Z", Remote = "M8 3H16V21H8ZM12 6.5V6.51M12 10A1.8 1.8 0 1 0 12 13.6A1.8 1.8 0 1 0 12 10M10.5 17.5H13.5", Mail = "M3 5.5H21V18.5H3ZM3.5 6.5L12 13 20.5 6.5",
        Bell = "M6 16V11A6 6 0 0 1 18 11V16L20 18H4ZM10 21H14", Film = "M4 4H20V20H4ZM8 4V20M16 4V20M4 12H20", Leave = "M14 4H5V20H14M10 12H21M17 8L21 12 17 16",
        Microphone = "M12 3A3 3 0 0 0 9 6V11A3 3 0 0 0 15 11V6A3 3 0 0 0 12 3M5.5 11A6.5 6.5 0 0 0 18.5 11M12 17.5V21", Plus = "M12 5V19M5 12H19",
        Muted = "M4 9.5V14.5H8L13 19V5L8 9.5ZM17 9.5L21 14.5M21 9.5L17 14.5", Throw = "M15 7A4 4 0 1 0 15 15A4 4 0 1 0 15 7M3 19C4 15 6 12.5 9 11.500M7 21C7.500 18.500 9 17 11 16",
        Minus = "M5 12H19", Receiver = "M3 6H21V17H3ZM5.5 17V19.5M18.5 17V19.5M8 9A2.5 2.5 0 1 0 8 14A2.5 2.5 0 1 0 8 9M13.5 10H18M13.5 13H18",
        Plugin = "M9 3V7M15 3V7M6 7H18V11A6 6 0 0 1 6 11ZM12 17V21", Pad = "M7.5 7H16.5A5.5 5.5 0 0 1 21.6 14.4L21 16.6A2.4 2.4 0 0 1 17 17.6L15 15H9L7 17.6A2.4 2.4 0 0 1 3 16.6L2.4 14.4A5.5 5.5 0 0 1 7.5 7M8 9.5V12.5M6.5 11H9.5M15.5 10H15.51M17.5 12H17.51",
        Folder = "M3 6H10L12 8.5H21V19H3Z", Trash = "M4 7H20M9 7V4H15V7M6.5 7L7.5 20H16.5L17.5 7", Save = "M5 4H16L20 8V20H4V4ZM8 4V9H15V4M8 20V14H16V20",
        Heart = "M12 20C5 15 3 11.500 3 8.500A4.500 4.500 0 0 1 12 6.500A4.500 4.500 0 0 1 21 8.500C21 11.500 19 15 12 20Z",
        Logo = "M6.9 12.4L12 20 17.1 12.4M7.24 8.22A12.7 12.7 0 0 1 16.76 8.22M6.01 5.16A16 16 0 0 1 17.99 5.16";

    public static Path Draw(string data, double size, Brush colour, double thickness = 2) => new()
    {
        Data = Geometry.Parse(data), Stroke = colour, StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round, Width = 24, Height = 24, LayoutTransform = new ScaleTransform(size / 24, size / 24), VerticalAlignment = VerticalAlignment.Center,
    };
}

/// <summary>
/// The lines of a menu, with one highlight that glides between them. The places are worked out here and everything that moves is a
/// transform, so a held button costs no layout. Used by the menus, the settings and the panel beside a film.
/// </summary>
public sealed class MenuList : Canvas
{
    private const double Gap = 2, HeadingHeight = 54;
    private static readonly Brush Soft = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255));

    private readonly double _rowHeight, _size;
    private readonly List<Row> _rows = [];
    private readonly Grid _all = new();
    private readonly StackPanel _lines = new();
    private readonly LookBorder _pill = new() { CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Top, Background = Theming.Lit, Lit = true };
    private readonly TranslateTransform _pillMove = new(), _scroll = new();
    private bool _active = true;
    private double _scrolled;

    /// <summary>How much of the highlight stays while the focus is elsewhere on the page.</summary>
    public double RestOpacity { get; init; }
    /// <summary>The highlight follows the pointer. Otherwise it takes a click.</summary>
    public bool FollowsPointer { get; init; } = true;

    public int Index { get; private set; }
    public double ContentHeight { get; private set; }
    /// <summary>A line was chosen, with OK or a click.</summary>
    public event Action<MenuItem>? Chosen;
    /// <summary>The highlight moved, or what it is on changed.</summary>
    public event Action<MenuItem>? Highlighted;
    /// <summary>The pointer went to a line.</summary>
    public event Action? Pointed;

    public MenuList(double rowHeight, double size)
    {
        (_rowHeight, _size) = (rowHeight, size);
        ClipToBounds = true;
        Background = Brushes.Transparent;
        _pill.Height = rowHeight;
        _pill.RenderTransform = _pillMove;
        _all.RenderTransform = _scroll;
        _all.Children.Add(_pill);
        _all.Children.Add(_lines);
        Children.Add(_all);
        SizeChanged += (_, e) =>
        {
            _all.Width = e.NewSize.Width;
            if (e.HeightChanged) Follow(false);
        };
        PreviewMouseMove += (_, e) =>
        {
            if (_grabbed is not { } row) return;
            var y = e.GetPosition(_lines).Y;
            var to = _rows.FindIndex(r => y >= r.Top && y < r.Top + r.Box.Height + Gap);
            if (to >= 0 && _rows[Index] != row) Focus(_rows.IndexOf(row), scroll: false);
            while (to >= 0 && to != Index && ShiftRow(Math.Sign(to - Index))) _carried = true;
            e.Handled = true; // The highlight stays on the line that is moved.
        };
        PreviewMouseLeftButtonUp += (_, e) => { e.Handled = _carried; (_grabbed, _carried) = (null, false); };
        MouseLeave += (_, _) => (_grabbed, _carried) = (null, false);
        MouseWheel += (_, e) => { e.Handled = true; Wheel(e.Delta, e.GetPosition(this)); };
    }

    private readonly WheelSteps _turns = new();
    private long _wheeled = -10_000; // When the wheel last moved the list.
    private double View => double.IsNaN(Height) ? ActualHeight : Height;
    private double Furthest => Math.Max(0, ContentHeight - View);
    /// <summary>There is more than fits.</summary>
    internal bool Scrolls => Furthest >= 1;
    /// <summary>How high it is best in so much room: all of it, or with the last line cut in half, for anybody sees then that more follows. A heading at the edge would look like the end.</summary>
    internal double Fits(double room) => ContentHeight <= room ? ContentHeight
        : _rows.Where(r => !r.Item.IsHeading).Select(r => r.Top + r.Box.Height * 0.55).LastOrDefault(at => at <= room, room);

    /// <summary>The wheel moves the lines under the pointer, and the highlight goes to the one that comes to lie there. In a list that fits it goes from line to line.</summary>
    private void Wheel(int delta, Point at)
    {
        if (_grabbed is not null || _rows.Count == 0) return;
        if (!FollowsPointer || !Scrolls)
        {
            for (var steps = _turns.Turn(delta, Environment.TickCount64); steps != 0; steps -= Math.Sign(steps)) OnNav(steps > 0 ? Nav.Up : Nav.Down);
            return;
        }
        Pointed?.Invoke();
        _wheeled = Environment.TickCount64;
        var to = Math.Clamp(_scrolled - delta / (double)WheelSteps.Notch * 2 * (_rowHeight + Gap), 0, Furthest);
        if (to == _scrolled) return;
        _scrolled = to;
        Glide(_scroll, -to, true, 220);
        var over = new Rect(0, 0, ActualWidth, View).Contains(at) ? _rows.FindIndex(r => at.Y + to < r.Top + r.Box.Height + Gap) : -1;
        if (over < 0)
        {
            // The pointer is beside it, so the highlight only stays in view.
            var (first, last) = (_rows.FindIndex(r => r.Top >= to), _rows.FindLastIndex(r => r.Top + r.Box.Height <= to + View));
            over = Math.Clamp(Index, Math.Max(0, first), Math.Max(Math.Max(0, first), last));
        }
        if (over != Index) Focus(over, scroll: false);
    }

    private Row? _grabbed;
    private bool _carried;

    private bool ShiftRow(int by)
    {
        var (from, to) = (Index, Index + by);
        if (to < 0 || to >= _rows.Count || _rows[to].Item.Shift is null || _rows[from].Item.Shift?.Invoke(by) != true) return false;
        var (a, b) = (_rows[from], _rows[to]);
        (_rows[from], _rows[to], a.Top, b.Top) = (b, a, b.Top, a.Top);
        _lines.Children.Remove(a.Box);
        _lines.Children.Insert(to, a.Box);
        Panel.SetZIndex(a.Box, 1);
        Panel.SetZIndex(b.Box, 0);
        foreach (var (row, way) in new[] { (a, -by), (b, by) })
        {
            var move = new TranslateTransform();
            row.Box.RenderTransform = move;
            Ui.Animate(move, TranslateTransform.YProperty, 0, 170, way * (_rowHeight + Gap));
        }
        Focus(to);
        return true;
    }

    public MenuItem? Selected => Index < _rows.Count ? _rows[Index].Item : null;
    public int Count => _rows.Count;
    public MenuItem this[int index] => _rows[index].Item;

    /// <summary>Whether the highlight is here, rather than somewhere else on the page.</summary>
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            Ui.Animate(_pill, OpacityProperty, value ? 1 : RestOpacity, 140);
            Paint();
        }
    }

    /// <summary>Shows these lines. Starts at the choice in use, or at <paramref name="index"/>.</summary>
    public void Fill(IEnumerable<MenuItem> items, int? index = null)
    {
        _rows.Clear();
        _lines.Children.Clear();
        double top = 0;
        foreach (var item in items)
        {
            var row = new Row(item, item.IsHeading ? HeadingHeight : _rowHeight, _size) { Top = top };
            top += row.Box.Height + Gap;
            row.Box.Margin = new Thickness(0, 0, 0, Gap);
            if (!item.IsHeading)
            {
                row.Box.MouseMove += (_, _) =>
                {
                    if (!FollowsPointer || Environment.TickCount64 - _wheeled < 300) return; // The lines are still on their way.
                    Pointed?.Invoke();
                    if (_rows.IndexOf(row) is var i && i >= 0 && i != Index) Focus(i, scroll: false);
                };
                if (item.Level is not null) Slides(row);
                if (item.Shift is not null) row.Box.MouseLeftButtonDown += (_, _) => _grabbed = row;
                row.Box.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (_rows.IndexOf(row) is not (>= 0 and var i)) return;
                    Pointed?.Invoke();
                    Focus(i, scroll: false);
                    Choose();
                };
            }
            _rows.Add(row);
            _lines.Children.Add(row.Box);
        }
        ContentHeight = Math.Max(0, top - Gap);
        _pill.Visibility = _rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _scrolled = 0;
        Index = 0;
        if (_rows.Count == 0) return;
        var start = index ?? Math.Max(0, _rows.FindIndex(r => r.Current && !r.Item.IsHeading));
        Focus(Math.Clamp(start, 0, _rows.Count - 1), moving: false);
    }

    /// <summary>The mouse moves the slider of a line. A click beside it chooses the line as usual.</summary>
    private void Slides(Row row)
    {
        var held = false;
        void To(MouseEventArgs e)
        {
            row.Item.Slide?.Invoke(row.SliderAt(e));
            Refresh();
        }
        row.Box.MouseLeftButtonDown += (_, e) =>
        {
            if (!row.OnSlider(e)) return;
            (held, e.Handled) = (true, true);
            row.Box.CaptureMouse();
            if (_rows.IndexOf(row) is var i && i >= 0) Focus(i, scroll: false);
            To(e);
        };
        row.Box.MouseMove += (_, e) => { if (held) To(e); };
        row.Box.LostMouseCapture += (_, _) => held = false;
        row.Box.MouseLeftButtonUp += (_, e) =>
        {
            if (!held) return;
            e.Handled = true;
            row.Box.ReleaseMouseCapture();
        };
        row.Box.MouseWheel += (_, e) =>
        {
            // In a long list it is for scrolling, also when a slider comes by. Only with the pointer on the slider itself it is for that.
            if (Scrolls && (Environment.TickCount64 - _wheeled < 1000 || !row.OnSlider(e))) return;
            e.Handled = true;
            var steps = _turns.Turn(e.Delta, Environment.TickCount64);
            if (steps == 0) return;
            row.Item.Adjust?.Invoke(Math.Sign(steps));
            Refresh();
        };
    }

    internal int IndexOf(string label) => _rows.FindIndex(r => !r.Item.IsHeading && r.Item.Label == label);

    /// <summary>The lines come in one after the other.</summary>
    public void Arrive(double from, int delay)
    {
        var first = Math.Max(0, _rows.FindIndex(r => r.Top + r.Box.Height > _scrolled));
        for (var i = first; i < Math.Min(_rows.Count, first + 12); i++)
        {
            var move = new TranslateTransform();
            _rows[i].Box.RenderTransform = move;
            Ui.Move(move, TranslateTransform.XProperty, 0, 340, delay + (i - first) * 24, from: from);
            Ui.Move(_rows[i].Box, OpacityProperty, 1, 240, delay + (i - first) * 24, from: 0);
        }
        if (_active) Ui.Move(_pill, OpacityProperty, 1, 240, delay + Math.Max(0, Index - first) * 24, from: 0);
    }

    /// <summary>Reads the values and switches again, and what is said about the highlighted line.</summary>
    public void Refresh()
    {
        Paint();
        if (Selected is { } item) Highlighted?.Invoke(item);
    }

    public void Focus(int index, bool moving = true, bool scroll = true)
    {
        if (_rows.Count == 0) return;
        if (_rows[index].Item.IsHeading) index = Next(index, 1) ?? Next(index, -1) ?? index;
        Index = index;
        Glide(_pillMove, _rows[index].Top, moving, 170);
        if (scroll) Follow(moving);
        Paint();
        Highlighted?.Invoke(_rows[index].Item);
    }

    private int? Next(int from, int by)
    {
        for (var i = from + by; i >= 0 && i < _rows.Count; i += by) if (!_rows[i].Item.IsHeading) return i;
        return null;
    }

    /// <summary>Keeps the highlight in view, with the line after it.</summary>
    private void Follow(bool moving)
    {
        var view = View;
        if (view <= 0 || Index >= _rows.Count) return;
        var (top, bottom) = (_rows[Index].Top, _rows[Index].Top + _rowHeight);
        var room = Math.Min(_rowHeight, Math.Max(0, (view - _rowHeight) / 2));
        var to = _scrolled;
        if (bottom + room > to + view) to = bottom + room - view;
        // The heading over the first line of a group comes along.
        var above = Index > 0 && _rows[Index - 1].Item.IsHeading ? HeadingHeight + Gap : room;
        if (top - above < to) to = top - above;
        _scrolled = Math.Clamp(to, 0, Math.Max(0, ContentHeight - view));
        Glide(_scroll, -_scrolled, moving, 220);
    }

    private static void Glide(TranslateTransform t, double to, bool moving, int ms)
    {
        if (moving) { Ui.Animate(t, TranslateTransform.YProperty, to, ms); return; }
        t.BeginAnimation(TranslateTransform.YProperty, null);
        t.Y = to;
    }

    /// <summary>Reads the values and switches again.</summary>
    public void Paint()
    {
        for (var i = 0; i < _rows.Count; i++) _rows[i].Paint(_active && i == Index);
    }

    private void Choose()
    {
        var row = _rows[Index];
        if (row.Item.Radio)
        {
            for (var i = Index; i >= 0 && _rows[i].Item.Radio; i--) _rows[i].Current = false;
            for (var i = Index; i < _rows.Count && _rows[i].Item.Radio; i++) _rows[i].Current = false;
            row.Current = true;
        }
        Chosen?.Invoke(row.Item);
        Paint();
    }

    /// <summary>False when the key has no use here, such as Up on the first line.</summary>
    public bool OnNav(Nav key)
    {
        if (_rows.Count == 0) return false;
        switch (key)
        {
            case Nav.Up or Nav.Down:
                if (Next(Index, key == Nav.Up ? -1 : 1) is not { } to) return false;
                Focus(to);
                Sounds.Play(Cue.Move);
                return true;
            case Nav.PageUp or Nav.PageDown:
                // From one group to the next, or far down a long list.
                var by = key == Nav.PageUp ? -1 : 1;
                var headings = Enumerable.Range(0, _rows.Count).Where(i => _rows[i].Item.IsHeading).ToList();
                var mine = headings.LastOrDefault(h => h < Index, -1);
                var target = headings.Count == 0 ? Index + by * 6
                    : by > 0 ? headings.FirstOrDefault(h => h > Index, _rows.Count - 2) + 1 : headings.LastOrDefault(h => h < mine, 0) + 1;
                Focus(Math.Clamp(target, 0, _rows.Count - 1));
                Sounds.Play(Cue.Move);
                return true;
            case Nav.Left or Nav.Right when _rows[Index].Item.Adjust is { } adjust:
                adjust(key == Nav.Left ? -1 : 1);
                _rows[Index].Nudge(key == Nav.Left ? -1 : 1);
                Sounds.Play(Cue.Move);
                Refresh();
                return true;
            case Nav.Left or Nav.Right when _rows[Index].Item.Shift is not null:
                if (ShiftRow(key == Nav.Left ? -1 : 1)) Sounds.Play(Cue.Move);
                return true;
            case Nav.Right when _rows[Index].Item.Sub is not null:
            case Nav.Select:
                Choose();
                return true;
        }
        return false;
    }

    private sealed class Row
    {
        public MenuItem Item { get; }
        public Grid Box { get; } = new() { Background = Brushes.Transparent, Cursor = Cursors.Hand };
        public double Top { get; set; }
        public bool Current { get; set; }

        private readonly Path? _icon, _mark;
        private readonly TextBlock _label;
        private readonly TextBlock? _value;
        private readonly Border? _track, _knob;
        private readonly TranslateTransform _knobMove = new(), _valueMove = new();
        private bool? _on;
        private readonly Grid? _bar;
        private readonly Rectangle? _barBack, _barFill;
        private readonly ScaleTransform _barSize = new(0, 1);
        private double _share;
        private readonly Grid? _slider;
        private readonly Border? _sliderBack, _sliderFill;
        private readonly Ellipse? _sliderKnob;
        private double SliderWidth => Math.Max(1, _slider!.ActualWidth - _sliderKnob!.Width);

        /// <summary>A little beyond its ends too, so that they are easy to reach.</summary>
        public bool OnSlider(MouseEventArgs e) => _slider is not null && e.GetPosition(_slider).X is var x && x > -10 && x < _slider.ActualWidth + 10;
        public double SliderAt(MouseEventArgs e) => Math.Clamp((e.GetPosition(_slider).X - _sliderKnob!.Width / 2) / SliderWidth, 0, 1);
        private void PlaceSlider()
        {
            var x = Math.Clamp(Item.Level!(), 0, 1) * SliderWidth;
            _sliderKnob!.Margin = new Thickness(x, 0, 0, 0);
            _sliderFill!.Width = x + _sliderKnob.Width / 2;
        }

        public Row(MenuItem item, double height, double size)
        {
            Item = item;
            Current = item.Current;
            Box.Height = height;
            _label = Ui.Label(item.Label, item.IsHeading ? size * 0.78 : size, item.IsHeading ? Theming.Dim : Ui.Text, true);
            _label.TextWrapping = TextWrapping.NoWrap;
            if (item.IsHeading)
            {
                _label.VerticalAlignment = VerticalAlignment.Bottom;
                Box.Cursor = null;
                Box.Children.Add(_label.Margin(18, 0, 0, 10));
                return;
            }
            Box.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Box.ColumnDefinitions.Add(new ColumnDefinition());
            Box.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Box.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (item.Icon is not null) Put(_icon = MenuIcons.Draw(item.Icon, size * 1.12, Theming.Dim).Margin(18, 0, 0, 0), 0);
            _label.VerticalAlignment = VerticalAlignment.Center;
            Put(_label.Margin(18, 0, 18, 3), 1);
            if (item.Value is not null)
            {
                _value = Ui.Label("", size * 0.88, Theming.Dim, maxWidth: size * 15);
                _value.TextWrapping = TextWrapping.NoWrap;
                _value.VerticalAlignment = VerticalAlignment.Center;
                _value.RenderTransform = _valueMove;
                Put(_value.Margin(0, 0, 18, 3), 2);
            }
            if (item.Level is not null)
            {
                var knob = size * 0.8;
                _sliderBack = new Border { Height = 6, CornerRadius = new CornerRadius(3), Opacity = 0.3 };
                _sliderFill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
                _sliderKnob = new Ellipse { Width = knob, Height = knob, HorizontalAlignment = HorizontalAlignment.Left };
                _slider = new Grid { Children = { _sliderBack, _sliderFill, _sliderKnob } };
                _slider.SizeChanged += (_, _) => PlaceSlider();
                _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); // With its margins.
                Put(_slider.Margin(_label.DesiredSize.Width + 6, 0, 14, 0), 1);
                if (_value is not null) (_value.MinWidth, _value.TextAlignment) = (size * 3.1, TextAlignment.Right); // So that the slider keeps its length.
            }
            if (item.On is not null)
            {
                var h = size * 1.12;
                _knob = new Border { Width = h - 8, Height = h - 8, CornerRadius = new CornerRadius(h / 2), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = _knobMove, Margin = new Thickness(2, 0, 0, 0) };
                _track = new Border { Width = h * 1.8, Height = h, CornerRadius = new CornerRadius(h / 2), BorderThickness = new Thickness(2), Child = _knob, VerticalAlignment = VerticalAlignment.Center };
                Put(_track.Margin(0, 0, 18, 0), 3);
            }
            else Put(_mark = MenuIcons.Draw(item.Sub is not null ? "M9.5 6L15.5 12 9.5 18" : MenuIcons.Check, size, Theming.Dim, 2.4).Margin(0, 0, 14, 0), 3);

            if (item.Progress is not null)
            {
                _barBack = new Rectangle { RadiusX = 2, RadiusY = 2, Opacity = 0.25 };
                _barFill = new Rectangle { RadiusX = 2, RadiusY = 2, RenderTransform = _barSize };
                _bar = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed, IsHitTestVisible = false, Children = { _barBack, _barFill } };
                Grid.SetColumnSpan(_bar, 4);
                Put(_bar.Margin(20, 0, 20, 6), 0);
            }

            void Put(UIElement e, int column) { Grid.SetColumn(e, column); Box.Children.Add(e); }
        }

        public void Paint(bool focused)
        {
            if (Item.IsHeading) return;
            // Not the whole line, which comes in with its own opacity.
            if (Item.Faint) foreach (UIElement part in Box.Children) part.Opacity = focused ? 0.6 : 0.4;
            _label.Foreground = focused ? Theming.OnAccent : Current ? Theming.Accent : Ui.Text;
            if (_icon is not null) _icon.Stroke = focused ? Theming.OnAccent : Current ? Theming.Accent : Theming.Dim;
            if (_value is not null)
            {
                var v = Item.Value!();
                _value.Text = focused && Item.Level is null && (Item.Adjust is not null || Item.Shift is not null) ? $"‹  {v}  ›" : v;
                _value.Foreground = focused ? Theming.OnAccent : Theming.Dim;
            }
            if (_mark is not null)
            {
                _mark.Visibility = Item.Sub is not null || Current ? Visibility.Visible : Visibility.Collapsed;
                _mark.Stroke = focused ? Theming.OnAccent : Current ? Theming.Accent : Theming.Dim;
            }
            if (_slider is not null)
            {
                _sliderBack!.Background = focused ? Theming.OnAccent : Ui.Text;
                _sliderFill!.Background = _sliderKnob!.Fill = focused ? Theming.OnAccent : Theming.Accent;
                PlaceSlider();
            }
            PaintBar(focused);
            if (_track is null || _knob is null) return;
            var on = Item.On!();
            _track.Background = on ? focused ? Theming.OnAccent : Theming.Accent : focused ? Brushes.Transparent : Soft;
            _track.BorderBrush = focused ? Theming.OnAccent : on ? Theming.Accent : Theming.Dim;
            _knob.Background = on ? focused ? Theming.Accent : Theming.OnAccent : focused ? Theming.OnAccent : Theming.Dim;
            if (_on == on) return;
            var to = on ? _track.Width - _knob.Width - 8 : 0;
            if (_on is null) _knobMove.X = to;
            else Ui.Move(_knobMove, TranslateTransform.XProperty, to, 260, ease: new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 });
            _on = on;
        }

        private void PaintBar(bool focused)
        {
            if (_bar is null || _barFill is null || _barBack is null) return;
            _barFill.Fill = _barBack.Fill = focused ? Theming.OnAccent : Theming.Accent;
            var share = Item.Progress!();
            var shown = _bar.Visibility == Visibility.Visible;
            if (share is not { } to)
            {
                if (!shown) return;
                _bar.Visibility = Visibility.Collapsed;
                _barFill.BeginAnimation(OpacityProperty, null);
                return;
            }
            if (!shown)
            {
                _bar.Visibility = Visibility.Visible;
                (_share, _barSize.ScaleX) = (0, 0);
                // Breathes, so it is seen to be alive where there is nothing to measure.
                var breath = new DoubleAnimation(1, 0.55, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Timeline.SetDesiredFrameRate(breath, 30);
                if (SystemParameters.ClientAreaAnimation) _barFill.BeginAnimation(OpacityProperty, breath);
            }
            if (to == _share) return;
            // At a steady pace until the next reading. A new start, with the whole version after the changes did not fit, does not run backwards.
            _barSize.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(to < _share ? 0 : 300)));
            _share = to;
        }

        /// <summary>The value gives way a little to the side it was pushed.</summary>
        public void Nudge(int way) => Ui.Move(_valueMove, TranslateTransform.XProperty, 0, 260, from: way * 14);
    }
}
