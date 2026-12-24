using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>A poster ready for the graphics card, with its smaller versions. Small ones are packed (BC1), four bits for each point.</summary>
internal sealed class PosterPixels
{
    public required int Title { get; init; }
    public required bool Large { get; init; }
    public required byte[][] Levels { get; init; }
    /// <summary>The bytes of a line of each version, for packed ones of a line of blocks.</summary>
    public required int[] Lines { get; init; }

    /// <summary>Takes a while, so not on the thread of a page.</summary>
    public static PosterPixels From(BitmapSource picture, int title, bool large)
    {
        var (w, h) = large ? (SpacePainter.LargeWide, SpacePainter.LargeHigh) : (SpacePainter.SmallWide, SpacePainter.SmallHigh);
        // Fills the card: what is too much of a picture with another shape is cut off on both sides.
        var k = Math.Max(w / (double)picture.PixelWidth, h / (double)picture.PixelHeight);
        BitmapSource scaled = Math.Abs(k - 1) < 1e-6 ? picture : new TransformedBitmap(picture, new ScaleTransform(k, k));
        if (scaled.Format != PixelFormats.Bgr32) scaled = new FormatConvertedBitmap(scaled, PixelFormats.Bgr32, null, 0);
        var (pw, ph) = (Math.Min(w, scaled.PixelWidth), Math.Min(h, scaled.PixelHeight));
        var all = new byte[w * h * 4];
        scaled.CopyPixels(new Int32Rect((scaled.PixelWidth - pw) / 2, (scaled.PixelHeight - ph) / 2, pw, ph), all, w * 4, 0);
        // Rounding may leave a line at the edge without anything.
        for (var x = pw; x < w; x++) for (var y = 0; y < ph; y++) all.AsSpan((y * w + pw - 1) * 4, 4).CopyTo(all.AsSpan((y * w + x) * 4));
        for (var y = ph; y < h; y++) all.AsSpan((ph - 1) * w * 4, w * 4).CopyTo(all.AsSpan(y * w * 4));

        var count = large ? 3 : 5;
        var (levels, lines) = (new byte[count][], new int[count]);
        for (var m = 0; m < count; m++)
        {
            (levels[m], lines[m]) = large ? (all, w * 4) : (Pack(all, w, h), (w + 3) / 4 * 8);
            if (m == count - 1) break;
            all = Half(all, w, h);
            (w, h) = (Math.Max(1, w / 2), Math.Max(1, h / 2));
        }
        return new() { Title = title, Large = large, Levels = levels, Lines = lines };
    }

    internal static byte[] Half(byte[] a, int w, int h)
    {
        var (nw, nh) = (Math.Max(1, w / 2), Math.Max(1, h / 2));
        var b = new byte[nw * nh * 4];
        for (var y = 0; y < nh; y++)
            for (var x = 0; x < nw; x++)
            {
                var (p, q) = ((y * 2 * w + x * 2) * 4, (Math.Min(h - 1, y * 2 + 1) * w + x * 2) * 4);
                for (var c = 0; c < 3; c++) b[(y * nw + x) * 4 + c] = (byte)((a[p + c] + a[p + 4 + c] + a[q + c] + a[q + 4 + c] + 2) >> 2);
            }
        return b;
    }

    /// <summary>
    /// BC1: each four by four points become two colours and which mixture of them each point is. The two colours are the ends of the line along which the
    /// colours of the block lie, pulled in a little.
    /// </summary>
    internal static byte[] Pack(byte[] a, int w, int h)
    {
        var (bw, bh) = ((w + 3) / 4, (h + 3) / 4);
        var result = new byte[bw * bh * 8];
        Span<float> p = stackalloc float[48];
        for (var by = 0; by < bh; by++)
            for (var bx = 0; bx < bw; bx++)
            {
                float mr = 0, mg = 0, mb = 0;
                for (var i = 0; i < 16; i++)
                {
                    var at = (Math.Min(h - 1, by * 4 + i / 4) * w + Math.Min(w - 1, bx * 4 + i % 4)) * 4;
                    (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]) = (a[at + 2], a[at + 1], a[at]);
                    mr += a[at + 2]; mg += a[at + 1]; mb += a[at];
                }
                (mr, mg, mb) = (mr / 16, mg / 16, mb / 16);
                float rr = 0, rg = 0, rb = 0, gg = 0, gb = 0, bb = 0;
                for (var i = 0; i < 48; i += 3)
                {
                    var (r, g, b) = (p[i] - mr, p[i + 1] - mg, p[i + 2] - mb);
                    rr += r * r; rg += r * g; rb += r * b; gg += g * g; gb += g * b; bb += b * b;
                }
                var (vx, vy, vz) = (rr + rg + rb, rg + gg + gb, rb + gb + bb);
                if (vx * vx + vy * vy + vz * vz < 1e-3f) (vx, vy, vz) = (0.3f, 0.6f, 0.1f);
                for (var k = 0; k < 4; k++)
                {
                    var (x, y, z) = (rr * vx + rg * vy + rb * vz, rg * vx + gg * vy + gb * vz, rb * vx + gb * vy + bb * vz);
                    var most = MathF.Max(MathF.Abs(x), MathF.Max(MathF.Abs(y), MathF.Abs(z)));
                    if (most < 1e-3f) break;
                    (vx, vy, vz) = (x / most, y / most, z / most);
                }
                var n = 1 / MathF.Sqrt(vx * vx + vy * vy + vz * vz);
                (vx, vy, vz) = (vx * n, vy * n, vz * n);
                var (low, high) = (float.MaxValue, float.MinValue);
                for (var i = 0; i < 48; i += 3)
                {
                    var t = (p[i] - mr) * vx + (p[i + 1] - mg) * vy + (p[i + 2] - mb) * vz;
                    low = MathF.Min(low, t); high = MathF.Max(high, t);
                }
                var pull = (high - low) / 24;
                (low, high) = (low + pull, high - pull);
                var one = Five(mr + vx * high, mg + vy * high, mb + vz * high);
                var two = Five(mr + vx * low, mg + vy * low, mb + vz * low);
                uint which = 0;
                if (one != two)
                {
                    var swap = one < two;
                    if (swap) (one, two) = (two, one);
                    var by3 = 3 / MathF.Max(1e-3f, high - low);
                    for (var i = 0; i < 16; i++)
                    {
                        var t = (p[i * 3] - mr) * vx + (p[i * 3 + 1] - mg) * vy + (p[i * 3 + 2] - mb) * vz;
                        // How many thirds of the way from the high end to the low one.
                        var third = Math.Clamp((int)MathF.Round((high - t) * by3), 0, 3);
                        if (swap) third = 3 - third;
                        which |= (third switch { 0 => 0u, 1 => 2u, 2 => 3u, _ => 1u }) << (i * 2);
                    }
                }
                var o = result.AsSpan((by * bw + bx) * 8, 8);
                MemoryMarshal.Write(o, in one);
                MemoryMarshal.Write(o[2..], in two);
                MemoryMarshal.Write(o[4..], in which);
            }
        return result;
    }

    private static ushort Five(float r, float g, float b) =>
        (ushort)((int)Math.Clamp(r * 31 / 255 + 0.5f, 0, 31) << 11 | (int)Math.Clamp(g * 63 / 255 + 0.5f, 0, 63) << 5 | (int)Math.Clamp(b * 31 / 255 + 0.5f, 0, 31));
}
