using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Paints what is on packs, cards of videos and signs. All in one thread, for WPF keeps something for each thread that draws.</summary>
internal static class FairArt
{
    private static readonly Lazy<Dispatcher> Hand = new(() =>
    {
        var there = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() => { there.SetResult(Dispatcher.CurrentDispatcher); Dispatcher.Run(); }) { IsBackground = true, Name = "Fair pictures", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return there.Task.Result;
    });
    private const int W = FairPainter.Wide, H = FairPainter.High;
    private static readonly Typeface Heavy = new(Ui.Font, FontStyles.Normal, FontWeights.Black, FontStretches.Condensed), Half = new(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static async Task<byte[]?> Paint(Action<DrawingContext> what, CancellationToken ct) => await Hand.Value.InvokeAsync(() =>
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen()) what(d);
        var t = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        t.Render(v);
        var all = new byte[W * H * 4];
        new FormatConvertedBitmap(t, PixelFormats.Bgra32, null, 0).CopyPixels(all, W * 4, 0);
        return all;
    }, DispatcherPriority.Normal, ct);

    /// <summary>A poster fills the card. What is too much on two sides is cut off.</summary>
    public static byte[] Poster(BitmapSource p)
    {
        var all = PosterPixels.From(p, 0, true).Levels[0];
        var same = (byte[])all.Clone();
        for (var i = 3; i < same.Length; i += 4) same[i] = 255;
        return same;
    }

    private static FormattedText Text(string s, Typeface face, double size, Brush brush, double wide, int lines = 1, TextAlignment align = TextAlignment.Center) =>
        new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush, 1) { MaxTextWidth = wide, MaxLineCount = lines, TextAlignment = align, Trimming = TextTrimming.CharacterEllipsis };

    /// <summary>A video has a wide picture. It stands in front of itself, large and out of focus, over its name.</summary>
    public static Task<byte[]?> Video(BitmapSource? picture, string name, string from, Vector3 colour, FairMark? mark, bool middle, CancellationToken ct) => Paint(d =>
    {
        var c = Of(colour);
        d.DrawRectangle(new LinearGradientBrush(Times(c, 0.8), Times(c, 0.25), 90), null, new Rect(0, 0, W, H));
        if (picture is not null)
        {
            // Made very small first, which blurs it.
            var small = new TransformedBitmap(picture, new ScaleTransform(12.0 / picture.PixelWidth, 9.0 / picture.PixelHeight));
            d.PushOpacity(0.75);
            var brush = new ImageBrush(small) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            d.DrawRectangle(brush, null, new Rect(-20, -20, W + 40, H + 40));
            d.Pop();
            d.DrawRectangle(new LinearGradientBrush(Color.FromArgb(40, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), 90), null, new Rect(0, 0, W, H));
            var high = (W - 40) * 9.0 / 16;
            var shown = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(shown, BitmapScalingMode.HighQuality);
            d.DrawRoundedRectangle(shown, new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 2), new Rect(20, 118, W - 40, high), 14, 14);
        }
        d.DrawGeometry(Brushes.White, null, Geometry.Parse("M 28,40 L 28,76 L 58,58 Z"));
        d.DrawText(Text("Video", Half, 30, Brushes.White, 300, 1, TextAlignment.Left), new(72, 37));
        d.DrawText(Text(name, Heavy, 44, Brushes.White, W - 48, 4, TextAlignment.Left), new(26, 400));
        d.DrawText(Text(from, Half, 27, new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)), W - 48, 1, TextAlignment.Left), new(26, 654));
        if (mark is not null) Put(d, mark, middle);
    }, ct);

    public static byte[] Jpeg(BitmapSource p)
    {
        using var to = new System.IO.MemoryStream();
        new JpegBitmapEncoder { QualityLevel = 92, Frames = { BitmapFrame.Create(p) } }.Save(to);
        return to.ToArray();
    }

    /// <summary>A game has a box, which can be high or wide. It stands whole on its own colours, with the console below.</summary>
    public static Task<byte[]?> Game(BitmapSource? box, string name, string console, Vector3 colour, FairMark? mark, bool middle, CancellationToken ct) => Paint(d =>
    {
        var c = Of(colour);
        d.DrawRectangle(new LinearGradientBrush(Times(c, 1.1), Times(c, 0.22), 90), null, new Rect(0, 0, W, H));
        // Pixels that fly up.
        var r = new Random(name.Sum(x => x));
        for (var i = 0; i < 70; i++) { double y = r.Next(H), size = 6 + r.Next(3) * 6; d.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(18 + r.Next(50) * y / H), 255, 255, 255)), null, new Rect(Math.Floor(r.Next(W) / 12.0) * 12, Math.Floor(y / 12) * 12, size, size)); }
        if (box is not null)
        {
            var by = Math.Min((W - 36.0) / box.PixelWidth, 590.0 / box.PixelHeight);
            Size size = new(box.PixelWidth * by, box.PixelHeight * by);
            var at = new Rect(new((W - size.Width) / 2, 20 + (590 - size.Height) / 2), size);
            d.DrawRectangle(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), null, new Rect(at.X + 7, at.Y + 9, at.Width, at.Height));
            var shown = new ImageBrush(box) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(shown, BitmapScalingMode.HighQuality);
            d.DrawRectangle(shown, null, at);
        }
        else
        {
            var pad = Geometry.Parse(MenuIcons.Pad);
            d.PushTransform(new TranslateTransform(W / 2.0 - 96, 90));
            d.PushTransform(new ScaleTransform(8, 8));
            d.DrawGeometry(null, new Pen(Brushes.White, 1.6) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, pad);
            d.Pop();
            d.Pop();
            var title = Text(name, Heavy, 50, Brushes.White, W - 48, 5);
            d.DrawText(title, new(24, 330));
        }
        d.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), null, new Rect(0, 628, W, H - 628));
        d.DrawText(Text(console, Half, 32, Brushes.White, W - 40), new(20, 646));
        if (mark is not null) Put(d, mark, middle);
    }, ct);

    private static Color Of(Vector3 v) => Color.FromRgb((byte)Math.Clamp(v.X * 255, 0, 255), (byte)Math.Clamp(v.Y * 255, 0, 255), (byte)Math.Clamp(v.Z * 255, 0, 255));
    private static Color Times(Color c, double by) => Color.FromRgb((byte)Math.Min(255, c.R * by), (byte)Math.Min(255, c.G * by), (byte)Math.Min(255, c.B * by));
    private static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    private static Color Faint(Color c, double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);

    /// <summary>The front of a pack. Where it covers little, the bare foil shows, which breaks the light into colours.</summary>
    public static Task<byte[]?> Pack(PackKind kind, CancellationToken ct) => Paint(d =>
    {
        Color one = Look.Rgb(kind.One), two = Look.Rgb(kind.Two);
        d.DrawRectangle(new LinearGradientBrush(Faint(Mix(one, two, 0.25), 0.72), Faint(Times(one, 0.55), 0.95), 78), null, new Rect(0, 0, W, H));
        var r = new Random(kind.Id.Sum(c => c) * 31);
        Point middle = new(W / 2.0, 318);
        Motif(d, kind, one, two, middle, r, W);
        // The name, on a dark field that keeps it readable.
        d.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Faint(Times(one, 0.22), 0.96), 90), null, new Rect(0, 430, W, 200));
        var size0 = 84.0;
        FormattedText name;
        do name = Text(kind.Name.ToUpper(CultureInfo.CurrentUICulture), Heavy, size0 -= 4, Brushes.White, W - 48, 2); while (size0 > 34 && (name.Height > 128 || kind.Name.Split(' ').Any(w => new FormattedText(w.ToUpper(CultureInfo.CurrentUICulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Heavy, size0, Brushes.White, 1).Width > W - 50)));
        d.DrawText(Text(kind.Name.ToUpper(CultureInfo.CurrentUICulture), Heavy, size0, new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)), W - 48, 2), new(27, 596 - name.Height + 4));
        d.DrawText(name, new(24, 596 - name.Height));
        d.DrawText(Text(kind.Id == "make" ? "Say it or type it" : $"{PrizeOdds.PackSize} cards  ·  1 rare or better", Half, 22, new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)), W - 48), new(24, 604));
    }, ct);

    /// <summary>The drawing of a kind, around this point.</summary>
    private static void Motif(DrawingContext d, PackKind kind, Color one, Color two, Point middle, Random r, int w0)
    {
        var light = new SolidColorBrush(Faint(two, 0.55));
        switch (kind.Pattern)
        {
            case 0: // Rays from the middle, and rings as of a film reel.
                for (var i = 0; i < 24; i++) d.DrawGeometry(new SolidColorBrush(Faint(two, i % 2 == 0 ? 0.26 : 0.05)), null, Wedge(middle, 700, i * 15, 7.5));
                foreach (var (size, a) in new[] { (178.0, 0.95), (160, 0.5) }) d.DrawEllipse(null, new Pen(new SolidColorBrush(Faint(two, a)), size > 170 ? 10 : 3), middle, size, size);
                d.DrawEllipse(new SolidColorBrush(Faint(Times(one, 0.45), 0.95)), null, middle, 152, 152);
                for (var i = 0; i < 6; i++) { var (s, c) = Math.SinCos(i * Math.PI / 3); d.DrawEllipse(light, null, new(middle.X + s * 92, middle.Y + c * 92), 36, 36); }
                d.DrawEllipse(light, null, middle, 22, 22);
                break;
            case 1: // Panes that fly towards one.
                for (var i = 9; i >= 0; i--)
                {
                    d.PushTransform(new RotateTransform(-24 + i * 6.5, middle.X, middle.Y));
                    d.DrawRoundedRectangle(new SolidColorBrush(Faint(Mix(two, one, i / 10.0), i == 0 ? 0.95 : 0.55)), new Pen(new SolidColorBrush(Faint(Colors.White, 0.45)), 3), new Rect(middle.X - 88 - i * 17, middle.Y - 128 - i * 19, 176 + i * 34, 256 + i * 38), 20, 20);
                    d.Pop();
                }
                d.DrawGeometry(new SolidColorBrush(Faint(Times(one, 0.5), 0.95)), null, Geometry.Parse($"M {F(middle.X - 34)},{F(middle.Y - 62)} L {F(middle.X - 34)},{F(middle.Y + 42)} L {F(middle.X + 58)},{F(middle.Y - 10)} Z"));
                break;
            case 2: // Teeth, and an eye between them.
                for (var side = -1; side <= 1; side += 2) for (var i = 0; i < 8; i++)
                {
                    var x = i * w0 / 8.0 + (side > 0 ? 30 : 0); var tall = 130 + r.Next(110);
                    d.DrawGeometry(new SolidColorBrush(Faint(i % 2 == 0 ? two : Mix(two, one, 0.45), 0.85)), null, Geometry.Parse($"M {F(x - 6)},{F(side < 0 ? 70 : 590)} L {F(x + w0 / 8.0 + 6)},{F(side < 0 ? 70 : 590)} L {F(x + w0 / 16.0)},{F(side < 0 ? 70 + tall : 590 - tall)} Z"));
                }
                d.DrawGeometry(new SolidColorBrush(Faint(Mix(two, Colors.White, 0.8), 1)), null, Geometry.Parse($"M {F(middle.X - 140)},{F(middle.Y)} Q {F(middle.X)},{F(middle.Y - 110)} {F(middle.X + 140)},{F(middle.Y)} Q {F(middle.X)},{F(middle.Y + 110)} {F(middle.X - 140)},{F(middle.Y)} Z"));
                d.DrawEllipse(new SolidColorBrush(two), null, middle, 50, 50);
                d.DrawEllipse(Brushes.Black, null, middle, 16, 46);
                break;
            case 3: // Balloons and paper.
                for (var i = 0; i < 90; i++) { d.PushTransform(new RotateTransform(r.Next(180), 0, 0)); d.Pop(); d.DrawEllipse(new SolidColorBrush(Faint(i % 3 == 0 ? Colors.White : i % 3 == 1 ? two : Mix(one, Colors.White, 0.4), 0.6)), null, new(r.Next(w0), 60 + r.Next(560)), 5 + r.Next(9), 5 + r.Next(9)); }
                d.DrawEllipse(new SolidColorBrush(Faint(two, 1)), null, middle, 150, 150);
                foreach (var s in new[] { -1, 1 }) d.DrawEllipse(new SolidColorBrush(Times(one, 0.4)), null, new(middle.X + s * 52, middle.Y - 34), 17, 27);
                d.DrawGeometry(new SolidColorBrush(Times(one, 0.4)), null, Geometry.Parse($"M {F(middle.X - 88)},{F(middle.Y + 22)} Q {F(middle.X)},{F(middle.Y + 50)} {F(middle.X + 88)},{F(middle.Y + 22)} Q {F(middle.X + 60)},{F(middle.Y + 112)} {F(middle.X)},{F(middle.Y + 112)} Q {F(middle.X - 60)},{F(middle.Y + 112)} {F(middle.X - 88)},{F(middle.Y + 22)} Z"));
                break;
            case 4: // A planet, or a stone that is cut.
                for (var i = 0; i < 110; i++) { var z = 1 + r.NextDouble() * 3; d.DrawEllipse(new SolidColorBrush(Faint(Colors.White, 0.35 + r.NextDouble() * 0.6)), null, new(r.Next(w0), 60 + r.Next(560)), z, z); }
                if (kind.Id == "gems")
                {
                    Point[] g = [new(-150, -40), new(-86, -120), new(86, -120), new(150, -40), new(0, 150)];
                    Geometry Part(params (double X, double Y)[] p) => Geometry.Parse("M " + string.Join(" L ", p.Select(q => $"{F(middle.X + q.X)},{F(middle.Y + q.Y)}")) + " Z");
                    d.DrawGeometry(new SolidColorBrush(Mix(two, Colors.White, 0.15)), null, Part([.. g.Select(p => (p.X, p.Y))]));
                    d.DrawGeometry(new SolidColorBrush(Faint(Colors.White, 0.55)), null, Part((-60, -40), (0, -120), (60, -40)));
                    d.DrawGeometry(new SolidColorBrush(Faint(one, 0.45)), null, Part((-150, -40), (-60, -40), (0, 150)));
                    d.DrawGeometry(new SolidColorBrush(Faint(Colors.White, 0.28)), null, Part((-60, -40), (60, -40), (0, 150)));
                    d.DrawGeometry(new SolidColorBrush(Faint(one, 0.65)), null, Part((60, -40), (150, -40), (0, 150)));
                    break;
                }
                d.DrawEllipse(new LinearGradientBrush(two, Mix(one, two, 0.2), 60), null, middle, 128, 128);
                d.PushClip(new EllipseGeometry(middle, 128, 128));
                for (var i = 0; i < 6; i++) d.DrawEllipse(new SolidColorBrush(Faint(i % 2 == 0 ? one : Colors.White, 0.22)), null, new(middle.X - 20, middle.Y - 110 + i * 44), 190, 11 + i * 2);
                d.Pop();
                d.PushTransform(new RotateTransform(-18, middle.X, middle.Y));
                d.DrawGeometry(null, new Pen(new SolidColorBrush(Faint(Mix(two, Colors.White, 0.5), 0.95)), 13), Geometry.Parse($"M {F(middle.X - 122)},{F(middle.Y - 20)} C {F(middle.X - 330)},{F(middle.Y + 60)} {F(middle.X + 330)},{F(middle.Y + 60)} {F(middle.X + 122)},{F(middle.Y - 20)}"));
                d.Pop();
                break;
            case 6: // A controller of big pixels, and small ones that fly.
                for (var i = 0; i < 110; i++) { double size = 8 + r.Next(3) * 8; d.DrawRectangle(new SolidColorBrush(Faint(i % 3 == 0 ? Colors.White : i % 3 == 1 ? two : one, 0.20 + r.NextDouble() * 0.45)), null, new Rect(r.Next(w0 / 16) * 16, 60 + r.Next(33) * 16, size, size)); }
                string[] pad = ["..#########..", ".###########.", "##.#####o#o##", "#...###o#o###", "##.##########", "####.....####", "###.......###", ".#.........#."];
                for (var pass = 0; pass < 2; pass++) for (var y = 0; y < pad.Length; y++) for (var x = 0; x < pad[y].Length; x++)
                {
                    if (pad[y][x] == '.' && (y > 4 || x is 0 or 12 || y < 2)) continue;
                    var at = new Rect(middle.X - 13 * 14 + x * 28 + (pass == 0 ? 9 : 0), middle.Y - 118 + y * 28 + (pass == 0 ? 11 : 0), 28.6, 28.6);
                    d.DrawRectangle(new SolidColorBrush(pass == 0 ? Faint(Times(one, 0.25), 1) : pad[y][x] switch { '#' => y < 1 ? Mix(two, Colors.White, 0.55) : two, 'o' => Mix(one, Colors.White, 0.75), _ => Times(one, 0.45) }), null, at);
                }
                break;
            case 7: // Nothing yet: a place for one's own, with a plus in it.
                for (var i = 0; i < 20; i++) d.DrawGeometry(new SolidColorBrush(Faint(Colors.White, i % 2 == 0 ? 0.14 : 0.02)), null, Wedge(middle, 700, i * 18, 9));
                d.DrawRoundedRectangle(new SolidColorBrush(Faint(Times(one, 0.35), 0.85)), new Pen(new SolidColorBrush(Faint(Colors.White, 0.95)), 7) { DashStyle = new([3.2, 2.4], 0), DashCap = PenLineCap.Round }, new Rect(middle.X - 128, middle.Y - 172, 256, 344), 34, 34);
                foreach (var (w, h) in new[] { (150.0, 34.0), (34, 150) }) d.DrawRoundedRectangle(Brushes.White, null, new Rect(middle.X - w / 2, middle.Y - h / 2, w, h), 17, 17);
                foreach (var (x, y, z) in new[] { (-158.0, -206.0, 40.0), (166, 150, 30), (150, -224, 22), (-172, 196, 24) }) d.DrawGeometry(new SolidColorBrush(Mix(two, Colors.White, 0.6)), null, Sparkle(new(middle.X + x, middle.Y + y), z));
                break;
            default: // A sun behind waves.
                d.DrawEllipse(new LinearGradientBrush(Mix(two, Colors.White, 0.25), Mix(two, one, 0.5), 90), null, middle, 156, 156);
                for (var i = 0; i < 5; i++) d.DrawRectangle(new SolidColorBrush(Faint(Times(one, 0.6), 0.9)), null, new Rect(0, middle.Y + 18 + i * 28, w0, 4 + i * 3.4));
                for (var k = 0; k < 4; k++)
                {
                    var y = middle.Y + 130 + k * 34;
                    var line = $"M -20,{F(y)}" + string.Concat(Enumerable.Range(0, 5).Select(i => $" q {F(32.5)},{F((i + k) % 2 == 0 ? -34 : 34)} {F(65)},0 t 65,0")) + $" L {w0 + 200},{H} L -20,{H} Z";
                    d.DrawGeometry(new SolidColorBrush(Faint(Mix(Times(one, 0.75), two, k * 0.12), 0.92)), null, Geometry.Parse(line));
                }
                break;
        }
    }

    /// <summary>The front of a ticket, with a stub at its right. It is wide, so it is drawn on its side, see fair.hlsl.</summary>
    public static Task<byte[]?> Ticket(PackKind kind, IReadOnlyList<FairMark> marks, CancellationToken ct) => Paint(d =>
    {
        const double wide = H, high = W, stub = wide * 0.7778;
        Color one = Look.Rgb(kind.One), two = Look.Rgb(kind.Two), gold = Color.FromRgb(0xF2, 0xC1, 0x5A), paper = Color.FromRgb(0xFB, 0xEE, 0xD2), ink = Times(Mix(one, Colors.Black, 0.55), 0.9);
        d.PushTransform(new MatrixTransform(0, 1, 1, 0, 0, 0));
        d.DrawRectangle(new SolidColorBrush(paper), null, new Rect(0, 0, wide, high));
        // The picture.
        var body = new Rect(34, 34, stub - 52, high - 68);
        d.PushClip(new RectangleGeometry(body, 16, 16));
        d.DrawRectangle(new LinearGradientBrush(Mix(one, two, 0.25), Times(one, 0.5), 78), null, body);
        const double by = 0.84;
        double room = body.Width / by;
        Point middle = new(room / 2, 318);
        d.PushTransform(new MatrixTransform(by, 0, 0, by, body.X, body.Y + 168 - 318 * by));
        Motif(d, kind, one, two, middle, new Random(kind.Id.Sum(c => c) * 31), (int)room);
        d.Pop();
        d.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Faint(Times(one, 0.20), 0.97), 90), null, new Rect(body.X, 220, body.Width, body.Bottom - 220));
        var size = 88.0;
        FormattedText name;
        var words = kind.Name.ToUpper(CultureInfo.CurrentUICulture);
        do name = Text(words, Heavy, size -= 4, Brushes.White, body.Width - 40, 2); while (size > 34 && (name.Height > 116 || words.Split(' ').Any(w => Text(w, Heavy, size, Brushes.White, 0).WidthIncludingTrailingWhitespace > body.Width - 44)));
        d.DrawText(Text(words, Heavy, size, new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)), body.Width - 40, 2), new(body.X + 23, body.Bottom - 16 - name.Height + 4));
        d.DrawText(name, new(body.X + 20, body.Bottom - 16 - name.Height));
        d.Pop();
        // Where its prizes come from.
        for (var i = 0; i < marks.Count; i++) marks[^(i + 1)].Draw(d, body.Right - 24 - i * 74, body.Y + 22, 88);
        var line = new Pen(new SolidColorBrush(gold), 7);
        d.DrawRoundedRectangle(null, line, body, 16, 16);
        // Where it is torn, and the stub with its number.
        d.DrawLine(new Pen(new SolidColorBrush(Faint(ink, 0.55)), 5) { DashStyle = new([1.6, 1.8], 0), DashCap = PenLineCap.Round }, new(stub, 44), new(stub, high - 44));
        var side = new Rect(stub + 18, 34, wide - stub - 52, high - 68);
        d.DrawRoundedRectangle(new SolidColorBrush(Faint(Mix(two, paper, 0.55), 1)), line, side, 16, 16);
        d.PushTransform(new RotateTransform(-90, side.X + side.Width / 2, side.Y + side.Height / 2));
        var own = kind.Id == PackKind.Make.Id;
        var big = Text(own ? "YOUR WISH" : "WIN IT", Heavy, own ? 52 : 68, new SolidColorBrush(ink), 380);
        d.DrawText(big, new(side.X + side.Width / 2 - 190, side.Y + side.Height / 2 - big.Height / 2 - 10));
        var number = Text(own ? "Say it or type it" : $"No. {kind.Id.Aggregate(7u, (h, c) => h * 31 + c) % 900000 + 100000}", Half, 23, new SolidColorBrush(Faint(ink, 0.8)), 380);
        d.DrawText(number, new(side.X + side.Width / 2 - 190, side.Y + side.Height / 2 + big.Height / 2 - 20));
        d.Pop();
        d.Pop();
    }, ct);

    /// <summary>The poster of a title, with where it is.</summary>
    /// <param name="middle">For what shows only the middle of it.</param>
    public static async Task<byte[]?> Poster(BitmapSource p, FairMark? mark, bool middle, CancellationToken ct)
    {
        var plain = Poster(p);
        return mark is null ? plain : await Marked(plain, mark, middle, ct);
    }
    public static Task<byte[]?> Marked(byte[] pixels, FairMark mark, bool middle, CancellationToken ct) => Paint(d =>
    {
        d.DrawImage(BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, pixels, W * 4), new Rect(0, 0, W, H));
        Put(d, mark, middle);
    }, ct);
    private static void Put(DrawingContext d, FairMark mark, bool middle) { if (middle) mark.Draw(d, W / 2.0, 118, 104, true); else mark.Draw(d, W - 34, 34, 92); }

    /// <summary>The front of a case in a crane machine, with where it is from.</summary>
    public static async Task<byte[]?> Stamped(byte[] picture, FairMark mark, CancellationToken ct) => await Hand.Value.InvokeAsync(() =>
    {
        var p = BitmapFrame.Create(new System.IO.MemoryStream(picture), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var by = Math.Min(1, 640.0 / p.PixelWidth);
        int w = Math.Max(1, (int)(p.PixelWidth * by)), h = Math.Max(1, (int)(p.PixelHeight * by));
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawImage(p, new Rect(0, 0, w, h));
            var size = Math.Min(w, h) * 0.22;
            mark.Draw(d, w - size * 0.3, size * 0.3, size);
        }
        var t = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        t.Render(v);
        return Jpeg(t);
    }, DispatcherPriority.Normal, ct);

    private static Geometry Sparkle(Point at, double r) => Geometry.Parse($"M {F(at.X)},{F(at.Y - r)} Q {F(at.X)},{F(at.Y)} {F(at.X + r)},{F(at.Y)} Q {F(at.X)},{F(at.Y)} {F(at.X)},{F(at.Y + r)} Q {F(at.X)},{F(at.Y)} {F(at.X - r)},{F(at.Y)} Q {F(at.X)},{F(at.Y)} {F(at.X)},{F(at.Y - r)} Z");
    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static Geometry Wedge(Point at, double far, double turn, double half)
    {
        var (a, b) = ((turn - half) * Math.PI / 180, (turn + half) * Math.PI / 180);
        return Geometry.Parse($"M {F(at.X)},{F(at.Y)} L {F(at.X + far * Math.Sin(a))},{F(at.Y + far * Math.Cos(a))} L {F(at.X + far * Math.Sin(b))},{F(at.Y + far * Math.Cos(b))} Z");
    }
}
