using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace VibeCast;

// What flies out of the things in the hands of the characters.
internal static partial class ShotArt
{
    private static readonly Color[] Bright = [Color.FromRgb(0xFF, 0x4D, 0x6D), Color.FromRgb(0xFF, 0xC2, 0x3C), Color.FromRgb(0x3E, 0xC9, 0x8E), Color.FromRgb(0x46, 0x9B, 0xFF), Color.FromRgb(0xB2, 0x6B, 0xFF), Color.FromRgb(0xFF, 0x8A, 0x3C)];

    private static RadialGradientBrush Round(Color light, Color dark) => new([new(light, 0), new(dark, 1)]) { GradientOrigin = new(0.35, 0.3), Center = new(0.45, 0.42), RadiusX = 0.62, RadiusY = 0.62 };
    private static Color C(uint rgb, byte a = 255) => Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static SolidColorBrush B(uint rgb, byte a = 255) => new(C(rgb, a));

    /// <summary>A drop of something, round and with a light on it.</summary>
    private static (double, double) Drop(DrawingContext dc, double size, uint light, uint dark)
    {
        var r = size / 2;
        dc.DrawEllipse(Round(C(light), C(dark)), null, new(r, r), r - 0.5, r - 0.5);
        dc.DrawEllipse(B(0xFFFFFF, 0xA0), null, new(r * 0.7, r * 0.6), r * 0.22, r * 0.18);
        return (size, size);
    }

    /// <summary>What hit the glass: a wet blot with arms and drops around it.</summary>
    private static (double, double) Blot(DrawingContext dc, double half, int seed, uint light, uint dark, uint? seeds)
    {
        var r = new Random(seed);
        double Some(double from, double to) => from + r.NextDouble() * (to - from);
        // An uneven edge with a few long tongues, drawn round.
        var edge = Enumerable.Range(0, 30).Select(i => On(half, half, i * Math.Tau / 30, half * (0.44 + 0.05 * Math.Sin(i * 1.3 + seed) + Some(-0.03, 0.03) + (r.NextDouble() < 0.26 ? Some(0.12, 0.38) : 0)))).ToList();
        var round = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var c = round.Open())
        {
            Point Middle(int i) => new((edge[i % 30].X + edge[(i + 1) % 30].X) / 2, (edge[i % 30].Y + edge[(i + 1) % 30].Y) / 2);
            c.BeginFigure(Middle(29), true, true);
            for (var i = 0; i < 30; i++) c.QuadraticBezierTo(edge[i], Middle(i), true, true);
        }
        Geometry all = round;
        void Also(Geometry g) => all = Geometry.Combine(all, g, GeometryCombineMode.Union, null);
        // Drops that flew on, and what runs down.
        for (var i = 0; i < 13; i++) { var at = On(half, half, Some(0, Math.Tau), half * Some(0.66, 0.92)); var w = half * Some(0.015, 0.06); Also(new EllipseGeometry(at, w, w * Some(0.8, 1.3))); }
        foreach (var x in new[] { -0.27, 0.04, 0.24 }) { var (w, h) = (half * Some(0.035, 0.06), half * Some(0.55, 0.93)); Also(new RectangleGeometry(new Rect(half + x * half - w, half, 2 * w, h), w, w)); }
        dc.DrawGeometry(Round(C(light, 0xF2), C(dark, 0xF2)), new Pen(B(dark, 0xD0), half * 0.015), all);
        dc.DrawEllipse(B(0xFFFFFF, 0x70), null, new(half * 0.80, half * 0.74), half * 0.13, half * 0.07);
        if (seeds is { } s) for (var i = 0; i < 12; i++) dc.DrawEllipse(B(s), null, On(half, half, Some(0, Math.Tau), half * Some(0.05, 0.38)), half * 0.034, half * 0.022);
        return (half * 2, half * 2);
    }

    private static (double, double) Thing(DrawingContext dc, string name)
    {
        var number = name[^1] - '0';
        switch (name.Split('/')[0].TrimEnd('0', '1'))
        {
            case "froth": return Drop(dc, 14, 0xFFFFFF, 0xF1E6CC);
            case "blob": return Drop(dc, 34, 0xFFFFFF, 0xEFE6D6);
            case "gold": return Drop(dc, 11, 0xFFF3B0, 0xE9B840);
            case "amber": return Drop(dc, 9, 0xFFD479, 0xC9791A);
            case "brown": return Drop(dc, 13, 0xA86B3C, 0x54301A);
            case "pulp": return Drop(dc, 16, 0xFF6B52, 0xC0261B);
            case "crumb": return Drop(dc, 6, 0xF0C070, 0xB87830);
            case "spark": return Drop(dc, 9, 0xFFFFFF, 0xFFB52E);
            case "splat": return Blot(dc, 150, 5 + number, 0xF4513A, 0xB81E16, 0xFFD98A);
            case "stain": return Blot(dc, 60, 21 + number, 0x9A6238, 0x5C361D, null);
            case "tomato":
                dc.DrawEllipse(Round(C(0xFF7A5C), C(0xC4241A)), null, new(60, 62), 56, 50);
                dc.DrawEllipse(B(0xFFFFFF, 0x90), null, new(40, 42), 12, 8);
                dc.DrawGeometry(B(0x3F9A3A), new Pen(B(0x2B6E2A), 2), Shape([.. Enumerable.Range(0, 10).Select(i => On(62, 26, i * Math.PI / 5, i % 2 == 0 ? 30 : 9))], true));
                return (120, 116);
            case "can":
            {
                // Crushed in the middle.
                var body = Geometry.Parse("M8,10 L62,10 58,34 48,46 60,60 64,86 6,86 14,58 6,44 12,32 Z");
                dc.DrawGeometry(new LinearGradientBrush([new(C(0x9E1F25), 0), new(C(0xF05A5C), 0.35), new(C(0xD8383C), 0.6), new(C(0x8E1A20), 1)], new Point(0, 0), new Point(1, 0)), new Pen(B(0x5A1014), 1.5), body);
                dc.DrawGeometry(B(0xFBF3E2), null, Geometry.Parse("M12,34 L56,36 49,45 57,56 16,60 9,45 Z"));
                dc.DrawGeometry(null, new Pen(B(0x000000, 0x48), 2), Geometry.Parse("M12,32 L30,40 48,46 M14,58 L34,50 60,60"));
                dc.DrawEllipse(B(0xD5DBE3), new Pen(B(0x8A93A0), 2), new(35, 10), 27, 7);
                dc.DrawEllipse(B(0x30343C), null, new(41, 11), 9, 3);
                dc.DrawEllipse(B(0xAAB2BE), null, new(35, 87), 28, 5);
                return (70, 94);
            }
            case "stopper":
                dc.DrawRoundedRectangle(new LinearGradientBrush([new(C(0xB98A52), 0), new(C(0xE9C791), 0.4), new(C(0xB4844C), 1)], new Point(0, 0), new Point(1, 0)), new Pen(B(0x7A5528), 1.5), new(9, 20, 24, 36), 4, 4);
                dc.DrawRoundedRectangle(new LinearGradientBrush([new(C(0xC2935A), 0), new(C(0xF2D5A4), 0.4), new(C(0xB4844C), 1)], new Point(0, 0), new Point(1, 0)), new Pen(B(0x7A5528), 1.5), new(3, 2, 36, 22), 10, 10);
                return (42, 58);
            case "rose":
                if (Emoji.Picture("\U0001F339") is { } rose) { dc.PushTransform(new ScaleTransform(96, 96)); dc.DrawDrawing(rose); dc.Pop(); }
                return (96, 96);
            case "petal":
                dc.DrawGeometry(Round(C(0xF2476A), C(0xB01235)), null, Geometry.Parse("M11,1 C22,6 22,18 11,25 C0,18 0,6 11,1 Z"));
                return (22, 26);
            case "mic":
                dc.DrawGeometry(new LinearGradientBrush([new(C(0x14161C), 0), new(C(0x565B68), 0.4), new(C(0x1A1C23), 1)], new Point(0, 0), new Point(1, 0)), null, Geometry.Parse("M5,15 L15,15 13,42 7,42 Z"));
                dc.DrawRectangle(B(0x9AA3B2), null, new(4, 13, 12, 3));
                dc.DrawEllipse(Round(C(0xF2F5FA), C(0x7E8796)), null, new(10, 8), 7.5, 7.5);
                return (20, 44);
            case "wave":
                foreach (var (ink, thick) in new[] { (B(0x000000, 0x60), 17.0), (B(0xFFFFFF), 10.0) })
                    for (var i = 0; i < 2; i++)
                    {
                        var pen = new Pen(ink, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                        var (x, h) = (24.0 + i * 38, 46.0 + i * 24);
                        dc.DrawGeometry(null, pen, Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M{x},{90 - h} Q{x + 34},90 {x},{90 + h}")));
                    }
                return (110, 180);
            case "note":
            {
                var tone = Faces.Tone(number);
                var shape = name[4] == '0' ? Geometry.Parse("M28,8 L28,50 A13,10 -20 1 1 21,42 L21,4 C32,10 46,14 42,32 C40,24 34,21 28,20 Z") : Geometry.Parse("M20,8 L58,2 L58,46 A11,9 -20 1 1 51,38 L51,16 L27,20 L27,54 A11,9 -20 1 1 20,46 Z");
                dc.PushTransform(new TranslateTransform(6, 4));
                dc.DrawGeometry(new SolidColorBrush(tone), new Pen(B(0xFFFFFF), 5) { LineJoin = PenLineJoin.Round }, shape);
                dc.DrawGeometry(new SolidColorBrush(tone), null, shape);
                dc.Pop();
                return (74, 76);
            }
            case "glint":
                dc.DrawGeometry(new RadialGradientBrush(C(0xFFFFFF), C(0xFFD34A)), null, Shape([.. Enumerable.Range(0, 8).Select(i => On(30, 30, i * Math.PI / 4, i % 2 == 0 ? 29 : 6))], true));
                return (60, 60);
            case "paper":
                dc.DrawRectangle(new SolidColorBrush(Bright[number]), null, new(0, 0, number % 2 == 0 ? 17 : 12, number % 2 == 0 ? 11 : 20));
                return number % 2 == 0 ? (17, 11) : (12, 20);
            case "scrap":
                dc.DrawGeometry(B(0xD8302C), new Pen(B(0x7E1512), 1), Shape([new(2, 5), new(14, 1), new(19, 11), new(8, 17)], true));
                return (21, 18);
            case "bill": return Bill(dc);
            default: throw new ArgumentException(name);
        }
    }

    /// <summary>One dollar of no country, with a duck on it.</summary>
    private static (double, double) Bill(DrawingContext dc)
    {
        var (dark, mid) = (B(0x2C6B3F), B(0x6FB07A));
        dc.DrawRoundedRectangle(new LinearGradientBrush([new(C(0xD4EBCB), 0), new(C(0xB4DBB0), 1)], new Point(0, 0), new Point(1, 1)), new Pen(dark, 2), new(1, 1, 158, 70), 3, 3);
        dc.DrawRoundedRectangle(null, new Pen(mid, 3), new(7, 7, 146, 58), 5, 5);
        for (var i = 0; i < 9; i++) dc.DrawGeometry(null, new Pen(B(0x6FB07A, 0x70), 1), Geometry.Parse(string.Create(CultureInfo.InvariantCulture, $"M12,{14 + i * 5.5} C40,{8 + i * 6} 56,{22 + i * 4} 80,{14 + i * 5.5} S130,{8 + i * 6} 148,{14 + i * 5.5}")));
        dc.DrawEllipse(B(0xE9F6E2), new Pen(dark, 2.5), new(80, 36), 25, 28);
        // The duck, seen from the side and proud of itself.
        dc.DrawGeometry(dark, null, Geometry.Parse("M62,58 C62,46 72,46 74,40 C66,36 68,20 81,20 C91,20 94,28 92,32 L102,35 C101,39 95,40 90,39 C88,44 98,46 99,57 C90,65 70,65 62,58 Z"));
        dc.DrawEllipse(B(0xE9F6E2), null, new(85, 28), 2.6, 2.6);
        dc.DrawGeometry(dark, null, Geometry.Parse("M70,21 L72,11 L77,16 L81,9 L85,16 L90,11 L91,21 Z"));
        var face = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        foreach (var (x, y, size) in new[] { (17.0, 8.0, 21.0), (132.0, 8.0, 21.0), (17.0, 39.0, 21.0), (132.0, 39.0, 21.0) })
            dc.DrawText(new("$", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, dark, 1), new(x, y));
        return (160, 72);
    }
}
