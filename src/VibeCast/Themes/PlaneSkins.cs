using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// The best-known tails, drawn here line by line after how these aircraft look, so that one recognizes them. All others have the simple shapes of <see cref="Sign"/>.
/// A tail is drawn as one sees it from the left: the nose is to the left. It is 1750 wide and 1220 high, and the fin leans back by 40 degrees in it, see finpaint in planes.hlsl:
/// its front goes from (120, 1100) to (960, 100) and its back from (1070, 1100) to (1230, 100).
/// </summary>
internal static partial class PlaneSkins
{
    public const int Width = 1750, Height = 1220;

    /// <summary>Draws on a tail. <see cref="Right"/> is the other side, whose picture is mirrored afterwards, so letters have to be mirrored before.</summary>
    private sealed partial class Easel(DrawingContext d, bool right)
    {
        public bool Right => right;
        private static SolidColorBrush Brush(uint c) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 - (c >> 24)), (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
        private static Pen Pen(uint c, double w) { var p = new Pen(Brush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

        public Easel All(uint c) { d.DrawRectangle(Brush(c), null, new(0, 0, Width, Height)); return this; }
        /// <summary>From one colour into others, from one point to another.</summary>
        public Easel Fade(double x1, double y1, double x2, double y2, params (double, uint)[] stops)
        {
            var g = new LinearGradientBrush { StartPoint = new(x1, y1), EndPoint = new(x2, y2), MappingMode = BrushMappingMode.Absolute };
            foreach (var (at, c) in stops) g.GradientStops.Add(new(Brush(c).Color, at));
            d.DrawRectangle(g, null, new(0, 0, Width, Height)); return this;
        }
        public Easel Fill(uint c, string path) { d.DrawGeometry(Brush(c), null, Geometry.Parse(path)); return this; }
        public Easel Line(uint c, double w, string path) { d.DrawGeometry(null, Pen(c, w), Geometry.Parse(path)); return this; }
        public Easel Disc(uint c, double x, double y, double r, double r2 = 0) { d.DrawEllipse(Brush(c), null, new(x, y), r, r2 == 0 ? r : r2); return this; }
        public Easel Ring(uint c, double w, double x, double y, double r, double r2 = 0) { d.DrawEllipse(null, Pen(c, w), new(x, y), r, r2 == 0 ? r : r2); return this; }
        /// <summary>What follows is drawn in a place of its own: 0, 0 is there, and turned and as large as it says.</summary>
        public Easel In(double x, double y, double size, Action<Easel> draw, double turn = 0, double lean = 0)
        {
            var m = Matrix.Identity; m.Scale(size, size); m.Skew(lean, 0); m.Rotate(turn); m.Translate(x, y);
            d.PushTransform(new MatrixTransform(m)); draw(this); d.Pop(); return this;
        }
        public Easel Within(string path, Action<Easel> draw) { d.PushClip(Geometry.Parse(path)); draw(this); d.Pop(); return this; }
        public Easel Text(string text, uint c, double x, double y, double size, string font = "Segoe UI", bool leaning = false, double turn = 0, FontWeight? weight = null)
        {
            var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), leaning ? FontStyles.Italic : FontStyles.Normal, weight ?? FontWeights.Bold, FontStretches.Normal), size, Brush(c), 1);
            var m = Matrix.Identity; m.Translate(-t.Width / 2, -t.Height / 2); m.Rotate(right ? -turn : turn); if (right) m.Scale(-1, 1); m.Translate(x, y);
            d.PushTransform(new MatrixTransform(m)); d.DrawText(t, new(0, 0)); d.Pop(); return this;
        }
    }

    private static readonly Dictionary<string, Action<Easel>> Tails = new()
    {
        ["ARG"] = e => Argentina(e), ["EWG"] = e => Eurowings(e), ["VLG"] = e => Dots(e, false), ["AEA"] = e => Europa(e), ["BEL"] = e => Brussels(e), ["PGT"] = e => Pegasus(e), ["TRA"] = e => Transavia(e), ["GLO"] = e => Loops(e), ["ATN"] = e => Globe(e), ["TVS"] = e => Smartwings(e),
        ["WZZ"] = e => Wizz(e), ["GFA"] = e => Falcon(e), ["OMA"] = e => Oman(e), ["KAC"] = e => Kuwait(e), ["RJA"] = e => Crown(e), ["MEA"] = e => Cedar(e), ["KQA"] = e => Kenya(e), ["SAA"] = e => Rainbow(e), ["IGO"] = e => Indigo(e), ["TGW"] = e => Scoot(e.All(0xFFAE00)), ["GIA"] = e => Garuda(e), ["JST"] = e => Jet(e.All(0xE9EAEC)),
        ["ETH"] = e => Ethiopian(e), ["MSR"] = e => Egypt(e), ["PAL"] = e => Philippine(e), ["AAR"] = e => Asiana(e), ["HVN"] = e => Lotus(e), ["RAM"] = e => Maroc(e), ["AZU"] = e => Azul(e), ["EXS"] = e => Sun(e), ["AEE"] = e => Aegean(e), ["SVA"] = e => Saudia(e), ["VOZ"] = e => Virgin(e),
        ["VIV"] = e => Viva(e), ["POE"] = e => Porter(e), ["TSC"] = e => Transat(e), ["CKS"] = e => Kalitta(e), ["ELY"] = e => ElAl(e), ["AUA"] = e => Austrian(e), ["CFG"] = e => Condor(e), ["NAX"] = e => Norwegian(e), ["CCA"] = e => Phoenix(e), ["CES"] = e => Eastern(e), ["CSN"] = e => Southern(e), ["CHH"] = e => Hainan(e),
        ["FFT"] = e => Frontier(e), ["LAN"] = e => Latam(e), ["AVA"] = e => Avianca(e), ["SAS"] = e => Scandinavian(e), ["ICE"] = e => Iceland(e), ["GTI"] = e => Atlas(e), ["CLX"] = e => Cubes(e), ["PAC"] = e => Polar(e), ["ITY"] = e => Italia(e), ["TAP"] = e => Portugal(e),
        ["ASA"] = e => Alaska(e), ["HAL"] = e => Hawaii(e), ["DAL"] = e => Widget(e), ["EDV"] = e => Widget(e), ["AAL"] = e => Flag(e), ["ENY"] = e => Flag(e),
        ["UAL"] = e => United(e), ["SWA"] = e => Southwest(e), ["JBU"] = e => Jetblue(e), ["MXY"] = e => Breeze(e), ["VXP"] = e => Avelo(e), ["NKS"] = e => Spirit(e),
        ["AAY"] = e => Allegiant(e), ["SCX"] = e => Country(e), ["WJA"] = e => Westjet(e), ["UPS"] = e => Brown(e), ["FDX"] = e => Purple(e),
        ["ACA"] = e => e.All(0x16181A).Ring(0xE0202B, 34, 800, 660, 258).In(800, 668, 2.05, l => Leaf(l, 0xE0202B)),
        ["ROU"] = e => e.All(0xB01027).Ring(0xF7F7F7, 34, 800, 660, 258).In(800, 668, 2.05, l => Leaf(l, 0xF7F7F7)),
        ["DLH"] = e => Crane(e, 0x05164D, 0xF7F8FA), ["GEC"] = e => Crane(e, 0x05164D, 0xF7F8FA),
        ["LOT"] = e => Crane(e, 0x11397E, 0xF7F8FA),
        ["BAW"] = e => Union(e),
        ["AFR"] = e => e.All(0xF7F8F9)
            .Fill(0x051039, "M 480,1220 L 1340,0 L 1500,0 L 700,1220 Z").Fill(0x051039, "M 250,1220 L 1130,0 L 1255,0 L 400,1220 Z").Fill(0x051039, "M 60,1220 L 975,0 L 1055,0 L 165,1220 Z").Fill(0xE4002B, "M 850,1220 L 1500,170 L 1500,520 L 1000,1220 Z"),
        ["KLM"] = e => e.All(0xF7F8F9).Text("KLM", 0x00A1DE, 790, 850, 215, "Arial", false, 0, FontWeights.Black).In(800, 575, 1, l => l
            .Fill(0x00A1DE, "M -125,95 L 125,95 L 125,120 L -125,120 Z M -118,78 L -150,-10 L -75,40 L -52,-50 L 0,30 L 52,-50 L 75,40 L 150,-10 L 118,78 Z").Disc(0x00A1DE, -150, -28, 17).Disc(0x00A1DE, 150, -28, 17).Disc(0x00A1DE, -52, -70, 17).Disc(0x00A1DE, 52, -70, 17)
            .Fill(0x00A1DE, "M -10,-20 L -10,-62 L -34,-62 L -34,-82 L -10,-82 L -10,-106 L 10,-106 L 10,-82 L 34,-82 L 34,-62 L 10,-62 L 10,-20 Z")),
        ["RYR"] = e => Harp(e),
        ["SWR"] = e => e.All(0xE2001A).Fill(0xFFFFFF, "M 735,470 H 875 V 610 H 1015 V 750 H 875 V 890 H 735 V 750 H 595 V 610 H 735 Z"),
        ["EIN"] = e => e.All(0x006272).In(800, 720, 1.35, l => l.In(0, -95, 1, h => Heart(h, 0x6CC24A)).In(-98, 40, 1, h => Heart(h, 0x6CC24A), -118).In(98, 40, 1, h => Heart(h, 0x6CC24A), 118).Line(0x6CC24A, 26, "M 0,20 C 10,110 40,170 95,215"), 10),
        ["VIR"] = e => e.All(0xC1001F).Text("virgin", 0xF7F7F7, 795, 760, 300, "Segoe Script", false, -52).Line(0xF7F7F7, 15, "M 545,1010 C 700,900 900,760 1080,430"),
        ["TOM"] = e => e.All(0x70CBF4).In(800, 720, 1, l => l.Line(0xE2001A, 72, "M -250,-60 C -170,130 150,140 235,-70").Disc(0xE2001A, -250, -150, 45).Fill(0xE2001A, "M 170,-85 L 300,-150 L 280,-10 Z")),
        ["THY"] = e => e.All(0xC70A0C).Ring(0xF7F8FA, 26, 800, 700, 250).In(800, 700, 1, l => l
            .Fill(0xF7F8FA, "M -232,85 C -120,20 -70,-20 -20,-95 C 0,-130 45,-190 120,-216 C 75,-150 60,-100 62,-60 C 110,-105 165,-125 232,-100 C 150,-70 110,-20 80,30 C 130,20 180,30 222,62 C 120,60 40,85 -30,130 C 0,80 5,50 -5,20 C -70,60 -140,85 -232,85 Z")),
        ["UAE"] = e => Emirates(e),
        ["QTR"] = e => Oryx(e),
        ["ETD"] = e => Facets(e),
        ["QFA"] = e => Kangaroo(e),
        ["ANZ"] = e => e.All(0x111315).Line(0xF4F6F8, 62, "M 480,1150 C 900,1120 1130,800 990,590 C 890,450 690,530 720,680 C 745,790 890,780 890,690 C 890,640 830,630 810,670")
            .Line(0xF4F6F8, 22, "M 600,1050 C 850,1000 960,860 935,740").Line(0xF4F6F8, 16, "M 1010,560 C 1040,470 1090,380 1160,300").Line(0xF4F6F8, 16, "M 930,520 C 960,420 1010,330 1080,250"),
        ["JAL"] = e => Tsuru(e),
        ["ANA"] = e => e.All(0x13448F).Fill(0x00A0E9, "M 0,1220 L 0,1010 C 420,980 860,760 1150,300 L 1500,300 L 1500,560 C 1120,960 640,1150 0,1220 Z").Text("ANA", 0xF7F8FA, 830, 690, 235, "Arial", true, -30, FontWeights.Black),
        ["SIA"] = e => Singapore(e),
        ["CPA"] = e => e.All(0x005D5D).Fill(0xF4F6F8, "M 330,1010 C 560,820 830,690 1180,330 C 1140,520 1060,650 930,760 C 830,840 640,900 500,1100 C 480,1000 420,980 330,1010 Z").Line(0x005D5D, 15, "M 500,1010 C 660,850 960,730 1130,450").Line(0x005D5D, 12, "M 560,905 C 740,780 920,660 1100,440"),
        ["KAL"] = e => e.All(0x73B9DC).In(800, 700, 1, l => l.Disc(0xFFFFFF, 0, 0, 262).Fill(0xCD2E3A, "M -240,0 A 240,240 0 0 1 240,0 A 120,120 0 0 1 0,0 A 120,120 0 0 0 -240,0 Z").Fill(0x0047A0, "M 240,0 A 240,240 0 0 1 -240,0 A 120,120 0 0 1 0,0 A 120,120 0 0 0 240,0 Z").Line(0xFFFFFF, 24, "M -330,-20 C -250,-20 -120,60 0,0 C 120,-60 250,20 330,20"), -18),
        ["CAL"] = e => e.Fade(300, 1100, 1100, 100, (0, 0xD9C7E6), (1, 0xA58AC4)).In(800, 700, 1.25, l =>
            { for (var i = 0; i < 5; i++) l.In(0, 0, 1, p => p.Disc(0xE88FB4, 0, -118, 92).Disc(0xF6CBDC, 0, -128, 52), i * 72); l.Disc(0xC6457F, 0, 0, 40); for (var i = 0; i < 10; i++) l.In(0, 0, 1, p => p.Line(0xC6457F, 6, "M 0,-40 L 0,-88").Disc(0xF7D35A, 0, -92, 8), i * 36); }, 8),
        ["THA"] = e => e.All(0x4B1077).In(800, 720, 1.05, l => l
            .Fill(0xE24A9A, "M -330,150 C -200,-90 -60,-190 40,-330 C 90,-160 60,-40 -20,60 C -110,130 -220,150 -330,150 Z").Fill(0xD9A441, "M 20,90 C 90,-10 130,-140 110,-300 C 220,-190 250,-60 200,50 C 160,130 80,140 20,90 Z").Fill(0xA43BB3, "M -200,220 C -60,200 120,170 280,40 C 300,150 210,250 60,265 C -40,270 -140,255 -200,220 Z")),
        ["EVA"] = e => Globe(e.All(0x00623B), 0xF08A24),
        ["CMP"] = e => Globe(e.All(0x0B3C8C), 0xD9B46A),
        ["BCS"] = e => e.All(0xFFCC00).Text("DHL", 0xD40511, 800, 790, 270, "Arial", true, 0, FontWeights.Black).Fill(0xD40511, "M 250,770 H 505 L 495,785 H 238 Z M 230,800 H 485 L 475,815 H 218 Z M 210,830 H 465 L 455,845 H 198 Z M 1060,770 H 1400 V 785 H 1055 Z M 1048,800 H 1400 V 815 H 1042 Z M 1036,830 H 1400 V 845 H 1030 Z"),
        ["IBE"] = e => e.All(0xB3152A).Fill(0xFFC20E, "M 420,1220 C 700,1000 960,640 1090,60 L 1240,60 C 1150,640 900,1020 640,1220 Z").Fill(0xF7F8FA, "M 380,1220 C 660,1000 925,640 1060,60 L 1090,60 C 960,640 700,1000 420,1220 Z"),
        ["AIC"] = e => e.All(0xC8102E).In(800, 700, 1, l => { for (var i = 0; i < 7; i++) l.Line(i % 2 == 0 ? 0xE8B04Au : 0x5B1E5Bu, 34, $"M {-420 + i * 90},520 C {-330 + i * 90},180 {-100 + i * 90},-160 {270 + i * 70},-560"); }),
        ["MAS"] = e => e.All(0x0B2C6B).Fill(0xCF0A2C, "M 330,960 C 560,980 860,860 1090,470 C 1080,800 850,1070 560,1090 C 480,1080 390,1030 330,960 Z").Fill(0xF7F8FA, "M 470,850 C 680,850 880,720 1010,470 C 960,780 760,930 560,940 Z").Fill(0x2E6FC4, "M 700,560 C 800,540 890,470 950,380 C 940,520 860,640 770,680 Z"),
        ["VOI"] = e => { var n = new Random(4); e.All(0x2B2B33); uint[] c = [0xA3238E, 0x74C045, 0x00A5D9, 0xE5007E, 0xF2C230]; for (var y = 80; y < 1150; y += 74) for (var x = 100; x < 1400; x += 74) if (n.NextDouble() < 0.62) e.Fill(c[n.Next(c.Length)], FormattableString.Invariant($"M {x},{y} h 62 v 62 h -62 Z")); },
        ["AXM"] = e => e.All(0xE2231A).Text("Air", 0xF7F8FA, 850, 620, 210, "Segoe Script", true, -12).Text("Asia", 0xF7F8FA, 800, 820, 210, "Segoe Script", true, -12),
        ["EZY"] = e => e.All(0xFF6600).Text("easyJet", 0xF7F8FA, 800, 830, 150, "Georgia"),
        ["FIN"] = e => e.All(0xF7F8F9).In(0, 0, 1, l => l.Fill(0x0B1560, e.Right ? "M 1080,1040 L 790,430 H 510 L 580,540 H 715 L 765,650 H 615 L 680,760 H 818 L 950,1040 Z" : "M 610,1040 L 900,430 H 1180 L 1110,540 H 975 L 925,650 H 1075 L 1010,760 H 872 L 740,1040 Z")),
        ["AMX"] = e => Eagle(e),
    };

    /// <summary>Whether this airline's tail is drawn here.</summary>
    public static bool Has(int livery) => Key(livery) is not null;
    private static string? Key(int livery) => Liveries.All[livery].Codes.Split(',').FirstOrDefault(Tails.ContainsKey);
    public static IEnumerable<int> Drawn => Enumerable.Range(0, Liveries.All.Length).Where(Has);
    /// <summary>Drawn ones no airline has, for the tests.</summary>
    internal static IEnumerable<string> Lost => Tails.Keys.Where(k => !Liveries.All.Any(l => l.Codes.Split(',').Contains(k)));

    // ---- For the graphics card ----

    /// <summary>Of the one in focus: its tail, when it is drawn here, with its name and number.</summary>
    public sealed record Skin(int Livery, string? Number, byte[]? Tail, byte[] Words);
    public const int LargeWidth = 3072, LargeHeight = 1352, WordsWidth = 2048, WordsHeight = 320, SmallWidth = 512, SmallHeight = 222;
    /// <summary>So much of such a picture is for the fins. Below them is what is painted on the hull, the same in planes.hlsl.</summary>
    public const double Fins = 0.7929;
    private static volatile Skin? _last;
    private static int _busy;

    /// <summary>What that one has. It takes a moment, so it is null at first, unless one waits for it.</summary>
    public static Skin? Of(int livery, string? number, bool wait = false)
    {
        _asked = Environment.TickCount64;
        if (_last is { } l && (l.Livery, l.Number) == (livery, number)) return l;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return null;
        var t = Drawing(() =>
        {
            // Two sets of bytes in turn, as every flight one looks at needs one. The other one may still be on its way to the graphics card.
            _spares ??= [(new byte[LargeWidth * LargeHeight * 4], new byte[WordsWidth * WordsHeight]), (new byte[LargeWidth * LargeHeight * 4], new byte[WordsWidth * WordsHeight])];
            var (tail, words) = _spares[_spare ^= 1];
            try { _last = new(livery, number, Has(livery) ? Tail(livery, LargeWidth, LargeHeight, tail) : null, Words(livery, number, WordsWidth, WordsHeight, words)); }
            finally { _busy = 0; }
            Tidy();
        });
        if (!wait) return null;
        t.Wait();
        return _last;
    }
    private static (byte[] Tail, byte[] Words)[]? _spares;
    private static int _spare;
    private static long _asked;
    private static bool _tidies;
    /// <summary>So long after the last flight one looked at, the room for drawing them goes. Whoever still has a <see cref="Skin"/> keeps its bytes.</summary>
    private const int Rests = 15_000;

    /// <summary>On the thread that draws them, so it never takes away what is being drawn.</summary>
    private static async void Tidy()
    {
        if (_tidies) return;
        _tidies = true;
        var rest = false;
        while (!rest)
        {
            await Task.Delay(Rests).ConfigureAwait(false);
            await Drawing(() =>
            {
                if (Environment.TickCount64 - Volatile.Read(ref _asked) < Rests) return;
                (_last, _spares, _tidies, rest) = (null, null, false, true);
                _large?.Clear();
            }).ConfigureAwait(false);
        }
    }

    /// <summary>All tails that are drawn here, one after the other.</summary>
    public static byte[][] Small => Smalls.Value;
    private static readonly Folded Smalls = new(() => { byte[][] all = []; Drawing(() => all = Drawn.Select(i => Tail(i, SmallWidth, SmallHeight)).ToArray()).Wait(); return all; });

    public const int GlyphsWidth = 512, GlyphsHeight = 192;
    /// <summary>Letters and digits for the screens of cockpits, from the space on, sixteen in a row.</summary>
    public static byte[] Glyphs => Letters.Value;
    private static readonly Lazy<byte[]> Letters = new(() =>
    {
        var one = new byte[GlyphsWidth * GlyphsHeight];
        Drawing(() =>
        {
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
                for (var i = 1; i < 64; i++)
                {
                    var t = new FormattedText(((char)(32 + i)).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 42, Brushes.White, 1);
                    d.DrawText(t, new(i % 16 * 32 + 16 - t.Width / 2, i / 16 * 48 + 24 - t.Height / 2));
                }
            var dots = Pixels(v, GlyphsWidth, GlyphsHeight);
            for (var i = 0; i < one.Length; i++) one[i] = dots[i * 4 + 3];
        }).Wait();
        return one;
    });

    /// <summary>WPF leaves something behind in each thread that draws with it, so there is only this one.</summary>
    private static Task Drawing(Action draw)
    {
        lock (Waiting)
        {
            if (_drawer is null)
            {
                _drawer = new Thread(() => { foreach (var next in Waiting.GetConsumingEnumerable()) next.RunSynchronously(); }) { IsBackground = true, Name = "Skins", Priority = ThreadPriority.BelowNormal };
                _drawer.SetApartmentState(ApartmentState.STA);
                _drawer.Start();
            }
        }
        var task = new Task(draw);
        Waiting.Add(task);
        return task;
    }
    private static readonly System.Collections.Concurrent.BlockingCollection<Task> Waiting = [];
    private static Thread? _drawer;

    /// <summary>Both sides of a tail beside each other, and below them those of the hull, which lets through what it does not paint: blue, green, red and how much it covers. Needs a thread of WPF.</summary>
    public static byte[] Tail(int livery, int width, int height, byte[]? into = null)
    {
        var v = new DrawingVisual();
        var (key, fins) = (Key(livery)!, (int)Math.Round(height * Fins));
        using (var d = v.RenderOpen())
            for (var side = 0; side < 2; side++)
            {
                d.PushClip(new RectangleGeometry(new(side * width / 2.0, 0, width / 2.0, fins)));
                d.PushTransform(new MatrixTransform(width / 2.0 / Width, 0, 0, fins / (double)Height, side * width / 2.0, 0));
                Tails[key](new(d, side == 1));
                d.Pop(); d.Pop();
                if (!Hulls.TryGetValue(key, out var hull)) continue;
                d.PushClip(new RectangleGeometry(new(side * width / 2.0, fins, width / 2.0, height - fins)));
                var (x, y) = (width / 2.0 / HullWide, (height - fins) / (double)HullHigh);
                d.PushTransform(new MatrixTransform(x, 0, 0, y, side * width / 2.0 - HullFrom * x, fins - 1100 * y));
                hull(new(d, side == 1));
                d.Pop(); d.Pop();
            }
        var dots = Pixels(v, width, height, into);
        // The colour alone, and that of the hull where nothing covers it, or the edges would be dark.
        var body = Liveries.All[livery].Body;
        for (var i = fins * width * 4; i < width * height * 4; i += 4)
        {
            var a = dots[i + 3];
            if (a == 255) continue;
            for (var n = 0; n < 3; n++) dots[i + n] = a == 0 ? (byte)(body >> 8 * n) : (byte)Math.Min(255, dots[i + n] * 255 / a);
        }
        return dots;
    }

    /// <summary>The name of the airline as large as the picture allows, and below it the number of this aircraft. A byte says how much of a dot is covered.</summary>
    public static byte[] Words(int livery, string? number, int width, int height, byte[]? into = null)
    {
        var l = Liveries.All[livery];
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            if (l.Title.Length > 0)
            {
                // As on the small picture of all names, so that it stays where it was.
                var (w, h) = (Liveries.Write(null, l), (double)Liveries.NameHeight);
                d.PushTransform(new MatrixTransform(width / w, 0, 0, height * 0.75 / h, 0, 0));
                Liveries.Write(d, l);
                d.Pop();
            }
            if (number is { Length: > 0 })
            {
                var t = new FormattedText(number, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 100, Brushes.White, 1);
                // Four times as wide as high, on half of the width and a fifth of the height.
                var (bw, bh) = (width * 0.5, height * 0.2); var scale = Math.Min(bh / 80 * 0.9, 1e9);
                var sx = bw / 4 / bh * scale;
                if (t.Width * sx > bw * 0.96) { var k = bw * 0.96 / (t.Width * sx); (sx, scale) = (sx * k, scale * k); }
                d.PushTransform(new MatrixTransform(sx, 0, 0, scale, bw / 2 - t.Width * sx / 2, height * 0.88 - t.Height * scale / 2));
                d.DrawText(t, new(0, 0));
                d.Pop();
            }
        }
        var dots = Pixels(v, width, height);
        var one = into ?? new byte[width * height];
        for (var i = 0; i < one.Length; i++) one[i] = dots[i * 4 + 3];
        return one;
    }

    [ThreadStatic] private static Dictionary<(int, int), RenderTargetBitmap>? _large;
    private static byte[] Pixels(DrawingVisual v, int width, int height, byte[]? into = null)
    {
        // Large ones are drawn again and again, and Windows would keep the memory of each until much later.
        if (!(_large ??= []).TryGetValue((width, height), out var picture))
        {
            picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            if (into is not null) _large[(width, height)] = picture;
        }
        picture.Clear();
        picture.Render(v);
        var dots = into ?? new byte[width * height * 4];
        picture.CopyPixels(dots, width * 4, 0);
        return dots;
    }

    // ---- What takes more lines ----

    /// <summary>The same path on the other side, when that is -1.</summary>
    private static string Turned(int side, string path) => side > 0 ? path : string.Join(' ', path.Split(' ').Select(p => p.Contains(',') ? FormattableString.Invariant($"{-double.Parse(p.Split(',')[0], CultureInfo.InvariantCulture)},{p.Split(',')[1]}") : p));




    /// <summary>A globe with its lines, larger than the fin.</summary>
    private static void Globe(Easel e, uint c = 0x5FB4F0) => e.In(830, 690, 1, l =>
    {
        l.Ring(c, 17, 0, 0, 470);
        foreach (var r in new[] { 110, 255, 385 }) l.Ring(c, 14, 0, 0, r, 470);
        l.Line(c, 14, "M 0,-470 V 470 M -470,0 H 470");
        foreach (var y in new[] { 165, 320 }) { var w = Math.Sqrt(470 * 470 - y * y); foreach (var s in new[] { -1, 1 }) l.Line(c, 14, FormattableString.Invariant($"M {-w:0},{s * y} C {-w * 0.5:0},{s * (y + 42)} {w * 0.5:0},{s * (y + 42)} {w:0},{s * y}")); }
    }, 24);


    /// <summary>A maple leaf with eleven points, some 200 high.</summary>
    private static void Leaf(Easel l, uint c) => l.Fill(c, "M 0,-100 L 17,-68 C 19,-64 23,-64 27,-66 L 43,-74 L 34,-29 C 33,-22 38,-21 41,-25 L 62,-48 L 67,-36 C 68,-34 70,-33 73,-33 L 97,-38 L 89,-11 C 88,-7 88,-5 91,-3 L 101,2 L 60,36 C 57,39 57,41 58,44 L 62,57 L 12,49 C 7,48 4,51 4,55 L 7,102 L -7,102 L -4,55 C -4,51 -7,48 -12,49 L -62,57 L -58,44 C -57,41 -57,39 -60,36 L -101,2 L -91,-3 C -88,-5 -88,-7 -89,-11 L -97,-38 L -73,-33 C -70,-33 -68,-34 -67,-36 L -62,-48 L -41,-25 C -38,-21 -33,-22 -34,-29 L -43,-74 L -27,-66 C -23,-64 -19,-64 -17,-68 Z");
    private static void Heart(Easel l, uint c) => l.Fill(c, "M 0,85 C -105,20 -115,-85 -50,-98 C -20,-102 -4,-82 0,-62 C 4,-82 20,-102 50,-98 C 115,-85 105,20 0,85 Z");

    /// <summary>A crane that rises, in a thin ring.</summary>
    private static void Crane(Easel e, uint ground, uint c) => e.All(ground).Ring(c, 24, 810, 690, 268).In(810, 690, 1, l => l
        // Its beak, neck and body, with the legs behind.
        .Line(c, 22, "M -226,-86 C -150,-100 -96,-66 -50,-10 C -20,28 30,52 96,72").Fill(c, "M -262,-76 L -196,-106 L -190,-78 Z").Fill(c, "M -70,-34 C -10,-10 60,20 130,86 C 60,96 -10,70 -50,20 Z").Line(c, 10, "M 100,78 C 160,110 200,140 228,176")
        // Wings of long feathers.
        .Line(c, 20, "M -30,0 C -20,-90 20,-170 96,-232").Line(c, 20, "M -6,12 C 12,-70 62,-146 142,-196").Line(c, 20, "M 20,26 C 46,-50 104,-108 186,-146").Line(c, 20, "M 46,42 C 86,-24 146,-66 222,-86").Line(c, 18, "M 74,58 C 122,12 178,-10 244,-18"), -6);

    private static void Union(Easel e)
    {
        // A flag in the wind, larger than the fin.
        e.All(0x14255B);
        e.Fill(0xF4F6F8, "M 0,800 C 300,760 500,900 760,800 C 1000,700 1150,520 1500,560 L 1500,860 C 1180,820 1040,1000 790,1090 C 520,1180 300,1060 0,1100 Z").Fill(0xC8202F, "M 0,880 C 300,840 510,970 770,880 C 1010,780 1160,610 1500,640 L 1500,770 C 1170,730 1030,910 785,1000 C 520,1090 300,980 0,1020 Z");
        e.Fill(0xF4F6F8, "M 640,1220 C 760,900 960,520 1000,0 L 1240,0 C 1200,560 1030,900 940,1220 Z").Fill(0xC8202F, "M 720,1220 C 840,900 1030,520 1070,0 L 1175,0 C 1140,560 960,900 860,1220 Z");
        e.Fill(0xC8202F, "M 560,935 C 700,935 900,800 1050,680 L 1090,790 C 940,900 720,1040 570,1050 Z");
        e.Line(0xF4F6F8, 58, "M 300,560 C 480,620 620,720 760,850").Line(0xC8202F, 24, "M 300,574 C 480,634 620,734 760,864").Line(0xF4F6F8, 58, "M 1420,170 C 1280,360 1140,520 1000,680").Line(0xC8202F, 24, "M 1420,184 C 1280,374 1140,534 1000,694");
        e.Line(0xF4F6F8, 50, "M 700,280 C 800,420 860,560 890,740").Line(0xC8202F, 20, "M 712,280 C 812,420 872,560 902,740");
    }

    private static void Harp(Easel e) => e.All(0x073590).In(820, 700, 1.05, l =>
    {
        // A harp whose pillar is a woman with a wing.
        l.Fill(0xF1C933, "M -210,-215 C -160,-260 -90,-240 -80,-180 C -30,-150 90,-130 200,-215 C 235,-235 250,-200 225,-170 C 130,-70 10,-80 -76,-112 C -86,20 -40,160 60,262 C 80,290 40,300 15,280 C -130,150 -170,-20 -160,-150 C -190,-150 -215,-180 -210,-215 Z");
        l.Fill(0xF1C933, "M 200,-180 C 210,0 170,150 62,262 L 28,240 C 130,130 170,0 172,-160 Z");
        for (var i = 0; i < 7; i++) l.Line(0xF1C933, 7, FormattableString.Invariant($"M {-46 + i * 33},{-96 + Math.Abs(i - 3) * -4} L {-42 + i * 29},{52 + i * 24 - (i > 3 ? (i - 3) * 38 : 0)}"));
        l.Disc(0xF1C933, -150, -250, 30);
    });

    private static void Emirates(Easel e) => e.All(0xF7F8FA)
        .Fill(0x00793A, "M 0,0 L 1500,0 L 1500,250 C 1240,300 1130,470 900,470 C 700,470 560,560 380,700 L 0,700 Z")
        .Fill(0x111315, "M 0,1220 L 0,1000 C 420,1000 640,880 880,850 C 1100,820 1240,700 1500,640 L 1500,1220 Z")
        .Fill(0xD71A21, "M 0,1220 L 560,560 C 660,520 700,500 780,480 C 720,640 640,900 640,1220 Z");

    /// <summary>The head of an oryx with its long horns.</summary>
    private static void Oryx(Easel e) => e.All(0x5C0632).In(810, 720, 1.05, l => l
        .Fill(0xF2EEF0, "M -250,130 C -190,60 -140,0 -90,-50 C -60,-80 -20,-92 14,-84 L 52,-112 L 50,-60 C 90,-20 110,50 112,130 C 60,60 10,40 -50,60 C -100,80 -140,120 -170,176 C -200,196 -250,180 -250,130 Z")
        .Line(0xF2EEF0, 22, "M -10,-82 C 60,-190 170,-290 310,-340").Line(0xF2EEF0, 20, "M 36,-88 C 110,-170 220,-240 350,-270").Disc(0x5C0632, -62, -24, 13).Line(0x5C0632, 12, "M -226,150 C -200,146 -184,138 -172,122")
        .Fill(0xF2EEF0, "M 112,130 C 150,200 150,270 120,340 C 60,250 0,190 -60,160 C 0,110 60,90 112,130 Z"));

    private static void Facets(Easel e)
    {
        var n = new Random(9); uint[] c = [0xBD8B3A, 0xD3A95C, 0xE3C78A, 0x9C6E2A, 0xF1E4C6, 0xC6B79A, 0xA98A5A, 0x7D5A2B];
        e.All(0xBD8B3A);
        const int s = 165;
        for (var y = 0; y < 9; y++) for (var x = 0; x < 12; x++)
        {
            // Points of a grid, each moved by chance but always the same way.
            Point At(int i, int j) { var r = new Random(i * 71 + j * 1313 + 5); return new(i * s - 80 + (r.NextDouble() - 0.5) * 95 + j * 18, j * s - 60 + (r.NextDouble() - 0.5) * 95); }
            var (a, b, d, f) = (At(x, y), At(x + 1, y), At(x, y + 1), At(x + 1, y + 1));
            e.Fill(c[n.Next(c.Length)], FormattableString.Invariant($"M {a.X},{a.Y} L {b.X},{b.Y} L {d.X},{d.Y} Z")).Fill(c[n.Next(c.Length)], FormattableString.Invariant($"M {b.X},{b.Y} L {f.X},{f.Y} L {d.X},{d.Y} Z"));
        }
    }

    /// <summary>A kangaroo that leaps forward.</summary>
    private static void Kangaroo(Easel e) => e.All(0xD8001B).Fill(0xB00016, "M 0,1220 C 420,1160 760,1010 960,760 L 1500,900 L 1500,1220 Z").In(800, 700, 1.12, l => l
        .Fill(0xF7F8FA, "M -330,-60 C -318,-78 -292,-92 -270,-94 L -262,-136 L -240,-100 L -226,-138 L -214,-94 C -196,-84 -184,-66 -168,-50 C -120,-66 -40,-86 40,-70 C 120,-52 180,0 250,40 C 320,80 390,90 460,70 C 400,130 310,140 230,110 C 180,92 140,66 110,60 C 130,96 140,130 122,160 C 100,190 40,196 -20,210 C -60,220 -96,240 -130,262 C -150,268 -156,250 -140,238 C -100,206 -60,180 -20,166 C 0,156 -4,140 -20,126 C -50,100 -80,76 -104,44 C -130,60 -160,74 -190,82 C -206,86 -212,72 -200,64 C -176,50 -160,34 -152,18 C -180,4 -204,-16 -224,-36 C -256,-30 -296,-32 -322,-42 C -332,-46 -336,-52 -330,-60 Z"));

    /// <summary>A crane whose wings are a circle.</summary>
    private static void Tsuru(Easel e) => e.All(0xF7F8F9).In(810, 700, 1.08, l => l.Disc(0xD7000F, 0, 0, 290)
        .Fill(0xF7F8F9, "M -30,-300 L 30,-300 L 14,-216 L -14,-216 Z") // Where the tips of its wings meet.
        // Its neck and head, and the feathers.
        .Line(0xF7F8F9, 26, "M 6,180 C -46,110 -44,40 0,-10 C 34,-52 22,-100 -20,-112").Fill(0xF7F8F9, "M -8,-128 L -86,-96 L -14,-92 Z").Disc(0xD7000F, -20, -108, 6)
        .Line(0xF7F8F9, 11, "M -60,150 C -150,120 -210,40 -220,-60").Line(0xF7F8F9, 11, "M -66,96 C -130,60 -166,0 -168,-80").Line(0xF7F8F9, 11, "M -70,40 C -104,10 -116,-40 -112,-100").Line(0xF7F8F9, 11, "M 60,150 C 150,120 210,40 220,-60").Line(0xF7F8F9, 11, "M 66,96 C 130,60 166,0 168,-80").Line(0xF7F8F9, 11, "M 70,40 C 104,10 116,-40 112,-100")
        .Text("JAL", 0xF7F8F9, 0, 225, 78, "Arial", true, 0, FontWeights.Black));

    /// <summary>The head of an eagle warrior.</summary>
    private static void Eagle(Easel e) => e.All(0x0B2343).In(820, 700, 1.05, l => l
        .Fill(0xF4F6F8, "M -250,20 C -230,-120 -120,-240 40,-250 C 170,-256 270,-200 330,-130 C 250,-140 200,-130 170,-110 C 240,-90 290,-40 310,30 C 240,-10 190,-14 150,0 C 210,40 240,100 240,170 C 190,110 140,90 90,90 C 100,150 80,210 30,250 C 30,190 0,150 -50,130 C -100,110 -150,110 -180,150 C -200,120 -190,90 -160,74 C -190,60 -230,50 -250,20 Z")
        .Fill(0x0B2343, "M -120,-60 C -80,-110 0,-120 50,-80 C 0,-70 -60,-60 -120,-60 Z").Disc(0xF4F6F8, -40, -82, 12).Line(0xE1002A, 20, "M -110,40 C -50,10 30,10 90,40").Line(0x0B2343, 14, "M 70,-190 C 140,-180 200,-160 250,-140").Line(0x0B2343, 14, "M 90,-120 C 150,-100 210,-60 240,-20"));

}
