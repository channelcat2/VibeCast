using System.Numerics;

namespace VibeCast.Core.Physics;

/// <summary>Two solids have hit each other.</summary>
/// <param name="Hard">How fast they were, in metres a second.</param>
public readonly record struct Hit(Solid A, Solid B, Part PartA, Part PartB, Vector3 At, float Hard);

/// <summary>
/// Solids that fall, lie on each other, slip and roll. Each step is cut into many small parts, with the places where things touch found once: that is
/// what lets a claw hold something between its prongs, and a heap lie still. Everything is worked out in the same order, so the same start gives the same
/// end. Belongs to one thread.
/// </summary>
public sealed partial class Physical
{
    public const float Rate = 120;
    private const int Cuts = 8;
    private const float Dt = 1 / Rate, H = Dt / Cuts, Near = 0.003f;

    public Vector3 Gravity { get; set; } = new(0, -9.81f, 0);
    public List<Solid> Solids { get; } = [];
    public List<Link> Links { get; } = [];
    /// <summary>What has hit what in the last step, for the sounds.</summary>
    public List<Hit> Hits { get; } = [];

    private struct Point
    {
        public Vector3 Ra, Rb, Own; // The arms in the world, and the first one in its own space, to know it again.
        public float Gap, Jn, Mn, Came, Peak;
        public Vector2 Jt, Mt;
        public Vector3 Jr;
    }
    private struct Pair
    {
        public Solid A, B;
        public Part Pa, Pb;
        public long Key;
        public Vector3 N, T, U;
        public float Friction, Bounce, Soft, Firm, Roll, Mr;
        public int From, Many;
    }

    private Pair[] _pairs = new Pair[256], _pairsWere = new Pair[256];
    private Point[] _points = new Point[1024], _pointsWere = new Point[1024];
    private int _many, _count, _manyWere;
    private readonly Dictionary<long, int> _known = [];
    private Solid[] _order = [];

    public T Add<T>(T what) where T : class
    {
        if (what is Solid s) { s.Index = Solids.Count; Solids.Add(s); s.Lay(); } else if (what is Link l) Links.Add(l);
        return what;
    }
    public void Remove(Solid s) { Solids.Remove(s); Links.RemoveAll(l => l.Both.A == s || l.Both.B == s); _order = []; for (var i = 0; i < Solids.Count; i++) Solids[i].Index = i; _manyWere = _many = _count = 0; _known.Clear(); foreach (var o in Solids) o.Wake(); }

    /// <summary>Where something soft is pressed in just now: a place between the two, the way from the first to the second, and how deep.</summary>
    public void Pressed(Action<Solid, Solid, Part, Part, Vector3, Vector3, float> tell)
    {
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            if (p.Soft <= 0) continue;
            for (var k = p.From; k < p.From + p.Many; k++)
            {
                ref var c = ref _points[k];
                var gap = p.A.Asleep && p.B.Asleep || p.A.Fixed && p.B.Asleep || p.B.Fixed && p.A.Asleep ? c.Gap : c.Gap + Vector3.Dot(p.B.Moved + Vector3.Cross(p.B.Turned, c.Rb) - p.A.Moved - Vector3.Cross(p.A.Turned, c.Ra), p.N);
                if (gap < -0.0002f) tell(p.A, p.B, p.Pa, p.Pb, p.A.At + c.Ra, p.N, -gap);
            }
        }
    }

    /// <summary>One step of <see cref="Rate"/> in a second.</summary>
    public void Step()
    {
        Hits.Clear();
        foreach (var s in Solids)
        {
            (s.Moved, s.Turned, s.Pressed, s.Carried) = (Vector3.Zero, Vector3.Zero, 0, 0);
            if (s.Away) continue;
            s.Lay();
            if (s.Asleep && !Moves(s)) continue;
            var far = s.Fixed ? 0 : Math.Min(0.05f, (s.Speed.Length() + s.Spin.Length() * 0.08f) * Dt);
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var p in s.Parts)
            {
                p.Place(s.At, s.Turn, Near + far);
                if (p.Ghost) continue;
                (low, high) = (Vector3.Min(low, p.Low), Vector3.Max(high, p.High));
            }
            (s.Low, s.High) = (low, high);
        }
        Collide();
        foreach (var l in Links)
        {
            if (l.Loose) continue;
            l.Rests = l.Calm && l.Both is { A.Asleep: true, B.Asleep: true };
            if (l.Rests) continue;
            if (l.Both.A.Asleep) l.Both.A.Wake();
            if (l.Both.B is { Asleep: true } b) b.Wake();
            l.Begin(H);
        }
        Prepare();
        for (var k = 0; k < Cuts; k++)
        {
            foreach (var s in Solids)
            {
                if (s.Fixed || s.Asleep || s.Away) continue;
                s.Speed = (s.Speed + Gravity * H) / (1 + s.Drag * H);
                s.Spin /= 1 + s.SpinDrag * H;
                var fast = s.Spin.LengthSquared();
                if (fast > 60 * 60) s.Spin *= 60 / MathF.Sqrt(fast);
            }
            foreach (var l in Links) if (!l.Loose && !l.Rests) l.Warm();
            Warm();
            foreach (var l in Links) if (!l.Loose && !l.Rests) l.Solve(H, true);
            Solve(true);
            foreach (var s in Solids)
            {
                if (s.Away || s.Asleep || s.Fixed && !Moves(s)) continue;
                var (d, w) = (s.Speed * H, s.Spin * H);
                s.At += d;
                s.Moved += d;
                s.Turned += w;
                s.Turn = Quaternion.Normalize(s.Turn + new Quaternion(w * 0.5f, 0) * s.Turn);
            }
            foreach (var l in Links) if (!l.Loose && !l.Rests) l.Solve(H, false);
            Solve(false);
        }
        Rebound();
        Rest();
    }

    private static bool Moves(Solid s) => s.Speed != Vector3.Zero || s.Spin != Vector3.Zero;

    // ---- What touches what ----

    private void Collide()
    {
        (_pairs, _pairsWere, _points, _pointsWere, _manyWere) = (_pairsWere, _pairs, _pointsWere, _points, _many);
        _known.Clear();
        for (var i = 0; i < _manyWere; i++) _known[_pairsWere[i].Key] = i;
        (_many, _count) = (0, 0);
        if (_order.Length != Solids.Count) _order = [.. Solids];
        // From left to right. Little has changed since the last time, so this is quick.
        for (var i = 1; i < _order.Length; i++)
        {
            var (s, j) = (_order[i], i - 1);
            while (j >= 0 && (_order[j].Low.X > s.Low.X || _order[j].Low.X == s.Low.X && _order[j].Index > s.Index)) { _order[j + 1] = _order[j]; j--; }
            _order[j + 1] = s;
        }
        for (var i = 0; i < _order.Length; i++)
        {
            var a = _order[i];
            if (a.Away) continue;
            for (var j = i + 1; j < _order.Length; j++)
            {
                var b = _order[j];
                if (b.Low.X > a.High.X) break;
                if (b.Away || a.Fixed && b.Fixed || a.Family != 0 && a.Family == b.Family || a.High.Y < b.Low.Y || b.High.Y < a.Low.Y || a.High.Z < b.Low.Z || b.High.Z < a.Low.Z) continue;
                if ((a.Asleep || a.Fixed && !Moves(a)) && (b.Asleep || b.Fixed && !Moves(b))) { Keep(a, b); continue; }
                if (a.Index < b.Index) Meet(a, b); else Meet(b, a);
            }
        }
    }

    private static long KeyOf(Solid a, Solid b, int i, int j) => (long)a.Index << 44 | (long)b.Index << 24 | (long)i << 12 | (long)j;

    /// <summary>Both are at rest: what is between them stays as it was, for when they wake.</summary>
    private void Keep(Solid a, Solid b)
    {
        if (a.Index > b.Index) (a, b) = (b, a);
        for (var i = 0; i < a.Parts.Count; i++)
            for (var j = 0; j < b.Parts.Count; j++)
                if (_known.TryGetValue(KeyOf(a, b, i, j), out var was))
                {
                    Room();
                    ref var p = ref _pairs[_many++];
                    p = _pairsWere[was];
                    _pointsWere.AsSpan(p.From, p.Many).CopyTo(_points.AsSpan(_count));
                    p.From = _count;
                    _count += p.Many;
                }
    }

    private void Room()
    {
        if (_many + 1 > _pairs.Length) Array.Resize(ref _pairs, _pairs.Length * 2);
        if (_count + 8 > _points.Length) Array.Resize(ref _points, _points.Length * 2);
    }

    private void Meet(Solid a, Solid b)
    {
        Span<Touching> found = stackalloc Touching[8];
        var (low, high) = (Vector3.Max(a.Low, b.Low), Vector3.Min(a.High, b.High));
        for (var i = 0; i < a.Parts.Count; i++)
        {
            var pa = a.Parts[i];
            if (pa.Ghost || pa.High.X < low.X || pa.Low.X > high.X || pa.High.Y < low.Y || pa.Low.Y > high.Y || pa.High.Z < low.Z || pa.Low.Z > high.Z) continue;
            for (var j = 0; j < b.Parts.Count; j++)
            {
                var pb = b.Parts[j];
                if (pb.Ghost || pa.High.X < pb.Low.X || pb.High.X < pa.Low.X || pa.High.Y < pb.Low.Y || pb.High.Y < pa.Low.Y || pa.High.Z < pb.Low.Z || pb.High.Z < pa.Low.Z) continue;
                var fast = (b.Speed - a.Speed).Length() + a.Spin.Length() * 0.08f + b.Spin.Length() * 0.08f;
                var n = Touch.Find(pa, pb, Near + Math.Min(0.05f, fast * Dt), found);
                if (n == 0) continue;
                Room();
                ref var p = ref _pairs[_many++];
                p = new()
                {
                    A = a, B = b, Pa = pa, Pb = pb, Key = KeyOf(a, b, i, j), From = _count, Many = n, N = found[0].Out,
                    Friction = MathF.Sqrt(pa.Friction * pb.Friction), Bounce = Math.Max(pa.Bounce, pb.Bounce), Roll = Math.Max(pa.Roll, pb.Roll),
                    Soft = pa.Soft > 0 && pb.Soft > 0 ? 1 / MathF.Sqrt(1 / (pa.Soft * pa.Soft) + 1 / (pb.Soft * pb.Soft)) : Math.Max(pa.Soft, pb.Soft),
                };
                if (p.Soft > 0)
                {
                    // The further something soft is pressed in, the harder it gets: there is only so much of it.
                    var deep = 0f;
                    for (var k = 0; k < n; k++) deep = Math.Max(deep, -found[k].Gap);
                    var thick = Math.Min(pa.Soft > 0 ? pa.Radius : 1, pb.Soft > 0 ? pb.Radius : 1) * 0.42f;
                    var q = deep / Math.Max(thick, 0.001f);
                    p.Firm = Math.Min(60, p.Soft * (1 + q * q * 2.2f));
                }
                p.T = Vector3.Normalize(Vector3.Cross(p.N, Math.Abs(p.N.X) < 0.7f ? Vector3.UnitX : Vector3.UnitY));
                p.U = Vector3.Cross(p.N, p.T);
                var known = _known.TryGetValue(p.Key, out var was);
                var back = Quaternion.Conjugate(a.Turn);
                for (var k = 0; k < n; k++)
                {
                    ref var c = ref _points[_count++];
                    c = new() { Ra = found[k].At - a.At, Rb = found[k].At - b.At, Gap = found[k].Gap };
                    c.Own = Vector3.Transform(c.Ra, back);
                    if (!known) continue;
                    // The same place as in the step before keeps what holds it.
                    ref var o = ref _pairsWere[was];
                    var (best, at) = (0.012f * 0.012f, -1);
                    for (var m = o.From; m < o.From + o.Many; m++) if ((_pointsWere[m].Own - c.Own).LengthSquared() is var d && d < best) (best, at) = (d, m);
                    if (at < 0) continue;
                    ref var w = ref _pointsWere[at];
                    var t = o.T * w.Jt.X + o.U * w.Jt.Y;
                    (c.Jn, c.Jt, c.Jr) = (w.Jn, new(Vector3.Dot(t, p.T), Vector3.Dot(t, p.U)), w.Jr);
                    w.Own = new(1e6f); // Only once.
                }
            }
        }
    }

    // ---- What holds them apart ----

    private static bool Still(in Pair p) => (p.A.Asleep || p.A.Fixed) && (p.B.Asleep || p.B.Fixed);

    private void Prepare()
    {
        // Whoever is touched by something awake wakes up.
        for (var again = true; again;)
        {
            again = false;
            for (var i = 0; i < _many; i++)
            {
                ref var p = ref _pairs[i];
                if (p.A.Asleep && !p.B.Asleep && (!p.B.Fixed || Moves(p.B)) && Matters(p)) { p.A.Wake(); again = true; }
                else if (p.B.Asleep && !p.A.Asleep && (!p.A.Fixed || Moves(p.A)) && Matters(p)) { p.B.Wake(); again = true; }
            }
        }
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            if (Still(p)) continue;
            var (a, b) = (p.A, p.B);
            for (var k = p.From; k < p.From + p.Many; k++)
            {
                ref var c = ref _points[k];
                c.Mn = 1 / (Link.Mass(a, c.Ra, p.N) + Link.Mass(b, c.Rb, p.N));
                c.Mt = new(1 / (Link.Mass(a, c.Ra, p.T) + Link.Mass(b, c.Rb, p.T)), 1 / (Link.Mass(a, c.Ra, p.U) + Link.Mass(b, c.Rb, p.U)));
                c.Came = Vector3.Dot(b.Speed + Vector3.Cross(b.Spin, c.Rb) - a.Speed - Vector3.Cross(a.Spin, c.Ra), p.N);
                c.Peak = 0;
                if (c.Jn == 0 && c.Came < -0.12f && c.Gap < Near) Hits.Add(new(a, b, p.Pa, p.Pb, a.At + c.Ra, -c.Came));
            }
            if (p.Roll > 0)
            {
                float Of(Vector3 e) => (a.Fixed ? 0 : Vector3.Dot(e, a.Turned0(e))) + (b.Fixed ? 0 : Vector3.Dot(e, b.Turned0(e)));
                p.Mr = 1 / Math.Max(Of(p.T), Math.Max(Of(p.U), Of(p.N)));
            }
        }
    }

    /// <summary>A light touch in passing wakes nobody.</summary>
    private bool Matters(in Pair p)
    {
        for (var k = p.From; k < p.From + p.Many; k++) if (_points[k].Gap < 0.0005f) return true;
        return false;
    }

    private void Warm()
    {
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            if (Still(p)) continue;
            for (var k = p.From; k < p.From + p.Many; k++)
            {
                ref var c = ref _points[k];
                var j = p.N * c.Jn + p.T * c.Jt.X + p.U * c.Jt.Y;
                Link.Give(p.A, c.Ra, -j);
                Link.Give(p.B, c.Rb, j);
                if (p.Roll > 0) Spin(p, c.Jr);
            }
        }
    }

    private static void Spin(in Pair p, Vector3 t) { if (!p.A.Fixed) p.A.Spin -= p.A.Turned0(t); if (!p.B.Fixed) p.B.Spin += p.B.Turned0(t); }

    private void Solve(bool firm)
    {
        var (hard, ground) = (new Hold(120, 8, H), new Hold(200, 8, H));
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            if (Still(p)) continue;
            var (a, b) = (p.A, p.B);
            var s = p.Soft > 0 ? new Hold(p.Firm, 0.9f, H) : a.Fixed || b.Fixed ? ground : hard;
            for (var k = p.From; k < p.From + p.Many; k++)
            {
                ref var c = ref _points[k];
                if (p.Roll > 0)
                {
                    var was = c.Jr;
                    var most = p.Roll * c.Jn;
                    var now = was - p.Mr / p.Many * (b.Spin - a.Spin);
                    var l = now.Length();
                    if (l > most) now *= most / Math.Max(1e-12f, l);
                    c.Jr = now;
                    Spin(p, now - was);
                }
                {
                    var v = b.Speed + Vector3.Cross(b.Spin, c.Rb) - a.Speed - Vector3.Cross(a.Spin, c.Ra);
                    var was = c.Jt;
                    var now = was - c.Mt * new Vector2(Vector3.Dot(v, p.T), Vector3.Dot(v, p.U));
                    var (l, most) = (now.Length(), p.Friction * c.Jn);
                    if (l > most) now *= most / Math.Max(1e-12f, l);
                    c.Jt = now;
                    var j = p.T * (now.X - was.X) + p.U * (now.Y - was.Y);
                    Link.Give(a, c.Ra, -j);
                    Link.Give(b, c.Rb, j);
                }
                {
                    var gap = c.Gap + Vector3.Dot(b.Moved + Vector3.Cross(b.Turned, c.Rb) - a.Moved - Vector3.Cross(a.Turned, c.Ra), p.N);
                    var v = Vector3.Dot(b.Speed + Vector3.Cross(b.Spin, c.Rb) - a.Speed - Vector3.Cross(a.Spin, c.Ra), p.N);
                    var (bias, much, less) = p.Soft > 0 ? gap > 0 ? (gap / H, 1f, 0f) : (s.Rate * gap, s.Much, s.Less)
                        : gap > 0 ? (gap / H, 1f, 0f) : firm ? (Math.Max(s.Rate * gap, -1.5f), s.Much, s.Less) : (0, 1, 0);
                    var was = c.Jn;
                    var now = c.Jn = Math.Max(0, was - c.Mn * much * (v + bias) - less * was);
                    c.Peak = Math.Max(c.Peak, now);
                    var j = p.N * (now - was);
                    Link.Give(a, c.Ra, -j);
                    Link.Give(b, c.Rb, j);
                }
            }
        }
    }

    /// <summary>What is made to spring back does so now.</summary>
    private void Rebound()
    {
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            if (Still(p)) continue;
            for (var k = p.From; k < p.From + p.Many; k++)
            {
                ref var c = ref _points[k];
                p.A.Pressed += c.Jn / H; p.B.Pressed += c.Jn / H;
                p.A.Carried -= c.Jn / H * p.N.Y; p.B.Carried += c.Jn / H * p.N.Y;
                if (p.Bounce <= 0 || c.Came > -0.18f || c.Peak <= 0) continue;
                var v = Vector3.Dot(p.B.Speed + Vector3.Cross(p.B.Spin, c.Rb) - p.A.Speed - Vector3.Cross(p.A.Spin, c.Ra), p.N);
                var j = p.N * Math.Max(0, -c.Mn * (v + p.Bounce * c.Came));
                Link.Give(p.A, c.Ra, -j);
                Link.Give(p.B, c.Rb, j);
            }
        }
    }

    // ---- Coming to rest ----

    private Solid Root(Solid s) { while (s.Root != s.Index) { s.Root = Solids[s.Root].Root; s = Solids[s.Root]; } return s; }

    private void Rest()
    {
        foreach (var s in Solids)
        {
            s.Root = s.Index;
            if (s.Fixed || s.Asleep || s.Away) continue;
            s.Still = s.Restless || s.Speed.LengthSquared() > 0.012f * 0.012f || s.Spin.LengthSquared() > 0.16f * 0.16f ? 0 : s.Still + Dt;
            s.Share = s.Still;
        }
        for (var i = 0; i < _many; i++)
        {
            ref var p = ref _pairs[i];
            // On something that moves nobody sleeps.
            if (p.A.Fixed || p.B.Fixed) { var (o, f) = p.A.Fixed ? (p.B, p.A) : (p.A, p.B); if (Moves(f)) o.Share = o.Still = 0; continue; }
            var (a, b) = (Root(p.A), Root(p.B));
            if (a != b) if (a.Index < b.Index) b.Root = a.Index; else a.Root = b.Index;
        }
        foreach (var l in Links) if (!l.Loose && l.Both is { B: { } other } both) { var (a, b) = (Root(both.A), Root(other)); if (a != b) b.Root = a.Index; }
        foreach (var s in Solids) if (!s.Fixed && !s.Away && !s.Asleep) { var r = Root(s); r.Share = Math.Min(r.Share, s.Still); }
        foreach (var s in Solids)
            if (!s.Fixed && !s.Away && !s.Asleep && Root(s).Share > 0.5f) { (s.Asleep, s.Speed, s.Spin) = (true, Vector3.Zero, Vector3.Zero); }
    }
}
