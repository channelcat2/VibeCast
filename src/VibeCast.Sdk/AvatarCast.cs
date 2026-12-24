using System.Numerics;
using static VibeCast.AvatarClay;

namespace VibeCast;

/// <summary>The joints of a character. A is its left arm and ear, which is at the right for whoever looks at it, and B the other.</summary>
internal static class Bone
{
    public const int Hips = 0, Chest = 1, Head = 2, EarA = 3, EarB = 4, Tail = 5, UpperA = 6, LowerA = 7, HandA = 8, ThumbA = 9, UpperB = 10, LowerB = 11, HandB = 12, ThumbB = 13, LegA = 14, LegB = 15,
        Jaw = 16, Dangle = 17, Pad = 18, Cup = 19, Chair = 20, Morsel = 21, Snore = 22, FirstButton = 25, Hat = 43, Twirl = 44, Front = 45, BackA = 46, BackB = 47, Count = 48; // Plugins draw this many, so it stays.
}

/// <summary>One piece of a character that has one kind of surface.</summary>
/// <param name="Coats">The colour underneath and up to four over it, as 0xRRGGBB. <see cref="AvatarPart.Tone"/> and its darker shade stand for the colour of the person.</param>
/// <param name="Gloss">From 0, which is plush, to 1, which is polished.</param>
/// <param name="Glow">How much of its own light it has.</param>
internal sealed record AvatarPart(AvatarMesh Mesh, uint[] Coats, float Gloss = 0, bool Face = false, float Glow = 0)
{
    /// <summary>Skin is the fur of whoever wears it, which <see cref="AvatarBody.Own"/> puts in.</summary>
    public const uint Tone = 0xFF000001, ToneDark = 0xFF000002, ToneLight = 0xFF000003, Skin = 0xFF000004;
    /// <summary>Not there under a hat, such as a cap of its own.</summary>
    public bool Cap { get; init; }
    /// <summary>Lights up on and off, so often each second.</summary>
    public float Blinks { get; init; }
    public float Later { get; init; }
}

/// <summary>Where the face of a character is drawn on its head, and in which manner.</summary>
internal readonly record struct AvatarFace(float EyeX, float EyeY, float EyeW, float EyeH, AvatarEyes Eyes, float MouthY, float MouthW, AvatarMouth Mouth, float CheekX, float CheekY, uint Ink = 0x2A1C22, uint Iris = 0xF6B93B);
internal enum AvatarEyes { Dark, Ringed, Wide, Lights, Slanted }
internal enum AvatarMouth { Line, Cat, None, Lights }

/// <summary>What one character is made of. Its shape is made when it is first shown, which takes a moment, and then kept.</summary>
internal sealed record AvatarBody(AvatarPart[] Parts, AvatarFace Face, Vector3 EarA, float Top)
{
    /// <summary>What it has on without an outfit, and what an outfit can leave out: the hoodie with its strings and sleeves, the hands, and the legs of those who have some.</summary>
    public required AvatarPart[] Hoodie { get; init; }
    public required AvatarPart Hands { get; init; }
    public AvatarPart? Legs { get; init; }
    public uint Skin { get; init; }
    /// <summary>Where a hat sits on its head: up and to the front, how large, and how far it is tipped back and to the side.</summary>
    public AvatarFit Fit { get; init; }
    /// <summary>Where glasses, a nose, and what hangs under that sit on its head.</summary>
    public Vector3 EyesAt { get; init; }
    public Vector3 NoseAt { get; init; }
    public Vector3 LipAt { get; init; }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<AvatarPart, AvatarPart> _own = new(ReferenceEqualityComparer.Instance);
    /// <summary>A piece of clothing for this character. Always the same one, for it is brought to the graphics card only once.</summary>
    public AvatarPart Own(AvatarPart p) => !p.Coats.Contains(AvatarPart.Skin) ? p : _own.GetOrAdd(p, q => q with { Coats = [.. q.Coats.Select(c => c == AvatarPart.Skin ? Skin : c)] });
    /// <summary>It has a beak that opens, instead of a mouth that is drawn.</summary>
    public bool Beak { get; init; }
}

internal readonly record struct AvatarFit(float Up, float Front, float Size, float Back = 0, float Side = 0);

/// <summary>Everybody there is to choose from.</summary>
internal static class AvatarCast
{
    public const float NeckY = 1.0f, HeadY = 0.70f; // The middle of the head is this much over the neck.
    public static readonly Vector3 Shoulder = new(0.38f, 0.80f, 0.02f), Leg = new(0.24f, 0.17f, 0.12f);
    public const float Upper = 0.36f, Lower = 0.34f, Palm = 0.13f;

    private const uint White = 0xFBF8F4, Black = 0x33303A, Pink = 0xFF9DB0, Nose = 0x2B2026;

    /// <summary>The names people read, in the order they are shown.</summary>
    public static readonly (string Id, string Name)[] All =
    [
        ("fox", "Fox"), ("cat", "Cat"), ("dog", "Dog"), ("bear", "Bear"), ("panda", "Panda"), ("rabbit", "Rabbit"), ("koala", "Koala"), ("raccoon", "Raccoon"),
        ("owl", "Owl"), ("penguin", "Penguin"), ("frog", "Frog"), ("octopus", "Octopus"), ("axolotl", "Axolotl"), ("dragon", "Dragon"), ("unicorn", "Unicorn"), ("alien", "Alien"),
        ("robot", "Robot"), ("ghost", "Ghost"), ("moon", "Moon"), ("star", "Star"), ("rocket", "Rocket"), ("popcorn", "Popcorn"), ("pad", "Controller"), ("crown", "Crown"),
    ];

    private static readonly Dictionary<string, Lazy<AvatarBody>> Made = All.ToDictionary(a => a.Id, a => new Lazy<AvatarBody>(() => Make(a.Id)));
    public static bool Knows(string id) => Made.ContainsKey(id);
    public static bool Ready(string id) => Made[id].IsValueCreated;
    /// <summary>Takes a moment the first time, so not on the interface thread.</summary>
    public static AvatarBody Of(string id) => Made[id].Value;

    // ---- What they have in common ----

    internal static float Step(float a, float b, float x) { var t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static readonly Func<Vector3, (int, int, float)> OnHead = _ => (Bone.Head, Bone.Head, 0);
    private static Func<Vector3, (int, int, float)> On(int bone) => _ => (bone, bone, 0);

    /// <summary>A patch on the front, as somebody sees it who looks straight at it.</summary>
    private static Form Patch(float x, float y, float w, float h, float turn = 0) => p =>
    {
        if (p.Z < 0) return 1;
        var (s, c) = MathF.SinCos(turn);
        var q = new Vector2(p.X - x, p.Y - y);
        q = new Vector2(q.X * c + q.Y * s, -q.X * s + q.Y * c) / new Vector2(w, h);
        return (q.Length() - 1) * Math.Min(w, h);
    };
    private static float Min(params ReadOnlySpan<float> all) { var m = float.MaxValue; foreach (var a in all) m = Math.Min(m, a); return m; }

    // Clothes are made around these too.
    internal static readonly Form Torso = Join(0.25f, Ball(0, 0.36f, -0.02f, 0.50f, 0.42f, 0.42f), Ball(0, 0.72f, 0, 0.42f, 0.36f, 0.34f));
    internal static readonly Form LegForm = Twice(Join(0.08f, Bar(Leg, V(0.29f, 0.15f, 0.60f), 0.19f, 0.165f), Ball(0.31f, 0.21f, 0.72f, 0.185f, 0.235f, 0.16f)));
    /// <summary>Where an arm begins, its elbow and its wrist. The arms lie straight out to the sides, and are bent where they are drawn.</summary>
    internal static readonly float Elbow = Shoulder.X + Upper, Wrist = Shoulder.X + Upper + Lower;
    internal static readonly Form Sleeve = Twice(Join(0.04f, Bar(Shoulder - V(0.06f, 0, 0), V(Elbow, Shoulder.Y, Shoulder.Z), 0.165f, 0.145f), Bar(V(Elbow, Shoulder.Y, Shoulder.Z), V(Wrist - 0.03f, Shoulder.Y, Shoulder.Z), 0.145f, 0.14f), Ball(Wrist - 0.02f, Shoulder.Y, Shoulder.Z, 0.055f, 0.155f, 0.155f)));
    /// <summary>Its palm looks down and its thumb to the front, before the arm is turned.</summary>
    internal static readonly Form HandForm = Twice(Join(0.05f, Ball(Wrist + 0.09f, Shoulder.Y, Shoulder.Z, 0.165f, 0.115f, 0.145f), Bar(V(Wrist + 0.06f, Shoulder.Y, Shoulder.Z + 0.08f), V(Wrist + 0.13f, Shoulder.Y, Shoulder.Z + 0.22f), 0.062f, 0.056f)));
    internal static (int, int, float) Spine(Vector3 p) => (Bone.Hips, Bone.Chest, Step(0.15f, 0.65f, p.Y));
    internal static (int, int, float) LegBones(Vector3 p) => (Bone.Hips, p.X > 0 ? Bone.LegA : Bone.LegB, Step(0.1f, 0.25f, p.Z));
    internal static (int, int, float) ArmBones(Vector3 p)
    {
        var (x, a) = (Math.Abs(p.X), p.X > 0);
        return x < Elbow - 0.16f ? (a ? Bone.UpperA : Bone.UpperB, 0, 0) : (a ? Bone.UpperA : Bone.UpperB, a ? Bone.LowerA : Bone.LowerB, Step(Elbow - 0.14f, Elbow + 0.14f, x));
    }
    internal static (int, int, float) HandBones(Vector3 p) => (p.X > 0 ? Bone.HandA : Bone.HandB, p.X > 0 ? Bone.ThumbA : Bone.ThumbB, Step(0.09f, 0.16f, p.Z - Shoulder.Z));

    private static readonly Lazy<(AvatarMesh Hoodie, AvatarMesh Legs, AvatarMesh Sleeves, AvatarMesh Hands, AvatarMesh Strings)> Common = new(() =>
    {
        var torso = Torso;
        var hood = Join(0.1f, torso, Ball(0, 1.0f, -0.22f, 0.50f, 0.20f, 0.30f), Ball(0, 0.98f, 0.10f, 0.40f, 0.12f, 0.30f));
        var pocket = Block(V(0, 0.30f, 0.3f), V(0.52f, 0.26f, 0.6f), 0.08f);
        Form play = p => { var q = new Vector2(p.X + 0.03f, p.Y - 0.70f); return p.Z < 0 ? 1 : Math.Max(-q.X - 0.055f, q.X * 0.5f + Math.Abs(q.Y) * 0.866f - 0.055f) - 0.018f; };
        var hoodie = Cast(hood, V(-0.75f, -0.1f, -0.65f), V(0.75f, 1.3f, 0.6f), 0.045f, Spine, p => new(Math.Abs(pocket(p)) - 0.012f, play(p), p.Y - 0.05f, 1));

        var leg = LegForm;
        var legs = Cast(leg, V(-0.6f, -0.1f, -0.1f), V(0.6f, 0.5f, 0.95f), 0.04f, LegBones, p =>
        {
            var x = Math.Abs(p.X) - 0.31f;
            float Dot(float dx, float y, float w, float h) => p.Z < 0.7f ? 1 : (new Vector2((x - dx) / w, (p.Y - y) / h).Length() - 1) * Math.Min(w, h);
            return new(0.60f - p.Z, Min(Dot(0, 0.15f, 0.085f, 0.07f), Dot(-0.095f, 0.29f, 0.036f, 0.045f), Dot(0, 0.33f, 0.036f, 0.045f), Dot(0.095f, 0.29f, 0.036f, 0.045f)), 1, 1);
        }, p => Math.Min(leg(p), torso(p)));

        var sleeves = Cast(Sleeve, V(-1.35f, 0.5f, -0.3f), V(1.35f, 1.1f, 0.3f), 0.04f, ArmBones, p => new(Wrist - 0.075f - Math.Abs(p.X), 1, 1, 1));
        var hands = Cast(HandForm, V(-1.45f, 0.55f, -0.25f), V(1.45f, 1.05f, 0.4f), 0.03f, HandBones);

        var strings = Cast(Twice(Join(0.01f, Bar(V(0.13f, 0.90f, 0.385f), V(0.14f, 0.68f, 0.40f), 0.018f, 0.018f), Ball(0.14f, 0.66f, 0.40f, 0.03f, 0.045f, 0.03f))), V(-0.2f, 0.55f, 0.3f), V(0.2f, 0.95f, 0.5f), 0.02f, Spine);
        return (hoodie, legs, sleeves, hands, strings);
    });

    /// <summary>The seat, the bucket of popcorn, a piece of it, and what flies from somebody who sleeps. The same for all.</summary>
    public static readonly Lazy<AvatarPart[]> Props = new(() =>
    {
        var chair = Join(0.10f, Block(V(0, -0.27f, 0.10f), V(1.62f, 0.50f, 1.10f), 0.16f), Block(V(0, 0.66f, -0.60f), V(1.66f, 2.05f, 0.40f), 0.20f), Twice(Block(V(0.86f, -0.02f, 0.10f), V(0.30f, 0.92f, 1.16f), 0.14f)));
        var seat = Cast(chair, V(-1.1f, -0.6f, -0.9f), V(1.1f, 1.8f, 0.8f), 0.07f, On(Bone.Chair), p => new(Math.Abs(MathF.Abs(p.X) - 0.62f) - 0.014f + (p.Z > -0.35f ? 1 : 0), 1, 1, 1));
        static float Across(float y) => 0.20f + (y + 0.22f) * 0.16f;
        Form bucket = p => { var r = new Vector2(p.X, p.Z).Length(); return Math.Max(Math.Max(r - Across(p.Y), Math.Abs(p.Y) - 0.22f), -Math.Max(r - Across(p.Y) + 0.03f, 0.10f - p.Y)) * 0.95f; };
        var stripes = Cast(bucket, V(-0.32f, -0.25f, -0.32f), V(0.32f, 0.25f, 0.32f), 0.028f, On(Bone.Cup), p => new(MathF.Cos(MathF.Atan2(p.X, p.Z) * 7) * 0.03f, 1, 1, 1));
        var corn = Join(0.03f, [.. Enumerable.Range(0, 17).Select(i => { var (r, a) = (i == 0 ? 0 : i < 7 ? 0.11f : 0.205f, i * (i < 7 ? 1.047f : 0.628f)); return Ball(MathF.Sin(a) * r, 0.24f - r * 0.35f + i % 3 * 0.02f, MathF.Cos(a) * r, 0.075f, 0.065f, 0.075f); })]);
        var top = Cast(corn, V(-0.32f, 0.05f, -0.32f), V(0.32f, 0.36f, 0.32f), 0.026f, On(Bone.Cup), p => new(MathF.Sin(p.X * 31) * MathF.Sin(p.Z * 29 + 1) * 0.03f + 0.012f, 1, 1, 1));
        var one = Cast(Join(0.03f, Ball(0.03f, 0, 0, 0.055f, 0.05f, 0.05f), Ball(-0.03f, 0.02f, 0.01f, 0.05f, 0.05f, 0.05f), Ball(0, -0.03f, 0.03f, 0.045f, 0.045f, 0.045f)), new(-0.11f), new(0.11f), 0.02f, On(Bone.Morsel));
        var z = Join(0.02f, Bar(V(-0.09f, 0.11f, 0), V(0.09f, 0.11f, 0), 0.032f, 0.032f), Bar(V(0.09f, 0.11f, 0), V(-0.09f, -0.11f, 0), 0.03f, 0.03f), Bar(V(-0.09f, -0.11f, 0), V(0.09f, -0.11f, 0), 0.032f, 0.032f));
        AvatarMesh Letter(int n) => Cast(z, V(-0.15f, -0.17f, -0.06f), V(0.15f, 0.17f, 0.06f), 0.022f, On(Bone.Snore + n));
        return
        [
            new(seat, [AvatarPart.ToneDark, AvatarPart.Tone], 0.12f),
            new(stripes, [0xF7F3EC, 0xE8434A], 0.25f), new(top, [0xFFF3D2, 0xFFD877]), new(one, [0xFFF0C4]),
            new(Letter(0), [0xDCE8FF], 0.2f, Glow: 0.5f), new(Letter(1), [0xDCE8FF], 0.2f, Glow: 0.5f), new(Letter(2), [0xDCE8FF], 0.2f, Glow: 0.5f),
        ];
    });

    /// <summary>The end of the barrel, as the gun lies in the hand: the barrel points along X, and Y is up.</summary>
    public static readonly Vector3 GunEnd = new(1.02f, 0.24f, 0);

    /// <summary>A toy gun, much too large for whoever holds it. It takes the place of the controller.</summary>
    public static readonly Lazy<AvatarPart[]> Gun = new(() =>
    {
        var barrel = Cut(0.02f, Join(0.03f, Bar(V(0.20f, 0.24f, 0), V(0.86f, 0.24f, 0), 0.105f, 0.120f), Block(V(0.10f, 0.20f, 0), V(0.42f, 0.30f, 0.20f), 0.08f), Block(V(-0.14f, 0.36f, 0), V(0.10f, 0.20f, 0.09f), 0.04f)), Bar(V(0.80f, 0.24f, 0), V(1.2f, 0.24f, 0), 0.085f, 0.085f));
        var ring = Cut(0.02f, Bar(V(0.87f, 0.24f, 0), V(0.93f, 0.24f, 0), 0.165f, 0.165f), Bar(V(0.60f, 0.24f, 0), V(1.2f, 0.24f, 0), 0.090f, 0.090f));
        var sight = Ball(0.80f, 0.40f, 0, 0.045f, 0.06f, 0.03f);
        var drum = Bar(V(0.12f, 0.20f, 0), V(0.28f, 0.20f, 0), 0.165f, 0.165f);
        var grip = Join(0.05f, Bar(V(-0.06f, 0.10f, 0), V(-0.17f, -0.24f, 0), 0.105f, 0.125f));
        Form guard = p => { var q = new Vector2(p.X - 0.12f, p.Y + 0.02f); return new Vector2(q.Length() - 0.11f, p.Z).Length() - 0.028f; };
        var (low, high) = (V(-0.4f, -0.45f, -0.25f), V(1.15f, 0.55f, 0.25f));
        return
        [
            new(Cast(barrel, low, high, 0.028f, On(Bone.Pad)), [0x7C8CA8], 0.85f),
            new(Cast(Join(0.01f, ring, sight), low, high, 0.026f, On(Bone.Pad)), [0xFF7A2E], 0.45f),
            new(Cast(drum, low, high, 0.030f, On(Bone.Pad), p => new(MathF.Cos(MathF.Atan2(p.Z, p.Y - 0.20f) * 6) * 0.05f - 0.03f, 1, 1, 1)), [0x4C5870, 0x9FB0CC], 0.85f),
            new(Cast(Join(0.01f, grip, guard), low, high, 0.028f, On(Bone.Pad)), [0xC4552E], 0.30f),
        ];
    });

    /// <summary>The end of the laser pointer, which lies in the hand as the gun does.</summary>
    public static readonly Vector3 LaserEnd = new(0.60f, 0.10f, 0);

    /// <summary>A laser pointer, as thick as a marker so that it can be seen from the sofa.</summary>
    public static readonly Lazy<AvatarPart[]> Laser = new(() =>
    {
        var (low, high) = (V(-0.40f, -0.12f, -0.22f), V(0.74f, 0.34f, 0.22f));
        return
        [
            new(Cast(Bar(V(-0.26f, 0.10f, 0), V(0.44f, 0.10f, 0), 0.088f, 0.088f), low, high, 0.022f, On(Bone.Pad)), [0x2E3650], 0.75f),
            new(Cast(Join(0.01f, Bar(V(0.44f, 0.10f, 0), V(0.56f, 0.10f, 0), 0.100f, 0.074f), Bar(V(-0.32f, 0.10f, 0), V(-0.25f, 0.10f, 0), 0.094f, 0.094f)), low, high, 0.022f, On(Bone.Pad)), [0xD9DEE6], 0.9f),
            new(Cast(Ball(0.10f, 0.19f, 0, 0.075f, 0.035f, 0.045f), low, high, 0.018f, On(Bone.Pad)), [0xE8322E], 0.5f),
            new(Cast(Ball(0.57f, 0.10f, 0, 0.035f, 0.05f, 0.05f), low, high, 0.016f, On(Bone.Pad)), [0xFF5A4E], 0.4f, Glow: 0.8f),
        ];
    });

    // ---- Each of them ----

    /// <summary>Looked at with every hat: ears, horns and points stay in sight, and the hat sits between them.</summary>
    private static AvatarFit FitOf(string id) => id switch
    {
        "fox" => new(0.56f, 0.02f, 0.86f), "cat" => new(0.55f, 0.02f, 0.88f), "dog" => new(0.55f, 0.02f, 1.02f), "bear" or "panda" => new(0.56f, 0.04f, 0.92f), "koala" => new(0.56f, 0.02f, 1.0f),
        "raccoon" => new(0.55f, 0.03f, 0.88f), "rabbit" => new(0.58f, 0.16f, 0.74f), "owl" => new(0.56f, 0.02f, 0.94f), "penguin" => new(0.56f, 0.02f, 1.02f), "frog" => new(0.82f, -0.04f, 0.98f),
        "octopus" => new(0.84f, -0.02f, 0.96f), "axolotl" => new(0.50f, 0.02f, 0.98f), "dragon" => new(0.56f, 0.10f, 0.80f), "unicorn" => new(0.62f, -0.06f, 0.92f), "alien" => new(0.72f, 0.0f, 0.98f),
        "robot" => new(0.64f, 0.0f, 1.05f), "ghost" => new(0.72f, 0.0f, 0.92f), "moon" => new(0.58f, 0.0f, 1.0f), "star" => new(0.84f, 0.0f, 0.74f, 0, 0.10f), "rocket" => new(1.02f, 0.0f, 0.86f),
        "popcorn" => new(0.82f, 0.0f, 0.90f), "pad" => new(0.50f, 0.0f, 0.86f), "crown" => new(0.96f, 0.0f, 1.12f), _ => new(0.56f, 0.02f, 0.95f),
    };

    private static readonly Vector3 Low = new(-1.5f, -1.0f, -1.2f), High = new(1.5f, 1.9f, 1.3f);

    private static AvatarBody Make(string id)
    {
        var parts = new List<AvatarPart>();
        var (hand, legs, sole, toes) = (White, White, Pink, (uint?)null);
        AvatarFace face = new(0.31f, 0.02f, 0.105f, 0.145f, AvatarEyes.Dark, -0.27f, 0.13f, AvatarMouth.Cat, 0.50f, -0.20f);
        var (ear, top, feet, beak) = (V(0.5f, 0.5f, 0), 1.2f, true, false);

        // The bounds of a shape, by looking where it is.
        (Vector3, Vector3) Around(Form f)
        {
            var (low, high) = (High, Low);
            const float step = 0.1f;
            for (var x = Low.X; x <= High.X; x += step) for (var y = Low.Y; y <= High.Y; y += step) for (var z = Low.Z; z <= High.Z; z += step)
                if (new Vector3(x, y, z) is var p && f(p) < step) (low, high) = (Vector3.Min(low, p), Vector3.Max(high, p));
            return (low - new Vector3(step), high + new Vector3(step));
        }
        void Add(Form f, uint[] coats, Func<Vector3, Vector4>? paint = null, float gloss = 0, Func<Vector3, (int, int, float)>? bones = null, float grid = 0.045f, bool front = false, float glow = 0, Form? shade = null, bool cap = false)
        {
            var (low, high) = Around(f);
            parts.Add(new(Cast(f, low, high, grid, bones ?? OnHead, paint, shade), coats, gloss, front, glow) { Cap = cap });
        }
        // The head, whose ears move from their roots up.
        void Head(Form f, uint[] coats, Func<Vector3, Vector4>? paint, Vector3 root, Vector3 way, float gloss = 0, float soft = 0.3f, float grid = 0.04f)
        {
            (ear, way) = (root, Vector3.Normalize(way));
            Add(f, coats, paint, gloss, p => { var q = p with { X = Math.Abs(p.X) }; return (Bone.Head, p.X > 0 ? Bone.EarA : Bone.EarB, Step(0, soft, Vector3.Dot(q - root, way))); }, grid, true);
        }
        void Snout(float y, float z, float w = 0.075f, uint colour = Nose) => Add(Join(0.05f, Ball(0, y, z, w, w * 0.7f, w * 0.6f), Ball(0, y - w * 0.4f, z, w * 0.5f, w * 0.5f, w * 0.5f)), [colour], gloss: 0.9f, grid: 0.02f);
        void Tail(Form f, uint[] coats, Func<Vector3, Vector4>? paint = null) => Add(f, coats, paint, bones: On(Bone.Tail), grid: 0.05f);

        var ball = Ball(0, 0, 0, 0.86f, 0.75f, 0.74f);
        var cheeks = Join(0.35f, ball, Twice(Ball(0.42f, -0.24f, 0.16f, 0.42f, 0.38f, 0.48f)));

        switch (id)
        {
            case "fox":
            {
                (hand, legs, toes) = (0x4A2E2A, 0xF0833A, 0x4A2E2A);
                face = face with { EyeX = 0.33f, EyeY = 0.04f, MouthY = -0.335f, MouthW = 0.11f, CheekX = 0.56f, CheekY = -0.17f };
                var ears = Twice(Flat(Bar(V(0.50f, 0.46f, -0.05f), V(0.66f, 1.10f, -0.08f), 0.30f, 0.04f), V(0.55f, 0.7f, -0.06f), V(1, 1, 0.55f)));
                var inner = Twice(Bar(V(0.53f, 0.55f, 0.16f), V(0.64f, 0.92f, 0.06f), 0.17f, 0.02f));
                var head = Join(0.18f, cheeks, ears, Bar(V(0, -0.20f, 0.55f), V(0, -0.21f, 0.86f), 0.24f, 0.12f));
                Head(head, [0xF58B3C, 0xFFF4E6, 0x4A2E2A, 0xFFD9B8], p =>
                {
                    var x = Math.Abs(p.X);
                    return new(p.Z < -0.1f ? 1 : Min(new Vector2((x - 0.42f) / 0.44f, (p.Y + 0.42f) / 0.40f).Length() - 1, new Vector2(x / 0.30f, (p.Y + 0.40f) / 0.24f).Length() - 1) * 0.35f, 0.92f - p.Y, p.Z > 0 ? inner(p) : 1, 1);
                }, V(0.52f, 0.52f, 0), V(0.2f, 1, 0));
                Snout(-0.17f, 0.97f);
                Tail(Join(0.1f, Bar(V(0.1f, 0.15f, -0.35f), V(0.85f, 0.45f, -0.35f), 0.16f, 0.27f), Bar(V(0.85f, 0.45f, -0.35f), V(1.08f, 0.95f, -0.3f), 0.27f, 0.06f)), [0xF58B3C, 0xFFF4E6], p => new(0.68f - p.Y, 1, 1, 1));
                break;
            }
            case "cat":
            {
                (hand, legs, toes) = (White, 0xA9A6C4, White);
                face = face with { CheekX = 0.54f, MouthY = -0.27f, EyeW = 0.115f, EyeH = 0.155f };
                var ears = Twice(Flat(Bar(V(0.50f, 0.42f, -0.02f), V(0.62f, 0.94f, -0.02f), 0.30f, 0.05f), V(0.5f, 0.6f, 0), V(1, 1, 0.55f)));
                var inner = Twice(Bar(V(0.53f, 0.50f, 0.2f), V(0.60f, 0.78f, 0.1f), 0.16f, 0.02f));
                Head(Join(0.14f, cheeks, ears, Twice(Ball(0.10f, -0.24f, 0.66f, 0.17f, 0.13f, 0.14f))), [0xA9A6C4, White, 0x7C78A0, 0xFFB4C2], p =>
                {
                    var x = Math.Abs(p.X);
                    float Stripe(float ax, float ay, float bx, float by, float w) { var (a, b, q) = (new Vector2(ax, ay), new Vector2(bx, by), new Vector2(x, p.Y)); var t = Math.Clamp(Vector2.Dot(q - a, b - a) / (b - a).LengthSquared(), 0, 1); return Vector2.Distance(q, a + (b - a) * t) - w * (1 - t * 0.6f); }
                    return new(p.Z < 0 ? 1 : (new Vector2(x / 0.34f, (p.Y + 0.36f) / 0.27f).Length() - 1) * 0.27f, Min(Stripe(0, 0.72f, 0, 0.36f, 0.055f), Stripe(0.2f, 0.72f, 0.16f, 0.44f, 0.045f), Stripe(0.95f, 0.02f, 0.66f, 0.0f, 0.045f), Stripe(0.95f, -0.18f, 0.68f, -0.16f, 0.045f)), p.Z > 0 ? inner(p) : 1, 1);
                }, V(0.50f, 0.5f, 0), V(0.2f, 1, 0));
                Snout(-0.13f, 0.80f, 0.055f, 0xF08098);
                Tail(Join(0.1f, Bar(V(0.1f, 0.12f, -0.4f), V(0.90f, 0.2f, -0.35f), 0.11f, 0.11f), Bar(V(0.90f, 0.2f, -0.35f), V(1.05f, 0.95f, -0.3f), 0.11f, 0.10f)), [0xA9A6C4, 0x7C78A0], p => new(MathF.Sin(p.Y * 22) * 0.04f, 1, 1, 1));
                break;
            }
            case "dog":
            {
                (hand, legs, toes) = (0xFFF1DC, 0xE9B673, 0xFFF1DC);
                face = face with { MouthY = -0.33f, MouthW = 0.15f, CheekX = 0.55f };
                var ears = Twice(Flat(Join(0.1f, Bar(V(0.66f, 0.48f, 0), V(0.98f, 0.20f, 0.02f), 0.15f, 0.19f), Bar(V(0.98f, 0.20f, 0.02f), V(1.02f, -0.22f, 0.06f), 0.19f, 0.22f)), V(0.9f, 0.1f, 0), V(1, 1, 0.7f)));
                Head(Join(0.10f, cheeks, ears, Ball(0, -0.25f, 0.62f, 0.30f, 0.22f, 0.26f)), [0xF0C080, 0xFFF4E2, 0x9A5F38], p =>
                {
                    var x = Math.Abs(p.X);
                    return new(p.Z < 0 ? 1 : Min(new Vector2(x / 0.33f, (p.Y + 0.28f) / 0.28f).Length() - 1, new Vector2(p.X / (0.10f + Math.Max(0, p.Y) * 0.16f), Math.Min(0, p.Y)).Length() - 1) * 0.2f, Min(ears(p) - 0.02f, Patch(-0.33f, 0.06f, 0.24f, 0.28f, 0.3f)(p)), 1, 1);
                }, V(0.72f, 0.45f, 0), V(1, -0.6f, 0));
                Snout(-0.14f, 0.87f, 0.095f);
                Tail(Bar(V(0.1f, 0.2f, -0.4f), V(0.85f, 0.75f, -0.4f), 0.12f, 0.09f), [0xF0C080, 0xFFF4E2], p => new(0.62f - p.Y, 1, 1, 1));
                break;
            }
            case "bear" or "koala" or "panda":
            {
                var (fur, light, inside) = id switch { "bear" => (0xA8703Fu, 0xF1D3A5u, 0xE6B07Cu), "koala" => (0xA7B0BEu, 0xF4F1EEu, 0xF7C6CFu), _ => (White, White, 0x55505Eu) };
                (hand, legs, toes, sole) = id == "panda" ? (Black, Black, (uint?)null, 0x8A8494u) : (fur, fur, null, light);
                var big = id == "koala";
                var ears = big ? Twice(Join(0.06f, Ball(0.86f, 0.40f, -0.05f, 0.36f, 0.35f, 0.17f), Ball(1.05f, 0.22f, -0.05f, 0.14f, 0.14f, 0.12f), Ball(1.12f, 0.45f, -0.05f, 0.13f, 0.13f, 0.12f))) : Twice(Ball(0.60f, 0.60f, -0.05f, 0.27f, 0.27f, 0.16f));
                var inner = big ? Twice(Ball(0.88f, 0.38f, 0.13f, 0.23f, 0.22f, 0.12f)) : Twice(Ball(0.60f, 0.60f, 0.12f, 0.155f, 0.155f, 0.10f));
                face = face with { MouthY = big ? -0.40f : -0.33f, MouthW = big ? 0.10f : 0.12f, CheekX = 0.54f, EyeX = big ? 0.36f : 0.32f, EyeY = big ? 0.0f : 0.02f, Eyes = id == "panda" ? AvatarEyes.Ringed : AvatarEyes.Dark, EyeW = id == "panda" ? 0.095f : 0.10f, EyeH = 0.13f };
                Head(Join(big ? 0.06f : 0.10f, cheeks, ears, Ball(0, -0.26f, 0.60f, 0.27f, 0.20f, big ? 0.16f : 0.24f)), id == "panda" ? [White, Black, White] : [fur, light, inside], id == "panda"
                    ? p => new(Min(ears(p) - 0.03f, p.Z < 0 ? 1 : Patch(0.34f, -0.02f, 0.18f, 0.25f, -0.55f)(p with { X = Math.Abs(p.X) })), 1, 1, 1)
                    : p => new(p.Z < 0 ? 1 : (new Vector2(p.X / 0.31f, (p.Y + 0.28f) / 0.23f).Length() - 1) * 0.23f, p.Z > 0 ? inner(p) : 1, 1, 1), big ? V(0.66f, 0.35f, 0) : V(0.5f, 0.5f, 0), big ? V(1, 0.1f, 0) : V(0.7f, 0.7f, 0));
                if (big) Add(Ball(0, -0.12f, 0.80f, 0.125f, 0.19f, 0.10f), [0x3B3A47], gloss: 0.7f, grid: 0.025f);
                else Snout(-0.16f, 0.83f, 0.085f);
                if (id != "koala") Tail(Ball(0.40f, 0.12f, -0.42f, 0.16f, 0.16f, 0.16f), [id == "panda" ? Black : fur]);
                break;
            }
            case "raccoon":
            {
                (hand, legs, toes) = (0x4A4752, 0x9A99A6, 0x4A4752);
                face = face with { EyeX = 0.34f, EyeY = 0.0f, Eyes = AvatarEyes.Ringed, EyeW = 0.10f, EyeH = 0.13f, MouthY = -0.36f, MouthW = 0.10f, CheekX = 0.62f, CheekY = -0.28f };
                var ears = Twice(Flat(Bar(V(0.54f, 0.48f, -0.03f), V(0.66f, 0.80f, -0.03f), 0.24f, 0.13f), V(0.6f, 0.6f, 0), V(1, 1, 0.55f)));
                var inner = Twice(Bar(V(0.56f, 0.54f, 0.15f), V(0.65f, 0.75f, 0.08f), 0.13f, 0.06f));
                Head(Join(0.14f, cheeks, ears, Bar(V(0, -0.22f, 0.55f), V(0, -0.24f, 0.80f), 0.23f, 0.14f)), [0x9A99A6, 0xF6F4F2, 0x413E4A, 0xF6F4F2], p =>
                {
                    var (x, front) = (Math.Abs(p.X), p.Z > -0.1f);
                    var mask = front ? (new Vector2((x - 0.42f) / 0.36f, (p.Y - 0.0f + (x - 0.3f) * 0.45f) / 0.20f).Length() - 1) * 0.2f : 1;
                    return new(front ? Min(new Vector2((x - 0.36f) / 0.42f, (p.Y - 0.13f + (x - 0.3f) * 0.3f) / 0.22f).Length() - 1, new Vector2(x / 0.46f, (p.Y + 0.40f) / 0.27f).Length() - 1) * 0.2f : 1, Min(mask, (new Vector2(x / 0.07f, (p.Y - 0.35f) / 0.36f).Length() - 1) * 0.07f + (front ? 0 : 1)), p.Z > 0 ? inner(p) : 1, 1);
                }, V(0.55f, 0.55f, 0), V(0.3f, 1, 0));
                Snout(-0.18f, 0.93f, 0.075f);
                Tail(Join(0.1f, Bar(V(0.1f, 0.15f, -0.35f), V(0.90f, 0.40f, -0.35f), 0.16f, 0.24f), Bar(V(0.90f, 0.40f, -0.35f), V(1.10f, 0.95f, -0.3f), 0.24f, 0.10f)), [0x9A99A6, 0x413E4A], p => new(MathF.Sin((p.Y + p.X * 0.6f) * 15) * 0.05f, 1, 1, 1));
                break;
            }
            case "rabbit":
            {
                (hand, legs) = (0xFFFDFB, 0xFFF3F1);
                face = face with { MouthY = -0.24f, MouthW = 0.10f, CheekX = 0.50f, CheekY = -0.18f, EyeH = 0.155f };
                top = 1.85f;
                var ears = Twice(Flat(Join(0.1f, Bar(V(0.28f, 0.55f, -0.05f), V(0.38f, 1.15f, -0.08f), 0.15f, 0.20f), Bar(V(0.38f, 1.15f, -0.08f), V(0.44f, 1.58f, -0.08f), 0.20f, 0.10f)), V(0.35f, 1, -0.05f), V(1, 1, 0.6f)));
                var inner = Twice(Bar(V(0.31f, 0.80f, 0.08f), V(0.42f, 1.45f, 0.04f), 0.09f, 0.07f));
                Head(Join(0.10f, cheeks, ears, Twice(Ball(0.09f, -0.22f, 0.68f, 0.14f, 0.11f, 0.11f))), [0xFFF3F1, 0xFFB3C1], p => new(p.Z > -0.05f ? inner(p) : 1, 1, 1, 1), V(0.3f, 0.65f, 0), V(0.1f, 1, 0), soft: 0.7f);
                Snout(-0.12f, 0.79f, 0.05f, 0xF58CA2);
                Tail(Ball(0.42f, 0.14f, -0.42f, 0.18f, 0.18f, 0.18f), [0xFFFFFF]);
                break;
            }
            case "owl":
            {
                (hand, legs, sole, toes, beak) = (0x8A5A3C, 0xF2A33A, 0xD98720, 0xF2A33A, true);
                face = face with { EyeX = 0.32f, EyeY = 0.08f, EyeW = 0.215f, EyeH = 0.215f, Eyes = AvatarEyes.Wide, Mouth = AvatarMouth.None, CheekX = 0.62f, CheekY = -0.24f };
                var tufts = Twice(Bar(V(0.42f, 0.52f, 0.05f), V(0.80f, 0.92f, 0), 0.24f, 0.03f));
                Head(Join(0.16f, cheeks, tufts), [0x9A6845, 0xF7E3C4, 0x7A4E33], p =>
                {
                    var x = Math.Abs(p.X);
                    return new(p.Z < 0 ? 1 : (new Vector2((x - 0.32f) / 0.36f, (p.Y - 0.04f) / 0.40f).Length() - 1) * 0.36f, Min(tufts(p) + 0.05f, (new Vector2(x / 0.16f, (p.Y - 0.62f) / 0.30f).Length() - 1) * 0.16f), 1, 1);
                }, V(0.5f, 0.6f, 0), V(0.7f, 0.7f, 0));
                Add(Bar(V(0, -0.09f, 0.72f), V(0, -0.20f, 0.90f), 0.105f, 0.03f), [0xF5A623], gloss: 0.4f, grid: 0.022f);
                Add(Bar(V(0, -0.17f, 0.72f), V(0, -0.22f, 0.84f), 0.07f, 0.03f), [0xD98720], gloss: 0.4f, bones: On(Bone.Jaw), grid: 0.022f);
                break;
            }
            case "penguin":
            {
                (hand, legs, sole, toes, beak) = (0x37466E, 0xF7A928, 0xE08C12, 0xF7A928, true);
                face = face with { EyeX = 0.27f, EyeY = 0.04f, Mouth = AvatarMouth.None, CheekX = 0.46f, CheekY = -0.17f };
                Head(Join(0.12f, cheeks, Bar(V(0, 0.7f, -0.05f), V(0.10f, 0.92f, -0.12f), 0.08f, 0.03f), Bar(V(0, 0.7f, -0.05f), V(-0.08f, 0.90f, -0.1f), 0.07f, 0.03f)), [0x37466E, White], p =>
                {
                    var x = Math.Abs(p.X);
                    return new(p.Z < 0 ? 1 : Min((new Vector2((x - 0.27f) / 0.33f, (p.Y - 0.04f) / 0.37f).Length() - 1) * 0.33f, (new Vector2(x / 0.55f, (p.Y + 0.30f) / 0.40f).Length() - 1) * 0.4f), 1, 1, 1);
                }, V(0.9f, 0.9f, 0), V(1, 1, 0));
                Add(Flat(Bar(V(0, -0.12f, 0.70f), V(0, -0.15f, 0.93f), 0.13f, 0.045f), V(0, -0.13f, 0.8f), V(1, 0.6f, 1)), [0xF9A825], gloss: 0.4f, grid: 0.022f);
                Add(Flat(Bar(V(0, -0.185f, 0.70f), V(0, -0.20f, 0.87f), 0.10f, 0.04f), V(0, -0.19f, 0.8f), V(1, 0.6f, 1)), [0xDE8A12], gloss: 0.4f, bones: On(Bone.Jaw), grid: 0.022f);
                break;
            }
            case "frog":
            {
                (hand, legs, sole) = (0x6CC04A, 0x6CC04A, 0xD9F2B0);
                face = face with { EyeX = 0.44f, EyeY = 0.60f, EyeW = 0.20f, EyeH = 0.20f, Eyes = AvatarEyes.Wide, Iris = 0xFFFFFF, MouthY = -0.10f, MouthW = 0.42f, Mouth = AvatarMouth.Line, CheekX = 0.58f, CheekY = -0.06f };
                var wide = Join(0.3f, Ball(0, -0.08f, 0, 0.90f, 0.66f, 0.74f), Twice(Ball(0.40f, -0.26f, 0.14f, 0.46f, 0.38f, 0.50f)));
                Head(Join(0.10f, wide, Twice(Ball(0.44f, 0.58f, 0.22f, 0.29f, 0.29f, 0.29f))), [0x6CC04A, 0xE4F5BE], p => new(p.Z < 0 ? 1 : (new Vector2(p.X / 0.78f, (p.Y + 0.52f) / 0.34f).Length() - 1) * 0.34f, 1, 1, 1), V(0.9f, 0.9f, 0), V(1, 1, 0), 0.25f);
                break;
            }
            case "octopus":
            {
                (hand, legs, sole) = (0xC77DE0, 0xC77DE0, 0xF6D3F5);
                face = face with { EyeX = 0.28f, EyeY = -0.06f, EyeH = 0.155f, MouthY = -0.32f, Mouth = AvatarMouth.Line, MouthW = 0.11f, CheekX = 0.48f, CheekY = -0.26f };
                var curls = Enumerable.Range(0, 7).Select(i => { var a = (i - 3) * 0.80f; var (s, c) = MathF.SinCos(a); return Join(0.05f, Bar(V(s * 0.62f, -0.40f, c * 0.50f), V(s * 0.95f, -0.62f, c * 0.78f), 0.17f, 0.11f), Bar(V(s * 0.95f, -0.62f, c * 0.78f), V(s * 1.05f, -0.46f, c * 0.88f), 0.11f, 0.07f)); }).Where((_, i) => i != 3).ToArray();
                Head(Join(0.12f, [Join(0.4f, Ball(0, 0.22f, -0.04f, 0.84f, 0.82f, 0.76f), Ball(0, -0.22f, 0, 0.74f, 0.46f, 0.66f)), .. curls]), [0xCF86E8, 0xF3BDF2], p => new(Min((V(0.40f, 0.62f, 0.5f) - p).Length() - 0.12f, (V(-0.30f, 0.80f, 0.42f) - p).Length() - 0.09f, (V(-0.56f, 0.52f, 0.46f) - p).Length() - 0.07f), 1, 1, 1), V(0.55f, -0.45f, 0), V(1, -0.5f, 0), 0.3f, 0.5f);
                break;
            }
            case "axolotl":
            {
                (hand, legs, sole) = (0xFFB7C8, 0xFFB7C8, 0xFFE3EA);
                face = face with { EyeX = 0.46f, EyeY = 0.0f, EyeW = 0.085f, EyeH = 0.105f, MouthY = -0.20f, MouthW = 0.24f, Mouth = AvatarMouth.Line, CheekX = 0.56f, CheekY = -0.22f };
                Form Frill(float y, float ty, float l) => Join(0.05f, [Bar(V(0.74f, y, -0.1f), V(0.74f + l, ty, -0.14f), 0.08f, 0.045f), .. Enumerable.Range(1, 4).Select(i => Ball(0.74f + l * i / 4, y + (ty - y) * i / 4, -0.12f, 0.075f, 0.105f, 0.06f))]);
                var frills = Twice(Join(0.03f, Frill(0.32f, 0.78f, 0.46f), Frill(0.08f, 0.24f, 0.58f), Frill(-0.16f, -0.28f, 0.46f)));
                Head(Join(0.06f, Join(0.3f, Ball(0, 0, 0, 0.92f, 0.68f, 0.70f), Ball(0, -0.18f, 0.2f, 0.74f, 0.42f, 0.56f)), frills, Bar(V(0, 0.60f, -0.3f), V(0, 0.80f, 0.1f), 0.06f, 0.05f)), [0xFFC2D0, 0xF0648C, 0xFFE8EE], p => new(p.X * p.X > 0.62f * 0.62f ? frills(p) - 0.035f : 1, p.Z < 0 ? 1 : (new Vector2(p.X / 0.5f, (p.Y + 0.46f) / 0.22f).Length() - 1) * 0.22f, 1, 1), V(0.80f, 0.1f, 0), V(1, 0.1f, 0), 0.2f, 0.45f);
                Tail(Flat(Bar(V(0.1f, 0.15f, -0.4f), V(1.0f, 0.55f, -0.35f), 0.16f, 0.09f), V(0.5f, 0.3f, -0.4f), V(1, 1.4f, 0.7f)), [0xFFC2D0, 0xF0648C], p => new(0.52f - p.Y, 1, 1, 1));
                break;
            }
            case "dragon":
            {
                (hand, legs, sole, toes) = (0x3FB8A4, 0x3FB8A4, 0xFFE9B0, null);
                face = face with { EyeX = 0.36f, EyeY = 0.08f, MouthY = -0.36f, MouthW = 0.20f, Mouth = AvatarMouth.Line, CheekX = 0.60f, CheekY = -0.16f };
                top = 1.3f;
                var ears = Twice(Flat(Bar(V(0.74f, 0.25f, -0.05f), V(1.16f, 0.46f, -0.12f), 0.20f, 0.03f), V(0.9f, 0.3f, -0.08f), V(1, 1, 0.45f)));
                Head(Join(0.14f, cheeks, ears, Ball(0, -0.24f, 0.58f, 0.40f, 0.24f, 0.32f), Twice(Ball(0.14f, -0.09f, 0.82f, 0.075f, 0.06f, 0.06f))), [0x46C6B0, 0xFFF0C2, 0x2E9484, 0x1F6B60], p =>
                    new(p.Z < 0 ? 1 : (new Vector2(p.X / 0.46f, (p.Y + 0.50f) / 0.24f).Length() - 1) * 0.24f, Min((V(0.52f, 0.48f, 0.42f) - p).Length() - 0.09f, (V(0.36f, 0.62f, 0.34f) - p).Length() - 0.06f, (V(-0.56f, 0.44f, 0.42f) - p).Length() - 0.075f), (new Vector3((Math.Abs(p.X) - 0.14f) / 0.03f, (p.Y + 0.085f) / 0.022f, p.Z < 0.8f ? 9 : 0).Length() - 1) * 0.022f, 1), V(0.8f, 0.3f, 0), V(1, 0.4f, 0));
                Add(Twice(Join(0.05f, Bar(V(0.34f, 0.60f, 0), V(0.46f, 0.92f, -0.06f), 0.11f, 0.08f), Bar(V(0.46f, 0.92f, -0.06f), V(0.42f, 1.16f, -0.14f), 0.08f, 0.02f))), [0xFFE9B0], gloss: 0.4f, grid: 0.03f);
                Add(Join(0.02f, Bar(V(0, 0.70f, 0.22f), V(0, 0.92f, 0.16f), 0.10f, 0.02f), Bar(V(0, 0.72f, -0.05f), V(0, 0.98f, -0.14f), 0.12f, 0.02f), Bar(V(0, 0.58f, -0.4f), V(0, 0.82f, -0.52f), 0.12f, 0.02f)), [0xFF8C5A], grid: 0.03f);
                Tail(Join(0.1f, Bar(V(0.1f, 0.12f, -0.4f), V(0.92f, 0.22f, -0.35f), 0.2f, 0.13f), Bar(V(0.92f, 0.22f, -0.35f), V(1.12f, 0.70f, -0.3f), 0.13f, 0.03f)), [0x46C6B0]);
                break;
            }
            case "unicorn":
            {
                (hand, legs, toes, sole) = (0xFFE3F1, White, 0xE7A6E8, 0xFFD1EC);
                face = face with { EyeX = 0.36f, EyeY = 0.04f, EyeH = 0.155f, MouthY = -0.42f, MouthW = 0.12f, Mouth = AvatarMouth.Line, CheekX = 0.55f, CheekY = -0.16f };
                top = 1.6f;
                var ears = Twice(Flat(Bar(V(0.52f, 0.50f, 0), V(0.66f, 0.90f, 0), 0.17f, 0.03f), V(0.58f, 0.7f, 0), V(1, 1, 0.55f)));
                var inner = Twice(Bar(V(0.54f, 0.58f, 0.09f), V(0.63f, 0.78f, 0.06f), 0.08f, 0.02f));
                Head(Join(0.14f, cheeks, ears, Ball(0, -0.30f, 0.56f, 0.34f, 0.25f, 0.28f)), [White, 0xFFD6E6, 0xFFB3D1, 0xD98FA8], p =>
                    new(p.Z < 0 ? 1 : (new Vector2(p.X / 0.36f, (p.Y + 0.36f) / 0.22f).Length() - 1) * 0.22f, p.Z > 0 ? inner(p) : 1, (new Vector3((Math.Abs(p.X) - 0.12f) / 0.028f, (p.Y + 0.24f) / 0.035f, p.Z < 0.7f ? 9 : 0).Length() - 1) * 0.028f, 1), V(0.54f, 0.55f, 0), V(0.2f, 1, 0));
                Add(Bar(V(0, 0.62f, 0.34f), V(0, 1.30f, 0.52f), 0.115f, 0.015f), [0xFFD35C, 0xF2A93B], p => new(MathF.Sin(p.Y * 34 + MathF.Atan2(p.X, p.Z - 0.4f)) * 0.03f + 0.012f, 1, 1, 1), 0.7f, grid: 0.025f);
                Add(Join(0.08f, Ball(0.14f, 0.72f, 0.18f, 0.24f, 0.17f, 0.22f), Ball(-0.22f, 0.66f, 0.22f, 0.27f, 0.17f, 0.24f), Ball(-0.48f, 0.42f, 0.36f, 0.16f, 0.24f, 0.17f), Ball(0, 0.62f, -0.25f, 0.34f, 0.30f, 0.30f), Ball(0, 0.25f, -0.62f, 0.36f, 0.46f, 0.26f), Ball(0.10f, -0.25f, -0.68f, 0.34f, 0.42f, 0.24f)), [0xF58BC6, 0xA98BF5, 0x7CC8F7], p => new(MathF.Sin(p.X * 9 + p.Y * 7) * 0.08f, MathF.Sin(p.X * 9 + p.Y * 7 + 2.4f) * 0.08f + 0.03f, 1, 1), grid: 0.045f);
                Tail(Join(0.1f, Bar(V(0.1f, 0.2f, -0.4f), V(0.85f, 0.65f, -0.38f), 0.12f, 0.22f), Bar(V(0.85f, 0.65f, -0.38f), V(1.10f, 0.15f, -0.3f), 0.22f, 0.05f)), [0xF58BC6, 0xA98BF5, 0x7CC8F7], p => new(MathF.Sin(p.X * 9 + p.Y * 7) * 0.08f, MathF.Sin(p.X * 9 + p.Y * 7 + 2.4f) * 0.08f + 0.03f, 1, 1));
                break;
            }
            case "alien":
            {
                (hand, legs, sole) = (0x9BE071, 0x9BE071, 0xD6F7BE);
                face = face with { EyeX = 0.33f, EyeY = -0.02f, EyeW = 0.20f, EyeH = 0.27f, Eyes = AvatarEyes.Slanted, MouthY = -0.42f, MouthW = 0.10f, Mouth = AvatarMouth.Line, CheekX = 0.50f, CheekY = -0.34f };
                top = 1.3f;
                Head(Join(0.35f, Ball(0, 0.16f, -0.02f, 0.92f, 0.72f, 0.74f), Ball(0, -0.34f, 0.08f, 0.52f, 0.42f, 0.56f)), [0x9BE071, 0xC9F5A8], p => new(Min((V(0.52f, 0.60f, 0.42f) - p).Length() - 0.10f, (V(0.70f, 0.42f, 0.42f) - p).Length() - 0.06f), 1, 1, 1), V(0.9f, 0.9f, 0), V(1, 1, 0), 0.35f);
                Add(Twice(Join(0.03f, Bar(V(0.28f, 0.75f, 0), V(0.42f, 1.10f, 0.02f), 0.05f, 0.035f), Ball(0.43f, 1.17f, 0.02f, 0.10f, 0.10f, 0.10f))), [0x9BE071, 0xFFE066], p => new(1.09f - p.Y, 1, 1, 1), 0.4f, On(Bone.Dangle), 0.028f, glow: 0.1f);
                break;
            }
            case "robot":
            {
                (hand, legs, sole, toes) = (0x8E99AB, 0xC9D2DE, 0x6D7788, 0x8E99AB);
                face = face with { EyeX = 0.27f, EyeY = 0.08f, EyeW = 0.105f, EyeH = 0.15f, Eyes = AvatarEyes.Lights, MouthY = -0.24f, MouthW = 0.15f, Mouth = AvatarMouth.Lights, CheekX = 0.47f, CheekY = -0.16f, Ink = 0x62F0FF };
                Form box = Block(V(0, 0, 0), V(1.64f, 1.36f, 1.30f), 0.34f);
                Head(Join(0.03f, box, Twice(Bar(V(0.80f, 0, 0), V(0.95f, 0, 0), 0.20f, 0.17f))), [0xD5DCE6, 0x1A2130, AvatarPart.Tone], p => new(p.Z < 0.3f ? 1 : Block(V(0, -0.02f, 0.6f), V(1.26f, 0.92f, 1), 0.24f)(p), 0.86f - Math.Abs(p.X), 1, 1), V(1.2f, 0, 0), V(1, 0, 0), 0.75f);
                Add(Join(0.02f, Bar(V(0, 0.66f, 0), V(0, 0.95f, 0), 0.04f, 0.035f), Ball(0, 1.02f, 0, 0.115f, 0.115f, 0.115f)), [0x8E99AB, AvatarPart.Tone], p => new(0.93f - p.Y, 1, 1, 1), 0.7f, On(Bone.Dangle), 0.028f, cap: true);
                break;
            }
            case "ghost":
            {
                (hand, feet) = (0xF4F6FF, false);
                face = face with { EyeX = 0.25f, EyeY = 0.06f, EyeW = 0.10f, EyeH = 0.165f, MouthY = -0.22f, MouthW = 0.11f, Mouth = AvatarMouth.Line, CheekX = 0.46f, CheekY = -0.14f };
                Head(Join(0.15f, Ball(0, 0.08f, 0, 0.80f, 0.82f, 0.70f), Ball(0, -0.30f, 0, 0.78f, 0.46f, 0.68f), Bar(V(0, 0.8f, 0), V(0.16f, 1.0f, -0.05f), 0.16f, 0.03f)), [0xF7F8FF, 0xDDE2FA], p => new(p.Y + 0.42f + MathF.Sin(MathF.Atan2(p.X, p.Z) * 6) * 0.06f, 1, 1, 1), V(0.9f, 0.9f, 0), V(1, 1, 0), 0.15f);
                Add(Join(0.16f, Ball(0, 0.10f, 0.10f, 0.44f, 0.22f, 0.40f), Bar(V(0, 0.10f, 0.35f), V(0.04f, 0.04f, 0.68f), 0.25f, 0.13f), Bar(V(0.04f, 0.04f, 0.68f), V(0.22f, 0.10f, 0.84f), 0.13f, 0.04f)), [0xF7F8FF], bones: On(Bone.Hips));
                break;
            }
            case "moon":
            {
                (hand, legs, sole) = (0xF6DE9A, 0xF6DE9A, 0xFFF3CF);
                face = face with { EyeX = 0.29f, EyeY = -0.04f, MouthY = -0.32f, Mouth = AvatarMouth.Line, CheekX = 0.50f, CheekY = -0.24f };
                (float X, float Y, float Z, float R)[] craters = [(0.62f, 0.02f, 0.52f, 0.12f), (-0.66f, -0.30f, 0.44f, 0.09f), (0.30f, -0.60f, 0.52f, 0.10f), (-0.58f, 0.22f, 0.54f, 0.07f)];
                var round = Ball(0, 0, 0, 0.84f, 0.80f, 0.76f);
                Head(Cut(0.05f, round, [.. craters.Select(c => Ball(V(c.X, c.Y, c.Z) * 1.13f, new(c.R)))]), [0xFBE6A6, 0xE9C877], p => new(craters.Min(c => (V(c.X, c.Y, c.Z) * 1.09f - p).Length() - c.R), 1, 1, 1), V(0.9f, 0.9f, 0), V(1, 1, 0));
                var cap = Join(0.12f, Cut(0.02f, Ball(0, 0.06f, -0.02f, 0.88f, 0.86f, 0.80f), Block(V(0, -0.60f, 0), V(3, 2, 3), 0.02f)), Bar(V(0.1f, 0.72f, -0.05f), V(0.62f, 0.98f, -0.05f), 0.38f, 0.17f), Bar(V(0.62f, 0.98f, -0.05f), V(1.02f, 0.62f, 0.02f), 0.17f, 0.08f));
                Add(cap, [AvatarPart.Tone, AvatarPart.ToneLight], p => new(MathF.Sin((p.Y + p.X * 0.5f) * 15) * 0.04f, 1, 1, 1), bones: p => (Bone.Head, Bone.Dangle, Step(0.45f, 0.9f, p.X)), cap: true);
                Add(Join(0.05f, Ball(1.06f, 0.52f, 0.03f, 0.14f, 0.14f, 0.14f)), [White], bones: On(Bone.Dangle), grid: 0.03f, cap: true);
                Add(p => { var r = new Vector2(p.X / 0.86f, p.Z / 0.78f).Length(); return new Vector2((r - 0.98f) * 0.8f, p.Y - 0.40f).Length() - 0.095f; }, [White], cap: true);
                break;
            }
            case "star":
            {
                (hand, legs, sole) = (0xFFCB3D, 0xFFCB3D, 0xFFEBAA);
                face = face with { EyeX = 0.22f, EyeY = 0.02f, MouthY = -0.20f, Mouth = AvatarMouth.Line, MouthW = 0.12f, CheekX = 0.40f, CheekY = -0.14f };
                var points = Enumerable.Range(0, 5).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 5); return Bar(V(0, 0, 0), V(s * 0.92f, c * 0.92f, 0), 0.42f, 0.13f); }).ToArray();
                Head(Flat(Join(0.16f, [Ball(0, 0, 0, 0.58f, 0.58f, 0.56f), .. points]), V(0, 0, 0), V(1, 1, 0.95f)), [0xFFCF45, 0xFFE288], p => new(p.Z < 0 ? 1 : new Vector2(p.X, p.Y).Length() - 0.50f, 1, 1, 1), V(0.6f, 0.2f, 0), V(1, 0.3f, 0), 0.25f, 0.5f);
                break;
            }
            case "rocket":
            {
                (hand, legs, sole, toes) = (0xE5E9F0, 0xE5E9F0, 0xB7C0CE, 0xEF4B4B);
                face = face with { EyeX = 0.24f, EyeY = -0.02f, MouthY = -0.26f, Mouth = AvatarMouth.Line, CheekX = 0.42f, CheekY = -0.18f };
                top = 1.55f;
                Form hull = p => { var t = Math.Clamp((p.Y + 0.62f) / 2.0f, 0, 1); var r = 0.72f * MathF.Pow(Math.Max(0, 1 - MathF.Pow(t, 2.6f)), 0.62f) * (0.88f + 0.12f * MathF.Sin(Math.Min(t * 4, 1.57f))); return Math.Max((new Vector2(p.X, p.Z).Length() - r) * 0.75f, -0.62f - p.Y); };
                Head(Join(0.05f, hull, Ball(0, -0.52f, 0, 0.62f, 0.18f, 0.62f)), [0xF4F6FA, 0xEF4B4B, 0xCBD3DF], p => new(0.78f - p.Y, Math.Abs(p.Y - 0.42f) - 0.035f, 1, 1), V(0.9f, 0.9f, 0), V(1, 1, 0), 0.6f);
                Add(Twice(Slab(Line([new(0.52f, 0.10f), new(1.05f, -0.42f), new(1.05f, -0.78f), new(0.56f, -0.55f)]), 0, 0.16f, 0.07f)), [0xEF4B4B], gloss: 0.6f, grid: 0.035f);
                break;
            }
            case "popcorn":
            {
                (hand, legs, sole) = (0xFFF1C9, 0xFFF1C9, 0xFFD97A);
                face = face with { EyeX = 0.26f, EyeY = -0.02f, MouthY = -0.27f, Mouth = AvatarMouth.Line, CheekX = 0.45f, CheekY = -0.20f };
                static float Across(float y) => 0.56f + (y + 0.72f) * 0.18f;
                Form bucket = p => { var (a, b) = (new Vector2(p.X, p.Z).Length() - Across(p.Y) + 0.05f, Math.Abs(p.Y + 0.14f) - 0.58f + 0.05f); return Math.Min(Math.Max(a, b), 0) + new Vector2(Math.Max(a, 0), Math.Max(b, 0)).Length() - 0.05f; };
                Head(bucket, [0xFBF7F0, 0xE8434A], p => new(p.Y > 0.40f ? 1 : Math.Max(MathF.Cos(MathF.Atan2(p.X, p.Z) * 8) * -0.07f - 0.005f, -Patch(0, -0.12f, 0.60f, 0.34f)(p)), 1, 1, 1), V(0.9f, 0.9f, 0), V(1, 1, 0), 0.3f, grid: 0.03f);
                Add(Join(0.05f, [.. Enumerable.Range(0, 24).Select(i => { var (r, n) = i == 0 ? (0f, 1) : i < 8 ? (0.30f, 7) : (0.58f, 16); var a = i * MathF.Tau / n; return Ball(MathF.Sin(a) * r, 0.72f - r * r * 0.75f + i * 7 % 5 * 0.03f, MathF.Cos(a) * r, 0.19f, 0.165f, 0.19f); })]), [0xFFF4D6, 0xFFDB80], p => new(MathF.Sin(p.X * 13) * MathF.Sin(p.Z * 12 + 1) * MathF.Sin(p.Y * 11) * 0.06f + 0.02f, 1, 1, 1));
                break;
            }
            case "pad":
            {
                (hand, legs, sole) = (0x5B6078, 0x5B6078, 0xAEB4CC);
                face = face with { EyeX = 0.20f, EyeY = 0.10f, EyeW = 0.085f, EyeH = 0.125f, MouthY = -0.12f, MouthW = 0.10f, Mouth = AvatarMouth.Line, CheekX = 0.33f, CheekY = -0.05f, Ink = 0x1C1E2A };
                Head(Join(0.25f, Block(V(0, 0.08f, 0), V(1.75f, 0.92f, 0.70f), 0.32f), Twice(Bar(V(0.72f, 0.0f, 0), V(0.92f, -0.50f, 0.06f), 0.42f, 0.28f)), Ball(0, -0.36f, 0, 0.42f, 0.36f, 0.33f)), [0xE9ECF5, 0xCDD3E6], p => new(-0.42f - p.Y + (Math.Abs(p.X) - 0.6f) * -0.2f, 1, 1, 1), V(1.4f, 1.4f, 0), V(1, 1, 0), 0.45f);
                Add(Join(0.01f, Block(V(-0.68f, 0.10f, 0.40f), V(0.34f, 0.12f, 0.14f), 0.035f), Block(V(-0.68f, 0.10f, 0.40f), V(0.12f, 0.34f, 0.14f), 0.035f)), [0x3A3E52], gloss: 0.4f, grid: 0.025f);
                (float X, float Y, uint C)[] round = [(0.68f, 0.24f, 0xFFC93C), (0.82f, 0.10f, 0xF0504A), (0.68f, -0.04f, 0x3FC46B), (0.54f, 0.10f, 0x4F8DF5)];
                foreach (var (x, y, c) in round) Add(Ball(x, y, 0.42f, 0.075f, 0.075f, 0.06f), [c], gloss: 0.7f, grid: 0.022f);
                break;
            }
            case "crown":
            {
                (hand, legs, sole) = (0xF5BE3B, 0xF5BE3B, 0xFFE59C);
                face = face with { EyeX = 0.27f, EyeY = -0.12f, MouthY = -0.36f, Mouth = AvatarMouth.Line, CheekX = 0.46f, CheekY = -0.29f };
                Form band = p =>
                {
                    var (r, a) = (new Vector2(p.X, p.Z).Length(), MathF.Atan2(p.X, p.Z));
                    var spike = Math.Abs(MathF.IEEERemainder(a, MathF.Tau / 5)) / (MathF.PI / 5);
                    var top = 0.98f - 0.72f * MathF.Pow(spike, 0.8f);
                    var wall = Math.Abs(r - (0.66f + (p.Y + 0.6f) * 0.13f)) - 0.075f;
                    var body = Math.Max(r - (0.66f + (p.Y + 0.6f) * 0.13f), Math.Abs(p.Y + 0.24f) - 0.38f); // Closed, so that nobody looks through it.
                    // Soft edges, for a grid can't follow sharp ones.
                    static float Both(float a, float b) { var h = Math.Max(0.07f - Math.Abs(a - b), 0) / 0.07f; return Math.Max(a, b) + h * h * 0.07f / 4; }
                    return Both(Both(Math.Min(wall, body), -0.62f - p.Y), (p.Y - top) * 0.45f) - 0.012f;
                };
                Head(band, [0xFFCB45, 0xE9A52A], p => new(Math.Abs(p.Y + 0.56f) - 0.07f, 1, 1, 1), V(1.4f, 1.4f, 0), V(1, 1, 0), 0.7f, grid: 0.024f);
                Add(Join(0.01f, [.. Enumerable.Range(0, 5).Select(i => { var (s, c) = MathF.SinCos(i * MathF.Tau / 5); return Ball(s * 0.87f, 1.02f, c * 0.87f, 0.11f, 0.11f, 0.11f); })]), [0xFFF6E0], gloss: 0.9f, grid: 0.03f);
                Add(Ball(0, 0.22f, 0.79f, 0.11f, 0.13f, 0.06f), [0xE8434A], gloss: 1, grid: 0.022f);
                Add(Twice(Ball(0.44f, 0.12f, 0.64f, 0.075f, 0.09f, 0.07f)), [0x4FA8F5], gloss: 1, grid: 0.022f);
                break;
            }
        }
        var common = Common.Value;
        // Pieces of the head were made around its middle.
        var front = parts.First(p => p.Face).Mesh.Points.Concat(parts.Where(p => !p.Face && !p.Cap && !p.Mesh.Points.Any(q => q.One is Bone.Tail or Bone.Hips)).SelectMany(p => p.Mesh.Points)).Where(p => p.At.Z > 0).Select(p => p.At).ToArray();
        float Out(float x, float y, float w, float h) => front.Where(p => Math.Abs(p.X - x) < w && Math.Abs(p.Y - y) < h).Select(p => p.Z).DefaultIfEmpty(0.7f).Max();
        var tip = front.Where(p => Math.Abs(p.X) < 0.09f && p.Y < face.EyeY + 0.04f && p.Y > Math.Min(face.MouthY + 0.04f, face.EyeY - 0.14f)).DefaultIfEmpty(V(0, face.EyeY - 0.1f, 0.75f)).MaxBy(p => p.Z);
        var lip = face.Mouth == AvatarMouth.None ? tip.Y - 0.11f : face.MouthY + 0.055f;
        return new([.. parts], face, ear, top)
        {
            Beak = beak,
            Hoodie = [new(common.Hoodie, [AvatarPart.Tone, AvatarPart.ToneDark, White, AvatarPart.ToneDark]), new(common.Strings, [White]), new(common.Sleeves, [AvatarPart.Tone, AvatarPart.ToneDark])],
            Hands = new(common.Hands, [hand], id == "robot" ? 0.6f : 0), Legs = feet ? new(common.Legs, [legs, toes ?? legs, sole], id == "robot" ? 0.6f : 0) : null,
            Skin = id switch { "penguin" => 0x37466E, "owl" => 0x9A6845, "ghost" => hand, _ => legs }, Fit = FitOf(id),
            EyesAt = V(0, face.EyeY, Out(face.EyeX, face.EyeY, 0.17f, 0.10f)), NoseAt = V(0, tip.Y, tip.Z), LipAt = V(0, lip, Out(0, lip, 0.12f, 0.05f)),
        };
    }
}
