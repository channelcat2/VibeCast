using System.Numerics;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A corner of something in the store. What the last four mean stands in store.hlsl.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct StoreVertex(Vector3 at, Vector3 normal, Vector2 uv, byte kind, byte paint, byte open, byte slice)
{
    public Vector3 At = at, Normal = normal;
    public Vector2 Uv = uv;
    public byte Kind = kind, Paint = paint, Open = open, Slice = slice;
}

/// <summary>Surfaces of the store, as ShowWall in store.hlsl draws them.</summary>
internal enum StoreKindOf : byte { Paint, Carpet, Ceiling, Wall, ShelfBack, Board, Sign, Poster, Neon, Window, Polished, Wood, Tiles, Screen, Wallpaper, Fabric, Television, Shade, Disc, Display, Label, Planks, Rug }
/// <summary>The colours in store.hlsl.</summary>
internal enum StorePaint : byte { White, Teal, Gold, Coral, Cream, Plum, Black, Steel, Brown, Red, Green, Yellow, Violet, Grey }

internal sealed class StoreMesh
{
    public readonly List<StoreVertex> Points = [];
    public readonly List<int> Corners = [];

    /// <summary>A flat piece. Seen from the front, its corner is at the lower left, and it goes to the right and up from there.</summary>
    /// <param name="low">How much light reaches its lower edge, and its upper one.</param>
    public void Quad(Vector3 corner, Vector3 right, Vector3 up, StoreKindOf kind, StorePaint paint = StorePaint.White, float low = 1, float high = 1, int slice = 0, Vector4? uv = null)
    {
        var (n, i, t) = (Vector3.Normalize(Vector3.Cross(right, up)), Points.Count, uv ?? new(0, 0, 1, 1));
        void Add(Vector3 at, float u, float v, float open) => Points.Add(new(at, n, new(u, v), (byte)kind, (byte)paint, (byte)Math.Clamp(open * 255, 0, 255), (byte)slice));
        Add(corner, t.X, t.W, low);
        Add(corner + right, t.Z, t.W, low);
        Add(corner + right + up, t.Z, t.Y, high);
        Add(corner + up, t.X, t.Y, high);
        Corners.AddRange([i, i + 1, i + 2, i, i + 2, i + 3]);
    }

    /// <summary>A box between two corners. Which of its sides are there: the ones to the left, right, top, bottom, front (+z) and back.</summary>
    public void Box(Vector3 min, Vector3 max, StoreKindOf kind, StorePaint paint, float low = 1, float high = 1, string sides = "lrtbfk")
    {
        var d = max - min;
        var (x, y, z) = (new Vector3(d.X, 0, 0), new Vector3(0, d.Y, 0), new Vector3(0, 0, d.Z));
        if (sides.Contains('f')) Quad(min + z, x, y, kind, paint, low, high);
        if (sides.Contains('k')) Quad(min + x, -x, y, kind, paint, low, high);
        if (sides.Contains('l')) Quad(min, z, y, kind, paint, low, high);
        if (sides.Contains('r')) Quad(min + x + z, -z, y, kind, paint, low, high);
        if (sides.Contains('t')) Quad(min + y + z, x, -z, kind, paint, high, high);
        if (sides.Contains('b')) Quad(min, x, z, kind, paint, low * 0.6f, low * 0.6f);
    }

    /// <summary>A box beside a shelf, in the measures of that shelf: along it, up, and out of it.</summary>
    public void Box(in StoreFrame f, Vector3 min, Vector3 max, StoreKindOf kind, StorePaint paint, float low = 1, float high = 1, string sides = "lrtbfk")
    {
        var (a, b) = (f.At(min.X, min.Y, min.Z), f.At(max.X, max.Y, max.Z));
        // The sides are named as whoever stands before the shelf sees them.
        var names = f.Out.Z > 0.5f ? "lrtbfk" : f.Out.X > 0.5f ? "fktbrl" : f.Out.X < -0.5f ? "kftblr" : "rltbkf";
        Box(Vector3.Min(a, b), Vector3.Max(a, b), kind, paint, low, high, string.Concat(sides.Select(s => names["lrtbfk".IndexOf(s)])));
    }

    /// <summary>A box with round edges.</summary>
    public void Soft(Vector3 min, Vector3 max, float round, StoreKindOf kind, StorePaint paint)
    {
        var (middle, half, first) = ((min + max) / 2, (max - min) / 2, Points.Count);
        var r = Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.98f);
        var box = RoundBox;
        foreach (var p in box.Points) Points.Add(new(middle + p.At * (half - new Vector3(r)) + p.Normal * r, p.Normal, new(p.At.X * 0.5f + 0.5f, 0.5f - p.At.Y * 0.5f), (byte)kind, (byte)paint, 255, 0));
        foreach (var c in box.Corners) Corners.Add(first + c);
    }
    private static readonly StoreMesh RoundBox = StoreBuilding.Case(4);

    /// <summary>A round plate.</summary>
    /// <param name="up">Where its upper side looks.</param>
    public void Disc(Vector3 middle, Vector3 up, Vector3 right, float radius, float thick, StoreKindOf kind, StorePaint paint, int sides = 40)
    {
        var ahead = Vector3.Cross(up, right);
        foreach (var side in new[] { 1, -1 })
        {
            var first = Points.Count;
            void Add(Vector2 q) => Points.Add(new(middle + (right * q.X + ahead * q.Y) * radius + up * (side > 0 ? 0 : -thick), up * side, new(q.X, q.Y), (byte)kind, (byte)paint, 255, (byte)(side > 0 ? 0 : 1)));
            Add(Vector2.Zero);
            for (var i = 0; i <= sides; i++) { var (s, c) = MathF.SinCos(i * MathF.Tau / sides); Add(new(c, s)); }
            for (var i = 1; i <= sides; i++) Corners.AddRange(side > 0 ? [first, first + i, first + i + 1] : [first, first + i + 1, first + i]);
        }
        var rim = Points.Count;
        for (var i = 0; i <= sides; i++)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / sides);
            var n = right * c + ahead * s;
            foreach (var y in new[] { -thick, 0f }) Points.Add(new(middle + n * radius + up * y, n, new(c, s), (byte)kind, (byte)paint, 255, 2));
        }
        for (var i = 0; i < sides; i++) { var k = rim + i * 2; Corners.AddRange([k, k + 2, k + 3, k, k + 3, k + 1]); }
    }

    /// <summary>The shade of a lamp: open above and below, and seen from both sides.</summary>
    public void Shade(Vector3 low, Vector3 high, float wide, float narrow)
    {
        const int sides = 32;
        foreach (var way in new[] { 1, -1 })
        {
            var first = Points.Count;
            for (var i = 0; i <= sides; i++)
            {
                var (s, c) = MathF.SinCos(i * MathF.Tau / sides);
                var n = new Vector3(c, 0.25f, -s);
                Points.Add(new(low + new Vector3(c, 0, -s) * wide, n * way, new(i / (float)sides, 1), (byte)StoreKindOf.Shade, 0, 255, (byte)(way > 0 ? 0 : 1)));
                Points.Add(new(high + new Vector3(c, 0, -s) * narrow, n * way, new(i / (float)sides, 0), (byte)StoreKindOf.Shade, 0, 255, (byte)(way > 0 ? 0 : 1)));
            }
            for (var i = 0; i < sides; i++) { var k = first + i * 2; Corners.AddRange(way > 0 ? [k, k + 2, k + 3, k, k + 3, k + 1] : [k, k + 3, k + 2, k, k + 1, k + 3]); }
        }
    }

    /// <summary>The glass of a television that looks to +z, as round as old ones were.</summary>
    public void Bulge(Vector3 middle, Vector2 half, float deep, StoreKindOf kind)
    {
        const int parts = 16;
        var first = Points.Count;
        for (var y = 0; y <= parts; y++) for (var x = 0; x <= parts; x++)
        {
            var (u, v) = (x * 2f / parts - 1, y * 2f / parts - 1);
            var n = Vector3.Normalize(new(u * deep * 2 / half.X, v * deep * 2 / half.Y, 1));
            Points.Add(new(middle + new Vector3(u * half.X, v * half.Y, deep * (1 - (u * u + v * v) / 2)), n, new(x / (float)parts, 1 - y / (float)parts), (byte)kind, 0, 255, 0));
        }
        for (var y = 0; y < parts; y++) for (var x = 0; x < parts; x++) { var k = first + y * (parts + 1) + x; Corners.AddRange([k, k + 1, k + parts + 2, k, k + parts + 2, k + parts + 1]); }
    }

    /// <summary>A thin glowing or painted tube with six sides.</summary>
    public void Tube(Vector3 from, Vector3 to, float thick, StoreKindOf kind, StorePaint paint)
    {
        var way = Vector3.Normalize(to - from);
        var a = Vector3.Normalize(Vector3.Cross(way, Math.Abs(way.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        var b = Vector3.Cross(way, a);
        var first = Points.Count;
        for (var i = 0; i <= 8; i++)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / 8);
            var n = a * c + b * s;
            foreach (var p in new[] { from, to }) Points.Add(new(p + n * thick, n, new(0, 0), (byte)kind, (byte)paint, 255, 0));
        }
        for (var i = 0; i < 8; i++) { var k = first + i * 2; Corners.AddRange([k, k + 1, k + 3, k, k + 3, k + 2]); }
    }
}

/// <summary>A shelf's own measures: along it to the right, up, and out to whoever stands before it.</summary>
internal readonly record struct StoreFrame(Vector3 Start, Vector3 Along, Vector3 Out)
{
    public Vector3 At(float along, float up, float @out) => Start + Along * along + new Vector3(0, up, 0) + Out * @out;
}

/// <summary>Light around something that glows: its middle, and half its width and height.</summary>
internal readonly record struct StoreGlow(Vector3 At, Vector3 Right, Vector3 Up, Vector3 Colour);

/// <summary>What is drawn of the store besides the boxes, and what stands in the way of light.</summary>
internal sealed class StoreBuilding
{
    /// <summary>A sign is four times as wide as it is high.</summary>
    private const float SignWide = 1.16f, SignHigh = SignWide / 4;
    /// <summary>The signs after those of the sections: the name of the store, and the one at the counter.</summary>
    public const int NameSign = 0, CounterSign = 1, FirstSign = 2;
    public const int Posters = 8;

    public StoreMesh Mesh { get; } = new();
    public List<StoreGlow> Glows { get; } = [];
    /// <summary>What light can't go through.</summary>
    public List<(Vector3 Min, Vector3 Max)> Solid { get; } = [];
    /// <summary>From one ceiling lamp to the next, and half the size of one.</summary>
    public Vector4 Lamps { get; }
    private readonly StorePlan _plan;
    private int _poster;

    public StoreBuilding(StorePlan plan)
    {
        _plan = plan;
        var (wide, high, @long) = (plan.Wide, StorePlan.High, plan.Long);
        var (nx, nz) = (Math.Max(2, (int)MathF.Round(wide / 2.5f)), Math.Max(2, (int)MathF.Round(@long / 2.4f)));
        Lamps = new(wide / nx, @long / nz, 0.60f, 0.30f);
        Shell(wide, high, @long);
        foreach (var (i, f) in plan.Faces.Index()) Shelf(f, i);
        Ends();
        Aisles();
        Counter();
        Walls();
    }

    /// <summary>Posters where the walls are free.</summary>
    private void Walls()
    {
        const float wide = 0.80f, up = 0.72f, step = 1.35f;
        // As many as fit, evenly, on a wall that one sees with its left end at this corner.
        void Row(Vector3 from, Vector3 along, float length)
        {
            var many = (int)(length / step);
            for (var i = 0; i < many; i++) Framed(from + along * (length * (i + 0.5f) / many - wide / 2) + new Vector3(0, up, 0), along, wide);
        }
        var (left, right) = (_plan.Wide / 2, _plan.Wide / 2);
        foreach (var f in _plan.Faces.Where(f => f.Wall && f.Out.Z > 0.5f)) (left, right) = (f.Start.X, f.Start.X + f.Bays * StorePlan.BayWide);
        Row(new(0.1f, 0, 0), Vector3.UnitX, left - 0.2f);
        Row(new(right + 0.1f, 0, 0), Vector3.UnitX, _plan.Wide - right - 0.2f);
        Row(new(0, 0, _plan.IslandsFrom - 0.1f), -Vector3.UnitZ, _plan.IslandsFrom - 0.5f);
        Row(new(_plan.Wide, 0, 0.4f), Vector3.UnitZ, _plan.IslandsFrom - 0.5f);
        Row(new(0, 0, _plan.Long - 0.4f), -Vector3.UnitZ, _plan.Long - _plan.IslandsTo - 0.6f);
        Row(new(_plan.Wide, 0, _plan.IslandsTo + 0.2f), Vector3.UnitZ, _plan.Counter.At.Z - 1.5f - _plan.IslandsTo - 0.2f);
    }

    private int Poster() => _poster++ % Posters;

    private void Shell(float wide, float high, float @long)
    {
        var tiles = @long - 1.7f;
        Mesh.Quad(new(0, 0, tiles), new(wide, 0, 0), new(0, 0, -tiles), StoreKindOf.Carpet);
        Mesh.Quad(new(0, 0, @long), new(wide, 0, 0), new(0, 0, tiles - @long), StoreKindOf.Tiles);
        Mesh.Box(new(0, 0, tiles - 0.02f), new(wide, 0.006f, tiles + 0.02f), StoreKindOf.Polished, StorePaint.Steel, sides: "tfk");
        Mesh.Quad(new(0, high, 0), new(wide, 0, 0), new(0, 0, @long), StoreKindOf.Ceiling);
        Mesh.Quad(Vector3.Zero, new(wide, 0, 0), new(0, high, 0), StoreKindOf.Wall);
        Mesh.Quad(new(0, 0, @long), new(0, 0, -@long), new(0, high, 0), StoreKindOf.Wall);
        Mesh.Quad(new(wide, 0, 0), new(0, 0, @long), new(0, high, 0), StoreKindOf.Wall);
        // The front, with two windows and the door between them.
        const float from = 0.55f, to = 2.38f, frame = 0.06f;
        var door = (Left: DoorX - 0.95f, Right: DoorX + 0.95f);
        void Front(float x0, float x1, float y0, float y1) => Mesh.Quad(new(x1, y0, @long), new(x0 - x1, 0, 0), new(0, y1 - y0, 0), StoreKindOf.Wall);
        Front(0, wide, to, high);
        Front(0, 0.4f, 0, to);
        Front(wide - 0.4f, wide, 0, to);
        Front(0.4f, door.Left - 0.2f, 0, from);
        Front(door.Right + 0.2f, wide - 0.4f, 0, from);
        Front(door.Left - 0.2f, door.Left, 0, to);
        Front(door.Right, door.Right + 0.2f, 0, to);
        void Pane(float x0, float x1, float y0, int parts)
        {
            Mesh.Quad(new(x1, y0, @long), new(x0 - x1, 0, 0), new(0, to - y0, 0), StoreKindOf.Window);
            for (var i = 0; i <= parts; i++) { var x = x0 + (x1 - x0) * i / parts; Mesh.Box(new(x - frame / 2, y0, @long - 0.07f), new(x + frame / 2, to, @long), StoreKindOf.Paint, StorePaint.Black); }
            Mesh.Box(new(x0, to - frame, @long - 0.07f), new(x1, to, @long), StoreKindOf.Paint, StorePaint.Black);
            Mesh.Box(new(x0, y0, @long - 0.07f), new(x1, y0 + frame, @long), StoreKindOf.Paint, StorePaint.Black);
        }
        Pane(0.4f, door.Left - 0.2f, from, 2);
        Pane(door.Right + 0.2f, wide - 0.4f, from, 2);
        Pane(door.Left, door.Right, 0.02f, 2);
        foreach (var s in new[] { -1, 1 }) Mesh.Tube(new(DoorX + s * 0.09f, 0.85f, @long - 0.12f), new(DoorX + s * 0.09f, 1.35f, @long - 0.12f), 0.016f, StoreKindOf.Polished, StorePaint.Steel);
        // A line of neon runs around the room, below the ceiling.
        const float y = 2.98f, off = 0.05f;
        void Neon(Vector3 a, Vector3 b, StorePaint paint, Vector3 colour)
        {
            Mesh.Tube(a, b, 0.013f, StoreKindOf.Neon, paint);
            var way = b - a;
            Glows.Add(new((a + b) / 2, way / 2 + Vector3.Normalize(way) * 0.16f, new(0, 0.20f, 0), colour * 0.17f));
        }
        Neon(new(off, y, @long - 0.1f), new(off, y, 0.1f), StorePaint.Coral, new(1, 0.16f, 0.10f));
        Neon(new(0.1f, y, off), new(wide - 0.1f, y, off), StorePaint.Coral, new(1, 0.16f, 0.10f));
        Neon(new(wide - off, y, 0.1f), new(wide - off, y, @long - 0.1f), StorePaint.Coral, new(1, 0.16f, 0.10f));
        // The name of the store above the new releases, where one looks when one comes in.
        const float name = 2.5f;
        Sign(new(wide / 2, 2.62f, 0.10f), Vector3.UnitX, Vector3.UnitZ, name, NameSign);
    }
    private float DoorX => _plan.Door.X;

    /// <summary>A sign with light behind it, in a thin dark box.</summary>
    private void Sign(Vector3 middle, Vector3 along, Vector3 @out, float wide, int slice, float thick = 0.05f, bool both = false)
    {
        var high = wide / 4;
        var f = new StoreFrame(middle - along * (wide / 2) - new Vector3(0, high / 2, 0), along, @out);
        Mesh.Box(f, new(-0.02f, -0.02f, -thick), new(wide + 0.02f, high + 0.02f, -0.002f), StoreKindOf.Paint, StorePaint.Black);
        Mesh.Quad(f.At(0, 0, 0.001f), along * wide, new(0, high, 0), StoreKindOf.Sign, slice: slice);
        if (both) Mesh.Quad(f.At(wide, 0, -thick - 0.001f), along * -wide, new(0, high, 0), StoreKindOf.Sign, slice: slice);
    }

    private void Shelf(StoreFace face, int number)
    {
        const float lip = 0.006f, board = 0.024f, post = 0.018f;
        // How far the boards go back from the front, which is where Start is.
        var deep = face.Wall ? StorePlan.WallDeep - 0.02f : StorePlan.Deep / 2 - 0.015f;
        var f = new StoreFrame(face.Start, face.Along, face.Out);
        var (all, top) = (face.Bays * StorePlan.BayWide, StorePlan.ShelfHigh);
        // The carpet before it lies in its shadow.
        Mesh.Quad(f.At(0, 0.002f, 0.42f), face.Along * all, face.Out * -0.42f, StoreKindOf.Carpet, low: 1, high: 0.42f);
        Mesh.Box(f, new(0, 0, -deep), new(all, 0.12f, -0.03f), StoreKindOf.Paint, StorePaint.Black, 0.5f, 0.8f, "lrft");
        for (var bay = 0; bay < face.Bays; bay++)
        {
            var x = bay * StorePlan.BayWide;
            // Without titles there is a poster in the place of the boards.
            if (face.Sections[bay] < 0)
            {
                Mesh.Quad(f.At(x, 0.12f, -0.05f), face.Along * StorePlan.BayWide, new(0, top - 0.12f, 0), StoreKindOf.Paint, StorePaint.Teal, 0.8f, 0.95f);
                const float w = 1.0f;
                Framed(f.At(x + (StorePlan.BayWide - w) / 2, 0.27f, -0.05f), face.Along, w);
                continue;
            }
            Mesh.Quad(f.At(x, 0.12f, -deep), face.Along * StorePlan.BayWide, new(0, top + SignHigh - 0.12f, 0), StoreKindOf.ShelfBack, StorePaint.White, 0.75f, 1);
            var last = _plan.LowestIn(number, bay);
            if (last < StorePlan.Levels - 1)
            {
                // Two doors in the place of boards that nobody needs.
                var under = StorePlan.BoardOf(last) - board;
                for (var door = 0; door < 2; door++)
                {
                    var (w, from) = (StorePlan.BayWide / 2, x + door * StorePlan.BayWide / 2);
                    Mesh.Quad(f.At(from + 0.004f, 0.13f, -0.008f), face.Along * (w - 0.008f), new(0, under - 0.14f, 0), StoreKindOf.Paint, StorePaint.Teal, 0.72f, 0.92f);
                    Mesh.Box(f, new(from + (door == 0 ? w - 0.07f : 0.055f), under * 0.62f, -0.008f), new(from + (door == 0 ? w - 0.055f : 0.07f), under * 0.62f + 0.14f, 0.012f), StoreKindOf.Polished, StorePaint.Gold);
                }
                Mesh.Quad(f.At(x, 0.12f, -0.012f), face.Along * StorePlan.BayWide, new(0, under - 0.12f, 0), StoreKindOf.Paint, StorePaint.Black, 0.4f, 0.4f);
            }
            for (var level = 0; level <= last; level++)
            {
                var y = StorePlan.BoardOf(level);
                Mesh.Quad(f.At(x, y, 0), face.Along * StorePlan.BayWide, face.Out * -deep, StoreKindOf.Board, StorePaint.White, uv: new(0, level == 0 ? 0.35f : 1, 1, 0));
                Mesh.Quad(f.At(x, y - board, -deep), face.Along * StorePlan.BayWide, face.Out * deep, StoreKindOf.Paint, StorePaint.White, 0.25f, 0.45f);
                Mesh.Quad(f.At(x, y - board, 0), face.Along * StorePlan.BayWide, new(0, board + lip, 0), StoreKindOf.Polished, StorePaint.Teal, 0.85f, 1);
                Mesh.Quad(f.At(x + StorePlan.BayWide, y, -0.004f), face.Along * -StorePlan.BayWide, new(0, lip, 0), StoreKindOf.Paint, StorePaint.White, 0.5f, 0.8f);
            }
        }
        // The posts between the bays.
        for (var bay = 0; bay <= face.Bays; bay++)
        {
            var x = Math.Clamp(bay * StorePlan.BayWide - post / 2, 0, all - post);
            Mesh.Box(f, new(x, 0.12f, -deep), new(x + post, top + SignHigh, -0.012f), StoreKindOf.Paint, StorePaint.White, 0.7f, 1, "lrtf");
        }
        Mesh.Box(f, new(0, top + SignHigh, -deep), new(all, top + SignHigh + 0.06f, -0.05f), StoreKindOf.Paint, StorePaint.White, 0.6f, 0.9f, "lrtb");
        // Each section has its sign above it, in the middle of its bays.
        for (var bay = 0; bay < face.Bays;)
        {
            var to = bay;
            while (to < face.Bays && face.Sections[to] == face.Sections[bay]) to++;
            Mesh.Box(f, new(bay * StorePlan.BayWide, top, -0.05f), new(to * StorePlan.BayWide, top + SignHigh + 0.06f, -0.02f), StoreKindOf.Paint, StorePaint.Teal, 0.95f, 1);
            if (face.Sections[bay] >= 0)
            {
                // A long section says its name more than once.
                var times = Math.Max(1, (to - bay) / 3);
                for (var i = 0; i < times; i++) Sign(f.At((bay + (to - bay) * (i + 0.5f) / times) * StorePlan.BayWide, top + SignHigh / 2 + 0.03f, 0.005f), face.Along, face.Out, SignWide, FirstSign + face.Sections[bay], 0.025f);
            }
            bay = to;
        }
        if (face.Wall) return;
        var (a, b) = (f.At(0, 0, -deep - 0.03f), f.At(all, top + SignHigh, -deep + 0.03f));
        Solid.Add((Vector3.Min(a, b), Vector3.Max(a, b)));
        if (face.Out.Z < 0.5f) return;
        // A display before the entrance is seen from behind too.
        Mesh.Box(f, new(0, 0, -deep - 0.03f), new(all, top + SignHigh + 0.06f, -deep), StoreKindOf.Paint, StorePaint.Teal, 0.6f, 1, "lrtk");
        for (var bay = 0; bay < face.Bays; bay++)
        {
            const float w = 1.05f;
            Framed(f.At((bay + 0.5f) * StorePlan.BayWide + w / 2, 0.30f, -deep - 0.03f), -face.Along, w);
        }
    }

    /// <summary>A poster in a frame, from its lower left corner.</summary>
    private void Framed(Vector3 corner, Vector3 along, float wide)
    {
        const float edge = 0.03f;
        var (high, @out) = (wide * 1.5f, Vector3.Cross(along, Vector3.UnitY));
        var f = new StoreFrame(corner, along, @out);
        Mesh.Box(f, new(-edge, -edge, 0), new(wide + edge, high + edge, 0.022f), StoreKindOf.Polished, StorePaint.Black, sides: "lrtbf");
        Mesh.Quad(f.At(0, 0, 0.0235f), along * wide, new(0, high, 0), StoreKindOf.Poster, slice: Poster());
    }

    /// <summary>Both ends of the shelves in the room.</summary>
    private void Ends()
    {
        const float half = StorePlan.Deep / 2, thick = 0.03f, top = StorePlan.ShelfHigh + SignHigh + 0.06f, wide = 0.50f;
        for (var i = 0; i < _plan.Islands; i++)
        {
            var x = StorePlan.WallDeep + StorePlan.Aisle + half + i * (StorePlan.Aisle + StorePlan.Deep);
            foreach (var (z, way) in new[] { (_plan.IslandsFrom, -1), (_plan.IslandsTo, 1) })
            {
                Mesh.Box(new(x - half, 0, way > 0 ? z : z - thick), new(x + half, top, way > 0 ? z + thick : z), StoreKindOf.Paint, StorePaint.Teal, 0.6f, 1);
                Mesh.Box(new(x - half - 0.004f, 0.10f, way > 0 ? z - 0.002f : z - thick - 0.004f), new(x + half + 0.004f, 0.13f, way > 0 ? z + thick + 0.004f : z + 0.002f), StoreKindOf.Polished, StorePaint.Gold);
                Framed(new(x - way * wide / 2, 0.86f, z + way * thick), new(way, 0, 0), wide);
                Mesh.Quad(way > 0 ? new(x - half, 0.002f, z + 0.35f) : new(x + half, 0.002f, z - 0.35f), new(way * 2 * half, 0, 0), new(0, 0, way * -0.35f), StoreKindOf.Carpet, low: 1, high: 0.45f);
            }
        }
    }

    /// <summary>Signs that hang above both ends of each aisle and say what is on its two sides.</summary>
    private void Aisles()
    {
        // The sides of the shelves in order: that of the left wall, then both of each shelf in the room, and that of the right wall.
        var sides = _plan.Faces.Where(f => Math.Abs(f.Out.X) > 0.5f).ToList();
        for (var aisle = 0; aisle * 2 + 1 < sides.Count; aisle++)
        {
            var x = StorePlan.WallDeep + StorePlan.Aisle / 2 + aisle * (StorePlan.Aisle + StorePlan.Deep);
            foreach (var (z, way) in new[] { (_plan.IslandsTo - 0.15f, 1), (_plan.IslandsFrom + 0.15f, -1) })
            {
                // The first section of each side that one comes to from here.
                var near = new[] { sides[aisle * 2], sides[aisle * 2 + 1] }.Select(f => (f.Along.Z * way > 0 ? f.Sections.AsEnumerable().Reverse() : f.Sections).FirstOrDefault(s => s >= 0, -1)).Where(s => s >= 0).Distinct().ToList();
                for (var i = 0; i < near.Count; i++)
                {
                    var y = 2.93f - i * 0.32f;
                    Sign(new(x, y, z), new(way, 0, 0), new(0, 0, way), 1.2f, FirstSign + near[i], 0.03f, true);
                }
                if (near.Count > 0) foreach (var s in new[] { -0.45f, 0.45f }) Mesh.Tube(new(x + s, 3.08f, z - way * 0.015f), new(x + s, StorePlan.High, z - way * 0.015f), 0.004f, StoreKindOf.Paint, StorePaint.Steel);
            }
        }
    }

    private void Counter()
    {
        var (at, half) = _plan.Counter;
        var (min, max) = (new Vector3(at.X - half.X, 0, at.Z - half.Z), new Vector3(at.X + half.X, half.Y * 2, at.Z + half.Z));
        Mesh.Quad(new(min.X - 0.35f, 0.003f, max.Z), new(0.35f, 0, 0), new(0, 0, min.Z - max.Z), StoreKindOf.Carpet, low: 0.8f, high: 0.6f);
        Mesh.Box(min, max with { Y = max.Y - 0.05f }, StoreKindOf.Paint, StorePaint.Teal, 0.55f, 1);
        Mesh.Box(new(min.X - 0.012f, 0.62f, min.Z - 0.012f), new(max.X, 0.70f, max.Z + 0.012f), StoreKindOf.Polished, StorePaint.Gold, sides: "lkftb");
        Mesh.Box(new(min.X - 0.012f, 0.55f, min.Z - 0.012f), new(max.X, 0.58f, max.Z + 0.012f), StoreKindOf.Polished, StorePaint.Coral, sides: "lkftb");
        Mesh.Box(new(min.X - 0.012f, 0, min.Z - 0.012f), new(max.X, 0.10f, max.Z + 0.012f), StoreKindOf.Paint, StorePaint.Black, sides: "lkf");
        Mesh.Box(new(min.X - 0.05f, max.Y - 0.05f, min.Z - 0.05f), new(max.X + 0.02f, max.Y, max.Z + 0.05f), StoreKindOf.Wood, StorePaint.Brown);
        Solid.Add((min, max));
        var top = max.Y;
        // The till, a stack of returned tapes, and a bell.
        var till = new Vector3(at.X, top, at.Z - 0.55f);
        Mesh.Box(till + new Vector3(-0.18f, 0, -0.2f), till + new Vector3(0.20f, 0.10f, 0.2f), StoreKindOf.Paint, StorePaint.Grey, 0.7f, 1);
        Mesh.Box(till + new Vector3(0.02f, 0.10f, -0.17f), till + new Vector3(0.18f, 0.34f, 0.17f), StoreKindOf.Paint, StorePaint.Grey, 0.8f, 1);
        Mesh.Quad(till + new Vector3(0.018f, 0.24f, -0.12f), new(0, 0, 0.24f), new(0, 0.07f, 0), StoreKindOf.Neon, StorePaint.Green);
        StorePaint[] sleeves = [StorePaint.Red, StorePaint.Black, StorePaint.Cream, StorePaint.Violet, StorePaint.Black, StorePaint.Coral];
        for (var i = 0; i < sleeves.Length; i++)
        {
            var (y, shift) = (top + i * 0.026f, (i * 37 % 11 - 5) * 0.004f);
            Mesh.Box(new(at.X - 0.10f + shift, y, at.Z + 0.10f - shift), new(at.X + 0.09f + shift, y + 0.025f, at.Z + 0.20f - shift + 0.01f), StoreKindOf.Polished, sleeves[i], i == 0 ? 0.6f : 1, 1);
        }
        // A television that plays something, and the sign on the wall behind.
        var tv = new Vector3(at.X + 0.05f, top, at.Z + 0.85f);
        Mesh.Box(tv + new Vector3(-0.20f, 0, -0.27f), tv + new Vector3(0.22f, 0.44f, 0.27f), StoreKindOf.Polished, StorePaint.Black, 0.7f, 1);
        Mesh.Quad(tv + new Vector3(-0.202f, 0.06f, -0.22f), new(0, 0, 0.44f), new(0, 0.33f, 0), StoreKindOf.Screen, slice: 0);
        Sign(new(_plan.Wide - 0.06f, 2.12f, at.Z), Vector3.UnitZ, -Vector3.UnitX, 1.9f, CounterSign);
        Solid.Add((new(_plan.Wide - 0.45f, 0, at.Z - 1.3f), new(_plan.Wide, 0.9f, at.Z + 1.3f)));
        Mesh.Box(new(_plan.Wide - 0.45f, 0, at.Z - 1.3f), new(_plan.Wide, 0.9f, at.Z + 1.3f), StoreKindOf.Paint, StorePaint.Cream, 0.5f, 1, "lfkt");
        // Tapes that came back stand on the board behind the counter.
        for (var i = 0; i < 38; i++)
        {
            if (i % 13 == 12) continue;
            var z = at.Z - 1.2f + i * 0.058f;
            var h = 0.19f + i * 29 % 7 * 0.004f;
            Mesh.Box(new(_plan.Wide - 0.30f, 0.9f, z), new(_plan.Wide - 0.17f, 0.9f + h, z + 0.030f), StoreKindOf.Polished, sleeves[(i * 7 + i / 5) % sleeves.Length], 0.6f, 1, "lfkt");
        }
        // Two televisions hang in the corners at the back.
        foreach (var s in new[] { -1, 1 })
        {
            var x = s < 0 ? 0.42f : _plan.Wide - 0.42f;
            Mesh.Box(new(x - 0.33f, 2.36f, 0.12f), new(x + 0.33f, 2.86f, 0.56f), StoreKindOf.Polished, StorePaint.Black);
            Mesh.Quad(new(x - 0.27f, 2.42f, 0.563f), new(0.54f, 0, 0), new(0, 0.40f, 0), StoreKindOf.Screen, slice: s < 0 ? 1 : 2);
            Mesh.Tube(new(x, 2.86f, 0.3f), new(x, StorePlan.High, 0.3f), 0.02f, StoreKindOf.Paint, StorePaint.Black);
        }
    }

    /// <summary>
    /// The corners of all boxes, with round edges. Each says to which corner of a box it belongs, from -1 to 1, and its normal, and store.hlsl gives it the
    /// size of that box. The sides are 1 the front, which looks to +z, 2 the back, 3 the one at the left with the name, 4 the one at the right, 5 the top and 6 the bottom.
    /// </summary>
    /// <param name="fine">In how many steps an edge is round, up to where the next side begins.</param>
    public static StoreMesh Case(int fine)
    {
        var m = new StoreMesh();
        // From the middle of one edge to the middle of the opposite one.
        var steps = new List<(int Side, float Lean)>();
        for (var i = fine; i >= 0; i--) steps.Add((-1, -MathF.Tan(MathF.PI / 4 * i / fine)));
        for (var i = 0; i <= fine; i++) steps.Add((1, MathF.Tan(MathF.PI / 4 * i / fine)));
        foreach (var (part, n, right, up) in new[]
        {
            (1, Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY), (2, -Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY), (3, -Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
            (4, Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY), (5, Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ), (6, -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ),
        })
        {
            var first = m.Points.Count;
            foreach (var v in steps) foreach (var u in steps) m.Points.Add(new(n + right * u.Side + up * v.Side, Vector3.Normalize(n + right * u.Lean + up * v.Lean), default, (byte)part, 0, 255, 0));
            for (var y = 0; y < steps.Count - 1; y++)
                for (var x = 0; x < steps.Count - 1; x++)
                {
                    var i = first + y * steps.Count + x;
                    m.Corners.AddRange([i, i + 1, i + steps.Count + 1, i, i + steps.Count + 1, i + steps.Count]);
                }
        }
        return m;
    }
}
