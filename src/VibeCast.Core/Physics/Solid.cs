using System.Numerics;

namespace VibeCast.Core.Physics;

public enum PartKind { Rod, Block, Field }

/// <summary>One simple shape of a <see cref="Solid"/>. All numbers are metres, kilograms and seconds.</summary>
public sealed class Part
{
    public PartKind Kind { get; private init; }
    /// <summary>A rod goes from one end to the other, in the space of its solid. A ball has both at the same place.</summary>
    public Vector3 A { get; internal set; }
    public Vector3 B { get; internal set; }
    /// <summary>How thick a rod is around its line, or how far a block is rounded outwards.</summary>
    public float Radius { get; private init; }
    /// <summary>Half the size of a block, and how it lies in its solid.</summary>
    public Vector3 Half { get; private init; }
    public Quaternion Turn { get; private init; } = Quaternion.Identity;
    /// <summary>For ground of any shape that never moves: which way is out, and how far a place is away from it. Only balls and the ends of rods meet it.</summary>
    public Func<Vector3, Vector4>? Surface { get; private init; }

    public float Friction { get; init; } = 0.5f;
    public float Bounce { get; init; }
    /// <summary>0 for something hard. Otherwise it gives way like a spring that swings so often in a second: the smaller, the softer.</summary>
    public float Soft { get; init; }
    /// <summary>How much it resists rolling, in metres: the length of the lever that the ground gets. Fabric and seams have some millimetres.</summary>
    public float Roll { get; init; }
    public float Density { get; init; } = 200;
    /// <summary>What it is painted with, for whoever draws it. The world doesn't care.</summary>
    public int Paint { get; init; }
    /// <summary>It is there for its weight only, or to be drawn.</summary>
    public bool Ghost { get; init; }

    public static Part Ball(Vector3 at, float radius) => new() { Kind = PartKind.Rod, A = at, B = at, Radius = radius };
    public static Part Rod(Vector3 a, Vector3 b, float radius) => new() { Kind = PartKind.Rod, A = a, B = b, Radius = radius };
    public static Part Block(Vector3 at, Vector3 half, Quaternion? turn = null, float round = 0) => new() { Kind = PartKind.Block, A = at, B = at, Half = half, Radius = round, Turn = turn ?? Quaternion.Identity };
    public static Part Ground(Func<Vector3, Vector4> surface) => new() { Kind = PartKind.Field, Surface = surface };

    /// <summary>The same shape in another paint. As a ghost it is only there to be seen.</summary>
    public Part In(int paint, bool ghost = false) => Of(Friction, Bounce, Soft, Roll, ghost ? 0 : Density, ghost || Ghost, paint);

    /// <summary>The same shape of another material.</summary>
    public Part Of(float friction, float bounce = 0, float soft = 0, float roll = 0, float density = 200, bool ghost = false, int? paint = null) => new()
    {
        Kind = Kind, A = A, B = B, Radius = Radius, Half = Half, Turn = Turn, Surface = Surface, Friction = friction, Bounce = bounce, Soft = soft, Roll = roll, Density = density, Ghost = ghost, Paint = paint ?? Paint,
    };

    // Where it is in the world, worked out once a step.
    internal Vector3 At, To, X, Y, Z, Low, High;

    internal void Place(Vector3 at, Quaternion turn, float wide)
    {
        if (Kind == PartKind.Field) { (Low, High) = (new(-1e6f), new(1e6f)); return; }
        At = at + Vector3.Transform(A, turn);
        if (Kind == PartKind.Rod)
        {
            To = A == B ? At : at + Vector3.Transform(B, turn);
            var r = new Vector3(Radius + wide);
            (Low, High) = (Vector3.Min(At, To) - r, Vector3.Max(At, To) + r);
            return;
        }
        var q = turn * Turn;
        (X, Y, Z) = (Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q));
        var h = Vector3.Abs(X) * Half.X + Vector3.Abs(Y) * Half.Y + Vector3.Abs(Z) * Half.Z + new Vector3(Radius + wide);
        (Low, High) = (At - h, At + h);
    }
}

/// <summary>Something that moves as a whole, made of simple parts.</summary>
public sealed class Solid
{
    public IReadOnlyList<Part> Parts { get; }
    /// <summary>It never moves, or only as it is told by <see cref="Speed"/> and <see cref="Spin"/>, whatever is in its way.</summary>
    public bool Fixed { get; }
    /// <summary>Where the middle of its weight is, in the space its parts were given in.</summary>
    public Vector3 Middle { get; }
    public float Mass { get; }

    /// <summary>The middle of its weight in the world, and how it is turned.</summary>
    public Vector3 At;
    public Quaternion Turn = Quaternion.Identity;
    public Vector3 Speed, Spin;
    /// <summary>How quickly the air stops it, in parts per second.</summary>
    public float Drag = 0.05f, SpinDrag = 0.3f;
    /// <summary>Solids of the same family do not touch each other: the parts of a claw. 0 for none.</summary>
    public int Family;
    /// <summary>It never comes to rest, because something drives it.</summary>
    public bool Restless;
    /// <summary>Not there for now.</summary>
    public bool Away;
    public object? Tag;

    public bool Asleep { get; internal set; }
    /// <summary>With how much force others press on it now, in newtons, and the part of it that holds it up.</summary>
    public float Pressed { get; internal set; }
    public float Carried { get; internal set; }

    internal float InvMass, Still, Share;
    internal Vector3 I0, I1, I2; // The inverse of its inertia in its own space, row by row (it is symmetric).
    internal Vector3 W0, W1, W2; // The same in the world.
    internal Vector3 Moved, Turned; // Since the step began.
    internal Vector3 Low, High;
    internal int Index, Root;

    /// <param name="mass">What it weighs, or null for what its parts weigh.</param>
    public Solid(IEnumerable<Part> parts, bool @fixed = false, float? mass = null)
    {
        (Parts, Fixed) = ([.. parts], @fixed);
        if (Fixed) return;
        // Weight, the middle of it, and how hard it is to turn.
        var total = 0f;
        var middle = Vector3.Zero;
        var each = new (float M, Vector3 C, Vector3 D, Quaternion Q)[Parts.Count];
        for (var i = 0; i < Parts.Count; i++)
        {
            var p = Parts[i];
            float m;
            Vector3 d;
            var q = p.Turn;
            if (p.Kind == PartKind.Rod)
            {
                var (r, l) = (p.Radius, Vector3.Distance(p.A, p.B));
                var (tube, ball) = (MathF.PI * r * r * l * p.Density, 4f / 3 * MathF.PI * r * r * r * p.Density);
                m = tube + ball;
                var along = tube * r * r / 2 + ball * 0.4f * r * r;
                var across = tube * (r * r / 4 + l * l / 12) + ball * (0.4f * r * r + l * l / 4 + 0.375f * l * r);
                d = new(across, along, across);
                q = l < 1e-6f ? Quaternion.Identity : Between(Vector3.UnitY, (p.B - p.A) / l);
            }
            else
            {
                var h = p.Half + new Vector3(p.Radius);
                m = 8 * h.X * h.Y * h.Z * p.Density;
                d = m / 3 * new Vector3(h.Y * h.Y + h.Z * h.Z, h.X * h.X + h.Z * h.Z, h.X * h.X + h.Y * h.Y);
            }
            each[i] = (m, (p.A + p.B) / 2, d, q);
            total += m;
            middle += m * each[i].C;
        }
        At = Middle = middle /= total;
        Mass = mass ?? total;
        InvMass = 1 / Mass;
        Span<float> t = stackalloc float[6]; // xx yy zz xy xz yz
        t.Clear();
        foreach (var (m, c, d, q) in each)
        {
            var (x, y, z) = (Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q));
            var o = c - middle;
            t[0] += x.X * x.X * d.X + y.X * y.X * d.Y + z.X * z.X * d.Z + m * (o.Y * o.Y + o.Z * o.Z);
            t[1] += x.Y * x.Y * d.X + y.Y * y.Y * d.Y + z.Y * z.Y * d.Z + m * (o.X * o.X + o.Z * o.Z);
            t[2] += x.Z * x.Z * d.X + y.Z * y.Z * d.Y + z.Z * z.Z * d.Z + m * (o.X * o.X + o.Y * o.Y);
            t[3] += x.X * x.Y * d.X + y.X * y.Y * d.Y + z.X * z.Y * d.Z - m * o.X * o.Y;
            t[4] += x.X * x.Z * d.X + y.X * y.Z * d.Y + z.X * z.Z * d.Z - m * o.X * o.Z;
            t[5] += x.Y * x.Z * d.X + y.Y * y.Z * d.Y + z.Y * z.Z * d.Z - m * o.Y * o.Z;
        }
        var by = Mass / total;
        for (var i = 0; i < 6; i++) t[i] *= by;
        var (a, b, e) = (new Vector3(t[0], t[3], t[4]), new Vector3(t[3], t[1], t[5]), new Vector3(t[4], t[5], t[2]));
        var (u, v, w) = (Vector3.Cross(b, e), Vector3.Cross(e, a), Vector3.Cross(a, b));
        var det = 1 / Vector3.Dot(a, u);
        (I0, I1, I2) = (u * det, v * det, w * det);
        foreach (var p in Parts) (p.A, p.B) = (p.A - middle, p.B - middle);
    }

    /// <summary>Where the space its parts were given in lies now.</summary>
    public Vector3 Origin => At - Vector3.Transform(Middle, Turn);
    /// <summary>Puts it there, at rest.</summary>
    public void Put(Vector3 origin, Quaternion turn)
    {
        (Turn, Speed, Spin) = (Quaternion.Normalize(turn), Vector3.Zero, Vector3.Zero);
        At = origin + Vector3.Transform(Middle, Turn);
        Wake();
    }
    /// <summary>A place in the space of its parts, in the world.</summary>
    public Vector3 Out(Vector3 own) => At + Vector3.Transform(own - Middle, Turn);
    public Vector3 SpeedAt(Vector3 world) => Speed + Vector3.Cross(Spin, world - At);
    public void Wake() { Asleep = false; Still = 0; }
    /// <summary>Pushes it at a place of the world, in newton seconds.</summary>
    public void Push(Vector3 impulse, Vector3 at) { if (Fixed) return; Speed += impulse * InvMass; Spin += Turned0(Vector3.Cross(at - At, impulse)); Wake(); }

    internal Vector3 Turned0(Vector3 v) => new(Vector3.Dot(W0, v), Vector3.Dot(W1, v), Vector3.Dot(W2, v));

    /// <summary>Its inertia for how it is turned now.</summary>
    internal void Lay()
    {
        if (Fixed) return;
        var (x, y, z) = (Vector3.Transform(Vector3.UnitX, Turn), Vector3.Transform(Vector3.UnitY, Turn), Vector3.Transform(Vector3.UnitZ, Turn));
        var (r0, r1, r2) = (new Vector3(x.X, y.X, z.X), new Vector3(x.Y, y.Y, z.Y), new Vector3(x.Z, y.Z, z.Z));
        Vector3 Of(Vector3 r) => new(Vector3.Dot(I0, r), Vector3.Dot(I1, r), Vector3.Dot(I2, r));
        var (a, b, c) = (Of(r0), Of(r1), Of(r2));
        (W0, W1, W2) = (new(Vector3.Dot(r0, a), Vector3.Dot(r1, a), Vector3.Dot(r2, a)), new(Vector3.Dot(r0, b), Vector3.Dot(r1, b), Vector3.Dot(r2, b)), new(Vector3.Dot(r0, c), Vector3.Dot(r1, c), Vector3.Dot(r2, c)));
    }

    /// <summary>The shortest turn from one direction to another.</summary>
    public static Quaternion Between(Vector3 from, Vector3 to)
    {
        var d = Vector3.Dot(from, to);
        if (d < -0.99999f) return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(from, Math.Abs(from.X) < 0.7f ? Vector3.UnitX : Vector3.UnitZ)), MathF.PI);
        return Quaternion.Normalize(new(Vector3.Cross(from, to), 1 + d));
    }
}
