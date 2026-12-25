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

    // What somebody does with the mouse or the stick. It stays until they choose another view.
    private float _turn, _up, _zoom = 1, _wantTurn, _wantUp, _wantZoom = 1;
    private float _u = 1, _lasts = 1, _around;
    private PlaneCamera _from;
    private Aircraft? _fromTarget;
    private Vector3 _fromOff;
    private bool _set;

    public void Go(Aircraft? target, PlaneView view, bool cut = false)
    {
        if (target == Target && view == View && _set) return;
        var far = target is null || Target is null ? 9 : Vector3.Distance(target.P, Now.Eye);
        (_from, _fromTarget) = (Now, Target);
        _fromOff = Target is { } was ? Now.Eye - was.P : default;
        (Target, View) = (target, view);
        (_u, _lasts) = (cut || !_set ? 1 : 0, Math.Clamp(1.6f + far * 0.32f, 1.8f, 5.2f));
        (_turn, _up, _zoom, _wantTurn, _wantUp, _wantZoom, _around, _set) = (0, 0, 1, 0, 0, 1, 0, true);
    }

    /// <summary>Goes around what is shown, and nearer or further. In radians, and as a share: less than 1 is nearer.</summary>
    public void Push(float turn, float up, float zoom = 1)
    {
        _wantTurn += turn;
        _wantUp = Math.Clamp(_wantUp + up, -1.4f, 1.4f);
        _wantZoom = Math.Clamp(_wantZoom * zoom, 0.35f, 3.2f);
    }

    private float _rush, _rushLasts = 1, _rushes;
    /// <summary>Swings around and sees more to the sides for a moment, as if it took off.</summary>
    /// <param name="turn">How far it goes around, in radians.</param>
    public void Rush(float seconds, float turn) => (_rush, _rushLasts, _rushes) = (1, seconds, turn);

    /// <summary>What somebody did with the mouse or the stick wears off.</summary>
    public void Rest() => (_wantTurn, _wantUp, _wantZoom) = (0, 0, 1);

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
        _held = Target is { Seen: 1 } && _u >= 1 && _rush == 0 && _turn == _wantTurn && _up == _wantUp && _zoom == _wantZoom && Spot == _spotWas && Big == _bigWas ? _held + gone : 0;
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
        _u = Math.Min(1, _u + g / _lasts);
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
        if (_u >= 1) return Now = to;
        // It turns to where it goes first, and then gets there. What it leaves behind flies on meanwhile.
        var go = Smooth(_u);
        var look = Smooth(Math.Min(1, _u * 1.45f));
        var eye0 = _fromTarget is { Seen: > 0 } w ? w.P + _fromOff : _from.Eye;
        var eye = Vector3.Lerp(eye0, to.Eye, go);
        var ahead = to;
        if (Target is { } aim && View != PlaneView.Cockpit && Vector3.Distance(eye, aim.P) > 0.05f) ahead = PlaneCamera.At(eye, aim.P, Vector2.Lerp(new(0, 0.5f), Spot, go), to.Lean, to.Lens);
        var c = PlaneCamera.Between(new(eye, _from.Ahead, _from.Lean, _from.Lens), new(eye, ahead.Ahead, to.Lean, to.Lens), look);
        return Now = c;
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
        if (View == PlaneView.Cockpit)
        {
            // In the seat between the pilots. The room stays as it is on the page, and the world leans.
            var (x, y, z) = ThemePainter.Axes(s.Heading, PlaneScene.Climb(s), s.Bank);
            var seat = CabinMesh.Seat(s.Frame) * (s.Half / ((float)s.Frame.Length / 2));
            var (st, ct) = MathF.SinCos(_turn); var (su, cu) = MathF.SinCos(Math.Clamp(-0.20f + _up, -1.2f, 1.2f));
            var ahead = (x * ct + z * st) * cu + y * su; var over = y * cu - (x * ct + z * st) * su;
            var plain = new PlaneCamera(s.P, ahead);
            return new(s.P + x * seat.X + y * seat.Y + z * seat.Z, ahead, MathF.Atan2(-Vector3.Dot(over, plain.Right), Vector3.Dot(over, plain.Up)), 0.74f / Math.Clamp(_zoom, 0.6f, 1.6f));
        }
        var (turn, up, more) = View switch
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
        return PlaneCamera.At(eye, s.P, Spot, View is PlaneView.Chase ? s.Bank * 0.45f : 0);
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
            // Nobody sees the plane they sit in, and one the camera flies through steps aside.
            var seat = s == director.Target && director.View == PlaneView.Cockpit ? Math.Clamp((director.Arrived - 0.90f) / 0.08f, 0, 1) : 0;
            if (seat > 0) size = s.Half;
            var seen = seat > 0 ? s.Seen * seat : s.Seen * (s == director.Target && director.View == PlaneView.Cockpit ? Math.Clamp((far - size * 1.3f) / (size * 1.5f), 0, 1) : s == director.Target ? 1 : Math.Clamp((far - size * 1.2f) / size, 0, 1));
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
            Add(new(s.P, size), new(s.Heading, climb, s.Bank, s.Frame.Number), new(s.Livery, s == director.Target ? 1 : 0, seat > 0 ? 1 : 0, 0), new(0, seen, s.Plane.Hex.Sum(c => c) % 17 * 0.13f, 0));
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
