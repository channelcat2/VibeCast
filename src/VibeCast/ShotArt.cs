using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>The pictures of shots: holes, splinters and smoke. Drawn once for the size of the screen. For the interface thread.</summary>
internal static partial class ShotArt
{
    public const int Holes = 3, Shards = 3;

    /// <param name="Wide">How large it is on a page that is 1080 high.</param>
    internal sealed record Picture(byte[] Bytes, int PixelsWide, int PixelsHigh, double Wide, double High)
    {
#if DEBUG
        public BitmapSource? Image { get; init; }
#endif
    }

    /// <summary>All that can be needed for a shot of somebody with this colour.</summary>
    public static IEnumerable<string> Names(int colour) =>
        [.. Enumerable.Range(0, Holes).Select(i => $"hole{i}"), .. Enumerable.Range(0, Shards).Select(i => $"shard{i}"), "flash", "puff", "shell", $"streak/{colour}", $"cross/{colour}"];

    public static Picture Make(string name, double scale)
    {
        var visual = new DrawingVisual();
        double wide, high;
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            (wide, high) = Draw(dc, name);
        }
        var (w, h) = ((int)Math.Ceiling(wide * scale), (int)Math.Ceiling(high * scale));
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        var bytes = new byte[w * h * 4];
        bitmap.CopyPixels(bytes, w * 4, 0);
        return new(bytes, w, h, wide, high)
        {
#if DEBUG
            Image = bitmap,
#endif
        };
    }

    private static SolidColorBrush Ink(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));
    private static Point On(double x, double y, double angle, double far) => new(x + Math.Cos(angle) * far, y + Math.Sin(angle) * far);

    private static StreamGeometry Shape(IReadOnlyList<Point> points, bool closed)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(points[0], closed, closed); c.PolyLineTo([.. points.Skip(1)], true, true); }
        return g;
    }

    private static (double, double) Draw(DrawingContext dc, string name)
    {
        if (name.StartsWith("poke."))
        {
            // An emoji, or what is done.
            if (Emoji.Picture(name[5..]) is { } sign) { dc.PushTransform(new ScaleTransform(80, 80)); dc.DrawDrawing(sign); dc.Pop(); }
            return (80, 80);
        }
        if (name.StartsWith("big."))
        {
            if (Emoji.Picture(name[4..]) is { } sign) { dc.PushTransform(new ScaleTransform(260, 260)); dc.DrawDrawing(sign); dc.Pop(); }
            return (260, 260);
        }
        var kind = name.Split('/')[0];
        var tone = name.Contains('/') ? Faces.Tone(int.Parse(name.Split('/')[1])) : Colors.White;
        if (kind.StartsWith("hole")) return Hole(dc, kind[^1] - '0');
        if (kind.StartsWith("shard"))
        {
            var r = new Random(kind[^1]);
            dc.DrawGeometry(Ink(0xD0, 0xE4, 0xF1, 0xFB), new Pen(Ink(0xC0, 0x20, 0x2A, 0x38), 1), Shape([new(2 + r.Next(6), 2), new(20 + r.Next(4), 6 + r.Next(8)), new(6 + r.Next(8), 24)], true));
            return (26, 26);
        }
        switch (kind)
        {
            case "flash":
            {
                foreach (var (far, near, ink) in new[] { (58.0, 26.0, Ink(0xE8, 0xFF, 0x8A, 0x1F)), (42.0, 19.0, Ink(0xFF, 0xFF, 0xD0, 0x3A)), (24.0, 13.0, Ink(0xFF, 0xFF, 0xFB, 0xE8)) })
                    dc.DrawGeometry(ink, null, Shape([.. Enumerable.Range(0, 16).Select(i => On(60, 60, i * Math.PI / 8 + 0.2, i % 2 == 0 ? far * (i % 4 == 0 ? 1 : 0.78) : near))], true));
                return (120, 120);
            }
            case "puff":
                dc.DrawEllipse(new RadialGradientBrush([new(Color.FromArgb(0xB4, 0xF2, 0xF2, 0xF4), 0), new(Color.FromArgb(0x78, 0xE4, 0xE4, 0xEA), 0.55), new(Color.FromArgb(0, 0xE0, 0xE0, 0xE8), 1)]), null, new(30, 30), 30, 30);
                return (60, 60);
            case "shell":
                dc.DrawRoundedRectangle(Ink(0xFF, 0xE8, 0xB0, 0x3C), new Pen(Ink(0xC0, 0x5A, 0x3C, 0x10), 1), new(1, 1, 15, 7), 2, 2);
                dc.DrawRectangle(Ink(0xFF, 0xB8, 0x80, 0x24), null, new(1, 1, 3, 7));
                return (17, 9);
            case "streak":
                dc.DrawRoundedRectangle(new LinearGradientBrush([new(Color.FromArgb(0, tone.R, tone.G, tone.B), 0), new(tone, 0.7), new(Colors.White, 0.95)], new Point(0, 0), new Point(1, 0)), null, new(0, 1, 110, 7), 3.5, 3.5);
                return (110, 9);
            case "beam":
                // Lies along X, and is drawn out to where it shines.
                dc.DrawRectangle(new LinearGradientBrush([new(Color.FromArgb(0, tone.R, tone.G, tone.B), 0), new(Color.FromArgb(0x70, tone.R, tone.G, tone.B), 0.32), new(Color.FromArgb(0xFF, (byte)(tone.R / 2 + 127), (byte)(tone.G / 2 + 127), (byte)(tone.B / 2 + 127)), 0.45), new(Colors.White, 0.5), new(Color.FromArgb(0xFF, (byte)(tone.R / 2 + 127), (byte)(tone.G / 2 + 127), (byte)(tone.B / 2 + 127)), 0.55), new(Color.FromArgb(0x70, tone.R, tone.G, tone.B), 0.68), new(Color.FromArgb(0, tone.R, tone.G, tone.B), 1)], new Point(0, 0), new Point(0, 1)), null, new(0, 0, 100, 20));
                return (100, 20);
            case "dot":
                dc.DrawEllipse(new RadialGradientBrush([new(Colors.White, 0), new(Colors.White, 0.16), new(tone, 0.26), new(Color.FromArgb(0x90, tone.R, tone.G, tone.B), 0.45), new(Color.FromArgb(0, tone.R, tone.G, tone.B), 1)]), null, new(40, 40), 40, 40);
                return (80, 80);
            case "cross":
            {
                // Seen on snow and in the night: dark around, and in the colour of whoever aims.
                foreach (var (ink, thick) in new[] { ((Brush)Ink(0xB0, 0, 0, 0), 9.0), (new SolidColorBrush(Color.FromRgb((byte)(tone.R / 2 + 127), (byte)(tone.G / 2 + 127), (byte)(tone.B / 2 + 127))), 4.5) })
                {
                    var pen = new Pen(ink, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawEllipse(null, pen, new(50, 50), 27, 27);
                    foreach (var (x, y) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) dc.DrawLine(pen, new(50 + x * 18, 50 + y * 18), new(50 + x * 42, 50 + y * 42));
                    dc.DrawEllipse(ink, null, new(50, 50), thick / 2, thick / 2);
                }
                return (100, 100);
            }
            default: return Thing(dc, name);
        }
    }

    /// <summary>A jagged hole in glass, with what is behind the screen: nothing.</summary>
    private static (double, double) Hole(DrawingContext dc, int which)
    {
        const double m = 105;
        var r = new Random(71 + which * 13);
        double Some(double from, double to) => from + r.NextDouble() * (to - from);
        var rays = Enumerable.Range(0, 11).Select(i => (Angle: (i + Some(-0.3, 0.3)) * Math.Tau / 11, Far: Some(58, 100))).ToList();
        void Line(IReadOnlyList<Point> p, double thick)
        {
            // Each crack has a dark side and one that catches the light.
            var g = Shape(p, false);
            dc.PushTransform(new TranslateTransform(1.4, 1.6));
            dc.DrawGeometry(null, new Pen(Ink(0xA0, 0, 0, 0), thick + 0.8) { LineJoin = PenLineJoin.Bevel }, g);
            dc.Pop();
            dc.DrawGeometry(null, new Pen(Ink(0xE6, 0xF4, 0xF9, 0xFF), thick) { LineJoin = PenLineJoin.Bevel }, g);
        }
        dc.DrawEllipse(new RadialGradientBrush([new(Color.FromArgb(0x70, 0xE8, 0xF2, 0xFF), 0.2), new(Color.FromArgb(0, 0xE8, 0xF2, 0xFF), 1)]), null, new(m, m), 70, 70);
        foreach (var (angle, far) in rays)
        {
            List<Point> way = [On(m, m, angle, 26)];
            for (var at = 42.0; at < far; at += Some(14, 24)) way.Add(On(m, m, angle + Some(-0.10, 0.10), at));
            way.Add(On(m, m, angle + Some(-0.08, 0.08), far));
            Line(way, 1.7);
        }
        foreach (var ring in new[] { 46.0, 68.0 })
            for (var i = 0; i < rays.Count; i++)
            {
                if (r.NextDouble() < (ring < 50 ? 0.25 : 0.55)) continue;
                var (a, b) = (rays[i].Angle, rays[(i + 1) % rays.Count].Angle + (i == rays.Count - 1 ? Math.Tau : 0));
                Line([On(m, m, a, ring + Some(-5, 5)), On(m, m, (a + b) / 2, ring + Some(-4, 1)), On(m, m, b, ring + Some(-5, 5))], 1.2);
            }
        var edge = Enumerable.Range(0, 15).Select(i => (Angle: (i + Some(-0.25, 0.25)) * Math.Tau / 15, Far: i % 2 == 0 ? Some(32, 40) : Some(23, 29))).ToList();
        dc.DrawGeometry(Ink(0xFF, 0xF2, 0xF7, 0xFD), new Pen(Ink(0x90, 0, 0, 0), 1.5), Shape([.. edge.Select(e => On(m, m, e.Angle, e.Far + 4))], true));
        dc.DrawGeometry(new RadialGradientBrush([new(Color.FromRgb(0, 0, 0), 0.55), new(Color.FromRgb(0x24, 0x27, 0x30), 1)]) { GradientOrigin = new(0.55, 0.6), Center = new(0.55, 0.6) }, null, Shape([.. edge.Select(e => On(m, m, e.Angle, e.Far))], true));
        return (2 * m, 2 * m);
    }
}
