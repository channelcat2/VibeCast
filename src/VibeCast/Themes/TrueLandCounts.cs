using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>What of it only counts, and needs neither Windows nor the network.</summary>
internal sealed partial class TrueLand
{
    /// <summary>The same as in planes.hlsl.</summary>
    private const double Middle = 4, Reach = 92;
    private static readonly double Deep = Math.Log(1 + Reach / Middle);
    internal static float HighUpOf(float unit) => 0.34f * MathF.Pow(6.1733f / unit, 0.8f);
    internal static float SnowOf(double latitude) => (float)(5200 - 75 * Math.Max(0, Math.Abs(latitude) - 20));

    // ---- Where things lie ----

    internal static double At(double p) => Math.Sign(p) * Math.Log(1 + Math.Abs(p) / Middle) / Deep * 0.5 + 0.5;
    internal static double From(double uv) { var q = uv * 2 - 1; return Math.Sign(q) * (Math.Exp(Math.Abs(q) * Deep) - 1) * Middle; }
    private const double World = 20037508.342789244;
    internal static double MapX(double longitude) => longitude / 180 * World;
    internal static double MapY(double latitude) => Math.Log(Math.Tan(Math.PI / 4 + Math.Clamp(latitude, -85, 85) * Math.PI / 360)) / Math.PI * World;

    // ---- What the pictures become ----

    /// <summary>Whether it is water, from its colour and from how it lies.</summary>
    internal static bool IsWater(float r, float g, float b, double metres, double steep)
    {
        var bright = (r + 2 * g + b) / 4;
        if (metres < -30) return bright < 125 && r < b * 1.05f + 3 && g < b * 1.35f + 6; // The sea, also where it is brown with sand. Some land is lower than that, but bright.
        if (metres <= 0.5) return bright < 140 && b > g * 0.93f && b > r * 1.10f + 2; // Here it may be a polder as well, and those are green.
        if (steep > 0.05) return false; // Shadows on mountains are as blue.
        return b > g * 1.02f && b > r * 1.30f + 4 && bright < 95 || b > r * 1.7f && b > g * 1.05f || bright < 16 && b >= g && steep < 0.015;
    }

    /// <summary>Four by four spots as one block of BC1. Those that are water have no colour.</summary>
    internal static void Block(byte[] all, int w, int x0, int y0, Span<byte> to)
    {
        Span<float> r = stackalloc float[16], g = stackalloc float[16], b = stackalloc float[16];
        int land = 0, count = 0;
        float mr = 0, mg = 0, mb = 0;
        for (var i = 0; i < 16; i++)
        {
            var o = ((y0 + i / 4) * w + x0 + i % 4) * 4;
            if (all[o + 3] < 128) continue;
            land |= 1 << i; count++;
            mr += r[i] = all[o + 2]; mg += g[i] = all[o + 1]; mb += b[i] = all[o];
        }
        if (count == 0) { to[..4].Clear(); to[4..].Fill(255); return; }
        mr /= count; mg /= count; mb /= count;
        // Along which line its colours lie.
        float rr = 0, gg = 0, bb = 0, rg = 0, rb = 0, gb = 0;
        for (var i = 0; i < 16; i++) if ((land >> i & 1) != 0) { var (p, q, s) = (r[i] - mr, g[i] - mg, b[i] - mb); rr += p * p; gg += q * q; bb += s * s; rg += p * q; rb += p * s; gb += q * s; }
        float ax = 0.5f, ay = 0.6f, az = 0.5f;
        for (var k = 0; k < 4; k++)
        {
            var (nx, ny, nz) = (rr * ax + rg * ay + rb * az, rg * ax + gg * ay + gb * az, rb * ax + gb * ay + bb * az);
            var n = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            if (n < 1e-3f) break;
            (ax, ay, az) = (nx / n, ny / n, nz / n);
        }
        float least = 0, most = 0;
        for (var i = 0; i < 16; i++) if ((land >> i & 1) != 0) { var d = (r[i] - mr) * ax + (g[i] - mg) * ay + (b[i] - mb) * az; least = Math.Min(least, d); most = Math.Max(most, d); }
        var inset = (most - least) / 24; least += inset; most -= inset;
        static ushort Packed(float r, float g, float b) => (ushort)((int)Math.Clamp(r * 31 / 255 + 0.5f, 0, 31) << 11 | (int)Math.Clamp(g * 63 / 255 + 0.5f, 0, 63) << 5 | (int)Math.Clamp(b * 31 / 255 + 0.5f, 0, 31));
        var one = Packed(mr + ax * most, mg + ay * most, mb + az * most);
        var two = Packed(mr + ax * least, mg + ay * least, mb + az * least);
        // Four colours when the first number is larger, and otherwise three and nothing.
        var solid = count == 16;
        if (solid ? one < two : one > two) (one, two) = (two, one);
        static (float R, float G, float B) Wide(ushort c) => ((c >> 11) * 255f / 31, (c >> 5 & 63) * 255f / 63, (c & 31) * 255f / 31);
        var (c0, c1) = (Wide(one), Wide(two));
        Span<(float R, float G, float B)> four = [c0, c1, default, default];
        var three = one <= two;
        four[2] = three ? ((c0.R + c1.R) / 2, (c0.G + c1.G) / 2, (c0.B + c1.B) / 2) : ((2 * c0.R + c1.R) / 3, (2 * c0.G + c1.G) / 3, (2 * c0.B + c1.B) / 3);
        four[3] = ((c0.R + 2 * c1.R) / 3, (c0.G + 2 * c1.G) / 3, (c0.B + 2 * c1.B) / 3);
        uint which = 0;
        for (var i = 0; i < 16; i++)
        {
            uint best = 3;
            if ((land >> i & 1) != 0)
            {
                var gap = float.MaxValue;
                for (var k = 0; k < (three ? 3 : 4); k++) { var (p, q, s) = (r[i] - four[k].R, g[i] - four[k].G, b[i] - four[k].B); var d = p * p + q * q + s * s; if (d < gap) (gap, best) = (d, (uint)k); }
            }
            which |= best << (i * 2);
        }
        MemoryMarshal.Write(to, one); MemoryMarshal.Write(to[2..], two); MemoryMarshal.Write(to[4..], which);
    }
}
