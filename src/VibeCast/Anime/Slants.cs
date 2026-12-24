using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>The shapes of the anime pages, as on a page of a manga: slanted panels, speed lines, dots and speech bubbles.</summary>
internal static class Slants
{
    /// <summary>How far a panel leans, for each unit of its height.</summary>
    public const double Lean = 0.13;

    private static readonly Dictionary<(double, double, double), Geometry> Made = [];

    /// <summary>A panel that leans to the right, with round corners. It fills a box of this size.</summary>
    public static Geometry Panel(double w, double h, double round)
    {
        if (Made.TryGetValue((w, h, round), out var known)) return known;
        var lean = h * Lean;
        return Made[(w, h, round)] = Shape([new(lean, 0), new(w, 0), new(w - lean, h), new(0, h)], round);
    }

    /// <summary>Straight lines from corner to corner, with each corner made round.</summary>
    public static Geometry Shape(Point[] at, double round)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < at.Length; i++)
            {
                var (before, here, after) = (at[(i + at.Length - 1) % at.Length], at[i], at[(i + 1) % at.Length]);
                Point To(Point p) { var v = p - here; return here + v * Math.Min(0.5, round / v.Length); }
                if (i == 0) c.BeginFigure(To(before), true, true); else c.LineTo(To(before), true, true);
                c.QuadraticBezierTo(here, To(after), true, true);
            }
        g.Freeze();
        return g;
    }

    /// <summary>A speech bubble with its tail at the right.</summary>
    public static Geometry Bubble(double w, double h, double tail)
    {
        var body = new RectangleGeometry(new Rect(0, 0, w, h), 34, 34);
        var point = Shape([new(w - 40, h * 0.42), new(w + tail, h * 0.30), new(w - 40, h * 0.70)], 5);
        var g = Geometry.Combine(body, point, GeometryCombineMode.Union, null);
        g.Freeze();
        return g;
    }

    /// <summary>Lines that burst out from the middle.</summary>
    public static readonly Lazy<Geometry> Burst = new(() =>
    {
        var (g, r) = (new StreamGeometry(), new Random(5));
        using (var c = g.Open())
            for (var i = 0; i < 64; i++)
            {
                var a = (i + r.NextDouble() * 0.7) / 64 * Math.Tau;
                var (from, to, wide) = (300 + r.NextDouble() * 90, 520 + r.NextDouble() * 210, 0.006 + r.NextDouble() * 0.014);
                Point At(double angle, double far) => new(Math.Cos(angle) * far * 0.82, Math.Sin(angle) * far);
                c.BeginFigure(At(a, from), true, true);
                c.LineTo(At(a - wide, to), false, false);
                c.LineTo(At(a + wide, to), false, false);
            }
        g.Freeze();
        return g;
    });

    /// <summary>Printed dots that become smaller towards the left, as one picture, so that they cost nothing while things move under them.</summary>
    public static readonly Lazy<BitmapSource> Dots = new(() =>
    {
        const int w = 1100, h = 660;
        const double step = 15;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
            for (var row = 0; row * step / 2 < h; row++)
                for (var x = row % 2 * step / 2; x < w; x += step)
                {
                    var y = row * step / 2;
                    var size = step * 0.42 * Math.Clamp((x / w) * 1.15 - 0.1 - Math.Abs(y / h - 0.35) * 0.35, 0, 1);
                    if (size > 0.7) dc.DrawEllipse(Brushes.White, null, new(x, y), size, size);
                }
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    });
}
