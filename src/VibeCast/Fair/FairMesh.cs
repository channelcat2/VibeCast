using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

[StructLayout(LayoutKind.Sequential)]
internal struct FairCorner(Vector3 at, Vector3 normal, Vector4 side) { public Vector3 At = at, Normal = normal; public Vector4 Side = side; }

/// <summary>The few shapes that everything at the fair is made of. How each takes its size is in fair.hlsl.</summary>
internal enum FairShape { Box, Ball, Tube, Bottle, Balloon, Dart, Ring, Card, Pack, Slice }

internal sealed class FairMesh
{
    public readonly List<FairCorner> Points = [];
    public readonly List<uint> Corners = [];
    public readonly (int From, int Count)[] Parts = new (int, int)[Enum.GetValues<FairShape>().Length];

    public FairMesh()
    {
        Part(FairShape.Box, Box);
        Part(FairShape.Ball, () => Turned(24, [.. Enumerable.Range(0, 17).Select(i => { var a = MathF.PI * i / 16; return new Vector2(MathF.Sin(a), -MathF.Cos(a)); })], true));
        Part(FairShape.Tube, () => Turned(40, [new(0, -1), new(0.97f, -1), new(1, -0.98f), new(1, 0.98f), new(0.97f, 1), new(0, 1)], false));
        // Radius and height, from below. One unit is half of its height for all three.
        Part(FairShape.Bottle, () => Turned(32, [new(0, -1), new(0.90f, -1), new(1, -0.94f), new(1, -0.05f), new(0.97f, 0.12f), new(0.80f, 0.34f), new(0.56f, 0.54f), new(0.47f, 0.68f), new(0.47f, 0.84f), new(0.56f, 0.87f), new(0.56f, 0.97f), new(0.50f, 1), new(0, 1)], true));
        Part(FairShape.Balloon, () => Turned(32, [new(0, -1.17f), new(0.10f, -1.16f), new(0.05f, -1.06f), new(0.13f, -0.99f), .. Enumerable.Range(1, 18).Select(i => { var a = 0.12f + (MathF.PI - 0.12f) * i / 18; var d = -MathF.Cos(a); return new Vector2(MathF.Sin(a) * (d < 0 ? 1 + d * 0.22f : 1), d); })], true));
        Part(FairShape.Dart, Dart);
        Part(FairShape.Ring, Ring);
        Part(FairShape.Card, () => { Card(1); Card(-1); CardEdge(); });
        Part(FairShape.Pack, () => { Sheet(1); Sheet(-1); });
        Part(FairShape.Slice, Slice);
    }

    private void Part(FairShape shape, Action make) { var from = Corners.Count; make(); Parts[(int)shape] = (from, Corners.Count - from); }
    private uint Add(Vector3 at, Vector3 n, Vector4 side) { Points.Add(new(at, n, side)); return (uint)Points.Count - 1; }
    private void Quad(uint a, uint b, uint c, uint d) => Corners.AddRange([a, b, c, a, c, d]);

    /// <summary>A net of points. Its front is where the first direction turned to the second one looks.</summary>
    private void Net(int wide, int high, Func<int, int, uint> point, bool other = false)
    {
        var all = new uint[wide + 1, high + 1];
        for (var y = 0; y <= high; y++) for (var x = 0; x <= wide; x++) all[x, y] = point(x, y);
        for (var y = 0; y < high; y++)
            for (var x = 0; x < wide; x++)
                if (other) Quad(all[x, y], all[x, y + 1], all[x + 1, y + 1], all[x + 1, y]); else Quad(all[x, y], all[x + 1, y], all[x + 1, y + 1], all[x, y + 1]);
    }

    private void Box()
    {
        const int round = 4;
        float Tan(int i) => MathF.Tan((i <= round ? i - round : i - round - 1) * MathF.PI / 4 / round);
        for (var face = 0; face < 6; face++)
        {
            var (axis, sign) = (face / 2, face % 2 == 0 ? 1f : -1f);
            Net(round * 2 + 1, round * 2 + 1, (x, y) =>
            {
                float[] n = new float[3], s = new float[3];
                (n[axis], s[axis]) = (sign, sign);
                (n[(axis + 1) % 3], s[(axis + 1) % 3]) = (Tan(x), x <= round ? -1 : 1);
                (n[(axis + 2) % 3], s[(axis + 2) % 3]) = (Tan(y), y <= round ? -1 : 1);
                return Add(new(s[0], s[1], s[2]), Vector3.Normalize(new(n[0], n[1], n[2])), new(s[0], s[1], s[2], 0));
            }, sign < 0);
        }
    }

    /// <summary>Something that was made on a lathe: x is how far from the middle, y how high.</summary>
    private void Turned(int around, Vector2[] line, bool soft, float kind = 1, Vector3 at = default, bool lies = false)
    {
        for (var i = 0; i + 1 < line.Length; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            Vector2 Side(Vector2 p, Vector2 q) => Vector2.Normalize(new(q.Y - p.Y, p.X - q.X));
            var flat = Side(a, b);
            Vector2 Soft(int k) => !soft || k == 0 || k == line.Length - 1 || Vector2.Dot(Side(line[k - 1], line[k]), Side(line[k], line[k + 1])) < 0.5f ? flat : Vector2.Normalize(Side(line[k - 1], line[k]) + Side(line[k], line[k + 1]));
            var (na, nb) = (Soft(i), Soft(i + 1));
            Net(around, 1, (x, y) =>
            {
                var (s, c) = MathF.SinCos(x * MathF.Tau / around);
                var (p, n) = y == 0 ? (a, na) : (b, nb);
                Vector3 P = new(p.X * s, p.Y, p.X * c), N = new(n.X * s, n.Y, n.X * c);
                if (lies) (P, N) = (new(P.X, -P.Z, P.Y), new(N.X, -N.Z, N.Y));
                return Add(P + at, N, new(0, 0, 0, kind));
            });
        }
    }

    /// <summary>Its point is at the middle and it lies along z, so the feathers are at +z.</summary>
    private void Dart()
    {
        Turned(14, [new(0, 0), new(0.012f, 0.05f), new(0.014f, 0.26f), new(0.05f, 0.29f), new(0.062f, 0.36f), new(0.052f, 0.58f), new(0.03f, 0.62f), new(0.024f, 0.96f), new(0, 0.97f)], true, lies: true);
        for (var k = 0; k < 4; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.PI / 2 + MathF.PI / 4);
            Vector3 o = new(s, c, 0), n = new(c, -s, 0);
            Vector3[] f = [new(0, 0, 0.74f), o * 0.15f + new Vector3(0, 0, 0.86f), o * 0.16f + new Vector3(0, 0, 1.08f), new(0, 0, 1.0f)];
            foreach (var side in new[] { 1f, -1f })
            {
                var p = f.Select(v => Add(v + n * side * 0.002f, n * side, new(0, 0, 0, 1))).ToArray();
                if (Vector3.Dot(Vector3.Cross(f[1] - f[0], f[2] - f[0]), n * side) > 0) Quad(p[0], p[1], p[2], p[3]); else Quad(p[0], p[3], p[2], p[1]);
            }
        }
    }

    private void Ring() => Net(56, 14, (x, y) =>
    {
        var ((s, c), (t, k)) = (MathF.SinCos(x * MathF.Tau / 56), MathF.SinCos(y * MathF.Tau / 14));
        return Add(new((1 + 0.09f * k) * s, (1 + 0.09f * k) * c, 0.09f * t), new(k * s, k * c, t), new(0, 0, 0, 1));
    }, true);

    // A card is two thirds as wide as it is high, and its corners are round.
    private const float Round = 0.10f;
    private static (float Y, float Wide)[] Rows()
    {
        var r = Round / 1.5f; // In heights.
        List<(float, float)> rows;
        // From the corner's end to the other one.
        rows = [.. Enumerable.Range(0, 7).Select(i => { var a = i * MathF.PI / 12; return (-1 + r * (1 - MathF.Sin(a)), 1 - Round * (1 - MathF.Cos(a))); }).OrderBy(p => p.Item1)];
        for (var i = 1; i < 14; i++) rows.Add((-1 + r + (2 - 2 * r) * i / 14, 1));
        rows.AddRange(Enumerable.Range(0, 7).Select(i => { var a = i * MathF.PI / 12; return (1 - r * (1 - MathF.Sin(a)), 1 - Round * (1 - MathF.Cos(a))); }).OrderBy(p => p.Item1));
        return [.. rows.Select(p => (p.Item1, p.Item2))];
    }

    private void Card(float side)
    {
        var rows = Rows();
        Net(14, rows.Length - 1, (x, y) => Add(new((x / 7f - 1) * rows[y].Wide, rows[y].Y, side), new(0, 0, side), new(side, 0, 0, 2)), side < 0);
    }

    private void CardEdge()
    {
        var rows = Rows();
        var round = rows.Select(r => new Vector2(r.Wide, r.Y)).Concat(rows.Reverse().Select(r => new Vector2(-r.Wide, r.Y))).ToArray();
        for (var i = 0; i < round.Length; i++)
        {
            var (a, b) = (round[i], round[(i + 1) % round.Length]);
            var n = new Vector3(Vector2.Normalize(new((b.Y - a.Y) * 1.5f, a.X - b.X)), 0);
            uint P(Vector2 p, float z) => Add(new(p, z), n, new(0, 0, 0, 2));
            Quad(P(a, -1), P(b, -1), P(b, 1), P(a, 1));
        }
    }

    private void Sheet(float side) => Net(56, 72, (x, y) => Add(new(x / 28f - 1, y / 36f - 1, 0), new(0, 0, side), new(side, 0, 0, 3)), side < 0);

    private void Slice()
    {
        const int n = 20;
        foreach (var side in new[] { 1f, -1f }) Net(n, 4, (x, y) => Add(new(x * 2f / n - 1, y / 4f, side), new(0, 0, side), new(0, 0, 0, 4)), side < 0);
        Net(n, 1, (x, y) => Add(new(x * 2f / n - 1, 1, 1 - y * 2), new(0, 1, 0), new(0, 0, 0, 4)), true);
    }
}
