using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>How far a place is from the surface of a shape. Less than 0 is inside.</summary>
internal delegate float Form(Vector3 at);

/// <summary>A corner of a character. It follows two bones, and says how far it is inside of each of four coats of paint.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct AvatarPoint
{
    public Vector3 At, Normal;
    public byte One, Two, Weight, Open; // Weight is that of the second bone, and Open how much light from everywhere gets there.
    public Vector4 Paint; // Less than 0 is painted.
    public const int Size = 44;
}

internal sealed record AvatarMesh(AvatarPoint[] Points, int[] Order);

/// <summary>Round shapes that flow into each other, said as distances, and the skin around them. Everything about a character is made here, and nothing is read from a file.</summary>
internal static class AvatarClay
{
    /// <summary>Not all of the processor: a film or a game may be on.</summary>
    private static readonly ParallelOptions Some = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 3, 1, 6) };

    public static Form Ball(Vector3 middle, Vector3 size)
    {
        var least = Math.Min(size.X, Math.Min(size.Y, size.Z));
        return p => { var q = (p - middle) / size; var l = q.Length(); return l < 1e-5f ? -least : (l - 1) * l / Math.Max(1e-5f, (q / size).Length()); };
    }
    public static Form Ball(float x, float y, float z, float w, float h, float d) => Ball(new(x, y, z), new(w, h, d));

    /// <summary>From one place to another, with a radius at each end.</summary>
    public static Form Bar(Vector3 a, Vector3 b, float ra, float rb)
    {
        var way = b - a;
        var length = Math.Max(1e-8f, way.LengthSquared());
        return p => { var t = Math.Clamp(Vector3.Dot(p - a, way) / length, 0, 1); return Vector3.Distance(p, a + way * t) - (ra + (rb - ra) * t); };
    }

    public static Form Block(Vector3 middle, Vector3 size, float round) => p =>
    {
        var q = Vector3.Abs(p - middle) - size / 2 + new Vector3(round);
        return Vector3.Max(q, Vector3.Zero).Length() + Math.Min(Math.Max(q.X, Math.Max(q.Y, q.Z)), 0) - round;
    };

    /// <summary>A flat outline of some thickness, with round edges.</summary>
    public static Form Slab(Func<Vector2, float> side, float middle, float thick, float round) => p =>
    {
        var (a, b) = (side(new(p.X, p.Y)) + round, Math.Abs(p.Z - middle) - thick / 2 + round);
        return Math.Min(Math.Max(a, b), 0) + new Vector2(Math.Max(a, 0), Math.Max(b, 0)).Length() - round;
    };

    /// <summary>How far a place is from an outline.</summary>
    public static Func<Vector2, float> Line(Vector2[] line) => p =>
    {
        var (least, inside) = (float.MaxValue, false);
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
        {
            var (e, w) = (line[j] - line[i], p - line[i]);
            least = Math.Min(least, (w - e * Math.Clamp(Vector2.Dot(w, e) / Math.Max(1e-12f, e.LengthSquared()), 0, 1)).LengthSquared());
            if (line[i].Y > p.Y != line[j].Y > p.Y && p.X < (line[j].X - line[i].X) * (p.Y - line[i].Y) / (line[j].Y - line[i].Y) + line[i].X) inside = !inside;
        }
        return inside ? -MathF.Sqrt(least) : MathF.Sqrt(least);
    };

    /// <summary>They flow into each other over this width.</summary>
    public static Form Join(float soft, params Form[] all) => p =>
    {
        var d = all[0](p);
        for (var i = 1; i < all.Length; i++) { var e = all[i](p); var h = Math.Max(soft - Math.Abs(d - e), 0) / soft; d = Math.Min(d, e) - h * h * soft / 4; }
        return d;
    };

    /// <summary>The first without the others.</summary>
    public static Form Cut(float soft, Form from, params Form[] all) => p =>
    {
        var d = from(p);
        foreach (var f in all) { var e = -f(p); var h = Math.Max(soft - Math.Abs(d - e), 0) / soft; d = Math.Max(d, e) + h * h * soft / 4; }
        return d;
    };

    /// <summary>The same on both sides.</summary>
    public static Form Twice(Form f) => p => f(p with { X = Math.Abs(p.X) });
    public static Form Move(Form f, Vector3 by) => p => f(p - by);
    public static Form Turn(Form f, Matrix4x4 m) { Matrix4x4.Invert(m, out var back); return p => f(Vector3.Transform(p, back)); }
    /// <summary>Flat in one direction, such as an ear. Only for shapes around the middle.</summary>
    public static Form Flat(Form f, Vector3 middle, Vector3 by) { var least = Math.Min(by.X, Math.Min(by.Y, by.Z)); return p => f(middle + (p - middle) / by) * least; }

    public static Vector3 Normal(Form f, Vector3 p, float e = 0.004f)
    {
        var (a, b, c, d) = (f(p + new Vector3(e, -e, -e)), f(p + new Vector3(-e, -e, e)), f(p + new Vector3(-e, e, -e)), f(p + new Vector3(e, e, e)));
        var n = new Vector3(a - b - c + d, -a - b + c + d, -a + b - c + d);
        return n.LengthSquared() < 1e-14f ? Vector3.UnitZ : Vector3.Normalize(n);
    }

    /// <summary>The skin of a shape within these bounds, from pieces of about this size.</summary>
    /// <param name="bones">Which bones a place follows, and how much the second one.</param>
    /// <param name="paint">How far each coat of paint is. Null for none.</param>
    public static AvatarMesh Cast(Form f, Vector3 low, Vector3 high, float grid, Func<Vector3, (int, int, float)> bones, Func<Vector3, Vector4>? paint = null, Form? shade = null)
    {
        low -= new Vector3(grid * 1.5f);
        var size = high + new Vector3(grid * 1.5f) - low;
        var (nx, ny, nz) = ((int)(size.X / grid) + 2, (int)(size.Y / grid) + 2, (int)(size.Z / grid) + 2);
        var d = new float[nx * ny * nz];
        int At(int x, int y, int z) => (z * ny + y) * nx + x;
        const int b = 4;
        Parallel.For(0, (nz + b - 1) / b, Some, layer =>
        {
            var z = layer * b;
            for (var y = 0; y < ny; y += b)
                for (var x = 0; x < nx; x += b)
                {
                    // Most of it is far from the skin, and is passed over in larger steps.
                    var far = f(low + new Vector3(x + b / 2f, y + b / 2f, z + b / 2f) * grid);
                    var skip = Math.Abs(far) > grid * b * 1.6f;
                    for (var k = z; k < Math.Min(nz, z + b); k++) for (var j = y; j < Math.Min(ny, y + b); j++) for (var i = x; i < Math.Min(nx, x + b); i++) d[At(i, j, k)] = skip ? far : f(low + new Vector3(i, j, k) * grid);
                }
        });
        var places = new List<Vector3>();
        var numbers = new int[d.Length];
        Span<float> c = stackalloc float[8];
        for (var z = 0; z < nz - 1; z++)
            for (var y = 0; y < ny - 1; y++)
                for (var x = 0; x < nx - 1; x++)
                {
                    var inside = 0;
                    for (var i = 0; i < 8; i++) { c[i] = d[At(x + (i & 1), y + (i >> 1 & 1), z + (i >> 2))]; if (c[i] < 0) inside++; }
                    if (inside is 0 or 8) continue;
                    var (sum, count) = (Vector3.Zero, 0);
                    for (var i = 0; i < 8; i++)
                        for (var axis = 1; axis < 8; axis <<= 1)
                            if ((i & axis) == 0 && c[i] < 0 != c[i | axis] < 0)
                            {
                                var t = c[i] / (c[i] - c[i | axis]);
                                sum += new Vector3((i & 1) + (axis == 1 ? t : 0), (i >> 1 & 1) + (axis == 2 ? t : 0), (i >> 2) + (axis == 4 ? t : 0));
                                count++;
                            }
                    places.Add(low + (new Vector3(x, y, z) + sum / count) * grid);
                    numbers[At(x, y, z)] = places.Count;
                }
        var points = new AvatarPoint[places.Count];
        shade ??= f;
        Parallel.For(0, points.Length, Some, n =>
        {
            var p = places[n];
            p -= Normal(f, p) * Math.Clamp(f(p), -grid, grid);
            var normal = Normal(f, p);
            // Where the way out is narrow, less light comes in.
            var open = 1f;
            for (var i = 1; i <= 4; i++) { var far = 0.07f * i; open -= Math.Max(0, far - shade(p + normal * far)) * 1.5f / i; }
            var (one, two, weight) = bones(p);
            points[n] = new() { At = p, Normal = normal, One = (byte)one, Two = (byte)two, Weight = (byte)(Math.Clamp(weight, 0, 1) * 255), Open = (byte)(Math.Clamp(open, 0, 1) * 255), Paint = paint?.Invoke(p) ?? Vector4.One };
        });
        var order = new List<int>();
        void Four(int q, int r, int s, int t, bool turned)
        {
            if (q == 0 || r == 0 || s == 0 || t == 0) return;
            if (turned) order.AddRange([q - 1, s - 1, r - 1, q - 1, t - 1, s - 1]); else order.AddRange([q - 1, r - 1, s - 1, q - 1, s - 1, t - 1]);
        }
        for (var z = 1; z < nz - 1; z++)
            for (var y = 1; y < ny - 1; y++)
                for (var x = 1; x < nx - 1; x++)
                {
                    var a = d[At(x, y, z)] < 0;
                    if (a != d[At(x + 1, y, z)] < 0) Four(numbers[At(x, y - 1, z - 1)], numbers[At(x, y, z - 1)], numbers[At(x, y, z)], numbers[At(x, y - 1, z)], !a);
                    if (a != d[At(x, y + 1, z)] < 0) Four(numbers[At(x - 1, y, z - 1)], numbers[At(x - 1, y, z)], numbers[At(x, y, z)], numbers[At(x, y, z - 1)], !a);
                    if (a != d[At(x, y, z + 1)] < 0) Four(numbers[At(x - 1, y - 1, z)], numbers[At(x, y - 1, z)], numbers[At(x, y, z)], numbers[At(x - 1, y, z)], !a);
                }
        return new(points, [.. order]);
    }
}
