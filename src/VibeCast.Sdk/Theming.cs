using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VibeCast;

/// <summary>
/// The colours every menu is drawn with. They are brushes that change by themselves when the look does, so whatever is painted with one of them goes along,
/// also in plugins, whose lists and buttons are the ones from here. None of them may be frozen: use <see cref="Now"/> for a colour to keep.
/// </summary>
internal static class Theming
{
    /// <summary>How long the colours take to change. A test makes it longer to see the way.</summary>
    internal static int ChangeMs = 420;

    /// <summary>A brush belongs to the thread it is used on.</summary>
    private sealed class Set
    {
        public readonly SolidColorBrush Accent = new(), OnAccent = new(), Text = new(), Dim = new(), Panel = new(), PanelHigh = new(), Tint = new(), Foot = new();
        public readonly LinearGradientBrush Lit = Two(90), Gleam = Two(90), Plate = Two(90), Ground = Two(90), Rim = Two(90), Frame = Two(90), Raised = Two(90), Edge = new() { StartPoint = new(0, 0), EndPoint = new(1, 1), GradientStops = { new(Colors.Transparent, 0), new(Colors.Transparent, 1) } };

        public Set() => Take(Now, 0);

        private static LinearGradientBrush Two(double angle) => new(Colors.Transparent, Colors.Transparent, angle);

        public void Take(MenuLook to, int ms)
        {
            foreach (var (brush, colour) in new[] { (Accent, to.Accent), (OnAccent, to.OnAccent), (Text, to.Text), (Dim, to.Dim), (Panel, to.Panel), (PanelHigh, to.PanelHigh), (Tint, MenuLook.Thin(to.Accent, 0x26)), (Foot, to.RaisedLow ?? to.Low) })
                Go(brush, SolidColorBrush.ColorProperty, colour);
            foreach (var (brush, high, low) in new[]
            {
                (Lit, to.LitHigh, to.LitLow), (Gleam, to.Gleam, to.LitLow), (Plate, MenuLook.Thin(to.High, 0xF4), MenuLook.Thin(to.Low, 0xF7)), (Ground, to.GroundHigh, to.GroundLow), (Rim, to.Rim, to.RimEnd),
                (Edge, MenuLook.Thin(to.Rim, (byte)(to.Rim.A * 0x60 / 0x66)), MenuLook.Thin(to.RimEnd, (byte)(to.RimEnd.A * 0x12 / 0x14))),
                (Frame, to.Frame ?? to.Rim, to.Frame ?? to.RimEnd), (Raised, to.RaisedHigh ?? to.High, to.RaisedLow ?? to.Low),
            })
            {
                Go(brush.GradientStops[0], GradientStop.ColorProperty, high);
                Go(brush.GradientStops[1], GradientStop.ColorProperty, low);
            }

            void Go(Animatable what, DependencyProperty property, Color colour)
            {
                if (ms > 0) what.BeginAnimation(property, new ColorAnimation((Color)what.GetValue(property), colour, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }, HandoffBehavior.SnapshotAndReplace);
                else what.BeginAnimation(property, null);
                what.SetValue(property, colour); // Under the animation, for copies.
            }
        }
    }

    [ThreadStatic] private static Set? _mine;
    private static Set Mine => _mine ??= new Set();

    public static MenuLook Now { get; private set; } = MenuLook.Classic;
    /// <summary>A film or a game is under the menus, which then keep to themselves.</summary>
    public static bool Quiet => Over?.Invoke() ?? false;
    public static Func<bool>? Over { private get; set; }
    /// <summary>Corners and what is drawn at the edges are others. The colours are on their way already.</summary>
    public static event Action? Changed;

    public static SolidColorBrush Accent => Mine.Accent;
    public static SolidColorBrush OnAccent => Mine.OnAccent;
    public static SolidColorBrush Text => Mine.Text;
    public static SolidColorBrush Dim => Mine.Dim;
    public static SolidColorBrush Panel => Mine.Panel;
    public static SolidColorBrush PanelHigh => Mine.PanelHigh;
    /// <summary>A little of the accent, behind a drawing in it.</summary>
    public static SolidColorBrush Tint => Mine.Tint;
    /// <summary>The highlight of a list, and that of the quick menu.</summary>
    public static Brush Lit => Mine.Lit;
    public static Brush Gleam => Mine.Gleam;
    /// <summary>Behind the quick menu, and behind the menus at the side and dialogs.</summary>
    public static Brush Plate => Mine.Plate;
    public static Brush Ground => Mine.Ground;
    public static Brush Rim => Mine.Rim;
    public static Brush Edge => Mine.Edge;
    /// <summary>The line around a dialog.</summary>
    public static Brush Frame => Mine.Frame;
    /// <summary>A small card of its own, and what it ends with.</summary>
    public static Brush Raised => Mine.Raised;
    public static SolidColorBrush Foot => Mine.Foot;

    /// <summary>How thick that is. Pixels and tubes are thicker.</summary>
    public static double RimWide => Now.Edge switch { LookEdge.Pixel => 3, LookEdge.Cut => 2.5, _ => 1.5 };

    /// <summary>The menus look like this from now on. On the thread of the windows.</summary>
    public static void Take(MenuLook look, bool moving = true)
    {
        if (look.Id == Now.Id) return;
        Now = look;
        Mine.Take(look, moving ? ChangeMs : 0);
        Changed?.Invoke();
    }

    /// <summary>What to do when the look changes, as long as this is on a page.</summary>
    public static void While(FrameworkElement e, Action changed)
    {
        MenuLook? drawn = null;
        e.Loaded += (_, _) => { Changed -= Do; Changed += Do; if (drawn is not null && drawn != Now) Do(); drawn = Now; };
        e.Unloaded += (_, _) => { Changed -= Do; drawn ??= Now; };
        void Do() { drawn = Now; changed(); }
    }

    // ---- Shapes ----

    private const double Dot = 6;

    /// <summary>What is meant to be a circle or a pill stays one. Pixels make it in steps.</summary>
    private static bool IsCircle(Rect r, double round) => Math.Min(r.Width, r.Height) / 2 is var most && round >= most - 0.5 && most < 46;
    internal static double Rounded(Rect r, double round, MenuLook look) => Math.Min(IsCircle(r, round) ? round : round * look.Soft, Math.Min(r.Width, r.Height) / 2);

    /// <summary>The outline of something with corners as round as this, in the way of the look. As round as half its height it is a circle.</summary>
    public static Geometry Outline(Rect r, double round, MenuLook? of = null)
    {
        var look = of ?? Now;
        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return Geometry.Empty;
        var most = Math.Min(r.Width, r.Height) / 2;
        var circle = IsCircle(r, round);
        round = Rounded(r, round, look);
        if (look.Edge == LookEdge.Round || look.Edge == LookEdge.Cut && circle || round < 3) return Freeze(new RectangleGeometry(r, round, round));
        var corner = new List<Point>(); // From the left side up to the top, for the corner at the top left.
        if (look.Edge == LookEdge.Cut) corner.AddRange([new(0, round * 0.56), new(round * 0.56, 0)]);
        else
        {
            var dot = Math.Min(Dot, Math.Max(2, round / 3));
            var last = double.NaN;
            for (var y = Math.Floor(round / dot) * dot; y >= 0; y -= dot)
            {
                var up = round - y - dot / 2;
                var x = Math.Round((round - Math.Sqrt(Math.Max(0, round * round - up * up))) / dot) * dot;
                if (double.IsNaN(last)) corner.Add(new(x, y + dot)); else if (x != last) corner.Add(new(last, y + dot));
                if (x != last) corner.Add(new(x, y + dot));
                last = x;
            }
            corner.Add(new(last, 0));
        }
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(At(corner[0], false, false), true, true);
            foreach (var p in corner.Skip(1)) c.LineTo(At(p, false, false), true, false);
            foreach (var p in Enumerable.Reverse(corner)) c.LineTo(At(p, true, false), true, false);
            foreach (var p in corner) c.LineTo(At(p, true, true), true, false);
            foreach (var p in Enumerable.Reverse(corner)) c.LineTo(At(p, false, true), true, false);
        }
        return Freeze(g);

        Point At(Point p, bool right, bool bottom) => new(right ? r.Right - p.X : r.Left + p.X, bottom ? r.Bottom - p.Y : r.Top + p.Y);
    }

    private static T Freeze<T>(T g) where T : Freezable { g.Freeze(); return g; }
}

/// <summary>A border with the corners of the look. In the classic one it is an ordinary border.</summary>
internal class LookBorder : Border
{
    /// <summary>What belongs to the look is drawn at its edges too. For large panels.</summary>
    public bool Touched { get; init; }
    /// <summary>It is the highlight.</summary>
    public bool Lit { get; init; }

    public LookBorder() => Theming.While(this, InvalidateVisual);

    protected override void OnRender(DrawingContext dc)
    {
        if (Touched) LookPaint.Behind(dc, new Rect(RenderSize), CornerRadius.TopLeft);
        if (!Draw(dc, this)) base.OnRender(dc);
        if (Lit) LookPaint.Lit(dc, new Rect(RenderSize), CornerRadius.TopLeft);
        if (Touched) LookPaint.Inside(dc, new Rect(RenderSize), CornerRadius.TopLeft);
    }

    /// <summary>Draws a border in the way of the look. False when it is one that draws itself.</summary>
    public static bool Draw(DrawingContext dc, Border b)
    {
        var look = Theming.Now;
        var (line, corner, all) = (b.BorderThickness.Left, b.CornerRadius, new Rect(b.RenderSize));
        if (look.Edge == LookEdge.Round && look.Soft == 1 || corner.TopLeft < 3 || corner.TopRight != corner.TopLeft || corner.BottomLeft != corner.TopLeft || corner.BottomRight != corner.TopLeft
            || b.BorderThickness.Top != line || b.BorderThickness.Right != line || b.BorderThickness.Bottom != line) return false;
        var inside = Rect.Inflate(all, -line / 2, -line / 2);
        if (inside.IsEmpty || inside.Width <= 0 || inside.Height <= 0) return true;
        dc.DrawGeometry(b.Background, line > 0 && b.BorderBrush is { } ink ? new Pen(ink, line) : null, Theming.Outline(inside, Math.Max(0, corner.TopLeft - line / 2)));
        return true;
    }
}

/// <summary>Something with the corners of the look that runs from place to place without any layout.</summary>
internal abstract class LookShape : FrameworkElement
{
    private static readonly DependencyProperty WhereProperty = DependencyProperty.Register("Where", typeof(Rect), typeof(LookShape), new FrameworkPropertyMetadata(new Rect(), FrameworkPropertyMetadataOptions.AffectsRender));
    // With round corners the graphics card moves this alone, and nothing is drawn again.
    private readonly RectangleGeometry _shape = new();
    private double _round, _set = -1;
    private Rect _to;
    private bool _plain = true;

    protected LookShape() { IsHitTestVisible = false; Theming.While(this, Again); }

    /// <summary>Whether what it draws depends on where it is by nothing but its outline.</summary>
    protected virtual bool Plain => Theming.Now.Edge == LookEdge.Round;
    protected abstract void Paint(DrawingContext dc, Geometry shape, Rect at, double round);

    protected sealed override void OnRender(DrawingContext dc)
    {
        if (_plain != Plain) { _plain = Plain; Put(_to); }
        var at = _plain ? _to : (Rect)GetValue(WhereProperty);
        Paint(dc, _plain ? _shape : Theming.Outline(at, _round), at, _round);
    }

    private void Again()
    {
        SetRound(_to, _round, 0);
        InvalidateVisual();
    }

    private void SetRound(Rect at, double round, int ms)
    {
        _round = round;
        var to = at.Width > 0 ? Theming.Rounded(at, round, Theming.Now) : round * Theming.Now.Soft;
        if (to == _set) return;
        _set = to;
        foreach (var p in new[] { RectangleGeometry.RadiusXProperty, RectangleGeometry.RadiusYProperty })
        {
            _shape.BeginAnimation(p, ms > 0 ? new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) : null, HandoffBehavior.SnapshotAndReplace);
            if (ms == 0) _shape.SetValue(p, to);
        }
    }

    protected void Put(Rect to)
    {
        _to = to;
        _shape.BeginAnimation(RectangleGeometry.RectProperty, null);
        _shape.Rect = to;
        BeginAnimation(WhereProperty, null);
        SetValue(WhereProperty, to);
    }

    protected void Run(Rect to, int ms, IEasingFunction ease)
    {
        _to = to;
        var run = new RectAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
        if (_plain) _shape.BeginAnimation(RectangleGeometry.RectProperty, run, HandoffBehavior.SnapshotAndReplace);
        else BeginAnimation(WhereProperty, run, HandoffBehavior.SnapshotAndReplace);
    }

    /// <param name="at">Where it goes.</param>
    protected void Rounded(Rect at, double round, int ms)
    {
        var other = round != _round;
        SetRound(at, round, ms);
        if (other && !_plain) InvalidateVisual();
    }
}
