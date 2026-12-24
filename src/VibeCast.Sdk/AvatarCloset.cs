using System.Collections.Concurrent;
using System.Numerics;
using VibeCast.Core;
using static VibeCast.AvatarClay;
using static VibeCast.AvatarCast;

namespace VibeCast;

/// <summary>How the things of the <see cref="Wardrobe"/> look. Each is made when somebody first wears it, never on the interface thread, and then kept.</summary>
internal static class AvatarCloset
{
    private static readonly Dictionary<string, Lazy<AvatarDress>> Made = Wardrobe.All.ToDictionary(g => g.Id, g => new Lazy<AvatarDress>(() => g.On switch { WearOn.Head => Hat(g.Id), WearOn.Body => Outfit(g.Id), _ => Front(g.Id) }));
    /// <summary>Only two at a time, for a film may be on and somebody may look through all of them.</summary>
    private static readonly TaskScheduler Two = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 2).ConcurrentScheduler;
    private static readonly ConcurrentDictionary<string, bool> Asked = [];

    public static bool Ready(string clothes) { foreach (var c in clothes.Split('.')) if (c.Length > 0 && !Made[c].IsValueCreated) return false; return true; }
    public static AvatarDress Of(string id) => Made[id].Value;
    public static void Make(string clothes) { foreach (var c in clothes.Split('.')) if (c.Length > 0) _ = Made[c].Value; }

    public static void Warm(string clothes)
    {
        if (!CloudReady && Asked.TryAdd("", true)) Task.Factory.StartNew(() => _ = Cloud.Value, default, default, Two);
        foreach (var c in clothes.Split('.')) if (c.Length > 0 && !Made[c].IsValueCreated && Asked.TryAdd(c, true)) Task.Factory.StartNew(() => _ = Made[c].Value, default, default, Two);
    }

    /// <summary>These, each in its place. All have to be ready.</summary>
    public static void Set(string clothes, AvatarDress?[] into)
    {
        for (var i = 0; i < 3; i++) into[i] = Wardrobe.On(":" + clothes, (WearOn)i) is { } g ? Of(g.Id) : null;
    }

    // ---- Shapes that are needed often ----

    private const uint White = 0xFBF8F4, Black = 0x2A2833, Gold = 0xFFC93C, Red = 0xE03A3E, Tone = AvatarPart.Tone, Dark = AvatarPart.ToneDark, Light = AvatarPart.ToneLight, Skin = AvatarPart.Skin;
    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static float Round(Vector3 p) => new Vector2(p.X, p.Z).Length();
    private static float Angle(Vector3 p) => MathF.Atan2(p.X, p.Z);
    private static Vector4 P(float a, float b = 1, float c = 1, float d = 1) => new(a, b, c, d);
    private static float Least(params ReadOnlySpan<float> all) { var m = float.MaxValue; foreach (var a in all) m = Math.Min(m, a); return m; }

    /// <summary>Upright, with a radius below and above.</summary>
    private static Form Tube(float low, float high, float below, float above, float round = 0.03f) => p =>
    {
        var r = below + (above - below) * Math.Clamp((p.Y - low) / (high - low), 0, 1);
        var (a, b) = ((Round(p) - r) * 0.92f + round, Math.Max(low - p.Y, p.Y - high) + round);
        return Math.Min(Math.Max(a, b), 0) + new Vector2(Math.Max(a, 0), Math.Max(b, 0)).Length() - round;
    };
    private static Form Ring(float y, float far, float thick) => p => new Vector2(Round(p) - far, p.Y - y).Length() - thick;
    private static Form Dome(float r, float high) => Cut(0.03f, Ball(0, 0, 0, r, high, r), Block(V(0, -1, 0), V(4, 1.92f, 4), 0.01f));
    private static Form Fatter(Form f, float by) => p => f(p) - by;
    private static Form Both(Form a, Form b, float soft = 0.03f) => p => { var (d, e) = (a(p), b(p)); var h = Math.Max(soft - Math.Abs(d - e), 0) / soft; return Math.Max(d, e) + h * h * soft / 4; };

    /// <summary>A star, less than 0 inside.</summary>
    private static float Star(float x, float y, float size)
    {
        var a = MathF.Atan2(x, y);
        var k = Math.Abs(MathF.IEEERemainder(a, MathF.Tau / 5)) / (MathF.PI / 5);
        return new Vector2(x, y).Length() - size * (1 - 0.52f * MathF.Pow(k, 0.75f));
    }
    /// <summary>Stars all over something round.</summary>
    private static float Stars(Vector3 p, float size, float across, float rows)
    {
        var (y, row) = (p.Y * rows, MathF.Floor(p.Y * rows));
        var a = Angle(p) * across / MathF.Tau + (((int)row & 1) == 0 ? 0 : 0.5f);
        return Star((a - MathF.Round(a)) * MathF.Tau / across * Math.Max(0.1f, Round(p)), (y - row - 0.5f) / rows, size);
    }
    private static float Dots(Vector3 p, float size, float across, float rows)
    {
        var (y, row) = (p.Y * rows, MathF.Floor(p.Y * rows));
        var a = Angle(p) * across / MathF.Tau + (((int)row & 1) == 0 ? 0 : 0.5f);
        return new Vector2((a - MathF.Round(a)) * MathF.Tau / across * Math.Max(0.1f, Round(p)), (y - row - 0.5f) / rows).Length() - size;
    }
    private static float Oval(Vector3 p, float x, float y, float w, float h) => p.Z < 0 ? 1 : (new Vector2((p.X - x) / w, (p.Y - y) / h).Length() - 1) * Math.Min(w, h);

    private static Func<Vector3, (int, int, float)> On(int bone) => _ => (bone, bone, 0);
    /// <summary>The left one of two is on the first, the right one on the second.</summary>
    private static Func<Vector3, (int, int, float)> Sides(int a, int b) => p => p.X > 0 ? (a, a, 0) : (b, b, 0);

    private static AvatarPart Part(int bone, Form f, uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, float grid = 0.036f, float glow = 0, float blinks = 0, float later = 0) => Part(On(bone), f, coats, paint, gloss, grid, glow, blinks, later);
    private static AvatarPart Part(Func<Vector3, (int, int, float)> bones, Form f, uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, float grid = 0.036f, float glow = 0, float blinks = 0, float later = 0)
    {
        // Its bounds, by looking where it is.
        const float step = 0.1f, far = 1.7f;
        var (low, high) = (new Vector3(far), new Vector3(-far));
        for (var x = -far; x <= far; x += step) for (var y = -far; y <= far; y += step) for (var z = -far; z <= far; z += step)
            if (new Vector3(x, y, z) is var p && f(p) < step) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
        return new(Cast(f, low - new Vector3(step), high + new Vector3(step), grid, bones, paint), coats, gloss, Glow: glow) { Blinks = blinks, Later = later };
    }

    // ---- The cloud in which somebody changes ----

    public const int Puffs = 12, Flying = 6;
    public static bool CloudReady => Cloud.IsValueCreated;
    /// <summary>Its puffs, and what flies out of it, each on a bone of its own.</summary>
    public static readonly Lazy<AvatarPart[]> Cloud = new(() =>
    {
        var puff = Join(0.12f, Ball(0, 0, 0, 0.30f, 0.27f, 0.30f), Ball(0.18f, 0.10f, 0.08f, 0.19f, 0.18f, 0.19f), Ball(-0.17f, 0.08f, 0.05f, 0.18f, 0.19f, 0.17f), Ball(0.02f, 0.18f, -0.06f, 0.18f, 0.16f, 0.18f), Ball(-0.03f, -0.04f, 0.18f, 0.20f, 0.18f, 0.16f));
        var one = Part(0, puff, [0xF4F1FA], grid: 0.05f);
        // The same shape on other bones.
        AvatarPart At(AvatarPart p, int bone) => p with { Mesh = p.Mesh with { Points = [.. p.Mesh.Points.Select(q => q with { One = (byte)bone, Two = (byte)bone, Weight = 0 })] } };
        int next = Bone.FirstButton + Puffs;
        AvatarPart Fly(Form f, uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, float glow = 0) => Part(next++, f, coats, paint, gloss, 0.024f, glow);
        var sock = Join(0.05f, Bar(V(0, 0.20f, 0), V(0, -0.06f, 0), 0.085f, 0.085f), Bar(V(0, -0.08f, 0), V(0.17f, -0.13f, 0), 0.090f, 0.075f));
        var shorts = Join(0.03f, Block(V(0, 0.07f, 0), V(0.46f, 0.20f, 0.13f), 0.05f), Twice(Block(V(0.125f, -0.08f, 0), V(0.20f, 0.22f, 0.13f), 0.05f)));
        float Heart(float x, float y) { x = Math.Abs(x); return Least(new Vector2(x - 0.022f, y - 0.012f).Length() - 0.028f, Math.Max(x * 0.75f + Math.Abs(y + 0.012f) * 0.66f - 0.034f, y - 0.01f)); }
        Form star = p => new Vector2(Math.Max(0, Star(p.X, p.Y, 0.20f)), p.Z).Length() - 0.045f;
        var shirt = Join(0.03f, Block(V(0, -0.03f, 0), V(0.30f, 0.36f, 0.11f), 0.05f), Twice(Bar(V(0.12f, 0.11f, 0), V(0.27f, 0.02f, 0), 0.065f, 0.065f)));
        var bow = Join(0.02f, Twice(Block(V(0.12f, 0, 0), V(0.18f, 0.19f, 0.09f), 0.04f)), Ball(0, 0, 0, 0.055f, 0.06f, 0.06f));
        return
        [
            .. Enumerable.Range(0, Puffs).Select(i => At(one, Bone.FirstButton + i) with { Coats = [i % 3 == 2 ? 0xDDD8F2u : 0xF7F4FCu] }),
            Fly(sock, [Red, White], p => P(MathF.Sin(p.Y * 46) * 0.02f)),
            Fly(shorts, [White, 0xFF4B6E], p => P(p.Y > 0.135f ? -1 : Least(Heart(p.X - 0.13f, p.Y - 0.05f), Heart(p.X + 0.13f, p.Y - 0.05f), Heart(p.X, p.Y - 0.09f), Heart(p.X - 0.09f, p.Y + 0.09f), Heart(p.X + 0.12f, p.Y + 0.10f)))),
            Fly(star, [Gold], glow: 0.4f, gloss: 0.4f),
            Fly(shirt, [Tone, White], p => P(Math.Abs(p.Y + 0.05f) - 0.03f)),
            Fly(bow, [0x4F8DF5, White], p => P(Dots(p with { Z = p.Z + 0.2f }, 0.018f, 16, 14))),
            Fly(star, [0xFF7AB8], glow: 0.4f, gloss: 0.4f),
        ];
    });

    // ---- Hats ----

    private static AvatarDress Hat(string id)
    {
        const int hat = Bone.Hat, own = Bone.Twirl;
        switch (id)
        {
            case "party":
                return new([
                    Part(hat, Tube(-0.06f, 0.98f, 0.40f, 0.035f), [0xFF5FA2, 0xFFE066, 0x5AD1F5], p => P(Math.Abs(MathF.IEEERemainder(p.Y * 3.2f + Angle(p) / MathF.Tau, 1)) * 0.3f - 0.045f, Dots(p with { Y = p.Y + 0.1f }, 0.035f, 6, 3.2f)), 0.35f),
                    Part(hat, Join(0.03f, [.. Enumerable.Range(0, 14).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 14); return Ball(s * 0.41f, -0.03f, c * 0.41f, 0.09f, 0.075f, 0.09f); })]), [White]),
                    Part(own, Join(0.03f, [.. Enumerable.Range(0, 11).Select(i => { var (s, c) = MathF.SinCos(i * 2.4f); var y = (i - 5) / 6f; var r = MathF.Sqrt(1 - y * y); return Ball(s * r * 0.09f, 1.02f + y * 0.09f, c * r * 0.09f, 0.07f, 0.07f, 0.07f); })]), [0x5AD1F5, 0xFFE066], p => P(MathF.Sin(p.X * 40) * MathF.Sin(p.Y * 37) * 0.03f), grid: 0.026f),
                ]) { Top = 1.12f, Twirl = AvatarTwirl.Sway, Pivot = V(0, 0.9f, 0) };
            case "tophat": return new(TopHat(f => f)) { Top = 0.80f };
            case "tiny": return new([.. TopHat(f => Turn(f, Matrix4x4.CreateScale(0.42f) * Matrix4x4.CreateRotationZ(-0.26f) * Matrix4x4.CreateTranslation(0.24f, 0.10f, 0.12f)), 0.42f)]) { Top = 0.45f };
            case "wizard":
            {
                var cone = Join(0.10f, Bar(V(0, -0.05f, 0), V(0.02f, 0.50f, 0), 0.44f, 0.25f), Bar(V(0.02f, 0.50f, 0), V(0.16f, 0.92f, -0.03f), 0.25f, 0.13f), Bar(V(0.16f, 0.92f, -0.03f), V(0.42f, 1.05f, 0.02f), 0.13f, 0.035f));
                Form brim = p => Tube(-0.075f, 0.0f, 0.78f, 0.78f, 0.035f)(p with { Y = p.Y + 0.05f * MathF.Sin(Angle(p) * 3) * Round(p) });
                return new([
                    Part(hat, Join(0.06f, cone, brim), [0x4B45C4, 0xFFDE59, 0x352F98], p => P(p.Y < 0.12f ? 1 : Stars(p with { Y = p.Y + 0.02f }, 0.095f, 5, 3.4f), p.Y < 0.03f ? -1 : 1)),
                    Part(hat, Ring(0.05f, 0.43f, 0.055f), [Gold], gloss: 0.5f, grid: 0.03f),
                ]) { Top = 1.14f };
            }
            case "cowboy":
            {
                Form brim = p => { var q = p with { Y = p.Y - 0.42f * p.X * p.X * MathF.Abs(p.X) + 0.05f * p.Z * p.Z }; return Tube(-0.05f, 0.03f, 0.88f, 0.88f, 0.035f)(q with { Z = q.Z * 1.10f }) * 0.62f; };
                var crown = Cut(0.12f, Join(0.05f, Tube(-0.02f, 0.46f, 0.45f, 0.36f, 0.12f)), Ball(0, 0.60f, 0.05f, 0.13f, 0.18f, 0.40f));
                return new([
                    Part(hat, Join(0.05f, crown, brim), [0xB4713C]), Part(hat, Tube(0.03f, 0.13f, 0.475f, 0.462f, 0.02f), [Dark, Gold], p => P(p.Z < 0 ? 1 : Star(p.X, p.Y - 0.08f, 0.075f)), 0.3f, 0.026f),
                ]) { Top = 0.50f };
            }
            case "propel":
            {
                uint[] four = [0xFFD23C, Red, 0x3D8BF2, 0x37B95B];
                Form blades = Join(0.02f, Twice(Flat(Bar(V(0.10f, 0.62f, 0), V(0.44f, 0.62f, 0), 0.10f, 0.13f), V(0.3f, 0.62f, 0), V(1, 0.28f, 1))), Ball(0, 0.62f, 0, 0.075f, 0.075f, 0.075f));
                return new([
                    Part(hat, Dome(0.55f, 0.46f), four, p => { var a = Angle(p) + 0.4f; return P(MathF.Sin(a) * 0.5f * Round(p), Math.Max(MathF.Sin(a), MathF.Cos(a)) * 0.5f * Round(p), Math.Max(-MathF.Sin(a), MathF.Cos(a)) * 0.5f * Round(p)); }),
                    Part(hat, p => Block(V(0, -0.01f, 0.60f), V(0.62f, 0.06f, 0.42f), 0.03f)(p with { Y = p.Y + p.X * p.X * 0.4f }), [Red], gloss: 0.2f), Part(hat, Bar(V(0, 0.40f, 0), V(0, 0.62f, 0), 0.030f, 0.030f), [0x9AA3B5], gloss: 0.8f, grid: 0.02f),
                    Part(own, blades, [Red, 0x3D8BF2], p => P(p.X), 0.5f, 0.024f),
                ]) { Top = 0.72f, Twirl = AvatarTwirl.Spin };
            }
            case "king":
            {
                Form band = p =>
                {
                    var spike = Math.Abs(MathF.IEEERemainder(Angle(p), MathF.Tau / 7)) / (MathF.PI / 7);
                    var wall = Math.Abs(Round(p) - (0.45f + p.Y * 0.14f)) - 0.040f;
                    static float Meet(float a, float b) { var h = Math.Max(0.04f - Math.Abs(a - b), 0) / 0.04f; return Math.Max(a, b) + h * h * 0.01f; }
                    return Meet(Meet(wall, -0.08f - p.Y), (p.Y - 0.56f + 0.34f * MathF.Pow(spike, 0.8f)) * 0.5f) - 0.008f;
                };
                return new([
                    Part(hat, band, [Gold, 0xE9A02A], p => P(Math.Abs(p.Y + 0.02f) - 0.045f), 0.75f, 0.024f), Part(hat, Ball(0, 0.10f, 0, 0.42f, 0.30f, 0.42f), [0xC22B45]),
                    Part(hat, Join(0.01f, [.. Enumerable.Range(0, 7).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 7); return Ball(s * 0.525f, 0.58f, c * 0.525f, 0.055f, 0.055f, 0.055f); })]), [White], gloss: 0.9f, grid: 0.022f),
                    Part(hat, Ball(0, 0.15f, 0.475f, 0.07f, 0.085f, 0.045f), [0xE0315A], gloss: 1, grid: 0.018f), Part(hat, Twice(Ball(0.36f, 0.13f, 0.31f, 0.055f, 0.065f, 0.055f)), [0x3FA0F5], gloss: 1, grid: 0.018f),
                ]) { Top = 0.62f };
            }
            case "chef":
                return new([
                    Part(hat, Tube(-0.08f, 0.32f, 0.45f, 0.46f), [White, 0xE2DDE6], p => P(MathF.Cos(Angle(p) * 22) * 0.02f - 0.008f)),
                    Part(hat, Join(0.10f, [Ball(0, 0.56f, 0, 0.42f, 0.32f, 0.42f), .. Enumerable.Range(0, 7).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 7 + 0.3f); return Ball(s * 0.40f, 0.50f + i % 2 * 0.08f, c * 0.40f, 0.25f, 0.25f, 0.25f); })]), [White], grid: 0.045f),
                ]) { Top = 0.88f };
            case "viking":
                return new([
                    Part(hat, Dome(0.56f, 0.52f), [0xB9C4D4, 0xC98A3A], p => P(Math.Abs(p.X) - 0.05f), 0.8f), Part(hat, Join(0.01f, [Ring(0, 0.545f, 0.055f), .. Enumerable.Range(0, 12).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 12); return Ball(s * 0.60f, 0.0f, c * 0.60f, 0.032f, 0.032f, 0.032f); })]), [0xC98A3A], gloss: 0.7f, grid: 0.026f),
                    Part(hat, Twice(Join(0.08f, Bar(V(0.48f, 0.14f, 0), V(0.80f, 0.22f, 0), 0.135f, 0.115f), Bar(V(0.80f, 0.22f, 0), V(0.96f, 0.48f, 0), 0.115f, 0.075f), Bar(V(0.96f, 0.48f, 0), V(0.90f, 0.78f, 0.02f), 0.075f, 0.015f))), [0xFFF0D0, 0xC98A3A, 0xD9B98A], p => P(Math.Abs(p.X) - 0.60f, 0.62f - p.Y), 0.35f),
                ]) { Top = 0.72f };
            case "pirate":
            {
                var side = Line([new(-0.92f, 0.02f), new(-0.62f, 0.30f), new(-0.30f, 0.56f), new(0, 0.66f), new(0.30f, 0.56f), new(0.62f, 0.30f), new(0.92f, 0.02f), new(0.55f, -0.08f), new(0, -0.10f), new(-0.55f, -0.08f)]);
                Form front = p => Slab(side, 0.36f, 0.09f, 0.035f)(p with { Z = p.Z + 0.42f * p.X * p.X }) * 0.75f;
                float Skull(Vector3 p) => p.Z < 0.1f ? 1 : Math.Max(Least(new Vector2(p.X / 1.1f, p.Y - 0.27f).Length() - 0.125f, Math.Max(Math.Abs(p.X) - 0.075f, Math.Abs(p.Y - 0.13f) - 0.055f)), -Least(new Vector2(Math.Abs(p.X) - 0.055f, p.Y - 0.26f).Length() - 0.036f, new Vector2(p.X, p.Y - 0.185f).Length() - 0.016f));
                float Bones(Vector3 p) { if (p.Z < 0.1f) return 1; var (x, y) = (Math.Abs(p.X), p.Y - 0.18f); return Math.Max(Math.Abs(y - (x - 0.22f) * 0.3f + 0.02f) - 0.022f, Math.Max(x - 0.30f, 0.15f - x)); }
                return new([
                    Part(hat, Join(0.08f, Dome(0.52f, 0.42f), front, p => Slab(side, -0.32f, 0.09f, 0.035f)(p with { Z = p.Z - 0.42f * p.X * p.X }) * 0.75f), [0x2B2A38, White, Gold], p => P(Math.Min(Skull(p), Bones(p)), Math.Abs(p.Z) > 0.05f && Math.Abs(side(new(p.X, p.Y)) + 0.035f) < 0.04f ? -0.01f : 0.01f), 0.1f, 0.030f),
                ]) { Top = 0.68f };
            }
            case "santa":
            {
                var red = Join(0.12f, Bar(V(0, -0.02f, 0), V(0.05f, 0.42f, -0.03f), 0.47f, 0.28f), Bar(V(0.05f, 0.42f, -0.03f), V(0.42f, 0.70f, 0), 0.28f, 0.16f), Bar(V(0.42f, 0.70f, 0), V(0.72f, 0.44f, 0.08f), 0.16f, 0.07f));
                return new([
                    Part(p => (hat, own, Step(0.30f, 0.68f, p.X)), red, [Red]), Part(hat, Join(0.05f, [.. Enumerable.Range(0, 16).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 16); return Ball(s * 0.47f, -0.02f, c * 0.47f, 0.125f, 0.115f, 0.125f); })]), [White]),
                    Part(own, Ball(0.75f, 0.34f, 0.10f, 0.145f, 0.145f, 0.145f), [White]),
                ]) { Top = 0.86f, Twirl = AvatarTwirl.Sway, Pivot = V(0.42f, 0.68f, 0) };
            }
            case "antlers":
            {
                var antler = Twice(Join(0.05f, Bar(V(0.22f, 0.02f, 0), V(0.34f, 0.44f, -0.02f), 0.065f, 0.06f), Bar(V(0.34f, 0.44f, -0.02f), V(0.66f, 0.86f, 0), 0.06f, 0.035f), Bar(V(0.30f, 0.32f, 0), V(0.62f, 0.42f, 0.05f), 0.05f, 0.03f), Bar(V(0.44f, 0.58f, 0), V(0.36f, 0.86f, 0.03f), 0.045f, 0.03f), Bar(V(0.55f, 0.72f, 0), V(0.86f, 0.70f, 0.02f), 0.04f, 0.028f)));
                AvatarPart Bulbs(uint c, float later, params Vector3[] at) => Part(hat, Join(0.01f, [.. at.Select(a => Ball(a, new(0.05f, 0.06f, 0.05f)))]), [c], gloss: 0.8f, grid: 0.020f, blinks: 0.8f, later: later);
                return new([
                    Part(hat, Join(0.01f, antler), [0x8A5A34, 0xC89A66], p => P(0.62f - p.Y), grid: 0.028f), Part(hat, p => new Vector2(new Vector2(p.X, p.Y + 0.42f).Length() - 0.56f, p.Z).Length() - 0.042f + Math.Max(0, -0.1f - p.Y), [Red], grid: 0.026f),
                    Bulbs(0xFF4040, 0, V(0.34f, 0.40f, 0.07f), V(-0.60f, 0.44f, 0.09f), V(0.64f, 0.80f, 0.05f), V(-0.37f, 0.84f, 0.08f)), Bulbs(0x46E06A, 0.33f, V(-0.34f, 0.40f, 0.07f), V(0.60f, 0.44f, 0.09f), V(-0.64f, 0.80f, 0.05f), V(0.84f, 0.71f, 0.06f)),
                    Bulbs(0xFFD23C, 0.66f, V(0.47f, 0.62f, 0.06f), V(-0.47f, 0.62f, 0.06f), V(0.37f, 0.84f, 0.08f), V(-0.84f, 0.71f, 0.06f)),
                ]) { Top = 0.92f };
            }
            case "halo":
                return new([Part(own, p => Ring(0.52f, 0.42f, 0.055f)(p with { Y = p.Y - p.Z * 0.12f }), [0xFFE58A], gloss: 0.6f, grid: 0.026f, glow: 0.85f)]) { Top = 0.62f, Twirl = AvatarTwirl.Float, Pivot = V(0, 0.5f, 0) };
            case "devil":
                return new([Part(hat, Twice(Join(0.05f, Bar(V(0.34f, -0.10f, 0.06f), V(0.50f, 0.22f, 0.06f), 0.13f, 0.095f), Bar(V(0.50f, 0.22f, 0.06f), V(0.44f, 0.52f, 0.12f), 0.095f, 0.012f))), [0xD8262E, 0x7E1020], p => P(MathF.Sin(p.Y * 40) * 0.02f - 0.0f + (p.Y > 0.34f ? 1 : 0)), 0.6f, 0.028f)]) { Top = 0.52f };
            case "towel":
            {
                var wrap = Join(0.07f, Ball(0, 0.14f, 0, 0.60f, 0.30f, 0.60f), Bar(V(0.34f, 0.18f, 0.38f), V(-0.20f, 0.60f, 0.10f), 0.19f, 0.22f), Bar(V(-0.36f, 0.16f, 0.36f), V(0.22f, 0.58f, 0.06f), 0.18f, 0.24f), Ball(0.02f, 0.66f, 0.0f, 0.30f, 0.26f, 0.28f));
                return new([Part(hat, wrap, [0x9FDCEB, White], p => P(Math.Abs(MathF.IEEERemainder(p.X * 1.2f + p.Y * 2.2f, 1)) * 0.3f - 0.03f), grid: 0.04f)]) { Top = 0.92f };
            }
            case "duck":
                return new([
                    Part(own, Join(0.10f, Ball(0, 0.20f, -0.04f, 0.42f, 0.27f, 0.48f), Ball(0, 0.62f, 0.16f, 0.27f, 0.26f, 0.27f), Bar(V(0, 0.28f, -0.40f), V(0, 0.46f, -0.62f), 0.14f, 0.03f), Twice(Ball(0.38f, 0.24f, -0.10f, 0.10f, 0.17f, 0.27f))), [0xFFD52E], gloss: 0.6f),
                    Part(own, Flat(Join(0.03f, Ball(0, 0.58f, 0.44f, 0.15f, 0.10f, 0.14f)), V(0, 0.58f, 0.44f), V(1, 0.8f, 1)), [0xFF8A1F], p => P(1), 0.5f, 0.022f), Part(own, Twice(Ball(0.125f, 0.69f, 0.375f, 0.042f, 0.055f, 0.035f)), [0x1B1A22], gloss: 1, grid: 0.014f),
                ]) { Top = 0.90f, Twirl = AvatarTwirl.Sway };
            case "shark":
            {
                // It has the whole head in its mouth, nearly.
                var mouth = Ball(0, -0.42f, 0.10f, 0.80f, 0.55f, 1.10f);
                var body = Cut(0.05f, Join(0.16f, Ball(0, 0.10f, -0.12f, 0.80f, 0.56f, 0.78f), Bar(V(0, 0.26f, 0.40f), V(0, 0.34f, 0.92f), 0.42f, 0.20f), Bar(V(0, 0.30f, -0.60f), V(0.10f, 0.80f, -0.95f), 0.32f, 0.12f)), mouth);
                var fins = Join(0.03f, Flat(Bar(V(0, 0.55f, 0.0f), V(0, 1.02f, -0.28f), 0.24f, 0.04f), V(0, 0.7f, 0), V(0.35f, 1, 1)), Flat(Join(0.03f, Bar(V(0.10f, 0.80f, -0.95f), V(0.55f, 1.12f, -1.02f), 0.13f, 0.03f), Bar(V(0.10f, 0.80f, -0.95f), V(-0.35f, 1.12f, -1.02f), 0.13f, 0.03f)), V(0.1f, 0.8f, -0.95f), V(1, 1, 0.5f)));
                var teeth = Join(0.005f, [.. Enumerable.Range(0, 11).Select(i => { var (s, c) = MathF.SinCos((i - 5) * 0.27f); return Bar(V(s * 0.70f, 0.10f, 0.02f + c * 0.86f), V(s * 0.69f, -0.10f, 0.0f + c * 0.86f), 0.062f, 0.010f); })]);
                return new([
                    Part(hat, Join(0.05f, body, fins), [0x6E8FAE, 0xF2F5F8], p => P(p.Z < -0.7f ? 1 : p.Y - 0.12f - 0.10f * p.Z), 0.45f, 0.045f), Part(hat, teeth, [White], gloss: 0.6f, grid: 0.022f),
                    Part(hat, Twice(Ball(0.38f, 0.44f, 0.62f, 0.085f, 0.105f, 0.085f)), [White, 0x14131A], p => P(Oval(p with { X = Math.Abs(p.X) }, 0.39f, 0.42f, 0.055f, 0.065f)), 0.9f, 0.018f),
                    Part(hat, Twice(Bar(V(0.26f, 0.56f, 0.70f), V(0.50f, 0.62f, 0.58f), 0.028f, 0.028f)), [0x32465A], grid: 0.02f),
                ]) { Top = 0.98f };
            }
            case "burger":
            {
                Form Wavy(float y, float r, float thick, int waves, float deep) => p => Tube(y - thick, y + thick, r, r, thick * 0.8f)(p with { Y = p.Y + deep * MathF.Sin(Angle(p) * waves) * Step(0.3f, r, Round(p)) }) * 0.7f;
                return new([
                    Part(hat, Tube(-0.10f, 0.12f, 0.58f, 0.62f, 0.08f), [0xE0A050, 0xF7DDAA], p => P(0.095f - p.Y)), Part(hat, Wavy(0.15f, 0.70f, 0.035f, 11, 0.045f), [0x6CC83E], gloss: 0.2f, grid: 0.028f),
                    Part(hat, Tube(0.17f, 0.32f, 0.63f, 0.63f, 0.06f), [0x6B3A22], gloss: 0.15f), Part(hat, p => Block(V(0, 0.335f, 0), V(1.08f, 0.045f, 1.08f), 0.02f)(p with { Y = p.Y + 0.35f * MathF.Max(0, Round(p) - 0.56f) }) * 0.9f, [0xFFC02E], gloss: 0.35f, grid: 0.026f),
                    Part(hat, Tube(0.35f, 0.42f, 0.58f, 0.58f, 0.03f), [0xE5402F], gloss: 0.5f), Part(hat, Move(Dome(0.63f, 0.40f), V(0, 0.44f, 0)), [0xE59A3C, 0xFFF1CF], p => P(p.Y < 0.54f ? 1 : Dots(p, 0.030f, 9, 8)), 0.4f, 0.026f),
                ]) { Top = 0.86f };
            }
            case "egg":
            {
                // It has slid down a little on one side.
                Form white = p => { var a = Angle(p); var r = 0.66f + 0.10f * MathF.Sin(a * 3 + 1) + 0.06f * MathF.Sin(a * 5); var y = p.Y + 0.42f * Round(p) * Round(p); var (m, n) = (Round(p) - r, Math.Abs(y - 0.13f) - 0.02f); return (Math.Min(Math.Max(m, n), 0) + new Vector2(Math.Max(m, 0), Math.Max(n, 0)).Length() - 0.035f) * 0.6f; };
                return new([Part(hat, white, [0xFFFDF8, 0xE8B878], p => P(Round(p) < 0.6f ? 1 : 0.715f + 0.10f * MathF.Sin(Angle(p) * 3 + 1) + 0.06f * MathF.Sin(Angle(p) * 5) - Round(p) - 0.02f), 0.5f, 0.032f), Part(hat, Ball(0.06f, 0.17f, 0.12f, 0.27f, 0.20f, 0.27f), [0xFFB31F], gloss: 1, grid: 0.026f)]) { Top = 0.42f };
            }
            case "ufo":
            {
                AvatarPart Lamps(int from, uint c) => Part(own, Join(0.005f, [.. Enumerable.Range(0, 4).Select(i => { var (s, z) = MathF.SinCos((i * 3 + from) * MathF.Tau / 12); return Ball(s * 0.64f, 0.52f, z * 0.64f, 0.055f, 0.045f, 0.055f); })]), [c], gloss: 0.7f, grid: 0.020f, blinks: 1.3f, later: from / 3f);
                return new([
                    Part(own, Join(0.06f, Ball(0, 0.53f, 0, 0.76f, 0.13f, 0.76f), Ball(0, 0.46f, 0, 0.42f, 0.14f, 0.42f)), [0xB6C2D6, 0x7F8CA6], p => P(p.Y - 0.47f), 0.9f), Lamps(0, 0xFF5A5A), Lamps(1, 0x5AF07A), Lamps(2, 0x5AB4FF),
                    // Its driver looks out at the top.
                    Part(own, Cut(0.02f, Ring(0.64f, 0.26f, 0.045f)), [0x5C6A86], gloss: 0.8f, grid: 0.024f), Part(own, Join(0.05f, Ball(0, 0.82f, 0, 0.21f, 0.19f, 0.19f), Ball(0, 0.68f, 0, 0.12f, 0.16f, 0.12f), Twice(Bar(V(0.08f, 0.96f, 0), V(0.14f, 1.10f, 0), 0.018f, 0.018f)), Twice(Ball(0.145f, 1.11f, 0, 0.034f, 0.034f, 0.034f))), [0x86E05A], gloss: 0.3f, grid: 0.022f),
                    Part(own, Twice(Ball(0.082f, 0.83f, 0.155f, 0.055f, 0.075f, 0.045f)), [0x14131A], gloss: 1, grid: 0.014f), Part(own, Bar(V(-0.04f, 0.735f, 0.182f), V(0.04f, 0.735f, 0.182f), 0.012f, 0.012f), [0x2F6B1E], grid: 0.010f),
                ]) { Top = 1.18f, Twirl = AvatarTwirl.Float, Pivot = V(0, 0.55f, 0) };
            }
            case "cake":
            {
                float Drip(Vector3 p) => 0.30f - 0.07f * MathF.Sin(Angle(p) * 7) - 0.05f * MathF.Sin(Angle(p) * 4 + 1) - p.Y;
                Vector2[] at = [new(0, 0.05f), new(0.24f, 0.12f), new(-0.24f, 0.12f), new(0.14f, -0.20f), new(-0.14f, -0.20f)];
                return new([
                    Part(hat, Tube(-0.10f, 0.42f, 0.54f, 0.54f, 0.07f), [0xF8E0B4, 0xFF8FBF, 0x8E4F2C, 0x6FD3F2], p => P(Drip(p), p.Y < 0.24f ? Math.Abs(p.Y - 0.06f) - 0.030f : 1, p.Y is > 0.26f and < 0.40f || p.Y > 0.41f ? Dots(p, 0.022f, 13, 7) : 1), 0.3f, 0.028f),
                    Part(hat, Join(0.03f, [.. Enumerable.Range(0, 10).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 10); return Ball(s * 0.44f, 0.43f, c * 0.44f, 0.075f, 0.065f, 0.075f); })]), [White], grid: 0.026f),
                    Part(hat, Join(0.005f, [.. at.Select(a => Bar(V(a.X, 0.40f, a.Y), V(a.X, 0.66f, a.Y), 0.032f, 0.032f))]), [White, 0x4F8DF5], p => P(MathF.Sin(p.Y * 60 + p.X * 30) * 0.015f), 0.3f, 0.018f),
                    Part(own, Join(0.005f, [.. at.Select(a => Join(0.02f, Ball(a.X, 0.73f, a.Y, 0.036f, 0.050f, 0.036f), Bar(V(a.X, 0.74f, a.Y), V(a.X, 0.82f, a.Y), 0.025f, 0.006f)))]), [0xFFC23A, 0xFFF3B0], p => P(p.Y - 0.735f), grid: 0.016f, glow: 1.25f),
                ]) { Top = 0.86f, Twirl = AvatarTwirl.Float, Pivot = V(0, 0.7f, 0) };
            }
            case "disco":
            {
                Form ball = Ball(0, 0.56f, 0, 0.44f, 0.44f, 0.44f);
                return new([
                    Part(own, ball, [0xDDE6F5, 0x8FA6D0, 0xFFFFFF, 0xF59AD8], p =>
                    {
                        // Small mirrors, some of which happen to catch a light.
                        var (u, w) = (Angle(p) * 18 / MathF.Tau, MathF.Asin(Math.Clamp((p.Y - 0.56f) / 0.44f, -1, 1)) * 18 / MathF.Tau);
                        var (i, j) = ((int)MathF.Floor(u), (int)MathF.Floor(w));
                        var line = 0.5f - Math.Max(Math.Abs(u - i - 0.5f), Math.Abs(w - j - 0.5f));
                        var some = ((i * 7 + j * 13) % 5 + 5) % 5;
                        return P(line - 0.09f, some == 0 ? 0.09f - line : 1, some == 2 ? 0.09f - line : 1);
                    }, 1, 0.016f), Part(hat, Join(0.03f, Tube(-0.08f, 0.06f, 0.30f, 0.16f), Bar(V(0, 0, 0), V(0, 0.16f, 0), 0.05f, 0.05f)), [0x5C6478], gloss: 0.8f, grid: 0.026f),
                ]) { Top = 1.02f, Twirl = AvatarTwirl.Turn };
            }
            case "plunger":
                return new([
                    Part(hat, Join(0.05f, Ball(0, 0.04f, 0, 0.44f, 0.30f, 0.44f), Ring(-0.05f, 0.42f, 0.065f), Tube(0.22f, 0.42f, 0.17f, 0.11f)), [0xC8392F], gloss: 0.5f), Part(own, Bar(V(0, 0.34f, 0), V(0.02f, 1.16f, 0), 0.058f, 0.058f), [0xD9A566, 0xB5803F], p => P(MathF.Sin(p.X * 60 + p.Y * 3) * 0.02f), 0.35f, 0.024f),
                ]) { Top = 1.22f, Twirl = AvatarTwirl.Sway, Pivot = V(0, 0.3f, 0) };
            case "cone":
                return new([Part(hat, Join(0.03f, Block(V(0, -0.06f, 0), V(1.12f, 0.10f, 1.12f), 0.05f), Tube(-0.05f, 0.98f, 0.42f, 0.075f)), [0xFF6A1F, White], p => P(Math.Min(Math.Abs(p.Y - 0.32f) - 0.09f, Math.Abs(p.Y - 0.68f) - 0.07f)), 0.35f)]) { Top = 1.02f };
            case "rain":
            {
                var cloud = Join(0.10f, Ball(0, 0.72f, 0, 0.42f, 0.24f, 0.32f), Ball(0.40f, 0.66f, 0.02f, 0.28f, 0.20f, 0.25f), Ball(-0.42f, 0.66f, 0.02f, 0.30f, 0.21f, 0.26f), Ball(0.14f, 0.88f, 0, 0.27f, 0.22f, 0.25f), Ball(-0.16f, 0.84f, 0.03f, 0.23f, 0.20f, 0.23f));
                AvatarPart Drops(float later, params Vector3[] at) => Part(own, Join(0.005f, [.. at.Select(a => Join(0.02f, Ball(a, new(0.040f, 0.048f, 0.040f)), Bar(a, a + V(0, 0.10f, 0), 0.030f, 0.004f)))]), [0x4FB4FF], gloss: 1, grid: 0.017f, blinks: 1.1f, later: later);
                return new([
                    Part(own, cloud, [0x98A2B8, 0x7C869E], p => P(p.Y - 0.60f), grid: 0.045f), Drops(0, V(0.44f, 0.32f, 0.16f), V(-0.20f, 0.20f, 0.20f), V(0.10f, 0.36f, 0.22f)), Drops(0.5f, V(-0.50f, 0.34f, 0.14f), V(0.24f, 0.14f, 0.24f), V(-0.02f, 0.10f, 0.28f)),
                    Part(own, p => Slab(Line([new(0.02f, 0.54f), new(-0.13f, 0.30f), new(-0.03f, 0.31f), new(-0.10f, 0.10f), new(0.12f, 0.37f), new(0.02f, 0.36f), new(0.12f, 0.54f)]), 0.10f, 0.05f, 0.015f)(p), [0xFFE03A], gloss: 0.4f, grid: 0.018f, blinks: 0.37f, later: 0.2f),
                ]) { Top = 1.10f, Twirl = AvatarTwirl.Float, Pivot = V(0, 0.7f, 0) };
            }
            case "flower":
            {
                var petals = Join(0.02f, [.. Enumerable.Range(0, 7).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 7); return Ball(s * 0.17f, 0.98f + c * 0.17f, 0.04f, 0.105f, 0.105f, 0.05f); })]);
                return new([
                    Part(hat, Join(0.02f, Tube(-0.10f, 0.32f, 0.34f, 0.43f), Tube(0.28f, 0.42f, 0.49f, 0.49f)), [0xC9683C, 0xF2B08A], p => P(p.Y > 0.28f ? 1 : Math.Abs(MathF.IEEERemainder(Angle(p) * 7 / MathF.Tau, 1)) * 0.3f - 0.05f + Math.Abs(p.Y - 0.10f) * 0.6f), 0.1f), Part(hat, Tube(0.33f, 0.44f, 0.42f, 0.42f), [0x5A3A28]),
                    Part(own, Join(0.03f, Bar(V(0, 0.42f, 0), V(0, 0.94f, 0), 0.034f, 0.030f), Flat(Bar(V(0.02f, 0.52f, 0), V(0.25f, 0.68f, 0.02f), 0.04f, 0.085f), V(0.12f, 0.6f, 0), V(1, 1, 0.5f)), Flat(Bar(V(-0.02f, 0.58f, 0), V(-0.23f, 0.72f, 0.02f), 0.04f, 0.075f), V(-0.12f, 0.6f, 0), V(1, 1, 0.5f))), [0x45B04C], grid: 0.022f),
                    Part(own, petals, [0xFF6FAE], grid: 0.022f), Part(own, Ball(0, 0.98f, 0.075f, 0.105f, 0.105f, 0.06f), [0xFFD23C, 0x4A2E12], p => P(Least(new Vector2(Math.Abs(p.X) - 0.038f, p.Y - 1.0f).Length() - 0.015f, Math.Max(Math.Abs(new Vector2(p.X, p.Y - 0.985f).Length() - 0.05f) - 0.007f, p.Y - 0.965f))), grid: 0.011f),
                ]) { Top = 1.26f, Twirl = AvatarTwirl.Sway, Pivot = V(0, 0.42f, 0) };
            }
            case "umbrella":
            {
                Form canopy = p => { var r = Round(p); var ribs = 0.05f * MathF.Pow(Math.Abs(MathF.Sin(Angle(p) * 4)), 1.5f) * r; var shell = Math.Abs(new Vector3(p.X / 0.98f, (p.Y - 0.42f - ribs) / 0.52f, p.Z / 0.98f).Length() - 1) * 0.52f - 0.022f; return Both(_ => shell, q => 0.44f + ribs - q.Y, 0.02f)(p) * 0.85f; };
                return new([
                    Part(own, canopy, [0xFF5A5A, 0xFFD23C, 0x4FA8F5, 0x55C86A], p => { var k = ((int)MathF.Floor(Angle(p) / MathF.Tau * 8) + 8) % 4; var e = Math.Abs(MathF.IEEERemainder(Angle(p) / MathF.Tau * 8, 1)) * 0.6f * Round(p); return P(k == 1 ? -e : e, k == 2 ? -e : e, k == 3 ? -e : e); }, 0.3f, 0.034f),
                    Part(own, Join(0.01f, Bar(V(0, 0.02f, 0), V(0, 1.02f, 0), 0.028f, 0.028f), Ball(0, 1.03f, 0, 0.045f, 0.06f, 0.045f)), [0xE8E8EE], gloss: 0.8f, grid: 0.02f), Part(hat, Dome(0.50f, 0.17f), [0x3B4668], gloss: 0.2f),
                ]) { Top = 1.10f, Twirl = AvatarTwirl.Sway, Pivot = V(0, 0.05f, 0) };
            }
        }
        throw new ArgumentException(id);
    }

    private static AvatarPart[] TopHat(Func<Form, Form> at, float size = 1) =>
    [
        Part(Bone.Hat, at(Join(0.05f, Tube(-0.02f, 0.78f, 0.42f, 0.48f, 0.05f), p => Tube(-0.06f, 0.01f, 0.72f, 0.72f, 0.03f)(p with { Y = p.Y - 0.16f * p.X * p.X }))), [0x2D2A38], gloss: 0.35f, grid: size < 1 ? 0.018f : 0.034f),
        Part(Bone.Hat, at(Tube(0.03f, 0.19f, 0.445f, 0.452f, 0.02f)), [Tone], gloss: 0.3f, grid: size < 1 ? 0.014f : 0.028f),
    ];

    // ---- For the face ----

    private static AvatarDress Front(string id)
    {
        const int on = Bone.Front;
        static Form Hoop(float r, float thick, float z = 0.03f) => p => new Vector2(new Vector2(Math.Abs(p.X) - 0.32f, p.Y).Length() - r, p.Z - z).Length() - thick;
        // To the ears, around the head.
        static Form Arms(float from) => Twice(Bar(V(from, 0.03f, 0.0f), V(0.84f, 0.06f, -0.55f), 0.024f, 0.024f));
        switch (id)
        {
            case "shades":
            {
                var lens = Line([new(0.07f, 0.13f), new(0.60f, 0.15f), new(0.56f, -0.08f), new(0.42f, -0.17f), new(0.22f, -0.16f), new(0.10f, -0.05f)]);
                Form both = Twice(p => Slab(lens, 0.05f, 0.07f, 0.03f)(p with { Z = p.Z + 0.34f * p.X * p.X }) * 0.85f);
                return new([Part(on, Join(0.01f, both, Bar(V(-0.1f, 0.10f, 0.05f), V(0.1f, 0.10f, 0.05f), 0.032f, 0.032f), Arms(0.58f)), [0x17161F, 0x6A7FC0], p => P(p.Z < -0.12f ? 1 : Math.Abs(MathF.IEEERemainder((Math.Abs(p.X) - p.Y * 0.7f) * 1.5f + 0.1f, 1)) * 0.3f - 0.018f), 1, 0.022f)]);
            }
            case "stars":
            {
                Form frame = Twice(p => { var d = Star(p.X - 0.32f, p.Y, 0.315f); return new Vector2(Math.Abs(d + 0.02f) - 0.03f, Math.Abs(p.Z - 0.05f + 0.25f * p.X * p.X) - 0.015f) is var q ? (Math.Min(Math.Max(q.X, q.Y), 0) + Vector2.Max(q, Vector2.Zero).Length() - 0.018f) * 0.55f : 0; });
                return new([Part(on, Join(0.01f, frame, Bar(V(-0.08f, 0.03f, 0.05f), V(0.08f, 0.03f, 0.05f), 0.026f, 0.026f), Arms(0.58f)), [0xFF4FA3, 0xFFE066], p => P(Dots(p with { Z = p.Z + 0.5f }, 0.014f, 26, 12)), 0.7f, 0.018f)]);
            }
            case "monocle":
                return new([
                    Part(on, p => new Vector2(new Vector2(p.X - 0.32f, p.Y).Length() - 0.205f, p.Z - 0.04f).Length() - 0.028f, [Gold], gloss: 0.9f, grid: 0.018f),
                    Part(on, p => { var x = Math.Clamp((p.X - 0.50f) / 0.24f, 0, 1); return Vector3.Distance(p, V(0.50f + 0.24f * x, -0.12f - 0.42f * MathF.Sin(x * 2.4f), 0.02f - 0.30f * x)) - 0.016f - 0.006f * MathF.Sin(x * 60); }, [Gold], gloss: 0.9f, grid: 0.014f),
                ]) ;
            case "stache":
                return new([Part(on, Twice(Join(0.03f, Bar(V(0.02f, 0.0f, 0.05f), V(0.20f, -0.05f, 0.02f), 0.060f, 0.055f), Bar(V(0.20f, -0.05f, 0.02f), V(0.36f, 0.02f, -0.04f), 0.055f, 0.035f), Bar(V(0.36f, 0.02f, -0.04f), V(0.40f, 0.12f, -0.05f), 0.035f, 0.026f), Bar(V(0.40f, 0.12f, -0.05f), V(0.33f, 0.15f, -0.03f), 0.026f, 0.016f))), [0x3A2417], gloss: 0.25f, grid: 0.018f)]) { Place = AvatarPlace.Lip };
            case "beard":
            {
                var beard = Join(0.08f, Ball(0, -0.30f, -0.02f, 0.44f, 0.24f, 0.17f), Ball(0, -0.56f, 0.03f, 0.34f, 0.26f, 0.15f), Bar(V(0, -0.72f, 0.05f), V(0.05f, -1.06f, 0.10f), 0.20f, 0.03f), Twice(Bar(V(0.38f, -0.18f, -0.08f), V(0.62f, 0.14f, -0.34f), 0.12f, 0.07f)));
                return new([Part(on, Join(0.02f, beard, Twice(Bar(V(0.03f, 0.0f, 0.05f), V(0.30f, -0.09f, 0.0f), 0.062f, 0.026f))), [0xF1EEF3, 0xD3CEDD], p => P(MathF.Sin(p.X * 26 + MathF.Sin(p.Y * 9) * 1.4f) * 0.02f + 0.006f), grid: 0.026f)]) { Place = AvatarPlace.Lip };
            }
            case "disguise":
                return new([
                    Part(on, Join(0.01f, Hoop(0.20f, 0.034f, 0.04f), Bar(V(-0.13f, 0.04f, 0.05f), V(0.13f, 0.04f, 0.05f), 0.03f, 0.03f), Arms(0.52f)), [0x1D1B24], gloss: 0.7f, grid: 0.02f),
                    Part(on, Twice(Bar(V(0.17f, 0.27f, 0.05f), V(0.47f, 0.31f, 0.0f), 0.060f, 0.045f)), [0x2A1C16], grid: 0.022f),
                    Part(on, Join(0.05f, Bar(V(0, 0.02f, 0.08f), V(0, -0.16f, 0.24f), 0.065f, 0.105f), Twice(Ball(0.085f, -0.17f, 0.17f, 0.065f, 0.055f, 0.07f))), [0xF7B48E], gloss: 0.3f, grid: 0.022f),
                    Part(on, Twice(Join(0.03f, Bar(V(0.03f, -0.29f, 0.20f), V(0.17f, -0.32f, 0.15f), 0.070f, 0.066f), Bar(V(0.17f, -0.32f, 0.15f), V(0.27f, -0.37f, 0.08f), 0.066f, 0.035f))), [0x2A1C16], grid: 0.022f),
                ]);
            case "clown": return new([Part(on, Ball(0, 0, 0.06f, 0.155f, 0.15f, 0.145f), [0xFF2E38], gloss: 0.9f, grid: 0.022f, glow: 0.12f)]) { Place = AvatarPlace.Nose };
            case "patch":
                return new([
                    Part(on, p => Slab(Line([new(-0.52f, 0.13f), new(-0.14f, 0.14f), new(-0.15f, -0.08f), new(-0.30f, -0.20f), new(-0.46f, -0.12f)]), 0.03f, 0.05f, 0.022f)(p with { Z = p.Z + 0.30f * (p.X + 0.32f) * (p.X + 0.32f) - 0.0f }), [0x1D1B24], gloss: 0.3f, grid: 0.02f),
                    Part(on, Join(0.01f, Bar(V(-0.16f, 0.12f, 0.02f), V(0.30f, 0.30f, -0.05f), 0.020f, 0.020f), Bar(V(0.30f, 0.30f, -0.05f), V(0.66f, 0.40f, -0.38f), 0.020f, 0.020f), Bar(V(-0.50f, 0.10f, 0.0f), V(-0.86f, 0.02f, -0.45f), 0.020f, 0.020f)), [0x1D1B24], grid: 0.016f),
                ]);
            case "snorkel":
            {
                var line = Line([new(-0.60f, 0.20f), new(0.60f, 0.20f), new(0.62f, -0.06f), new(0.44f, -0.22f), new(0.14f, -0.20f), new(0, -0.08f), new(-0.14f, -0.20f), new(-0.44f, -0.22f), new(-0.62f, -0.06f)]);
                Form frame = p => { var d = line(new(p.X, p.Y)); return new Vector2(d + 0.02f, p.Z - 0.03f + 0.36f * p.X * p.X).Length() - 0.052f; };
                return new([
                    Part(on, p => frame(p) * 0.8f, [0x2F9BE8], gloss: 0.6f, grid: 0.024f), Part(on, Twice(Bar(V(0.62f, 0.05f, -0.10f), V(0.88f, 0.10f, -0.55f), 0.045f, 0.045f)), [0x22242E], grid: 0.024f),
                    Part(on, Join(0.05f, Bar(V(0.30f, -0.40f, 0.06f), V(0.72f, -0.40f, -0.06f), 0.055f, 0.055f), Bar(V(0.72f, -0.40f, -0.06f), V(0.98f, 0.0f, -0.16f), 0.055f, 0.055f), Bar(V(0.98f, 0.0f, -0.16f), V(1.0f, 0.78f, -0.18f), 0.055f, 0.055f)), [0xFF7A1F, White], p => P(p.Y < 0.60f ? 1 : -1), 0.5f, 0.024f),
                ]);
            }
            case "cucumber":
                return new([Part(on, Turn(Twice(p => { var r = new Vector2(p.X - 0.32f, p.Y).Length(); var (a, b) = (r - 0.195f, Math.Abs(p.Z - 0.05f + 0.14f * p.X) - 0.018f); return Math.Min(Math.Max(a, b), 0) + new Vector2(Math.Max(a, 0), Math.Max(b, 0)).Length() - 0.022f; }), Matrix4x4.CreateRotationZ(0.05f)), [0xD9F2A6, 0x3E8E33, 0xF6FCDD], p =>
                {
                    var (x, y) = (Math.Abs(p.X) - 0.32f, p.Y);
                    var r = new Vector2(x, y).Length();
                    var a = MathF.IEEERemainder(MathF.Atan2(x, y), MathF.Tau / 6);
                    return P(0.182f - r, new Vector2(r - 0.095f, a * r * 1.8f).Length() - 0.026f);
                }, 0.6f, 0.014f)]);
        }
        throw new ArgumentException(id);
    }

    // ---- Outfits ----

    /// <summary>The trunk without a hood, a little larger than who is inside.</summary>
    private static Form Shirt(float by = 0.012f) => Fatter(Join(0.12f, Torso, Ball(0, 0.96f, -0.02f, 0.34f, 0.12f, 0.29f)), by);
    private static AvatarPart Trunk(Form f, uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, float grid = 0.036f) => Part(Spine, f, coats, paint, gloss, grid);
    private static AvatarPart Arms(uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, float by = 0.012f, Form? form = null) => Part(ArmBones, form ?? Fatter(Sleeve, by), coats, paint, gloss);
    /// <summary>Trousers and shoes. The shoe begins where <paramref name="ankle"/> is.</summary>
    private static AvatarPart Pants(uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, float ankle = 0.58f, Form? form = null, float by = 0.010f) => Part(LegBones, form ?? Fatter(LegForm, by), coats, paint ?? (p => P(ankle - p.Z)), gloss);
    private static AvatarPart Mitts(uint[] coats, float gloss = 0, Func<Vector3, Vector4>? paint = null) => Part(HandBones, Fatter(HandForm, 0.012f), coats, paint, gloss, 0.028f);
    /// <summary>A skirt over the thighs that comes along when it walks.</summary>
    private static (int, int, float) Skirt(Vector3 p) => p.Z < 0.12f ? Spine(p) : (Bone.Hips, p.X > 0 ? Bone.LegA : Bone.LegB, 0.55f * Step(0.12f, 0.45f, p.Z) * Step(0, 0.2f, Math.Abs(p.X)));
    private static float Cuff(Vector3 p, float wide = 0.10f) => Wrist - wide - Math.Abs(p.X);

    private static AvatarDress Outfit(string id)
    {
        switch (id)
        {
            case "tux":
                return new([
                    Trunk(Shirt(), [Black, White, 0x15141B, 0x15141B], p => P(p.Z < 0 ? 1 : Math.Abs(p.X) - 0.02f - 0.30f * (p.Y - 0.36f), p.Z < 0.1f || p.Y < 0.40f ? 1 : Math.Abs(Math.Abs(p.X) - 0.07f - 0.30f * (p.Y - 0.36f)) - 0.05f, Oval(p, 0, 0.24f, 0.03f, 0.03f)), 0.12f, 0.028f),
                    Trunk(Join(0.02f, Ball(0, 0.60f, 0.40f, 0.024f, 0.024f, 0.02f), Ball(0, 0.72f, 0.375f, 0.024f, 0.024f, 0.02f)), [0x15141B], gloss: 0.9f, grid: 0.012f),
                    Trunk(Join(0.02f, Twice(Flat(Bar(V(0.05f, 0.93f, 0.36f), V(0.21f, 0.93f, 0.34f), 0.045f, 0.115f), V(0.1f, 0.93f, 0.35f), V(1, 1, 0.6f))), Ball(0, 0.93f, 0.375f, 0.055f, 0.06f, 0.05f)), [Tone], gloss: 0.35f, grid: 0.020f),
                    Arms([Black, White], p => P(Cuff(p, 0.055f)), 0.12f), Pants([Black, 0x15141B], gloss: 0.3f),
                ]) { Legs = false };
            case "hero":
            {
                Form cape = p => { var x = Math.Abs(p.X); var wide = 0.40f + 0.52f * (0.96f - p.Y); var z = p.Z + 0.34f + 0.05f * MathF.Cos(p.X * 9) * Step(0.8f, 0.2f, p.Y) - 0.10f * x; var (a, b) = (Math.Max(x - wide, Math.Max(p.Y - 0.98f, -0.18f - p.Y)), Math.Abs(z) - 0.015f); return (Math.Min(Math.Max(a, b), 0) + new Vector2(Math.Max(a, 0), Math.Max(b, 0)).Length() - 0.022f) * 0.75f; };
                return new([
                    Trunk(Shirt(), [Tone, 0xE33B3B, Gold, White], p => P(p.Y - 0.24f + 0.35f * Math.Max(0, Math.Abs(p.X) - 0.18f), Math.Min(Math.Abs(p.Y - 0.29f) - 0.045f, p.Z < 0 ? 1 : Star(p.X, p.Y - 0.67f, 0.19f)), Oval(p, 0, 0.29f, 0.075f, 0.055f)), 0.25f, 0.028f),
                    Part(p => (Bone.Chest, p.X > 0 ? Bone.BackA : Bone.BackB, Step(0.8f, 0.1f, p.Y) * Math.Min(1, Math.Abs(p.X) * 2.5f)), cape, [0xE33B3B, 0xB92A34], p => P(MathF.Cos(p.X * 9) * 0.05f + 0.025f), 0.1f),
                    Trunk(Ring(0.95f, 0.33f, 0.06f), [0xE33B3B]), Arms([Tone, 0xE33B3B], p => P(Cuff(p, 0.20f)), 0.25f), Pants([Tone, 0xE33B3B], gloss: 0.3f, ankle: 0.42f), Mitts([0xE33B3B], 0.25f),
                ]) { Legs = false, Hands = false, Back = V(0.25f, 0.9f, -0.3f), Flaps = 0.7f, Flap = 0.10f };
            }
            case "robe":
                return new([
                    Part(Skirt, Fatter(Join(0.16f, Torso, Ball(0, 0.10f, 0.24f, 0.60f, 0.30f, 0.52f), Ball(0, 0.97f, -0.05f, 0.42f, 0.13f, 0.34f)), 0.02f), [0x5B3FB5, 0xFFDE59, 0x47309A], p => P(p.Y is > 0.30f and < 0.44f ? 1 : Stars(p with { Y = p.Y + 0.10f }, 0.075f, 9, 3.6f), p.Y < -0.12f || Math.Abs(p.X) < 0.02f && p.Z > 0 ? -1 : 1), grid: 0.032f),
                    Trunk(Join(0.02f, p => new Vector2((Round(p with { Z = p.Z * 1.12f }) - 0.51f) * 0.9f, p.Y - 0.36f).Length() - 0.042f, Bar(V(0.12f, 0.36f, 0.47f), V(0.17f, 0.12f, 0.66f), 0.03f, 0.03f), Ball(0.175f, 0.08f, 0.69f, 0.05f, 0.06f, 0.05f)), [Gold], gloss: 0.3f, grid: 0.026f),
                    // Its sleeves are far too wide.
                    Arms([0x5B3FB5, 0xFFDE59], p => P(Wrist - 0.05f - Math.Abs(p.X)), form: Join(0.05f, Sleeve, Twice(Bar(V(Elbow - 0.05f, 0.79f, 0.02f), V(Wrist - 0.10f, 0.74f, 0.02f), 0.15f, 0.215f)))),
                ]);
            case "astro":
            {
                AvatarPart Lamp(uint c, float x, float later) => Trunk(Ball(x, 0.70f, 0.435f, 0.035f, 0.035f, 0.025f), [c], gloss: 0.8f, grid: 0.012f) with { Blinks = 0.6f, Later = later };
                return new([
                    Trunk(Shirt(0.05f), [0xF1F3F8, Tone], p => P(Math.Abs(p.Y - 0.22f) - 0.035f), 0.2f), Trunk(Ring(1.0f, 0.40f, 0.075f), [0x98A4BA], gloss: 0.85f), Trunk(Block(V(0, 0.60f, 0.38f), V(0.46f, 0.32f, 0.10f), 0.04f), [0xC3CBDA, 0x4A556E], p => P(Math.Max(Math.Abs(p.Y - 0.53f) - 0.035f, Math.Abs(p.X) - 0.15f)), 0.5f, 0.026f),
                    Lamp(0xFF5252, -0.12f, 0), Lamp(0xFFD23C, 0, 0.33f), Lamp(0x4BE07A, 0.12f, 0.66f), Arms([0xF1F3F8, Tone, 0x98A4BA], p => P(Math.Abs(Math.Abs(p.X) - 0.56f) - 0.035f, Cuff(p)), 0.2f, 0.035f), Mitts([0x98A4BA], 0.3f),
                    Pants([0xF1F3F8, 0x98A4BA, Tone], p => P(0.60f - p.Z, Math.Abs(p.Z - 0.36f) - 0.03f), 0.25f, by: 0.03f),
                ]) { Legs = false, Hands = false };
            }
            case "knight":
                return new([
                    Trunk(Shirt(0.03f), [0xAEB9CB, 0x6E7A92], p => P(Math.Min(Math.Abs(p.Y - 0.12f) - 0.012f, Math.Abs(p.Y - 0.24f) - 0.012f)), 0.95f), Trunk(p => Both(Fatter(Torso, 0.055f), Block(V(0, 0.55f, 0.5f), V(0.52f, 0.95f, 0.9f), 0.03f))(p), [Tone, White, Dark], p => P(p.Z < 0 ? 1 : Least(Math.Max(Math.Abs(p.X) - 0.045f, Math.Abs(p.Y - 0.58f) - 0.20f), Math.Max(Math.Abs(p.X) - 0.15f, Math.Abs(p.Y - 0.63f) - 0.045f)), 0.225f - Math.Abs(p.X)), 0.1f, 0.028f),
                    Trunk(Ring(0.97f, 0.34f, 0.07f), [0x8C98AE], gloss: 0.95f), Part(Sides(Bone.UpperA, Bone.UpperB), Twice(Join(0.02f, Ball(0.44f, 0.84f, 0.02f, 0.23f, 0.20f, 0.23f), Ball(0.60f, 0.80f, 0.02f, 0.15f, 0.185f, 0.19f))), [0xC3CCDB, 0x6E7A92], p => P(Math.Abs(Math.Abs(p.X) - 0.56f) - 0.012f), 0.95f, 0.03f),
                    Arms([0xAEB9CB, 0x6E7A92], p => P(Math.Min(Math.Abs(Math.Abs(p.X) - Elbow) - 0.02f, Cuff(p))), 0.95f, 0.018f), Mitts([0xAEB9CB], 0.9f), Pants([0xAEB9CB, 0x6E7A92], p => P(Math.Abs(p.Z - 0.52f) - 0.02f), 0.95f, by: 0.02f),
                ]) { Legs = false, Hands = false };
            case "holiday":
            {
                static float Bloom(Vector3 p, float x, float y, float s) { if (p.Z < 0) return 1; var (dx, dy) = (p.X - x, p.Y - y); return new Vector2(dx, dy).Length() - s * (0.70f + 0.30f * MathF.Cos(MathF.Atan2(dx, dy) * 5)); }
                (float X, float Y, float S)[] at = [(-0.28f, 0.28f, 0.13f), (0.26f, 0.44f, 0.13f), (0.12f, 0.12f, 0.11f), (-0.30f, 0.62f, 0.10f)];
                uint[] lei = [0xFF5FA2, 0xFFD23C, 0xFF8A3C, White];
                return new([
                    Trunk(Shirt(0.02f), [Tone, White, 0xFFD23C, Dark], p => P(at.Min(a => Bloom(p, a.X, a.Y, a.S)), at.Min(a => Oval(p, a.X, a.Y, 0.030f, 0.030f)), p.Z > 0 ? Math.Abs(p.X) - 0.008f : 1), grid: 0.026f),
                    .. Enumerable.Range(0, 4).Select(k => Trunk(Join(0.02f, [.. Enumerable.Range(0, 4).Select(i => { var (s, c) = MathF.SinCos((i * 4 + k) * MathF.Tau / 16); return Ball(s * 0.40f, 0.86f - 0.16f * c, 0.06f + c * 0.34f, 0.090f, 0.080f, 0.085f); })]), [lei[k]], grid: 0.028f)),
                    Arms([Skin, Tone, Dark], p => P(Math.Abs(p.X) - Elbow + 0.02f, Math.Abs(Math.Abs(p.X) - Elbow + 0.04f) - 0.015f), form: Join(0.02f, Fatter(Sleeve, -0.018f), Twice(Bar(V(0.34f, 0.80f, 0.02f), V(Elbow - 0.06f, 0.79f, 0.02f), 0.175f, 0.185f)))),
                    Pants([Skin, 0xF2E3C2, 0xC97B3C], p => P(p.Z - 0.42f, Math.Max(0.60f - p.Z, p.Z < 0.74f ? 1 : -1))),
                ]) { Legs = false };
            }
            case "sweater":
            {
                static float Zig(Vector3 p, float y, float deep, int n) => Math.Abs(p.Y - y - deep * (Math.Abs(MathF.IEEERemainder(Angle(p) * n / MathF.Tau, 1)) * 4 - 1)) - 0.022f;
                AvatarPart Bulbs(uint c, int from) => Trunk(Join(0.005f, [.. Enumerable.Range(0, 3).Select(i => { var a = (from + i * 3 - 4) * 0.27f; var (s, z) = MathF.SinCos(a); return Ball(s * 0.485f, 0.52f + 0.05f * MathF.Cos(a * 6), z * 0.435f + 0.01f, 0.042f, 0.050f, 0.042f); })]), [c], gloss: 0.8f, grid: 0.016f) with { Blinks = 0.9f, Later = from / 3f };
                return new([
                    Trunk(Shirt(0.03f), [0xC9323A, White, 0x2F8F4E, 0x2F8F4E], p => P(Math.Min(Zig(p, 0.72f, 0.035f, 14), Zig(p, 0.30f, 0.035f, 14)), Math.Abs(p.Y - 0.51f) - 0.13f, p.Y > 0.97f || p.Y < 0.04f ? -1 : 1), grid: 0.024f), Bulbs(0xFFE14A, 0), Bulbs(0xFF5FC2, 1), Bulbs(0x56D7FF, 2),
                    Arms([0xC9323A, White, 0x2F8F4E], p => P(Math.Abs(Math.Abs(p.X) - 0.62f) - 0.03f, Cuff(p, 0.11f)), by: 0.028f), Pants([0x4A5A86, 0x7A4A2C]),
                ]) { Legs = false };
            }
            case "spa":
                return new([
                    Part(Skirt, Fatter(Join(0.14f, Torso, Ball(0, 0.12f, 0.20f, 0.57f, 0.29f, 0.48f)), 0.03f), [0xF7F3EF, Tone, Skin], p => P(Math.Abs(p.Y - 0.36f) - 0.05f, p.Z < 0 || p.Y < 0.46f ? 1 : Math.Abs(p.X) - 0.24f * (p.Y - 0.44f)), grid: 0.032f),
                    Trunk(Join(0.05f, Twice(Bar(V(0.03f, 0.46f, 0.44f), V(0.22f, 0.98f, 0.24f), 0.07f, 0.095f)), Ball(0, 1.0f, -0.18f, 0.36f, 0.12f, 0.20f)), [0xE9E2DA], grid: 0.034f), Trunk(Join(0.02f, Twice(Ball(0.09f, 0.36f, 0.50f, 0.085f, 0.055f, 0.035f)), Twice(Bar(V(0.03f, 0.35f, 0.50f), V(0.09f, 0.18f, 0.56f), 0.028f, 0.030f))), [Tone], grid: 0.020f),
                    Arms([0xF7F3EF, 0xE9E2DA], p => P(Cuff(p, 0.13f)), by: 0.030f),
                    // Slippers that look back.
                    Pants([Skin, 0xFFB3D1, 0x2B2026, White], p => { var x = Math.Abs(p.X) - 0.31f; return P(0.56f - p.Z, p.Z < 0.7f ? 1 : Least(new Vector2(Math.Abs(x) - 0.065f, p.Y - 0.25f).Length() - 0.024f, new Vector2(x, p.Y - 0.19f).Length() - 0.018f)); }, form: Join(0.03f, Fatter(LegForm, 0.012f), Twice(Join(0.01f, Bar(V(0.24f, 0.36f, 0.72f), V(0.21f, 0.62f, 0.66f), 0.05f, 0.045f), Bar(V(0.38f, 0.36f, 0.72f), V(0.42f, 0.62f, 0.66f), 0.05f, 0.045f))))),
                ]) { Legs = false };
            case "tutu":
            {
                Form Ruffle(float y, float r, float deep, int n, float turn) => p => { var (a, b) = (Round(p) - r, Math.Abs(p.Y - y - deep * MathF.Sin(Angle(p) * n + turn) * Step(0.4f, r, Round(p)) + 0.10f * (Round(p) - 0.4f)) - 0.014f); return (Math.Min(Math.Max(a, b), 0) + new Vector2(Math.Max(a, 0), Math.Max(b, 0)).Length() - 0.022f) * 0.55f; };
                return new([
                    Trunk(Shirt(), [0xFF8CC0, Skin, 0xFFD6E8], p => P(0.80f + 0.10f * Math.Abs(p.X) - p.Y - (p.Z > 0 ? 0.04f * MathF.Cos(p.X * 9) : 0), Math.Abs(p.Y - 0.37f) - 0.028f), 0.3f, 0.028f), Trunk(Ruffle(0.40f, 0.86f, 0.045f, 13, 0), [0xFFC1DD], grid: 0.032f), Trunk(Ruffle(0.31f, 0.92f, 0.05f, 12, 1), [0xFF9CCB], grid: 0.032f),
                    Trunk(Join(0.01f, Ball(0, 0.74f, 0.385f, 0.045f, 0.05f, 0.03f), Twice(Ball(0.09f, 0.75f, 0.37f, 0.075f, 0.055f, 0.03f))), [0xFFF1F7], gloss: 0.4f, grid: 0.018f),
                    Arms([Skin, 0xFF8CC0], p => P(Math.Abs(p.X) - 0.50f), form: Join(0.02f, Fatter(Sleeve, -0.02f), Twice(Ball(0.44f, 0.83f, 0.02f, 0.19f, 0.19f, 0.20f)))), Pants([0xFFEAF3, 0xFF8CC0], p => P(Math.Min(0.60f - p.Z, Math.Abs(p.Z - 0.44f - 0.5f * (p.Y - 0.15f)) - 0.02f)), 0.2f),
                ]) { Legs = false };
            }
            case "bee":
                return new([
                    Trunk(Shirt(0.03f), [0xFFCB2E, 0x2E2833], p => P(Math.Min(Math.Abs(p.Y - 0.52f) - 0.075f, Math.Abs(p.Y - 0.20f) - 0.075f))), Part(Sides(Bone.BackA, Bone.BackB), Twice(Join(0.03f, Flat(Bar(V(0.42f, 0.86f, -0.20f), V(1.00f, 1.14f, -0.24f), 0.08f, 0.25f), V(0.7f, 1, -0.22f), V(1, 1, 0.14f)), Flat(Bar(V(0.42f, 0.80f, -0.20f), V(0.94f, 0.66f, -0.22f), 0.07f, 0.17f), V(0.7f, 0.7f, -0.22f), V(1, 1, 0.16f)))), [0xE6F6FF, 0xA9D8F0], p => P(MathF.Abs(MathF.Sin(p.X * 11 + p.Y * 6)) * 0.05f - 0.008f), 0.7f, 0.026f, 0.15f),
                    Trunk(Join(0.07f, Ball(0, 1.0f, 0, 0.42f, 0.11f, 0.34f)), [0xFFF0C2]), Arms([0xFFCB2E, 0x2E2833], p => P(Math.Min(Math.Abs(Math.Abs(p.X) - 0.62f) - 0.05f, Cuff(p, 0.10f)))), Mitts([0x2E2833]), Pants([0x2E2833, 0x2E2833]),
                    Part(Bone.Tail, Join(0.06f, Ball(0.34f, 0.24f, -0.36f, 0.20f, 0.18f, 0.18f), Bar(V(0.46f, 0.26f, -0.38f), V(0.74f, 0.34f, -0.36f), 0.09f, 0.01f)), [0x2E2833], gloss: 0.4f),
                ]) { Legs = false, Hands = false, Tail = false, Back = V(0.36f, 0.82f, -0.2f), Flaps = 9, Flap = 0.16f };
            case "dino":
            {
                var tail = Join(0.1f, Bar(V(0.1f, 0.14f, -0.38f), V(0.86f, 0.16f, -0.30f), 0.27f, 0.17f), Bar(V(0.86f, 0.16f, -0.30f), V(1.14f, 0.66f, -0.26f), 0.17f, 0.04f));
                var spikes = Join(0.01f, Bar(V(0.58f, 0.32f, -0.32f), V(0.60f, 0.58f, -0.32f), 0.12f, 0.02f), Bar(V(0.84f, 0.30f, -0.30f), V(0.78f, 0.54f, -0.30f), 0.10f, 0.02f), Bar(V(1.02f, 0.44f, -0.28f), V(0.88f, 0.66f, -0.28f), 0.08f, 0.02f));
                return new([
                    Trunk(Shirt(0.03f), [0x62B84A, 0xF7E7A0, 0xE3CC78, 0x3F8E33], p => P(Oval(p, 0, 0.44f, 0.30f, 0.46f), Math.Max(Oval(p, 0, 0.44f, 0.30f, 0.46f), Math.Abs(MathF.IEEERemainder(p.Y * 6, 1)) * 0.16f - 0.014f), p.Z > 0.25f ? 1 : Dots(p, 0.06f, 9, 4))), Part(Bone.Tail, tail, [0x62B84A, 0x3F8E33], p => P(Dots(p, 0.05f, 14, 5))), Part(Bone.Tail, spikes, [0xFF9A3C], grid: 0.028f),
                    Part(Sides(Bone.UpperA, Bone.UpperB), Twice(Join(0.01f, Bar(V(0.40f, 0.92f, 0), V(0.42f, 1.10f, -0.02f), 0.09f, 0.015f), Bar(V(0.58f, 0.90f, 0), V(0.62f, 1.06f, -0.02f), 0.08f, 0.015f))), [0xFF9A3C], grid: 0.026f),
                    Arms([0x62B84A, 0x3F8E33], p => P(Dots(new(p.Y - 0.8f, Math.Abs(p.X), p.Z), 0.045f, 3, 7))), Part(HandBones, Join(0.01f, Fatter(HandForm, 0.015f), Twice(Bar(V(Wrist + 0.20f, 0.80f, 0.08f), V(Wrist + 0.31f, 0.78f, 0.10f), 0.04f, 0.008f)), Twice(Bar(V(Wrist + 0.22f, 0.80f, -0.02f), V(Wrist + 0.33f, 0.78f, -0.02f), 0.04f, 0.008f))), [0x62B84A, White], p => P(Wrist + 0.235f - Math.Abs(p.X)), 0.2f, 0.024f),
                    Pants([0x62B84A, White], p => P(0.83f - p.Z), 0.2f, form: Join(0.02f, Fatter(LegForm, 0.03f), Twice(Join(0.005f, [.. new[] { 0.19f, 0.31f, 0.43f }.Select(x => Bar(V(x, 0.09f, 0.80f), V(x, 0.07f, 0.95f), 0.065f, 0.015f))])))),
                ]) { Legs = false, Hands = false, Tail = false };
            }
            case "lobster":
            {
                var (w, y, z) = (Wrist, 0.80f, 0.02f);
                // The thumb is the half of the claw that moves.
                Form claw = Twice(Join(0.05f, Ball(w + 0.16f, y, z - 0.02f, 0.24f, 0.13f, 0.22f), Bar(V(w + 0.28f, y, z - 0.08f), V(w + 0.56f, y, z + 0.06f), 0.13f, 0.035f)));
                Form pinch = Twice(Bar(V(w + 0.16f, y, z + 0.18f), V(w + 0.42f, y, z + 0.27f), 0.10f, 0.03f));
                return new([
                    Trunk(Shirt(0.03f), [0xE2382E, 0xB3241F, 0xFF8A66], p => P(Math.Abs(MathF.IEEERemainder(p.Y * 5.2f, 1)) * 0.19f - 0.014f, Math.Max(Oval(p, 0, 0.42f, 0.26f, 0.46f), 0.012f - Math.Abs(MathF.IEEERemainder(p.Y * 5.2f, 1)) * 0.19f)), 0.65f, 0.028f),
                    Arms([0xE2382E, 0xB3241F], p => P(Math.Abs(MathF.IEEERemainder(p.X * 6, 1)) * 0.16f - 0.014f), 0.65f), Part(Sides(Bone.HandA, Bone.HandB), claw, [0xE2382E, 0xFFB08A], p => P(Math.Abs(p.X) < w + 0.5f ? 1 : -1), 0.7f, 0.028f), Part(Sides(Bone.HandA, Bone.HandB), pinch, [0xC92C25], gloss: 0.7f, grid: 0.026f),
                    Part(Bone.Chest, Twice(Join(0.03f, Bar(V(0.44f, 0.46f, 0.04f), V(0.74f, 0.52f, 0.10f), 0.05f, 0.04f), Bar(V(0.74f, 0.52f, 0.10f), V(0.84f, 0.34f, 0.16f), 0.04f, 0.015f), Bar(V(0.44f, 0.28f, 0.04f), V(0.74f, 0.30f, 0.12f), 0.05f, 0.04f), Bar(V(0.74f, 0.30f, 0.12f), V(0.82f, 0.12f, 0.18f), 0.04f, 0.015f))), [0xC92C25], gloss: 0.6f, grid: 0.022f),
                    Part(Bone.Tail, Join(0.02f, [Bar(V(0.1f, 0.12f, -0.36f), V(0.86f, 0.24f, -0.32f), 0.20f, 0.12f), .. Enumerable.Range(0, 5).Select(i => { var (s, c) = MathF.SinCos(-0.5f + i * 0.5f); return Flat(Bar(V(0.86f, 0.24f, -0.32f), V(0.86f + c * 0.30f, 0.24f + s * 0.34f, -0.32f), 0.05f, 0.10f), V(0.9f, 0.24f, -0.32f), V(1, 1, 0.5f)); })]), [0xE2382E, 0xB3241F], p => P(Math.Abs(MathF.IEEERemainder(p.X * 6, 1)) * 0.16f - 0.012f + (p.X > 0.85f ? 1 : 0)), 0.6f),
                    Pants([0xE2382E, 0xB3241F], gloss: 0.6f),
                ]) { Legs = false, Hands = false, Tail = false };
            }
            case "chicken":
            {
                float Scales(Vector3 p) { var (v, row) = (p.Y * 6.5f, MathF.Floor(p.Y * 6.5f)); var u = Angle(p) * 13 / MathF.Tau + (((int)row & 1) == 0 ? 0 : 0.5f); u = MathF.IEEERemainder(u, 1); return Math.Abs(new Vector2(u, v - row - 0.9f).Length() - 0.62f) * 0.12f - 0.010f; }
                var wing = Twice(Join(0.03f, [Fatter(Sleeve, 0.02f), .. Enumerable.Range(0, 6).Select(i => { var x = 0.46f + i * 0.115f; return Flat(Bar(V(x, 0.74f, 0), V(x + 0.05f, 0.50f - 0.02f * i, -0.02f), 0.085f, 0.070f), V(x, 0.7f, 0), V(1, 1, 0.6f)); })]));
                return new([
                    Trunk(Join(0.12f, Shirt(0.04f), Ball(0, 0.30f, 0.05f, 0.56f, 0.38f, 0.48f)), [0xFFFDF6, 0xDCD4C6], p => P(Scales(p)), grid: 0.028f), Arms([0xFFFDF6, 0xDCD4C6], p => P(p.Y > 0.72f ? 1 : MathF.Cos((Math.Abs(p.X) - 0.46f) / 0.115f * MathF.Tau) * -0.02f - 0.013f), form: wing),
                    Part(Bone.Tail, Join(0.02f, [.. Enumerable.Range(0, 4).Select(i => Flat(Bar(V(0.2f, 0.2f, -0.36f), V(0.98f - i * 0.12f, 0.36f + i * 0.20f, -0.34f), 0.10f, 0.12f), V(0.5f, 0.4f, -0.35f), V(1, 1, 0.5f)))]), [0xFFFDF6]), Trunk(Join(0.02f, Twice(Ball(0.055f, 0.86f, 0.36f, 0.06f, 0.11f, 0.05f))), [Red], gloss: 0.3f, grid: 0.02f),
                    Pants([0xFFA92E, 0xE58A14], p => P(Math.Abs(MathF.IEEERemainder(p.Z * 7, 1)) * 0.14f - 0.010f), 0.3f, form: Twice(Join(0.04f, Bar(Leg, V(0.29f, 0.13f, 0.60f), 0.12f, 0.085f), Bar(V(0.29f, 0.12f, 0.62f), V(0.31f, 0.40f, 0.74f), 0.085f, 0.065f), Bar(V(0.29f, 0.12f, 0.62f), V(0.13f, 0.33f, 0.76f), 0.07f, 0.055f), Bar(V(0.29f, 0.12f, 0.62f), V(0.48f, 0.33f, 0.76f), 0.07f, 0.055f)))),
                ]) { Legs = false, Tail = false };
            }
            case "hotdog":
                return new([
                    Trunk(Twice(Join(0.04f, Ball(0.36f, 0.46f, 0.02f, 0.28f, 0.62f, 0.40f))), [0xE9A652, 0xFBE3B2], p => P(p.Z < 0.05f ? 1 : Math.Abs(p.X) - 0.31f - 0.35f * Math.Abs(p.Y - 0.46f) * 0.3f), 0.15f),
                    Trunk(Join(0.05f, Bar(V(0, -0.10f, 0.26f), V(0, 1.0f, 0.18f), 0.235f, 0.235f)), [0xC9482C, 0xFFD21F], p => P(p.Z < 0.2f ? 1 : Math.Abs(p.X - 0.11f * MathF.Sin(p.Y * 17)) - 0.040f), 0.75f, 0.022f), Trunk(Shirt(-0.02f), [0xE9A652]), Arms([0xE9A652, 0xFBE3B2], p => P(Cuff(p)), 0.1f),
                ]);
            case "banana":
            {
                Form Peel(float turn, float drop) => Turn(p => { var t = Math.Clamp((p.X - 0.30f) / 0.52f, 0, 1); var mid = V(0.30f + 0.52f * t, 0.90f + 0.16f * MathF.Sin(t * 2.2f) - drop * t * t, 0); var q = p - mid; return new Vector3(q.X, q.Y * 1.0f, q.Z * 0.42f).Length() - (0.115f - 0.085f * t * t); }, Matrix4x4.CreateRotationY(turn));
                return new([
                    Trunk(Shirt(0.02f), [0xFFD92E, 0xFFF6D2, 0x8A5A1E, 0xE0B21A], p => P(0.80f + 0.06f * MathF.Cos(Angle(p) * 4) - p.Y, Least(Oval(p, 0.20f, 0.36f, 0.035f, 0.055f), Oval(p, -0.16f, 0.22f, 0.030f, 0.045f), Oval(p, -0.24f, 0.56f, 0.025f, 0.035f), Oval(p, 0.06f, 0.10f, 0.022f, 0.03f)), p.Y > 0.72f ? 1 : Math.Abs(MathF.IEEERemainder(Angle(p) * 5 / MathF.Tau, 1)) * 0.6f - 0.010f), 0.2f, 0.026f),
                    // The peel hangs open around its neck.
                    Trunk(Join(0.02f, Peel(0.35f, 0.46f), Peel(-0.75f, 0.52f), Peel(-2.4f, 0.52f), Peel(-3.5f, 0.46f)), [0xFFD92E, 0xFFF6D2, 0x8A5A1E], p => P(Round(p) < 0.66f && p.Y > 0.86f ? -1 : 1, 0.79f - Round(p)), 0.2f, 0.028f),
                    Arms([0xFFF6D2, 0xFFD92E], p => P(Cuff(p, 0.14f)), 0.1f), Pants([0xFFD92E, 0x8A5A1E], ankle: 0.66f, gloss: 0.2f),
                ]) { Legs = false };
            }
            case "toast":
            {
                var bread = Line([new(-0.54f, -0.06f), new(0.54f, -0.06f), new(0.54f, 0.62f), new(0.66f, 0.76f), new(0.62f, 0.94f), new(0.40f, 1.02f), new(-0.40f, 1.02f), new(-0.62f, 0.94f), new(-0.66f, 0.76f), new(-0.54f, 0.62f)]);
                return new([
                    Trunk(Slab(bread, 0.18f, 0.66f, 0.07f), [0xF3CF92, 0xB06A2C, 0xE2AE62], p => P(Math.Max(-(bread(new(p.X, p.Y)) + 0.07f), -1) is var e ? Math.Min(e, 0.46f - p.Z) : 1, Math.Max(Dots(p with { Z = p.Z + 0.6f }, 0.035f, 40, 7), 0.0f))), Trunk(p => Turn(Block(V(0, 0, 0), V(0.32f, 0.28f, 0.11f), 0.04f), Matrix4x4.CreateRotationZ(0.22f) * Matrix4x4.CreateTranslation(0.02f, 0.66f, 0.55f))(p), [0xFFE56A], gloss: 0.8f, grid: 0.024f),
                    Trunk(p => Flat(Join(0.05f, Ball(0.0f, 0.56f, 0.515f, 0.27f, 0.22f, 0.05f), Bar(V(-0.12f, 0.46f, 0.515f), V(-0.13f, 0.24f, 0.515f), 0.055f, 0.045f), Bar(V(0.10f, 0.46f, 0.515f), V(0.10f, 0.32f, 0.515f), 0.05f, 0.04f)), V(0, 0.5f, 0.515f), V(1, 1, 0.6f))(p), [0xFFD23C], gloss: 1, grid: 0.022f), Arms([0xE2AE62]),
                ]) ;
            }
            case "cactus":
            {
                static float Ribs(Vector3 p, int n) => Math.Abs(MathF.IEEERemainder(Angle(p) * n / MathF.Tau, 1));
                return new([
                    Trunk(p => Shirt(0.03f)(p) - 0.028f * MathF.Cos(Angle(p) * 12), [0x4FA84F, 0x3A8740, White], p => P(0.09f - Ribs(p, 12) * 0.42f - 0.0f, p.Y < 0.30f ? 1 : Math.Max(Math.Abs(Ribs(p, 12)) * 0.25f - 0.012f, Math.Abs(MathF.IEEERemainder(p.Y * 7, 1)) * 0.14f - 0.030f)), grid: 0.026f),
                    Trunk(Join(0.02f, Tube(-0.16f, 0.22f, 0.50f, 0.60f), Tube(0.16f, 0.28f, 0.65f, 0.65f)), [0xC9683C, 0xF2B08A], p => P(p.Y > 0.15f ? 1 : Math.Abs(p.Y - 0.0f - 0.04f * MathF.Sin(Angle(p) * 12)) - 0.022f), 0.1f), Trunk(Join(0.015f, [Ball(0.27f, 0.90f, 0.30f, 0.05f, 0.05f, 0.05f), .. Enumerable.Range(0, 6).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 6); return Ball(0.27f + s * 0.085f, 0.90f + c * 0.085f, 0.29f, 0.058f, 0.058f, 0.035f); })]), [0xFF6FAE, 0xFFE066], p => P(new Vector2(p.X - 0.27f, p.Y - 0.90f).Length() - 0.045f), grid: 0.018f),
                    Arms([0x4FA84F, White], p => { var a = MathF.Atan2(p.Y - 0.8f, p.Z); return P(Math.Max(Math.Abs(MathF.IEEERemainder(a * 6 / MathF.Tau, 1)) * 0.15f - 0.012f, Math.Abs(MathF.IEEERemainder(p.X * 8, 1)) * 0.12f - 0.025f)); }, by: 0.025f), Mitts([0x4FA84F]),
                ]) { Hands = false };
            }
            case "pool":
                return new([
                    Trunk(Shirt(), [0xF4F6FA, 0xE5484D, Skin], p => P(Math.Abs(MathF.IEEERemainder(p.Y * 4.4f, 1)) * 0.22f - 0.055f, 0.86f - p.Y), grid: 0.028f), Trunk(p => new Vector2(new Vector2(p.X, (p.Z - 0.10f) * 0.96f).Length() - 0.62f, (p.Y - 0.36f)).Length() - 0.165f, [0xFFD52E], gloss: 0.6f, grid: 0.04f),
                    // The duck comes along.
                    Trunk(Join(0.07f, Bar(V(0.50f, 0.46f, 0.62f), V(0.50f, 0.70f, 0.68f), 0.12f, 0.11f), Ball(0.50f, 0.82f, 0.70f, 0.18f, 0.17f, 0.18f)), [0xFFD52E], gloss: 0.6f, grid: 0.03f), Trunk(Ball(0.51f, 0.79f, 0.90f, 0.10f, 0.055f, 0.09f), [0xFF8A1F], gloss: 0.5f, grid: 0.018f), Trunk(Join(0.001f, Ball(0.42f, 0.88f, 0.845f, 0.028f, 0.036f, 0.022f), Ball(0.585f, 0.88f, 0.845f, 0.028f, 0.036f, 0.022f)), [0x1B1A22], gloss: 1, grid: 0.011f),
                    Arms([Skin, 0xF4F6FA, 0xE5484D], p => P(Math.Abs(p.X) - 0.42f, Math.Abs(p.X) - 0.34f), form: Fatter(Sleeve, -0.02f)), Part(Sides(Bone.UpperA, Bone.UpperB), Twice(p => new Vector2(Math.Max(Math.Abs(p.X - 0.57f) - 0.045f, 0), new Vector2(p.Y - 0.80f, p.Z - 0.02f).Length() - 0.155f).Length() - 0.085f), [0xFF7A2E], gloss: 0.6f, grid: 0.03f),
                ]);
            case "muscle":
            {
                var chest = Join(0.05f, Fatter(Torso, 0.02f), Twice(Ball(0.20f, 0.74f, 0.25f, 0.215f, 0.165f, 0.18f)), Twice(Ball(0.36f, 0.62f, -0.02f, 0.20f, 0.30f, 0.24f)), Twice(Ball(0.085f, 0.50f, 0.395f, 0.085f, 0.060f, 0.06f)), Twice(Ball(0.085f, 0.375f, 0.415f, 0.085f, 0.058f, 0.06f)), Twice(Ball(0.08f, 0.255f, 0.405f, 0.080f, 0.055f, 0.055f)), Twice(Ball(0.17f, 0.96f, -0.04f, 0.20f, 0.12f, 0.18f)));
                var arms = Twice(Join(0.04f, Fatter(Sleeve, -0.03f), Ball(0.42f, 0.82f, 0.02f, 0.21f, 0.20f, 0.21f), Ball(0.60f, 0.90f, 0.02f, 0.16f, 0.145f, 0.15f), Ball(0.60f, 0.75f, 0.0f, 0.15f, 0.12f, 0.14f), Ball(0.86f, 0.81f, 0.02f, 0.17f, 0.155f, 0.155f)));
                return new([
                    Trunk(chest, [Skin, Tone, 0xFFE066], p => P(p.Y - 0.19f + 0.55f * Math.Max(0, Math.Abs(p.X) - 0.12f) * (p.Z > 0 ? 1 : 0), Math.Max(p.Y - 0.19f + 0.55f * Math.Max(0, Math.Abs(p.X) - 0.12f), 0.14f - p.Y - 0.55f * Math.Max(0, Math.Abs(p.X) - 0.12f))), 0.42f, 0.028f), Arms([Skin], gloss: 0.42f, form: arms),
                ]);
            }
            case "barrel":
            {
                // Nothing else, so it better stays on.
                Form staves = p => { var r = 0.60f + 0.075f * MathF.Cos((p.Y - 0.36f) * 2.6f) - 0.008f * MathF.Pow(Math.Abs(MathF.Cos(Angle(p) * 9)), 12); return Both(q => (Round(q) - r) * 0.95f, q => Math.Abs(q.Y - 0.33f) - 0.44f, 0.03f)(p); };
                return new([
                    Trunk(staves, [0xB97A40, 0x7E4C22, 0x94602F], p => P(Math.Abs(MathF.IEEERemainder(Angle(p) * 18 / MathF.Tau, 1)) * 0.21f - 0.012f, p.Y > 0.75f ? -1 : 1), 0.15f, 0.030f), Trunk(Join(0.01f, p => new Vector2(Math.Max(Math.Abs(p.Y - 0.58f) - 0.035f, 0), Round(p) - 0.662f).Length() - 0.018f, p => new Vector2(Math.Max(Math.Abs(p.Y - 0.10f) - 0.035f, 0), Round(p) - 0.660f).Length() - 0.018f), [0x6E7686], gloss: 0.85f, grid: 0.026f),
                    Trunk(Shirt(-0.015f), [Skin]), Trunk(Twice(Join(0.04f, Bar(V(0.30f, 0.74f, 0.50f), V(0.24f, 1.02f, 0.18f), 0.045f, 0.045f), Bar(V(0.24f, 1.02f, 0.18f), V(0.28f, 0.74f, -0.45f), 0.045f, 0.045f))), [0x8A5A34], grid: 0.026f), Arms([Skin], form: Fatter(Sleeve, -0.02f)),
                ]);
            }
            case "mummy":
            {
                static float Wraps(float along, float around) => Math.Abs(MathF.IEEERemainder(along * 5.5f + 0.35f * MathF.Sin(around), 1)) * 0.18f - 0.012f;
                return new([
                    Trunk(Shirt(0.02f), [0xEDE3CB, 0xB9AA88], p => P(Wraps(p.Y, Angle(p) * 1 + 0.6f)), grid: 0.026f), Arms([0xEDE3CB, 0xB9AA88], p => P(Wraps(p.X, MathF.Atan2(p.Y - 0.8f, p.Z)))), Mitts([0xEDE3CB, 0xB9AA88], paint: p => P(Wraps(p.X, p.Z * 9))), Pants([0xEDE3CB, 0xB9AA88], p => P(Wraps(p.Z, p.X * 9 + p.Y * 5))),
                    // One end has come loose.
                    Part(p => (Bone.Chest, Bone.BackA, Step(0.40f, 0.62f, p.X)), p => { var t = Math.Clamp((p.X - 0.36f) / 0.66f, 0, 1); var q = p - V(0.36f + 0.66f * t, 0.46f - 0.40f * t + 0.09f * MathF.Sin(t * 9), 0.30f + 0.10f * MathF.Sin(t * 6)); return (new Vector3(q.X, Math.Max(0, Math.Abs(q.Y) - 0.055f), q.Z).Length() - 0.018f) * 0.7f; }, [0xEDE3CB], grid: 0.022f),
                ]) { Legs = false, Hands = false, Back = V(0.38f, 0.46f, 0.30f), Flaps = 0.5f, Flap = 0.16f };
            }
            case "box":
            {
                AvatarPart Lamp(uint c, float x, float later) => Trunk(Ball(x, 0.76f, 0.535f, 0.055f, 0.055f, 0.03f), [c], gloss: 0.7f, grid: 0.016f) with { Blinks = 0.7f, Later = later };
                float Pen(Vector3 p) => p.Z < 0.4f ? 1 : Least(Math.Abs(Math.Max(Math.Abs(p.X + 0.20f) - 0.19f, Math.Abs(p.Y - 0.38f) - 0.13f)) - 0.012f, Math.Max(Math.Abs(p.Y - 0.38f - 0.07f * MathF.Sin((p.X + 0.20f) * 30)) - 0.013f, Math.Abs(p.X + 0.20f) - 0.17f), Math.Abs(new Vector2(p.X - 0.24f, p.Y - 0.38f).Length() - 0.12f) - 0.012f, Math.Max(Math.Abs((p.X - 0.24f) - (p.Y - 0.38f) * 0.8f) - 0.010f, Math.Max(0.38f - p.Y, p.Y - 0.47f)));
                return new([
                    Trunk(Block(V(0, 0.42f, 0.06f), V(1.16f, 0.98f, 0.92f), 0.045f), [0xC9995E, 0x3A2C22, 0xE3C694, 0xB08048], p => P(Pen(p), p.Z > 0.3f ? 1 : Math.Abs(p.X) - 0.07f, Math.Abs(p.Y - 0.12f) - 0.008f), grid: 0.024f), Lamp(0xFF4B4B, -0.30f, 0), Lamp(0xFFD23C, -0.12f, 0.33f), Lamp(0x4BE07A, 0.06f, 0.66f),
                    Arms([0xC4CCDA, 0x8794AB], p => P(Math.Abs(MathF.IEEERemainder(p.X * 11, 1)) * 0.09f - 0.014f), 0.85f, form: p => Fatter(Sleeve, 0.025f)(p) - 0.014f * MathF.Cos(p.X * 11 * MathF.Tau)), Pants([0xC9995E, 0xB08048], p => P(Math.Abs(p.Z - 0.55f) - 0.012f), form: Twice(Join(0.02f, Fatter(LegForm, 0), Block(V(0.31f, 0.20f, 0.70f), V(0.44f, 0.46f, 0.44f), 0.04f)))),
                ]) { Legs = false };
            }
            case "gift":
            {
                var bow = Join(0.02f, Twice(Turn(p => new Vector2(new Vector2(p.X * 0.62f, p.Y).Length() - 0.105f, Math.Max(0, Math.Abs(p.Z) - 0.05f)).Length() - 0.034f, Matrix4x4.CreateRotationZ(0.35f) * Matrix4x4.CreateTranslation(0.19f, 0.80f, 0.60f))), Ball(0, 0.75f, 0.62f, 0.075f, 0.075f, 0.075f), Twice(Bar(V(0.03f, 0.72f, 0.60f), V(0.15f, 0.52f, 0.60f), 0.045f, 0.05f)));
                return new([
                    Trunk(Join(0.02f, Block(V(0, 0.36f, 0.06f), V(1.12f, 0.88f, 0.98f), 0.05f), Block(V(0, 0.82f, 0.06f), V(1.22f, 0.18f, 1.08f), 0.05f)), [Tone, 0xFFF4DC, Light], p => P(Math.Min(Math.Abs(p.X) - 0.095f, Math.Max(Math.Abs(p.Z - 0.06f) - 0.095f, 0.5f - Math.Abs(p.X))), Math.Abs(p.X) < 0.13f || p.Y > 0.72f ? 1 : Star(MathF.IEEERemainder(p.X - 0.32f, 0.42f), MathF.IEEERemainder(p.Y - 0.18f, 0.32f), 0.075f)), 0.3f, 0.028f),
                    Trunk(bow, [0xFFF4DC], gloss: 0.4f, grid: 0.024f), Arms([Tone, 0xFFF4DC], p => P(Cuff(p)), 0.2f),
                ]);
            }
        }
        throw new ArgumentException(id);
    }
}
