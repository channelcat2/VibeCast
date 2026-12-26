using System.Numerics;
using VibeCast.Core.Physics;

namespace VibeCast.Core;

/// <summary>What something in a machine is made of. The numbers are those in crane.hlsl.</summary>
public static class CranePaint
{
    public const int None = 0, Chrome = 1, Steel = 2, Rubber = 3, White = 4, Red = 5, Pink = 6, Gold = 7, Felt = 8, Acrylic = 9, Black = 10, Blue = 11, Yellow = 12, Mint = 13, Lamp = 14, Orange = 15, Violet = 16;
}

/// <summary>A round piece of a toy: a line with a thickness at each end. The toy stands around the origin, looks to +Z and is about 1 high.</summary>
/// <param name="Firm">Whether it counts when things touch. Small pieces are only seen.</param>
/// <param name="Hard">Eyes and noses: smooth and shiny, with no fur, and not blended into what is beside them.</param>
public readonly record struct Blob(Vector3 A, Vector3 B, float Ra, float Rb, uint Colour, bool Firm = false, bool Hard = false)
{
    /// <summary>The piece of the toy it belongs to: 0 is the body, others hang on it, see <see cref="ToyModel.Seams"/>.</summary>
    public int Bone { get; init; }
}

/// <summary>Where a piece of a toy is sewn on.</summary>
/// <param name="To">The piece it hangs on.</param>
/// <param name="Hertz">How quickly it swings: ears are limp, necks are not.</param>
public readonly record struct ToySeam(int To, Vector3 At, float Hertz);

/// <summary>A soft toy, for the machines and for the shelf of what one has won. All of them are invented here.</summary>
public sealed record ToyModel(string Id, string Name, CraneRarity Rarity, IReadOnlyList<Blob> Blobs)
{
    /// <summary>For each piece but the body, from 1 on.</summary>
    public IReadOnlyList<ToySeam> Seams { get; init; } = [];
    public int Bones => Seams.Count + 1;

    /// <summary>The shape of one of its pieces for the world of things. The stuffing gives way a good bit, and small pieces are as limp as cloth.</summary>
    public IEnumerable<Part> Parts(float high, int bone) => Blobs.Where(b => b.Firm && b.Bone == bone).Select(b => Part.Rod(b.A * high, b.B * high, (b.Ra + b.Rb) / 2 * high).Of(0.62f, 0, 7, 0.004f * high / 0.17f, (bone == 0 ? 105 : 125) * 0.17f / high));

    private static Blob Ball(float x, float y, float z, float r, uint c, bool firm = false) => new(new(x, y, z), new(x, y, z), r, r, c, firm);
    private static Blob Line(float x, float y, float z, float x2, float y2, float z2, float r, float r2, uint c, bool firm = false) => new(new(x, y, z), new(x2, y2, z2), r, r2, c, firm);
    private static Blob Bead(float x, float y, float z, float r, uint c = 0x15100E) => new(new(x, y, z), new(x, y, z), r, r, c, Hard: true);
    /// <summary>The same on the other side too.</summary>
    private static Blob[] Two(params Blob[] of) => [.. of.SelectMany(b => new[] { b, b with { A = b.A * new Vector3(-1, 1, 1), B = b.B * new Vector3(-1, 1, 1) } })];

    /// <summary>These belong to another piece than the body.</summary>
    private static Blob[] On(int bone, params Blob[] of) => [.. of.Select(b => b with { Bone = bone })];
    /// <summary>Those of <see cref="Two"/>: the right ones belong to one piece, the left ones to the next.</summary>
    private static Blob[] Each(int bone, params Blob[] of) => [.. On(bone, of), .. On(bone + 1, [.. of.Select(b => b with { A = b.A * new Vector3(-1, 1, 1), B = b.B * new Vector3(-1, 1, 1) })])];
    private static ToySeam[] Pair(float x, float y, float z, float hertz, int to = 0) => [new(to, new(x, y, z), hertz), new(to, new(-x, y, z), hertz)];
    /// <summary>The seams of one that sits: 1 is its head, 2 and 3 its arms, 4 and 5 its legs.</summary>
    private static ToySeam[] Sewn(params ToySeam[] more) => [new(0, new(0, -0.03f, 0), 4.6f), .. Pair(0.175f, -0.07f, 0.02f, 3.4f), .. Pair(0.13f, -0.35f, 0.03f, 4.2f), .. more];

    private static Blob[] Sits(uint fur, uint belly, uint paw) =>
    [
        Ball(0, -0.20f, 0, 0.235f, fur, true), Ball(0, -0.20f, 0.075f, 0.185f, belly),
        .. Each(4, [Line(0.16f, -0.36f, 0.06f, 0.21f, -0.38f, 0.23f, 0.085f, 0.095f, fur, true), Ball(0.212f, -0.38f, 0.275f, 0.062f, paw)]), .. Each(2, [Line(0.19f, -0.08f, 0.03f, 0.30f, -0.21f, 0.14f, 0.065f, 0.072f, fur, true)]),
    ];
    private static Blob[] Spikes(params (float Y, float Z)[] at) => [.. at.Select(p => Line(0, p.Y, p.Z, 0, p.Y + 0.06f, p.Z - 0.07f, 0.058f, 0.018f, 0xF28C28))];
    private static Blob[] Face(uint nose, float up = 0.15f, float ahead = 0.262f, float apart = 0.115f) =>
        [.. Two(Bead(apart, up + 0.045f, ahead - 0.012f, 0.036f), Bead(apart + 0.012f, up + 0.060f, ahead + 0.020f, 0.011f, 0xFFFFFF)), Bead(0, up - 0.015f, ahead + 0.075f, 0.026f, nose)];

    public static readonly ToyModel[] All =
    [
        new("bear", "Honey the bear", CraneRarity.Common, [.. Sits(0xB87333, 0xE8C79A, 0xE8C79A), .. On(1, [Ball(0, 0.18f, 0, 0.275f, 0xB87333, true), Ball(0, 0.12f, 0.215f, 0.110f, 0xE8C79A),
            .. Two(Ball(0.205f, 0.40f, 0, 0.088f, 0xB87333), Ball(0.205f, 0.40f, 0.050f, 0.056f, 0xE8C79A)), .. Face(0x2A1712)])]) { Seams = Sewn() },
        new("cat", "Mochi the cat", CraneRarity.Common, [.. Sits(0xF1EDE6, 0xFFFFFF, 0xF4A7B0), .. On(6, [Line(-0.10f, -0.32f, -0.20f, -0.36f, -0.12f, -0.22f, 0.045f, 0.040f, 0xE79A4B, true)]), .. On(1, [Ball(0, 0.18f, 0, 0.280f, 0xF1EDE6, true), Ball(-0.13f, 0.32f, 0.06f, 0.140f, 0xE79A4B),
            .. Two(Line(0.165f, 0.36f, 0, 0.215f, 0.50f, 0, 0.082f, 0.024f, 0xF1EDE6), Line(0.165f, 0.37f, 0.040f, 0.205f, 0.46f, 0.030f, 0.050f, 0.016f, 0xF4A7B0), Ball(0.19f, 0.105f, 0.225f, 0.034f, 0xF7B9BE)),
            .. Face(0xE0707C, ahead: 0.255f)])]) { Seams = Sewn(new ToySeam(0, new(-0.10f, -0.32f, -0.20f), 3.4f)) },
        new("bunny", "Clover the bunny", CraneRarity.Common, [.. Sits(0xF6C6D3, 0xFFF3F5, 0xFFF3F5), Ball(0, -0.28f, -0.24f, 0.080f, 0xFFFFFF), .. Each(6, [Line(0.095f, 0.36f, -0.01f, 0.135f, 0.68f, -0.05f, 0.070f, 0.056f, 0xF6C6D3, true), Line(0.095f, 0.38f, 0.045f, 0.133f, 0.64f, 0.004f, 0.036f, 0.030f, 0xEE8FA8)]), .. On(1, [Ball(0, 0.15f, 0, 0.260f, 0xF6C6D3, true), Ball(0, 0.085f, 0.205f, 0.090f, 0xFFF3F5),
            .. Face(0xE0607A, 0.125f, 0.250f)])]) { Seams = Sewn(Pair(0.095f, 0.37f, -0.01f, 2.4f, 1)) },
        new("penguin", "Pip the penguin", CraneRarity.Common, [Line(0, -0.18f, 0, 0, -0.02f, 0, 0.275f, 0.262f, 0x2B3B5C, true), Line(0, -0.18f, 0.075f, 0, 0.00f, 0.071f, 0.230f, 0.202f, 0xF6F4EE), .. Each(2, [Line(0.25f, 0.05f, 0, 0.36f, -0.20f, 0.03f, 0.055f, 0.042f, 0x2B3B5C, true)]), .. Each(4, [Line(0.11f, -0.44f, 0.05f, 0.13f, -0.45f, 0.19f, 0.060f, 0.070f, 0xF49B2A, true)]),
            .. On(1, [Line(0, 0.02f, 0, 0, 0.17f, 0, 0.260f, 0.245f, 0x2B3B5C, true), Line(0, 0.02f, 0.071f, 0, 0.08f, 0.070f, 0.198f, 0.190f, 0xF6F4EE), .. Two(Ball(0.085f, 0.18f, 0.135f, 0.115f, 0xF6F4EE)), Line(0, 0.125f, 0.225f, 0, 0.115f, 0.305f, 0.052f, 0.024f, 0xF49B2A), .. Two(Bead(0.095f, 0.21f, 0.234f, 0.032f), Bead(0.103f, 0.222f, 0.262f, 0.010f, 0xFFFFFF))])]) { Seams = [new(0, new(0, 0, 0), 5), .. Pair(0.24f, 0.05f, 0, 3), .. Pair(0.11f, -0.42f, 0.04f, 4.5f)] },
        new("frog", "Lily the frog", CraneRarity.Common, [.. Sits(0x6DB846, 0xDDEFA5, 0x4F9A30), .. On(1, [Line(-0.08f, 0.13f, 0, 0.08f, 0.13f, 0, 0.225f, 0.225f, 0x6DB846, true), .. Two(Ball(0.155f, 0.35f, 0.04f, 0.098f, 0x6DB846), Bead(0.160f, 0.365f, 0.120f, 0.046f), Bead(0.172f, 0.385f, 0.158f, 0.014f, 0xFFFFFF), Ball(0.205f, 0.075f, 0.170f, 0.040f, 0xF29BA0)), Line(-0.10f, 0.055f, 0.222f, 0.10f, 0.055f, 0.222f, 0.011f, 0.011f, 0x2F5A1E)])]) { Seams = Sewn() },
        new("chick", "Sunny the chick", CraneRarity.Common, [Ball(0, -0.05f, 0, 0.350f, 0xFFD34E, true), .. Each(2, [Line(0.30f, 0.02f, 0, 0.42f, -0.10f, -0.05f, 0.075f, 0.045f, 0xF6BC2C, true)]), .. Two(Line(0.12f, -0.40f, 0.06f, 0.13f, -0.41f, 0.17f, 0.045f, 0.055f, 0xF28C28)),
            .. On(1, [Ball(0, 0.17f, 0.03f, 0.240f, 0xFFD34E, true), .. Two(Bead(0.100f, 0.215f, 0.248f, 0.032f), Bead(0.110f, 0.230f, 0.274f, 0.010f, 0xFFFFFF)), Line(0, 0.145f, 0.260f, 0, 0.130f, 0.335f, 0.045f, 0.012f, 0xF28C28), Line(0, 0.40f, 0.02f, 0.03f, 0.50f, 0.00f, 0.030f, 0.012f, 0xF6BC2C)])]) { Seams = [new(0, new(0, 0.05f, 0.01f), 5), .. Pair(0.29f, 0.03f, 0, 3)] },
        new("octopus", "Taffy the octopus", CraneRarity.Uncommon, [Ball(0, 0.13f, 0, 0.325f, 0xE86A8A, true), .. Enumerable.Range(0, 8).Select(i => (S: MathF.Sin(i * MathF.PI / 4 + 0.39f), C: MathF.Cos(i * MathF.PI / 4 + 0.39f))).SelectMany((a, i) => On(i + 1, [Line(a.S * 0.19f, -0.13f, a.C * 0.19f, a.S * 0.37f, -0.33f, a.C * 0.37f, 0.088f, 0.062f, 0xE86A8A, true)])),
            .. Two(Bead(0.115f, 0.115f, 0.300f, 0.040f), Bead(0.128f, 0.134f, 0.332f, 0.013f, 0xFFFFFF), Ball(0.200f, 0.035f, 0.255f, 0.038f, 0xF9B4C2)), Line(-0.035f, 0.030f, 0.316f, 0.035f, 0.030f, 0.316f, 0.010f, 0.010f, 0x7A2438)]) { Seams = [.. Enumerable.Range(0, 8).Select(i => new ToySeam(0, new(MathF.Sin(i * MathF.PI / 4 + 0.39f) * 0.19f, -0.12f, MathF.Cos(i * MathF.PI / 4 + 0.39f) * 0.19f), 3.4f))] },
        new("dino", "Rex the dinosaur", CraneRarity.Uncommon, [Line(0, -0.24f, 0, 0, -0.10f, 0, 0.245f, 0.200f, 0x37A68C, true), Line(0, -0.23f, 0.080f, 0, -0.10f, 0.075f, 0.185f, 0.150f, 0xF5E6A8), .. Two(Line(0.17f, -0.07f, 0.10f, 0.22f, -0.12f, 0.20f, 0.045f, 0.045f, 0x37A68C)), .. Spikes((-0.04f, -0.25f), (-0.20f, -0.32f)),
            .. On(1, [Ball(0, 0.20f, 0.02f, 0.235f, 0x37A68C, true), Line(-0.03f, 0.13f, 0.17f, 0.03f, 0.13f, 0.17f, 0.135f, 0.135f, 0x37A68C, true), .. Two(Bead(0.125f, 0.255f, 0.210f, 0.036f), Bead(0.137f, 0.273f, 0.238f, 0.012f, 0xFFFFFF)), .. Spikes((0.43f, -0.02f), (0.35f, -0.17f), (0.15f, -0.25f))]),
            .. On(2, [Line(0, -0.32f, -0.18f, 0, -0.34f, -0.46f, 0.140f, 0.045f, 0x37A68C, true)]), .. Each(3, [Line(0.15f, -0.38f, 0.06f, 0.17f, -0.41f, 0.20f, 0.085f, 0.085f, 0x37A68C, true)])]) { Seams = [new(0, new(0, 0, 0.01f), 4.6f), new(0, new(0, -0.32f, -0.16f), 3.6f), .. Pair(0.14f, -0.37f, 0.04f, 4.2f)] },
        new("shiba", "Kenta the shiba", CraneRarity.Uncommon, [.. Sits(0xDE8F45, 0xFBF1E2, 0xFBF1E2), Line(0.02f, -0.10f, -0.22f, 0.11f, 0.03f, -0.25f, 0.080f, 0.070f, 0xFBF1E2), Line(-0.19f, -0.03f, 0.075f, 0.19f, -0.03f, 0.075f, 0.045f, 0.045f, 0xC9302C), .. On(1, [Ball(0, 0.17f, 0, 0.270f, 0xDE8F45, true), Line(0, 0.085f, 0.15f, 0, 0.080f, 0.255f, 0.130f, 0.090f, 0xFBF1E2), .. Two(Ball(0.13f, 0.09f, 0.135f, 0.135f, 0xFBF1E2), Line(0.155f, 0.36f, 0, 0.190f, 0.48f, 0.01f, 0.076f, 0.028f, 0xDE8F45), Line(0.155f, 0.37f, 0.035f, 0.184f, 0.455f, 0.030f, 0.046f, 0.016f, 0xFBF1E2)),
            .. Two(Bead(0.115f, 0.205f, 0.240f, 0.033f), Bead(0.126f, 0.220f, 0.268f, 0.011f, 0xFFFFFF)), Bead(0, 0.115f, 0.345f, 0.030f)])]) { Seams = Sewn() },
        new("axolotl", "Lumi the axolotl", CraneRarity.Rare, [.. Sits(0xF9B9CC, 0xFFE4EB, 0xF07F9E), .. On(6, [Line(0, -0.30f, -0.18f, 0, -0.28f, -0.44f, 0.095f, 0.035f, 0xF9B9CC, true)]), .. On(1, [Line(-0.06f, 0.15f, 0, 0.06f, 0.15f, 0, 0.240f, 0.240f, 0xF9B9CC, true), .. Two(Line(0.27f, 0.28f, -0.03f, 0.44f, 0.41f, -0.07f, 0.046f, 0.026f, 0xE8557F), Line(0.29f, 0.18f, -0.03f, 0.50f, 0.20f, -0.07f, 0.046f, 0.026f, 0xE8557F), Line(0.27f, 0.08f, -0.03f, 0.43f, 0.00f, -0.07f, 0.046f, 0.026f, 0xE8557F), Bead(0.170f, 0.175f, 0.215f, 0.034f), Bead(0.180f, 0.190f, 0.243f, 0.011f, 0xFFFFFF), Ball(0.215f, 0.095f, 0.165f, 0.040f, 0xF58CA8)),
            Line(-0.055f, 0.095f, 0.240f, 0.055f, 0.095f, 0.240f, 0.010f, 0.010f, 0x9C3A56)])]) { Seams = Sewn(new ToySeam(0, new(0, -0.30f, -0.17f), 3.6f)) },
        new("ghost", "Boo the ghost", CraneRarity.Rare, [Line(0, -0.12f, 0, 0, 0.02f, 0, 0.300f, 0.288f, 0xE9E6FA, true), .. Enumerable.Range(0, 7).Select(i => (S: MathF.Sin(i * MathF.Tau / 7), C: MathF.Cos(i * MathF.Tau / 7))).Select(a => Ball(a.S * 0.225f, -0.34f, a.C * 0.225f, 0.095f, 0xE9E6FA, true)),
            .. On(1, [Line(0, 0.04f, 0, 0, 0.18f, 0, 0.286f, 0.275f, 0xE9E6FA, true), .. Two(Line(0.100f, 0.15f, 0.262f, 0.100f, 0.20f, 0.255f, 0.034f, 0.034f, 0x2B2440) with { Hard = true }, Ball(0.185f, 0.075f, 0.230f, 0.036f, 0xF6B6D2)), Bead(0, 0.065f, 0.288f, 0.034f, 0x2B2440)]), .. Each(2, [Line(0.28f, 0.02f, 0.05f, 0.40f, 0.08f, 0.12f, 0.070f, 0.050f, 0xE9E6FA, true)])]) { Seams = [new(0, new(0, 0.02f, 0), 4.2f), .. Pair(0.27f, 0.02f, 0.05f, 3)] },
        new("whale", "Nimbus the whale", CraneRarity.Epic, [Line(0, 0, 0.10f, 0, -0.02f, -0.10f, 0.330f, 0.290f, 0x4E7FD0, true), Line(0, -0.09f, 0.115f, 0, -0.09f, -0.08f, 0.275f, 0.230f, 0xEAF1FB), .. Two(Bead(0.200f, 0.045f, 0.365f, 0.034f), Bead(0.212f, 0.062f, 0.392f, 0.011f, 0xFFFFFF)),
            .. On(1, [Line(0, 0, -0.28f, 0, 0.12f, -0.48f, 0.160f, 0.080f, 0x4E7FD0, true), .. Two(Line(0.04f, 0.15f, -0.50f, 0.22f, 0.25f, -0.56f, 0.075f, 0.045f, 0x4E7FD0, true))]), .. Each(2, [Line(0.29f, -0.12f, 0.08f, 0.45f, -0.20f, 0.00f, 0.070f, 0.045f, 0x4E7FD0, true)]),
            Line(0, 0.31f, 0.08f, 0, 0.42f, 0.08f, 0.022f, 0.030f, 0xBFE3FF), .. Two(Line(0, 0.42f, 0.08f, 0.09f, 0.45f, 0.08f, 0.032f, 0.026f, 0xBFE3FF))]) { Seams = [new(0, new(0, 0, -0.27f), 3.8f), .. Pair(0.29f, -0.12f, 0.08f, 3)] },
        new("dragon", "Ember the dragon", CraneRarity.Legendary, [.. Sits(0x7A3FC4, 0xF7C948, 0xF7C948), .. Each(6, [Line(0.13f, -0.06f, -0.20f, 0.46f, 0.16f, -0.31f, 0.060f, 0.030f, 0x9A62DE, true), Line(0.13f, -0.10f, -0.20f, 0.45f, -0.03f, -0.30f, 0.050f, 0.024f, 0xF7C948)]), .. On(8, [Line(0, -0.32f, -0.20f, 0.16f, -0.36f, -0.44f, 0.085f, 0.030f, 0x7A3FC4, true)]), .. new[] { (-0.02f, -0.23f), (-0.18f, -0.25f) }.Select(p => Line(0, p.Item1, p.Item2, 0, p.Item1 + 0.05f, p.Item2 - 0.05f, 0.046f, 0.014f, 0xF7C948)),
            .. On(1, [Ball(0, 0.17f, 0, 0.255f, 0x7A3FC4, true), Line(-0.04f, 0.105f, 0.19f, 0.04f, 0.105f, 0.19f, 0.110f, 0.110f, 0x9A62DE), .. Two(Line(0.120f, 0.37f, -0.02f, 0.195f, 0.56f, -0.09f, 0.050f, 0.018f, 0xF7C948), Line(0.20f, 0.30f, -0.03f, 0.33f, 0.33f, -0.06f, 0.060f, 0.022f, 0x7A3FC4), Bead(0.120f, 0.215f, 0.215f, 0.037f), Bead(0.132f, 0.233f, 0.245f, 0.012f, 0xFFFFFF), Bead(0.045f, 0.140f, 0.292f, 0.012f, 0x32105C)), .. new[] { (0.42f, 0.03f), (0.36f, -0.14f), (0.20f, -0.24f) }.Select(p => Line(0, p.Item1, p.Item2, 0, p.Item1 + 0.05f, p.Item2 - 0.05f, 0.046f, 0.014f, 0xF7C948))])]) { Seams = Sewn([.. Pair(0.13f, -0.07f, -0.20f, 3, 0), new(0, new(0, -0.32f, -0.19f), 3.4f)]) },
    ];

    public static ToyModel Of(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];
}
