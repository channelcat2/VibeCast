using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the parts of the page Airplanes share.</summary>
internal static class PlaneLook
{
    /// <summary>An aircraft from above, with its nose up, on a 24 by 24 square.</summary>
    public const string Shape = "M12 1.6C12.95 1.6 13.55 3 13.55 5V9.1L21.8 14.3V16.6L13.55 14V19L16 20.9V22.6L12 21.5 8 22.6V20.9L10.45 19V14L2.2 16.6V14.3L10.45 9.1V5C10.45 3 11.05 1.6 12 1.6Z";
    public static readonly Brush Glass = Made(new LinearGradientBrush(Color.FromArgb(0xD4, 0x12, 0x17, 0x20), Color.FromArgb(0xB8, 0x0A, 0x0E, 0x15), 90)),
        Rim = Made(new LinearGradientBrush(Color.FromArgb(0x50, 255, 255, 255), Color.FromArgb(0x14, 255, 255, 255), 90)),
        Line = Made(new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255))), Soft = Showcase.Soft;

    public static Brush Made(Brush b) { b.Freeze(); return b; }
    public static Brush Of(Color c, byte alpha = 255) => Made(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)));

    public static TextBlock Word(string text, double size, Brush? colour = null, bool bold = false)
    {
        var t = Ui.Label(text, size, colour, bold);
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }

    /// <summary>What kind of aircraft it is, in a few words.</summary>
    public static string Kind(PlaneForm f) => f switch
    {
        PlaneForm.Narrow => "Single-aisle airliner", PlaneForm.Wide => "Wide-body twinjet", PlaneForm.Jumbo => "Wide-body, 4 engines", PlaneForm.A380 => "Double-deck airliner", PlaneForm.FourEngines => "Four-engine jet",
        PlaneForm.Regional => "Regional jet", PlaneForm.Turboprop => "Turboprop", PlaneForm.Business => "Business jet", PlaneForm.Airlifter => "Airlifter", PlaneForm.Hercules => "Turboprop airlifter",
        PlaneForm.Small or PlaneForm.LowWing => "Light aircraft", PlaneForm.Helicopter => "Helicopter", PlaneForm.Glider => "Glider", _ => "Aircraft",
    };

    /// <summary>What it is called: the airline, or else what it calls itself.</summary>
    public static string Name(Plane p) => p.Airline ?? (p.Military ? "Military aircraft" : p.Callsign ?? p.TypeName ?? "Unknown aircraft");
    public static string Under(Plane p) => string.Join("  ·  ", new[] { p.Airline is not null || p.Military ? p.Callsign : null, p.TypeName is { } t && t != Name(p) ? t : Kind(PlaneForms.Of(p).Form) }.OfType<string>());

    public static string Heading(double degrees) => $"{(Math.Round(degrees) + 360) % 360:000}°";
    public static string Rate(double feet) => RegionInfo.CurrentRegion.IsMetric ? $"{feet * 0.00508:+0.0;-0.0;0} m/s" : $"{Math.Round(feet / 50) * 50:+#,0;-#,0;0} ft/min";
}

/// <summary>From one airport to the other as an arc, with the aircraft where it is on its way.</summary>
internal sealed class RouteArc : FrameworkElement
{
    private double _share = -1;
    private Color _colour = Colors.White;
    private static readonly Geometry Shape = Geometry.Parse(PlaneLook.Shape);

    public void Show(double share, Color colour)
    {
        if (Math.Abs(share - _share) < 0.0008 && colour == _colour) return;
        (_share, _colour) = (share, colour);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 100 : s.Width, 46);

    protected override void OnRender(DrawingContext d)
    {
        var (w, h) = (ActualWidth, ActualHeight);
        if (w < 20 || _share < 0) return;
        Point At(double u) => new(6 + (w - 12) * u, h - 8 - Math.Sin(u * Math.PI) * (h - 20));
        Geometry Way(double a, double b)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(At(a), false, false); for (var i = 1; i <= 40; i++) c.LineTo(At(a + (b - a) * i / 40), true, true); }
            g.Freeze();
            return g;
        }
        var bright = PlaneLook.Of(_colour);
        var u = Math.Clamp(_share, 0.03, 0.97);
        d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x58, 255, 255, 255)), 2.5) { DashStyle = new DashStyle([0.1, 2.6], 0), DashCap = PenLineCap.Round }, Way(u, 1));
        d.DrawGeometry(null, new Pen(bright, 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Way(0, u));
        d.DrawEllipse(bright, null, At(0), 5, 5);
        d.DrawEllipse(null, new Pen(PlaneLook.Of(Colors.White, 0xB0), 2.5), At(1), 4.5, 4.5);
        var (p, q) = (At(u - 0.01), At(u + 0.01));
        d.PushTransform(new TranslateTransform(At(u).X, At(u).Y));
        d.PushTransform(new RotateTransform(Math.Atan2(q.Y - p.Y, q.X - p.X) * 180 / Math.PI + 90));
        d.PushTransform(new ScaleTransform(1.25, 1.25));
        d.PushTransform(new TranslateTransform(-12, -12));
        d.DrawGeometry(Brushes.White, new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 10, 14, 20)), 1.4), Shape);
        for (var i = 0; i < 4; i++) d.Pop();
    }
}

/// <summary>All aircraft around the place as on a radar screen, with north at the top.</summary>
internal sealed class RadarView : Grid
{
    private sealed class Blips(RadarView of) : FrameworkElement { protected override void OnRender(DrawingContext d) => of.Draw(d); }

    private const double Wide = 252, R = 112, Mid = Wide / 2;
    private static readonly Geometry Shape = Geometry.Parse(PlaneLook.Shape);
    private readonly Blips _blips;
    private readonly RotateTransform _turn = new(0, Mid, Mid);
    private readonly TextBlock _range = PlaneLook.Word("", 17, PlaneLook.Soft);
    private Airspace? _air;
    private Aircraft? _target;
    private PlaneCamera _camera;
    private readonly Dictionary<int, Brush> _colours = [];

    public RadarView()
    {
        (Width, Height, IsHitTestVisible) = (Wide, Wide, false);
        var back = new DrawingGroup();
        using (var d = back.Open())
        {
            d.DrawEllipse(PlaneLook.Glass, new Pen(PlaneLook.Rim, 1.5), new(Mid, Mid), Mid - 1, Mid - 1);
            for (var i = 1; i <= 3; i++) d.DrawEllipse(null, new Pen(PlaneLook.Line, 1.2), new(Mid, Mid), R * i / 3, R * i / 3);
            for (var i = 0; i < 36; i++)
            {
                var (s, c) = Math.SinCos(i * Math.PI / 18);
                var inner = R - (i % 9 == 0 ? 11 : i % 3 == 0 ? 7 : 4);
                d.DrawLine(new Pen(PlaneLook.Line, i % 9 == 0 ? 2.2 : 1.2), new(Mid + s * R, Mid - c * R), new(Mid + s * inner, Mid - c * inner));
            }
        }
        back.Freeze();
        Children.Add(new Rectangle { Width = Wide, Height = Wide, Fill = PlaneLook.Made(new DrawingBrush(back)) });
        // The beam, as narrow slices that become fainter.
        var beam = new DrawingGroup();
        using (var d = beam.Open())
        {
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Wide, Wide));
            for (var i = 0; i < 40; i++)
            {
                double A(int k) => -k * 1.5 * Math.PI / 180;
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new(Mid, Mid), true, true);
                    c.LineTo(new(Mid + Math.Sin(A(i)) * R, Mid - Math.Cos(A(i)) * R), false, false);
                    c.LineTo(new(Mid + Math.Sin(A(i + 1)) * R, Mid - Math.Cos(A(i + 1)) * R), false, false);
                }
                d.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(62 * Math.Pow(1 - i / 40.0, 1.6)), 0x7F, 0xE0, 0xFF)), null, g);
            }
        }
        beam.Freeze();
        Children.Add(new Rectangle { Width = Wide, Height = Wide, Fill = PlaneLook.Made(new DrawingBrush(beam)), RenderTransform = _turn });
        Children.Add(_blips = new(this) { Width = Wide, Height = Wide });
        var north = PlaneLook.Word("N", 16, Ui.Text, true);
        (north.HorizontalAlignment, north.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Top);
        Children.Add(north.Margin(0, 15, 0, 0));
        (_range.HorizontalAlignment, _range.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Bottom);
        Children.Add(_range.Margin(0, 0, 0, 14));
    }

    private double _drawn;
    /// <summary>For each picture. The aircraft creep, so they are drawn anew only some times a second.</summary>
    public void Step(double t, Airspace air, Aircraft? target, PlaneCamera camera)
    {
        _turn.Angle = t * 60 % 360;
        if (t - _drawn is > 0 and < 0.12 && target == _target) return;
        (_drawn, _air, _target, _camera) = (t, air, target, camera);
        var range = OutsideView.Far(air.Range);
        if (_range.Text != range) _range.Text = range;
        _blips.InvalidateVisual();
    }

    private void Draw(DrawingContext d)
    {
        if (_air is null) return;
        d.DrawEllipse(PlaneLook.Soft, null, new(Mid, Mid), 2.5, 2.5);
        // Where the camera is and looks.
        var (ex, ez) = (_camera.Eye.X / Airspace.Edge * R, _camera.Eye.Z / Airspace.Edge * R);
        if (Math.Sqrt(ex * ex + ez * ez) is var off && off > R - 6) (ex, ez) = (ex / off * (R - 6), ez / off * (R - 6));
        var turn = Math.Atan2(_camera.Ahead.X, _camera.Ahead.Z);
        var cone = new StreamGeometry();
        using (var c = cone.Open())
        {
            c.BeginFigure(new(Mid + ex, Mid - ez), true, true);
            c.LineTo(new(Mid + ex + Math.Sin(turn - 0.6) * 34, Mid - ez - Math.Cos(turn - 0.6) * 34), false, false);
            c.LineTo(new(Mid + ex + Math.Sin(turn + 0.6) * 34, Mid - ez - Math.Cos(turn + 0.6) * 34), false, false);
        }
        d.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), null, cone);
        foreach (var s in _air.All.OrderBy(s => s == _target))
        {
            var (x, y) = (s.P.X / Airspace.Edge * R, -s.P.Z / Airspace.Edge * R);
            if (x * x + y * y > (R - 5) * (R - 5)) continue;
            var on = s == _target;
            if (!_colours.TryGetValue(s.Livery, out var b)) _colours[s.Livery] = b = PlaneLook.Of(Liveries.Accent(s.Livery));
            d.PushTransform(new TranslateTransform(Mid + x, Mid + y));
            if (on) d.DrawEllipse(null, new Pen(Brushes.White, 1.8), default, 13, 13);
            d.PushTransform(new RotateTransform(s.Track));
            var size = on ? 0.82 : 0.5;
            d.PushTransform(new ScaleTransform(size, size));
            d.PushTransform(new TranslateTransform(-12, -12));
            d.PushOpacity(s.Seen);
            d.DrawGeometry(on ? Brushes.White : b, null, Shape);
            for (var i = 0; i < 5; i++) d.Pop();
        }
    }
}

/// <summary>The brackets around the aircraft that the camera goes to. They close around it and fade.</summary>
internal sealed class Reticle : Canvas
{
    private readonly TranslateTransform _place = new();
    private readonly ScaleTransform _size = new();
    private const double Half = 100;

    public Reticle()
    {
        (IsHitTestVisible, Opacity) = (false, 0);
        foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var g = Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M{x * (Half - 26)} {y * Half * 0.6}H{x * (Half - 8)}Q{x * Half} {y * Half * 0.6} {x * Half} {y * (Half * 0.6 - 8)}V{y * (Half * 0.6 - 26)}"));
            Children.Add(new Path { Data = g, Stroke = Brushes.White, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
        RenderTransform = new TransformGroup { Children = { _size, _place } };
    }

    public void Put(Point at) => (_place.X, _place.Y) = (at.X, at.Y);

    /// <param name="wide">How wide it is once it has closed.</param>
    public void Close(double wide)
    {
        var to = wide / 2 / Half;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_size, p, to, 900, from: to * 1.9);
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(500))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2600))));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3600))));
        BeginAnimation(OpacityProperty, a, HandoffBehavior.SnapshotAndReplace);
    }
    public void Hide() => Ui.Animate(this, OpacityProperty, 0, 200);
}

/// <summary>In the cockpit: where the nose points, how it lies to the horizon, and where it flies to. As on the glass in front of a pilot.</summary>
internal sealed class HeadUp : FrameworkElement
{
    private static readonly Color Green = Color.FromRgb(0x7D, 0xFF, 0xB0);
    private static readonly Pen Thin = Made(2, 0xF0), Thick = Made(2.6, 0xFF), Under = new(PlaneLook.Of(Color.FromRgb(4, 20, 14), 0x78), 5.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private static readonly Brush Ink = PlaneLook.Of(Green, 0xF0), Dark = PlaneLook.Of(Color.FromRgb(6, 12, 16), 0x66);
    private static Pen Made(double wide, byte alpha) { var p = new Pen(PlaneLook.Of(Green, alpha), wide) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
    private PlaneCamera _camera;
    private Aircraft? _of;

    public HeadUp() => (IsHitTestVisible, Opacity) = (false, 0);

    public void Step(PlaneCamera camera, Aircraft of) { (_camera, _of) = (camera, of); InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        if (_of is not { } s || ActualHeight < 1) return;
        var (w, h) = (ActualWidth, ActualHeight);
        var dots = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Text(string t, double size) => new(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, Ink, dots);
        Point? On(double turn, double up) => _camera.Spot(_camera.Eye + PlaneCamera.Way((float)turn, (float)up) * 50) is { } q ? new(w / 2 + q.X * h, q.Y * h) : null;
        var head = Math.Atan2(_camera.Ahead.X, _camera.Ahead.Z);

        // The compass, a line of degrees at the top.
        const double wide = 330, each = 11;
        var degrees = (head * 180 / Math.PI + 360) % 360;
        var top = h * 0.085;
        d.DrawRoundedRectangle(Dark, null, new Rect(w / 2 - wide - 14, top - 12, wide * 2 + 28, 62), 14, 14);
        for (var g = (int)Math.Ceiling((degrees - wide / each) / 5) * 5; g <= degrees + wide / each; g += 5)
        {
            var x = w / 2 + (g - degrees) * each;
            d.DrawLine(Thin, new(x, top), new(x, top + (g % 10 == 0 ? 13 : 7)));
            if (g % 30 != 0) continue;
            var t = Text(((g + 360) % 360) switch { 0 => "N", 90 => "E", 180 => "S", 270 => "W", var o => $"{o / 10:00}" }, 20);
            d.DrawText(t, new(x - t.Width / 2, top + 15));
        }
        d.DrawLine(Thick, new(w / 2 - 8, top - 22), new(w / 2, top - 12));
        d.DrawLine(Thick, new(w / 2 + 8, top - 22), new(w / 2, top - 12));

        // With a dark edge, to be seen before clouds too.
        void Line(Pen pen, Point a, Point b) { d.DrawLine(Under, a, b); d.DrawLine(pen, a, b); }
        // Lines every five degrees above and below the horizon. They lean with the aircraft, as the land does.
        for (var p = -20; p <= 20; p += 5)
        {
            var reach = p == 0 ? 0.21 : 0.075;
            foreach (var side in new[] { -1, 1 })
            {
                if (On(head + side * 0.035, p * Math.PI / 180) is not { } a || On(head + side * (0.035 + reach), p * Math.PI / 180) is not { } b || a.Y < h * 0.19 || a.Y > h * 0.62) continue;
                Line(p == 0 ? Thick : Thin, a, b);
                if (p == 0) continue;
                Line(Thin, b, new(b.X, b.Y + (p > 0 ? 9 : -9)));
                var t = Text($"{Math.Abs(p)}", 17);
                d.DrawText(t, new(side > 0 ? b.X + 8 : b.X - 8 - t.Width, b.Y - t.Height / 2));
            }
        }
        // Where it really flies to: along its way, and up or down as it climbs.
        var climb = Math.Atan2(s.Plane.Climb / 60 * 0.3048, Math.Max(40, s.Plane.Knots) * 0.5144);
        if (On(s.Heading, climb) is { } to && to.Y > 0 && to.Y < h)
        {
            d.DrawEllipse(null, Under, to, 9, 9);
            d.DrawEllipse(null, Thick, to, 9, 9);
            Line(Thick, new(to.X - 30, to.Y), new(to.X - 9, to.Y));
            Line(Thick, new(to.X + 9, to.Y), new(to.X + 30, to.Y));
            Line(Thick, new(to.X, to.Y - 20), new(to.X, to.Y - 9));
        }
    }
}

/// <summary>One flight in the line at the bottom of the page.</summary>
internal sealed class FlightCard : Grid
{
    public const double Wide = 236, High = 148, Gap = 16;
    private readonly TextBlock _name = PlaneLook.Word("", 21, bold: true), _under = PlaneLook.Word("", 16, PlaneLook.Soft);
    private readonly Image _picture = new() { Stretch = Stretch.Uniform, Opacity = 0, Height = 78, Margin = new Thickness(10, 8, 10, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly Path _waiting = new() { Data = Geometry.Parse(PlaneLook.Shape), Fill = PlaneLook.Line, Width = 40, Height = 40, Stretch = Stretch.Uniform, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform(90), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 26, 0, 0) };
    private readonly Border _rim, _stripe;
    private readonly TranslateTransform _move = new();
    private readonly ScaleTransform _size = new(1, 1);
    private (int, int)? _shown;

    /// <summary>None is the card for all flights.</summary>
    public Aircraft? Of { get; }

    public FlightCard(Aircraft? of)
    {
        Of = of;
        (Width, Height, Cursor, RenderTransformOrigin) = (Wide, High, System.Windows.Input.Cursors.Hand, new Point(0.5, 0.9));
        RenderTransform = new TransformGroup { Children = { _size, _move } };
        Children.Add(new Border { CornerRadius = new CornerRadius(20), Background = PlaneLook.Glass, BorderBrush = PlaneLook.Rim, BorderThickness = new Thickness(1.5) });
        Children.Add(_waiting);
        Children.Add(_picture);
        var words = Ui.Stack(_name, _under);
        words.VerticalAlignment = VerticalAlignment.Bottom;
        Children.Add(words.Margin(18, 0, 12, 14));
        Children.Add(_stripe = new Border { Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(18, 0, 18, 5), HorizontalAlignment = HorizontalAlignment.Left, Width = 34 });
        Children.Add(_rim = new Border { CornerRadius = new CornerRadius(20), BorderBrush = Brushes.White, BorderThickness = new Thickness(3), Opacity = 0 });
        if (of is null)
        {
            _waiting.Visibility = Visibility.Collapsed;
            _name.Text = "All flights";
            _stripe.Background = Ui.Accent;
            var fan = new Canvas { Width = 120, Height = 70, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 0, 0) };
            foreach (var (x, y, turn, size, light) in new[] { (6, 26, 60, 26.0, 0.55), (42, 6, 78, 38.0, 1.0), (88, 34, 95, 22.0, 0.4) })
            {
                var p = new Path { Data = Geometry.Parse(PlaneLook.Shape), Fill = Ui.Text, Opacity = light, Width = size, Height = size, Stretch = Stretch.Uniform, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform(turn) };
                Canvas.SetLeft(p, x); Canvas.SetTop(p, y);
                fan.Children.Add(p);
            }
            Children.Add(fan);
        }
    }

    public void Tell(PlanePortraits portraits, int pixels, int count)
    {
        if (Of is not { } s) { _under.Text = count == 1 ? "1 aircraft" : $"{count} aircraft"; return; }
        var p = s.Plane;
        _name.Text = PlaneLook.Name(p);
        _under.Text = PlaneLook.Under(p);
        if (_shown == (s.Frame.Number, s.Livery)) return;
        _shown = (s.Frame.Number, s.Livery);
        _stripe.Background = PlaneLook.Of(Liveries.Accent(s.Livery));
        portraits.Get(s.Frame.Number, s.Livery, pixels, picture => { _picture.Source = picture; Ui.Animate(_picture, OpacityProperty, 1, 350); Ui.Animate(_waiting, OpacityProperty, 0, 250); });
    }

    public void Put(double x, bool at)
    {
        if (at) { _move.BeginAnimation(TranslateTransform.XProperty, null); _move.X = x; }
        else Ui.Animate(_move, TranslateTransform.XProperty, x, 380);
    }

    public bool Focused
    {
        set
        {
            Ui.Animate(_rim, OpacityProperty, value ? 1 : 0, 160);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_size, p, value ? 1.10 : 1, 260);
            Panel.SetZIndex(this, value ? 1 : 0);
        }
    }
}
