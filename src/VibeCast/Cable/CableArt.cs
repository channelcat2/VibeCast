using System.Globalization;
using System.Windows;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The look of the TV providers: an emblem, the set on which one watches them, the pattern behind that, and the lettering. Everything is drawn here, for providers that never existed.
/// </summary>
internal static class CableArt
{
    /// <summary>The space in which a set is drawn.</summary>
    public const double Wide = 1000, High = 700;

    /// <summary>A set to watch on, in the space of Wide by High.</summary>
    /// <param name="Back">All that lies behind the picture.</param>
    /// <param name="Front">What lies over it: the glass, and what stands before it.</param>
    /// <param name="Tube">It has a picture tube, with lines and snow.</param>
    public sealed record TvSet(Drawing Back, Drawing Front, Rect Screen, double Round, bool Tube);

    private static readonly Dictionary<string, TvSet> Sets = [];
    private static readonly Dictionary<string, Drawing> Emblems = [], Patterns = [];

    private static T Known<T>(Dictionary<string, T> kept, string id, Func<T> make) => kept.TryGetValue(id, out var there) ? there : kept[id] = make();

    public static TvSet SetOf(string id) => Known(Sets, id, () => id switch { "nineties" => Nineties(), "satellite" => Satellite(), "antenna" => Console(), "boxset" => Shelf(), "cinema" => Cinema(), _ => Flat() });
    /// <summary>On a square of 100 by 100.</summary>
    public static Drawing EmblemOf(string id) => Known(Emblems, id, () => Make(d => { switch (id) { case "nineties": Tree(d); break; case "satellite": Orbit(d); break; case "antenna": Roof(d); break; case "boxset": Discs(d); break; case "cinema": Reel(d); break; default: Tiles(d); break; } }));
    /// <summary>Behind a page 1920 by 1080. It reaches far beyond both sides, for wide screens.</summary>
    public static Drawing PatternOf(CableProvider p) => Known(Patterns, p.Id, () => Make(d => Pattern(d, p)));

    /// <summary>The name in the lettering of its time. Only fonts that come with Windows.</summary>
    public static (FontFamily Font, FontWeight Weight, FontStyle Style, double Size, bool Capitals) Letters(string id) => id switch
    {
        "nineties" => (new("Impact, Franklin Gothic Medium, Segoe UI Black"), FontWeights.Normal, FontStyles.Italic, 78, false),
        "satellite" => (new("Bahnschrift, Segoe UI"), FontWeights.Light, FontStyles.Normal, 74, false),
        "antenna" => (new("Georgia, Constantia"), FontWeights.Bold, FontStyles.Italic, 72, false),
        "boxset" => (new("Segoe UI Black, Segoe UI"), FontWeights.Black, FontStyles.Normal, 78, false),
        "cinema" => (new("Constantia, Georgia"), FontWeights.Normal, FontStyles.Normal, 70, true),
        _ => (Ui.Font, FontWeights.SemiBold, FontStyles.Normal, 72, false),
    };

    // ---- Tools ----

    private static Drawing Make(Action<DrawingContext> draw)
    {
        var g = new DrawingGroup();
        using (var d = g.Open()) draw(d);
        g.Freeze();
        return g;
    }

    public static Color Tint(uint c) => Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
    public static Brush Ink(uint argb) { var b = new SolidColorBrush(Tint(argb)); b.Freeze(); return b; }
    private static Brush Down(params uint[] colours) => Along(90, colours);
    private static Brush Along(double angle, params uint[] colours)
    {
        var stops = new GradientStopCollection(colours.Select((c, i) => new GradientStop(Tint(c), i / (double)Math.Max(1, colours.Length - 1))));
        var b = new LinearGradientBrush(stops, angle);
        b.Freeze();
        return b;
    }
    private static Brush Glow(uint middle, uint rim, double x = 0.5, double y = 0.5, double size = 0.5)
    {
        var b = new RadialGradientBrush(Tint(middle), Tint(rim)) { Center = new(x, y), GradientOrigin = new(x, y), RadiusX = size, RadiusY = size };
        b.Freeze();
        return b;
    }
    private static Pen Line(uint colour, double thick, bool round = true) => Line(Ink(colour), thick, round);
    private static Pen Line(Brush brush, double thick, bool round = true)
    {
        var cap = round ? PenLineCap.Round : PenLineCap.Flat;
        var p = new Pen(brush, thick) { StartLineCap = cap, EndLineCap = cap, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
    private static void Box(this DrawingContext d, Brush? fill, double x, double y, double w, double h, double r = 0, Pen? pen = null) => d.DrawRoundedRectangle(fill, pen, new Rect(x, y, w, h), r, r);
    private static void Dot(this DrawingContext d, Brush? fill, double x, double y, double r, Pen? pen = null, double? high = null) => d.DrawEllipse(fill, pen, new Point(x, y), r, high ?? r);
    private static void Path(this DrawingContext d, string data, Brush? fill, Pen? pen = null) => d.DrawGeometry(fill, pen, Geometry.Parse(data));
    private static string N(FormattableString s) => FormattableString.Invariant(s);
    private static void Words(this DrawingContext d, string text, double x, double y, double size, Brush brush, string font = "Consolas") =>
        d.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, brush, 1), new Point(x, y));
    private static void Inside(this DrawingContext d, Geometry clip, Action draw) { d.PushClip(clip); draw(); d.Pop(); }

    // ---- Emblems ----

    /// <summary>Everything Cable: nine channels, with the one in the middle playing.</summary>
    private static void Tiles(DrawingContext d)
    {
        uint[] colours = [0xFFE8504A, 0xFFF2783C, 0xFFF2B233, 0xFFB85CC8, 0, 0xFF62B85A, 0xFF6A6AE0, 0xFF3C8CE8, 0xFF32B4B0];
        for (var i = 0; i < 9; i++)
            if (i != 4) d.Box(Ink(colours[i]), 8 + i % 3 * 29.5, 8 + i / 3 * 29.5, 25, 25, 6);
        d.Box(Down(0xFFFFFFFF, 0xFFE4E8F0), 33.5, 33.5, 33, 33, 9);
        d.Path("M45.500 42.500L59 50 45.500 57.500Z", Ink(0xFF1C2838), Line(0xFF1C2838, 3));
    }

    /// <summary>Evergreen Cable: a tree before a sunrise, in the loud colours of the 90s.</summary>
    private static void Tree(DrawingContext d)
    {
        var disc = new EllipseGeometry(new Point(50, 50), 45, 45);
        d.Inside(disc, () =>
        {
            d.Box(Down(0xFF5A2CA8, 0xFFE8489C, 0xFFFFB03A), 5, 5, 90, 90);
            d.Dot(Ink(0xFFFFE25A), 50, 60, 27);
            for (var i = 0; i < 4; i++) d.Box(Ink(0xFFE8489C), 15, 62 + i * 6.5, 70, 1.500 + i * 0.7);
            d.Path("M0 100V82C25 72 75 72 100 82V100Z", Ink(0xFF14305E));
        });
        d.Box(Ink(0xFF5A3418), 46, 78, 8, 11);
        d.Path("M50 12L66 36H59L73 56H65L80 79H20L35 56H27L41 36H34Z", Along(0, 0xFF18C8A0, 0xFF0C8A78), Line(0xFFFFFFFF, 2.6));
        d.Path("M50 12L66 36H59L73 56H65L80 79H50Z", Ink(0x38003048));
        d.Dot(null, 50, 50, 46, Line(0xFFFFFFFF, 3.5));
        d.Path("M2 88C12 78 18 98 28 88S44 78 54 88", null, Line(0xFFFFD84A, 5));
    }

    /// <summary>Orbit Satellite: a glossy planet, as everything was glossy then, with something on its way around it.</summary>
    private static void Orbit(DrawingContext d)
    {
        d.PushTransform(new RotateTransform(-24, 50, 50));
        var ring = Along(0, 0xFFE8F8FF, 0xFF5FD0F5, 0xFF2878D8);
        d.Dot(null, 50, 50, 46, Line(ring, 5.5), 15);
        d.Dot(Glow(0xFF8CE4FF, 0xFF123C98, 0.36, 0.3, 0.8), 50, 50, 29);
        d.Path("M27 40C32 24 66 22 73 40C66 47 38 48 27 40Z", Down(0xB0FFFFFF, 0x10FFFFFF));
        d.Path("M4 50A46 15 0 0 0 96 50", null, Line(ring, 5.5)); // The near half lies before it.
        d.Pop();
        d.Dot(Ink(0xFFFFFFFF), 88, 25, 6);
        d.Dot(Glow(0x90FFFFFF, 0x00FFFFFF), 88, 25, 13);
    }

    /// <summary>Rooftop Antenna: a house with its aerial, in the evening sun and the browns of the 70s.</summary>
    private static void Roof(DrawingContext d)
    {
        d.Inside(new RectangleGeometry(new Rect(5, 5, 90, 90), 24, 24), () =>
        {
            d.Box(Ink(0xFFF6E3BC), 5, 5, 90, 90);
            uint[] rings = [0xFF9C3A1E, 0xFFD85A24, 0xFFF29A38, 0xFFF8CC60];
            for (var i = 0; i < 4; i++) d.Dot(Ink(rings[i]), 50, 78, 58 - i * 11);
            d.Path("M5 78L50 52 95 78V100H5Z", Ink(0xFF4A2616));
            d.Path("M5 78L50 52 95 78", null, Line(0xFF2C140A, 5));
            d.Box(Ink(0xFFFFD878), 43, 77, 14, 13, 2);
            d.Path("M50 77V90M43 83.500H57", null, Line(0xFF4A2616, 1.8));
        });
        d.Path("M50 56V13M27 21H73M32 30H68M36 39H64", null, Line(0xFF2C140A, 3.6));
        d.Path("M27 17V25M73 17V25M32 27V33M68 27V33M36 36V42M64 36V42", null, Line(0xFF2C140A, 2.8));
    }

    /// <summary>Box Set: a box of seasons, with a disc on its way out.</summary>
    private static void Discs(DrawingContext d)
    {
        d.Dot(Along(45, 0xFFE8FFF4, 0xFF8CD8F0, 0xFFE0B8F0, 0xFFB8F0D0, 0xFFF4FFFA), 66, 42, 29);
        d.Dot(null, 66, 42, 24, Line(0x50FFFFFF, 1.2));
        d.Dot(null, 66, 42, 18, Line(0x50FFFFFF, 1.2));
        d.Dot(Ink(0xFF1C3A36), 66, 42, 7, Line(0xFFE8FFF4, 3));
        uint[] spines = [0xFF2AA878, 0xFF48C890, 0xFF6FE0A8, 0xFFA4F0C8];
        for (var i = 0; i < 4; i++)
        {
            d.Box(Ink(spines[i]), 8 + i * 13.5, 22, 12.5, 68, 2.5);
            d.Box(Ink(0x60103028), 11 + i * 13.5, 29, 6.5, 24, 1.5);
            for (var n = 0; n <= i; n++) d.Box(Ink(0xFF103028), 11.500 + i * 13.5, 82 - n * 5.500, 5.5, 3, 1);
        }
        d.Box(null, 5.500, 19.500, 58.500, 73, 5, Line(0xFFE8FFF4, 3.2));
    }

    /// <summary>Silver Screen: a reel under the rays of a premiere.</summary>
    private static void Reel(DrawingContext d)
    {
        var gold = Down(0xFFFFF0C4, 0xFFE8C27A, 0xFFB07C38);
        for (var i = 0; i < 13; i++)
        {
            var a = Math.PI * (1 + i / 12.0);
            var (from, to) = (31.0, i % 2 == 0 ? 47.5 : 41.5);
            d.DrawLine(Line(0xFFE8C27A, i % 2 == 0 ? 3.4 : 2.2), new(50 + Math.Cos(a) * from, 54 + Math.Sin(a) * from), new(50 + Math.Cos(a) * to, 54 + Math.Sin(a) * to));
        }
        var reel = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(50, 54), 27, 27), Holes(50, 54));
        d.DrawGeometry(gold, null, reel);
        d.Dot(null, 50, 54, 27, Line(0xFF6E4A1C, 1.6));
        d.Path("M50 81C62 81 70 90 96 86L96 93C70 97 50 92 8 93L8 86C28 86 40 81 50 81Z", gold);
        for (var i = 0; i < 9; i++) d.Box(Ink(0xFF3A1E2A), 14 + i * 9, 88.300, 4, 2.600, 0.8);
    }

    private static Geometry Holes(double x, double y)
    {
        var g = new GeometryGroup();
        for (var i = 0; i < 5; i++) { var a = Math.PI * 2 * i / 5 - Math.PI / 2; g.Children.Add(new EllipseGeometry(new Point(x + Math.Cos(a) * 15.500, y + Math.Sin(a) * 15.5), 6.4, 6.4)); }
        g.Children.Add(new EllipseGeometry(new Point(x, y), 3.4, 3.4));
        return g;
    }

    // ---- Sets ----

    private static void Shadow(DrawingContext d, double x, double y, double w, double h = 34) => d.DrawEllipse(Glow(0xA0000000, 0x00000000), null, new Point(x, y), w, h);

    /// <summary>The glass of a picture tube: darker towards the rim, with a window mirrored in it.</summary>
    private static void Tube(DrawingContext d, Rect s, double round)
    {
        d.PushClip(new RectangleGeometry(s, round, round));
        var lines = new DrawingBrush(new GeometryDrawing(Ink(0x30000000), null, new RectangleGeometry(new Rect(0, 0, 4, 1.6)))) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 4, 4), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 4, 4), ViewboxUnits = BrushMappingMode.Absolute };
        lines.Freeze();
        d.DrawRectangle(lines, null, s);
        var rim = new RadialGradientBrush { RadiusX = 0.76, RadiusY = 0.78 };
        foreach (var (at, a) in new[] { (0.0, 0), (0.62, 0), (0.86, 0x58), (1.0, 0xC8) }) rim.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 0, 0, 0), at));
        rim.Freeze();
        d.DrawRectangle(rim, null, s);
        d.Path(N($"M{s.X} {s.Y}H{s.X + s.Width * 0.52}C{s.X + s.Width * 0.3} {s.Y + s.Height * 0.1} {s.X + s.Width * 0.12} {s.Y + s.Height * 0.32} {s.X} {s.Y + s.Height * 0.62}Z"), Along(45, 0x38FFFFFF, 0x04FFFFFF));
        d.Pop();
    }

    private static void Pane(DrawingContext d, Rect s, double round) =>
        d.Inside(new RectangleGeometry(s, round, round), () => d.Path(N($"M{s.X} {s.Y}H{s.X + s.Width * 0.46}L{s.X + s.Width * 0.18} {s.Bottom}H{s.X}Z"), Along(60, 0x1CFFFFFF, 0x04FFFFFF)));

    /// <summary>A wooden console of the 70s with rabbit ears.</summary>
    private static TvSet Console()
    {
        var screen = new Rect(196, 214, 480, 340);
        return new(Make(d =>
        {
            Shadow(d, 500, 668, 420);
            d.Path("M215 596L190 668H212L250 596ZM785 596L810 668H788L750 596Z", Down(0xFF5A3218, 0xFF2C160A));
            // The ears.
            d.DrawLine(Line(0xFF9CA0A6, 5), new(478, 150), new(300, 14));
            d.DrawLine(Line(0xFF9CA0A6, 5), new(522, 150), new(716, 26));
            d.DrawLine(Line(0xFFE4E8EC, 2), new(477, 148), new(300, 13));
            d.DrawLine(Line(0xFFE4E8EC, 2), new(522, 148), new(716, 25));
            d.Dot(Ink(0xFFE4E8EC), 300, 14, 7);
            d.Dot(Ink(0xFFE4E8EC), 716, 26, 7);
            d.Path("M440 172C440 138 560 138 560 172Z", Down(0xFF4A4038, 0xFF1C1612));
            // The cabinet.
            d.Box(Down(0xFFA8683A, 0xFF7C4422, 0xFF5C2E14), 140, 168, 720, 436, 26);
            d.Inside(new RectangleGeometry(new Rect(140, 168, 720, 436), 26, 26), () =>
            {
                var grain = Line(0x283A1A08, 2.2);
                for (var i = 0; i < 26; i++) d.Path(N($"M130 {176 + i * 17}C300 {166 + i * 17 + i % 4 * 5} 520 {190 + i * 17 - i % 3 * 6} 870 {174 + i * 17}"), null, grain);
                d.Box(Down(0x50FFE0B0, 0x00FFE0B0), 140, 168, 720, 16);
            });
            d.Box(null, 141.500, 169.500, 717, 433, 25, Line(0x90301404, 3));
            d.Box(Down(0xFF2A2420, 0xFF100C0A), 164, 188, 544, 392, 56, Line(0xFFD8B070, 4));
            // The knobs, and the cloth over the loudspeaker.
            d.Box(Down(0xFF3A2C20, 0xFF1E1610), 726, 192, 112, 390, 14, Line(0xFFC89A58, 2.5));
            foreach (var (y, turn) in new[] { (252.0, -40.0), (360.0, 65.0) })
            {
                d.Dot(Ink(0xFF14100C), 782, y, 43);
                for (var i = 0; i < 12; i++) { var a = i * Math.PI / 6; d.Dot(Ink(0xFFE8D8B0), 782 + Math.Cos(a) * 37, y + Math.Sin(a) * 37, 1.9); }
                d.Dot(Along(45, 0xFFF4F0E4, 0xFF8C8478, 0xFFD8D0C0), 782, y, 27);
                d.PushTransform(new RotateTransform(turn, 782, y));
                d.Box(Ink(0xFF3A342C), 777.500, y - 26, 9, 52, 4);
                d.Box(Ink(0xFFF08030), 780.500, y - 24, 3, 14, 1.5);
                d.Pop();
            }
            for (var i = 0; i < 10; i++) d.Box(Down(0xFFC89A58, 0xFF7A5428), 742, 430 + i * 14, 80, 6, 3);
        }), Make(d => Tube(d, screen, 60)), screen, 60, true);
    }

    /// <summary>A heavy black set of the 90s, with the box of the cable company on it and a video recorder below.</summary>
    private static TvSet Nineties()
    {
        var screen = new Rect(232, 118, 536, 394);
        return new(Make(d =>
        {
            Shadow(d, 500, 672, 430);
            // The recorder.
            d.Box(Down(0xFF34363C, 0xFF16171A), 196, 596, 608, 70, 8);
            d.Box(Ink(0xFF08090A), 226, 612, 262, 22, 3, Line(0xFF484A52, 1.6));
            d.Box(Ink(0xFF061410), 560, 608, 124, 36, 4);
            d.Words("12:00", 580, 609, 29, Ink(0xFF38F0A8));
            for (var i = 0; i < 5; i++) d.Box(Ink(0xFF4A4C54), 226 + i * 36, 645, 28, 9, 2);
            foreach (var x in new[] { 722.0, 760.0 }) d.Dot(Ink(0xFF4A4C54), x, 628, 11, Line(0xFF08090A, 2));
            // The set.
            d.Box(Down(0xFF3C3E44, 0xFF202126, 0xFF131417), 178, 76, 644, 518, 30);
            d.Box(null, 179.500, 77.500, 641, 515, 29, Line(0x38FFFFFF, 2));
            d.Box(Ink(0xFF08080A), 208, 98, 584, 434, 40, Line(0xFF2E3036, 3));
            d.Box(Down(0xFF1A1B1F, 0xFF26282D), 208, 544, 584, 36, 8);
            for (var i = 0; i < 6; i++) d.Box(Ink(0xFF585B64), 560 + i * 26, 556, 18, 11, 3);
            d.Dot(Ink(0xFFFF3C30), 760, 562, 6);
            d.Dot(Glow(0x80FF3C30, 0x00FF3C30), 760, 562, 18);
            uint[] dabs = [0xFFE8489C, 0xFFFFD84A, 0xFF18C8A0];
            for (var i = 0; i < 3; i++) d.Path(N($"M{232 + i * 24} 571L{244 + i * 24} 553H{256 + i * 24}L{244 + i * 24} 571Z"), Ink(dabs[i]));
            // The box.
            d.Box(Down(0xFF6A5A48, 0xFF3C3024), 372, 22, 256, 54, 6, Line(0xFF241A12, 2));
            d.Box(Down(0xFF8A7660, 0xFF6A5A48), 372, 22, 256, 11, 5);
            d.Box(Ink(0xFF1C0606), 392, 39, 74, 30, 3);
            d.Words("03", 411, 38, 28, Ink(0xFFFF4030));
            for (var i = 0; i < 5; i++) d.Box(Ink(0xFF1E1812), 488 + i * 25, 46, 18, 15, 2);
        }), Make(d => Tube(d, screen, 36)), screen, 36, true);
    }

    /// <summary>A silver wide set of the 2000s, its receiver with a blue ring, and the dish.</summary>
    private static TvSet Satellite()
    {
        var screen = new Rect(214, 176, 572, 356);
        return new(Make(d =>
        {
            Shadow(d, 500, 672, 440);
            // The dish looks out from behind.
            d.PushTransform(new RotateTransform(-28, 838, 128));
            d.Dot(Along(20, 0xFFF4F8FC, 0xFF98A8BC, 0xFF5C6C84), 838, 128, 66, Line(0xFFE8F0F8, 4), 104);
            d.Dot(null, 838, 128, 44, Line(0x50304868, 2), 72);
            d.DrawLine(Line(0xFFB8C4D4, 7), new(838, 214), new(748, 132));
            d.Box(Down(0xFFF4F8FC, 0xFF7888A0), 728, 112, 32, 38, 8);
            d.Pop();
            for (var i = 0; i < 3; i++) d.Path(N($"M{706 - i * 24} {96 - i * 18}A{26 + i * 24} {26 + i * 24} 0 0 1 {744 - i * 4} {58 - i * 26}"), null, Line((uint)(0xD0 - i * 0x38) << 24 | 0x5FD0F5, 6));
            // The receiver.
            d.Box(Down(0xFFDCE4EC, 0xFF8494A8), 300, 618, 400, 50, 12);
            d.Box(Ink(0xFF0C1424), 320, 628, 280, 30, 6);
            d.Words("ORBIT  202", 338, 629, 24, Ink(0xFF5FD0F5), "Bahnschrift, Segoe UI");
            d.Dot(Glow(0xA05FD0F5, 0x005FD0F5), 650, 643, 34);
            d.Dot(Ink(0xFF24344C), 650, 643, 16, Line(0xFF5FD0F5, 4));
            // The set.
            d.Path("M330 596H670L700 618H300Z", Down(0xFF8898AC, 0xFF56647A));
            d.Box(Down(0xFFF0F4F8, 0xFFB8C4D0, 0xFF8494A6), 84, 146, 832, 454, 44);
            d.Box(null, 86, 148, 828, 450, 42, Line(0x90FFFFFF, 3));
            d.Box(Down(0xFF1C2430, 0xFF0A0E14), 194, 158, 612, 394, 20);
            var hole = new DrawingBrush(new GeometryDrawing(Ink(0xFF4A586C), null, new EllipseGeometry(new Point(5, 5), 2.700, 2.7))) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 10, 10), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 10, 10), ViewboxUnits = BrushMappingMode.Absolute };
            hole.Freeze();
            d.Box(hole, 110, 190, 70, 330, 24);
            d.Box(hole, 820, 190, 70, 330, 24);
            d.Box(Ink(0xFF6C7A8E), 440, 568, 120, 10, 5);
            d.Dot(Ink(0xFF40B8FF), 862, 566, 7);
            d.Dot(Glow(0x9040B8FF, 0x0040B8FF), 862, 566, 22);
        }), Make(d => { d.PushOpacity(0.7); Tube(d, screen, 14); d.Pop(); }), screen, 14, true);
    }

    /// <summary>A thin panel of today with its light on the wall.</summary>
    private static TvSet Flat()
    {
        var screen = new Rect(62, 72, 876, 493);
        return new(Make(d =>
        {
            d.Dot(Glow(0x60F2B233, 0x00F2B233), 230, 280, 480, null, 380);
            d.Dot(Glow(0x603C8CE8, 0x003C8CE8), 770, 300, 480, null, 380);
            Shadow(d, 500, 664, 470, 26);
            d.Path("M250 572L205 646H222L275 572ZM750 572L795 646H778L725 572Z", Down(0xFF5C626C, 0xFF24282E));
            d.Box(Down(0xFF2C3036, 0xFF14161A), 280, 612, 440, 34, 8); // A bar for the sound.
            for (var i = 0; i < 62; i++) d.Box(Ink(0xFF080A0C), 292 + i * 6.8, 619, 3.4, 20, 1.5);
            d.Box(Down(0xFF50555E, 0xFF1A1C20), 52, 62, 896, 514, 12);
            d.Box(Ink(0xFF050607), 55, 65, 890, 508, 10);
        }), Make(d => Pane(d, screen, 4)), screen, 4, false);
    }

    /// <summary>A shelf full of series, with a set in the middle of it.</summary>
    private static TvSet Shelf()
    {
        var screen = new Rect(238, 76, 524, 330);
        uint[] colours = [0xFF2AA878, 0xFFE86A4A, 0xFF3C7CD0, 0xFFF0C050, 0xFF8A5CC0, 0xFF48C8C0, 0xFFD84878, 0xFF5A8C48, 0xFFE8E0D0, 0xFF34485C, 0xFFF08C3C, 0xFF6FE0A8];
        return new(Make(d =>
        {
            Shadow(d, 500, 680, 470, 24);
            d.Box(Down(0xFF16302C, 0xFF0C1C1A), 48, 22, 904, 648, 10);
            // The sets of seasons. Those of one series look alike.
            void Row(double x, double to, double floor, double high, int first)
            {
                var k = first;
                while (x < to - 12)
                {
                    var (c, many, w) = (colours[k * 5 % colours.Length], 3 + k * 7 % 4, 15 + k * 3 % 4 * 3.0);
                    var h = high * (0.82 + k * 13 % 5 * 0.045);
                    for (var i = 0; i < many && x + w <= to; i++, x += w + 1.5)
                    {
                        d.Box(Ink(c), x, floor - h, w, h, 2);
                        d.Box(Along(0, 0x50FFFFFF, 0x00FFFFFF, 0x48000000), x, floor - h, w, h, 2);
                        d.Box(Ink(0xB0101418), x + 3, floor - h + 12, w - 6, h * 0.42, 1.5);
                        for (var n = 0; n <= i; n++) d.Box(Ink(0xD0FFFFFF), x + 4, floor - 12 - n * 6, w - 8, 3, 1);
                    }
                    x += 5;
                    k++;
                }
            }
            Row(70, 206, 428, 168, 1);
            Row(796, 930, 428, 168, 5);
            Row(70, 206, 226, 160, 8);
            Row(796, 930, 226, 160, 3);
            Row(70, 930, 640, 170, 0);
            var wood = Down(0xFF9A7450, 0xFF5E4028);
            foreach (var y in new[] { 428.0, 640.0 }) d.Box(wood, 48, y, 904, 18, 3);
            foreach (var (x, w) in new[] { (52.0, 158.0), (790.0, 158.0) }) d.Box(wood, x, 226, w, 13, 2);
            d.Box(wood, 34, 10, 932, 18, 4);
            foreach (var x in new[] { 34.0, 950.0 }) d.Box(Along(0, 0xFF9A7450, 0xFF6A4A30), x, 10, 16, 664, 3);
            foreach (var x in new[] { 208.0, 780.0 }) d.Box(Along(0, 0xFF7A5A3C, 0xFF4A3220), x, 28, 12, 400, 1);
            d.Box(Glow(0x506FE0A8, 0x006FE0A8), 220, 28, 560, 400);
            // The set.
            d.Path("M440 412H560L590 428H410Z", Ink(0xFF0C0E10));
            d.Box(Down(0xFF3A3E44, 0xFF14161A), 226, 64, 548, 354, 10);
            d.Box(Ink(0xFF050607), 231, 69, 538, 344, 7);
        }), Make(d => Pane(d, screen, 4)), screen, 4, false);
    }

    /// <summary>A small old cinema, seen from the last row.</summary>
    private static TvSet Cinema()
    {
        var screen = new Rect(176, 108, 648, 372);
        return new(Make(d =>
        {
            d.Box(Down(0xFF2A141C, 0xFF14090E), 20, 10, 960, 660, 22);
            d.Dot(Glow(0x70E8C27A, 0x00E8C27A), 500, 300, 420, null, 260);
            d.Path("M120 560H880L960 650H40Z", Down(0xFF6E4A2A, 0xFF24140C)); // The stage.
            d.Box(Down(0xFFFFE8B0, 0xFFB07C38), 120, 552, 760, 10, 3);
            d.Box(Ink(0xFF0A0608), 160, 92, 680, 404, 8);
            d.Box(null, 163, 95, 674, 398, 6, Line(0xFFB88C48, 3));
        }), Make(d =>
        {
            // The curtains hang before both sides of the picture.
            void Curtain(double x, double to, bool left)
            {
                var folds = 7;
                for (var i = 0; i < folds; i++)
                {
                    var (a, w) = (x + (to - x) * i / folds, (to - x) / folds);
                    var pull = (left ? folds - 1 - i : i) * 1.0;
                    d.Path(N($"M{a} 30H{a + w + 1}L{a + w + 1 + (left ? -pull : pull)} 560H{a + (left ? -pull : pull)}Z"), Along(0, 0xFF5A0E18, 0xFFC8303C, 0xFF7C1420));
                }
                d.Box(Down(0xFFFFE8B0, 0xFF9A6A2C), Math.Min(x, to) - 4, 384, Math.Abs(to - x) + 8, 11, 5);
                for (var i = 0; i < 12; i++) d.DrawLine(Line(0xFFE8C27A, 2.4), new(Math.Min(x, to) + 3 + i * Math.Abs(to - x) / 12, 395), new(Math.Min(x, to) + 2 + i * Math.Abs(to - x) / 12, 414));
            }
            Curtain(40, 192, true);
            Curtain(808, 960, false);
            for (var i = 0; i < 9; i++)
            {
                var x = 40 + i * 102.3;
                d.Path(N($"M{x} 26H{x + 102.3}V84C{x + 82} 132 {x + 20} 132 {x} 84Z"), Down(0xFF7C1420, 0xFFC8303C, 0xFF6A101C));
                d.Path(N($"M{x} 84C{x + 20} 132 {x + 82} 132 {x + 102.3} 84"), null, Line(0xFFE8C27A, 5));
            }
            d.Box(Down(0xFFFFE8B0, 0xFFE8C27A, 0xFF8A5C24), 24, 8, 952, 26, 8);
            for (var i = 0; i < 23; i++) d.Dot(Ink(0xFFFFF8E0), 48 + i * 41, 21, 4.5);
            // People in the rows before us would be in the way, so only the seats.
            for (var row = 0; row < 2; row++)
                for (var i = -1; i < 9; i++)
                {
                    var (w, y) = (112 + row * 14.0, 566 + row * 52.0);
                    var x = 500 + (i - 3.5 - row * 0.5) * (w + 6);
                    if (x < 14 || x + w > 986) continue;
                    d.Path(N($"M{x} 684V{y + 26}C{x} {y - 6} {x + w} {y - 6} {x + w} {y + 26}V684Z"), row == 0 ? Down(0xFF5A1420, 0xFF24080E) : Down(0xFF7A1C2A, 0xFF1C060A));
                    d.Path(N($"M{x + 5} {y + 25}C{x + 7} {y} {x + w - 7} {y} {x + w - 5} {y + 25}"), null, Line(0x60FFC0A0, 2.5));
                }
        }), screen, 2, false);
    }

    // ---- What lies behind ----

    private static void Pattern(DrawingContext d, CableProvider p)
    {
        const double left = -1000, right = 2920, wide = right - left;
        d.DrawRectangle(Ink(0xFF0B0D10), null, new Rect(left, 0, wide, 1080));
        var room = new Rect(left, 0, wide, 1080);
        void Lit(uint middle, double x, double y, double rx, double ry) => d.DrawEllipse(Glow(middle, middle & 0xFFFFFF), null, new Point(x, y), rx, ry);
        switch (p.Id)
        {
            case "nineties":
                d.DrawRectangle(Down(0xFF241058, 0xFF122860, 0xFF0A1230), null, room);
                Lit(0x60E8489C, 1380, 360, 900, 640);
                // Loose shapes, as on every folder and carpet of that time.
                uint[] loud = [0xFFE8489C, 0xFFFFD84A, 0xFF18C8A0, 0xFF5A8CFF, 0xFFFF8A3C];
                for (var i = 0; i < 46; i++)
                {
                    var (x, y, c) = (left + (i * 0.618034 % 1) * wide, 30 + (i * 0.754878 % 1) * 1000, loud[i % 5] & 0x00FFFFFF | 0x40000000);
                    d.PushTransform(new RotateTransform(i * 47 % 360, x, y));
                    switch (i % 4)
                    {
                        case 0: d.Path(N($"M{x - 54} {y}L{x - 27} {y - 26} {x} {y} {x + 27} {y - 26} {x + 54} {y}"), null, Line(c, 10)); break;
                        case 1: d.Path(N($"M{x} {y - 30}L{x + 30} {y + 24}H{x - 30}Z"), null, Line(c, 8)); break;
                        case 2: d.Dot(null, x, y, 24, Line(c, 9)); break;
                        default: d.Path(N($"M{x - 60} {y}C{x - 40} {y - 34} {x - 20} {y + 34} {x} {y}S{x + 40} {y - 34} {x + 60} {y}"), null, Line(c, 10)); break;
                    }
                    d.Pop();
                }
                break;
            case "satellite":
                d.DrawRectangle(Down(0xFF0A1030, 0xFF14305C, 0xFF0A1428), null, room);
                Lit(0x602878D8, 1380, 380, 1000, 680);
                for (var i = 0; i < 170; i++) d.Dot(Ink((uint)(0x40 + i * 37 % 0x90) << 24 | 0xFFFFFF), left + (i * 0.618034 % 1) * wide, (i * 0.754878 % 1) * 900, 1.2 + i % 4 * 0.5);
                for (var i = 0; i < 6; i++) d.Dot(null, 1380, 420, 560 + i * 210, Line((uint)(0x48 - i * 9) << 24 | 0x5FD0F5, 2.5), 250 + i * 110);
                break;
            case "antenna":
                d.DrawRectangle(Down(0xFF3A1E10, 0xFF24120A), null, room);
                Lit(0x50FF9A3C, 1380, 360, 900, 620);
                // Four stripes that run along the wall and turn upwards.
                uint[] stripes = [0xFFF8CC60, 0xFFF29A38, 0xFFD85A24, 0xFF9C3A1E];
                for (var i = 0; i < 4; i++)
                {
                    var (r, y) = (400 - i * 58.0, 700 - i * 58.0);
                    d.Path(N($"M{left} {y}H700A{r} {r} 0 0 0 {700 + r} {y - r}V-60"), null, Line(stripes[i] & 0xFFFFFF | 0x70000000, 59, false));
                }
                break;
            case "boxset":
                d.DrawRectangle(Down(0xFF14302C, 0xFF0C1A1C), null, room);
                Lit(0x486FE0A8, 1380, 360, 900, 620);
                for (var x = left; x < right; x += 46) { var k = (int)((x - left) / 46); d.Box(Ink((uint)(0x0C + k * 11 % 5 * 5) << 24 | 0x6FE0A8), x, 60 + k * 29 % 7 * 14, 40, 1080, 5); }
                break;
            case "cinema":
                for (var x = left; x < right; x += 120) d.DrawRectangle(Along(0, 0xFF1C0A10, 0xFF4A1822, 0xFF1C0A10), null, new Rect(x, 0, 121, 1080));
                d.DrawRectangle(Down(0x30000000, 0x90000000), null, room);
                Lit(0x50E8C27A, 1380, 340, 900, 600);
                break;
            default:
                d.DrawRectangle(Down(0xFF161C28, 0xFF0E1218), null, room);
                uint[] many = [0xE8504A, 0xF2783C, 0xF2B233, 0x62B85A, 0x32B4B0, 0x3C8CE8, 0x6A6AE0, 0xB85CC8];
                for (var i = 0; i < 8; i++) Lit(0x30000000 | many[i], left + 300 + i * 480, 200 + i % 3 * 300, 520, 440);
                for (var y = 0; y < 6; y++)
                    for (var x = 0; x < 13; x++) d.Box(Ink((uint)(0x08 + (x * 7 + y * 5) % 6 * 3) << 24 | 0xFFFFFF), left + 14 + x * 304, 12 + y * 180, 288, 164, 16);
                break;
        }
        // Words stand at the left, and the cards below.
        var shade = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new(-300, 0), EndPoint = new(1250, 0) };
        foreach (var (at, a) in new[] { (0.0, 0x60), (0.25, 0xA8), (0.65, 0x80), (1.0, 0) }) shade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 8, 9, 12), at));
        shade.Freeze();
        d.DrawRectangle(shade, null, room);
        d.DrawRectangle(Down(0x00080A0C, 0xE0080A0C), null, new Rect(left, 560, wide, 520));
    }
}

/// <summary>Shows a drawing in a space of its own size, scaled to the size of the element.</summary>
internal sealed class CableDrawing(double wide, double high) : FrameworkElement
{
    private Drawing? _drawing;
    public Drawing? Drawing { get => _drawing; set { if (_drawing == value) return; _drawing = value; InvalidateVisual(); } }

    protected override Size MeasureOverride(Size available) => new(double.IsNaN(Width) ? wide : Width, double.IsNaN(Height) ? high : Height);

    protected override void OnRender(DrawingContext dc)
    {
        if (_drawing is null) return;
        dc.PushTransform(new ScaleTransform(ActualWidth / wide, ActualHeight / high));
        dc.DrawDrawing(_drawing);
        dc.Pop();
    }

    public static CableDrawing Emblem(string provider, double size) => new(100, 100) { Width = size, Height = size, Drawing = CableArt.EmblemOf(provider), IsHitTestVisible = false };
}
