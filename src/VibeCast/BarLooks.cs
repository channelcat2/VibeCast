using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>How everything in the quick menu moves. Nothing of it is laid out for that: only shapes, places and colours are others.</summary>
internal static class BarMoves
{
    internal static readonly IEasingFunction Out = Freeze(new QuinticEase { EasingMode = EasingMode.EaseOut });
    /// <summary>A little too far and back.</summary>
    internal static readonly IEasingFunction Springy = Freeze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 });
    private static IEasingFunction Freeze(EasingFunctionBase e) { e.Freeze(); return e; }

    public static void Colour(Animatable what, DependencyProperty property, Color to, int ms) => what.BeginAnimation(property, new ColorAnimation(to, TimeSpan.FromMilliseconds(ms)), HandoffBehavior.SnapshotAndReplace);
    public static void Size(ScaleTransform s, double to, int ms, double? from = null, int wait = 0)
    {
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(s, p, to, ms, wait, from, Springy);
    }
}

/// <summary>What a card or the bar lies on: dark glass with a light rim, and in it a glow in the colour of what it is about. It grows and shrinks into the next one.</summary>
internal sealed class Plate : LookShape
{
    private readonly GradientStop _near = new(Colors.Transparent, 0), _far = new(Colors.Transparent, 0);
    private readonly Brush _glow, _echo;
    private readonly double _corner;
    private Rect _at = Rect.Empty;

    public Plate(double round)
    {
        Rounded(default, _corner = round, 0);
        _glow = new RadialGradientBrush { Center = new(0.14, -0.1), GradientOrigin = new(0.14, -0.1), RadiusX = 0.62, RadiusY = 1.25, GradientStops = { _near, new(Colors.Transparent, 1) } };
        _echo = new RadialGradientBrush { Center = new(0.94, 1.15), GradientOrigin = new(0.94, 1.15), RadiusX = 0.5, RadiusY = 1.0, GradientStops = { _far, new(Colors.Transparent, 1) } };
    }

    protected override bool Plain => base.Plain && Theming.Now.Touch == LookTouch.None;

    protected override void Paint(DrawingContext dc, Geometry shape, Rect at, double round)
    {
        if (!Plain) LookPaint.Behind(dc, at, round);
        dc.DrawGeometry(Theming.Plate, null, shape);
        dc.DrawGeometry(_glow, null, shape);
        dc.DrawGeometry(_echo, null, shape);
        if (!Plain) LookPaint.Inside(dc, at, round);
        dc.DrawGeometry(null, new Pen(Theming.Rim, Theming.RimWide), shape);
    }

    internal Rect On => _at;
    public void To(Rect to, Color tint, bool moving)
    {
        tint = Theming.Now.Tint(tint);
        var (near, far) = (Color.FromArgb(0x5E, tint.R, tint.G, tint.B), Color.FromArgb(0x3A, tint.R, tint.G, tint.B));
        BarMoves.Colour(_near, GradientStop.ColorProperty, near, moving ? 320 : 0);
        BarMoves.Colour(_far, GradientStop.ColorProperty, far, moving ? 320 : 0);
        if (to == _at) return;
        Rounded(to, _corner, 0);
        if (moving && !_at.IsEmpty) Run(to, 360, BarMoves.Out); else Put(to);
        _at = to;
    }
}

/// <summary>The one highlight, gold in the classic look. It glides from what one was on to what one is on now, and lies under the words.</summary>
internal sealed class Gleam : LookShape
{
    private Rect _at = Rect.Empty;

    public Gleam() { Opacity = 0; }
    protected override void Paint(DrawingContext dc, Geometry shape, Rect at, double round)
    {
        var halo = Theming.Now.Halo;
        dc.DrawGeometry(null, Soft(0x26, 13, halo), shape);
        dc.DrawGeometry(null, Soft(0x30, 6, halo), shape);
        dc.DrawGeometry(Theming.Gleam, Soft(0x70, 1.5, Colors.White), shape);
        if (!Plain) LookPaint.Lit(dc, at, round);
    }

    internal Rect On => _at;

    /// <param name="from">Where it sets out when nothing had it.</param>
    public void To(Rect to, double round, bool moving, Rect? from = null)
    {
        if (to == _at) return;
        var first = _at.IsEmpty;
        _at = to;
        Rounded(to, round, moving && !first ? 180 : 0);
        if (!moving) { Put(to); BeginAnimation(OpacityProperty, null); Opacity = 1; return; }
        if (first)
        {
            Put(from ?? Rect.Inflate(to, -to.Width * 0.12, -to.Height * 0.12));
            Ui.Animate(this, OpacityProperty, 1, 110);
        }
        Run(to, 300, BarMoves.Springy);
    }

    public void Hide(bool moving)
    {
        if (_at.IsEmpty) return;
        _at = Rect.Empty;
        if (moving) Ui.Animate(this, OpacityProperty, 0, 110); else { BeginAnimation(OpacityProperty, null); Opacity = 0; }
    }

    private static Pen Soft(byte alpha, double wide, Color c) { var p = new Pen(new SolidColorBrush(MenuLook.Thin(c, alpha)), wide); p.Freeze(); return p; }
}

/// <summary>How far a slider is, with a knob. It runs to where it is put.</summary>
internal sealed class SliderLine : FrameworkElement
{
    private const double Thick = 12, Knob = 26;
    private static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(SliderLine), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    private readonly Brush _ink, _rest;
    private double _to = -1;

    public SliderLine(Brush ink, Brush rest) { (_ink, _rest, Height) = (ink, rest, 40); }

    public void To(double level, bool moving)
    {
        level = Math.Clamp(level, 0, 1);
        if (level == _to) return;
        (var first, _to) = (_to < 0, level);
        Ui.Animate(this, AtProperty, level, moving && !first ? 160 : 0);
    }

    /// <summary>The level at this place of it.</summary>
    public double At(double x) => Math.Clamp((x - Knob / 2) / Math.Max(1, ActualWidth - Knob), 0, 1);

    protected override void OnRender(DrawingContext dc)
    {
        var (w, y, at) = (ActualWidth, ActualHeight / 2, (double)GetValue(AtProperty));
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        dc.DrawRoundedRectangle(_rest, null, new Rect(0, y - Thick / 2, w, Thick), Thick / 2, Thick / 2);
        var x = Knob / 2 + at * Math.Max(0, w - Knob);
        dc.DrawRoundedRectangle(_ink, null, new Rect(0, y - Thick / 2, x, Thick), Thick / 2, Thick / 2);
        dc.DrawEllipse(_ink, null, new Point(x, y), Knob / 2, Knob / 2);
    }
}

/// <summary>What plays, at the top of its card: a picture, the title and how far it is. The time goes on while one looks at it.</summary>
internal sealed class NowHero : Grid, IGoesOn
{
    private const double Wide = 248, High = 140, Words = 640;
    private readonly Func<MenuCard?> _now;
    private readonly TextBlock _title = One(33, Ui.Text, true), _detail = One(23, Theming.Dim, false);
    private readonly ScaleTransform _far = new(0, 1);
    private readonly Grid _line;

    /// <param name="mark">What stands there while no picture is.</param>
    public NowHero(Func<MenuCard?> now, Brush fill, Func<double, FrameworkElement>? mark)
    {
        _now = now;
        var frame = new Grid { Width = Wide, Height = High, Clip = Round(Wide, High, 18), Background = fill };
        if (mark is not null) { var m = mark(54); (m.HorizontalAlignment, m.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); frame.Children.Add(m); }
        var picture = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
        frame.Children.Add(picture);
        _line = new Grid
        {
            Width = Words, Height = 8, Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Clip = Round(Words, 8, 4),
            Children = { new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255)) }, new Rectangle { Fill = Theming.Gleam, RenderTransform = _far } },
        };
        var words = Ui.Stack(_title, _detail.Margin(0, 4, 0, 0), _line);
        words.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { frame, words.Margin(28, 0, 6, 0) } });
        GoOn();
        if (now()?.Picture is { } loading) Load(loading);

        async void Load(Task<System.Windows.Media.Imaging.BitmapSource?> from)
        {
            try { if (await from is { } image) { picture.Source = image; Ui.Animate(picture, OpacityProperty, 1, 260); } }
            catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
        }
    }

    public void GoOn()
    {
        if (_now() is not { } now) return;
        (_title.Text, _detail.Text) = (now.Title, now.Detail);
        _detail.Visibility = now.Detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _line.Visibility = now.Progress > 0 ? Visibility.Visible : Visibility.Collapsed;
        _far.ScaleX = Math.Clamp(now.Progress, 0, 1);
    }

    private static TextBlock One(double size, Brush ink, bool bold)
    {
        var t = Ui.Label("", size, ink, bold, Words);
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }
    private static Geometry Round(double w, double h, double r) { var g = new RectangleGeometry(new Rect(0, 0, w, h), r, r); g.Freeze(); return g; }
}

/// <summary>Something on a card that is another every second, and is told so.</summary>
internal interface IGoesOn { void GoOn(); }
