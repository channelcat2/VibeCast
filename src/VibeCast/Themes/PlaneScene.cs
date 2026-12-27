using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>From where one looks at a plane.</summary>
internal enum PlaneView { Chase, Side, Front, Top, Below, Cockpit }

/// <summary>
/// The film director of Airplanes: shows everything from afar or flies along with one of the planes, and flies from one to the other without a cut.
/// </summary>
internal sealed class PlaneDirector
{
    /// <summary>From afar: where the camera is then, for this time and for how much of the page is out of the way.</summary>
    public required Func<double, float, PlaneCamera> Far;
    /// <summary>Where on the page the plane is, with the middle of the width at 0 and in parts of the height, and how long half of it is there.</summary>
    public Vector2 Spot = new(0, 0.5f);
    public float Big = 0.2f;
    /// <summary>How fast the camera goes around it by itself, in radians a second.</summary>
    public float Orbits = 0.035f;

    public Aircraft? Target { get; private set; }
    public PlaneView View { get; private set; }
    public PlaneCamera Now { get; private set; } = new(new(0, 5, -13), Vector3.UnitZ);
    /// <summary>How far it has come on the way to what it shows, from 0 to 1.</summary>
    public float Arrived => _u;
    /// <summary>How much the picture is about one plane, from 0 to 1.</summary>
    public float Near { get; private set; }

    // ---- Into a cockpit and out of it ----

    /// <summary>How far somebody is on the way into the seat of one of them, see <see cref="CabinWay"/>. It can turn back at any moment without a jolt.</summary>
    private sealed class Ride(Aircraft of)
    {
        public readonly Aircraft Of = of;
        /// <summary>0 is outside and 1 in the seat. Then whether the window at its right is taken, or the one at its left.</summary>
        public float Done, Side;
        public bool In => _to > 0;
        public bool Rests => _u >= 1;
        /// <summary>How much of its windows is clear, and how awake its screens are.</summary>
        public float Clear, Awake;
        private float _from, _to, _speed, _start, _u = 1, _lasts = 1;

        public void Go(bool into, float seconds)
        {
            (_from, _to, _start, _u, _lasts) = (Done, into ? 1 : 0, _speed, 0, seconds * Math.Max(0.45f, Math.Abs((into ? 1 : 0) - Done)));
        }
        public void Be(bool there) => (Done, _to, _u, _speed, Awake) = (there ? 1 : 0, there ? 1 : 0, 1, 0, there ? 1 : 0);
        public void Step(float gone)
        {
            var was = Done;
            if (_u < 1)
            {
                // Goes on as fast as it was, and comes to rest softly.
                _u = Math.Min(1, _u + gone / _lasts);
                var (d, v) = (_to - _from, _start * _lasts);
                Done = Math.Clamp(_from + _u * v + _u * _u * _u * (10 * d - 6 * v + _u * (-15 * d + 8 * v + _u * (6 * d - 3 * v))), 0, 1);
                if (_u >= 1) Done = _to;
            }
            _speed = gone > 0 ? (Done - was) / gone : 0;
            Awake = Done < 0.4f ? 0 : Math.Clamp(Awake + (Done > 0.76f ? gone / 1.7f : 0), 0, 1);
        }
    }
    /// <summary>With the one that is shown, and with the one before while the camera leaves that.</summary>
    private Ride? _ride, _left;
    private const float WayIn = 4.0f, WayOut = 3.1f;
    /// <summary>The view from outside that belongs to it, also while it is in the seat: from there it came.</summary>
    private PlaneView _outside;
    private PlaneCamera _outer = new(new(0, 5, -13), Vector3.UnitZ);
    // Where one looks in the seat.
    private float _sees, _seesUp, _seesNear = 1, _wantSees, _wantSeesUp, _wantSeesNear = 1;

    /// <summary>How far it is on the way into this one, from 0 to 1, how clear its windows are, and how awake its screens.</summary>
    public (float Done, float Clear, float Awake) Within(Aircraft s) => (_ride?.Of == s ? _ride : _left?.Of == s ? _left : null) is { } r ? (r.Done, r.Clear, r.Awake) : default;

    // What somebody does with the mouse or the stick. It stays until they choose another view.
    private float _turn, _up, _zoom = 1, _wantTurn, _wantUp, _wantZoom = 1;
    private float _u = 1, _lasts = 1, _around;
    private PlaneCamera _from;
    private Aircraft? _fromTarget;
    private Vector3 _fromOff;
    private bool _set;
    private float _pastOld, _pastNew;
    private float? _turns; // How far it turns on the way to the next one.

    public void Go(Aircraft? target, PlaneView view, bool cut = false)
    {
        if (target == Target && view == View && _set) return;
        cut |= !_set;
        var (same, into) = (target == Target, view == PlaneView.Cockpit);
        if (!same)
        {
            // It gets out of the one before first, and is on its way to the other one meanwhile.
            _left = !cut && _ride is { Done: > 0 } old ? old : null;
            _left?.Go(false, WayOut);
            _ride = null;
        }
        (_wantSees, _wantSeesUp, _wantSeesNear) = (0, 0, 1);
        if (into && target is not null)
        {
            _ride ??= new(target);
            if (cut) _ride.Be(true); else if (same) _ride.Go(true, WayIn);
        }
        else if (cut) _ride = null; else _ride?.Go(false, WayOut);
        var outside = into ? same && _set ? _outside : PlaneView.Chase : view;
        var stays = same && outside == _outside && _set;
        // From the seat nobody sees it go to another side.
        var unseen = same && _ride is { Done: > 0.9f };
        var far = target is null || Target is null ? 9 : Vector3.Distance(target.P, _outer.Eye);
        var before = Target;
        (Target, View, _outside, _set) = (target, view, outside, true);
        if (target is not null) Task.Run(() => CabinWay.Of(target.Frame)); // Before it is wanted, as the first one takes a moment.
        if (stays) return;
        (_turns, _pastOld, _pastNew) = (null, 0, 0);
        (_from, _fromTarget, _fromOff) = (_outer, before, before is null ? default : _outer.Eye - before.P);
        (_u, _lasts) = (cut || unseen ? 1 : 0, Math.Clamp(1.6f + far * 0.32f, 1.8f, 5.2f));
        (_turn, _up, _zoom, _wantTurn, _wantUp, _wantZoom, _around) = (0, 0, 1, 0, 0, 1, 0);
    }

    /// <summary>Goes around what is shown, and nearer or further. In radians, and as a share: less than 1 is nearer.</summary>
    public void Push(float turn, float up, float zoom = 1)
    {
        if (View == PlaneView.Cockpit && Target is not null)
        {
            _wantSees += turn;
            _wantSeesUp = Math.Clamp(_wantSeesUp + up, -1.0f, 1.4f);
            _wantSeesNear = Math.Clamp(_wantSeesNear * zoom, 0.6f, 1.6f);
            return;
        }
        _wantTurn += turn;
        _wantUp = Math.Clamp(_wantUp + up, -1.4f, 1.4f);
        _wantZoom = Math.Clamp(_wantZoom * zoom, 0.35f, 3.2f);
    }

    private float _rush, _rushLasts = 1, _rushes;
    /// <summary>Swings around and sees more to the sides for a moment, as if it took off.</summary>
    /// <param name="turn">How far it goes around, in radians.</param>
    public void Rush(float seconds, float turn) => (_rush, _rushLasts, _rushes) = (1, seconds, turn);

    /// <summary>What somebody did with the mouse or the stick wears off.</summary>
    public void Rest() => (_wantTurn, _wantUp, _wantZoom, _wantSees, _wantSeesUp, _wantSeesNear) = (0, 0, 1, 0, 0, 1);

    public PlaneCamera Step(double t, double gone, float free)
    {
        var c = Next(t, gone, free);
        Watch(c, gone);
        return c;
    }

    // ---- For the log: whether the way of the camera is as even as that of the aircraft ----

    private Vector3 _eye;
    private double _pace, _held, _min = 9, _max;
    private int _steps, _leaps, _leapt, _all;
    private Vector2 _spotWas;
    private float _bigWas;
    private void Watch(PlaneCamera c, double gone)
    {
        var v = gone > 0 ? Vector3.Distance(c.Eye, _eye) / gone : 0;
        _eye = c.Eye;
        // After a leap it begins anew, or that one step would make all after it seem uneven.
        if (Over is { } over && over.Leaps != _leapt) { _leapt = over.Leaps; _all++; _held = 0; _pace = 0; return; }
        // Only while it flies along with one and nobody turns it.
        _held = Target is { Seen: 1 } && _u >= 1 && _left is null && _ride is null or { Rests: true } && _sees == _wantSees && _seesUp == _wantSeesUp && _rush == 0 && _turn == _wantTurn && _up == _wantUp && _zoom == _wantZoom && Spot == _spotWas && Big == _bigWas ? _held + gone : 0;
        (_spotWas, _bigWas) = (Spot, Big);
        if (_held < 1 || v <= 0) { _pace = v; return; }
        _steps++;
        if (Math.Abs(v / _pace - 1) > 0.08) _leaps++;
        var real = Target!.Plane.Knots * VibeCast.Core.Plane.KmPerNauticalMile / 3600 / Unit;
        if (real > 0.004) (_min, _max) = (Math.Min(_min, v / real), Math.Max(_max, v / real));
        _pace += (v - _pace) * Math.Min(1, gone * 6);
    }
    /// <summary>Kilometres in one measure of the picture.</summary>
    public float Unit = 1;
    /// <summary>Over whose land it flies.</summary>
    public Airspace? Over;
    public string? Said()
    {
        var said = (_all == 0 ? "" : $"; {_all} times everything was somewhere else at once, as nobody had looked for long") + (_steps < 60 ? "" : FormattableString.Invariant($"; the camera flew at {_min * 100:0} to {_max * 100:0} % of the reported speed, {_leaps} of {_steps} steps uneven"));
        (_steps, _leaps, _all, _min, _max) = (0, 0, 0, 9, 0);
        return said.Length > 0 ? said : null;
    }

    private PlaneCamera Next(double t, double gone, float free)
    {
        var g = (float)gone;
        if (Target is { Gone: true, Seen: < 0.05f }) Go(null, View);
        var soft = 1 - MathF.Exp(-g * 7);
        _turn += (_wantTurn - _turn) * soft; _up += (_wantUp - _up) * soft; _zoom += (_wantZoom - _zoom) * soft;
        _sees += (_wantSees - _sees) * soft; _seesUp += (_wantSeesUp - _seesUp) * soft; _seesNear += (_wantSeesNear - _seesNear) * soft;
        // It leaves for the next one when it is well out of the cockpit of the one before.
        if (_left is not { Done: > 0.3f }) _u = Math.Min(1, _u + g / _lasts);
        // Into the next one as soon as it is close to it and out of the one before.
        if (_ride is { In: false } next && View == PlaneView.Cockpit && _left is null && _u > 0.74f) next.Go(true, WayIn);
        _left?.Step(g); _ride?.Step(g);
        if (_left is { Rests: true }) _left = null;
        if (_ride is { Rests: true, In: false } && View != PlaneView.Cockpit) _ride = null;
        var wide = 1f;
        if (_rush > 0)
        {
            var was = Smooth(_rush);
            _rush = Math.Max(0, _rush - g / _rushLasts);
            _around += (was - Smooth(_rush)) * _rushes;
            wide = 1 - 0.30f * MathF.Pow(MathF.Sin(MathF.PI * _rush), 2);
        }
        _around += g * Orbits;
        _rises = 1 - MathF.Exp(-g * 1.4f);
        Near = Math.Clamp(Near + (Target is null ? -g : g) / 2.2f, 0, 1);
        var to = Target is { } s ? Along(s) : Pushed(Far(t, free));
        if (wide != 1) to = new(to.Eye, to.Ahead, to.Lean, to.Lens * wide);
        _outer = _u >= 1 ? to : Flown(to);
        return Now = _left is { } l ? Within(l, _outer) : _ride is { } r ? Within(r, _outer) : _outer;
    }

    /// <summary>On the way from what it showed before.</summary>
    private PlaneCamera Flown(PlaneCamera to)
    {
        // It turns to where it goes first, and then gets there. What it leaves behind flies on meanwhile.
        var go = Smooth(_u);
        var look = Smooth(Math.Min(1, _u * 1.45f));
        var eye0 = _fromTarget is { Seen: > 0 } w ? w.P + _fromOff : _from.Eye;
        var eye = Vector3.Lerp(eye0, to.Eye, go);
        if (_fromTarget is { Seen: > 0 } old && old != Target) eye += Around(old, eye0, to.Eye, go, 2.6f, ref _pastOld);
        if (Target is { } goal && _fromTarget != goal) eye += Around(goal, eye0, to.Eye, go, 5.5f, ref _pastNew);
        var ahead = to;
        if (Target is { } aim && Vector3.Distance(eye, aim.P) > 0.05f) ahead = PlaneCamera.At(eye, aim.P, Vector2.Lerp(new(0, 0.5f), Spot, go), to.Lean, to.Lens);
        // Always around to the same side, also when that is right behind it and passes from one side to the other meanwhile.
        static (float Turn, float Up) Way(Vector3 v) => (MathF.Atan2(v.X, v.Z), MathF.Asin(Math.Clamp(v.Y, -1, 1)));
        var (a, b) = (Way(_from.Ahead), Way(ahead.Ahead));
        var turn = MathF.IEEERemainder(b.Turn - a.Turn, MathF.Tau);
        if (_turns is { } was) turn += MathF.Tau * MathF.Round((was - turn) / MathF.Tau);
        _turns = turn;
        return new(eye, PlaneCamera.Way(a.Turn + turn * look, float.Lerp(a.Up, b.Up, look)), float.Lerp(_from.Lean, to.Lean, look), float.Lerp(_from.Lens, to.Lens, look));
    }

    /// <summary>How far it has to go out of the straight line, so that it doesn't fly through the aircraft that it leaves or goes to.</summary>
    /// <param name="side">The side on which it goes past, which stays the same all the way.</param>
    private static Vector3 Around(Aircraft s, Vector3 a, Vector3 b, float go, float wide, ref float side)
    {
        var line = b - a;
        var length = line.Length();
        if (length < 0.01f) return default;
        var near = Vector3.Dot(s.P - a, line) / (length * length); // Where it comes closest to it.
        if (near is <= 0 or >= 1) return default;
        var away = a + line * near - s.P;
        // Beside it and a little above. Right over it the camera would have to turn around on the spot.
        var across = Vector3.Cross(Vector3.UnitY, line);
        if (across.LengthSquared() < 1e-6f) return default;
        across = Vector3.Normalize(across);
        if (side == 0) side = Vector3.Dot(away, across) < 0 ? -1 : 1;
        var room = s.Half * wide - Vector3.Dot(away, across) * side;
        if (room <= 0) return default;
        var on = Ease(go / near) * (1 - Ease((go - near) / Math.Min(s.Half * wide * 3.5f / length, 1 - near)));
        return (across * side + Vector3.UnitY * 0.3f) * room * on * Ease(near * 5) * Ease((1 - near) * 5);
    }

    /// <summary>
    /// On the way into the cockpit: along the aircraft and in through the window beside the pilot, with the eyes on the panel, and in the seat up to the horizon.
    /// </summary>
    /// <param name="outer">The camera outside. It is this one before the way begins.</param>
    private PlaneCamera Within(Ride r, PlaneCamera outer)
    {
        var (s, w) = (r.Of, r.Done);
        if (w <= 0) { r.Clear = 0; return outer; }
        var way = CabinWay.Of(s.Frame);
        var (x, y, z) = ThemePainter.Axes(s.Heading, PlaneScene.Climb(s), s.Bank);
        var unit = s.Half / ((float)s.Frame.Length / 2);
        Vector3 World(Vector3 v) => s.P + (x * v.X + y * v.Y + z * v.Z) * unit;
        // The way the eyes look in the seat. The room stays as it is on the page, and the world leans.
        var (st, ct) = MathF.SinCos(_sees); var (su, cu) = MathF.SinCos(Math.Clamp(-0.20f + _seesUp, -1.2f, 1.2f));
        var (ahead, over) = ((x * ct + z * st) * cu + y * su, y * cu - (x * ct + z * st) * su);
        var lens = 0.74f / Math.Clamp(_seesNear, 0.6f, 1.6f);
        if (w >= 1) { r.Clear = 1; return Upright(World(way.Seat), ahead, over, lens); }

        var off = (outer.Eye - s.P) / unit;
        var from = new Vector3(Vector3.Dot(off, x), Vector3.Dot(off, y), Vector3.Dot(off, z));
        if (r.Side == 0 || w > 0.97f) r.Side = from.Z < 0 ? -1 : 1; // The window that is nearer. In the seat both are as near.
        var at = way.At(w, from, r.Side);
        var eye = World(at);
        // One can look in from close by.
        var window = way.Window; window.Z *= r.Side;
        r.Clear = MathF.Abs(at.Z) < way.Window.Z ? 1 : 1 - Ease((Vector3.Distance(at, window) / way.Long - 2.5f) / 11);
        // First from the whole aircraft to its cockpit, then to the horizon. It leans into its turn a little.
        var (a, b) = (Smooth(Math.Clamp(w / 0.5f, 0, 1)), Smooth(Math.Clamp((w - 0.74f) / 0.26f, 0, 1)));
        // Until then the aircraft stays where it is on the page, unless the camera outside looks at another one.
        var before = outer.Ahead;
        var leaves = s == Target ? 1 : 1 - Ease(_u / 0.25f);
        if (outer.Spot(s.P) is { } spot && 1 - Ease((Math.Max(MathF.Abs(spot.X), MathF.Abs(spot.Y - 0.5f)) - 0.4f) / 0.4f) is > 0 and var near && Vector3.Distance(eye, s.P) > 0.01f)
            before = Toward(before, PlaneCamera.At(eye, s.P, spot, outer.Lean, outer.Lens).Ahead, near * leaves);
        var (look, up) = (Toward(before, Vector3.Normalize(World(way.Panel) - eye), a), Vector3.Lerp(outer.Up, y, a));
        var tilt = MathF.Sin(MathF.PI * Math.Clamp(w / 0.8f, 0, 1)); tilt *= tilt * 0.13f * r.Side;
        var right = Vector3.Normalize(Vector3.Cross(up, look));
        up += right * tilt;
        (look, up) = (Toward(look, ahead, b), Vector3.Lerp(up, over, b));
        return Upright(eye, look, up, outer.Lens * MathF.Pow(lens / outer.Lens, Ease((w - 0.25f) / 0.65f)));
    }

    private static float Ease(float u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }
    /// <summary>A camera whose upper edge is there, as far as it can be.</summary>
    private static PlaneCamera Upright(Vector3 eye, Vector3 ahead, Vector3 up, float lens)
    {
        var plain = new PlaneCamera(eye, ahead);
        return new(eye, ahead, MathF.Atan2(-Vector3.Dot(up, plain.Right), Vector3.Dot(up, plain.Up)), lens);
    }
    /// <summary>From one direction to another, evenly.</summary>
    private static Vector3 Toward(Vector3 a, Vector3 b, float u)
    {
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1, 1));
        if (angle < 0.0005f) return b;
        var (s, k) = (MathF.Sin((1 - u) * angle), MathF.Sin(u * angle));
        var v = a * s + b * k;
        return v.LengthSquared() < 1e-8f ? a : Vector3.Normalize(v);
    }

    private static float Smooth(float u) => u * u * u * (u * (u * 6 - 15) + 10);

    private PlaneCamera Pushed(PlaneCamera c)
    {
        if (_turn == 0 && _up == 0 && _zoom == 1) return c;
        // From afar it goes around the middle of what there is.
        var (s, k) = MathF.SinCos(_turn);
        Vector3 Turned(Vector3 v) => new(v.X * k + v.Z * s, v.Y, v.Z * k - v.X * s);
        var eye = Turned(c.Eye) * (0.4f + 0.6f * _zoom);
        eye.Y = Math.Clamp(c.Eye.Y * _zoom + _up * 6, 2.2f, 14);
        var a = Turned(c.Ahead);
        return new(eye, new(a.X, a.Y - (eye.Y - c.Eye.Y) * 0.075f, a.Z), 0, c.Lens);
    }

    private PlaneCamera Along(Aircraft s)
    {
        var (turn, up, more) = _outside switch
        {
            PlaneView.Side => (MathF.PI * 0.53f, 0.07f, 1f), PlaneView.Front => (0.50f, 0.13f, 1.05f), PlaneView.Top => (MathF.PI * 0.93f, 1.10f, 0.92f), PlaneView.Below => (MathF.PI * 0.78f, -0.42f, 1f),
            _ => (MathF.PI * 0.84f, 0.24f, 1f),
        };
        turn += s.Heading + _turn + _around;
        up = Math.Clamp(up + _up, -1.35f, 1.35f);
        // It is larger from afar, see Size, so how far away the camera has to be follows from both.
        var big = Big * more / _zoom;
        var grows = 0.0088f * MathF.Sqrt(s.Half / 0.05f);
        var far = s.Half * PlaneCamera.Usual / Math.Max(big - grows * PlaneCamera.Usual, 0.012f);
        var eye = s.P + PlaneCamera.Way(turn, up) * far;
        eye.Y = Math.Max(eye.Y, Above(eye));
        return PlaneCamera.At(eye, s.P, Spot, _outside is PlaneView.Chase ? s.Bank * 0.45f : 0);
    }

    private float _rises, _above;
    /// <summary>
    /// How low the camera may go there. Mountains of the land that is made up begin away from the middle, see raised() in planes.hlsl. Over the true land it
    /// looks around itself, and goes up before a ridge comes instead of right at it.
    /// </summary>
    private float Above(Vector3 p)
    {
        if (Over is not { Land: not null } over) return _above = Ground(p);
        var here = over.Ground(p.X, p.Z);
        var most = here;
        for (var i = 0; i < 8; i++) { var (s, c) = MathF.SinCos(i * MathF.PI / 4); most = Math.Max(most, over.Ground(p.X + s * 0.45f, p.Z + c * 0.45f)); }
        _above += (Math.Max(0.30f, most + 0.10f) - _above) * _rises;
        return Math.Max(_above, here + 0.05f);
    }
    private static float Ground(Vector3 p)
    {
        var r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
        return 0.30f + 2.0f * Math.Clamp((r - 12) / 6, 0, 1);
    }
}

/// <summary>Makes what the graphics card draws out of the planes: themselves, their trails, and mist that rushes past.</summary>
internal static class PlaneScene
{
    /// <summary>How far its nose points up, in radians.</summary>
    public static float Climb(Aircraft s) => Math.Clamp((float)s.Course.Climb / 9000, -0.25f, 0.25f);

    /// <summary>What is particular about one of them.</summary>
    /// <param name="Seen">How much of it is to be seen.</param>
    /// <param name="Line">It has a line down to the ground.</param>
    internal readonly record struct Part(float Seen, bool Line = false);

    /// <summary>Puts them into the list, those far away first, and says how many things there are to draw.</summary>
    public static int Fill(Vector4[] things, Airspace air, PlaneDirector director, double t, Func<Aircraft, Vector3, Part>? part = null)
    {
        var count = 0;
        void Add(Vector4 a, Vector4 b, Vector4 c, Vector4 d)
        {
            if (count == ThemePainter.MostThings) return;
            (things[count * 4], things[count * 4 + 1], things[count * 4 + 2], things[count * 4 + 3]) = (a, b, c, d);
            count++;
        }
        var cam = director.Now;
        if (director.Target is { } near) Mist(Add, near, cam, t, director.Near * Math.Clamp(director.Arrived * 2 - 1, 0, 1));
        foreach (var s in air.All.OrderByDescending(s => Vector3.DistanceSquared(s.P, cam.Eye)))
        {
            var far = Vector3.Distance(s.P, cam.Eye);
            var size = s.Size(far);
            // One that the camera flies through steps aside, but not the one it goes into. That one is as large as it is by then, or its cockpit would not fit into it.
            var (within, clear, awake) = director.Within(s);
            if (within > 0) { var u = Math.Clamp(within / 0.45f, 0, 1); size += (s.Half - size) * u * u * (3 - 2 * u); }
            var seen = s.Seen * (within > 0 || s == director.Target ? 1 : Math.Clamp((far - size * 1.2f) / size, 0, 1));
            if (seen <= 0.004f) continue;
            var how = part?.Invoke(s, s.P) ?? new(1);
            seen *= how.Seen;
            var way = s.Way;
            var climb = Climb(s);
            var high = Math.Clamp(((float)s.Plane.Feet - 24000) / 9000, 0, 1);
            if (s.Jet && high > 0)
            {
                // They begin behind the engines, and are as long in the air whoever looks from where.
                var tail = s.P - way * size * 0.75f - Vector3.UnitY * size * 0.06f;
                Add(new(tail, Math.Min(size * 0.16f, 0.030f)), new(tail - way * (float)(s.Plane.Knots / 430) * (0.6f + 2.4f * high), 0), new(0.9f, 0.95f, 1, 0.62f * high), new(0, seen, s.Plane.Hex.Sum(c => c) % 17 * 0.13f, 1));
            }
            if (how.Line) Add(new(s.P, 0.004f + far * 0.0006f), new(s.P.X, air.Ground(s.P.X, s.P.Z), s.P.Z, 0), new(0.55f, 0.85f, 1, 0.55f), new(0, s.Seen, 0, 2));
            Add(new(s.P, size), new(s.Heading, climb, s.Bank, s.Frame.Number), new(s.Livery, s == director.Target ? 1 : 0, clear, awake), new(0, seen, s.Plane.Hex.Sum(c => c) % 17 * 0.13f, 0));
        }
        return count;
    }

    /// <summary>Thin mist in the air around a plane, without which it would seem to stand still high over the land.</summary>
    private static void Mist(Action<Vector4, Vector4, Vector4, Vector4> add, Aircraft s, PlaneCamera cam, double t, float much)
    {
        if (much <= 0 || s.P.Y < 0.35f) return;
        var way = s.Way;
        var side = new Vector3(way.Z, 0, -way.X);
        var one = s.Half;
        for (var i = 0; i < 9; i++)
        {
            var lasts = 3.4 + i % 3 * 0.9;
            var u = t / lasts + i * 0.37;
            var n = Math.Floor(u);
            var f = (float)(u - n);
            float Chance(int k) { var x = Math.Sin((n * 13.7 + i * 57.1 + k * 91.3) * 12.9898) * 43758.5453; return (float)(x - Math.Floor(x)); }
            // Around the plane, and none right through it.
            var angle = Chance(1) * MathF.Tau;
            var off = one * (2.2f + 6 * Chance(2));
            var p = s.P + side * MathF.Cos(angle) * off + Vector3.UnitY * MathF.Sin(angle) * off * 0.7f + way * one * (13 - 34 * f);
            var length = one * (3.5f + 4 * Chance(3));
            add(new(p, one * (0.25f + 0.5f * Chance(4))), new(p - way * length, 0), new(1, 1, 1, 0.13f), new(0, much * Math.Clamp(Math.Min(f, 1 - f) * 6, 0, 1), i * 0.21f + (float)(n % 50) * 0.02f, 3));
        }
    }
}
