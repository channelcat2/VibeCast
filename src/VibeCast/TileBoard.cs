using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Landscape is for the episodes of one show. Wide is the same size, for films and episodes of any show.
/// Story is a poster with the ratings and the description beside it. Person is a round picture. Door is the large card of an app, see <see cref="PlexItem.Door"/>.</summary>
public enum TileShape { Poster, Landscape, Wide, Story, Person, Door }

public sealed class BoardRow(string? title, TileShape shape, int count, Func<int, PlexItem?> get)
{
    public string? Title => title;
    public TileShape Shape => shape;
    public int Count => count;
    public PlexItem? this[int i] => get(i);
    /// <summary>On a stage: how much further to the right the title in focus is than the first one, so that the one before it stays in sight.</summary>
    public double Peek { get; init; }
    /// <summary>What one can go on watching, from any service. Each title has the mark of its service, Plex too, and none has a rating.</summary>
    public bool Going { get; init; }
    /// <summary>On a stage: the posters stay posters in focus, for what has no wide picture.</summary>
    public bool Stays { get; init; }
    internal int Column;
    internal double ScrollX;
}

/// <summary>
/// Rows of artwork. Draws straight to visuals with no layout pass, keeps only what is near the screen,
/// and moves by animating a transform, so scrolling costs the same for 20 titles or 20,000.
/// </summary>
public sealed class TileBoard : FrameworkElement
{
    private const double Gap = 26, LabelHeight = 74, HeaderHeight = 56, RowGap = 26, Side = 70, Top = 16;
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly Typeface Regular = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface Bold = new(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Pen Ring = MakePen(Ui.Accent, 5);
    private static readonly Pen Tick = MakePen(Ui.OnAccent, 3);

    private static readonly Brush StoryBack = MakeGlass();

    /// <summary>What a poster becomes while it has the focus on a stage.</summary>
    private static readonly Size Wide = new(560, 315);
    private static readonly Size Episode = new(480, 270);
    private static readonly double Extra = Wide.Width - 210;

    private readonly ImageLoader _images;
    private readonly bool _grid, _stage;
    /// <summary>Posters of another size than usual, and nothing written under them, for a wall of many. The page says beside it what the one in focus is.</summary>
    internal Size? Wall { get; init; }
    private Size Poster => Wall ?? new(210, 315);
    private bool _still; // Nothing should move: the rows are new, or the window changed size.
    private readonly ContainerVisual _canvas = new();
    private readonly TranslateTransform _scroll = new();
    private readonly Dictionary<int, RowVisual> _live = [];
    private List<BoardRow> _rows = [];
    private double[] _tops = [0];
    private int _row;
    private double _targetY;
    private bool _active;
    /// <summary>What the frame around the title in focus is drawn with, for a page with a light of its own.</summary>
    internal Brush? RingBrush { get; init; }
    private Pen FocusRing => _focusRing ??= RingBrush is null ? Ring : new Pen(RingBrush, Ring.Thickness);
    private Pen? _focusRing;

    public event Action<PlexItem>? Activated;
    /// <summary>Another title has the focus, or the same one after the rows were replaced.</summary>
    public event Action? Moved;
    /// <summary>A right-click chose a title. Carries the place in the board.</summary>
    public event Action<PlexItem, Point>? MenuWanted;
    /// <summary>A click landed on the board while something else had the focus.</summary>
    public event Action? Clicked;
    /// <summary>The title that is under the mouse now, or null when none is any more.</summary>
    public event Action<PlexItem?>? Pointed;

    /// <param name="stage">Keeps the row in focus at the top and its title at the left, where the rows slide by, and opens a poster into a wide picture.</param>
    public TileBoard(ImageLoader images, bool grid, bool stage = false)
    {
        _stage = stage;
        _images = images;
        _grid = grid;
        _canvas.Transform = _scroll;
        AddVisualChild(_canvas);
        ClipToBounds = true;
        SizeChanged += (_, _) => { Clear(); Arrange(false); };
        Unloaded += (_, _) => { RatingMarks.Changed -= Rerate; Clear(); };
        Loaded += (_, _) => { RatingMarks.Changed -= Rerate; RatingMarks.Changed += Rerate; Arrange(false); };
    }

    private void Rerate() { if (!IsEmpty) Renew(); }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _canvas;
    internal static string Initials(string name) => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(n => n[0]));

    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

    private Size TileSize(TileShape s) => s switch
    {
        TileShape.Landscape or TileShape.Wide when _stage => Episode,
        TileShape.Person => new(168, 168),
        TileShape.Poster => Poster, TileShape.Story => new(690, 240), TileShape.Door => new(600, 230), _ => new(370, 208),
    };
    private double LabelsOf(TileShape s) => Wall is not null ? 0 : s is TileShape.Story or TileShape.Door ? 12 : LabelHeight;
    public int ColumnsFor(double width) => Math.Max(1, (int)((width - Side - (Wall is null ? Side : 10) + Gap) / (Poster.Width + Gap)));

    /// <summary>Space before the first tile of each row.</summary>
    public double Inset
    {
        get => _inset;
        set { if (_inset == value) return; _inset = value; Clear(); Arrange(false); }
    }
    private double _inset = Side;
    /// <summary>What it takes to show every row at once.</summary>
    public double BottomOfRow => IsEmpty ? 0 : _tops[_row + 1];
    public double FullHeight => IsEmpty ? 0 : _tops[^1] + Top;
    public bool IsEmpty => _rows.Count == 0;
    public int Row => _row;
    public int Column => IsEmpty ? 0 : _rows[_row].Column;
    public PlexItem? Selected => IsEmpty || _rows[_row].Count == 0 ? null : _rows[_row][_rows[_row].Column];
    private bool Opens(BoardRow r) => _stage && r.Shape == TileShape.Poster && !r.Stays;

    /// <summary>Where the picture in focus is once everything has come to rest.</summary>
    public Rect FocusArea
    {
        get
        {
            if (Selected is null) return Rect.Empty;
            var r = _rows[_row];
            var size = Opens(r) ? Wide : TileSize(r.Shape);
            var at = new Rect(_inset + r.Column * (TileSize(r.Shape).Width + Gap) - r.ScrollX, _tops[_row] + (r.Title is null ? 0 : HeaderHeight) - _targetY, size.Width, size.Height);
            if (!Opens(r)) at.Inflate(at.Width * 0.025, at.Height * 0.025);
            return at;
        }
    }
    /// <summary>The bar in that picture that shows how much was watched. Empty without one.</summary>
    public Rect FocusBar
    {
        get
        {
            if (Selected is not { Progress: > 0 }) return Rect.Empty;
            var r = _rows[_row];
            var (at, size) = (FocusArea, Opens(r) ? Wide : TileSize(r.Shape));
            var bar = ProgressBar(size);
            bar.Scale(at.Width / size.Width, at.Height / size.Height);
            bar.Offset(at.X, at.Y);
            return bar;
        }
    }
    private static Rect ProgressBar(Size picture) => new(12, picture.Height - 18, picture.Width - 24, 7);

    /// <summary>The picture in focus as the page shows it, with its marks, this large in screen pixels. Null while there is none.</summary>
    public ImageSource? FocusPrint(int width, int height) => _live.TryGetValue(_row, out var r) ? r.Print(_rows[_row].Column, width, height) : null;
    public ImageSource? FocusImage => _live.TryGetValue(_row, out var r) ? r.Image(_rows[_row].Column) : null;

    public bool Active { get => _active; set { if (_active == value) return; _active = value; PaintFocus(); } }

    private void Clear()
    {
        foreach (var r in _live.Values) r.Dispose();
        _live.Clear();
        _canvas.Children.Clear();
    }

    internal const int AppearMs = 420;
    private long _appeared = long.MinValue / 2;
    /// <summary>What is not out yet was not on the page before, so its tiles come in gently, also when the rows are set again meanwhile.</summary>
    internal void Appears() => _appeared = Environment.TickCount64;

    public void SetRows(List<BoardRow> rows, int row = 0, int column = 0)
    {
        Clear();
        _rows = rows;
        _tops = new double[rows.Count + 1];
        _tops[0] = Top;
        for (var i = 0; i < rows.Count; i++) _tops[i + 1] = _tops[i] + RowHeight(rows[i]);
        if (rows.Count == 0) return;
        SetPosition(row, column);
        Arrange(false);
        Announce();
    }

    /// <summary>The row in focus changes places with the one before or after it. Both glide there.</summary>
    public void MoveRowBy(int by)
    {
        var (from, to) = (_row, _row + by);
        if (to < 0 || to >= _rows.Count) return;
        var was = (double[])_tops.Clone();
        (_rows[from], _rows[to]) = (_rows[to], _rows[from]);
        for (var i = 0; i < _rows.Count; i++) _tops[i + 1] = _tops[i] + RowHeight(_rows[i]);
        int Now(int i) => i == from ? to : i == to ? from : i;
        var live = _live.ToList();
        _live.Clear();
        foreach (var (i, r) in live)
        {
            _live[Now(i)] = r;
            r.Visual.Offset = new Vector(0, _tops[Now(i)]);
            if (was[i] != _tops[Now(i)]) r.Glide(was[i] - _tops[Now(i)]);
            if (i != from) continue;
            _canvas.Children.Remove(r.Visual); // The one that is moved passes over the other.
            _canvas.Children.Add(r.Visual);
        }
        _row = to;
        Arrange(true);
    }

    /// <summary>The other rows are darker while this one is moved.</summary>
    public bool Lit
    {
        get => _lit;
        set { _lit = value; foreach (var (i, r) in _live) r.Visual.Opacity = OpacityOf(i); }
    }
    private bool _lit;
    private double OpacityOf(int row) => _lit && row != _row ? 0.35 : 1;

    public void Select(int row, int column)
    {
        if (IsEmpty) return;
        var was = Selected;
        SetPosition(row, column);
        Arrange(true);
        if (Selected != was || Selected is null) Announce();
    }

    /// <summary>To the first or last tile of the row, or of the whole grid.</summary>
    public void ToEnd(bool last)
    {
        if (IsEmpty) return;
        var was = (_row, Column);
        Select(!_grid ? _row : last ? _rows.Count - 1 : 0, last ? int.MaxValue : 0);
        if ((_row, Column) != was) Sounds.Play(Cue.Move);
    }

    private void Announce()
    {
        _announced = Selected is not null;
        Moved?.Invoke();
    }
    private bool _announced;

    private void SetPosition(int row, int column)
    {
        _row = Math.Clamp(row, 0, _rows.Count - 1);
        _rows[_row].Column = Math.Clamp(column, 0, Math.Max(0, _rows[_row].Count - 1));
    }

    /// <summary>The rows come up into place, the lower ones from further away.</summary>
    public void Rise()
    {
        foreach (var (i, r) in _live) r.Glide(46 * Math.Clamp(i - _row + 1, 0, 4));
        Ui.Animate(this, OpacityProperty, 1, 300, 0);
    }

    /// <summary>What is on the tiles was asked for again, and some of it is different. Drawn anew where it is.</summary>
    public void Renew() { Clear(); Arrange(false); Announce(); }

    /// <summary>Redraws tiles whose data arrived after they were first shown.</summary>
    public void FillMissing()
    {
        foreach (var r in _live.Values) r.FillMissing();
        if (Selected is not null && !_announced) Announce();
    }

    public bool OnNav(Nav key)
    {
        if (IsEmpty) return false;
        var r = _rows[_row];
        var was = (_row, r.Column);
        var used = Use(key, r);
        if ((_row, Column) != was) Sounds.Play(Cue.Move);
        return used;
    }

    private bool Use(Nav key, BoardRow r)
    {
        switch (key)
        {
            case Nav.Left when r.Column > 0: Select(_row, r.Column - 1); return true;
            case Nav.Right when r.Column < r.Count - 1: Select(_row, r.Column + 1); return true;
            // In a grid, running off a line continues on the next one.
            case Nav.Right when _grid && _row < _rows.Count - 1: Select(_row + 1, 0); return true;
            case Nav.Left when _grid && _row > 0: Select(_row - 1, int.MaxValue); return true;
            case Nav.Left or Nav.Right: return true;
            case Nav.Up when _row > 0: MoveRow(-1); return true;
            case Nav.Down: MoveRow(1); return true;
            case Nav.PageUp when _row > 0: MoveRow(-PageRows()); return true;
            case Nav.PageDown: MoveRow(PageRows()); return true;
            case Nav.Select or Nav.PlayPause or Nav.Play when Selected is { } item: Activated?.Invoke(item); return true;
            default: return false;
        }
    }

    private int PageRows() => Math.Max(1, (int)(ActualHeight / RowHeight(_rows[_row])));

    private void MoveRow(int by)
    {
        var next = Math.Clamp(_row + by, 0, _rows.Count - 1);
        if (next != _row) Select(next, _grid ? _rows[_row].Column : _rows[next].Column);
    }

    private double RowHeight(BoardRow r) =>
        (r.Title is null ? 0 : HeaderHeight) + TileSize(r.Shape).Height + LabelsOf(r.Shape) + RowGap;

    /// <summary>The row at the top of a wall: the one before the focus, as long as both are in view, and at the end the first of those that fill the page. So no row is ever cut at the top.</summary>
    private int WallTop(int row)
    {
        var top = row > 0 && _tops[row + 1] - _tops[row - 1] - RowGap + Top <= ActualHeight ? row - 1 : row;
        while (top > 0 && _tops[^1] - _tops[top - 1] - RowGap + Top <= ActualHeight) top--;
        return top;
    }

    /// <summary>How far the page is scrolled when this row has the focus. On a stage that row is always at the top, under its description.</summary>
    private double TargetOf(int row) => _stage ? _tops[row] - Top
        : Wall is not null ? _tops[WallTop(row)] - Top
        : Math.Clamp((_tops[row] + _tops[row + 1]) / 2 - ActualHeight / 2, 0, Math.Max(0, _tops[^1] + Top - ActualHeight));

    private void Arrange(bool animate)
    {
        if (IsEmpty || ActualHeight < 1 || ActualWidth < 1 || !IsLoaded) return;
        _targetY = TargetOf(_row);
        _still = !animate;

        var from = -_scroll.Y;
        if (animate && Math.Abs(from - _targetY) > 2 * ActualHeight)
        {
            // A long jump glides in over the last screen only, instead of loading everything in between.
            from = _targetY + (from < _targetY ? -ActualHeight : ActualHeight);
            _scroll.BeginAnimation(TranslateTransform.YProperty, null);
            _scroll.Y = -from;
        }
        Slide(_scroll, TranslateTransform.YProperty, -_targetY, animate);

        var top = animate ? Math.Min(from, _targetY) : _targetY;
        var bottom = (animate ? Math.Max(from, _targetY) : _targetY) + ActualHeight;
        if (_view is { } view) (top, bottom) = view;
        Keep(top, bottom, animate, false);
        PaintFocus();
        _still = false;
    }

    /// <summary>For a board taller than the screen, which a page around it scrolls: the part of it on the screen, from its top.
    /// Only rows near there are drawn, so a long page costs no more than a short one.</summary>
    public void See(double top, double bottom)
    {
        _view = (top, bottom);
        if (IsEmpty || ActualWidth < 1 || !IsLoaded) return;
        Keep(top, bottom, false, true);
        PaintFocus();
    }
    private (double Top, double Bottom)? _view;

    private void Keep(double top, double bottom, bool animate, bool onlyNew)
    {
        // One extra row each way, so artwork is ready before it is needed.
        var first = Math.Max(0, RowAt(top) - 1);
        var last = Math.Min(_rows.Count - 1, RowAt(bottom) + 1);
        foreach (var i in _live.Keys.Where(i => i < first || i > last).ToList())
        {
            _canvas.Children.Remove(_live[i].Visual);
            _live[i].Dispose();
            _live.Remove(i);
        }
        for (var i = first; i <= last; i++)
        {
            var made = !_live.TryGetValue(i, out var rv);
            if (made)
            {
                _live[i] = rv = new RowVisual(this, _rows[i]);
                rv.Visual.Offset = new Vector(0, _tops[i]);
                rv.Visual.Opacity = OpacityOf(i);
                _canvas.Children.Add(rv.Visual);
            }
            if (made || !onlyNew) rv!.Arrange(ActualWidth, animate && i == _row);
        }
    }

    private void PaintFocus()
    {
        Under(null); // The tiles have moved, or are about to.
        foreach (var (i, r) in _live) r.SetFocus(_active && i == _row ? _rows[i].Column : -1);
    }

    private int RowAt(double y)
    {
        var i = Array.BinarySearch(_tops, y);
        if (i < 0) i = ~i - 1;
        return Math.Clamp(i, 0, _rows.Count - 1);
    }

    private static void Slide(Animatable target, DependencyProperty property, double to, bool animate, int ms = 260)
    {
        if (!animate)
        {
            target.BeginAnimation(property, null);
            target.SetValue(property, to);
            return;
        }
        target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease },
            HandoffBehavior.SnapshotAndReplace);
    }

    private static readonly Brush Dark = MakeGlass(0xA0);
    private static Brush MakeGlass(byte alpha = 0xC8)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, 0x1B, 0x1E, 0x24));
        b.Freeze();
        return b;
    }

    private static Pen MakePen(Brush b, double w)
    {
        var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    /// <summary>One step of the wheel, down (1) or up (-1). It goes as many rows as it takes for the page to move, for a wall shows several at once.</summary>
    public void Wheel(int by)
    {
        if (IsEmpty) return;
        if (!_active) Clicked?.Invoke(); // The focus was above the rows, and comes down to them.
        var (from, to) = (TargetOf(_row), _row);
        do to += by; while (to > 0 && to < _rows.Count - 1 && Math.Abs(TargetOf(to) - from) < 1);
        to = Math.Clamp(to, 0, _rows.Count - 1);
        if (Math.Abs(TargetOf(to) - from) < 1) to = Math.Clamp(_row + by, 0, _rows.Count - 1); // All of it is in view.
        if (to == _row) return;
        MoveRow(to - _row);
        Sounds.Play(Cue.Move);
    }

    /// <summary>The title at a place on the board, or none between them.</summary>
    private (int Row, int Column)? At(Point p)
    {
        if (IsEmpty) return null;
        var y = p.Y - _scroll.Y;
        var row = RowAt(y);
        var r = _rows[row];
        var size = TileSize(r.Shape);
        y -= _tops[row] + (r.Title is null ? 0 : HeaderHeight);
        var x = p.X + r.ScrollX - Inset;
        var step = size.Width + Gap;
        if (row == _row && Opens(r) && _active)
        {
            // The open tile takes more room, and moves those after it along.
            var left = r.Column * step;
            if (x > left + Wide.Width) x -= Extra;
            else if (x > left) x = left;
        }
        var col = (int)Math.Floor(x / step);
        if (y < 0 || y > size.Height + LabelsOf(r.Shape) || col < 0 || col >= r.Count || x - col * step > (row == _row && col == r.Column && Opens(r) && _active ? Wide.Width : size.Width)) return null;
        return (row, col);
    }

    private bool Pick(MouseButtonEventArgs e)
    {
        if (At(e.GetPosition(this)) is not { } at) return false;
        e.Handled = true;
        Clicked?.Invoke();
        Select(at.Row, at.Column);
        return Selected is not null;
    }

    // The tile under the mouse says its rating too. Windows also reports a move when only the tiles have moved, and a mouse that rests points at nothing.
    private Tile? _under;
    private Point _mouse = new(double.NaN, double.NaN);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(Window.GetWindow(this) ?? (IInputElement)this);
        if (p == _mouse) return;
        _mouse = p;
        Under(At(e.GetPosition(this)) is { } at && _live.TryGetValue(at.Row, out var row) ? row.TileAt(at.Column) : null);
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Under(null);

    private void Under(Tile? tile)
    {
        if (_under == tile) return;
        _under?.SetUnder(false);
        _under = tile;
        tile?.SetUnder(true);
        Pointed?.Invoke(tile?.Item);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (Pick(e)) Activated?.Invoke(Selected!);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (MenuWanted is not null && Pick(e)) MenuWanted(Selected!, e.GetPosition(this));
    }

    private sealed class RowVisual : IDisposable
    {
        private readonly TileBoard _board;
        private readonly BoardRow _row;
        private readonly ContainerVisual _strip = new();
        private readonly TranslateTransform _scroll = new();
        private readonly Dictionary<int, Tile> _tiles = [];
        private readonly Size _size;
        private int _focus = -1;
        // One frame for the whole row, which glides from title to title. It lies over the tiles and moves along with them.
        private readonly DrawingVisual _ring = new();
        private readonly RectangleGeometry _frame = new();
        private readonly ContainerVisual _over = new();
        private readonly TranslateTransform _glide = new();
        public ContainerVisual Visual { get; } = new();
        public void Glide(double from) => Ui.Move(_glide, TranslateTransform.YProperty, 0, 320, from: from + _glide.Y);

        public RowVisual(TileBoard board, BoardRow row)
        {
            _board = board;
            _row = row;
            _size = board.TileSize(row.Shape);
            _scroll.X = -row.ScrollX;
            _strip.Transform = _over.Transform = _scroll;
            _over.Children.Add(_ring);
            Visual.Transform = _glide;
            if (row.Title is not null)
            {
                var header = new DrawingVisual();
                using (var dc = header.RenderOpen())
                    dc.DrawText(_board.Format(row.Title, 28, Bold, Ui.Text, 1400), new Point(_board.Inset, 4));
                Visual.Children.Add(header);
                _strip.Offset = _over.Offset = new Vector(0, HeaderHeight);
            }
            Visual.Children.Add(_strip);
            Visual.Children.Add(_over);
        }

        public void Arrange(double width, bool animate)
        {
            var step = _size.Width + Gap;
            if (!_board._grid)
            {
                var max = Math.Max(0, _row.Count * step - Gap + _board.Inset + Side - width);
                var left = _row.Column * step;
                var x = _row.ScrollX;
                // Keep one neighbour visible on each side of the focus.
                if (_board._stage)
                {
                    max += _board.Opens(_row) ? Extra : 0;
                    x = left - (_row.Column > 0 ? _row.Peek : 0);
                }
                else if (left - step < x) x = left - step;
                if (!_board._stage && left + 2 * step + _board.Inset > x + width) x = left + 2 * step + _board.Inset - width;
                _row.ScrollX = Math.Clamp(x, 0, max);
            }
            var from = -_scroll.X;
            if (animate && Math.Abs(from - _row.ScrollX) > 1.5 * width)
            {
                // A jump to another season glides in over the last screen only.
                from = _row.ScrollX + (from < _row.ScrollX ? -width : width);
                _scroll.BeginAnimation(TranslateTransform.XProperty, null);
                _scroll.X = -from;
            }
            Slide(_scroll, TranslateTransform.XProperty, -_row.ScrollX, animate);
            var first = Math.Max(0, (int)((Math.Min(from, _row.ScrollX) - _board.Inset) / step) - 2);
            var last = Math.Min(_row.Count - 1, (int)((Math.Max(from, _row.ScrollX) + width - _board.Inset) / step) + 2);
            foreach (var i in _tiles.Keys.Where(i => i < first || i > last).ToList())
            {
                _strip.Children.Remove(_tiles[i].Visual);
                _tiles[i].Dispose();
                _tiles.Remove(i);
            }
            for (var i = first; i <= last; i++)
            {
                if (_tiles.ContainsKey(i)) continue;
                var t = _tiles[i] = new Tile(_board, _row.Shape, _size, _row[i], _row.Going, _board.Opens(_row));
                t.Visual.Offset = new Vector(_board.Inset + i * step, 0);
                _strip.Children.Add(t.Visual);
                if (i == _focus) t.SetFocus(true, animate);
                else if (_focus >= 0 && i > _focus && _board.Opens(_row)) t.MoveAside(true, false);
            }
        }

        public void SetFocus(int column)
        {
            if (_focus == column) return;
            if (!_board.Opens(_row)) PlaceRing(_focus, column);
            if (_tiles.TryGetValue(_focus, out var old)) old.SetFocus(false, !_board._still);
            _focus = column;
            if (_tiles.TryGetValue(column, out var now)) now.SetFocus(true, !_board._still);
            if (!_board.Opens(_row)) return;
            foreach (var (i, t) in _tiles) t.MoveAside(column >= 0 && i > column, !_board._still);
        }

        private void PlaceRing(int from, int to)
        {
            if (to < 0)
            {
                using (var gone = _ring.RenderOpen())
                {
                    if (_board._still) return;
                    gone.PushOpacity(0, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(130)).CreateClock());
                    gone.DrawGeometry(null, _board.FocusRing, _frame);
                }
                return;
            }
            Rect Around(double grown)
            {
                var r = new Rect(_board.Inset + to * (_size.Width + Gap), 0, _size.Width, _size.Height);
                r.Inflate(4 + _size.Width * (grown - 1) / 2, 4 + _size.Height * (grown - 1) / 2);
                return r;
            }
            var place = Around(_row.Shape is TileShape.Story or TileShape.Door ? 1.025 : 1.05);
            _frame.RadiusX = _frame.RadiusY = _row.Shape == TileShape.Person ? place.Width / 2 : 14;
            var start = from < 0 ? Around(0.98) : _frame.Rect;
            if (Math.Abs(start.X - place.X) > 1.5 * _board.ActualWidth) start = Around(0.98); // After a long jump it opens where it lands.
            _frame.BeginAnimation(RectangleGeometry.RectProperty, _board._still ? null : new RectAnimation(start, place, TimeSpan.FromMilliseconds(230)) { EasingFunction = Ease });
            _frame.Rect = place;
            using var dc = _ring.RenderOpen();
            if (from < 0 && !_board._still) dc.PushOpacity(1, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)).CreateClock());
            dc.DrawGeometry(null, _board.FocusRing, _frame);
        }

        public ImageSource? Print(int column, int width, int height) => _tiles.TryGetValue(column, out var t) ? t.Print(width, height) : null;
        public ImageSource? Image(int column) => _tiles.TryGetValue(column, out var t) ? t.Image : null;

        public Tile? TileAt(int column) => _tiles.GetValueOrDefault(column);

        public void FillMissing()
        {
            foreach (var (i, t) in _tiles)
                if (t.Item is null && _row[i] is { } item) t.SetItem(item);
        }

        public void Dispose()
        {
            foreach (var t in _tiles.Values) t.Dispose();
        }
    }

    private sealed class Tile : IDisposable
    {
        private readonly TileBoard _board;
        private readonly TileShape _shape;
        private readonly Size _size;
        private readonly DrawingVisual _picture = new();
        private readonly DrawingVisual? _ring; // Only of a poster that opens. The others share the one of their row.
        private readonly ScaleTransform _scale;
        // For a poster that opens: the wide picture over it, and the shape both are seen through.
        private readonly DrawingVisual? _wide;
        private readonly RectangleGeometry? _window, _frame;
        private readonly TranslateTransform _aside = new();
        private BitmapSource? _small, _large;
        private bool _movedAside, _focused, _under;
        private readonly bool _going;
        public ImageSource? Image => _wide is null ? _small : _large ?? _small;
        private readonly CancellationTokenSource _cts = new();
        public PlexItem? Item { get; private set; }
        public ContainerVisual Visual { get; } = new();

        public Tile(TileBoard board, TileShape shape, Size size, PlexItem? item, bool going, bool opens)
        {
            (_board, _shape, _size, _going) = (board, shape, size, going);
            _scale = new ScaleTransform(1, 1, size.Width / 2, size.Height / 2);
            _picture.Transform = _scale;
            if (opens)
            {
                _window = new RectangleGeometry(new Rect(size), 10, 10);
                _frame = new RectangleGeometry(Around(new Rect(size)), 13, 13);
                _wide = new DrawingVisual();
                var back = new DrawingVisual();
                using (var dc = back.RenderOpen()) dc.DrawRectangle(Ui.Panel, null, new Rect(Wide));
                var box = new ContainerVisual { Clip = _window };
                box.Children.Add(back);
                box.Children.Add(_picture);
                box.Children.Add(_wide);
                Visual.Children.Add(box);
                Visual.Transform = _aside;
                Visual.Children.Add(_ring = new DrawingVisual());
            }
            else Visual.Children.Add(_picture);
            if (item is null) Draw(null, false);
            else SetItem(item);
        }

        public async void SetItem(PlexItem item)
        {
            Item = item;
            if (item.Comes is { } day) Ghost(day);
            if (_shape == TileShape.Door) { OpenDoor(item); return; }
            DrawLabels(item);
            var thumb = _shape is TileShape.Poster or TileShape.Story ? item.PosterThumb
                : _shape == TileShape.Wide && item.Type != "episode" ? item.Art ?? item.Thumb : item.Thumb ?? item.Art;
            if (thumb is null) { Draw(null, false); return; }
            var width = (int)Math.Ceiling(Picture.Width * _board.PixelScale() / 20) * 20;
            var (from, key) = ImageLoader.For(item, thumb, width, (int)(width * Picture.Height / Picture.Width), _board._images);
            if (from.TryGet(key) is { } ready) { Draw(ready, false); return; }
            Draw(null, false);
            try
            {
                var image = await from.LoadAsync(key, width, _cts.Token);
                if (image is not null && !_cts.IsCancellationRequested) Draw(image, true);
            }
            catch (OperationCanceledException) { }
        }

        // ---- An episode that is not out yet ----

        private const double Faint = 0.42, Clearer = 0.75, FaintWords = 0.7;
        private SolidColorBrush? _faint, _faintWords; // Its picture and its words are seen through these.

        /// <summary>It is faint, and says on its picture when it comes.</summary>
        private void Ghost(DateOnly day)
        {
            if (_faint is not null) return;
            (_faint, _faintWords) = (new SolidColorBrush(Colors.Black) { Opacity = Faint }, new SolidColorBrush(Colors.Black) { Opacity = FaintWords });
            _picture.OpacityMask = _faint;
            var plate = new DrawingVisual { Transform = _scale };
            var text = _board.Format(Upcoming.Short(day, DateOnly.FromDateTime(DateTime.Today)), 19, Bold, Ui.Text, _size.Width - 60);
            using (var dc = plate.RenderOpen())
            {
                var box = new Rect(12, _size.Height - 48, text.Width + 28, 36);
                dc.DrawRoundedRectangle(Dark, null, box, 10, 10);
                dc.DrawText(text, new Point(box.X + 14, box.Y + (box.Height - text.Height) / 2));
            }
            Visual.Children.Add(plate);
            var since = Environment.TickCount64 - _board._appeared;
            if (since >= AppearMs) return;
            var (seen, left) = ((double)since / AppearMs, (int)(AppearMs - since));
            var comes = new SolidColorBrush(Colors.Black);
            plate.OpacityMask = comes;
            Ui.Animate(comes, Brush.OpacityProperty, 1, left, seen);
            Ui.Animate(_faint, Brush.OpacityProperty, Faint, left, Faint * seen);
            Ui.Animate(_faintWords, Brush.OpacityProperty, FaintWords, left, FaintWords * seen);
        }

        // ---- The card of an app ----

        private readonly ScaleTransform _near = new();

        /// <summary>Its picture, what stands before that and comes nearer in focus, and its mark, name and a few words.</summary>
        private async void OpenDoor(PlexItem item)
        {
            if (item.Door is not { } id || DoorLook.Of(id) is not { } look) return;
            var front = new DrawingVisual { Transform = _near };
            var words = new DrawingVisual { Transform = _scale };
            (_near.CenterX, _near.CenterY) = (_size.Width * 0.7, _size.Height / 2);
            var over = new ContainerVisual { Transform = _scale, Clip = new RectangleGeometry(new Rect(_size), 16, 16) };
            over.Children.Add(front);
            void Back(BitmapSource? image)
            {
                using var dc = _picture.RenderOpen();
                dc.DrawRoundedRectangle(look.Fill(), null, new Rect(_size), 16, 16);
                if (image is null) return;
                dc.DrawRoundedRectangle(new ImageBrush(image) { Stretch = Stretch.UniformToFill }, null, new Rect(_size), 16, 16);
            }
            Back(null);
            using (var dc = words.RenderOpen())
            {
                var shade = new LinearGradientBrush(Color.FromArgb(0xD8, look.Deep.R, look.Deep.G, look.Deep.B), Color.FromArgb(0, look.Deep.R, look.Deep.G, look.Deep.B), new Point(0, 0.5), new Point(0.62, 0.42));
                dc.DrawRoundedRectangle(shade, null, new Rect(_size), 16, 16);
                dc.PushTransform(new MatrixTransform(2.2, 0, 0, 2.2, 30, 34));
                foreach (var (path, opacity) in look.Marks) { dc.PushOpacity(opacity); dc.DrawGeometry(Brushes.White, null, Geometry.Parse(path)); dc.Pop(); }
                dc.Pop();
                dc.DrawText(_board.Format(look.Name, 36, Bold, Brushes.White, _size.Width - 60), new Point(30, _size.Height - 112));
                dc.DrawText(_board.Format(look.Tagline, 21, Regular, Showcase.Soft, 330, 2), new Point(31, _size.Height - 64));
            }
            Visual.Children.Add(over);
            Visual.Children.Add(words);
            var (back, near) = await DoorLook.Art(id, (int)Math.Ceiling(_size.Width * _board.PixelScale() / 40) * 40);
            if (_cts.IsCancellationRequested) return;
            _small = back;
            Back(back);
            if (near is null) return;
            using var into = front.RenderOpen();
            into.DrawImage(near, new Rect(_size));
        }

        private static Rect Around(Rect r) { r.Inflate(4, 4); return r; }

        /// <summary>Makes room for the open tile before this one.</summary>
        public void MoveAside(bool on, bool animate)
        {
            if (_movedAside == on) return;
            _movedAside = on;
            Slide(_aside, TranslateTransform.XProperty, on ? Extra : 0, animate, 300);
        }

        private static void Reshape(RectangleGeometry g, Rect to, bool animate) =>
            g.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(to, TimeSpan.FromMilliseconds(animate ? 300 : 0)) { EasingFunction = Ease }, HandoffBehavior.SnapshotAndReplace);

        private void Open(bool on, bool animate)
        {
            var to = new Rect(on ? Wide : _size);
            Reshape(_window!, to, animate);
            Reshape(_frame!, Around(to), animate);
            if (Item is { } item && _labels is not null)
            {
                // The words get the room that opens above them, and are seen as far as it is open.
                _labels.Clip ??= new RectangleGeometry(new Rect(0, _size.Height, _size.Width, LabelHeight));
                Reshape((RectangleGeometry)_labels.Clip, new Rect(0, _size.Height, to.Width, LabelHeight), animate);
                _open = on;
                DrawLabels(item);
            }
            using (var dc = _ring!.RenderOpen())
                if (on) dc.DrawGeometry(null, Ring, _frame);
            if (on) ShowWide();
            else if (_large is not null) DrawWide(false, animate);
        }

        private async void ShowWide()
        {
            if (Item is not { } item) return;
            if (_large is not null) { DrawWide(true, !_board._still); return; }
            var art = item.Type == "episode" ? item.Thumb ?? item.Art : item.Art;
            if (art is null) { _large = _small; DrawWide(true, true); return; }
            var width = (int)Math.Ceiling(Wide.Width * _board.PixelScale() / 20) * 20;
            var (from, key) = ImageLoader.For(item, art, width, width * 9 / 16, _board._images);
            _large = from.TryGet(key);
            if (_large is not null) { DrawWide(true, !_board._still); return; }
            try
            {
                await Task.Delay(90, _cts.Token); // Running along a row loads nothing for the titles passed.
                if (!_focused) return;
                _large = await from.LoadAsync(key, width, _cts.Token);
                if (_focused && !_cts.IsCancellationRequested) DrawWide(true, true);
            }
            catch (OperationCanceledException) { }
        }

        private void DrawWide(bool on, bool animate)
        {
            using var dc = _wide!.RenderOpen();
            if (_large is null || (!on && !animate)) return;
            if (animate) dc.PushOpacity(on ? 1 : 0, new DoubleAnimation(on ? 0 : 1, on ? 1 : 0, TimeSpan.FromMilliseconds(220)).CreateClock());
            var brush = new ImageBrush(_large) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            dc.DrawRectangle(brush, null, new Rect(Wide));
            if (Item is { } item) DrawState(dc, item, Wide);
            if (animate) dc.Pop();
        }

        private double Round => _shape == TileShape.Person ? _size.Width / 2 : 10;
        private Size Picture => _shape == TileShape.Story ? new(_size.Height * 2 / 3, _size.Height) : _size;

        private void Draw(BitmapSource? image, bool fade)
        {
            _small = image;
            var rect = new Rect(_shape == TileShape.Story ? Picture : _size);
            using var dc = _picture.RenderOpen();
            dc.DrawRoundedRectangle(_shape == TileShape.Story ? StoryBack : Ui.Panel, null, new Rect(_size), Round, Round);
            if (image is null)
            {
                if (Item is not null && _shape == TileShape.Person)
                {
                    var letters = _board.Format(Initials(Item.Title), 48, Bold, Ui.Dim, _size.Width);
                    dc.DrawText(letters, new Point((_size.Width - letters.Width) / 2, (_size.Height - letters.Height) / 2));
                }
                else if (Item is not null && _shape != TileShape.Story)
                    dc.DrawText(_board.Format(Item.DisplayTitle, 22, Bold, Ui.Dim, _size.Width - 30, 4), new Point(15, _going || Item.Web is not null ? 56 : 18)); // Below the mark of its service.
            }
            else
            {
                var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                brush.Freeze();
                if (fade) dc.PushOpacity(1, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)).CreateClock());
                dc.DrawRoundedRectangle(brush, null, rect, Round, Round);
                if (fade) dc.Pop();
            }
            if (Item is not null) DrawState(dc, Item, _size);
        }

        public ImageSource? Print(int width, int height)
        {
            if (Image is not { } image || Item is not { } item) return null;
            var size = _wide is null ? _size : Wide;
            var v = new DrawingVisual { Transform = new ScaleTransform(width / size.Width, height / size.Height) };
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new ImageBrush(image) { Stretch = Stretch.UniformToFill }, null, new Rect(size));
                DrawState(dc, item, size);
            }
            var print = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            print.Render(v);
            print.Freeze();
            return print;
        }

        private void DrawState(DrawingContext dc, PlexItem item, Size size)
        {
            if (item.Web is not null || _going)
            {
                // Which service it belongs to. Plex is the one without an app.
                var look = AppLook.All.First(l => l.App?.Id == item.Web?.App);
                dc.DrawRoundedRectangle(look.Fill(), null, new Rect(12, 12, 46, 34), 8, 8);
                dc.PushTransform(new MatrixTransform(22.0 / 24, 0, 0, 22.0 / 24, 24, 18));
                foreach (var (path, opacity) in look.Marks)
                {
                    dc.PushOpacity(opacity);
                    dc.DrawGeometry(Brushes.White, null, Geometry.Parse(path));
                    dc.Pop();
                }
                dc.Pop();
            }
            if (item.Type == "clip")
            {
                var middle = new Point(size.Width / 2, size.Height / 2);
                dc.DrawEllipse(Dark, null, middle, 34, 34);
                dc.DrawGeometry(Brushes.White, null, Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M{middle.X - 9} {middle.Y - 14}L{middle.X + 15} {middle.Y} {middle.X - 9} {middle.Y + 14}Z")));
            }
            if (item.Progress > 0)
            {
                var bar = ProgressBar(size);
                dc.DrawRoundedRectangle(Ui.Background, null, bar, 3, 3);
                dc.DrawRoundedRectangle(Ui.Accent, null, new Rect(bar.X, bar.Y, Math.Max(7, bar.Width * item.Progress), 7), 3, 3);
            }
            else if (item.IsWatched)
            {
                var c = new Point(size.Width - 24, 24);
                dc.DrawEllipse(Ui.Accent, null, c, 14, 14);
                dc.DrawLine(Tick, new Point(c.X - 6, c.Y), new Point(c.X - 1.5, c.Y + 5));
                dc.DrawLine(Tick, new Point(c.X - 1.5, c.Y + 5), new Point(c.X + 6, c.Y - 4));
            }
        }

        /// <summary>The words beside the poster. They grow with the tile, being part of it.</summary>
        private void DrawStory(PlexItem item)
        {
            var words = _labels ??= new DrawingVisual { Transform = _scale };
            using (var dc = words.RenderOpen())
            {
                var left = Picture.Width + 24;
                var width = _size.Width - left - 22;
                var y = 14.0;
                void Line(string text, double size, Typeface face, Brush brush, int lines, double gap)
                {
                    if (text.Length == 0) return;
                    var t = _board.Format(text, size, face, brush, width, lines);
                    dc.DrawText(t, new Point(left, y));
                    y += t.Height + gap;
                }
                var whole = width;
                width -= Rate(dc, item, new Point(left + width, y + 3), 21);
                Line(item.DisplayTitle, 25, Bold, Ui.Text, 1, 3);
                width = whole;
                Line(string.Join("  ·  ", new[]
                {
                    item.Year?.ToString() ?? "", item.Type == "show" && item.LeafCount > 0 ? $"{item.LeafCount} episodes" : item.Duration > 0 ? Ui.Duration(item.Duration) : "",
                    item.ContentRating ?? "", string.Join(", ", item.Genres.Take(2)),
                }.Where(t => t.Length > 0)), 18, Regular, Ui.Dim, 1, 8);
                Line(item.Summary ?? "", 19, Regular, Ui.Text, Math.Max(1, (int)((_size.Height - 10 - y) / 25.5)), 0);
            }
            if (!Visual.Children.Contains(words)) Visual.Children.Add(words);
        }

        private DrawingVisual? _labels;
        private bool _looking, _looked, _open;

        /// <summary>The rating at the end of the line with the name, only of the title in focus or under the mouse: a list has none.
        /// Returns how much of the line it takes, also for one that is still being looked for: when it comes, nothing moves.</summary>
        private double Rate(DrawingContext dc, PlexItem item, Point right, double size)
        {
            if (_going || !_focused && !_under) return 0;
            var (score, later) = RatingMarks.One(item);
            if ((score ?? _found) is { } s) return RatingMarks.Draw(dc, s, right, size, t => _board.Format(t, size, Bold, Ui.Text, 200)) + size * 0.6;
            if (!later || _looked) return 0;
            if (!_looking) Look(item);
            return RatingMarks.Room(size) + size * 0.6;
        }

        private Score? _found;
        private CancellationTokenSource? _left; // Running along a row asks for nothing.

        public void SetUnder(bool on)
        {
            _under = on;
            Rerate();
        }

        /// <summary>The rating comes or goes with the focus and the mouse.</summary>
        private void Rerate()
        {
            if (Item is not { } item || _labels is null || _cts.IsCancellationRequested) return;
            if (!_focused && !_under) _left?.Cancel();
            DrawLabels(item);
        }
        private async void Look(PlexItem item)
        {
            _looking = true;
            using var left = _left = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            try { _found = await RatingMarks.FindAsync(item, left.Token); }
            catch (OperationCanceledException) { return; }
            finally { _looking = false; if (_left == left) _left = null; }
            if (_cts.IsCancellationRequested || Item != item) return;
            _looked = true;
            DrawLabels(item);
        }

        private void DrawLabels(PlexItem item)
        {
            if (_shape == TileShape.Story) { DrawStory(item); return; }
            if (_board.Wall is not null) return;
            var episodeRow = _shape == TileShape.Landscape && item.Web is null;
            var sub = episodeRow
                ? $"Episode {item.Index}{(item.Duration > 0 ? " · " + Ui.Duration(item.Duration) : "")}"
                : item.DisplaySubtitle;
            var labels = _labels ??= new DrawingVisual { OpacityMask = _faintWords };
            using (var dc = labels.RenderOpen())
            {
                if (_shape == TileShape.Person)
                {
                    foreach (var (text, size, face, brush, y) in new[] { (item.Title, 19.0, Bold, Ui.Text, 14.0), (sub, 17.0, Regular, Ui.Dim, 40.0) })
                    {
                        var t = _board.Format(text, size, face, brush, _size.Width + Gap - 8);
                        t.TextAlignment = TextAlignment.Center;
                        dc.DrawText(t, new Point(4 - Gap / 2, _size.Height + y));
                    }
                    if (!Visual.Children.Contains(labels)) Visual.Children.Add(labels);
                    return;
                }
                var wide = _open ? Wide.Width : _size.Width;
                var room = wide;
                if (_board._stage && (item.Remaining > 0 || item.Type == "clip") && _shape is TileShape.Wide or TileShape.Landscape)
                {
                    var left = _board.Format(item.Type == "clip" ? Ui.Time(item.Duration) : Ui.Duration(item.Remaining) + " left", 18, Regular, Showcase.Soft, 200);
                    dc.DrawText(left, new Point(_size.Width - 2 - left.Width, _size.Height + 16));
                    room -= left.Width + 20;
                }
                if (!episodeRow) room -= Rate(dc, item, new Point(room - 2, _size.Height + 15), 18.5);
                dc.DrawText(_board.Format(episodeRow ? item.Title : item.DisplayTitle, 20, Bold, Ui.Text, room), new Point(2, _size.Height + 14));
                dc.DrawText(_board.Format(sub, 18, Regular, Ui.Dim, wide), new Point(2, _size.Height + 41));
            }
            if (!Visual.Children.Contains(labels)) Visual.Children.Add(labels);
        }

        public void SetFocus(bool on, bool animate)
        {
            _focused = on;
            if (_faint is not null && _faintWords is not null)
            {
                Ui.Animate(_faint, Brush.OpacityProperty, on ? Clearer : Faint, animate ? 200 : 0);
                Ui.Animate(_faintWords, Brush.OpacityProperty, on ? 1 : FaintWords, animate ? 200 : 0);
            }
            if (!on && !_under) _left?.Cancel();
            if (_wide is not null) { Open(on, animate); return; }
            Rerate();
            var grown = _shape is TileShape.Story or TileShape.Door ? 1.025 : 1.05;
            Slide(_scale, ScaleTransform.ScaleXProperty, on ? grown : 1, animate, 200);
            Slide(_scale, ScaleTransform.ScaleYProperty, on ? grown : 1, animate, 200);
            if (_shape != TileShape.Door) return;
            Slide(_near, ScaleTransform.ScaleXProperty, on ? 1.07 : 1, animate, 700);
            Slide(_near, ScaleTransform.ScaleYProperty, on ? 1.07 : 1, animate, 700);
        }

        public void Dispose() => _cts.Cancel();
    }

    /// <summary>Screen pixels per layout unit, including the window's own scaling.</summary>
    private double PixelScale()
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var root = Window.GetWindow(this);
        return root is null ? dpi : dpi * TransformToAncestor(root).TransformBounds(new Rect(0, 0, 100, 1)).Width / 100;
    }

    private FormattedText Format(string text, double size, Typeface face, Brush brush, double width, int lines = 1) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(1, width), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis,
        };
}
