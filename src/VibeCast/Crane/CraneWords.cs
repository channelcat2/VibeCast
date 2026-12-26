using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What is painted for the machines: their signs, the boxes of prizes that have no picture, and portraits of the toys.</summary>
internal static class CraneWords
{
    private static readonly FontFamily Fat = new("Segoe UI Black, Segoe UI"), Plain = new("Segoe UI Variable Display, Segoe UI");
    internal static Color Rgb(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
    internal static SolidColorBrush B(Color c, double seen = 1) { var b = new SolidColorBrush(c) { Opacity = seen }; b.Freeze(); return b; }

    internal static FormattedText Text(string text, double size, Color colour, bool fat = false, double wide = 0, int lines = 1, bool bold = false, TextAlignment side = TextAlignment.Left)
    {
        var t = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(fat ? Fat : Plain, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, B(colour), 1) { MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis };
        if (wide > 0) { t.MaxTextWidth = wide; t.TextAlignment = side; }
        return t;
    }

    /// <summary>The sign of a machine: its name in fat letters with a glow around them.</summary>
    public static Task<StorePainting> Sign(CraneLook look) => Painted.Paint(CranePainter.SignWide, CranePainter.SignHigh, d =>
    {
        const double w = CranePainter.SignWide, h = CranePainter.SignHigh;
        var (a, b, body) = (Rgb(look.A), Rgb(look.B), Rgb(look.Body));
        d.DrawRectangle(new LinearGradientBrush(Dim(body, 0.55), Dim(b, 0.45), 20), null, new(0, 0, w, h));
        // Rays from the middle.
        for (var i = 0; i < 28; i++)
        {
            var (s0, c0) = Math.SinCos(i * Math.Tau / 28);
            var (s1, c1) = Math.SinCos((i + 0.5) * Math.Tau / 28);
            var g = new StreamGeometry();
            using (var o = g.Open()) { o.BeginFigure(new(w / 2, h / 2), true, true); o.LineTo(new(w / 2 + c0 * w, h / 2 + s0 * w), false, false); o.LineTo(new(w / 2 + c1 * w, h / 2 + s1 * w), false, false); }
            d.DrawGeometry(B(a, 0.20), null, g);
        }
        var size = 150.0;
        var t = Text(look.Name.ToUpperInvariant(), size, Colors.White, true);
        while (t.WidthIncludingTrailingWhitespace > w * 0.88) t = Text(look.Name.ToUpperInvariant(), size -= 6, Colors.White, true);
        var shape = t.BuildGeometry(new((w - t.WidthIncludingTrailingWhitespace) / 2, (h - t.Height) / 2 - 6));
        d.PushTransform(new TranslateTransform(7, 9)); d.DrawGeometry(B(Dim(body, 0.25)), new Pen(B(Dim(body, 0.25)), 22) { LineJoin = PenLineJoin.Round }, shape); d.Pop();
        d.DrawGeometry(null, new Pen(B(a), 20) { LineJoin = PenLineJoin.Round }, shape);
        d.DrawGeometry(new LinearGradientBrush(Colors.White, Color.FromRgb(0xFF, 0xF1, 0xC4), 90), null, shape);
    });
    internal static Color Dim(Color c, double k) => Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));

    /// <summary>The front of a box for a prize without a picture: the toy that is in it, or only its title.</summary>
    public static Task<StorePainting> Cover(CranePrize prize, BitmapSource? toy) => Painted.Paint(CranePainter.CoverWide, CranePainter.CoverHigh, d =>
    {
        const double w = CranePainter.CoverWide, h = CranePainter.CoverHigh;
        var c = Rgb(CraneGame.ColourOf(prize.Rarity));
        var deep = Dim(c, 0.30);
        d.DrawRectangle(new LinearGradientBrush(c, deep, 90), null, new(0, 0, w, h));
        for (var i = 0; i < 9; i++) d.DrawEllipse(B(Colors.White, 0.06), null, new(w / 2, h * 0.42), 60 + i * 46, 60 + i * 46);
        if (toy is not null) d.DrawImage(toy, new(6, h * 0.42 - w / 2 + 6, w - 12, w - 12));
        d.DrawRectangle(B(deep, 0.92), null, new(0, h * (toy is null ? 0.18 : 0.77), w, h * (toy is null ? 0.60 : 0.23)));
        var t = Text(prize.Title, toy is null ? 78 : 50, Colors.White, true, w - 48, toy is null ? 5 : 2, side: TextAlignment.Center);
        t.LineHeight = (toy is null ? 78 : 50) * 1.12;
        d.DrawText(t, new(24, toy is null ? h * 0.48 - t.Height / 2 : h * 0.885 - t.Height / 2));
        d.DrawRectangle(null, new Pen(B(Colors.White, 0.85), 10), new(5, 5, w - 10, h - 10));
    });

    // ---- Cases ----

    /// <summary>The back of the case of a prize, and beside it its spine, as <see cref="CranePainter.Wrap"/> takes them.</summary>
    /// <param name="tone">The colour that goes with its picture, see <see cref="StorePictures.ToneOf"/>.</param>
    public static async Task<StorePainting> Wrap(CranePrize prize, CraneCase box, Vector3 tone, byte[]? front = null)
    {
        var (c, title) = (StoreWords.Shown(tone), CraneCase.TitleOf(prize));
        var film = box.Print != CraneCase.Card;
        var back = film ? await StoreWords.Back(title, box.Format, c, prize.Detail is { Length: > 0 } d ? new PlexItem { Tagline = d } : null, front is null ? null : Still(front)) : await Painted.Paint(StoreWords.HeldWide, StoreWords.HeldHigh, p => Behind(p, prize, c));
        var side = film ? await StoreWords.Side(title, box.Format, c) : await Painted.Paint(StoreWords.SpineWide, StoreWords.HeldHigh, p => Name(p, prize, c, StoreWords.HeldHigh * box.Size.Z / box.Size.Y));
        return await Painted.Paint(CranePainter.WrapWide, CranePainter.WrapHigh, p =>
        {
            static BitmapSource Of(StorePainting s) { var b = BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgr32, null, s.Pixels, s.Width * 4); b.Freeze(); return b; }
            p.DrawImage(Of(back), new(0, 0, CranePainter.WrapBack, CranePainter.WrapHigh));
            p.DrawImage(Of(side), new(CranePainter.WrapBack, 0, CranePainter.WrapWide - CranePainter.WrapBack, CranePainter.WrapHigh));
        });
    }

    /// <summary>For the picture on the back: the part of a poster where people mostly are, without the title.</summary>
    private static BitmapSource Still(byte[] front)
    {
        const int w = CranePainter.CoverWide, from = CranePainter.CoverHigh / 7, high = CranePainter.CoverHigh * 3 / 7;
        var b = BitmapSource.Create(w, high, 96, 96, PixelFormats.Bgr32, null, front.AsSpan(from * w * 4, high * w * 4).ToArray(), w * 4);
        b.Freeze();
        return b;
    }

    private static void Behind(DrawingContext d, CranePrize prize, Color c)
    {
        const double w = StoreWords.HeldWide, h = StoreWords.HeldHigh, edge = 64;
        d.DrawRectangle(new LinearGradientBrush(c, Dim(c, 0.55), 90), null, new(0, 0, w, h));
        var y = edge;
        void Write(FormattedText t, double gap) { d.DrawText(t, new(edge, y)); y += t.Height + gap; }
        Write(Text(prize.Title, 64, Colors.White, true, w - 2 * edge, 3), 14);
        if (prize.Detail is { Length: > 0 } line) Write(Text(line, 32, Rgb(0xFFD87A), wide: w - 2 * edge, lines: 2, bold: true), 34);
        if (prize.Story is { Length: > 0 } story) Write(Text(story, 32, Rgb(0xF2EEE6), wide: w - 2 * edge, lines: (int)Math.Max(2, (h - 190 - y) / 44)), 0);
        d.DrawRectangle(B(Rgb(0xF2EEE6)), null, new(0, h - 130, w, 130));
        if (prize.Year is { } year) d.DrawText(Text(year.ToString(CultureInfo.InvariantCulture), 44, Rgb(0x1A1720), true), new(edge, h - 96));
        var code = new Random(prize.Id.Aggregate(7, (n, ch) => unchecked(n * 31 + ch)));
        for (var x = w - edge - 200; x < w - edge;) { double thick = code.Next(1, 4) * 2; d.DrawRectangle(B(Rgb(0x1A1720)), null, new(x, h - 108, thick, 84)); x += thick + code.Next(1, 4) * 2; }
    }

    private static void Name(DrawingContext d, CranePrize prize, Color c, double wide)
    {
        d.PushTransform(new ScaleTransform(StoreWords.SpineWide / wide, 1));
        d.DrawRectangle(B(c), null, new(0, 0, wide, StoreWords.HeldHigh));
        d.PushTransform(new RotateTransform(90));
        var t = Text(prize.Title, wide * 0.50, Colors.White, true, StoreWords.HeldHigh - 160);
        d.DrawText(t, new(80, -wide / 2 - t.Height / 2));
        d.Pop();
        d.Pop();
    }

    // ---- Portraits ----

    private static readonly Lazy<Task<IReadOnlyDictionary<string, BitmapSource>>> _portraits = new(() => Task.Run(Portraits_));
    /// <summary>All toys, each alone and with nothing behind it.</summary>
    public static Task<IReadOnlyDictionary<string, BitmapSource>> Portraits => _portraits.Value;

    private static IReadOnlyDictionary<string, BitmapSource> Portraits_()
    {
        const int size = 512;
        using var p = new CranePainter(0, size, size);
        p.Fit(1.5f);
        var all = new Dictionary<string, BitmapSource>();
        foreach (var (i, toy) in ToyModel.All.Index())
        {
            var (low, high) = (toy.Blobs.Min(b => Math.Min(b.A.Y - b.Ra, b.B.Y - b.Rb)), toy.Blobs.Max(b => Math.Max(b.A.Y + b.Ra, b.B.Y + b.Rb)));
            var (middle, lens) = (new Vector3(0, (low + high) / 2, 0), Math.Max(0.185f, (high - low) * 0.165f));
            // Once before black and once before white: the difference is what one sees through.
            var shots = new[] { 0f, 1f }.Select(back =>
            {
                var eye = new Vector3(0.9f, 0.55f, 3.1f);
                var (right, up, ahead) = Axes(eye, middle);
                var frame = new CraneFrameValues
                {
                    ViewProj = View(eye, middle, lens, 1), Eye = new(eye, 0), Inside = new(3, 3, 3, 0), GlowA = new(CraneShape.Lin(0xFF6FB5), 1.0f), GlowB = new(CraneShape.Lin(0x62B9FF), 0), Shade = new(1, 1, 1, 1),
                    Place = new(0, 0, 0, 1), RayX = new(right * lens, 0), RayY = new(up * lens, 0), RayZ = new(ahead, 0),
                };
                var shapes = new CraneShapes();
                shapes.Toys[i].Add(CraneShape.Of(Vector3.Zero, Quaternion.Identity, new(1, 0, 0), 0, Vector3.One, 0) with { More = new(-1, 0, -1, 0) });
                p.Begin(frame, new Vector3(back * 40));
                p.Machine(frame, new(), shapes, 18);
                p.End([], 1, true);
                return p.Photo().Pixels;
            }).ToArray();
            var (black, white) = (shots[0], shots[1]);
            var to = new byte[black.Length];
            for (var n = 0; n < to.Length; n += 4)
            {
                var a = 255 - Math.Clamp(white[n + 1] - black[n + 1], 0, 255);
                for (var k = 0; k < 3; k++) to[n + k] = (byte)Math.Min((int)black[n + k], a);
                to[n + 3] = (byte)a;
            }
            var b = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, to, size * 4);
            b.Freeze();
            all[toy.Id] = b;
        }
        return all;
    }

    internal static (Vector3 Right, Vector3 Up, Vector3 Ahead) Axes(Vector3 eye, Vector3 to)
    {
        var ahead = Vector3.Normalize(to - eye);
        var right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY));
        return (right, Vector3.Cross(right, ahead), ahead);
    }
    /// <param name="lens">Half of what is seen at a distance of 1.</param>
    internal static Matrix4x4 View(Vector3 eye, Vector3 to, float lens, float aspect) =>
        Matrix4x4.CreateLookAt(eye, to, Vector3.UnitY) * new Matrix4x4(1 / (lens * aspect), 0, 0, 0, 0, 1 / lens, 0, 0, 0, 0, 0, -1, 0, 0, 0.05f, 0);
}
