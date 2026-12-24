using System.Numerics;
using VibeCast.Core;
using static VibeCast.AvatarClay;

namespace VibeCast;

/// <summary>
/// What a character has in its hands while it acts something out. Each lies around the place where it is held, and Y is up, or towards the end that something
/// comes out of. The main piece follows the bone of the controller, and what moves by itself those of the first buttons, since nobody has both at once.
/// </summary>
internal static class AvatarThings
{
    public const int Main = Bone.Pad, One = Bone.FirstButton, Two = Bone.FirstButton + 1, Three = Bone.FirstButton + 2;

    private static readonly Dictionary<string, Lazy<AvatarPart[]>> Made = EmojiAct.All.Keys.Append(Avatar.Hammer).ToDictionary(e => e, e => new Lazy<AvatarPart[]>(() => Make(e)));
    private static readonly HashSet<string> Asked = [];

    /// <summary>For the other hand: a handle and a bell are then at the other side.</summary>
    private static readonly Dictionary<string, Lazy<AvatarPart[]>> Turned = Made.ToDictionary(m => m.Key, m => new Lazy<AvatarPart[]>(() => [.. m.Value.Value.Select(p => p with { Mesh = Mirrored(p.Mesh) })]));

    internal static AvatarMesh Mirrored(AvatarMesh m)
    {
        var points = Array.ConvertAll(m.Points, p => { p.At.X = -p.At.X; p.Normal.X = -p.Normal.X; return p; });
        var order = (int[])m.Order.Clone(); // The other way around, for that is what is their outside.
        for (var i = 0; i + 2 < order.Length; i += 3) (order[i + 1], order[i + 2]) = (order[i + 2], order[i + 1]);
        return new(points, order);
    }

    /// <summary>Its pieces, or null while they are still made, which begins now.</summary>
    public static AvatarPart[]? Of(string emoji, bool mirrored = false)
    {
        var made = (mirrored ? Turned : Made)[emoji];
        if (made.IsValueCreated) return made.Value;
        lock (Asked) if (Asked.Add(mirrored ? emoji + "<" : emoji)) _ = Task.Run(() => made.Value);
        return null;
    }
    public static AvatarPart[] Wait(string emoji, bool mirrored = false) => (mirrored ? Turned : Made)[emoji].Value;

    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static Func<Vector3, (int, int, float)> On(int bone) => _ => (bone, bone, 0);

    /// <summary>A can, a drum, a lid: round around Y.</summary>
    private static Form Tube(float low, float high, float r, float round = 0.015f, float x = 0, float z = 0) => p =>
    {
        var q = new Vector2(new Vector2(p.X - x, p.Z - z).Length() - r + round, Math.Abs(p.Y - (low + high) / 2) - (high - low) / 2 + round);
        return Vector2.Max(q, Vector2.Zero).Length() + Math.Min(Math.Max(q.X, q.Y), 0) - round;
    };
    /// <summary>Wider at one end than at the other.</summary>
    private static Form Cone(float low, float high, float below, float above, float round = 0.015f) => p =>
    {
        var t = Math.Clamp((p.Y - low) / (high - low), 0, 1);
        var q = new Vector2(new Vector2(p.X, p.Z).Length() - (below + (above - below) * t) + round, Math.Abs(p.Y - (low + high) / 2) - (high - low) / 2 + round);
        return (Vector2.Max(q, Vector2.Zero).Length() + Math.Min(Math.Max(q.X, q.Y), 0) - round) * 0.85f;
    };
    private static Form Ring(float y, float r, float thick) => p => new Vector2(new Vector2(p.X, p.Z).Length() - r, p.Y - y).Length() - thick;

    private static AvatarPart Part(Form f, Vector3 low, Vector3 high, float grid, int bone, uint[] coats, float gloss = 0.3f, Func<Vector3, Vector4>? paint = null, float glow = 0) =>
        new(Cast(f, low, high, grid, On(bone), paint), coats, gloss, Glow: glow);
    private static Vector4 Paint(float a, float b = 1, float c = 1) => new(a, b, c, 1);

    private static AvatarPart[] Make(string emoji)
    {
        switch (emoji)
        {
            case EmojiAct.Beer:
            {
                // Bars of glass instead of a wall, so that one sees how much is left.
                var glass = Join(0.02f, [Tube(-0.26f, -0.18f, 0.215f), Ring(0.27f, 0.205f, 0.026f), .. Enumerable.Range(0, 8).Select(i => { var (s, c) = MathF.SinCos(i * MathF.PI / 4 + 0.2f); return Bar(V(s * 0.205f, -0.2f, c * 0.205f), V(s * 0.205f, 0.27f, c * 0.205f), 0.020f, 0.020f); })]);
                Form handle = p => { var q = new Vector2((p.X - 0.22f) / 0.8f, p.Y); return (new Vector2(q.Length() - 0.17f, p.Z).Length() - 0.036f) * 0.8f; };
                var (low, high) = (V(-0.28f, -0.3f, -0.28f), V(0.45f, 0.36f, 0.28f));
                return
                [
                    Part(Join(0.02f, glass, Cut(0.02f, handle, Tube(-0.4f, 0.4f, 0.19f))), low, high, 0.022f, Main, [0xE6F1FA], 1),
                    Part(Tube(0, 0.44f, 0.188f, 0.01f), V(-0.22f, -0.03f, -0.22f), V(0.22f, 0.47f, 0.22f), 0.03f, One, [0xF0A21C, 0xFFD060], 0.7f, p => Paint(MathF.Sin(p.X * 60) * MathF.Sin(p.Y * 47 + p.X * 20) * MathF.Sin(p.Z * 55) * 0.05f + 0.022f), 0.12f),
                    Part(Join(0.05f, [Tube(-0.03f, 0.05f, 0.19f, 0.03f), .. Enumerable.Range(0, 7).Select(i => Ball(MathF.Sin(i * 0.9f) * 0.12f, 0.06f, MathF.Cos(i * 0.9f) * 0.12f, 0.085f, 0.06f, 0.085f))]), V(-0.26f, -0.06f, -0.26f), V(0.26f, 0.16f, 0.26f), 0.026f, Two, [0xFFF8E6], 0.1f),
                    Part(Join(0.05f, Ball(0, 0, 0, 0.10f, 0.05f, 0.05f), Twice(Join(0.05f, Ball(0.12f, -0.01f, -0.01f, 0.08f, 0.045f, 0.045f), Ball(0.20f, 0.02f, -0.05f, 0.05f, 0.035f, 0.035f)))), V(-0.3f, -0.1f, -0.14f), V(0.3f, 0.1f, 0.1f), 0.02f, Three, [0xFFFAEE], 0.1f),
                ];
            }
            case Avatar.Hammer:
                // Of plastic, and hollow, so that it squeaks.
                return
                [
                    Part(Bar(V(0, -0.34f, 0), V(0, 0.50f, 0), 0.050f, 0.040f), V(-0.08f, -0.42f, -0.08f), V(0.08f, 0.58f, 0.08f), 0.02f, Main, [0xFFD23C], 0.6f),
                    Part(Turn(Join(0.03f, Tube(-0.17f, 0.17f, 0.15f, 0.02f), Tube(-0.30f, -0.20f, 0.21f, 0.03f), Tube(0.20f, 0.30f, 0.21f, 0.03f)), Matrix4x4.CreateRotationZ(-MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0.60f, 0)), V(-0.34f, 0.36f, -0.24f), V(0.34f, 0.84f, 0.24f), 0.024f, Main, [0xE8322E, 0xFFD23C], 0.7f, p => Paint(MathF.Sin(p.X * 75) * 0.02f - (Math.Abs(p.X) < 0.17f ? 0 : -1))),
                ];
            case EmojiAct.Can:
                return
                [
                    Part(Join(0.02f, Tube(-0.21f, 0.21f, 0.155f, 0.03f), Tube(-0.25f, 0.25f, 0.125f, 0.02f)), V(-0.18f, -0.28f, -0.18f), V(0.18f, 0.28f, 0.18f), 0.022f, Main, [0xD9DEE6, 0xE03A3E, 0xFBF6EA, 0xE8B23A], 0.9f,
                        p => new(Math.Abs(p.Y) - 0.19f, Math.Abs(p.Y) - 0.075f + (p.X + p.Z) * 0.25f, Math.Abs(p.Y + 0.0f) - 0.02f + (p.X + p.Z) * 0.25f, 1)),
                    Part(Join(0.01f, Ball(0, 0, 0.02f, 0.05f, 0.012f, 0.07f), Ball(0, 0.02f, -0.05f, 0.04f, 0.012f, 0.05f)), V(-0.08f, -0.04f, -0.12f), V(0.08f, 0.06f, 0.12f), 0.014f, One, [0xA9B2C0], 0.9f),
                ];
            case EmojiAct.Pour:
                return [Part(Join(0.10f, Tube(-0.36f, 0.12f, 0.15f, 0.03f), Bar(V(0, 0.16f, 0), V(0, 0.46f, 0), 0.075f, 0.055f)), V(-0.2f, -0.4f, -0.2f), V(0.2f, 0.56f, 0.2f), 0.024f, Main, [0x6E3A17, 0xF6EAD0, 0xC23A32], 0.95f, p => Paint(Math.Abs(p.Y + 0.12f) - 0.13f, Math.Abs(p.Y + 0.12f) - 0.045f))];
            case EmojiAct.Champagne:
                return
                [
                    Part(Join(0.14f, Tube(-0.42f, 0.06f, 0.17f, 0.04f), Bar(V(0, 0.16f, 0), V(0, 0.48f, 0), 0.075f, 0.062f)), V(-0.22f, -0.46f, -0.22f), V(0.22f, 0.58f, 0.22f), 0.026f, Main, [0x1F5B38, 0xE9C35A, 0xFBF4DC], 0.95f, p => Paint(0.24f - p.Y, Math.Abs(p.Y + 0.16f) - 0.12f)),
                    Part(Join(0.03f, Tube(-0.06f, 0.05f, 0.052f), Ball(0, 0.08f, 0, 0.085f, 0.06f, 0.085f)), V(-0.1f, -0.08f, -0.1f), V(0.1f, 0.16f, 0.1f), 0.018f, One, [0xD9B07A], 0.1f),
                ];
            case EmojiAct.Coffee:
            {
                Form handle = p => (new Vector2(new Vector2(p.X - 0.18f, p.Y).Length() - 0.11f, p.Z).Length() - 0.032f);
                return [Part(Join(0.02f, Cut(0.02f, Tube(-0.19f, 0.19f, 0.18f, 0.03f), Tube(0.08f, 0.4f, 0.145f)), Cut(0.02f, handle, Tube(-0.4f, 0.4f, 0.16f))), V(-0.22f, -0.22f, -0.22f), V(0.36f, 0.22f, 0.22f), 0.022f, Main, [0xFBFBFB, 0x4A2A18, AvatarPart.Tone], 0.7f, p => Paint(p.Y > 0.05f ? new Vector2(p.X, p.Z).Length() - 0.135f : 1, Math.Abs(p.Y + 0.03f) - 0.05f))];
            }
            case EmojiAct.Tomato:
                return
                [
                    Part(Ball(0, 0, 0, 0.19f, 0.165f, 0.19f), new(-0.22f), new(0.22f), 0.026f, Main, [0xE23A2C], 0.9f),
                    Part(Join(0.02f, [Bar(V(0, 0.15f, 0), V(0.02f, 0.22f, 0), 0.022f, 0.018f), .. Enumerable.Range(0, 5).Select(i => { var (s, c) = MathF.SinCos(i * 1.2566f); return Bar(V(0, 0.165f, 0), V(s * 0.12f, 0.145f, c * 0.12f), 0.028f, 0.008f); })]), V(-0.16f, 0.08f, -0.16f), V(0.16f, 0.26f, 0.16f), 0.018f, Main, [0x3F9A3A], 0.3f),
                ];
            case EmojiAct.Pie:
                return
                [
                    Part(Cone(-0.10f, 0.03f, 0.24f, 0.36f, 0.02f), V(-0.4f, -0.13f, -0.4f), V(0.4f, 0.06f, 0.4f), 0.03f, Main, [0xD9964A, 0xB87434], 0.2f, p => Paint(MathF.Cos(MathF.Atan2(p.X, p.Z) * 18) * 0.03f)),
                    Part(Join(0.05f, [Ball(0, 0.03f, 0, 0.31f, 0.10f, 0.31f), .. Enumerable.Range(0, 9).Select(i => { var (s, c) = MathF.SinCos(i * 0.698f); return Ball(s * 0.25f, 0.07f, c * 0.25f, 0.085f, 0.075f, 0.085f); }), Ball(0, 0.15f, 0, 0.09f, 0.08f, 0.09f)]), V(-0.4f, -0.1f, -0.4f), V(0.4f, 0.26f, 0.4f), 0.03f, Main, [0xFFFAF0], 0.15f),
                    Part(Ball(0, 0.25f, 0, 0.06f, 0.06f, 0.06f), V(-0.08f, 0.17f, -0.08f), V(0.08f, 0.33f, 0.08f), 0.018f, Main, [0xD8202E], 0.95f),
                    // What stays in the face: all but two holes for the eyes.
                    Part(Join(0.10f, [Ball(0, -0.10f, 0.02f, 0.40f, 0.30f, 0.12f), .. Enumerable.Range(0, 10).Select(i => { var (s, c) = MathF.SinCos(i * 0.628f); return Ball(s * 0.40f, -0.06f + c * 0.30f, -0.05f, 0.12f, 0.10f, 0.09f); }), Ball(0.10f, -0.42f, 0, 0.07f, 0.13f, 0.07f), Ball(-0.24f, -0.36f, -0.03f, 0.06f, 0.11f, 0.06f)]), V(-0.65f, -0.65f, -0.25f), V(0.65f, 0.45f, 0.25f), 0.036f, One, [0xFFFAF0], 0.15f),
                ];
            case EmojiAct.Rose:
            {
                Form All(Func<Vector3, Vector3, Form> one) => Join(0.02f, [.. new[] { V(-0.16f, 0.34f, 0.02f), V(0.02f, 0.42f, 0.05f), V(0.18f, 0.33f, -0.02f) }.Select(at => one(V(at.X * 0.2f, -0.28f, 0), at))]);
                return
                [
                    Part(All((from, at) => Join(0.02f, Bar(from, at, 0.018f, 0.018f), Ball((from + at) / 2 + V(0.05f, 0, 0), V(0.06f, 0.025f, 0.03f)))), V(-0.26f, -0.34f, -0.1f), V(0.28f, 0.46f, 0.14f), 0.018f, Main, [0x3B8A3E], 0.2f),
                    Part(All((_, at) => Cut(0.02f, Ball(at + V(0, 0.05f, 0), V(0.105f, 0.10f, 0.105f)), Ball(at + V(0.01f, 0.15f, 0.01f), V(0.045f, 0.05f, 0.045f)))), V(-0.3f, 0.2f, -0.16f), V(0.32f, 0.62f, 0.2f), 0.022f, Main, [0xD81E3C, 0xA0102A], 0.3f, p => Paint(MathF.Sin(p.Y * 40 + MathF.Atan2(p.X, p.Z) * 3) * 0.02f + 0.006f)),
                ];
            }
            case EmojiAct.Mic:
                return
                [
                    Part(Bar(V(0, -0.34f, 0), V(0, 0.16f, 0), 0.055f, 0.085f), V(-0.12f, -0.42f, -0.12f), V(0.12f, 0.28f, 0.12f), 0.022f, Main, [0x2A2C34], 0.5f),
                    Part(Join(0.01f, Ball(0, 0.30f, 0, 0.135f, 0.145f, 0.135f), Ring(0.21f, 0.115f, 0.022f)), V(-0.17f, 0.14f, -0.17f), V(0.17f, 0.47f, 0.17f), 0.022f, Main, [0xC8CFDA, 0x858E9E], 0.8f, p => Paint(MathF.Sin(p.X * 70) * MathF.Sin(p.Y * 70) * 0.02f + 0.004f)),
                ];
            case EmojiAct.Trumpet:
            {
                Form loop = p => { var q = new Vector2(Math.Max(0, Math.Abs(p.Y + 0.02f) - 0.16f), p.Z + 0.10f); return new Vector2(q.Length() - 0.09f, p.X).Length() - 0.028f; };
                return
                [
                    Part(Join(0.03f, Bar(V(0, -0.52f, 0), V(0, 0.34f, 0), 0.026f, 0.032f), Ball(0, -0.54f, 0, 0.05f, 0.035f, 0.05f), Cut(0.02f, Cone(0.30f, 0.58f, 0.045f, 0.21f), Cone(0.38f, 0.60f, 0.02f, 0.19f)), loop, Bar(V(0, -0.10f, -0.05f), V(0, -0.10f, 0.12f), 0.036f, 0.036f), Bar(V(0, 0.00f, -0.05f), V(0, 0.00f, 0.12f), 0.036f, 0.036f), Bar(V(0, 0.10f, -0.05f), V(0, 0.10f, 0.12f), 0.036f, 0.036f)),
                        V(-0.24f, -0.6f, -0.24f), V(0.24f, 0.62f, 0.24f), 0.022f, Main, [0xF2B52E], 1),
                ];
            }
            case EmojiAct.Drum:
            {
                AvatarPart Stick(int bone) => Part(Join(0.01f, Bar(V(0, -0.12f, 0), V(0, 0.50f, 0), 0.030f, 0.020f), Ball(0, 0.52f, 0, 0.034f, 0.045f, 0.034f)), V(-0.06f, -0.17f, -0.06f), V(0.06f, 0.6f, 0.06f), 0.016f, bone, [0xE2B676], 0.3f);
                return
                [
                    Stick(Main), Stick(One),
                    Part(Join(0.01f, Tube(-0.14f, 0.12f, 0.34f, 0.02f), Ring(0.13f, 0.34f, 0.022f), Ring(-0.14f, 0.34f, 0.022f)), V(-0.4f, -0.2f, -0.4f), V(0.4f, 0.18f, 0.4f), 0.03f, Two, [AvatarPart.Tone, 0xFBF7EE, 0xD5DAE2], 0.7f, p => Paint(0.112f - p.Y, Math.Abs(new Vector2(p.X, p.Z).Length() - 0.35f) - (Math.Abs(Math.Abs(p.Y) - 0.13f) < 0.03f ? 0.03f : -1))),
                    Part(Join(0.02f, Cone(0, 0.035f, 0.27f, 0.06f, 0.008f), Bar(V(0, 0, 0), V(0, -0.5f, 0), 0.018f, 0.018f)), V(-0.3f, -0.54f, -0.3f), V(0.3f, 0.08f, 0.3f), 0.022f, Three, [0xF0BE45], 1),
                ];
            }
            case EmojiAct.Megaphone:
                return
                [
                    Part(Join(0.02f, Cut(0.02f, Cone(-0.16f, 0.42f, 0.075f, 0.29f), Cone(-0.05f, 0.46f, 0.02f, 0.27f)), Ring(0.42f, 0.28f, 0.024f), Bar(V(0, -0.02f, -0.10f), V(0, -0.10f, -0.32f), 0.045f, 0.045f)), V(-0.33f, -0.2f, -0.4f), V(0.33f, 0.47f, 0.33f), 0.026f, Main, [0xF7F5F0, 0xE5393E], 0.5f, p => Paint(Math.Max(0.24f - p.Y, 0) - 0.0f - (p.Y > 0.24f ? 0.02f : -0.01f))),
                ];
            case EmojiAct.Cash:
                return
                [
                    Part(Block(V(0, 0, 0), V(0.50f, 0.17f, 0.25f), 0.02f), V(-0.28f, -0.11f, -0.15f), V(0.28f, 0.11f, 0.15f), 0.022f, Main, [0x8CCB8A, 0xF4EFDC, 0x3F8F4C], 0.1f, p => Paint(Math.Abs(p.X) - 0.05f, p.Y > 0.07f ? Math.Abs(new Vector2(p.X / 1.6f - 0.09f * MathF.Sign(p.X), p.Z).Length() - 0.07f) - 0.012f : MathF.Sin(p.Y * 190) * 0.02f + 0.008f)),
                ];
            case EmojiAct.Popper:
                return
                [
                    Part(Cut(0.02f, Cone(-0.30f, 0.26f, 0.04f, 0.19f), Cone(0.0f, 0.30f, 0.05f, 0.165f)), V(-0.23f, -0.34f, -0.23f), V(0.23f, 0.3f, 0.23f), 0.022f, Main, [0xF5C531, 0xE0428B, 0x3F7BE8], 0.4f, p => { var w = MathF.Sin(p.Y * 26 + MathF.Atan2(p.X, p.Z)); return Paint((w - 0.3f) * -0.02f, (w + 0.4f) * 0.02f); }),
                ];
            case EmojiAct.Pizza:
            {
                var side = Line([new(0, 0.38f), new(-0.25f, -0.24f), new(0.25f, -0.24f)]);
                Vector2[] meat = [new(0, 0.10f), new(-0.10f, -0.08f), new(0.10f, -0.10f)];
                return
                [
                    Part(Slab(side, 0, 0.07f, 0.025f), V(-0.3f, -0.3f, -0.07f), V(0.3f, 0.42f, 0.07f), 0.02f, Main, [0xE0A050, 0xFFCB4A, 0xC8342A], 0.35f, p => Paint(Math.Max(-0.20f - p.Y, 0.015f - p.Z), p.Z < 0.015f ? 1 : meat.Min(m => (new Vector2(p.X, p.Y) - m).Length()) - 0.062f)),
                    Part(Bar(V(-0.24f, -0.26f, 0.01f), V(0.24f, -0.26f, 0.01f), 0.06f, 0.06f), V(-0.32f, -0.34f, -0.08f), V(0.32f, -0.18f, 0.1f), 0.022f, Main, [0xD08A3C], 0.2f),
                ];
            }
            case EmojiAct.Guitar:
            {
                var body = Slab(p => Math.Min((p - new Vector2(0, -0.20f)).Length() - 0.27f, (p - new Vector2(0, 0.13f)).Length() - 0.20f), 0, 0.13f, 0.03f);
                return
                [
                    Part(Join(0.08f, body, Bar(V(0.17f, 0.22f, 0), V(0.24f, 0.34f, 0), 0.05f, 0.02f), Bar(V(-0.17f, 0.22f, 0), V(-0.24f, 0.34f, 0), 0.05f, 0.02f)), V(-0.32f, -0.5f, -0.1f), V(0.32f, 0.4f, 0.1f), 0.026f, Main, [0xE2322F, 0xFBF6EA], 1, p => Paint(p.Z < 0.04f ? 1 : new Vector2(p.X - 0.10f, (p.Y + 0.16f) * 0.7f).Length() - 0.11f)),
                    Part(Join(0.01f, Block(V(0, 0.62f, 0.05f), V(0.085f, 0.96f, 0.06f), 0.02f), Block(V(0, 1.17f, 0.04f), V(0.17f, 0.24f, 0.06f), 0.025f), Block(V(0, -0.05f, 0.075f), V(0.14f, 0.05f, 0.03f), 0.01f), Block(V(0, -0.24f, 0.075f), V(0.14f, 0.05f, 0.03f), 0.01f)), V(-0.12f, -0.3f, 0), V(0.12f, 1.32f, 0.12f), 0.02f, Main, [0x4A2E20, 0xEDEDED], 0.5f, p => Paint(MathF.Sin(p.Y * 62) * -0.02f + 0.0185f)),
                ];
            }
            case EmojiAct.Crown:
                return
                [
                    Part(Join(0.03f, [Cut(0.01f, Tube(-0.10f, 0.08f, 0.36f), Tube(-0.3f, 0.3f, 0.315f)), .. Enumerable.Range(0, 6).Select(i => { var (s, c) = MathF.SinCos(i * MathF.PI / 3); return Bar(V(s * 0.335f, 0.04f, c * 0.335f), V(s * 0.37f, 0.27f, c * 0.37f), 0.075f, 0.018f); }), .. Enumerable.Range(0, 6).Select(i => { var (s, c) = MathF.SinCos(i * MathF.PI / 3); return Ball(s * 0.375f, 0.30f, c * 0.375f, 0.04f, 0.04f, 0.04f); })]),
                        V(-0.45f, -0.14f, -0.45f), V(0.45f, 0.37f, 0.45f), 0.028f, Main, [0xF7C22E, 0xE0304A, 0x3C7BE0], 1, p => { var a = MathF.Atan2(p.X, p.Z) * 3; return Paint(new Vector2(MathF.Sin(a) * 0.12f, p.Y + 0.02f).Length() - (MathF.Cos(a) > 0 ? 0.045f : -1), new Vector2(MathF.Sin(a) * 0.12f, p.Y + 0.02f).Length() - (MathF.Cos(a) < 0 ? 0.035f : -1)); }),
                ];
            case EmojiAct.Cracker:
                return
                [
                    Part(Tube(-0.24f, 0.24f, 0.11f, 0.02f), V(-0.14f, -0.27f, -0.14f), V(0.14f, 0.27f, 0.14f), 0.022f, Main, [0xDD2F2C, 0xF6C543], 0.4f, p => Paint(Math.Min(Math.Abs(Math.Abs(p.Y) - 0.17f) - 0.025f, 1))),
                    Part(Join(0.01f, Bar(V(0, 0, 0), V(0.03f, 0.12f, 0), 0.016f, 0.016f), Bar(V(0.03f, 0.12f, 0), V(-0.02f, 0.24f, 0), 0.016f, 0.016f)), V(-0.06f, -0.03f, -0.04f), V(0.07f, 0.28f, 0.04f), 0.014f, One, [0x6B5A44], 0),
                    Part(Join(0.01f, [Ball(0, 0, 0, 0.045f, 0.045f, 0.045f), .. Enumerable.Range(0, 6).Select(i => { var (s, c) = MathF.SinCos(i * 1.047f); return Bar(default, V(s * 0.11f, c * 0.11f, 0), 0.022f, 0.004f); })]), new(-0.13f), new(0.13f), 0.016f, Two, [0xFFE27A], 0, null, 1),
                ];
            default: // The fire extinguisher.
                return
                [
                    Part(Join(0.03f, Tube(-0.42f, 0.16f, 0.17f, 0.06f), Bar(V(0, 0.15f, 0), V(0, 0.26f, 0), 0.05f, 0.05f)), V(-0.21f, -0.46f, -0.21f), V(0.21f, 0.33f, 0.21f), 0.026f, Main, [0xDD2A2A, 0xF8F4EA], 0.9f, p => Paint(Math.Max(Math.Abs(p.Y + 0.12f) - 0.10f, -p.Z))),
                    Part(Join(0.02f, Bar(V(-0.02f, 0.27f, 0), V(-0.17f, 0.31f, 0), 0.03f, 0.025f), Bar(V(0, 0.26f, 0), V(0.22f, 0.24f, 0), 0.035f, 0.035f), Cone(0, 0.01f, 0.01f, 0.01f)), V(-0.24f, 0.18f, -0.08f), V(0.28f, 0.38f, 0.08f), 0.018f, Main, [0x2E3038], 0.5f),
                    Part(Turn(Cone(-0.10f, 0.14f, 0.04f, 0.09f), Matrix4x4.CreateRotationZ(-MathF.PI / 2) * Matrix4x4.CreateTranslation(0.32f, 0.24f, 0)), V(0.18f, 0.12f, -0.12f), V(0.5f, 0.36f, 0.12f), 0.02f, Main, [0x2E3038], 0.4f),
                ];
        }
    }
}
