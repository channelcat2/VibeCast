using System.Numerics;

namespace VibeCast.Core.Physics;

/// <summary>How firmly something is held: it swings so often in a second, and how much of the swinging is lost.</summary>
internal readonly struct Hold(float hertz, float calm, float h)
{
    private readonly float _w = 2 * MathF.PI * hertz, _z = calm;
    private float A2 => h * _w * (2 * _z + h * _w);
    /// <summary>The speed for each metre it is away, how much of the mass counts, and how much of the push from before is taken back.</summary>
    public float Rate => _w / (2 * _z + h * _w);
    public float Much => A2 / (1 + A2);
    public float Less => 1 / (1 + A2);
}

/// <summary>Something that keeps solids together, or drives one.</summary>
public abstract class Link
{
    /// <summary>It holds nothing for now.</summary>
    public bool Loose;
    /// <summary>It drives nothing, so what it joins may sleep.</summary>
    internal virtual bool Calm => false;
    internal bool Rests;
    internal abstract void Begin(float h);
    internal abstract void Warm();
    /// <param name="firm">Also moves what is out of place. The second time in each part of a step it only stops.</param>
    internal abstract void Solve(float h, bool firm);
    /// <summary>The solids that wake each other, or null.</summary>
    internal abstract (Solid A, Solid? B) Both { get; }

    internal static void Give(Solid s, Vector3 r, Vector3 impulse)
    {
        if (s.Fixed) return;
        s.Speed += impulse * s.InvMass;
        s.Spin += s.Turned0(Vector3.Cross(r, impulse));
    }
    internal static float Mass(Solid s, Vector3 r, Vector3 along) { if (s.Fixed) return 0; var c = Vector3.Cross(r, along); return s.InvMass + Vector3.Dot(c, s.Turned0(c)); }
    /// <summary>The turn that is left, as an axis times an angle.</summary>
    internal static Vector3 Left(Quaternion q) { if (q.W < 0) q = -q; return 2 * new Vector3(q.X, q.Y, q.Z); }
}

/// <summary>A joint that turns around one axis, with a motor and two ends. The first solid is the one that holds the other.</summary>
public sealed class Hinge : Link
{
    private readonly Solid _a, _b;
    private readonly Vector3 _pa, _pb, _axis, _across;
    private readonly Quaternion _between;
    private Vector3 _ra, _rb, _x, _off, _j, _u, _v;
    private Vector3 _m0, _m1, _m2;
    private float _ju, _jv, _mu, _mv, _jm, _jl, _jh, _mx, _angle;

    /// <summary>The speed the motor would like, and how strong it is, in newton metres.</summary>
    public float Wish, Strength;
    public float Least = -10, Most = 10;
    /// <summary>With how much of its strength the motor works now.</summary>
    public float Load => _jm * 960;
    /// <summary>How far the second one is turned from where it was in the beginning.</summary>
    public float Angle => _angle;

    /// <param name="at">Where in the world it is now, and around what it turns.</param>
    public Hinge(Solid a, Solid b, Vector3 at, Vector3 axis)
    {
        (_a, _b) = (a, b);
        var (qa, qb) = (Quaternion.Conjugate(a.Turn), Quaternion.Conjugate(b.Turn));
        (_pa, _pb) = (Vector3.Transform(at - a.At, qa), Vector3.Transform(at - b.At, qb));
        axis = Vector3.Normalize(axis);
        _axis = Vector3.Transform(axis, qa);
        _across = Vector3.Normalize(Vector3.Cross(_axis, Math.Abs(_axis.X) < 0.7f ? Vector3.UnitX : Vector3.UnitY));
        _between = qa * b.Turn;
    }

    internal override (Solid A, Solid? B) Both => (_a, _b);

    internal override void Begin(float h)
    {
        (_ra, _rb) = (Vector3.Transform(_pa, _a.Turn), Vector3.Transform(_pb, _b.Turn));
        _x = Vector3.Transform(_axis, _a.Turn);
        _u = Vector3.Transform(_across, _a.Turn);
        _v = Vector3.Cross(_x, _u);
        _off = _b.At + _rb - _a.At - _ra;
        // How far it is turned, and out of its axis.
        var q = Quaternion.Normalize(_b.Turn * Quaternion.Conjugate(_a.Turn * _between));
        if (q.W < 0) q = -q;
        _angle = 2 * MathF.Atan2(Vector3.Dot(new(q.X, q.Y, q.Z), _x), q.W);
        var rest = q * Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(_x, _angle));
        _tilt = Left(rest);
        // The mass at the joint, for all directions at once.
        Span<Vector3> k = stackalloc Vector3[3];
        for (var i = 0; i < 3; i++)
        {
            var e = i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ;
            k[i] = Vector3.Zero;
            if (!_a.Fixed) k[i] += e * _a.InvMass + Vector3.Cross(_a.Turned0(Vector3.Cross(_ra, e)), _ra);
            if (!_b.Fixed) k[i] += e * _b.InvMass + Vector3.Cross(_b.Turned0(Vector3.Cross(_rb, e)), _rb);
        }
        var (c0, c1, c2) = (Vector3.Cross(k[1], k[2]), Vector3.Cross(k[2], k[0]), Vector3.Cross(k[0], k[1]));
        var det = 1 / Vector3.Dot(k[0], c0);
        (_m0, _m1, _m2) = (c0 * det, c1 * det, c2 * det);
        float Turn(Vector3 e) => 1 / (Vector3.Dot(e, _a.Fixed ? default : _a.Turned0(e)) + Vector3.Dot(e, _b.Fixed ? default : _b.Turned0(e)));
        (_mu, _mv, _mx) = (Turn(_u), Turn(_v), Turn(_x));
    }
    private Vector3 _tilt;

    internal override void Warm()
    {
        Give(_a, _ra, -_j);
        Give(_b, _rb, _j);
        Spin(_u * _ju + _v * _jv + _x * (_jm + _jl - _jh));
    }

    private void Spin(Vector3 t) { if (!_a.Fixed) _a.Spin -= _a.Turned0(t); if (!_b.Fixed) _b.Spin += _b.Turned0(t); }

    internal override void Solve(float h, bool firm)
    {
        var s = new Hold(200, 2, h);
        var turned = _b.Turned - _a.Turned;
        // The motor first, what has to be exact last.
        var angle = _angle + Vector3.Dot(turned, _x);
        float Now() => Vector3.Dot(_b.Spin - _a.Spin, _x);
        {
            var most = Strength * h;
            var was = _jm;
            // It slows down before a stop. One that pushes on against it wins in the end, a little in each step, and turns right through.
            var wish = Math.Clamp(Wish, (Least - angle) * 120, (Most - angle) * 120);
            _jm = Math.Clamp(was - _mx * (Now() - wish), -most, most);
            Spin(_x * (_jm - was));
        }
        {
            var (c, was) = (angle - Least, _jl);
            var (bias, much, less) = c > 0 ? (c / h, 1f, 0f) : firm ? (Math.Max(s.Rate * c, -8), s.Much, s.Less) : (0, 1, 0);
            _jl = Math.Max(0, was - _mx * much * (Now() + bias) - less * was);
            Spin(_x * (_jl - was));
        }
        {
            var (c, was) = (Most - angle, _jh);
            var (bias, much, less) = c > 0 ? (c / h, 1f, 0f) : firm ? (Math.Max(s.Rate * c, -8), s.Much, s.Less) : (0, 1, 0);
            _jh = Math.Max(0, was - _mx * much * (-Now() + bias) - less * was);
            Spin(_x * -(_jh - was));
        }
        {
            var (much, less, rate) = firm ? (s.Much, s.Less, s.Rate) : (1, 0, 0);
            var tilt = _tilt + turned;
            float One(Vector3 e, float mass, ref float j)
            {
                var d = -mass * much * (Vector3.Dot(_b.Spin - _a.Spin, e) + rate * Vector3.Dot(tilt, e)) - less * j;
                j += d;
                return d;
            }
            Spin(_u * One(_u, _mu, ref _ju));
            Spin(_v * One(_v, _mv, ref _jv));
            var off = _off + _b.Moved + Vector3.Cross(_b.Turned, _rb) - _a.Moved - Vector3.Cross(_a.Turned, _ra);
            var v = _b.Speed + Vector3.Cross(_b.Spin, _rb) - _a.Speed - Vector3.Cross(_a.Spin, _ra) + rate * off;
            var j = -much * (_m0 * v.X + _m1 * v.Y + _m2 * v.Z) - less * _j;
            _j += j;
            Give(_a, _ra, -j);
            Give(_b, _rb, j);
        }
    }
}

/// <summary>
/// Where two pieces of something soft are sewn together, such as the head and the body of a toy. They stay together there, and bend like a spring that the
/// stuffing makes: the further, the harder.
/// </summary>
/// <param name="hertz">How quickly it swings back. The lower, the limper.</param>
public sealed class Seam(Solid a, Solid b, Vector3 at, float hertz, float calm = 0.35f, float far = 0.75f) : Link
{
    private readonly Vector3 _pa = Vector3.Transform(at - a.At, Quaternion.Conjugate(a.Turn)), _pb = Vector3.Transform(at - b.At, Quaternion.Conjugate(b.Turn));
    private readonly Quaternion _between = Quaternion.Conjugate(a.Turn) * b.Turn;
    private Vector3 _ra, _rb, _off, _j, _t, _tilt, _m0, _m1, _m2, _k0, _k1, _k2;
    private float _firm;
    internal override bool Calm => true;
    internal override (Solid A, Solid? B) Both => (a, b);

    internal override void Begin(float h)
    {
        (_ra, _rb) = (Vector3.Transform(_pa, a.Turn), Vector3.Transform(_pb, b.Turn));
        _off = b.At + _rb - a.At - _ra;
        _tilt = Left(Quaternion.Normalize(b.Turn * Quaternion.Conjugate(a.Turn * _between)));
        var bent = _tilt.Length() / far;
        _firm = hertz * MathF.Sqrt(1 + bent * bent * bent * bent * 3);
        Span<Vector3> k = stackalloc Vector3[3];
        for (var i = 0; i < 3; i++)
        {
            var e = i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ;
            k[i] = e * (a.InvMass + b.InvMass) + Vector3.Cross(a.Turned0(Vector3.Cross(_ra, e)), _ra) + Vector3.Cross(b.Turned0(Vector3.Cross(_rb, e)), _rb);
        }
        var (c0, c1, c2) = (Vector3.Cross(k[1], k[2]), Vector3.Cross(k[2], k[0]), Vector3.Cross(k[0], k[1]));
        var det = 1 / Vector3.Dot(k[0], c0);
        (_m0, _m1, _m2) = (c0 * det, c1 * det, c2 * det);
        // A thin ear turns far more easily around its length than across it, so this has to be the whole matrix.
        var (w0, w1, w2) = (a.W0 + b.W0, a.W1 + b.W1, a.W2 + b.W2);
        (_k0, _k1, _k2) = (Vector3.Cross(w1, w2), Vector3.Cross(w2, w0), Vector3.Cross(w0, w1));
        var by = 1 / Vector3.Dot(w0, _k0);
        (_k0, _k1, _k2) = (_k0 * by, _k1 * by, _k2 * by);
    }

    internal override void Warm()
    {
        Give(a, _ra, -_j);
        Give(b, _rb, _j);
        a.Spin -= a.Turned0(_t);
        b.Spin += b.Turned0(_t);
    }

    internal override void Solve(float h, bool firm)
    {
        {
            // The spring, the same both times.
            var s = new Hold(_firm, calm, h);
            var v = b.Spin - a.Spin + s.Rate * (_tilt + b.Turned - a.Turned);
            var d = -s.Much * (_k0 * v.X + _k1 * v.Y + _k2 * v.Z) - s.Less * _t;
            _t += d;
            a.Spin -= a.Turned0(d);
            b.Spin += b.Turned0(d);
        }
        {
            var s = new Hold(90, 2, h);
            var (much, less, rate) = firm ? (s.Much, s.Less, s.Rate) : (1f, 0f, 0f);
            var off = _off + b.Moved + Vector3.Cross(b.Turned, _rb) - a.Moved - Vector3.Cross(a.Turned, _ra);
            var v = b.Speed + Vector3.Cross(b.Spin, _rb) - a.Speed - Vector3.Cross(a.Spin, _ra) + rate * off;
            var j = -much * (_m0 * v.X + _m1 * v.Y + _m2 * v.Z) - less * _j;
            _j += j;
            Give(a, _ra, -j);
            Give(b, _rb, j);
        }
    }
}

/// <summary>A cord from a place that moves as it is told to a solid. It only pulls.</summary>
public sealed class Cord(Solid solid, Vector3 own) : Link
{
    /// <summary>Where it comes out, and how that moves.</summary>
    public Vector3 From, FromSpeed;
    public float Long, LongSpeed;
    /// <summary>How hard it pulls, in newtons.</summary>
    public float Pull => _j * 960;
    /// <summary>How far it could still go before it is tight.</summary>
    public float Slack { get; private set; }
    /// <summary>Where it is tied on.</summary>
    public Vector3 End => solid.Out(own);
    private Vector3 _r, _o;
    private float _j, _m, _gap, _part;
    internal override (Solid A, Solid? B) Both => (solid, null);

    internal override void Begin(float h)
    {
        _r = Vector3.Transform(own - solid.Middle, solid.Turn);
        var d = solid.At + _r - From;
        var l = d.Length();
        _o = l > 1e-5f ? d / l : -Vector3.UnitY;
        Slack = _gap = Long - l;
        _m = 1 / Mass(solid, _r, _o);
        _part = 0;
    }
    internal override void Warm() => Give(solid, _r, -_o * _j);
    internal override void Solve(float h, bool firm)
    {
        if (firm) _part += h;
        var s = new Hold(90, 2, h);
        var gap = _gap + LongSpeed * _part - Vector3.Dot(solid.Moved + Vector3.Cross(solid.Turned, _r) - FromSpeed * _part, _o);
        var v = LongSpeed - Vector3.Dot(solid.Speed + Vector3.Cross(solid.Spin, _r) - FromSpeed, _o);
        var (bias, much, less) = gap > 0 ? (gap / h, 1f, 0f) : firm ? (Math.Max(s.Rate * gap, -2), s.Much, s.Less) : (0, 1, 0);
        var was = _j;
        _j = Math.Max(0, was - _m * much * (v + bias) - less * was);
        Give(solid, _r, -_o * (_j - was));
    }
}

/// <summary>Draws a place of a solid to a place in the world, and turns it as wished, only as strongly as it may.</summary>
public sealed class Guide(Solid solid, Vector3 own) : Link
{
    public Vector3 To, ToSpeed;
    public Quaternion Turn = Quaternion.Identity;
    /// <summary>How firmly sideways, up and down, and in turning, and with how many newtons (newton metres) at most.</summary>
    public (float Hertz, float Calm, float Most) Side = (8, 1, 200), Rise = (8, 1, 200), Lean = (6, 1, 5);
    /// <summary>Weaker up than down, or the other way round: how much it may push down. Null for the same as up.</summary>
    public float? Down;
    /// <summary>With how much force it holds its solid up.</summary>
    public float Lifts => _j.Y * 960;
    private Vector3 _r, _off, _j, _t, _m, _k, _tilt;
    private float _part;
    internal override (Solid A, Solid? B) Both => (solid, null);

    internal override void Begin(float h)
    {
        _r = Vector3.Transform(own - solid.Middle, solid.Turn);
        _off = solid.At + _r - To;
        _tilt = Left(Quaternion.Normalize(solid.Turn * Quaternion.Conjugate(Turn)));
        _m = new(1 / Mass(solid, _r, Vector3.UnitX), 1 / Mass(solid, _r, Vector3.UnitY), 1 / Mass(solid, _r, Vector3.UnitZ));
        _k = new(1 / solid.W0.X, 1 / solid.W1.Y, 1 / solid.W2.Z);
        _part = 0;
    }
    internal override void Warm() { Give(solid, _r, _j); solid.Spin += solid.Turned0(_t); }
    internal override void Solve(float h, bool firm)
    {
        // These are springs, and not something that has to be exact, so both times are the same.
        if (firm) _part += h;
        var (side, rise, lean) = (new Hold(Side.Hertz, Side.Calm, h), new Hold(Rise.Hertz, Rise.Calm, h), new Hold(Lean.Hertz, Lean.Calm, h));
        static float One(float m, float v, float off, in Hold s, float j, float from, float to) => Math.Clamp(j - m * s.Much * (v + s.Rate * off) - s.Less * j, from, to);
        if (Lean.Most > 0)
        {
            var most = Lean.Most * h;
            var tilt = _tilt + solid.Turned;
            Vector3 was = _t, w = solid.Spin;
            _t = new(One(_k.X, w.X, tilt.X, lean, _t.X, -most, most), One(_k.Y, w.Y, tilt.Y, lean, _t.Y, -most, most), One(_k.Z, w.Z, tilt.Z, lean, _t.Z, -most, most));
            solid.Spin += solid.Turned0(_t - was);
        }
        var off = _off + solid.Moved + Vector3.Cross(solid.Turned, _r) - ToSpeed * _part;
        void Along(Vector3 e, float m, in Hold s, float from, float to, ref float j)
        {
            var v = Vector3.Dot(solid.Speed + Vector3.Cross(solid.Spin, _r) - ToSpeed, e);
            var now = One(m, v, Vector3.Dot(off, e), s, j, from * h, to * h);
            var d = now - j;
            j = now;
            Give(solid, _r, e * d);
        }
        if (Side.Most > 0) { Along(Vector3.UnitX, _m.X, side, -Side.Most, Side.Most, ref _j.X); Along(Vector3.UnitZ, _m.Z, side, -Side.Most, Side.Most, ref _j.Z); }
        if (Rise.Most > 0 || Down > 0) Along(Vector3.UnitY, _m.Y, rise, -(Down ?? Rise.Most), Rise.Most, ref _j.Y);
    }
}
