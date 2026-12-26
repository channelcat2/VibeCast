using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The light in the store, worked out once for a grid of places: how much comes there from everywhere, and from which side most of it. The lamps in the
/// ceiling are followed one by one, and what the walls, the floor and the shelves give back is guessed from what can be seen from a place.
/// </summary>
internal sealed class StoreLight
{
    public (int X, int Y, int Z) Count { get; }
    public Vector3 Size { get; }
    /// <summary>For red, green and blue: the side it comes from, and how much there is, as half floats.</summary>
    public Half[][] Light { get; }

    private static readonly Vector3 Lamp = new Vector3(1.0f, 0.95f, 0.86f) * 5.2f; // As in store.hlsl.

    public StoreLight(StorePlan plan, StoreBuilding building) : this(new(plan.Wide, StorePlan.High, plan.Long), 0.25f, building.Solid, Ceiling(plan, building.Lamps), Store) { }
    /// <summary>The room where films are watched, with lamps that shine to all sides.</summary>
    public StoreLight(StoreRoom room) : this(StoreRoom.Size, 0.15f, room.Solid, [.. room.Lamps.Select(l => (l.At, l.Light, Vector2.Zero))], Room) { }

    private static List<(Vector3 At, Vector3 Light, Vector2 Half)> Ceiling(StorePlan plan, Vector4 lamps)
    {
        var all = new List<(Vector3, Vector3, Vector2)>();
        for (var z = lamps.Y / 2; z < plan.Long; z += lamps.Y) for (var x = lamps.X / 2; x < plan.Wide; x += lamps.X) all.Add((new(x, StorePlan.High - 0.001f, z), Lamp * (lamps.Z * lamps.W * 4), new(lamps.Z, lamps.W)));
        return all;
    }

    /// <param name="step">From one place to the next, about.</param>
    /// <param name="lamps">Where they are, how strong, and half their size. One without a size shines to all sides, and others only down.</param>
    /// <param name="gives">What the inside gives back: at that place, on that side (0 and 1 are the walls at the left and the right, 2 the floor, 3 the ceiling, 4 the back and 5 the front), or -1 for what stands around.</param>
    private StoreLight(Vector3 space, float step, List<(Vector3 Min, Vector3 Max)> stands, List<(Vector3 At, Vector3 Light, Vector2 Half)> lamps, Func<int, Vector3, Vector3> gives)
    {
        Size = space;
        Count = ((int)MathF.Ceiling(Size.X / step * 1.04f), (int)MathF.Ceiling(Size.Y / step * 0.96f), (int)MathF.Ceiling(Size.Z / step * 1.04f));
        var (nx, ny, nz) = Count;
        Light = [new Half[nx * ny * nz * 4], new Half[nx * ny * nz * 4], new Half[nx * ny * nz * 4]];
        var solid = stands.ToArray();
        // Even over the whole sphere.
        var ways = Enumerable.Range(0, 72).Select(i => { var y = 1 - (i + 0.5f) / 36; var (s, c) = MathF.SinCos(i * 2.39996f); var r = MathF.Sqrt(1 - y * y); return new Vector3(c * r, y, s * r); }).ToArray();
        var light = Light;
        Parallel.For(0, nz, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, iz =>
        {
            for (var iy = 0; iy < ny; iy++) for (var ix = 0; ix < nx; ix++)
            {
                var at = new Vector3((ix + 0.5f) / nx, (iy + 0.5f) / ny, (iz + 0.5f) / nz) * Size;
                var (all, r, g, b) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
                void Add(Vector3 way, Vector3 much) { all += much; r += way * much.X * 3; g += way * much.Y * 3; b += way * much.Z * 3; }
                foreach (var (lamp, much, half) in lamps)
                {
                    if (Vector3.DistanceSquared(lamp, at) > 90) continue;
                    // Two halves of each, so that shadows have soft edges.
                    foreach (var side in stackalloc[] { -0.5f, 0.5f })
                    {
                        var to = lamp + (half == Vector2.Zero ? new Vector3(side, side, side) * 0.08f : new(side * half.X, 0, side * half.Y * 0.5f)) - at;
                        var far = to.Length();
                        var way = to / Math.Max(far, 1e-3f);
                        if (!Free(solid, at, way, far)) continue;
                        Add(way, much * (0.5f * (half == Vector2.Zero ? 0.5f : Math.Max(0, way.Y)) / (far * far + 0.12f) / (4 * MathF.PI)));
                    }
                }
                foreach (var way in ways) Add(way, Back(solid, at, way, gives) / ways.Length);
                var i = (iz * ny + iy) * nx + ix;
                void Put(Half[] to, Vector3 side, float much) { (to[i * 4], to[i * 4 + 1], to[i * 4 + 2], to[i * 4 + 3]) = ((Half)side.X, (Half)side.Y, (Half)side.Z, (Half)much); }
                Put(light[0], r, all.X);
                Put(light[1], g, all.Y);
                Put(light[2], b, all.Z);
            }
        });
    }

    /// <summary>What the surface gives back that is seen from there in this direction.</summary>
    private Vector3 Back((Vector3, Vector3)[] solid, Vector3 at, Vector3 way, Func<int, Vector3, Vector3> gives)
    {
        var far = float.MaxValue;
        var side = 0;
        void Wall(float from, float d, float min, float max, int number) { if (Math.Abs(d) < 1e-5f) return; var t = ((d > 0 ? max : min) - from) / d; if (t < far) (far, side) = (t, number + (d > 0 ? 1 : 0)); }
        Wall(at.X, way.X, 0, Size.X, 0);
        Wall(at.Y, way.Y, 0, Size.Y, 2);
        Wall(at.Z, way.Z, 0, Size.Z, 4);
        return gives(Free(solid, at, way, far) ? side : -1, at + way * far);
    }

    private static Vector3 Store(int side, Vector3 at) => side switch
    {
        -1 => new(0.17f, 0.16f, 0.15f), // Boxes of all colours.
        2 => new(0.13f, 0.10f, 0.13f), // Carpet.
        3 => new(0.26f, 0.25f, 0.23f),
        5 => new(0.06f, 0.05f, 0.07f), // The windows, with the night behind them.
        _ => at.Y > 1.95f ? new(0.34f, 0.29f, 0.22f) : new(0.17f, 0.16f, 0.15f), // The wall, and the shelves before it.
    };

    private static Vector3 Room(int side, Vector3 at) => side switch
    {
        2 => new(0.050f, 0.028f, 0.018f),
        3 => new(0.090f, 0.066f, 0.045f),
        _ => new(0.055f, 0.036f, 0.030f),
    };

    private static bool Free((Vector3 Min, Vector3 Max)[] solid, Vector3 at, Vector3 way, float far)
    {
        foreach (var (min, max) in solid)
        {
            var (a, b) = ((min - at) / way, (max - at) / way);
            var (near, end) = (Vector3.Min(a, b), Vector3.Max(a, b));
            var (from, to) = (Math.Max(near.X, Math.Max(near.Y, near.Z)), Math.Min(end.X, Math.Min(end.Y, end.Z)));
            if (from < to && to > 0 && from < far - 0.01f) return false;
        }
        return true;
    }
}
