using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>
/// One piece of a character, for whoever draws it with a light of their own. It stays the same object for as long as VibeCast runs, so that it has to
/// be brought to the graphics card only once. Since version 17.
/// </summary>
public sealed class AvatarPiece
{
    internal AvatarPiece(AvatarPart part) => Part = part;
    internal AvatarPart Part { get; }
    /// <summary>
    /// Its corners, <see cref="Stride"/> bytes each: where it is and its normal, three floats each; four bytes with two bones, how much of the second
    /// one, and how much light from everywhere gets there, up to 255; and four floats that are less than 0 inside of each of four coats of paint.
    /// </summary>
    public ReadOnlySpan<byte> Points => MemoryMarshal.AsBytes(Part.Mesh.Points.AsSpan());
    public const int Stride = AvatarPoint.Size;
    /// <summary>Triangles, whose front is where their corners go around against the clock.</summary>
    public ReadOnlySpan<int> Order => Part.Mesh.Order;
    /// <summary>From 0, which is plush, to 1, which is polished.</summary>
    public float Gloss => Part.Gloss;
    /// <summary>The face is drawn on it.</summary>
    public bool Face => Part.Face;

    /// <summary>The colour underneath and those of the four coats over it, in linear light, for somebody with this colour.</summary>
    public Vector3 Coat(int which, Vector3 tone) => Part.Coats[Math.Min(which, Part.Coats.Length - 1)] switch
    {
        AvatarPart.Tone => tone, AvatarPart.ToneDark => tone * 0.42f, AvatarPart.ToneLight => Vector3.Lerp(tone, Vector3.One, 0.55f), var c => AvatarPainter.Linear(c),
    };
}

/// <summary>A character as it is at one moment: its bones, its face, and which pieces there are. Since version 17.</summary>
public sealed class AvatarFigure
{
    /// <summary>How many bones there are.</summary>
    public const int BoneCount = Bone.Count;
    /// <summary>How far below its middle the soles of its feet are while it stands, and how high its head goes over it without ears. In its own units.</summary>
    public const float Soles = 0.59f, Crown = 2.45f;

    /// <summary>For each bone the three rows by which a point is multiplied, as avatar.hlsl has them.</summary>
    public Vector4[] Bones { get; } = new Vector4[Bone.Count * 3];
    /// <summary>What drawFace of avatar.hlsl is given: eyes, gaze, brows, mouth, faceEyes, faceMouth, inkEyes and irisMouth.</summary>
    public Vector4[] Face { get; } = new Vector4[8];
    /// <summary>The colour of its clothes in linear light.</summary>
    public Vector3 Tone { get; private set; }
    /// <summary>What is there now, and how much of its own light each piece has.</summary>
    public IReadOnlyList<(AvatarPiece Piece, float Glow)> Pieces => _pieces;
    private readonly List<(AvatarPiece, float)> _pieces = [];
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AvatarPart, AvatarPiece> Known = [];

    /// <summary>The source of how a character is painted, avatar.hlsl, for whoever has its face in a shader of their own.</summary>
    public static string Source
    {
        get
        {
            using var s = typeof(AvatarFigure).Assembly.GetManifestResourceStream("avatar.hlsl")!;
            using var r = new System.IO.StreamReader(s);
            return r.ReadToEnd();
        }
    }

    /// <summary>Goes on to this moment, in seconds of any clock, and takes how it looks then. False while it is still being made, which <see cref="AvatarPainter.Warm"/> does.</summary>
    /// <param name="chair">With its own chair, while it sits.</param>
    public bool Take(Avatar who, double now, bool chair = false)
    {
        if (!AvatarPainter.Made(who)) return false;
        lock (who)
        {
            who.Step(now);
            var body = AvatarCast.Of(who.Id);
            for (var i = 0; i < Bone.Count; i++)
            {
                var m = who.Bones[i];
                (Bones[i * 3], Bones[i * 3 + 1], Bones[i * 3 + 2]) = (new(m.M11, m.M21, m.M31, m.M41), new(m.M12, m.M22, m.M32, m.M42), new(m.M13, m.M23, m.M33, m.M43));
            }
            var f = body.Face;
            (Face[0], Face[1], Face[2], Face[3]) = (who.Face.Eyes, who.Face.Gaze, who.Face.Brows, who.Face.Mouth);
            (Face[4], Face[5]) = (new(f.EyeX, f.EyeY, f.EyeW, f.EyeH), new(f.MouthY, f.MouthW, f.CheekX, f.CheekY));
            (Face[6], Face[7]) = (new(AvatarPainter.Linear(f.Ink), (int)f.Eyes), new(AvatarPainter.Linear(f.Iris), (int)f.Mouth));
            var tone = Faces.Tone(who.Colour);
            Tone = AvatarPainter.Linear((uint)(tone.R << 16 | tone.G << 8 | tone.B));
            _pieces.Clear();
            void Add(AvatarPart p, float glow = 0) => _pieces.Add((Known.GetValue(p, static q => new(q)), Math.Max(p.Glow, glow)));
            foreach (var p in body.Parts) Add(p);
            var props = AvatarCast.Props.Value;
            if (chair && who.Seated) Add(props[0]);
            if (who.HasCup) { Add(props[1]); Add(props[2]); }
            if (who.HasMorsel) Add(props[3]);
            if (who.Snores) for (var i = 4; i < 7; i++) Add(props[i]);
            if (who.HasGun) foreach (var p in AvatarCast.Gun.Value) Add(p);
            else if (who.Thing is { } thing) { foreach (var p in AvatarThings.Of(thing) ?? []) Add(p); }
            else if (who.HasPad)
            {
                var pad = (who.Pad ?? AvatarPad.Plain).Parts;
                for (var i = 0; i < pad.Length; i++) Add(pad[i], i > 0 ? who.Held(i - 1) : 0);
            }
        }
        return true;
    }
}
