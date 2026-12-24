using System.Numerics;

namespace VibeCast;

/// <summary>Where a poster is: its middle, its height, how it is turned in radians, and how solid it is. One that is not solid at all is not there.</summary>
internal struct Pose
{
    public Vector3 At;
    public float High, Yaw, Pitch, Roll, Solid;
    public Pose(Vector3 at, float high = 1, float yaw = 0, float pitch = 0, float roll = 0, float solid = 1) => (At, High, Yaw, Pitch, Roll, Solid) = (at, high, yaw, pitch, roll, solid);
}

/// <summary>How the space is seen: from where, looking at what, and how much the wall bends around whoever looks.</summary>
internal record struct Sight(Vector3 Eye, Vector3 Look, float Bend = 0, float Floor = -100, float Clear = 60);

/// <summary>The three colours of what is behind the posters.</summary>
internal record struct Mood(Vector3 Deep, Vector3 One, Vector3 Two);

/// <summary>A picture that the space needs, with how much it is needed.</summary>
internal readonly record struct Wanted(int Title, bool Large, float Weight);

/// <summary>
/// All posters and how they move. A way to browse says where each one belongs (<see cref="Arrange"/>), and they fly there from wherever they are. It knows
/// nothing of the graphics card. The page asks for things from its thread and <see cref="Step"/> runs on the one that draws, so both take turns with a lock.
/// </summary>
internal sealed class Space
{
    public const float Lens = 0.66f; // Half of what is seen from top to bottom, as a tangent, is this divided by two.
    private readonly int _most;
    private readonly Pose[] _from, _to, _now;
    /// <summary>How fast those move that glide, in the parts of a <see cref="Pose"/>.</summary>
    private readonly (Vector3 At, Vector3 Size, Vector3 Turn)[] _speed;
    private readonly bool[] _glides;
    private readonly float[] _begin, _lasts, _dark, _darkTo, _aura, _auraTo, _lift, _lifting;
    private readonly Vector3[] _colours;
    private readonly List<int> _lifted = [];
    private readonly List<(float Depth, int Title)> _seen = [];
    private float[] _depths = new float[4096];
    private int[] _order = new int[4096];
    private Sight _sight = new(new(0, 0, 6), default), _goal = new(new(0, 0, 6), default);
    private Mood _mood, _moodGoal;
    private Vector3 _eyeSpeed, _lookSpeed;
    private double _clock;
    private float _pace = 0.28f, _sheen = 1;
    private int _selected = -1;
    private Vector2 _pointer, _lean;

    public SpaceCard[] Cards { get; private set; } = new SpaceCard[4096];
    public int Count { get; private set; }
    public SpaceRoom Room;
    public List<Wanted> Wants { get; } = [];
    /// <summary>From a place in the space to the picture, for words that belong to something in it.</summary>
    public Matrix4x4 See { get; private set; } = Matrix4x4.Identity;
    public double Clock => _clock;
    /// <summary>Something still flies.</summary>
    public bool Moving { get; private set; }

    public Space(int most)
    {
        _most = most;
        (_from, _to, _now, _speed, _glides) = (new Pose[most], new Pose[most], new Pose[most], new (Vector3, Vector3, Vector3)[most], new bool[most]);
        (_begin, _lasts, _dark, _darkTo, _aura, _auraTo, _lift, _lifting, _colours) = (new float[most], new float[most], new float[most], new float[most], new float[most], new float[most], new float[most], new float[most], new Vector3[most]);
    }

    public void Colour(int title, Vector3 colour) => _colours[title] = colour;
    public Pose Of(int title) => _now[title];

    /// <summary>
    /// Everything flies to its new place. Those that are not in the list leave: they fall back and fade. How long each one waits before it sets off comes
    /// from <paramref name="wait"/>, in seconds, so that a wall can build up from its middle.
    /// With <paramref name="glide"/> they go on from the speed they have, for steps that may follow each other quickly, and nobody waits.
    /// </summary>
    public void Arrange(IReadOnlyDictionary<int, Pose> to, float lasts = 0.9f, Func<int, float>? wait = null, bool glide = false)
    {
        var now = (float)_clock;
        for (var i = 0; i < _most; i++)
        {
            var stays = to.TryGetValue(i, out var goal);
            if (!stays && _now[i].Solid <= 0.001f && _to[i].Solid <= 0) { _now[i] = _to[i] = default; continue; }
            _from[i] = _now[i];
            if (!stays)
            {
                goal = _now[i];
                goal.At += new Vector3(goal.At.X * 0.12f, goal.At.Y * 0.05f, -3.5f);
                goal.Solid = 0;
            }
            else if (_now[i].Solid <= 0.001f)
            {
                _from[i] = goal;
                _from[i].At += new Vector3(goal.At.X * 0.10f, -0.6f, -5);
                _from[i].Solid = 0;
            }
            if (_now[i].Solid <= 0.001f || !glide || !_glides[i]) _speed[i] = default;
            if (glide && _now[i].Solid <= 0.001f) { _from[i] = goal with { Solid = 0 }; _now[i] = _from[i]; }
            _glides[i] = glide;
            _to[i] = goal;
            _begin[i] = now + (stays && !glide ? wait?.Invoke(i) ?? 0 : 0);
            _lasts[i] = stays ? lasts : lasts * 0.6f;
        }
    }

    /// <summary>Only one poster goes somewhere else.</summary>
    public void Send(int title, Pose to, float lasts = 0.7f, float wait = 0)
    {
        _glides[title] = false;
        (_from[title], _to[title], _begin[title], _lasts[title]) = (_now[title], to, (float)_clock + wait, lasts);
    }

    /// <summary>Looks from somewhere else, and glides there. The pace is how many seconds most of the way takes.</summary>
    public void Look(Sight goal, float pace = 0.28f) => (_goal, _pace) = (goal, pace);
    public Sight Goal => _goal;
    /// <summary>At once, for the first picture.</summary>
    public void Jump(Sight to) { (_sight, _goal) = (to, to); (_eyeSpeed, _lookSpeed) = (default, default); }
    public void Tint(Mood mood, bool now = false) { _moodGoal = mood; if (now) _mood = mood; }

    /// <summary>The one in focus comes nearer, and its neighbours make room. -1 is none.</summary>
    public void Select(int title)
    {
        if (title == _selected) return;
        _selected = title;
        _sheen = 0;
        if (title >= 0 && !_lifted.Contains(title)) _lifted.Add(title);
    }
    public int Selected => _selected;

    /// <summary>How dark each one is, such as those that a choice left out.</summary>
    public void Darken(Func<int, float> how) { for (var i = 0; i < _most; i++) _darkTo[i] = how(i); }
    /// <summary>A light around some, such as those that were watched.</summary>
    public void Light(Func<int, float> how) { for (var i = 0; i < _most; i++) _auraTo[i] = how(i); }
    /// <summary>Where the pointer or the right stick is, from -1 to 1. The view leans a little that way.</summary>
    public void Point(Vector2 at) => _pointer = at;

    private static float Smooth(float t) => t <= 0 ? 0 : t >= 1 ? 1 : 1 - MathF.Pow(1 - t, 3.4f) * (1 + 2.4f * t * (1 - t) * 0.35f);

    /// <summary>A spring that never swings past its goal.</summary>
    public static Vector3 Glide(Vector3 at, Vector3 goal, ref Vector3 speed, float pace, float gone)
    {
        var w = 2 / MathF.Max(0.01f, pace);
        var x = w * gone;
        var decay = 1 / (1 + x + 0.48f * x * x + 0.235f * x * x * x);
        var off = at - goal;
        var temp = (speed + w * off) * gone;
        speed = (speed - w * temp) * decay;
        return goal + (off + temp) * decay;
    }

    private static float Glide(float at, float goal, ref float speed, float pace, float gone)
    {
        var v = new Vector3(speed, 0, 0);
        var to = Glide(new Vector3(at, 0, 0), new(goal, 0, 0), ref v, pace, gone).X;
        speed = v.X;
        return to;
    }

    /// <summary>Goes on by so many seconds, and works out what is seen. Pixels is the height of the picture.</summary>
    public void Step(float gone, float aspect, float pixels, IPictures pictures)
    {
        _clock += gone;
        var now = (float)_clock;
        gone = MathF.Min(gone, 0.25f);
        var near = 1 - MathF.Exp(-gone * 9);
        _lean = Vector2.Lerp(_lean, _pointer, 1 - MathF.Exp(-gone * 4));
        _sight.Eye = Glide(_sight.Eye, _goal.Eye, ref _eyeSpeed, _pace, gone);
        _sight.Look = Glide(_sight.Look, _goal.Look, ref _lookSpeed, _pace, gone);
        var slow = 1 - MathF.Exp(-gone * 3.2f);
        _sight.Bend += (_goal.Bend - _sight.Bend) * slow;
        _sight.Clear += (_goal.Clear - _sight.Clear) * slow;
        // A floor does not move up through the picture: it fades.
        var hasFloor = _goal.Floor > -50 && MathF.Abs(_goal.Floor - _sight.Floor) < 0.01f;
        _floor += ((hasFloor ? 1 : 0) - _floor) * slow;
        if (_floor < 0.02f) _sight.Floor = _goal.Floor;
        _mood = new(Vector3.Lerp(_mood.Deep, _moodGoal.Deep, slow), Vector3.Lerp(_mood.One, _moodGoal.One, slow), Vector3.Lerp(_mood.Two, _moodGoal.Two, slow));
        _sheen = MathF.Min(1, _sheen + gone / 0.9f);

        for (var k = _lifted.Count - 1; k >= 0; k--)
        {
            var i = _lifted[k];
            _lift[i] = Glide(_lift[i], i == _selected ? 1 : 0, ref _lifting[i], 0.2f, gone);
            if (i != _selected && _lift[i] < 0.0005f) { _lift[i] = _lifting[i] = 0; _lifted.RemoveAt(k); }
        }

        // It is never quite still, like something one stands in front of.
        var sway = new Vector3(MathF.Sin(now * 0.23f) * 0.05f + _lean.X * 0.22f, MathF.Sin(now * 0.31f) * 0.03f - _lean.Y * 0.14f, 0) * MathF.Min(2.5f, 0.25f + (_sight.Eye - _sight.Look).Length() * 0.12f);
        var eye = _sight.Eye + sway;
        var ahead = Vector3.Normalize(_sight.Look - eye);
        var bank = Math.Clamp(-MathF.CopySign(MathF.Max(0, MathF.Abs(_eyeSpeed.X) - 5), _eyeSpeed.X) * 0.0022f, -0.03f, 0.03f); // Only on a far flight: from one poster to the next the picture stays level.
        var up = Vector3.Normalize(new Vector3(MathF.Sin(bank), MathF.Cos(bank), 0));
        var view = Matrix4x4.CreateLookAt(eye, eye + ahead, up);
        See = view * Matrix4x4.CreatePerspective(0.1f * Lens * aspect, 0.1f * Lens, 0.1f, 400);
        var right = new Vector3(view.M11, view.M21, view.M31);
        var top = new Vector3(view.M12, view.M22, view.M32);

        _seen.Clear();
        Moving = false;
        for (var i = 0; i < _most; i++)
        {
            if (_to[i].Solid <= 0 && _from[i].Solid <= 0) continue;
            var t = (now - _begin[i]) / MathF.Max(0.001f, _lasts[i]);
            ref var p = ref _now[i];
            if (_glides[i] && t < 3)
            {
                Moving = true;
                var goal = _to[i];
                var pace = _lasts[i] * 0.55f;
                ref var v = ref _speed[i];
                p.At = Glide(p.At, goal.At, ref v.At, pace, gone);
                var size = Glide(new(p.High, p.Solid, 0), new(goal.High, goal.Solid, 0), ref v.Size, pace, gone);
                var turned = Glide(new(p.Yaw, p.Pitch, p.Roll), new(goal.Yaw, goal.Pitch, goal.Roll), ref v.Turn, pace, gone);
                (p.High, p.Solid, p.Yaw, p.Pitch, p.Roll) = (size.X, size.Y, turned.X, turned.Y, turned.Z);
            }
            else if (t >= 1)
            {
                p = _to[i];
                if (p.Solid <= 0) { _from[i] = _to[i] = p = default; continue; }
            }
            else
            {
                Moving = true;
                var (a, b) = (_from[i], _to[i]);
                var s = Smooth(t);
                p.At = Vector3.Lerp(a.At, b.At, s);
                // On the way it comes a little nearer, each on a path of its own.
                var way = (b.At - a.At).Length();
                var arc = MathF.Sin(MathF.PI * s) * MathF.Min(1.6f, way * 0.12f);
                p.At.Z += arc * (0.6f + 0.4f * MathF.Sin(i * 2.399f));
                p.At.Y += arc * 0.35f * MathF.Cos(i * 1.7f);
                p.High = a.High + (b.High - a.High) * s;
                p.Yaw = a.Yaw + (b.Yaw - a.Yaw) * s;
                p.Pitch = a.Pitch + (b.Pitch - a.Pitch) * s;
                p.Roll = a.Roll + (b.Roll - a.Roll) * s;
                p.Solid = a.Solid + (b.Solid - a.Solid) * MathF.Min(1, s * 1.15f);
            }
            _dark[i] += (_darkTo[i] - _dark[i]) * near;
            _aura[i] += (_auraTo[i] - _aura[i]) * near;
            if (p.Solid <= 0.004f) continue;
            var off = p.At - eye;
            var depth = Vector3.Dot(off, ahead);
            if (depth < 0.25f || depth > 220) continue;
            var half = depth * Lens * 0.5f + p.High * 1.2f;
            if (MathF.Abs(Vector3.Dot(off, top)) > half + (_sight.Floor > -50 ? 2 : 0) || MathF.Abs(Vector3.Dot(off, right)) > depth * Lens * 0.5f * aspect + p.High * 1.2f) continue;
            _seen.Add((depth, i));
        }

        var n = Math.Min(_seen.Count, SpaceCard.Most);
        if (_depths.Length < n) { var size = Math.Max(n, _depths.Length * 2); (_depths, _order, Cards) = (new float[size], new int[size], new SpaceCard[size]); }
        for (var k = 0; k < n; k++)
        {
            var (depth, i) = _seen[k];
            // What comes forward is drawn last.
            (_depths[k], _order[k]) = (-depth + _lift[i] * 1.5f, i);
        }
        Array.Sort(_depths, _order, 0, n);

        Wants.Clear();
        _shown.Clear();
        Count = n;
        for (var k = 0; k < n; k++)
        {
            var i = _order[k];
            var p = _now[i];
            var lift = _lift[i];
            // Each one that is lifted makes room by as much as it is lifted, also the last one while it goes back. So nothing jumps when the focus goes on.
            var aside = Vector3.Zero;
            foreach (var j in _lifted)
            {
                if (j == i) continue;
                var c = _now[j];
                var d = _now[i].At - c.At;
                var reach = c.High * 1.7f;
                var far = d.LengthSquared() / (reach * reach);
                if (far < 6 && far > 1e-5f) aside += Vector3.Normalize(new Vector3(d.X, d.Y * 0.6f, 0) + new Vector3(1e-4f, 0, 0)) * (c.High * 0.19f * _lift[j] * (MathF.Exp(-far * 1.15f) - 0.001f));
            }
            p.At += aside;
            if (_sight.Bend != 0)
            {
                var x = p.At.X - eye.X;
                p.At.Z += _sight.Bend * x * x;
                p.Yaw -= MathF.Atan(2 * _sight.Bend * x);
                p.At.X = eye.X + x * (1 - _sight.Bend * MathF.Abs(x) * 0.12f);
            }
            if (lift > 0)
            {
                var toEye = Vector3.Normalize(eye - p.At);
                var size = MathF.Max(1, p.High);
                p.At += toEye * lift * 0.42f * p.High / (size * size);
                p.High *= 1 + 0.22f * lift / (size * size);
                p.Yaw *= 1 - 0.75f * lift;
                p.Pitch *= 1 - 0.75f * lift;
                p.Roll *= 1 - lift;
                // The poster turns a little with the pointer.
                p.Yaw += _lean.X * 0.10f * lift + MathF.Sin(now * 0.9f) * 0.018f * lift;
                p.Pitch += _lean.Y * 0.06f * lift;
            }
            var tall = p.High / MathF.Max(0.3f, (p.At - eye).Length()) / Lens * pixels;
            var dark = _dark[i] * (1 - lift);
            var picture = pictures.Of(i);
            if (tall > 34 && p.Solid > 0.05f) Wants.Add(new(i, false, tall * (1 - dark * 0.6f) * (i == _selected ? 100 : 1)));
            if (tall > 250 && dark < 0.6f) Wants.Add(new(i, true, tall * (i == _selected ? 100 : 1)));
            _shown[i] = new(p.At, p.High);
            Cards[k] = new()
            {
                Place = new(p.At, p.High),
                Turn = new(p.Yaw, p.Pitch, p.Roll, p.Solid),
                Look = new(picture.Small, picture.Large, picture.SmallShows, picture.LargeShows),
                Tint = new(_colours[i], dark * 0.93f),
                More = new(MathF.Max(lift, _aura[i]), i == _selected ? _sheen : 1, dark * 0.5f, 0),
            };
        }
        Room = new()
        {
            See = See, Colour1 = new(_mood.Deep, 1), Colour2 = new(_mood.One, 1), Colour3 = new(_mood.Two, 1),
            Room1 = new(now, _sight.Floor, _floor, 0.05f), Room2 = new(eye, 1 / _sight.Clear), Room3 = new(ahead.X * 6, ahead.Y * 6, 1, 0),
        };
    }
    private float _floor;
    private readonly Dictionary<int, Vector4> _shown = [];
    /// <summary>Where a poster is drawn, with everything that moved it aside, and its height. Null when it is not in the picture.</summary>
    public Vector4? Shown(int title) => _shown.TryGetValue(title, out var at) ? at : null;

    /// <summary>The poster at a point of the picture, from 0 to 1 each, the nearest one, or -1.</summary>
    public int Hit(Vector2 at)
    {
        for (var k = Count - 1; k >= 0; k--)
        {
            var c = Cards[k];
            if (c.Turn.W < 0.4f || c.Tint.W > 0.8f) continue;
            var middle = new Vector3(c.Place.X, c.Place.Y, c.Place.Z);
            var side = new Vector3(MathF.Cos(c.Turn.X), 0, -MathF.Sin(c.Turn.X)) * c.Place.W / 3;
            if (On(See, middle - side) is not { } l || On(See, middle + side) is not { } r || On(See, middle + new Vector3(0, c.Place.W / 2, 0)) is not { } t || On(See, middle - new Vector3(0, c.Place.W / 2, 0)) is not { } b) continue;
            if (at.X >= Math.Min(l.X, r.X) && at.X <= Math.Max(l.X, r.X) && at.Y >= t.Y && at.Y <= b.Y) return _order[k];
        }
        return -1;
    }

    /// <summary>Where something is in the picture, from 0 to 1 each, or null when it is behind.</summary>
    public static Vector2? On(Matrix4x4 see, Vector3 at)
    {
        var p = Vector4.Transform(new Vector4(at, 1), see);
        return p.W <= 0.05f ? null : new(0.5f + p.X / p.W / 2, 0.5f - p.Y / p.W / 2);
    }
}

/// <summary>Which pictures are on the graphics card.</summary>
internal interface IPictures
{
    PictureSlots Of(int title);
}

/// <summary>In which slots the pictures of a title are, and how much of them shows, as they fade in.</summary>
internal record struct PictureSlots(int Small, int Large, float SmallShows, float LargeShows);
