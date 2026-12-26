using System.IO;
using System.Numerics;

namespace VibeCast;

/// <summary>
/// Who is out in Holiday town: people on their way through it or at the stalls, children around the snowman, dogs, skaters on the frozen pond, ducks when it is
/// open, birds, and the cable car. Where each of them is follows from the time alone, so nothing is kept from picture to picture. The program of the theme draws them,
/// see Place and Thing in holidays.hlsl. Metres, as in tools/HolidayTown/town.py: x to the right, y away from the camera, z up.
/// </summary>
internal static class TownLife
{
    public enum Kind { Walks, Stands, Skates, Dog, Cabin, Duck, Bird }

    /// <summary>Most of them at once. ThemePainter has room for some more.</summary>
    public const int Most = 72;

    // ---- Where they can go ----

    /// <summary>A way through the town, with its corners rounded. Doors: it begins or ends at one, so they come out of it or go in.</summary>
    internal sealed class Way
    {
        private const float Step = 0.25f;
        private readonly Vector2[] _at;
        public readonly bool FromDoor, ToDoor;
        public float Length => (_at.Length - 1) * Step;

        public Way(bool from, bool to, params (float X, float Y)[] points)
        {
            (FromDoor, ToDoor) = (from, to);
            var p = points.Select(q => new Vector2(q.X, q.Y)).ToArray();
            var fine = new List<Vector2>();
            for (var i = 0; i + 1 < p.Length; i++)
                for (var k = 0; k < 40; k++) fine.Add(Round(p[Math.Max(i - 1, 0)], p[i], p[i + 1], p[Math.Min(i + 2, p.Length - 1)], k / 40f));
            fine.Add(p[^1]);
            // The same distance from each to the next.
            var even = new List<Vector2> { fine[0] };
            var left = Step;
            for (var i = 0; i + 1 < fine.Count; i++)
            {
                var (a, b) = (fine[i], fine[i + 1]);
                var d = Vector2.Distance(a, b);
                while (d >= left && d > 0) { a = Vector2.Lerp(a, b, left / d); d -= left; left = Step; even.Add(a); }
                left -= d;
            }
            _at = [.. even];
        }

        /// <summary>From b to c in a bow that also fits a and d.</summary>
        private static Vector2 Round(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float u) => 0.5f * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u * u * u);

        public Vector2 At(float s)
        {
            s = Math.Clamp(s / Step, 0, _at.Length - 1.001f);
            var i = (int)s;
            return Vector2.Lerp(_at[i], _at[i + 1], s - i);
        }
        /// <summary>Which way it goes there, without a jerk where it turns.</summary>
        public Vector2 Ahead(float s)
        {
            var d = At(s + 0.6f) - At(s - 0.6f);
            return d.LengthSquared() < 1e-6f ? Vector2.UnitX : Vector2.Normalize(d);
        }
    }

    /// <summary>They stay clear of lamps, stalls, trees, the pond and the fences; TownLifeTests checks that.</summary>
    internal static readonly Way[] Ways =
    [
        new(false, false, (-4.6f, 34), (-4.6f, 39), (-3.9f, 45), (-3.4f, 50), (-2.6f, 55), (-1.2f, 60.5f), (0.4f, 66), (1.6f, 72), (1.9f, 78), (1.3f, 84), (0.2f, 91), (0.5f, 98)), // Up the street to the church.
        new(false, true, (-1.9f, 34), (-2.2f, 40), (-2.6f, 46), (-2.0f, 53), (-1.7f, 58), (-2.4f, 64), (-4.8f, 67.6f), (-7.0f, 69), (-7.6f, 70)), // To the house with three floors.
        new(false, false, (-34, 53.5f), (-24, 53.8f), (-16, 53.6f), (-9.5f, 53.8f), (-5, 55.2f), (-0.5f, 57.4f), (3, 59.4f), (8.6f, 57.4f), (13.4f, 56.3f), (18.6f, 56.3f), (21.6f, 56.0f), (24.8f, 56.6f), (30, 57.8f), (38, 58.4f)), // From one side to the other, past the snowman and the tree.
        new(false, false, (-36, 50.8f), (-26, 50.6f), (-16, 50.6f), (-9, 50.6f), (-3.8f, 49.6f), (-1.6f, 44), (-0.8f, 38), (-0.6f, 33)),
        new(true, false, (0.5f, 98), (0.6f, 90), (1.9f, 82), (2.6f, 75), (1.6f, 70), (0.6f, 64), (1.4f, 59.8f), (4.2f, 59.2f), (8.8f, 57), (14, 56.2f), (19, 57), (22.4f, 56.4f), (27, 57.6f), (38, 59)),
        new(true, false, (-17.6f, 61.2f), (-17.4f, 58), (-13.6f, 55), (-8, 55.8f), (-3.6f, 57.8f), (-0.6f, 63), (0.4f, 70), (0.9f, 78), (0.5f, 86), (0.2f, 98)),
        new(false, true, (38, 56.8f), (29, 56.9f), (25, 58.6f), (24.9f, 60.6f), (26.3f, 63.5f), (25.6f, 67.4f), (25.3f, 69)),
        new(false, false, (6, 33), (3.6f, 37), (0.2f, 42), (-1, 47), (-1.6f, 53), (-0.6f, 57.4f), (2.2f, 61), (2.4f, 66), (1.8f, 72), (1.7f, 80), (0.6f, 88), (0.5f, 98)),
        new(false, false, (-15.5f, 33), (-12.6f, 37), (-10, 42.5f), (-5, 44), (-1.4f, 41), (4, 38.5f), (12, 38), (22, 38.6f), (32, 40)), // Along the front.
    ];
    /// <summary>Where one stands at a stall, looking at it, and where somebody sells.</summary>
    internal static readonly (float X, float Y, float LooksX, float LooksY)[] Stands =
    [
        (-8.9f, 60.0f, -9.4f, 62.2f), (-8.0f, 60.6f, -9.0f, 62.2f), (6.0f, 61.1f, 5.3f, 63.3f), (6.9f, 61.6f, 5.6f, 63.2f), (19.1f, 63.2f, 20.0f, 65.6f), (21.7f, 60.8f, 23.0f, 62.4f), (21.1f, 61.6f, 22.8f, 62.6f),
    ];
    private static readonly (float X, float Y, float Turned)[] Sellers = [(5.2f, 63.4f, 0.5f), (7.6f, 68.0f, 0.25f), (20.0f, 65.6f, -0.35f), (23.2f, 62.6f, -0.6f), (-9.5f, 62.2f, 0.35f)];
    /// <summary>Middle and size of the pond. Its shore is not quite even.</summary>
    internal static readonly Vector4 Pond = new(13.0f, 50.5f, 12.5f, 4.6f);
    private const float Water = -0.42f;

    // ---- How high the ground is ----

    /// <summary>tools/HolidayTown/life.py makes it.</summary>
    internal static Func<Stream> Land { get; set; } = () => typeof(TownLife).Assembly.GetManifestResourceStream("themes/town-ground.bin") ?? throw new FileNotFoundException("town-ground.bin");
    private const int GroundWide = 81, GroundDeep = 74;
    private static readonly Lazy<short[]> Heights = new(() =>
    {
        using var s = Land();
        var bytes = new byte[GroundWide * GroundDeep * 4];
        s.ReadExactly(bytes);
        var all = new short[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, all, 0, bytes.Length);
        return all;
    });
    internal static float Ground(Vector2 p, bool snow)
    {
        float x = Math.Clamp(p.X + 40, 0, GroundWide - 1.01f), y = Math.Clamp(p.Y - 34, 0, GroundDeep - 1.01f);
        int i = (int)x, j = (int)y, k = (snow ? 0 : GroundWide * GroundDeep) + j * GroundWide + i;
        var h = Heights.Value;
        return float.Lerp(float.Lerp(h[k], h[k + 1], x - i), float.Lerp(h[k + GroundWide], h[k + GroundWide + 1], x - i), y - j) / 100;
    }

    // ---- What they wear ----

    // The colours of the houses: bricks, shutters, plaster, timber and slate.
    private static readonly uint[] Coats = [0x9A4A3C, 0x3E6249, 0xB98A48, 0x6F4E38, 0x556E88, 0x7C4450, 0x8B8782, 0xB5633F, 0x7E8C6C, 0x5F7596, 0xA33B34, 0xC4AE8A];
    private static readonly uint[] Shirts = [0x7F97AE, 0xB56A54, 0xC79C5C, 0x7F9673, 0xA3626C, 0x5E7FA0, 0xD3C4A6, 0x8E7FA3, 0xB24A40, 0x5C8478, 0xC98C74, 0x4F7257];
    private static Vector3 Rgb(uint c)
    {
        static float F(uint v) => MathF.Pow((v & 255) / 255f, 2.2f);
        return new(F(c >> 16), F(c >> 8), F(c));
    }

    /// <summary>By chance from 0 to 1, always the same for the same numbers.</summary>
    internal static float Chance(int a, int b, int c)
    {
        var h = (uint)a * 0x9E3779B1 ^ (uint)b * 0x85EBCA77 ^ (uint)c * 0xC2B2AE3D;
        h = (h ^ h >> 15) * 0x2C1B3C6D; h = (h ^ h >> 12) * 0x297A2D39; h ^= h >> 15;
        return h / 4294967296f;
    }

    private static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    /// <summary>How far one has come who starts to walk at 0 and needs a second to be at full speed: what Smooth adds up to.</summary>
    private static float Begun(float x) => x <= 0 ? 0 : x >= 1 ? x - 0.5f : x * x * x - x * x * x * x / 2;

    /// <summary>How far one comes with a left and a right step: 2 * Half / Rest in holidays.hlsl.</summary>
    private const float Steps = 2 * 0.29f / 0.62f;

    private struct Somebody { public Vector3 At; public float Heading, Phase, Gait, Size, Style, Alpha; public Kind Kind; public Vector3 Coat; public float Holds; public float Far; }

    /// <summary>Everybody at this moment, those far away first. Returns how many there are.</summary>
    /// <param name="day">The number of the holiday, or 0.</param>
    /// <param name="season">From 0 to 4, 0 is the first day of spring.</param>
    public static int Fill(Span<Vector4> things, double t, int day, float season, float hour, bool low = false)
    {
        if (day == 0) day = 10 + Math.Clamp((int)season, 0, 3);
        var snow = day is 1 or 9 or 13;
        var warm = day is 4 or 5 or 6 or 10 or 11;
        var light = day is 4 or 5 or 10 or 12;
        // Late at night most are asleep, but not on New Year's Eve.
        var awake = day == 1 || light ? 1 : 1 - 0.8f * Smooth(22.5f, 24.5f, hour < 12 ? hour + 24 : hour) * (1 - Smooth(5, 7, hour < 12 ? hour : 0));
        var all = new Somebody[Most];
        var n = 0;

        void Add(Somebody s)
        {
            if (n == Most || s.Alpha <= 0) return;
            s.Far = Vector3.Distance(s.At, new(0, 0, 12));
            all[n++] = s;
        }
        Somebody Dressed(int who, int when, bool child)
        {
            float C(int k) => Chance(who, when, k);
            var coat = Rgb((warm ? Shirts : Coats)[(int)(C(20) * 11.99f)]);
            if (day == 2 && C(24) < 0.55f) coat = Rgb(0xA8362C);
            if (day == 4 && C(24) < 0.6f) coat = Rgb(C(25) < 0.5f ? 0x4C8A57u : 0x35694Au);
            if (day == 3 && C(24) < 0.4f) coat = Rgb(0xB4505E);
            return new() { Coat = coat, Style = C(22), Size = child ? 0.62f + 0.14f * C(23) : 0.94f + 0.13f * C(23), Alpha = 1 };
        }

        // ---- On their way ----
        var slots = low ? 11 : 19;
        for (var i = 0; i < slots; i++)
        {
            var every = 135 + 50 * Chance(i, 1, 0); // Longer than the longest way takes.
            var u0 = (t + 10000 * Chance(i, 2, 0)) / every;
            var when = (int)Math.Floor(u0);
            var u = (float)(u0 - when) * every;
            float C(int k) => Chance(i + 100, when, k);
            if (C(0) > awake * 0.92f) continue;
            var way = Ways[(int)(C(1) * Ways.Length * 0.9999f)];
            var back = C(2) < 0.5f;
            var child = C(3) < 0.14f;
            var pace = child ? 0.80f + 0.25f * C(4) : 0.68f + 0.24f * C(4);
            // Some stop on their way and look around.
            float stop = C(5) < 0.38f ? (0.25f + 0.5f * C(6)) * way.Length / pace : 1e6f, stay = 3 + 7 * C(7);
            var s = pace * (u - (stop < 1e5f ? Begun(u - stop) - Begun(u - stop - stay) : 0));
            if (s > way.Length) continue;
            // While they slow down their steps get shorter, but not slower: that way no foot slides.
            var walked = pace * (u < stop + 1 ? u : u < stop + stay ? stop + 1 : u - stay + 1);
            var gait = stop < 1e5f ? 1 - Smooth(0, 1, u - stop) + Smooth(0, 1, u - stop - stay) : 1;
            bool from = back ? way.ToDoor : way.FromDoor, to = back ? way.FromDoor : way.ToDoor;
            var with = C(8); // Alone, two together, or with a dog.
            for (var k = 0; k < (with < 0.34f ? 2 : 1); k++)
            {
                // A child goes by the hand, and so do some who belong together.
                var holds = with < 0.34f && (!child && C(9) < 0.65f);
                var one = Dressed(i + 100 * (k + 1), when, child || k == 1 && C(9) < 0.4f);
                one.Holds = holds ? k == 0 ? -1 : 1 : 0;
                var aside = 0.42f * (C(10) - 0.5f) + (k == 1 ? holds ? 0.60f : 0.72f : 0) + 0.35f; // Those who meet pass on the right.
                Go(ref one, way, back, s, aside, gait, from, to);
                one.Phase = walked / (Steps * one.Size) + (holds ? 0 : k * 0.31f);
                one.Kind = Kind.Walks;
                Add(one);
            }
            if (with is > 0.80f)
            {
                var dog = new Somebody { Kind = Kind.Dog, Size = 0.75f + 0.45f * C(11), Coat = Rgb(C(12) switch { < 0.3f => 0x6A4526u, < 0.55f => 0x2A2422u, < 0.8f => 0xB78C56u, _ => 0xC9C0B0u }), Style = C(13), Alpha = 1 };
                Go(ref dog, way, back, s + 1.0f + 0.35f * MathF.Sin((float)(t * 0.31 + i)), -0.75f + 0.25f * MathF.Sin((float)(t * 0.23 + i * 2)), gait, from, to);
                dog.Phase = walked / (0.47f * dog.Size);
                dog.Gait = gait;
                if (from) dog.Alpha *= Smooth(0, 0.8f, s); // It comes out of the door with them, and is not there before.
                Add(dog);
            }
        }
        void Go(ref Somebody one, Way way, bool back, float s, float aside, float gait, bool from, bool to)
        {
            var at = back ? way.Length - s : s;
            var ahead = way.Ahead(at) * (back ? -1 : 1);
            var p = way.At(at) + new Vector2(ahead.Y, -ahead.X) * aside * Smooth(0, 3, s) * Smooth(0, 3, way.Length - s);
            one.At = new(p, Ground(p, snow));
            one.Heading = MathF.Atan2(ahead.Y, ahead.X);
            one.Gait = gait;
            one.Alpha = (from ? Smooth(0.1f, 0.9f, s) : 1) * (to ? Smooth(0.1f, 0.9f, way.Length - s) : 1);
        }

        // ---- At the stalls ----
        for (var i = 0; i < Stands.Length; i++)
        {
            // Somebody else comes after a while. One sees neither come: they stand there for minutes.
            var u0 = (t + 5000 * Chance(i, 3, 0)) / (170 + 90 * Chance(i, 4, 0));
            var when = (int)Math.Floor(u0);
            if (Chance(i, when, 31) > awake * (snow || day is 2 or 3 or 6 or 7 or 8 ? 0.85f : 0.55f)) continue;
            var (x, y, lx, ly) = Stands[i];
            var one = Dressed(i + 500, when, Chance(i, when, 32) < 0.2f);
            one.Kind = Kind.Stands;
            var turn = 0.5f * MathF.Sin((float)(t * 0.11 + i * 2.4)) * MathF.Sin((float)(t * 0.037 + i));
            one.At = new(x, y, Ground(new(x, y), snow));
            one.Heading = MathF.Atan2(ly - y, lx - x) + turn;
            one.Phase = (float)((t * 0.10 + i * 0.37) % 1000);
            one.Alpha = Smooth(0, 0.008f, (float)(u0 - when)) * Smooth(1, 0.992f, (float)(u0 - when));
            Add(one);
        }
        for (var i = 0; i < Sellers.Length; i++)
        {
            if (awake < 0.6f) break;
            var (x, y, a) = Sellers[i];
            var one = Dressed(i + 700, 0, false);
            one.Kind = Kind.Stands;
            var aside = 0.75f * MathF.Sin((float)(t * 0.09 + i * 1.9)) * MathF.Sin((float)(t * 0.041 + i));
            one.At = new(x + MathF.Cos(a) * aside + MathF.Sin(a) * 0.35f, y + MathF.Sin(a) * aside - MathF.Cos(a) * 0.35f, Ground(new(x, y), snow) + 0.1f);
            one.Heading = a - MathF.PI / 2 + 0.4f * MathF.Sin((float)(t * 0.17 + i));
            one.Phase = (float)((t * 0.13 + i * 0.61) % 1000);
            one.Gait = 1; // The program then looks closely at what hides them.
            Add(one);
        }

        // ---- Children ----
        if (awake > 0.6f)
            for (var i = 0; i < 3; i++)
            {
                // They walk and hop around the snowman, or what stands there on other days, and stop for a while to look at it.
                var one = Dressed(i + 900, 0, true);
                const float Lap = 10.4f, Pace = 1.05f, Walk = 16, Look = 7;
                var u = (t + 3.1 * i * 0.2) % (Walk + Look); var laps = Math.Floor((t + 3.1 * i * 0.2) / (Walk + Look));
                var v = (float)u; var run = Smooth(0, 1, v) * (1 - Smooth(0, 1, v - Walk));
                var far = Pace * (laps * Walk + Begun(v) - Begun(v - Walk)); // Metres.
                var angle = -(float)(far / Lap % 1) * MathF.Tau - i * 0.95f;
                var (rx, ry) = (1.75f + 0.12f * i, 1.55f);
                var p = new Vector2(5.7f + rx * MathF.Cos(angle), 56.6f + ry * MathF.Sin(angle));
                one.At = new(p, Ground(p, snow));
                one.Heading = MathF.Atan2(-ry * MathF.Cos(angle), rx * MathF.Sin(angle)) - (1 - run) * 0.9f; // To the right is what they look at.
                one.Phase = (float)(Pace * (laps * (Walk + 1) + Math.Min(u, Walk + 1)) / (Steps * one.Size) % 1000) + i * 0.4f;
                one.Gait = run;
                one.Kind = Kind.Walks;
                Add(one);
            }

        // ---- On the pond ----
        if (snow && awake > 0.4f)
            for (var i = 0; i < 6; i++)
            {
                var one = Dressed(i + 1100, 0, i is 1 or 4);
                // Round the pond the same way, as people do, so nobody skates through anybody. Each is now a bit faster and now a bit slower, further in or further out.
                double Round(double at) => at * 0.185 + (i + 0.20 * Math.Sin(at * 0.083 + i * 2.1) + 0.08 * Math.Sin(at * 0.31 + i * 1.3)) * Math.Tau / 6;
                Vector2 Spot(double at)
                {
                    double a = Round(at), wide = 0.86 + 0.14 * Math.Sin(at * 0.117 + i * 1.9);
                    return new(Pond.X + (float)(Math.Cos(a) * 8.7 * wide), Pond.Y + (float)(Math.Sin(a) * 2.7 * wide));
                }
                var (p, q) = (Spot(t), Spot(t + 0.1));
                one.At = new(p, Water);
                one.Heading = MathF.Atan2(q.Y - p.Y, q.X - p.X);
                one.Phase = (float)((t * (0.36 + 0.05 * Chance(i, 5, 0)) + i * 0.3) % 1000);
                // Some strokes, and then they glide for a while.
                one.Gait = 0.12f + 0.88f * Smooth(-0.55f, 0.1f, MathF.Sin((float)(t * (0.39 + 0.03 * i) + i * 1.7)));
                one.Kind = Kind.Skates;
                Add(one);
            }
        if (!snow)
            for (var i = 0; i < 5; i++)
            {
                // A pair, and one with two young ones behind it.
                double lag = i switch { 0 => 0, 1 => 0.09, 2 => 3.1, 3 => 3.02, _ => 2.95 }, a = t * 0.021 + lag;
                Vector2 Spot(double at) => new(Pond.X + (float)(Math.Sin(at) * 6.8 + Math.Sin(at * 2.3) * 1.2), Pond.Y - 0.2f + (float)(Math.Cos(at * 1.61) * 2.2));
                var (p, q) = (Spot(a), Spot(a + 0.02));
                Add(new() { Kind = Kind.Duck, At = new(p, Water), Heading = MathF.Atan2(q.Y - p.Y, q.X - p.X), Phase = (float)((t * 0.5 + i) % 1000), Size = i > 2 ? 0.55f : 1.15f, Style = i / 5f, Coat = Rgb(i == 0 ? 0x8A857Cu : 0x6A4E35u), Alpha = 1 });
            }

        // ---- In the air ----
        // Two cabins of the cable car, which pass each other halfway.
        for (var i = 0; i < 2; i++)
        {
            var u = (float)((t / 210 + 0.5 * i) % 1);
            var up = u < 0.5f ? Smooth(0.02f, 0.48f, u) : 1 - Smooth(0.52f, 0.98f, u);
            Add(new() { Kind = Kind.Cabin, At = Vector3.Lerp(Valley, Peak, up) + new Vector3(i == 0 ? -2.2f : 2.2f, 0, -9 * 4 * up * (1 - up)), Phase = (float)(t * 0.4 % 1000), Size = 1, Style = i, Coat = Rgb(0xA8241E), Alpha = Smooth(0.62f, 0.34f, up) });
        }
        if (light)
        {
            // A flock comes past now and then.
            var u0 = t / 48;
            var when = (int)Math.Floor(u0);
            var u = (float)(u0 - when) * 48;
            var way = Chance(when, 6, 0) < 0.5f ? 1 : -1;
            for (var i = 0; i < 9 && u < 40; i++)
            {
                var (row, side) = ((i + 1) / 2, i % 2 == 0 ? 1 : -1);
                var p = new Vector3(way * (-125 + u * 7.5f - row * 3.4f), 170 + side * row * 3.0f + 40 * Chance(when, 7, 0), 25 + 11 * Chance(when, 8, 0) + 1.2f * MathF.Sin(u * 0.5f + i) - row * 0.4f);
                Add(new() { Kind = Kind.Bird, At = p, Heading = way > 0 ? 0 : MathF.PI, Phase = (float)((t * (2.1 + 0.25 * Chance(i, 9, 0)) + i * 0.37) % 1000), Size = 1, Alpha = 1, Coat = new(0.03f, 0.035f, 0.045f) });
            }
        }

        Array.Sort(all, 0, n, Comparer<Somebody>.Create((a, b) => b.Far.CompareTo(a.Far)));
        for (var i = 0; i < n; i++)
        {
            var s = all[i];
            things[i * 4] = new(s.At, s.Heading);
            things[i * 4 + 1] = new((float)s.Kind, s.Phase % 1000, s.Gait, s.Size);
            things[i * 4 + 2] = new(s.Coat, s.Style);
            things[i * 4 + 3] = new(s.Holds, 0, 0, s.Alpha);
        }
        return n;
    }

    /// <summary>The two ends of the cable car. The program draws its rope between them, too.</summary>
    internal static readonly Vector3 Valley = new(75, 260, 23), Peak = new(481, 1200, 156);
}
