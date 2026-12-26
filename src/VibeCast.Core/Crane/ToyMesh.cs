using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast.Core;

/// <param name="Colour">Red, green, blue as they are written, and how long the fur is there, from 0 for none to 255.</param>
[StructLayout(LayoutKind.Sequential)]
/// <param name="Bone">Of a toy: the piece it belongs to, the one it is sewn to there in the next 8 bits, and in the 8 after that how much it goes with that one, from 0 to 127 for half.</param>
public readonly record struct CraneVertex(Vector3 At, Vector3 Out, uint Colour, uint Bone = 0);

/// <summary>Triangles for the machines. Some meshes are only a pattern that the graphics card stretches, see PlaceThing in crane.hlsl.</summary>
public sealed class CraneMesh(CraneVertex[] points, int[] corners)
{
    public CraneVertex[] Points => points;
    public int[] Corners => corners;

    /// <summary>A block with round edges. A point is the corner it belongs to (-1 or 1 each) and its way out: half the size is added along the first, the rounding along the second.</summary>
    public static CraneMesh Block(int fine = 4)
    {
        var (points, corners) = (new List<CraneVertex>(), new List<int>());
        // Each side of a cube is cut so that its outer strips become the roundings.
        var n = fine * 2 + 1;
        for (var f = 0; f < 6; f++)
        {
            var s = f % 2 == 0 ? 1f : -1f;
            var from = points.Count;
            for (var i = 0; i <= n; i++)
                for (var j = 0; j <= n; j++)
                {
                    (float Corner, float Way) Of(int k) => k <= fine ? (-1, MathF.Tan((k / (float)fine - 1) * MathF.PI / 4)) : (1, MathF.Tan((k - fine - 1) / (float)fine * MathF.PI / 4));
                    var ((a, u), (b, v)) = (Of(i), Of(j));
                    Vector3 On(float x, float y, float z) => (f / 2) switch { 0 => new(x, y, z), 1 => new(z, x, y), _ => new(y, z, x) };
                    points.Add(new(On(s, a, b), Vector3.Normalize(On(s, u, v)), 0));
                }
            for (var i = 0; i < n; i++)
                for (var j = 0; j < n; j++)
                {
                    var p = from + i * (n + 1) + j;
                    corners.AddRange(s > 0 ? [p, p + n + 1, p + n + 2, p, p + n + 2, p + 1] : [p, p + n + 2, p + n + 1, p, p + 1, p + n + 2]);
                }
        }
        return new([.. points], [.. corners]);
    }

    /// <summary>A rod with round ends along Y. A point is the end it belongs to (-1 or 1 in Y) and its way out.</summary>
    public static CraneMesh Rod(int around = 24, int up = 7)
    {
        var (points, corners) = (new List<CraneVertex>(), new List<int>());
        for (var i = 0; i <= up * 2 + 1; i++)
        {
            var low = i <= up;
            var a = (low ? i - up : i - up - 1) / (float)up * MathF.PI / 2;
            for (var j = 0; j <= around; j++)
            {
                var (s, c) = MathF.SinCos(j * MathF.Tau / around);
                points.Add(new(new(0, low ? -1 : 1, 0), new(MathF.Cos(a) * s, MathF.Sin(a), MathF.Cos(a) * c), 0));
            }
        }
        for (var i = 0; i < up * 2 + 1; i++)
            for (var j = 0; j < around; j++)
            {
                var p = i * (around + 1) + j;
                corners.AddRange([p, p + 1, p + around + 2, p, p + around + 2, p + around + 1]);
            }
        return new([.. points], [.. corners]);
    }

    /// <summary>The plate of <see cref="TakoyakiGame"/>, true to size around its middle.</summary>
    public static CraneMesh Plate()
    {
        var (points, corners) = (new List<CraneVertex>(), new List<int>());
        const int around = 32, deep = 7;
        var sphere = 0.0275f;
        var lift = MathF.Sqrt(sphere * sphere - TakoyakiGame.Mouth * TakoyakiGame.Mouth);
        for (var h = 0; h < TakoyakiGame.Wide * TakoyakiGame.Deep; h++)
        {
            var c = TakoyakiGame.At(h) - TakoyakiGame.Plate;
            var from = points.Count;
            var most = MathF.Asin(TakoyakiGame.Mouth / sphere);
            for (var i = 0; i <= deep; i++)
                for (var j = 0; j <= around; j++)
                {
                    var (s, o) = MathF.SinCos(j * MathF.Tau / around);
                    var a = most * i / deep;
                    var @out = new Vector3(MathF.Sin(a) * s, -MathF.Cos(a), MathF.Sin(a) * o);
                    points.Add(new(c + new Vector3(0, lift, 0) + @out * sphere, -@out, (uint)h | 0x100u));
                }
            for (var i = 0; i < deep; i++) for (var j = 0; j < around; j++) { var p = from + i * (around + 1) + j; corners.AddRange([p, p + around + 1, p + around + 2, p, p + around + 2, p + 1]); }
            // The flat around it, from the rim out to the edge of its square.
            from = points.Count;
            var half = TakoyakiGame.Pitch / 2 + 0.0002f;
            for (var j = 0; j <= around; j++)
            {
                var (s, o) = MathF.SinCos(j * MathF.Tau / around);
                points.Add(new(c + new Vector3(s, 0, o) * TakoyakiGame.Mouth, Vector3.UnitY, (uint)h | 0x200u));
                points.Add(new(c + new Vector3(s, 0, o) * (half / Math.Max(Math.Abs(s), Math.Abs(o))), Vector3.UnitY, (uint)h));
            }
            for (var j = 0; j < around; j++) { var p = from + j * 2; corners.AddRange([p, p + 1, p + 3, p, p + 3, p + 2]); }
        }
        return new([.. points], [.. corners]);
    }

    // ---- Soft toys ----

    private static float Far(in Blob b, Vector3 p)
    {
        var ba = b.B - b.A;
        var l = ba.LengthSquared();
        var h = l < 1e-9f ? 0 : Math.Clamp(Vector3.Dot(p - b.A, ba) / l, 0, 1);
        return (p - b.A - ba * h).Length() - (b.Ra + (b.Rb - b.Ra) * h);
    }

    private static float Shape(IReadOnlyList<Blob> all, Vector3 p)
    {
        var d = 1f;
        foreach (var b in all)
        {
            if (b.Hard) continue;
            var e = Far(b, p);
            // Seams where two pieces meet stay a little soft, small pieces less so.
            var k = Math.Min(0.035f, Math.Min(b.Ra, b.Rb) * 0.5f);
            var h = Math.Max(k - Math.Abs(d - e), 0) / k;
            d = Math.Min(d, e) - h * h * k / 4;
        }
        return d;
    }

    /// <summary>A toy that is 1 high, sewn together from its pieces.</summary>
    /// <param name="fine">How many steps from one side to the other.</param>
    public static CraneMesh Toy(ToyModel toy, int fine = 46)
    {
        var blobs = toy.Blobs;
        var (low, high) = (new Vector3(9), new Vector3(-9));
        foreach (var b in blobs) { var r = new Vector3(Math.Max(b.Ra, b.Rb)); (low, high) = (Vector3.Min(low, Vector3.Min(b.A, b.B) - r), Vector3.Max(high, Vector3.Max(b.A, b.B) + r)); }
        var size = high - low;
        var step = Math.Max(size.X, Math.Max(size.Y, size.Z)) / fine;
        low -= new Vector3(step * 1.5f);
        var (nx, ny, nz) = ((int)(size.X / step) + 4, (int)(size.Y / step) + 4, (int)(size.Z / step) + 4);
        var field = new float[nx * ny * nz];
        Vector3 At(int x, int y, int z) => low + new Vector3(x, y, z) * step;
        for (var z = 0; z < nz; z++) for (var y = 0; y < ny; y++) for (var x = 0; x < nx; x++) field[(z * ny + y) * nx + x] = Shape(blobs, At(x, y, z));
        var (points, corners, index) = (new List<CraneVertex>(), new List<int>(), new int[field.Length]);
        Array.Fill(index, -1);
        for (var z = 0; z < nz - 1; z++)
            for (var y = 0; y < ny - 1; y++)
                for (var x = 0; x < nx - 1; x++)
                {
                    // One point in each cell that the skin goes through, in the middle of where it crosses the edges.
                    var (sum, many) = (Vector3.Zero, 0);
                    for (var e = 0; e < 12; e++)
                    {
                        var (axis, u, v) = (e / 4, e & 1, e >> 1 & 1);
                        var (a, b) = axis switch { 0 => ((0, u, v), (1, u, v)), 1 => ((u, 0, v), (u, 1, v)), _ => ((u, v, 0), (u, v, 1)) };
                        var (fa, fb) = (field[((z + a.Item3) * ny + y + a.Item2) * nx + x + a.Item1], field[((z + b.Item3) * ny + y + b.Item2) * nx + x + b.Item1]);
                        if (fa < 0 == fb < 0) continue;
                        sum += Vector3.Lerp(new(a.Item1, a.Item2, a.Item3), new(b.Item1, b.Item2, b.Item3), fa / (fa - fb));
                        many++;
                    }
                    if (many == 0) continue;
                    var p = low + (new Vector3(x, y, z) + sum / many) * step;
                    var n = Slope(blobs, p);
                    p -= n * Shape(blobs, p);
                    index[(z * ny + y) * nx + x] = points.Count;
                    points.Add(new(p, n, Colour(blobs, p), Bones(toy, p)));
                }
        void Side(int a, int b, int c, int d, bool turned)
        {
            if (a < 0 || b < 0 || c < 0 || d < 0) return;
            corners.AddRange(turned ? [a, c, b, a, d, c] : [a, b, c, a, c, d]);
        }
        for (var z = 1; z < nz - 1; z++)
            for (var y = 1; y < ny - 1; y++)
                for (var x = 1; x < nx - 1; x++)
                {
                    var i = (z * ny + y) * nx + x;
                    var f = field[i] < 0;
                    if (f != field[i + 1] < 0) Side(index[i - nx - nx * ny], index[i - nx * ny], index[i], index[i - nx], !f);
                    if (f != field[i + nx] < 0) Side(index[i - 1 - nx * ny], index[i - nx * ny], index[i], index[i - 1], f);
                    if (f != field[i + nx * ny] < 0) Side(index[i - 1 - nx], index[i - nx], index[i], index[i - 1], !f);
                }
        foreach (var b in blobs.Where(b => b.Hard)) Bead(b, points, corners);
        return new([.. points], [.. corners]);
    }

    /// <summary>Which pieces of the toy a place goes with. Around a seam it is some of both, so that the skin bends there.</summary>
    private static uint Bones(ToyModel toy, Vector3 p)
    {
        Span<float> far = stackalloc float[toy.Bones];
        far.Fill(9);
        foreach (var b in toy.Blobs) if (!b.Hard) far[b.Bone] = Math.Min(far[b.Bone], Far(b, p));
        var (one, two) = (0, -1);
        for (var i = 1; i < far.Length; i++) if (far[i] < far[one]) one = i;
        for (var i = 0; i < far.Length; i++) if (i != one && (i > 0 && toy.Seams[i - 1].To == one || one > 0 && toy.Seams[one - 1].To == i) && (two < 0 || far[i] < far[two])) two = i;
        if (two < 0) return (uint)one;
        var k = Math.Clamp((far[two] - far[one]) / 0.10f, 0, 1);
        return (uint)one | (uint)two << 8 | (uint)(127 * (1 - k * k * (3 - 2 * k))) << 16;
    }

    private static Vector3 Slope(IReadOnlyList<Blob> all, Vector3 p)
    {
        const float e = 0.004f;
        var n = new Vector3(Shape(all, p + Vector3.UnitX * e) - Shape(all, p - Vector3.UnitX * e), Shape(all, p + Vector3.UnitY * e) - Shape(all, p - Vector3.UnitY * e), Shape(all, p + Vector3.UnitZ * e) - Shape(all, p - Vector3.UnitZ * e));
        return n.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(n);
    }

    private static uint Colour(IReadOnlyList<Blob> all, Vector3 p)
    {
        var (sum, much, fur) = (Vector3.Zero, 0f, 0f);
        foreach (var b in all)
        {
            if (b.Hard) continue;
            var w = MathF.Exp(-Far(b, p) * 190);
            sum += new Vector3(b.Colour >> 16 & 255, b.Colour >> 8 & 255, b.Colour & 255) * w;
            fur += Math.Clamp(Math.Min(b.Ra, b.Rb) / 0.07f, 0.15f, 1) * w; // Thin pieces are felt.
            much += w;
        }
        sum /= much;
        // Around the eyes the fur is cut short.
        var near = all.Where(b => b.Hard && b.Ra > 0.02f).Select(b => Far(b, p)).DefaultIfEmpty(1).Min();
        return (uint)sum.X << 16 | (uint)sum.Y << 8 | (uint)sum.Z | (uint)(255 * fur / much * Math.Clamp(near / 0.05f, 0.08f, 1)) << 24;
    }

    private static void Bead(in Blob b, List<CraneVertex> points, List<int> corners)
    {
        const int around = 16, up = 10;
        var from = points.Count;
        var way = b.B - b.A;
        for (var i = 0; i <= up; i++)
            for (var j = 0; j <= around; j++)
            {
                var (y, r) = MathF.SinCos((i / (float)up - 0.5f) * MathF.PI);
                var (s, c) = MathF.SinCos(j * MathF.Tau / around);
                var o = new Vector3(r * s, y, r * c);
                points.Add(new((y > 0 ? b.B : b.A) + o * (y > 0 ? b.Rb : b.Ra), o, b.Colour & 0xFFFFFF, (uint)b.Bone));
            }
        for (var i = 0; i < up; i++) for (var j = 0; j < around; j++) { var p = from + i * (around + 1) + j; corners.AddRange([p, p + 1, p + around + 2, p, p + around + 2, p + around + 1]); }
    }
}
