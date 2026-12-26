using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The words that lie over the picture.</summary>
internal enum StoreText { Plate, Aside, Hints, Show }

/// <summary>
/// Walks through the store and draws it, on a thread of its own. The page says which box is chosen, and this one goes there. It draws only while something
/// moves: nothing in the store does by itself.
/// </summary>
internal sealed class StoreScene : IDisposable
{
    private const float EyeHigh = 1.58f, Lens = 0.4245f; // Half of what is seen at a distance of 1: 46 degrees from top to bottom.
    private readonly nint _window;
    private readonly StorePlan _plan;
    private readonly StorePosterLoad _load;
    private readonly Action<string> _log;
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _orders = [];
    private readonly AutoResetEvent _wake = new(false);
    private readonly StorePictures _pictures;
    private readonly StoreCase[] _base;
    private readonly StorePeople _people;
    private double _lived;
    private bool _crowd; // Somebody is in the picture.
    private StorePainter? _painter;
    private StoreBuilding _building = null!;
    private StoreLight _light = null!;
    private StorePainting[] _signs = [];
    private readonly byte[]?[] _posters = new byte[]?[StoreBuilding.Posters];
    private volatile bool _end, _visible;

    /// <summary>The first picture is there. It can't go on.</summary>
    public event Action? Opened, Broken;
    /// <summary>Somebody begins to walk freely, or goes on with something else. The number says how often <see cref="Go"/> had been asked for by then.</summary>
    public event Action<StoreBy, int>? Walked;
    /// <summary>The box they look at while they walk, or -1, and the same number.</summary>
    public event Action<int, int>? Aimed;
    private readonly StoreLegs _legs;
    private readonly StoreFloor _floor;

    public StoreScene(nint window, StorePlan plan, StorePosterLoad load, StoreLegs legs, Action<string> log)
    {
        (_window, _plan, _load, _legs, _log) = (window, plan, load, legs, log);
        _floor = new(plan);
        legs.Woken += () => _wake.Set();
        _pictures = new(plan, load);
        _pictures.Came += () => _wake.Set();
        _base = [.. plan.Places.Select((_, i) => Base(i))];
        _people = new(plan, _floor);
        (_at, _yaw) = (plan.Door, MathF.PI);
        _thread = new Thread(Run) { IsBackground = true, Name = "Store", Priority = ThreadPriority.AboveNormal };
    }

    public void Start() => _thread.Start();
    private void Order(Action a) { _orders.Enqueue(a); _wake.Set(); }

    // ---- What the page asks for ----

    public bool Visible { set { _visible = value; _wake.Set(); } }
    /// <summary>Goes to this box, and from now on from box to box.</summary>
    public void Go(int place) => Order(() =>
    {
        _goes++;
        (_focus, _aimed, _lead) = (place, false, null);
        if (_free) (_free, _loose, _went) = (false, true, StorePose.Square(_toYaw ?? _yaw));
        if (_in >= 0.75f) Walk();
    });
    /// <summary>One comes in through the door, and walks freely from the beginning.</summary>
    public void Enter() => Order(() => { _focus = 0; Loosen(); _aimed = false; _lead = new(new(_plan.Entry, 0, _plan.Door.Z - 1.2f), MathF.PI, -0.03f); _comes = true; });
    /// <summary>From now on one walks freely, from where one stands. Whoever stood before a shelf turns away from it, to where there is more of the store.</summary>
    public void Stroll() => Order(() =>
    {
        var turns = !_free && _focus >= 0 && _way.Count > 0;
        Loosen();
        if (!turns) return;
        var f = _plan.Faces[_plan.Places[_focus].Face];
        var way = _floor.Free(_at, f.Along) >= _floor.Free(_at, -f.Along) ? f.Along : -f.Along;
        // On in the same direction as before, while there is anything left that way.
        var before = new Vector3(MathF.Sin(_went), 0, MathF.Cos(_went));
        if (Vector3.Dot(before, -way) > 0.9f && _floor.Free(_at, -way) >= 1.5f) way = -way;
        _toYaw = StorePose.Square(MathF.Atan2(way.X, way.Z));
    });
    /// <summary>Turns a quarter to the right, or to the left with less than 0.</summary>
    public void Quarter(int by) => Order(() => { if (!_free) Loosen(); (_lead, _level) = (null, true); _toYaw = StorePose.Square(_toYaw ?? _yaw) - by * MathF.PI / 2; });
    /// <summary>Where one looks when a turn that has begun is over.</summary>
    public float Heading => _heading;
    private volatile float _heading = MathF.PI;
    private float? _toYaw;
    private float _went = MathF.PI; // The direction one walked in before one stepped up to a shelf.
    private bool _comes;
    /// <summary>Somebody who goes straight on with the arrows has come to a shelf.</summary>
    public event Action<int>? Met;
    /// <summary>Goes along with somebody else: to where they stand, and looks where they look.</summary>
    public void Lead(StorePose to) => Order(() => { if (!_free) Loosen(); _lead = to; });
    /// <summary>Where one stands and looks now. From any thread.</summary>
    public StorePose Pose { get { lock (_poseLock) return _pose; } }
    private StorePose _pose;
    private readonly Lock _poseLock = new();
    /// <summary>Takes this box in the hand, or puts it back. It has to be the chosen one, or one in reach.</summary>
    public void Take(bool on, int place, bool still = false) => Order(() =>
    {
        _puts = false;
        if (on) { _focus = place; _aimed = _free; }
        if (on) { if (_held != _focus) { _back = 0; for (var i = 0; i < 3; i++) _painter?.Held(i, null); } _held = _focus; (_turn, _turned, _turnSpeed) = (0, 0, 0); }
        if (_taken != on && !still) Toys.Video(on ? "take" : "back", 0.45, 0.32f);
        _taken = on;
    });
    /// <summary>Turns the one in the hand by so many half turns.</summary>
    public void Turn(int by) => Order(() => _turn += by * MathF.PI);
    /// <summary>The large pictures of the box in the hand, when they are painted: its front, back and side.</summary>
    /// <param name="tone">The colour of its sides.</param>
    public void Dress(int place, StorePainting? front, StorePainting? back, StorePainting? side, Vector3? tone = null) => Order(() =>
    {
        if (_held != place || _painter is null) return;
        if (tone is { } t) _base[place].Tint = new(t, 0);
        if (front is not null) { _painter.Held(0, _painter.Sheet(front.Pixels, front.Width, front.Height, true)); _front = true; }
        if (back is not null) _painter.Held(1, _painter.Sheet(back.Pixels, back.Width, back.Height, true));
        if (side is not null) _painter.Held(2, _painter.Sheet(side.Pixels, side.Width, side.Height, true));
        _fresh = true;
    });
    /// <summary>These others are in the store now.</summary>
    public void Invite(IReadOnlyList<StorePerson> all) => Order(() => _people.Invite(all, (of, words) => Order(() => _people.Name(of, words))));
    public void Say(StoreText where, StorePainting? words) => Order(() => { _words[(int)where] = words; _sheets[(int)where]?.Dispose(); _sheets[(int)where] = null; _fresh = true; });

    /// <summary>Where the box in the hand is on the picture, in parts of it. Null when there is none.</summary>
    public System.Windows.Rect? Held()
    {
        var (view, _, hand) = _shown;
        if (hand.W <= 0.5f) return null;
        var c = Vector4.Transform(new Vector4(hand.X, hand.Y, hand.Z, 1), view);
        var f = _plan.Formats[Math.Max(0, _held)];
        var top = Vector4.Transform(new Vector4(hand.X, hand.Y + f.High / 2, hand.Z, 1), view);
        var h = Math.Abs(top.Y / top.W - c.Y / c.W);
        var w = h * f.Wide / f.High / _aspect;
        return new(0.5 + (c.X / c.W - w) / 2, 0.5 - (c.Y / c.W + h) / 2, w, h);
    }
    /// <summary>Which box is there on the picture. -1 for none, and -2 for the one in the hand.</summary>
    public int Hit(float x, float y)
    {
        var (view, eye, hand) = _shown;
        if (hand.W > 0.5f)
        {
            var c = Vector4.Transform(new Vector4(hand.X, hand.Y, hand.Z, 1), view);
            var f = _plan.Formats[Math.Max(0, _held)];
            var top = Vector4.Transform(new Vector4(hand.X, hand.Y + f.High / 2, hand.Z, 1), view);
            var h = Math.Abs(top.Y / top.W - c.Y / c.W);
            return Math.Abs(y - c.Y / c.W) < h && Math.Abs(x - c.X / c.W) < h * f.Wide / f.High / _aspect ? -2 : -1;
        }
        if (!Matrix4x4.Invert(view, out var back)) return -1;
        var far = Vector4.Transform(new Vector4(x, y, 0.01f, 1), back);
        var way = Vector3.Normalize(new Vector3(far.X, far.Y, far.Z) / far.W - eye);
        var (best, at) = (float.MaxValue, -1);
        for (var i = 0; i < _plan.Places.Count; i++)
        {
            var face = _plan.Faces[_plan.Places[i].Face];
            var down = Vector3.Dot(way, face.Out);
            if (down >= -0.02f) continue;
            var middle = _plan.Middle(_plan.Places[i]);
            var t = Vector3.Dot(middle - eye, face.Out) / down;
            if (t <= 0 || t > best || t > 14) continue;
            var p = eye + way * t - middle;
            if (Math.Abs(p.Y) < StorePlan.Rise / 2 && Math.Abs(Vector3.Dot(p, face.Along)) < StorePlan.Pitch / 2) (best, at) = (t, i);
        }
        return at;
    }
    private (Matrix4x4 View, Vector3 Eye, Vector4 Hand) _shown;
    private float _aspect = 16f / 9;

    // ---- The viewing room ----

    /// <summary>From here on the picture of the television fills the window, and waits for the film. All is black now.</summary>
    public event Action? Whole, Black;
    /// <summary>Takes the box to the viewing room and puts the film into its player.</summary>
    public void Show(StoreShowing s) => Order(() =>
    {
        (_show, _showFor, _fades, _faded, _wholeSaid, _landed) = (new(_plan.Formats[s.Place].Medium, s.Guests.Count), s.Late, false, 0, false, 0);
        (_shows, _sat) = (s, false);
        (_backs, _dawns, _film, _airs, _seen1, _hurry, _filledSaid) = (s.Home, s.Home && s.Film is null, s.Film, 0, 0, false, false);
        _left = _show.Whole - s.Late;
        _painter?.Backdrop(null);
        _art = false;
    });
    /// <summary>The film has a picture. It plays on the television, and then the view moves in.</summary>
    public void Plays(StoreFilm film) => Order(() => { if (_show is null) { Filled?.Invoke(); return; } _film = film; Toys.Stop(); });
    /// <summary>Somebody doesn't want to wait until it fills the window.</summary>
    public void Hurry() => Order(() => _hurry = true);
    /// <summary>The film fills the window.</summary>
    public event Action? Filled;
    /// <summary>One waits in the dark before the room, or no more.</summary>
    public void Hold(bool on) => Order(() => _waits = on);
    /// <summary>How long it still is until the film can open.</summary>
    public float Left => _left;
    private volatile float _left;
    private StoreFilm? _film;
    private float _airs, _seen1;
    private bool _backs, _waits, _dawns, _puts, _hurry, _filledSaid;
    /// <summary>The picture for the menu of a disc.</summary>
    public void Backdrop(StorePainting art) => Order(() => { if (_show is null || _painter is null) return; _painter.Backdrop(_painter.Sheet(art.Pixels, art.Width, art.Height, true)); _art = true; });
    /// <summary>The film is there: the room gets dark, from wherever they are in it.</summary>
    public void Darken() => Order(() => _fades = true);
    /// <summary>Back in the store, where the box goes to its place.</summary>
    /// <param name="puts">One stands there with the box in the hand, and puts it back.</param>
    public void Return(bool puts) => Order(() =>
    {
        if (_show is null) return;
        (_backs, _waits, _dawns, _film) = (false, false, false, null);
        (_show, _shows, _taken, _in, _fades, _faded) = (null, null, false, 0, false, 0);
        _painter?.Backdrop(null);
        _room.Invite([]);
        if (puts && _held == _focus) (_taken, _puts, _hand, _handSpeed) = (true, true, 1, 0);
        _fresh = true;
    });
    /// <summary>Gets dark, for a page that comes over the store, or light again.</summary>
    public void Veil(bool on) => Order(() => _veils = on);
    private bool _veils;
    private float _veil;
    /// <summary>It draws, so there is somebody to put a film into its player.</summary>
    public bool Runs => _painter is not null && _visible;
    private StoreShow? _show;
    private StoreShowing? _shows;
    private float _showFor, _faded;
    private bool _fades, _wholeSaid, _art, _sat, _roomIn;
    private int _landed;
    private StoreRoom _room = null!;
    private Task<StoreLight>? _roomLight;

    /// <summary>One picture further. True while they are in the room, and not in the store.</summary>
    private bool Watches(float t)
    {
        if (_show is not { } show) return false;
        var was = _showFor;
        if (_backs) return Ends(show, t);
        // The room itself is made in the meantime.
        _showFor = (!_roomIn || _waits) && was < StoreShow.Leave ? Math.Min(StoreShow.Leave - 0.001f, was + t) : was + t;
        _left = show.Whole - _showFor;
        if (_fades && _faded < 1) { _faded = Math.Min(1, _faded + t / 0.28f); if (_faded >= 1) Black?.Invoke(); }
        if (!_wholeSaid && _showFor >= show.Whole) { _wholeSaid = true; Whole?.Invoke(); }
        var sit = StoreShow.Leave;
        var insert = sit + show.Sit;
        var watch = insert + show.Insert;
        void Cue(float at, string name, float loud) { if (was < at && _showFor >= at && !_fades) Toys.Video(name, 0.5, loud); }
        if (show.People == 0) for (var i = 0; i < 3; i++) Cue(sit + 0.25f + i * 0.42f, "step", 0.15f);
        Cue(insert + 0.05f, "take", 0.22f);
        switch (show.Medium)
        {
            case StoreMedium.Vhs: Cue(insert + 0.80f, "slide", 0.34f); Cue(insert + 2.10f, "tape", 0.55f); break;
            case StoreMedium.Clamshell: Cue(insert + 0.70f, "open", 0.42f); Cue(insert + 2.30f, "tape", 0.55f); break;
            default: Cue(insert + 0.70f, "open", 0.40f); Cue(insert + 0.95f, "tray", 0.36f); Cue(insert + 1.22f, "pop", 0.34f); Cue(insert + 2.24f, "disc", 0.34f); Cue(insert + 2.42f, "tray", 0.36f); Cue(insert + 3.05f, "spin", 0.45f); break;
        }
        Cue(watch + 0.45f, "on", 0.42f);
        Cue(watch + 0.62f, "lamp", 0.24f);
        if (_film is null) { if (show.Medium is StoreMedium.Vhs or StoreMedium.Clamshell) Cue(watch + 0.50f, "snow", 0.20f); else Cue(watch + 1.1f, "menu", 0.50f); }
        if (was < watch + 0.8f && _showFor >= watch + 0.8f) _room.Cheer("🎉");
        return _roomIn && _showFor >= StoreShow.Leave;
    }

    /// <summary>The way back from the film, one picture further.</summary>
    private bool Ends(StoreShow show, float t)
    {
        if (!_roomIn) return false;
        var was = _showFor;
        _showFor += t;
        if (_showFor >= show.Home - 0.22f) _fades = true;
        if (_fades && _faded < 1) { _faded = Math.Min(1, _faded + t / 0.22f); if (_faded >= 1) Black?.Invoke(); }
        void Cue(float at, string name, float loud) { if (was < at && _showFor >= at && !_fades) Toys.Video(name, 0.5, loud); }
        Cue(StoreShow.Lands + 0.06f, "lamp", 0.30f);
        switch (show.Medium)
        {
            case StoreMedium.Vhs: Cue(show.Undone(3.0f), "tape", 0.45f); Cue(show.Undone(1.35f), "slide", 0.30f); break;
            case StoreMedium.Clamshell: Cue(show.Undone(3.2f), "tape", 0.45f); Cue(show.Undone(0.80f), "open", 0.36f); break;
            default: Cue(show.Undone(3.1f), "tray", 0.36f); Cue(show.Undone(1.40f), "pop", 0.32f); Cue(show.Undone(0.80f), "open", 0.34f); break;
        }
        return true;
    }

    /// <summary>What plays on the television now.</summary>
    private StoreAir Air(StoreShow show, StoreAct act, float s, float t)
    {
        if (_film is not { } film) return default;
        var (shape, wide) = ((float)film.Shape, (float)film.Wide);
        if (_backs) return act == StoreAct.Over ? new(1 - Soft(s, StoreShow.Lands + 0.06f, StoreShow.Lands + 0.22f), 1 - Even(s / StoreShow.Lands), shape, wide) : default;
        if (act != StoreAct.Watch || s < 0.6f) return default;
        _seen1 = Math.Min(1, _seen1 + t / 0.16f);
        // First it only plays there. When somebody doesn't want to wait, it goes at once.
        if (_hurry && _airs < StoreShow.Stays) _airs = StoreShow.Stays;
        if (s >= 0.95f || _hurry) _airs += _hurry ? t * 5 : t;
        var into = Even((_airs - StoreShow.Stays) / StoreShow.Moves);
        return new(_seen1, into, shape, wide);
    }
    /// <summary>Sets off and arrives gently.</summary>
    private static float Even(float x) { x = Math.Clamp(x, 0, 1); return x * x * x * (x * (x * 6 - 15) + 10); }

    /// <summary>The room at this moment, into the picture.</summary>
    private void Draw(StorePainter painter, double now, int wide, int high, float t)
    {
        var show = _show!;
        var (act, s) = _backs ? show.Back(_showFor) : show.At(_showFor);
        if (!_sat) { _sat = true; _room.Invite(_shows!.Guests); }
        var landed = _room.Sit(now, act, s);
        for (; _landed < landed && act == StoreAct.Sit; _landed++) Toys.Video("sit", 0.35 + 0.3 * _landed / Math.Max(1, landed), 0.34f, 0.06);
        painter.People(_room.Shown, _room.Feet);
        var place = _shows!.Place;
        var box = _base[place];
        var (near, small, nearIn, smallIn) = _pictures.Of(place);
        box.Slots = new(near, small, nearIn, smallIn);
        if (_pictures.Tone(place) is { } tone) box.Tint = new(tone, 0);
        box.Tint.W = _front ? _back : 0;
        var air = Air(show, act, s, t);
        var m = _room.See(show, act, s, box, _plan.Formats[place], _aspect, Lens, new(box.Tint.X, box.Tint.Y, box.Tint.Z), _art, air);
        // Straight at the wall, and moved so that what one looks at is still in the middle.
        var ahead = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(m.To - m.Eye), -Vector3.UnitZ, m.Straight));
        var view = Matrix4x4.CreateLookAt(m.Eye, m.Eye + ahead, Vector3.UnitY) * Seen(_aspect);
        var middle = Vector4.Transform(new Vector4(m.To, 1), view);
        view *= Matrix4x4.Identity with { M41 = -middle.X / middle.W, M42 = -middle.Y / middle.W };
        if (_film is { } film)
        {
            var (at, half) = StoreRoom.Television(_plan.Formats[place].Tape);
            var (low, up) = (On(at - new Vector3(half, 0)), On(at + new Vector3(half, 0)));
            film.Put(new(low.X * wide, up.Y * high, (up.X - low.X) * wide, (low.Y - up.Y) * high), air.Seen * (1 - Soft(_faded)), _plan.Formats[place].Tape, wide, high);
            if (air.Into >= 1 && !_backs && !_filledSaid) { _filledSaid = true; Filled?.Invoke(); }
        }
        (float X, float Y) On(Vector3 p) { var c = Vector4.Transform(new Vector4(p, 1), view); return (0.5f + c.X / c.W / 2, 0.5f - c.Y / c.W / 2); }
        for (var i = 0; i < m.Cases.Count; i++) _cases[i] = m.Cases[i];
        _shown = (view, m.Eye, Vector4.Zero);
        _panels.Clear();
        var unit = high / 1080f;
        var light = Math.Clamp(1 - m.Black, 0, 1) * (1 - Soft(_faded)) * (_dawns ? Soft(_showFor / 0.35f) : 1);
        if (_sheets[(int)StoreText.Show] is { } words)
        {
            var seen = m.Words * light;
            _panels.Add(new(null, new(0, high * 0.55f, wide, high * 0.45f), 0.90f * seen, 1, Colour: new(0.004f, 0.002f, 0.004f)));
            _panels.Add(new(words, new(MathF.Round((wide - words.Width) / 2f), MathF.Round(high - 84 * unit - words.Height), words.Width, words.Height), seen));
        }
        _hinted = Math.Clamp(_hinted + (_backs || act < StoreAct.Watch ? t : -t) / 0.3f, 0, 1);
        if (_sheets[(int)StoreText.Hints] is { } hints)
        {
            var page = Math.Min(wide, high * 16f / 9);
            _panels.Add(new(hints, new(MathF.Round((wide + page) / 2 - 64 * unit - hints.Width), MathF.Round(high - 32 * unit - hints.Height), hints.Width, hints.Height), 0.8f * _hinted * light));
        }
        painter.Draw(new() { ViewProj = view, Eye = m.Eye, Time = (float)(now % 1000), Mood = new(0, 1.42f, light, 0), Cases = _cases.AsSpan(0, m.Cases.Count), Fine = m.Cases.Count, Place = 1, Glows = _room.Glows, Props = m.Props, Tv = m.Tv, Panels = _panels });
    }
    private float _hinted;
    private static Matrix4x4 Seen(float aspect) => new(1 / (Lens * aspect), 0, 0, 0, 0, 1 / Lens, 0, 0, 0, 0, 0, -1, 0, 0, 0.05f, 0);

    // ---- Walking ----

    private Vector3 _at, _speed;
    private float _yaw, _pitch, _yawSpeed, _pitchSpeed, _asideYaw, _asidePitch, _asideYawTo, _asidePitchTo;
    private List<Vector3> _way = [];
    private float _gone, _long, _pace;
    private bool _near;
    private int _focus = -1;
    private readonly Dictionary<int, float> _lifts = [];

    private void Walk()
    {
        var place = _plan.Places[_focus];
        var to = _plan.Before(place);
        // Along the same shelf, or a step away: straight there.
        _near = _loose ? Vector3.Distance(_at, to) < 3.2f && _floor.Clear(_at, to)
            : Vector3.Distance(_at, to) < 0.6f || Math.Abs(Vector3.Dot(to - _at, _plan.Faces[place.Face].Out)) < 0.5f && Vector3.Distance(_at, to) < 12 && Math.Abs(Vector3.Dot(Ahead(), _plan.Faces[place.Face].Out)) > 0.5f && Same(place.Face);
        _way = [_at, .. _near ? [to] : _loose ? _floor.Route(_at with { Y = 0 }, to) : _plan.Way(_at with { Y = 0 }, to)];
        (_gone, _long) = (0, 0);
        for (var i = 1; i < _way.Count; i++) _long += Vector3.Distance(_way[i - 1], _way[i]);
        (_asideYawTo, _asidePitchTo) = (0, 0);
        _face = place.Face;
    }
    private int _face = -1;

    // ---- Walking freely ----

    /// <summary>One walks freely. One has done so and is on the way back to a box. A box is in reach. Nobody has looked up or down since.</summary>
    private bool _free, _loose, _aimed, _level;
    private StorePose? _lead;
    private Vector2 _dragged;
    private int _goes, _sought = -1;
    private float _seeks;
    private StoreBy _by;
    private const float Pace = 2.1f, Quick = 4.2f, Steep = 1.05f;

    /// <summary>From going to boxes to walking freely, at the same speed and with the same view, so that nothing jumps.</summary>
    private void Loosen()
    {
        if (_free) return;
        (_free, _loose, _level, _by, _lead, _toYaw, _comes, _meets, _goesOn) = (true, false, true, StoreBy.None, null, null, false, 0, 0);
        (_yaw, _pitch) = (_yaw + _asideYaw * (1 - _hand), _pitch + _asidePitch * (1 - _hand));
        (_asideYaw, _asidePitch, _asideYawTo, _asidePitchTo) = (0, 0, 0, 0);
        (_way, _gone, _long, _pace, _dragged) = ([], 0, 0, 0, default);
        (_aimed, _sought) = (_focus >= 0 && _floor.Reach(_at + new Vector3(0, EyeHigh, 0), Ahead(), _focus) == _focus, _focus);
        _seeks = 0;
        Walked?.Invoke(StoreBy.None, _goes);
        Aimed?.Invoke(_aimed ? _focus : -1, _goes);
    }

    /// <summary>One picture further. Gives how much moves.</summary>
    private float Roam(in StoreStride s, float t)
    {
        if (s.Walks) { (_lead, _comes) = (null, false); if (!s.Straight || s.Look != default) _toYaw = null; if (s.By != _by) { _by = s.By; Walked?.Invoke(_by, _goes); } }
        var (sin, cos) = MathF.SinCos(_yaw);
        var (wish, turn, tilt, quick) = (Vector3.Zero, 0f, 0f, 9f);
        if (_lead is { } lead)
        {
            // Quick enough to stay with them, and around the shelves when they are somewhere else.
            var way = _floor.Route(_at, lead.At with { Y = 0 });
            var (left, last) = (0f, _at);
            foreach (var p in way) { left += Vector3.Distance(last with { Y = 0 }, p); last = p; }
            var to = way[0] - _at with { Y = 0 };
            if (left > 0.004f && to.Length() > 1e-4f) wish = Vector3.Normalize(to) * Math.Min(_comes ? 1.5f : 8, left * (_comes ? 1.8f : 5));
            quick = _comes ? 5 : 14;
            if (_comes && left < 0.02f) (_lead, _comes) = (null, false);
        }
        else if (!_taken)
        {
            var hurry = s.Hurry;
            if (s.Straight && s.Go.Y != 0)
            {
                // Along the axes of the building, and to the middle of the way. Whoever holds the button goes faster after a while.
                _toYaw ??= StorePose.Square(_yaw);
                _goesOn += t;
                hurry = Math.Max(hurry, 0.55f * Soft(_goesOn, 0.9f, 2.2f));
                (sin, cos) = MathF.SinCos(_toYaw.Value);
                var way = new Vector3(MathF.Round(sin), 0, MathF.Round(cos)) * MathF.Sign(s.Go.Y);
                var aside = _floor.Lane(_at, way) - _at;
                // A shelf that one has come to is what one wanted to see.
                _meets = aside.Length() < 0.12f && _floor.Front(_at, way, StoreFloor.Body + StoreFloor.View + 0.30f) >= 0 && Math.Abs(Around(_toYaw.Value - _yaw)) < 0.3f ? _meets + t : 0;
                if (_meets > 0.10f && s.Go.Y > 0) { _meets = -9; Met?.Invoke(_goes); }
                wish = way * Math.Abs(s.Go.Y) * (Pace + (Quick - Pace) * hurry) * (1 - 0.8f * Soft(Math.Abs(Around(_toYaw.Value - _yaw)), 0.3f, 1.2f)) + (aside.Length() < 0.01f ? default : aside * Math.Min(3, 1.3f / aside.Length()));
            }
            else
            {
                _goesOn = 0;
                wish = (new Vector3(-cos, 0, sin) * s.Go.X + new Vector3(sin, 0, cos) * s.Go.Y) * (Pace + (Quick - Pace) * hurry);
            }
            (turn, tilt) = (-s.Look.X * 2.4f, s.Look.Y * 1.5f);
            if (s.Look != default || s.Drag != default) _toYaw = null;
            if (s.Look.Y != 0 || s.Drag.Y != 0) _level = false;
            _dragged += s.Drag;
        }
        _speed += (wish - _speed) * (1 - MathF.Exp(-quick * t));
        if (wish == Vector3.Zero && _speed.LengthSquared() < 4e-5f) _speed = Vector3.Zero;
        if (_speed != Vector3.Zero)
        {
            var to = _floor.Slide(_at, _speed * t);
            // What a shelf has stopped doesn't go on afterwards.
            if (t > 0) _speed = (to - _at) / t;
            _at = to;
        }
        var moves = _speed.Length();

        if (_lead is { } eyes)
            moves += Spring(ref _yaw, ref _yawSpeed, _yaw + Around(eyes.Yaw - _yaw), 7, t) + Spring(ref _pitch, ref _pitchSpeed, eyes.Pitch, 7, t);
        else
        {
            var soft = 1 - MathF.Exp(-13 * t);
            (_yawSpeed, _pitchSpeed) = (_yawSpeed + (turn - _yawSpeed) * soft, _pitchSpeed + (tilt - _pitchSpeed) * soft);
            if (turn == 0 && Math.Abs(_yawSpeed) < 0.002f) _yawSpeed = 0;
            if (tilt == 0 && Math.Abs(_pitchSpeed) < 0.002f) _pitchSpeed = 0;
            // The mouse is followed almost at once, and still without steps.
            var now = _dragged * (1 - MathF.Exp(-40 * t));
            if (_dragged.LengthSquared() < 1e-8f) now = _dragged;
            _dragged -= now;
            if (_toYaw is { } aim) { _yawSpeed -= (turn - _yawSpeed) * soft; moves += Spring(ref _yaw, ref _yawSpeed, _yaw + Around(aim - _yaw), 6.5f, t); }
            else _yaw += _yawSpeed * t;
            (_yaw, _pitch) = (_yaw - now.X, _pitch + _pitchSpeed * t + now.Y);
            // Whoever only walks doesn't go on looking at the board that was chosen last.
            if (_level && (s.Go.Y != 0 || _toYaw is not null)) _pitch += (-0.10f - _pitch) * (1 - MathF.Exp(-2.4f * t));
            _pitch = Math.Clamp(_pitch, -Steep, Steep);
            moves += Math.Abs(_yawSpeed) + Math.Abs(_pitchSpeed) + _dragged.Length();
        }
        _yaw = Around(_yaw);

        if (_taken || _hand > 0.3f) return moves;
        // A box counts when one looks at it for a moment, and not each one that is passed.
        var there = _floor.Reach(_at + new Vector3(0, EyeHigh, 0), Ahead(), _aimed ? _focus : -1);
        if (there != _sought) (_sought, _seeks) = (there, 0);
        if (there == (_aimed ? _focus : -1)) return moves;
        _seeks += t;
        if (_seeks < 0.08f) return moves + 1;
        _aimed = there >= 0;
        if (_aimed) _focus = there;
        Aimed?.Invoke(there, _goes);
        return moves + 1;
    }
    private float _meets, _goesOn;
    private bool Same(int face) => _face == face;
    private Vector3 Ahead() => new(MathF.Sin(_yaw) * MathF.Cos(_pitch), MathF.Sin(_pitch), MathF.Cos(_yaw) * MathF.Cos(_pitch));

    private Vector3 Along(float s)
    {
        for (var i = 1; i < _way.Count; i++)
        {
            var d = Vector3.Distance(_way[i - 1], _way[i]);
            if (s <= d) return d < 1e-4f ? _way[i] : Vector3.Lerp(_way[i - 1], _way[i], s / d);
            s -= d;
        }
        return _way[^1];
    }

    /// <summary>Goes to a value without passing it, and says how far it still is.</summary>
    private static float Spring(ref float x, ref float v, float to, float quick, float t)
    {
        var (d, e) = (x - to, MathF.Exp(-quick * t));
        var k = (v + quick * d) * t;
        (x, v) = (to + (d + k) * e, (v - quick * k) * e);
        return Math.Abs(x - to) + Math.Abs(v) * 0.05f;
    }
    private static float Soft(float x, float from = 0, float to = 1) { x = Math.Clamp((x - from) / (to - from), 0, 1); return x * x * (3 - 2 * x); }
    private static float Around(float a) => a - MathF.Tau * MathF.Round(a / MathF.Tau);

    private float _hand, _handSpeed, _turn, _turned, _turnSpeed, _dark, _in, _back;
    private bool _taken, _front, _fresh;
    private int _held = -1;

    /// <summary>True while something moves.</summary>
    private bool Step(float t)
    {
        var moves = 0f;
        var stood = _at;
        var stride = _legs.Take(Environment.TickCount64);
        if (stride.Walks && !_taken && !_free) Loosen();
        if (_free) moves += Roam(stride, t);
        else if (_way.Count > 1)
        {
            var left = _long - _gone;
            var most = Math.Clamp(_long / 1.25f, 2.0f, 9f);
            var want = Math.Min(most, MathF.Sqrt(2 * most * 2.2f * Math.Max(0, left)));
            _pace = want < _pace ? want : Math.Min(want, _pace + most * 3.2f * t);
            _gone = Math.Min(_long, _gone + _pace * t);
            if (left < 0.002f) (_gone, _pace, _loose) = (_long, 0, false); else moves += 1;
            var to = Along(_gone);
            moves += Spring(ref _at.X, ref _speed.X, to.X, 11, t) + Spring(ref _at.Z, ref _speed.Z, to.Z, 11, t);

            var eye = _at + new Vector3(0, EyeHigh, 0);
            var middle = _plan.Middle(_plan.Places[_focus]);
            // High and low boards are looked at from a little up and down, so that as much of the shelf as possible is seen.
            var face = _plan.Faces[_plan.Places[_focus].Face];
            var aside = face.Along * (Vector3.Dot(middle - _plan.Before(_plan.Places[_focus]), face.Along) * -0.6f);
            var aim = middle with { Y = middle.Y * 0.62f + 1.08f * 0.38f } + aside - eye;
            var (yaw, pitch) = (MathF.Atan2(aim.X, aim.Z), MathF.Atan2(aim.Y, MathF.Sqrt(aim.X * aim.X + aim.Z * aim.Z)));
            if (!_near)
            {
                var ahead = Along(Math.Min(_long, _gone + 2.4f)) - _at;
                var k = Soft(left, 3.4f, 0.9f);
                if (ahead.Length() > 0.3f && k < 1) (yaw, pitch) = (MathF.Atan2(ahead.X, ahead.Z) is var a ? a + Around(yaw - a) * k : 0, pitch * k - 0.07f * (1 - k));
            }
            var goal = _yaw + Around(yaw - _yaw);
            moves += Spring(ref _yaw, ref _yawSpeed, goal, _near && !_loose ? 9 : 5.5f, t) + Spring(ref _pitch, ref _pitchSpeed, pitch, _near && !_loose ? 9 : 5.5f, t);
        }
        // Looking around with the right stick.
        var (sx, sy) = (stride.Look.X, stride.Look.Y);
        if (!_taken && !_free && (sx != 0 || sy != 0)) { _asideYawTo = Math.Clamp(_asideYawTo - sx * t * 1.9f, -2.6f, 2.6f); _asidePitchTo = Math.Clamp(_asidePitchTo + sy * t * 1.3f, -0.6f, 0.6f); moves++; }
        else if (_taken && sx != 0) { _turned += sx * t * 4; _turn = _turned; moves++; }
        var ease = 1 - MathF.Exp(-t * 11);
        (_asideYaw, _asidePitch) = (_asideYaw + (_asideYawTo - _asideYaw) * ease, _asidePitch + (_asidePitchTo - _asidePitch) * ease);
        moves += Math.Abs(_asideYawTo - _asideYaw) + Math.Abs(_asidePitchTo - _asidePitch);

        moves += Spring(ref _hand, ref _handSpeed, _taken ? 1 : 0, 8.5f, t) + Spring(ref _turned, ref _turnSpeed, _taken ? _turn : MathF.Tau * MathF.Round(_turned / MathF.Tau), 9, t);
        if (!_taken && _hand < 0.002f && _held >= 0) { (_hand, _handSpeed, _held, _front, _turned, _turnSpeed) = (0, 0, -1, false, 0, 0); for (var i = 0; i < 3; i++) _painter?.Held(i, null); }
        if (_front && _back < 1) { _back = Math.Min(1, _back + t / 0.25f); moves++; }
        _dark = Soft(_hand) * 0.86f;
        if (_in < 1)
        {
            // One stands in the door for a moment before one goes in.
            var was = _in;
            _in = Math.Min(1, _in + t / 0.8f);
            if (_puts && _in >= 0.55f) { (_puts, _taken) = (false, false); Toys.Video("back", 0.45, 0.32f); }
            if (was < 0.75f && _in >= 0.75f && _way.Count < 2 && !_free) Walk();
            moves++;
        }

        if (_veil != (_veils ? 1 : 0)) { _veil = Math.Clamp(_veil + (_veils ? t / 0.14f : -t / 0.26f), 0, 1); moves++; }

        if (_focus >= 0) _lifts.TryAdd(_focus, 0);
        foreach (var (place, lift) in _lifts.ToArray())
        {
            var to = place == _focus && (!_free || _aimed) ? 1f : 0;
            var now = lift + (to - lift) * (1 - MathF.Exp(-t * 14));
            moves += Math.Abs(to - now);
            if (to == 0 && now < 0.004f) _lifts.Remove(place); else _lifts[place] = now;
        }
        for (var i = 0; i < _seen.Length; i++)
        {
            var to = (StoreText)i switch { StoreText.Plate => _taken || _free && !_aimed ? 0f : 1, StoreText.Aside => _taken && _show is null ? 1 : 0, _ => 1 };
            _seen[i] = Math.Clamp(_seen[i] + (to > _seen[i] ? t / 0.28f : -t / 0.16f), 0, 1);
            moves += Math.Abs(to - _seen[i]);
        }
        moves += Tread(Vector3.Distance(stood, _at), t);
        _heading = _toYaw ?? _yaw;
        lock (_poseLock) _pose = new(_at, _yaw, _pitch);
        return moves > 0.0008f;
    }

    /// <summary>One's head goes a little up and down with each step, and the steps are heard.</summary>
    private float Tread(float gone, float t)
    {
        const float step = 0.74f;
        var speed = t > 0 ? gone / t : 0;
        _treads += (Soft(speed, 0.35f, 1.6f) * (_free || !_near ? 1 : 0.35f) - _treads) * (1 - MathF.Exp(-6 * t));
        var was = _trod;
        _trod += gone * (1 - 0.35f * Soft(speed, 2.5f, 7f)); // Longer steps for whoever hurries.
        if (MathF.Floor(was / step) != MathF.Floor(_trod / step) && _treads > 0.25f) Toys.Video("step", MathF.Floor(_trod / step) % 2 == 0 ? 0.42 : 0.58, 0.16f * _treads, 0.08);
        var lift = -0.013f * _treads * MathF.Cos(_trod / step * MathF.Tau);
        var sway = 0.007f * _treads * MathF.Sin(_trod / step * MathF.PI);
        var moved = Math.Abs(lift - _bob.Y) + Math.Abs(sway - _bob.X);
        _bob = new(sway, lift);
        return moved * 0.5f;
    }
    private float _trod, _treads;
    private Vector2 _bob;

    // ---- Boxes ----

    private StoreCase Base(int place)
    {
        var p = _plan.Places[place];
        var c = StoreWords.Sleeve(_plan.Sections[p.Section].Titles[p.Title].Id);
        static float L(byte v) => MathF.Pow(v / 255f, 2.2f);
        var box = new StoreCase { Slots = new(-1, -1, 0, 0), Tint = new(L(c.R), L(c.G), L(c.B), 0), More = new(0, 1, 0, 0) };
        box.Form(_plan.Formats[place], place % 251);
        box.Put(Stood(place, 0));
        return box;
    }

    /// <summary>A box on its board, leaning back a little. The chosen one comes forward.</summary>
    private Matrix4x4 Stood(int place, float lift)
    {
        var (p, format) = (_plan.Places[place], _plan.Formats[place]);
        var f = _plan.Faces[p.Face];
        const float lean = 0.07f;
        var (s, c) = MathF.SinCos(lean * (1 - lift));
        var (up, @out) = (Vector3.UnitY * c - f.Out * s, f.Out * c + Vector3.UnitY * s);
        // Nobody puts them back exactly as they were.
        var (askew, aside) = ((place * 73 % 17 - 8) * 0.0042f * (1 - lift), (place * 41 % 13 - 6) * 0.0007f);
        @out = Vector3.Normalize(@out + f.Along * askew);
        var at = f.At(p.Column) + new Vector3(0, StorePlan.BoardOf(p.Level) + format.High / 2 + 0.002f + 0.012f * lift, 0) + f.Along * aside + f.Out * (-0.045f + 0.090f * lift);
        return Axes(Vector3.Cross(up, @out), up, @out, at, 1 + 0.10f * lift);
    }
    private static Matrix4x4 Axes(Vector3 x, Vector3 y, Vector3 z, Vector3 at, float size) =>
        new(x.X * size, x.Y * size, x.Z * size, 0, y.X * size, y.Y * size, y.Z * size, 0, z.X * size, z.Y * size, z.Z * size, 0, at.X, at.Y, at.Z, 1);

    private readonly List<int> _wanted = [];
    private readonly List<(float Far, int Place)> _order = [];
    private StoreCase[] _cases = new StoreCase[StorePainter.Most];

    private int Boxes(in Matrix4x4 view, Vector3 eye, Vector3 ahead)
    {
        var many = 0;
        _order.Clear();
        _shades.Clear();
        for (var i = 0; i < _plan.Places.Count && many < _cases.Length - 1; i++)
        {
            if (i == _held) continue;
            var p = _plan.Places[i];
            var middle = _plan.Middle(p);
            var to = middle - eye;
            if (Vector3.Dot(to, _plan.Faces[p.Face].Out) > 0.05f || Vector3.Dot(to, ahead) < -0.1f) continue;
            var c = Vector4.Transform(new Vector4(middle, 1), view);
            var room = c.W + 0.35f;
            if (Math.Abs(c.X) > room || Math.Abs(c.Y) > room + 0.3f) continue;
            ref var box = ref _cases[many++];
            box = _base[i];
            var (near, far, nearIn, farIn) = _pictures.Of(i);
            box.Slots = new(near, far, nearIn, farIn);
            if (_pictures.Tone(i) is { } tone) box.Tint = new(Vector3.Lerp(new(box.Tint.X, box.Tint.Y, box.Tint.Z), tone, Math.Max(nearIn, farIn)), 0);
            if (to.LengthSquared() < 36) Shade(i);
            _order.Add((to.LengthSquared(), i));
            if (_lifts.TryGetValue(i, out var lift)) { box.Put(Stood(i, lift)); box.More.Y = 1 - 0.8f * lift; box.More.Z = lift; }
        }
        return many;
    }

    private readonly List<StoreGlow> _shades = [];
    /// <summary>The shadow of a box on its board.</summary>
    private void Shade(int place)
    {
        var (p, format) = (_plan.Places[place], _plan.Formats[place]);
        var f = _plan.Faces[p.Face];
        _shades.Add(new(f.At(p.Column) + new Vector3(0, StorePlan.BoardOf(p.Level) + 0.0012f, 0) + f.Out * -0.058f, f.Along * (format.Wide / 2 + 0.018f), f.Out * (format.Deep / 2 + 0.036f), new(0.62f)));
    }

    // ---- The thread ----

    private readonly StorePainting?[] _words = new StorePainting?[4];
    private readonly StoreSheet?[] _sheets = new StoreSheet?[4];
    private readonly float[] _seen = new float[4];

    private void Run()
    {
        var clock = Stopwatch.StartNew();
        try
        {
            // The light and the signs take a moment, so they are made beside each other.
            _building = new(_plan);
            var light = Task.Run(() => new StoreLight(_plan, _building));
            _room = new();
            _roomLight = Task.Run(() => new StoreLight(_room));
            var marks = StoreWords.Marks();
            Toys.ReadyForStore();
            var signs = Task.WhenAll(new[] { StoreWords.NameSign(), StoreWords.CounterSign() }.Concat(_plan.Sections.Select(s => StoreWords.Sign(s.Name, s.Kind))));
            _painter = new(_window);
            var made = clock.ElapsedMilliseconds;
            (_light, _signs) = (light.GetAwaiter().GetResult(), signs.GetAwaiter().GetResult());
            _log($"the store: {_plan.Places.Count} boxes, {_plan.Islands} shelves, {_light.Count.X * _light.Count.Y * _light.Count.Z} places of light, programs after {made} ms, all after {clock.ElapsedMilliseconds} ms");
            _marks = marks.GetAwaiter().GetResult();
            Hang();
            Fill();
            Loop(clock);
        }
        catch (Exception e) when (!Debugger.IsAttached) { _log($"the store stopped: {e}"); if (!_end) Broken?.Invoke(); }
        finally
        {
            _pictures.Dispose();
            foreach (var s in _sheets) s?.Dispose();
            _people.Forget();
            try { _painter?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        }
    }

    /// <summary>All that stays the same goes onto the graphics card.</summary>
    private void Fill()
    {
        _painter!.Take(0, _building.Mesh, _light, _building.Lamps);
        _painter.Signs(_signs.Length);
        _painter.Marks(_painter.Sheet(_marks.Pixels, _marks.Width, _marks.Height, true));
        for (var i = 0; i < _signs.Length; i++) _painter.Sign(i, StoreBlocks.Pack(_signs[i].Pixels, StorePainter.SignWide, StorePainter.SignHigh, StorePainter.SignLevels));
        for (var i = 0; i < _posters.Length; i++) if (_posters[i] is { } p) Poster(i, p);
    }
    private StorePainting _marks = null!;
    private void Poster(int slot, byte[] pixels) => _painter!.Poster(slot, StoreBlocks.Pack(pixels, StorePainter.PosterWide, StorePainter.PosterHigh, StorePainter.PosterLevels));

    /// <summary>Posters of films that are recommended or new go onto the walls.</summary>
    private void Hang()
    {
        var some = _plan.Sections.Where(s => s.Kind is StoreKind.Picks).Concat(_plan.Sections.Where(s => s.Kind == StoreKind.New)).Concat(_plan.Sections.Where(s => s.Kind == StoreKind.Aisle))
            .SelectMany(s => s.Titles).Where(t => t.Poster is not null).DistinctBy(t => t.Id).Take(StoreBuilding.Posters).ToList();
        for (var i = 0; i < StoreBuilding.Posters && some.Count > 0; i++)
        {
            var (slot, of) = (i, some[i % some.Count]);
            _ = Task.Run(async () =>
            {
                if (await _pictures.Fetch(of.Poster!, StorePainter.PosterWide, StorePainter.PosterHigh).ConfigureAwait(false) is not { } p) return;
                Order(() => { _posters[slot] = p; Poster(slot, p); _fresh = true; });
            });
        }
    }

    private float _scale = 1;
    private int _slow, _quick, _patience = 90;

    private void Loop(Stopwatch clock)
    {
        double Now() => clock.Elapsed.TotalSeconds;
        var (last, looked, hz, wantedAt) = (Now(), -10.0, 60.0, -1.0);
        var (still, opened, wanted) = (0, false, Vector3.One);
        var began = Now();
        var rests = false;
        while (!_end)
        {
            while (_orders.TryDequeue(out var o)) { o(); still = 0; }
            if (!_visible || _focus < 0)
            {
                if (!rests && opened) { _painter!.Rest(); rests = true; }
                _wake.WaitOne(200);
                last = Now();
                still = 0;
                continue;
            }
            // Nothing moves, so the picture stays as it is, and the graphics card rests. A controller is asked now and then, everything else wakes it.
            if (still > 3 && !_fresh)
            {
                _wake.WaitOne(25);
                last = Now();
                // The others go on where they are not seen.
                if (_people.Any) { Live(last); _crowd = Seen(); if (_crowd) { still = 0; continue; } }
                if (_orders.IsEmpty && !_pictures.Waiting && _legs.Idle(Environment.TickCount64)) continue;
                still = 0;
                continue;
            }
            var painter = _painter!;
            if (Now() - looked > 3) { looked = Now(); hz = Refresh(_window); }
            painter.Wait();
            var now = Now();
            // Whole refreshes, so that small differences of the clock don't show.
            var steps = Math.Max(1, Math.Round((now - last) * hz));
            if (opened && still == 0) { Drawn++; if (steps > 1) { Late++; Worst = Math.Max(Worst, now - last); } }
            last = now;
            var t = (float)Math.Min(steps / hz, 0.05);

            // The first shelves get their pictures while it is still dark.
            var ready = opened || _pictures.Ready is var (there, all) && all > 0 && there >= Math.Min(all, 90) && now - began > 0.15 || now - began > 1.4;
            var (moves, watches) = (false, false);
            if (ready)
            {
                if (!opened) { opened = true; _in = 0; _way = []; _log($"the store is open after {clock.ElapsedMilliseconds} ms"); Opened?.Invoke(); }
                watches = Watches(t);
                if (_show is not null) moves = true;
                if (!watches) moves |= Step(t);
                if (_back < 1 && _front && watches) _back = Math.Min(1, _back + t / 0.25f);
                if (!_roomIn && _in >= 1 && _roomLight!.IsCompleted) { _room.Fill(painter, _roomLight.GetAwaiter().GetResult()); _roomIn = true; }
            }
            if (_people.Any && opened) Live(now); else _lived = now;
            painter.People(_people.Shown, _people.Feet);
            moves |= _pictures.Give(painter, t, opened ? 5 : 60);
            for (var i = 0; i < _words.Length; i++) if (_sheets[i] is null && _words[i] is { } w) _sheets[i] = painter.Sheet(w.Pixels, w.Width, w.Height);

            if (rests) { rests = false; _slow = _quick = 0; }
            if (!painter.Fit(_scale)) { Lost(); continue; }
            var (wide, high) = painter.Size;
            _aspect = (float)wide / high;
            if (watches) { Draw(painter, now, wide, high, t); goto drawn; }
            var eye = _at + new Vector3(0, EyeHigh + _bob.Y, 0) + new Vector3(-MathF.Cos(_yaw), 0, MathF.Sin(_yaw)) * _bob.X;
            var (yaw, pitch) = (_yaw + _asideYaw * (1 - _hand), _pitch + _asidePitch * (1 - _hand));
            var ahead = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
            var right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY));
            var up = Vector3.Cross(right, ahead);
            var view = Matrix4x4.CreateLookAt(eye, eye + ahead, Vector3.UnitY) * Seen(_aspect);
            var many = Boxes(view, eye, ahead);
            var fine = many;
            // Which posters are needed changes only when one goes on.
            if (Vector3.DistanceSquared(wanted, _at + ahead * 0.4f) > 0.01f || now - wantedAt > 0.5 && moves)
            {
                (wanted, wantedAt) = (_at + ahead * 0.4f, now);
                _order.Sort((a, b) => a.Far.CompareTo(b.Far));
                _wanted.Clear();
                _wanted.AddRange(_people.Boxes.Select(b => b.Place));
                _wanted.AddRange(_order.Select(o => o.Place));
                // Those where one is going come first, so that they are there on arrival.
                if (opened && _long - _gone > 2) _wanted.InsertRange(0, Beside(_focus));
                if (!opened && _focus >= 0) _wanted.InsertRange(0, Beside(_focus));
                _pictures.Want(_wanted);
            }
            foreach (var (place, at) in _people.Boxes)
            {
                if (many >= _cases.Length - 1) break;
                ref var box = ref _cases[many++];
                box = _base[place];
                var (near, far, nearIn, farIn) = _pictures.Of(place);
                box.Slots = new(near, far, nearIn, farIn);
                if (_pictures.Tone(place) is { } tone) box.Tint = new(tone, 0);
                box.More = new(0, 0, 0.25f, 0);
                box.Put(at);
            }
            var hand = Vector4.Zero;
            if (_held >= 0) { many = Hold(many, eye, ahead, right, up, out hand); }
            _shown = (view, eye, hand);
#if DEBUG
            Trace?.Add((now, t, _at, yaw, pitch));
#endif

            var spot = _focus >= 0 ? _plan.Middle(_plan.Places[_focus]) : Vector3.Zero;
            painter.Draw(new() { ViewProj = view, Eye = eye, Time = (float)now, Mood = new(_dark, 1.42f, Lit, 0), Spot = new(spot, _lifts.GetValueOrDefault(_focus)), Cases = _cases.AsSpan(0, many), Fine = many - fine, Glows = _building.Glows, Shades = _shades, Panels = Panels(wide, high, view, eye) });
            moves |= _crowd;
        drawn:
            if (_shoot) { _shoot = false; _photo?.TrySetResult(painter.Photo()); }
            if (!painter.Present()) { Lost(); continue; }
            _fresh = false;
            still = moves || !ready || _in < 1 ? 0 : still + 1;
            Fits(painter.Took * hz / 1000);
        }
        _log($"the store: {Drawn} pictures at {hz:0} Hz, {Late} late, the worst {Worst * 1000:0} ms, the last took {_painter?.Took:0.0} ms at {_scale:0.00} of the size");
    }
    private void Live(double now) { _people.Step((float)Math.Clamp(now - _lived, 0, 0.1), _free && !_aimed ? -1 : _focus, _at); _lived = now; }
    /// <summary>One of the others is in the last picture, or has just come into it.</summary>
    private bool Seen()
    {
        var (view, _, _) = _shown;
        return _people.Shown.Any(p => Vector4.Transform(new Vector4(p.At.M41, 0.7f, p.At.M43, 1), view) is var c && c.W > 0.05f && Math.Abs(c.X) < c.W + 0.6f);
    }
    public long Drawn { get; private set; }
    public long Late { get; private set; }
    public double Worst { get; private set; }
#if DEBUG
    /// <summary>For checks: when each picture was, how much time it stood for, and from where one looked in it.</summary>
    internal List<(double At, float For, Vector3 Eye, float Yaw, float Pitch)>? Trace;
#endif
    public string Describe() => $"store: at {_at.X:0.00},{_at.Z:0.00} looking {_yaw:0.00},{_pitch:0.00}, {(_free ? $"walking by {_by}{(_lead is null ? "" : " led")}, in reach {(_aimed ? _focus : -1)}" : "at the shelves")}, box {_focus}, hand {_hand:0.00}, {Drawn} pictures, {Late} late, worst {Worst * 1000:0} ms, {_painter?.Took:0.00} ms each at {_scale:0.00}, posters {_pictures.Ready}, others: {_people.Describe()}{(_show is null ? "" : $", shows {_show.Medium} for {_showFor:0.0} of {_show.Whole:0.0} s to {_show.People}")}";

    private IEnumerable<int> Beside(int place)
    {
        var p = _plan.Places[place];
        return _plan.Places.Index().Where(o => o.Item.Face == p.Face && Math.Abs(o.Item.Column - p.Column) < 10).OrderBy(o => Math.Abs(o.Item.Column - p.Column)).Select(o => o.Index);
    }

    /// <summary>The box in the hand, on its way from the shelf or back to it.</summary>
    private int Hold(int many, Vector3 eye, Vector3 ahead, Vector3 right, Vector3 up, out Vector4 hand)
    {
        var p = _plan.Places[_held];
        var format = _plan.Formats[_held];
        var k = Soft(_hand);
        const float far = 0.45f;
        var narrow = Math.Min(_aspect, 16f / 9);
        var (from, @out) = (Stood(_held, 1), eye + ahead * far + right * (-Lens * far * narrow * 0.42f) + up * 0.008f);
        Matrix4x4.Decompose(from, out _, out var r0, out var at0);
        var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -_turned);
        var r1 = Quaternion.CreateFromRotationMatrix(Axes(right, up, -ahead, Vector3.Zero, 1));
        // First out of the shelf, then up to the eyes.
        var middle = at0 + _plan.Faces[p.Face].Out * 0.16f;
        var at = Vector3.Lerp(Vector3.Lerp(at0, middle, k), Vector3.Lerp(middle, @out, k), k);
        ref var box = ref _cases[many];
        box = _base[_held];
        var (near, small, nearIn, smallIn) = _pictures.Of(_held);
        box.Slots = new(near, small, nearIn, smallIn);
        if (_pictures.Tone(_held) is { } tone) box.Tint = new(tone, 0);
        box.Tint.W = _front ? _back : 0;
        box.More = new(0, 0, 1 - k, 1);
        box.Kind.W = k;
        box.Put(Matrix4x4.CreateScale(1 + 0.10f * (1 - k)) * Matrix4x4.CreateFromQuaternion(spin) * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(r0, r1, k)) * Matrix4x4.CreateTranslation(at));
        hand = new(at, k);
        return many + 1;
    }

    /// <summary>How much of the store is seen: it comes when one enters, and goes when one leaves for the viewing room.</summary>
    private float Lit => Soft(_in) * (_show is null ? 1 : _backs ? 0 : 1 - Soft(_showFor, 0, StoreShow.Leave)) * (1 - Soft(_veil)) * (1 - Soft(_fades ? _faded : 0));
    private readonly List<StorePanel> _panels = [];
    private List<StorePanel> Panels(int wide, int high, in Matrix4x4 view, Vector3 eye)
    {
        _panels.Clear();
        var unit = high / 1080f;
        _crowd = _people.Any && _people.Names(_painter!, _panels, view, eye, wide, high, unit, Lit * (1 - Soft(_hand)));
        // On a very wide screen the words stay in the middle, as on the pages.
        var page = Math.Min(wide, high * 16f / 9);
        var left = (wide - page) / 2;
        var seen = Lit;
        _panels.Add(new(null, new(0, high * 0.60f, wide, high * 0.40f), 0.93f * seen * (1 - 0.35f * _hand), 1, Colour: new(0.006f, 0.004f, 0.010f)));
        void Put(StoreText which, float x, float y) { if (_sheets[(int)which] is { } s) _panels.Add(new(s, new(MathF.Round(x), MathF.Round(y), s.Width, s.Height), Soft(_seen[(int)which]) * seen)); }
        Put(StoreText.Plate, left + 64 * unit, high - 236 * unit);
        Put(StoreText.Aside, left + page * 0.545f, high * 0.46f - StoreWords.AsideHigh / 2f * unit);
        if (_sheets[(int)StoreText.Hints] is { } hints) Put(StoreText.Hints, left + page - 64 * unit - hints.Width, high - 32 * unit - hints.Height);
        return _panels;
    }

    /// <summary>Draws fewer dots when the graphics card can't keep up, and more again when it can.</summary>
    /// <param name="took">In parts of the time that there is for a picture.</param>
    private void Fits(double took)
    {
        _slow = took > 0.85 ? _slow + 1 : 0;
        _quick = took < 0.45 ? _quick + 1 : 0;
        if (_slow > 8 && _scale > 0.45f) { _scale = Math.Max(0.45f, _scale * 0.84f); _patience = Math.Min(_patience * 2, 20000); (_slow, _quick) = (-6, 0); }
        else if (_quick > _patience && _scale < 1) { _scale = Math.Min(1, _scale / 0.84f); (_slow, _quick) = (-6, 0); }
    }

    private void Lost()
    {
        _log("the graphics card was lost, starting the store again");
        for (var i = 0; i < _sheets.Length; i++) { _sheets[i]?.Dispose(); _sheets[i] = null; }
        try { _painter?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        Thread.Sleep(300);
        _painter = new(_window);
        _pictures.Forget();
        _people.Forget();
        (_front, _roomIn, _art) = (false, false, false);
        Fill();
    }

    private volatile bool _shoot;
    private TaskCompletionSource<(byte[], int, int)>? _photo;
    /// <summary>What is on the window now, for checks.</summary>
    public Task<(byte[] Pixels, int Width, int Height)> Photo()
    {
        var p = new TaskCompletionSource<(byte[], int, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        Order(() => { _photo = p; _shoot = true; _fresh = true; });
        return p.Task;
    }

    private static double Refresh(nint window) => Displays.CurrentHz(Displays.Of(window).Device) is > 1 and var hz ? hz : 60;

    public void Dispose()
    {
        _end = true;
        _wake.Set();
        if (_thread.IsAlive) _thread.Join(3000); // Its window goes next.
    }
}
