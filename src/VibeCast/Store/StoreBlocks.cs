using System.Runtime.CompilerServices;

namespace VibeCast;

/// <summary>Packs pictures into a sixth of the memory of the graphics card (BC1), with all their smaller sizes. Pixels are blue, green, red and one more.</summary>
internal static class StoreBlocks
{
    /// <param name="levels">How many sizes, each half as large as the one before.</param>
    public static byte[][] Pack(byte[] pixels, int width, int height, int levels)
    {
        var all = new byte[levels][];
        for (var i = 0; i < levels; i++)
        {
            all[i] = Pack(pixels, width, height);
            if (i < levels - 1) (pixels, width, height) = (Half(pixels, width, height), Math.Max(1, width / 2), Math.Max(1, height / 2));
        }
        return all;
    }

    public static byte[] Half(byte[] from, int width, int height)
    {
        var (w, h) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
        var to = new byte[w * h * 4];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) for (var c = 0; c < 4; c++)
        {
            var (x1, y1) = (Math.Min(x * 2 + 1, width - 1), Math.Min(y * 2 + 1, height - 1));
            to[(y * w + x) * 4 + c] = (byte)((from[(y * 2 * width + x * 2) * 4 + c] + from[(y * 2 * width + x1) * 4 + c] + from[(y1 * width + x * 2) * 4 + c] + from[(y1 * width + x1) * 4 + c] + 2) / 4);
        }
        return to;
    }

    private static byte[] Pack(byte[] p, int width, int height)
    {
        var (bw, bh) = ((width + 3) / 4, (height + 3) / 4);
        var to = new byte[bw * bh * 8];
        Span<int> r = stackalloc int[16], g = stackalloc int[16], b = stackalloc int[16];
        for (var by = 0; by < bh; by++) for (var bx = 0; bx < bw; bx++)
        {
            var (mr, mg, mb) = (0, 0, 0);
            for (var i = 0; i < 16; i++)
            {
                var k = (Math.Min(by * 4 + i / 4, height - 1) * width + Math.Min(bx * 4 + i % 4, width - 1)) * 4;
                (b[i], g[i], r[i]) = (p[k], p[k + 1], p[k + 2]);
                mr += r[i]; mg += g[i]; mb += b[i];
            }
            (mr, mg, mb) = (mr / 16, mg / 16, mb / 16);
            // The line through the colours along which they differ most.
            float rr = 0, gg = 0, bb = 0, rg = 0, rb = 0, gb = 0;
            for (var i = 0; i < 16; i++) { float x = r[i] - mr, y = g[i] - mg, z = b[i] - mb; rr += x * x; gg += y * y; bb += z * z; rg += x * y; rb += x * z; gb += y * z; }
            float vr = rr + rg + rb + 0.01f, vg = rg + gg + gb + 0.01f, vb = rb + gb + bb + 0.01f;
            if (rr + gg + bb > 0) for (var i = 0; i < 4; i++)
            {
                var (x, y, z) = (vr * rr + vg * rg + vb * rb, vr * rg + vg * gg + vb * gb, vr * rb + vg * gb + vb * bb);
                var most = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
                if (most < 1e-6f) break;
                (vr, vg, vb) = (x / most, y / most, z / most);
            }
            var (low, high, a, c) = (float.MaxValue, float.MinValue, 0, 0);
            for (var i = 0; i < 16; i++) { var d = r[i] * vr + g[i] * vg + b[i] * vb; if (d < low) (low, a) = (d, i); if (d > high) (high, c) = (d, i); }
            // A little inwards, as the two colours between the ends are used more.
            static int In(int from, int to) => from + (to - from) / 20;
            var c0 = To565(In(r[c], r[a]), In(g[c], g[a]), In(b[c], b[a]));
            var c1 = To565(In(r[a], r[c]), In(g[a], g[c]), In(b[a], b[c]));
            if (c0 < c1) (c0, c1) = (c1, c0);
            uint bits = 0;
            if (c0 != c1)
            {
                var (r0, g0, b0) = From565(c0);
                var (r1, g1, b1) = From565(c1);
                float dr = r0 - r1, dg = g0 - g1, db = b0 - b1, along = 3 / (dr * dr + dg * dg + db * db);
                for (var i = 0; i < 16; i++)
                {
                    var step = (int)Math.Clamp(((r[i] - r1) * dr + (g[i] - g1) * dg + (b[i] - b1) * db) * along + 0.5f, 0, 3); // 3 is the first colour.
                    bits |= (step switch { 3 => 0u, 2 => 2u, 1 => 3u, _ => 1u }) << (i * 2);
                }
            }
            var o = (by * bw + bx) * 8;
            Unsafe.WriteUnaligned(ref to[o], c0);
            Unsafe.WriteUnaligned(ref to[o + 2], c1);
            Unsafe.WriteUnaligned(ref to[o + 4], bits);
        }
        return to;
    }

    private static ushort To565(int r, int g, int b) => (ushort)((r * 31 + 127) / 255 << 11 | (g * 63 + 127) / 255 << 5 | (b * 31 + 127) / 255);
    private static (int R, int G, int B) From565(ushort c) => ((c >> 11) * 255 / 31, (c >> 5 & 63) * 255 / 63, (c & 31) * 255 / 31);
}
