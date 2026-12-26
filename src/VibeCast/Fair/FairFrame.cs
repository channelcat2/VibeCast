using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Where a card or another thing is, how it is turned and how large it is.</summary>
internal readonly record struct Pose3(Vector3 At, Quaternion Turn, float Size = 1)
{
    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Size) * Matrix4x4.CreateFromQuaternion(Turn) * Matrix4x4.CreateTranslation(At);
    public static Pose3 Of(Vector3 at, float yaw = 0, float pitch = 0, float roll = 0, float size = 1) => new(at, Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll), size);
}

/// <summary>Goes to where it is wanted, as something with weight does, and a little past it when asked to.</summary>
internal struct Follow3(Pose3 from)
{
    public Pose3 Now = from;
    private Vector3 _speed, _spin;
    private float _grow;

    /// <param name="quick">How many times a second it swings.</param>
    /// <param name="calm">1 comes to rest without going past, less swings.</param>
    public void Go(in Pose3 to, float dt, float quick = 2.2f, float calm = 0.82f)
    {
        var w = quick * MathF.Tau;
        for (var left = Math.Min(dt, 0.1f); left > 0; left -= 0.004f)
        {
            var h = Math.Min(left, 0.004f);
            _speed += ((to.At - Now.At) * w * w - _speed * 2 * calm * w) * h;
            _grow += ((to.Size - Now.Size) * w * w - _grow * 2 * calm * w) * h;
            var d = to.Turn * Quaternion.Conjugate(Now.Turn);
            if (d.W < 0) d = -d;
            var s = MathF.Sqrt(Math.Max(0, 1 - d.W * d.W));
            var by = s < 1e-4f ? Vector3.Zero : new Vector3(d.X, d.Y, d.Z) / s * 2 * MathF.Acos(Math.Clamp(d.W, -1, 1));
            _spin += (by * w * w - _spin * 2 * calm * w) * h;
            var a = _spin.Length() * h;
            Now = new(Now.At + _speed * h, a < 1e-6f ? Now.Turn : Quaternion.Normalize(Quaternion.CreateFromAxisAngle(_spin / _spin.Length(), a) * Now.Turn), Now.Size + _grow * h);
        }
    }

    public void Push(Vector3 speed, Vector3 spin = default) { _speed += speed; _spin += spin; }
    public readonly Vector3 Speed => _speed;
}

/// <summary>All that is in one picture of the fair. A <see cref="FairScene"/> fills it anew each time.</summary>
internal sealed class FairFrame
{
    public readonly List<(FairThing Thing, bool Casts)>[] Things = [.. Enum.GetValues<FairShape>().Select(_ => new List<(FairThing, bool)>())];
    public readonly List<FairThing> Sparks = [];
    public Vector3 Eye = new(0, 0, 6), At;
    public float Field = 0.62f, Roll, Time;
    public Vector3 Key = new(-2.5f, 6, 6), KeyTint = new(1, 0.94f, 0.86f);
    public float KeyStrength = 3.4f;
    public Vector4 LampA = new(-5, 2, 3, 3), TintA = new(0.9f, 0.25f, 0.55f, 1.6f), LampB = new(5, 2, 3, 3), TintB = new(0.2f, 0.5f, 1, 1.6f);
    public Vector3 Low = new(0.012f, 0.010f, 0.030f), High = new(0.060f, 0.030f, 0.110f);
    public int Lights = 26;
    /// <summary>How high the floor is, once there was one.</summary>
    public float Floor = -100;
    public float Bright = 1, Soft = 0.10f, Flash, Dark = 0.42f;
    /// <summary>How far around <see cref="At"/> things throw shadows.</summary>
    public float Reach = 4.2f;
    /// <summary>Gives the slot of a picture and how much of it is there. The painter's thread sets it.</summary>
    public Func<FairPicture, (int Slot, float Seen)> Slot = _ => (-1, 0);

    public void Clear() { foreach (var t in Things) t.Clear(); Sparks.Clear(); (Flash, Roll) = (0, 0); }

    public Matrix4x4 View => Matrix4x4.CreateLookAt(Eye, At, Vector3.Transform(Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.Normalize(At - Eye), Roll)));
    public Matrix4x4 Look(float aspect) => View * Matrix4x4.CreatePerspectiveFieldOfView(Field, aspect, 0.1f, 60);

    /// <summary>The line from the eye through a point of the picture, which goes from -1 to 1.</summary>
    public (Vector3 From, Vector3 Way) Line(Vector2 p, float aspect)
    {
        Matrix4x4.Invert(View, out var back);
        var t = MathF.Tan(Field / 2);
        return (Eye, Vector3.Normalize(Vector3.TransformNormal(new(p.X * t * aspect, p.Y * t, -1), back)));
    }

    public FairValues Values(int w, int h)
    {
        var way = Vector3.Normalize(At - Key);
        var lit = Matrix4x4.CreateLookAt(At - way * 14, At, Math.Abs(way.Y) > 0.98f ? Vector3.UnitZ : Vector3.UnitY) * Matrix4x4.CreateOrthographic(Reach * 2, Reach * 2, 0.1f, 28);
        return new()
        {
            See = Look(w / (float)h), Lit = lit, Eye = new(Eye, Time), Screen = new(w, h, 1f / w, 1f / h), Key = new(Key, KeyStrength), KeyTint = new(KeyTint, 0),
            LampA = LampA, TintA = TintA, LampB = LampB, TintB = TintB, Low = new(Low, 0), High = new(High, Lights), Show = new(Bright, Soft, Flash, Dark),
        };
    }

    public void Add(FairShape shape, in Matrix4x4 place, Vector3 half, Vector3 tint, FairStuff stuff, float round = 0.02f, float glow = 0, bool casts = true, FairPicture? picture = null, Rarity rare = 0, Vector4 extra = default)
    {
        var (slot, seen) = picture is null ? (-1, 0f) : Slot(picture);
        var t = new FairThing { Tint = new(tint, glow), Size = new(half, Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z)))), More = new((int)stuff, slot, (int)rare, seen), Extra = extra };
        t.Put(place);
        Things[(int)shape].Add((t, casts));
    }
    public void Box(Vector3 at, Vector3 half, Vector3 tint, FairStuff stuff = FairStuff.Paint, float round = 0.02f, bool casts = true, Vector4 extra = default)
    {
        if (stuff == FairStuff.Floor) Floor = at.Y + half.Y;
        Add(FairShape.Box, Matrix4x4.CreateTranslation(at), half, tint, stuff, round, casts: casts, extra: extra);
    }

    public static readonly Vector3 CardHalf = new(0.5f, 0.75f, 0.011f);
    /// <param name="shine">How much its foil glitters.</param>
    public void Card(Prize prize, in Pose3 at, float bend = 0, float shine = 1, float dim = 0) =>
        Add(FairShape.Card, at.Matrix, CardHalf, prize.Colour, FairStuff.Card, picture: prize.Picture, rare: prize.Rarity, extra: new(bend, 0, shine, dim));

    /// <param name="kind">0 a soft light, 1 a star, 2 a ring, 3 rays, 4 light that rises, 5 what one aims with.</param>
    public void Spark(Vector3 at, Vector2 half, Vector3 tint, float strength, int kind = 0, float turn = 0, float seed = 0)
    {
        if (strength <= 0.001f) return;
        var t = new FairThing { Tint = new(tint, strength), Size = new(half, Floor, 0), Extra = new(kind, turn, 0, seed) };
        t.Put(Matrix4x4.CreateTranslation(at));
        Sparks.Add(t);
    }

    public static Vector3 Rgb(uint rgb) { static float L(uint v) => MathF.Pow((v & 255) / 255f, 2.2f); return new(L(rgb >> 16), L(rgb >> 8), L(rgb)); }
    public static readonly Vector3[] Rare = [new(0.62f, 0.68f, 0.80f), new(0.20f, 0.90f, 0.42f), new(0.16f, 0.48f, 1.0f), new(0.68f, 0.22f, 1.0f), new(1.0f, 0.62f, 0.14f)];
}
