using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>What a piece of paper in Paper valley is. The same order as in the function Thing of valley.hlsl.</summary>
internal enum Paper { Tree, House, Person, Dog, Sheep, Mill, Arches, Train, Bridge, Rail, Boat, Balloon, Kite, Crane, Lantern, Small }
/// <summary>What the small ones are, in the order of the function thing there.</summary>
internal enum Small { Barrow, Toy, Light, Bicycle, Snowman, Ball, Rope, Blanket, Fire, Rod, Washing, Hoe, Swing, Bench, Heart, Sled, Guitar, Staff }

/// <summary>One piece of paper: Piece in valley.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PaperPiece { public Vector4 At, How, Pose, Room; }

/// <summary>
/// Who and what is in Paper valley at a moment: houses, trees, people on their way, a train, balloons. Everything stands on the hills as valley.hlsl draws them, and is as
/// large as where its feet are says. Places are as there: the height goes from 0 at the top to 1, and x is 0 in the middle.
/// </summary>
internal sealed class ValleyScene
{
    public const int Most = 1024;
    private const float Tau = MathF.Tau, Wide = 1.90f; // So wide is the valley. On wider screens it goes on with another one.
    internal const float Track = 0.548f; // How high the trains go.
    private const float Air = 9;

    private readonly PaperPiece[] _all = new PaperPiece[Most];
    private readonly double[] _order = new double[Most];
    private int _count;
    private readonly List<PaperPiece> _trees = [];
    private float _treesFor;
    private double _t; private float _half, _day, _light, _winter;

    // ---- The land, the same as in valley.hlsl ----

    private static float Noise(float x, float y)
    {
        var (i, j) = (MathF.Floor(x), MathF.Floor(y)); var (f, g) = (x - i, y - j);
        f = f * f * (3 - 2 * f); g = g * g * (3 - 2 * g);
        var chance = ThemeChance.All;
        float At(int a, int b) => chance[((int)j + b & 255) * 256 + ((int)i + a & 255)] / 65535f;
        return (At(0, 0) * (1 - f) + At(1, 0) * f) * (1 - g) + (At(0, 1) * (1 - f) + At(1, 1) * f) * g;
    }
    /// <summary>How high the crest of a hill is, 2 to 5 from far to near.</summary>
    internal static float Crest(float x, int hill)
    {
        var s = hill * 13.7f + 2;
        return hill switch
        {
            2 => 0.555f - 0.13f * Noise(x * 1.7f + s, 1) - 0.018f * Noise(x * 7 + s, 2),
            3 => 0.665f - 0.13f * Noise(x * 1.25f + s, 1) - 0.012f * Noise(x * 6 + s, 2),
            4 => 0.785f - 0.11f * Noise(x * 1.15f + s, 1) - 0.010f * Noise(x * 5 + s, 2),
            _ => 0.925f - 0.10f * Noise(x * 1.3f + s, 1),
        };
    }
    private static float Stream(float u, int hill) => (hill == 3 ? 0.175f : 0.215f) + 0.055f * MathF.Sin(u * 34 + hill * 2.2f) + 0.25f * u * (hill == 3 ? 0.5f : -0.6f);
    private static float Road(float x, int hill) => hill == 3 ? 0.040f + 0.010f * MathF.Sin(x * 5.1f + 1) : hill == 4 ? 0.062f + 0.012f * MathF.Sin(x * 4.3f) : 0.030f + 0.006f * MathF.Sin(x * 3.7f);
    /// <summary>How tall somebody is whose feet are at this height of the picture. This is what makes near and far.</summary>
    internal static float Tall(float foot) => 0.083f * (foot - 0.36f);

    // ---- Chance ----

    private static float Hash(double a, double b)
    {
        var h = (ulong)(long)Math.Round(a * 1024) * 0x9E3779B97F4A7C15UL ^ (ulong)(long)Math.Round(b * 1024) * 0xC2B2AE3D27D4EB4FUL;
        h = (h ^ h >> 31) * 0xD6E8FEB86659FD93UL; h = (h ^ h >> 32) * 0xD6E8FEB86659FD93UL;
        return (h >> 40) / 16777216f;
    }
    private static float Smooth(float a, float b, float x) { var u = Math.Clamp((x - a) / (b - a), 0, 1); return u * u * (3 - 2 * u); }
    private static float Sin(double x) => (float)Math.Sin(x % Math.Tau);
    private static float Frac(double x) => (float)(x - Math.Floor(x));

    // ---- Laying it down ----

    /// <param name="order">What is laid down later lies over the rest: by hill, and there by how near the feet are.</param>
    private void Add(Paper what, float hill, float x, float foot, float size, float seed, float way, float own, Vector4 pose, Vector4 room, float order = 0)
    {
        if (_count == Most || size < 0.0008f || x + room.Z * size < -_half - 0.08f || x + room.X * size > _half + 0.08f) return;
        _all[_count] = new() { At = new(x, foot, size, hill), How = new((float)what, seed, way, own), Pose = pose, Room = room };
        _order[_count] = Math.Ceiling(hill) * 100 + (hill % 1 != 0 ? 0 : 10) + (foot + order) * 10 + _count * 1e-7;
        _count++;
    }
    private void Someone(int hill, float x, float foot, float size, float seed, float way, float step, float stride, float arm, float other, bool sits = false, float order = 0) =>
        Add(Paper.Person, hill, x, foot, size, seed, way, sits ? 1 : 0, new(step % Tau, stride, arm, other), new(-0.62f, -0.12f, 0.62f, 1.25f), order);
    private void Thing(Small what, int hill, float x, float foot, float size, float seed, float way, Vector4 pose, Vector4 room, float order = 0) =>
        Add(Paper.Small, hill, x, foot, size, seed, way, (float)what, pose, way < 0 ? new(-room.Z, room.Y, -room.X, room.W) : room, order);

    /// <summary>Puts together what there is at a moment, from the back to the front.</summary>
    /// <param name="half">Half the width of the picture, in its heights.</param>
    public ReadOnlySpan<PaperPiece> At(double seconds, float half, float sun, float season)
    {
        (_t, _half, _count) = (seconds, half, 0);
        _day = Smooth(-5, 12, sun);
        _light = Math.Max(Smooth(1, -11, sun), MathF.Exp(-MathF.Pow((sun - 2) / 7.5f, 2)) * 0.8f);
        var s = (season + 0.32f) % 4; _winter = s is > 2.95f or < 0.05f ? 1 : 0;
        if (_treesFor != half) { Plant(half); _treesFor = half; }
        foreach (var tree in _trees)
        {
            if (_count == Most) break;
            _all[_count] = tree; _order[_count] = Math.Ceiling(tree.At.W) * 100 + (tree.At.W % 1 != 0 ? 0 : 10) + tree.At.Y * 10 + _count * 1e-7; _count++;
        }
        var parts = (int)MathF.Ceiling((half + 0.1f - Wide / 2) / Wide);
        for (var part = -Math.Max(parts, 0); part <= Math.Max(parts, 0); part++) { Houses(part); Acts(part); }
        Railway();
        Water();
        for (var hill = 3; hill < 6; hill++) { Walkers(hill, 0); Walkers(hill, 1); if (hill < 5) Rider(hill); }
        Sky();
        Array.Sort(_order, _all, 0, _count);
        return _all.AsSpan(0, _count);
    }

    // ---- What always stands there ----

    private static bool Open(float x, float at, float down, int hill) => hill switch
    {
        2 => MathF.Abs(x - 0.33f) > 0.03f && MathF.Abs(x + 0.21f) > 0.065f,
        3 => !(x is > -0.72f and < -0.29f) && MathF.Abs(at - Stream(down, 3)) > 0.035f && !(x is > 0.35f and < 0.76f && down > 0.01f) && MathF.Abs(x + 0.10f) > 0.05f && MathF.Abs(down - Road(at, 3)) > 0.010f,
        4 => !(x is > 0.42f and < 0.84f) && !(x is > -0.72f and < -0.28f) && MathF.Abs(at - Stream(down, 4)) > 0.055f && !(x is > -0.80f and < -0.12f && down > 0.01f) && !(down is > 0.035f and < 0.095f) && MathF.Abs(x - 0.13f) > 0.05f,
        _ => !(x is > 0.44f and < 0.72f) && !(x is > -0.82f and < -0.34f) && MathF.Abs(x + 0.10f) > 0.09f,
    };

    /// <summary>The woods. They stand together with room between those, and in more rows on a slope the farther down it goes.</summary>
    private void Plant(float half)
    {
        _trees.Clear();
        foreach (var (hill, middle, rows) in new (int, float, float[])[] { (2, 0.485f, [-1, 0.014f, 0.033f, 0.062f]), (3, 0.600f, [-1, 0.014f, 0.066f, 0.105f]), (4, 0.730f, [-1, 0.016f, 0.122f]), (5, 0.875f, [-1]) })
            for (var r = 0; r < rows.Length; r++)
            {
                var (down, seed) = (rows[r], hill * 10f + r); var back = down < 0; if (back) down = 0;
                var gap = Tall(middle + down) * (hill == 5 ? 2.5f : 1.75f);
                for (var n = (int)(-(half + 0.15f) / gap); n <= (half + 0.15f) / gap; n++)
                {
                    var x = (n + 0.2f + 0.6f * Hash(n, seed)) * gap;
                    if (Noise(x * 3.4f + seed * 5 + 300, seed) + 0.35f * (Hash(n, seed + 0.3) - 0.5f) < (hill == 2 ? 0.40f : hill == 4 && back ? 0.54f : 0.47f) || !Open(x - Wide * MathF.Round(x / Wide), x, down, hill)) continue;
                    var foot = Crest(x, hill) + down + (back ? 0.004f : (Hash(n, seed + 0.6) - 0.5f) * 0.014f);
                    var size = Tall(foot) * (2.4f + 1.7f * Hash(n, seed + 0.7)); var round = Hash(n, seed + 0.8) + 0.5f * Noise(x * 2 + 300, seed + 9) > 0.78f;
                    _trees.Add(new() { At = new(x, foot, size, back ? hill - 0.5f : hill), How = new((float)Paper.Tree, Hash(n, seed + 0.9), 1, round ? 1 : 0), Pose = new(back ? 0 : 1, 0, 0, 0), Room = new(-0.62f, -0.10f, 0.62f, 1.04f) });
                }
            }
    }

    private void House(int part, int hill, float x, float down, float way, uint wall, uint roof, float seed, bool church = false)
    {
        x += part * Wide; var foot = Crest(x, hill) + down;
        // Now and then nobody is at home.
        var there = Hash(Math.Floor(_t / 47 + seed), seed) > 0.12f ? 1 : 0.15f;
        Add(Paper.House, hill, x, foot, Tall(foot), seed, way, 0, new(wall, roof, church ? 1 : 0, there), new(-3.4f, -0.8f, 5.2f, 10), 0);
    }

    private void Houses(int part)
    {
        House(part, 2, 0.33f, 0.012f, 1, 0xC9A27A, 0x7A4A3A, 7); House(part, 2, -0.24f, 0.016f, 1, 0xE6D2B0, 0x9A4A3A, 2); House(part, 2, -0.18f, 0.022f, -1, 0xC98A62, 0x4A6A7A, 3);
        House(part, 3, -0.655f, 0.014f, 1, 0xE6D2B0, 0x3F6A7C, 5); House(part, 3, -0.55f, 0.010f, 1, 0xF2E6D0, 0x7A3A44, 4, true); House(part, 3, -0.44f, 0.016f, -1, 0xD9A06C, 0x5A6C8A, 6); House(part, 3, -0.345f, 0.022f, 1, 0xB5714A, 0x8A3434, 1);
        House(part, 4, 0.58f, 0.022f, 1, 0xC4825A, 0x3F6A5C, 9);
        var x = part * Wide - 0.10f; var foot = Crest(x, 3) + 0.012f;
        Add(Paper.Mill, 3, x, foot, Tall(foot) * 0.95f, 1, 1, 0, new(Frac(-_t * 0.32 / Math.Tau) * Tau, 0, 0, 0), new(-3.6f, -0.5f, 3.6f, 8.4f));
    }

    // ---- What people do ----

    /// <summary>The small things to discover. One or two are there at a time, the rest of the valley is calm.</summary>
    internal enum Act { None, Beds, Shepherd, Washing, Picnic, Angler, Play, Kite, Swing, Bench, Sled, Fire }
    private static readonly Act[] Days = [Act.Beds, Act.Shepherd, Act.Washing, Act.Picnic, Act.Angler, Act.Play, Act.Kite, Act.Swing],
        Winters = [Act.Play, Act.Sled, Act.Shepherd, Act.Angler], Nights = [Act.Fire, Act.Bench, Act.None];
    private const double Next = 45, Stays = 66; // A new one every so many seconds, and how long it stays.
    private Act[] Now => _light > 0.4f ? Nights : _winter > 0 ? Winters : Days;

    /// <summary>Which one is the n-th. All have their turn before one comes again, each time in another order. Of the two right in front only one comes in each round.</summary>
    private static Act Pick(Act[] of, double n, int part)
    {
        var round = Math.Floor(n / of.Length); var at = (int)(n - round * of.Length);
        Act[] Order(double r) => [.. of.OrderBy(a => Hash(r * 31 + (int)a, part + 0.3))];
        var now = Order(round); if (now[0] == Order(round - 1)[^1]) (now[0], now[1]) = (now[1], now[0]);
        return now[at] == Act.Swing && round % 2 == 0 ? Act.Bench : now[at];
    }
    /// <summary>What there is in a part of the valley right now. Size stands up from the ground like a page of a pop-up book, a bit too far first, and folds away again.</summary>
    internal IEnumerable<(Act What, float Size, float Seed)> Shows(int part, double t)
    {
        t += part * 1717.0; var first = Math.Floor(t / Next);
        for (var n = first; (t - n * Next) < Stays; n--)
        {
            var (since, left) = ((float)(t - n * Next), (float)(Stays - t + n * Next));
            var a = Math.Clamp(since / 0.9f, 0, 1) - 1; a = 1 + 2.7f * a * a * a + 1.7f * a * a; var b = Math.Clamp(left / 0.6f, 0, 1);
            yield return (Pick(Now, n, part), Math.Max(a, 0) * b * b, MathF.Floor(Hash(n, part + 0.8) * 90));
        }
    }

    private void Acts(int part)
    {
        var mid = part * Wide; var t = _t;
        (float X, float Foot, float Size) On(int hill, float x, float down) { var f = Crest(mid + x, hill) + down; return (mid + x, f, Tall(f)); }

        // What is always there: the flock, a line for the washing, a swing and a bench.
        for (var k = 0; k < 5; k++)
        {
            var (x, f, s) = On(3, 0.44f + 0.055f * k + 0.02f * Hash(k, 61 + part) + 0.010f * Sin(t * 0.03 + k * 2.3), 0.056f + 0.034f * Hash(k, 62 + part));
            Add(Paper.Sheep, 3, x, f, s * 0.95f, Hash(k, 63), Math.Cos(t * 0.03 + k * 2.3) > 0 ? 1 : -1, 0, new(Smooth(-0.2f, 0.3f, Sin(t * 0.13 + k * 9)), 0, 0, 0), new(-0.6f, -0.12f, 0.6f, 0.75f));
        }
        if (_day > 0.4f && _winter == 0) { var (x, f, s) = On(4, 0.75f, 0.034f); Thing(Small.Washing, 4, x, f, s, 0, 1, default, new(-1.7f, -0.1f, 1.7f, 1.45f)); }
        { var (x, f, s) = On(5, 0.57f, 0.012f); Thing(Small.Bench, 5, x, f, s, 0, 1, default, new(-2, -0.4f, 2, 0.75f), -0.001f); }
        var swings = 0f;

        foreach (var (what, size, seed) in Shows(part, t))
        {
            (float X, float Foot, float Size) At(int hill, float x, float down) { var a = On(hill, x, down); return (a.X, a.Foot, a.Size * size); }
            switch (what)
            {
                case Act.Beds: Work(At(3, -0.52f, 0.072f), 3, 0.1f, 1); Work(At(3, -0.43f, 0.086f), 3, 0.55f, -1); break;
                case Act.Shepherd:
                {
                    var (x, f, s) = At(3, 0.395f, 0.074f);
                    Thing(Small.Staff, 3, x, f, s, 0, 1, default, new(0.2f, -0.1f, 0.4f, 1.2f)); Someone(3, x, f, s, 140 + part, 1, 0, 0, 1.15f, 0.1f);
                    (x, f, s) = At(3, 0.55f + 0.15f * Sin(t * 0.24), 0.101f); Dog(3, x, f, s, Math.Cos(t * 0.24) > 0 ? 1 : -1, (float)(t * 9 % Math.Tau), 0.7f);
                    break;
                }
                case Act.Washing: { var (x, f, s) = At(4, 0.75f, 0.034f); Someone(4, x + 1.95f * Tall(f), f, s, 81, -1, 0, 0, 2.1f + 0.3f * Sin(t * 1.4), 1.7f); break; }
                case Act.Picnic: case Act.Fire: Rest(At(4, -0.70f, 0.100f), part, what == Act.Fire); break;
                case Act.Angler: Angler(At(4, 0.105f, 0.030f)); break;
                case Act.Play: Play(At(4, -0.335f, 0.098f), seed); break;
                case Act.Kite: Kite(At(4, -0.14f, 0.100f), size); break;
                case Act.Sled: Sled(mid - 0.12f, size); break;
                case Act.Bench: Bench(On(5, 0.57f, 0.012f), size, seed); break;
                case Act.Swing: swings = Math.Max(swings, size); break;
            }
        }
        {
            var (x, f, s) = On(5, -0.48f, 0.010f); var a = (0.03f + 0.42f * Math.Min(swings, 1)) * Sin(t * 1.6); var push = Smooth(-0.3f, -1, Sin(t * 1.6)); var u = s * swings;
            Thing(Small.Swing, 5, x, f, s, 0, 1, new(a, 0, 0, 0), new(-2.6f, -0.5f, 2.2f, 4.8f), -0.001f);
            if (swings > 0)
            {
                Someone(5, x + (0.72f + MathF.Sin(a) * 1.95f) * s, f - (2.42f - MathF.Cos(a) * 1.95f - 0.17f) * s, u * 0.78f, 101 + part, 1, 0, 0, 1.9f, 1.7f, sits: true, order: 0.1f);
                Someone(5, x - 0.55f * s, f + 0.002f, u, 104 + part, 1, 0, 0, 1 + 0.6f * push, 1 + 0.6f * push, order: 0.1f);
            }
        }
    }

    private void Dog(int hill, float x, float foot, float size, float way, float step, float seed) =>
        Add(Paper.Dog, hill, x, foot, size, seed, way, 0, new(step, 0, 0, 0), new(-0.5f, -0.1f, 0.5f, 0.6f));

    /// <summary>Works the ground: up slowly, down fast.</summary>
    private void Work((float X, float Foot, float Size) at, int hill, float seed, float way)
    {
        var u = Frac(_t * 0.42 + seed); var a = u < 0.6f ? Smooth(0, 0.6f, u) : 1 - Smooth(0.6f, 0.85f, u);
        Someone(hill, at.X, at.Foot, at.Size, 90 + seed * 7, way, 0.6f, 0.10f, 1.25f + 0.75f * a, 1 + 0.75f * a);
        Thing(Small.Hoe, hill, at.X, at.Foot, at.Size, 0, way, new(0.30f, 0.55f + 0.32f * a, 0.85f + 0.05f * a, 0.03f + 1.15f * a), new(-0.2f, -0.2f, 1.2f, 1.5f), 0.0001f);
    }

    /// <summary>A blanket with a basket, or a fire with friends around it.</summary>
    private void Rest((float X, float Foot, float Size) at, int part, bool fire)
    {
        var (x, f, s) = at; var t = _t;
        if (fire)
        {
            var sing = 0.18f * Sin(t * 2.2);
            Thing(Small.Fire, 4, x, f, s, 0, 1, new(1, 0, 0, 0), new(-4.5f, -1.5f, 4.5f, 4.5f));
            Someone(4, x - 1.25f * s, f + 0.001f, s, 31 + part, 1, 0, 0, 1 + sing, 1.3f, true); Someone(4, x + 1.25f * s, f + 0.001f, s, 34 + part, -1, 0, 0, 1.6f + sing, 1.2f, true); Someone(4, x - 2.1f * s, f + 0.003f, s * 0.8f, 36 + part, 1, 0, 0, 1.5f - sing, 1, true);
            Thing(Small.Guitar, 4, x + 1.25f * s, f + 0.001f, s, 0, -1, new(Frac(t / 2.2), 0, 0, 0), new(-0.2f, 0.1f, 1.2f, 2.4f), 0.0001f);
        }
        else
        {
            var talk = 0.5f + 0.5f * Sin(t * 0.37);
            Thing(Small.Blanket, 4, x, f, s, 0, 1, default, new(-1.5f, -0.3f, 1.5f, 0.6f), -0.002f);
            Someone(4, x - 0.75f * s, f, s, 51 + part, 1, 0, 0, 0.7f + 1.1f * talk * MathF.Abs(Sin(t * 2.6)), 0.3f, true); Someone(4, x + 0.85f * s, f + 0.001f, s, 54 + part, -1, 0, 0, 0.7f + 1.1f * (1 - talk) * MathF.Abs(Sin(t * 2.9)), 0.3f, true);
        }
    }

    /// <summary>What is played on the meadow, another thing each time. In winter it is often a snowman.</summary>
    private void Play((float X, float Foot, float Size) at, float seed)
    {
        var (x, f, s) = at; var t = _t;
        var game = (int)seed % 3;
        if (_winter > 0 && game == 2)
        {
            Thing(Small.Snowman, 4, x, f, s, 0, 1, default, new(-0.7f, -0.15f, 0.7f, 1.7f));
            Someone(4, x - 0.72f * s, f + 0.001f, s * 0.72f, seed, 1, 0, 0, 1.3f + 0.35f * Sin(t * 5), 1.6f); Someone(4, x + 0.8f * s, f + 0.001f, s * 0.78f, seed + 1, -1, 0, 0, 1.5f, 1.3f + 0.35f * Sin(t * 4));
        }
        else if (game == 0)
        {
            // They throw a ball to each other, higher and lower.
            var u = t / 1.5; var k = Math.Floor(u); var p = Frac(u); var right = k % 2 == 0; var b = right ? -1.45f + 2.9f * p : 1.45f - 2.9f * p;
            var high = 0.85f + (1.1f + Hash(k, 2)) * 4 * p * (1 - p); var h = Smooth(0.30f, 0, Math.Min(p, 1 - p)) * 0.9f; var left = right == p < 0.5f;
            Someone(4, x - 1.75f * s, f, s * 0.80f, seed, 1, (float)(t * 5 % Math.Tau), 0.05f, 1.4f + (left ? h : 0), 1.4f + (left ? h : 0)); Someone(4, x + 1.75f * s, f, s * 0.74f, seed + 1, -1, (float)(t * 5.3 % Math.Tau), 0.05f, 1.4f + (left ? 0 : h), 1.4f + (left ? 0 : h));
            Thing(Small.Ball, 4, x, f, s, 0, 1, new(b, high, 0, 0), new(-1.9f, -0.2f, 1.9f, 3.4f), 0.001f);
        }
        else if (game == 1)
            for (var k = 0; k < 5; k++) // They dance in a ring.
            {
                var a = (float)(t * 0.75 % Math.Tau) + 0.5f * Sin(t * 0.3) + k * Tau / 5; var (y, o) = MathF.SinCos(a); var foot = f + y * 0.30f * s;
                Someone(4, x + o * 1.15f * s, foot - MathF.Abs(Sin(t * 4 + k)) * 0.10f * s, s * (0.9f + 0.05f * y), seed + k, y > 0 ? -1 : 1, (float)(t * 4 % Math.Tau) + k, 0.10f, 1.45f + 0.3f * Sin(t * 4), -1.45f + 0.3f * Sin(t * 4));
            }
        else
        {
            // Two swing a long rope, and one jumps.
            var c = MathF.Cos((float)(t * 4.6 % Math.Tau)); var jump = MathF.Pow((1 - c) / 2, 2) * 0.32f;
            Someone(4, x - 1.35f * s, f, s * 0.9f, seed, 1, 0, 0, 1.4f + 0.25f * c, 0.2f); Someone(4, x + 1.35f * s, f, s * 0.9f, seed + 1, -1, 0, 0, 1.4f + 0.25f * c, 0.2f);
            Someone(4, x, f - jump * s, s * 0.75f, seed + 2, Sin(t * 0.4) > 0 ? 1 : -1, 1.57f, 0.06f, 0.9f, -0.9f);
            Thing(Small.Rope, 4, x, f, s, 0, 1, new(c, 0, 0, 0), new(-1.1f, -0.2f, 1.1f, 1.5f), c < 0 ? 0.001f : -0.001f);
        }
    }

    /// <summary>Two on a bench, or somebody who plays while another one dances.</summary>
    private void Bench((float X, float Foot, float Size) at, float size, float seed)
    {
        var (x, f, s) = at; var t = _t;
        var u = s * size; f += 0.001f;
        if (seed % 2 == 0)
        {
            var first = Frac(t / 7) < 0.5f ? 1 : 0;
            Someone(5, x - 0.40f * s, f, u, seed, 1, 0, 0, 0.6f + first * (0.7f + 0.5f * Sin(t * 4)), 0.5f, true); Someone(5, x + 0.45f * s, f, u, seed + 1, -1, 0, 0, 0.6f + (1 - first) * (0.7f + 0.5f * Sin(t * 4)), 0.5f, true);
            var h = Frac(t / 9) * 9; if (h < 2.6f) Thing(Small.Heart, 5, x + 0.05f * MathF.Sin(h * 4) * s, f - (1.25f + 0.32f * h) * s, u * (h < 0.4f ? h / 0.4f : h > 2.1f ? (2.6f - h) * 2 : 1), 0, 1, default, new(-0.2f, -0.25f, 0.2f, 0.2f), 0.2f);
        }
        else
        {
            var beat = t * 2.6; var o = Sin(beat);
            Someone(5, x - 0.30f * s, f, u, seed, 1, 0, 0, 1.15f + 0.22f * Sin(beat * 4), 1.75f, true); Thing(Small.Guitar, 5, x - 0.30f * s, f, u, 0, 1, new(Frac(t / 2.2), 0, 0, 0), new(-0.2f, 0.1f, 1.2f, 2.4f), 0.0001f);
            Someone(5, x + (1.65f + 0.15f * o) * s, f - 0.10f * MathF.Abs(o) * s, u * 0.95f, seed + 1, Sin(beat * 0.5) > 0 ? 1 : -1, (float)(beat % Math.Tau), 0.15f, 1.9f + 0.6f * o, -1.6f);
        }
    }

    /// <summary>Down the slope on a sled, and up again on foot.</summary>
    private void Sled(float from, float size)
    {
        var u = Frac(_t / 21) * 21; var goes = u < 5.6f; var down = u < 5 ? MathF.Pow(u / 5, 1.6f) : u < 6.5f ? 1 : 1 - Smooth(6.5f, 19.5f, u);
        var x = from + down * 0.20f; var f = Crest(x, 4) + 0.008f + 0.090f * down; var s = Tall(f) * size;
        if (goes) { Thing(Small.Sled, 4, x, f, s, 0, 1, new(0.25f, 0, 0, 0), new(-0.7f, -0.3f, 0.7f, 0.5f), -0.0001f); Someone(4, x - 0.05f * s, f - 0.16f * s, s * 0.85f, 121, 1, 0, 0, 2.4f + 0.2f * Sin(_t * 11), 2.2f + 0.2f * Sin(_t * 11), true); }
        else { Thing(Small.Sled, 4, x + 0.95f * s, f, s, 0, 1, new(0, 1, 0, 0), new(-1.05f, -0.2f, 0.6f, 0.7f), -0.0001f); Someone(4, x, f, s * 0.85f, 121, -1, x / (Tall(f) * 0.15f), u is > 6.5f and < 19 ? 0.17f : 0, 0.5f, -0.8f); }
    }

    private float Lifted(float x, float foot, int hill) => hill == 5 ? foot : foot - Tall(foot) * 0.42f * Smooth(0.045f, 0, MathF.Abs(x - Stream(Road(x, hill), hill))); // The bridge goes up and down.

    /// <summary>Those who walk along a road, each in their own time: some stop for a while and wave. Nobody comes twice.</summary>
    private void Walkers(int hill, int lane)
    {
        var s0 = Tall(Crest(0, hill) + 0.05f); double speed = (lane == 0 ? 1 : -1.22) * s0 * 0.36; var way = lane == 0 ? 1 : -1; var gap = 8.5f * s0 + 0.07f; var seed = hill * 5 + lane * 3;
        var first = Math.Floor((-_half - 0.2 - speed * _t) / gap);
        for (var n = first; n <= first + (2 * _half + 0.6) / gap; n++)
        {
            var (r, r1, r2, r3) = (Hash(n, seed), Hash(n, seed + 0.2), Hash(n, seed + 0.4), Hash(n, seed + 0.6));
            if (r > (hill == 3 ? 0.17f : hill == 4 ? 0.13f : 0.05f)) continue; // Few, and hardly any right in front.
            // From standing still to twice as fast, without coming near the next one.
            var w = 0.16 + 0.10 * r1; var far = Math.Min(Math.Abs(speed) / w * 0.98, gap * 0.16); var u = w * _t + r2 * 40; var slow = 1 + (float)(far * w / Math.Abs(speed) * Math.Cos(u % Math.Tau));
            var x = (float)((n + 0.5 + (r2 - 0.5) * 0.3) * gap + speed * _t + way * far * Math.Sin(u % Math.Tau));
            float Foot(float at) => Lifted(at, Crest(at, hill) + Road(at, hill) + (lane == 0 ? -1 : 1) * (hill == 5 ? 0.007f : 0.004f), hill);
            var foot = Foot(x); var s = Tall(foot); var step = way * x / (s * 0.17f); var stride = 0.17f * Math.Min(slow * 1.6f, 1); var wave = Math.Clamp(1 - slow * 2.2f, 0, 1) * (r3 > 0.35f ? 1 : 0);
            var swing = MathF.Sin(step) * stride * 3.2f; var arm = -swing + (2.55f + 0.35f * Sin(_t * 9) + swing) * wave; var other = swing;
            var kind = Hash(n, seed + 0.8); var who = (float)(n % 900) + seed * 3;
            if (kind < 0.30f) // Together with someone, or a child.
            {
                var child = kind < 0.13f; var size = s * (child ? 0.62f : 0.96f); var x2 = x - way * s * 0.5f; var step2 = way * x2 / (size * 0.17f) + 1;
                Someone(hill, x2, Foot(x2) - 0.001f, size, who + 0.4f, way, step2, stride, MathF.Sin(step2) * stride * 3, -MathF.Sin(step2) * stride * 3);
            }
            else if (kind < 0.52f) { var x2 = x + way * s * 0.75f; Dog(hill, x2, Foot(x2), s, way, step * 1.7f % Tau, r3); }
            else if (kind < 0.66f) { arm = other = 0.75f; Thing(Small.Barrow, hill, x, foot, s, r3, way, default, new(0.1f, -0.1f, 1.1f, 0.8f), -0.0001f); }
            else if (kind < 0.78f && _day > 0.5f) { arm = 1.5f; Thing(Small.Toy, hill, x, foot, s, r3, way, new(0.16f - 0.10f * slow + 0.03f * Sin(_t * 1.7), 1.72f, 0, 0), new(-0.4f, 0.5f, 0.5f, 2.1f), 0.0001f); }
            if (_light > 0.3f) { other = 0.9f; Thing(Small.Light, hill, x, foot, s, 0, way, default, new(-3, -1.2f, 3.4f, 3), 0.0002f); }
            Someone(hill, x, foot, s, who, way, step, stride, arm, other);
        }
    }

    /// <summary>Somebody on a bicycle, now and then.</summary>
    private void Rider(int hill)
    {
        if (_day < 0.3f || _winter > 0) return;
        const float gap = 2.3f; double speed = hill == 3 ? 0.030 : -0.045; var way = speed > 0 ? 1 : -1; var first = Math.Floor((-_half - 0.2 - speed * _t) / gap);
        for (var n = first; n <= first + (2 * _half + 0.6) / gap + 1; n++)
        {
            if (Hash(n, hill + 0.1) > 0.20f) continue;
            var x = (float)((n + 0.2 + 0.6 * Hash(n, hill + 0.3)) * gap + speed * _t); var foot = Lifted(x, Crest(x, hill) + Road(x, hill) + 0.001f, hill); var s = Tall(foot); var spin = x * way / (s * 0.22f);
            Someone(hill, x - 0.10f * way * s, foot - 0.26f * s, s * 0.95f, (float)(n % 900) + hill, way, spin * 0.6f, 0.13f, 1.05f, 1, order: 0.003f);
            Thing(Small.Bicycle, hill, x, foot, s, Hash(n, hill + 0.7), way, new(spin % Tau, 0, 0, 0), new(-0.7f, -0.12f, 0.7f, 0.85f), 0.002f);
        }
    }

    // ---- Trains, boats and what flies ----

    /// <summary>A bridge with high arches between the hills, and a train on it now and then, to one side or the other.</summary>
    private void Railway()
    {
        Add(Paper.Arches, 2.5f, 0, Track, 1, 0, 1, 0, default, new(-_half - 0.07f, -0.13f, _half + 0.07f, 0.004f), -0.1f);
        const float speed = 0.050f, size = 1.32f; var each = (2 * _half + 0.9) / speed + 50; var n = Math.Floor(_t / each); var u = (float)(_t - n * each) - 14 * Hash(n, 77); if (u < 0) return;
        var way = Hash(n, 78) > 0.5f ? 1 : -1; var head = way * (speed * u - _half - 0.1f); var cars = 2 + (int)(Hash(n, 79) * 3);
        var room = 0.042f + cars * 0.040f + 5 * speed / size;
        Add(Paper.Train, 2.5f, head, Track - 0.002f, size, Hash(n, 80), way, cars, new(head / size, speed / size, 0, 0), way > 0 ? new(-room, -0.002f, 0.030f, 0.075f) : new(-0.030f, -0.002f, room, 0.075f), 0.1f);
    }

    /// <summary>A rod in the stream. Sometimes a fish bites.</summary>
    private void Angler((float X, float Foot, float Size) at)
    {
        var u = Frac(_t / 23) * 23; var bite = Smooth(17, 17.5f, u) * Smooth(21.5f, 20.5f, u);
        Someone(4, at.X, at.Foot, at.Size, 71, 1, 0, 0, 1.45f + 0.5f * bite, 1.25f + 0.5f * bite); Thing(Small.Rod, 4, at.X, at.Foot, at.Size, 0, 1, new(bite, 0, 0, 0), new(0.2f, -0.6f, 1.95f, 2), 0.0001f);
    }

    private void Water()
    {
        for (var hill = 3; hill < 5; hill++)
        {
            var x = Stream(Road(Stream(0.05f, hill), hill), hill); var foot = Crest(x, hill) + Road(x, hill) + 0.004f; var s = Tall(foot); var half = 0.045f / s; var room = new Vector4(-half, -0.7f, half, 0.9f);
            Add(Paper.Bridge, hill, x, foot, s, 0, 1, 0, new(half, 0, 0, 0), room, -0.012f); Add(Paper.Rail, hill, x, foot, s, 0, 1, 0, new(half, 0, 0, 0), room, 0.008f);
        }
        // Boats folded from paper go down it.
        for (var k = 0; k < 2; k++)
        {
            var w = _t / 31 + k * 0.5; var n = Math.Floor(w); if (Hash(n, k + 90) > 0.30f) continue;
            var down = 0.012f + Frac(w) * 0.15f; var x = Stream(down, 4) + 0.10f * Sin(_t * 0.9 + k) * down; var foot = Crest(x, 4) + down;
            Add(Paper.Boat, 4, x, foot, Tall(foot) * 0.62f * Smooth(0.012f, 0.022f, down), Hash(n, k + 91), 1, 0, new(0.10f * Sin(_t * 1.6 + k), 0, 0, 0), new(-1.1f, -0.4f, 1.1f, 1.2f), foot < 0.76f && down < 0.066f ? -0.02f : 0);
        }
    }

    /// <summary>A kite over the meadow, not high, which leans into the wind.</summary>
    private void Kite((float X, float Foot, float Size) at, float size)
    {
        var (x, foot, s) = at; s *= 0.86f; var t = _t; var swing = Sin(t * 0.6);
        var hand = new Vector2(x - 0.26f * s, foot - 0.90f * s); var k = new Vector2(-0.17f + 0.02f * Sin(t * 0.21) + 0.012f * swing, 0.235f + 0.012f * Sin(t * 0.29 + 1)) * Math.Min(size, 1);
        Someone(4, x, foot, s, 150, -1, 0, 0, 2.35f + 0.08f * swing, 2.0f + 0.08f * Sin(t * 0.7));
        // The hills go sideways a bit, and the hand with them.
        Add(Paper.Kite, Air, hand.X - 0.060f * Sin(t * 0.045), hand.Y, 1, 0, 1, 0, new(k.X, Math.Max(k.Y, 0.001f), 0.40f + 0.18f * Sin(t * 0.6 + 1), Math.Min(size, 1)), new(k.X - 0.12f, -0.002f, 0.08f, k.Y + 0.05f), 0.5f);
    }

    private void Sky()
    {
        var t = _t;
        // One balloon comes after the other, high over the valley and before the mountains.
        void Balloon(double speed, float size, float high, float roam, double start, float order)
        {
            var all = 2 * _half + 6 * size + 0.05; var u = t * speed / all + start; var n = Math.Floor(u); var way = speed > 0 ? 1 : -1;
            Add(Paper.Balloon, Air, (float)((u - n - 0.5) * all), high + roam * Hash(n, order) + 0.018f * Sin(t * 0.093) + 0.006f * Sin(t * 0.41), size, (float)(n % 900) + order, way, 0, default, new(-1.9f, -2.8f, 1.9f, 1.8f), order);
        }
        Balloon(-0.0105, 0.052f, 0.120f, 0.05f, 0.38, 3);

        // Now and then three cranes folded from paper, far away. Each flight takes another way.
        const double each = 43; var flight = Math.Floor(t / each);
        if (_day > 0.1f && Hash(flight, 21) < 0.15f)
        {
            var u = (float)(t - flight * each); var way = Hash(flight, 19) > 0.5f ? 1 : -1;
            var x = way * (-_half - 0.1f + u * (2 * _half + 0.5f) / (float)each); var y = 0.16f + 0.14f * Hash(flight, 20) - 0.03f * MathF.Sin(u * 0.09f);
            for (var j = 0; j < 3; j++)
            {
                var (row, side) = ((j + 1) / 2, j % 2 == 1 ? 1 : -1);
                Add(Paper.Crane, Air, x - way * 0.040f * row, y + side * 0.018f * row + 0.004f * Sin(t * 0.9 + j), 0.013f, 0, way, j, new(Sin(t * 3.4 - j * 0.8), 0, 0, 0), new(-1.5f, -1.2f, 1.5f, 1.2f), 2);
            }
        }
        // By night lanterns of paper rise from the village.
        var night = Smooth(0.35f, 0.9f, _light) * (1 - _day);
        if (night > 0.02f)
            for (var j = 0; j < 3; j++)
            {
                var w = t / 58 + j / 3.0; var n = Math.Floor(w); var u = Frac(w); var (r, q) = (Hash(n, j + 80), Hash(n, j + 80.5)); if (r > 0.75f) continue;
                Add(Paper.Lantern, Air, -0.50f + (q - 0.5f) * 0.20f + u * (0.35f + 0.4f * r) + 0.012f * Sin(t * 0.5 + j * 2), 0.60f - 0.62f * u, 0.0145f - 0.006f * u, j, 1, Smooth(0, 0.05f, u) * Smooth(1, 0.86f, u) * night, default, new(-8, -8, 8, 8), 4);
            }
    }
}
