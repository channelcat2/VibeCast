using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The words that lie over the picture.</summary>
internal enum CraneText { Plate, Hints, Score, Prize, Note, Count }

/// <summary>Lets the machines run and draws them, on a thread of its own. The page says which one is in front and whether one plays it.</summary>
/// <param name="legs">Collects what steers: a stick, keys, or the presses of a remote.</param>
internal sealed class CraneScene(nint window, IReadOnlyList<CraneKind> kinds, IReadOnlyList<CranePrize> prizes, bool pictured, float help, int first, bool plays, StoreLegs legs, Action<string> log) : IDisposable
{
    private readonly ConcurrentQueue<Action> _orders = [];
    private readonly AutoResetEvent _wake = new(false);
    private readonly CraneStand?[] _stands = new CraneStand?[kinds.Count];
    private readonly Dictionary<string, int> _slots = prizes.DistinctBy(p => p.Id).Take(CranePainter.Covers).Index().ToDictionary(p => p.Item.Id, p => p.Index);
    private readonly byte[][]?[] _covers = new byte[CranePainter.Covers][][];
    private readonly byte[][]?[] _wraps = new byte[CranePainter.Covers][][];
    private readonly Vector3?[] _tones = new Vector3?[CranePainter.Covers];
    private byte[][]? _kinds;
    private readonly byte[][]?[] _signs = new byte[CranePainter.Signs][][];
    private CranePainter? _painter;
    private Thread? _thread;
    private volatile bool _end, _visible;

    /// <summary>The first picture is there. It can't go on.</summary>
    public event Action? Opened, Broken;
    /// <summary>A try has begun, or is over, with what was won in it.</summary>
    public event Action? Began;
    public event Action<IReadOnlyList<CranePrize>>? Played;
    /// <summary>This prize is held up now, and it was seen long enough.</summary>
    public event Action<CranePrize>? Shows, Shown;
    /// <summary>The seconds that are left to steer, when there are few, or null.</summary>
    public event Action<int?>? Hurry;

    /// <summary>All tries are used up, and what was won in them has been shown.</summary>
    public event Action? Finished;
    /// <summary>There are more or fewer balls to drop.</summary>
    public event Action? Counts;
    public int? Tries { get; init; }
    /// <summary>How many balls or candies are left in this try, on a machine that has such.</summary>
    public int? Drops { get; private set; }
    private int _tried;
    private float _ends;

    public void Start() => (_thread = new Thread(Run) { IsBackground = true, Name = "Cranes", Priority = ThreadPriority.AboveNormal }).Start();
    private void Order(Action a) { _orders.Enqueue(a); _wake.Set(); }

    // ---- What the page asks for ----

    public bool Visible { set { _visible = value; _wake.Set(); } }
    /// <summary>Goes to this machine in the row.</summary>
    public void Go(int number) => Order(() => _at = number);
    /// <summary>Steps up to the machine, or back.</summary>
    public void Play(bool on) => Order(() => { _plays = on; _aimed = null; if (!on) _sideTo = 0; });
    /// <summary>The button.</summary>
    public void Press() => Order(() => { if (_shown is not null) _skip = true; else { _press = true; _pushed = 0.16f; } });
    /// <summary>Looks from the side, or from the front again.</summary>
    public void Side() => Order(() => _sideTo = _sideTo > 0.5f ? 0 : 1);
    /// <summary>Somebody of the staff puts the prizes back.</summary>
    public void Tidy() => Order(() => { if (Stand is { Game.Stage: CraneStage.Ready } s) { s.Game.Tidy(); Toys.Crane("home"); } });
    /// <summary>How the machines are set. Counts from the next try on.</summary>
    public CraneRules Rules { init => _rules = value; }
    public void Set(CraneRules rules, bool ring) => Order(() => { (_rules, _ring) = (rules, ring); foreach (var s in _stands) if (s is not null) s.Game.Rules = rules; });
    /// <summary>A circle shows where the claw comes down.</summary>
    public bool Ring { init => _ring = value; }
    private CraneRules _rules = new();
    private bool _ring;
    /// <summary>Whoever played is done with this machine: what was won is replaced.</summary>
    public void Restock() => Order(() => Stand?.Game.Restock());
    /// <summary>Nobody can play for now.</summary>
    public void Lock(bool on) => Order(() => _locked = on);
    /// <summary>The mouse points there, from -1 to 1: the claw goes to it.</summary>
    public void Point(float x, float y) => Order(() => { if (_plays) _aimed = new(x, y); });
    public void Cover(string id, byte[][] sizes) => Order(() => { if (_slots.TryGetValue(id, out var i)) { _covers[i] = sizes; _painter?.Cover(i, sizes); } });
    /// <summary>The back and the spine of its case, and the colour of the rest of it.</summary>
    public void Wrap(string id, byte[][] sizes, Vector3 tone) => Order(() => { if (_slots.TryGetValue(id, out var i)) { (_wraps[i], _tones[i]) = (sizes, tone); _painter?.Wrap(i, sizes); } });
    public void Say(CraneText where, StorePainting? words) => Order(() => { var i = (int)where; _seenTo[i] = words is null ? 0 : 1; if (words is null) return; _sheets[i]?.Dispose(); _sheets[i] = null; _words[i] = words; });

    /// <summary>Which machine is there on the picture, or -1.</summary>
    public int Hit(float x)
    {
        var view = _view;
        for (var i = 0; i < kinds.Count; i++)
        {
            var (a, b) = (Vector4.Transform(new Vector4(i * CraneCamera.Apart - 0.5f, 1.1f, 0.4f, 1), view), Vector4.Transform(new Vector4(i * CraneCamera.Apart + 0.5f, 1.1f, 0.4f, 1), view));
            if (a.W > 0 && b.W > 0 && x > a.X / a.W && x < b.X / b.W) return i;
        }
        return -1;
    }
    private Matrix4x4 _view = Matrix4x4.Identity;

    // ---- From the home page and back ----

    /// <summary>It begins where the picture behind the home page was made, and waits there for <see cref="Enter"/>.</summary>
    public bool FromHome { init => (_way, _wayTo, _in) = value ? (1, 1, 1) : (0, 0, 0); }
    /// <summary>The picture behind the home page, as it is now. <see cref="Covered"/> says when it is on the screen.</summary>
    public void Still(StorePainting picture, StorePainting near) => Order(() => { _painter?.Still(picture, near); (_stilled, _keeps, _tellsStill) = (true, true, true); });
    /// <summary>Goes from there to the machines.</summary>
    public void Enter() => Order(() => _wayTo = 0);
    /// <summary>Goes back to where that picture was made.</summary>
    public void Return() => Order(() => { if (_way <= 0) { _from = (_eye, _to); _stilled = false; } _wayTo = 1; (_plays, _shown) = (false, null); _paper.Clear(); });
    /// <summary>The picture of the home page is on the screen. One has come to where one was going.</summary>
    public event Action? Covered, Arrived;
    private float _way, _wayTo;
    private (Vector3 Eye, Vector3 To)? _from;
    // There is a picture for this way, and there was ever one.
    private bool _stilled, _keeps, _tellsStill;
    private float _beside; // How far one looks at the machine only.
    private const float WayTakes = 1.55f;

#if DEBUG
    /// <summary>Stands still so far on the way, from 0 at the machines to 1.</summary>
    internal void Stands(float at) => Order(() => { _still_ = at >= 0; if (_still_) _way = at; });
    private bool _still_;
#endif
    private void Walk(float t)
    {
#if DEBUG
        if (_still_) return;
#endif
        if (_way == _wayTo) return;
        // Without the picture one can't get there, only near.
        var most = _wayTo > 0 && !_stilled ? Math.Max(_way, 0.40f) : 1;
        _way = _wayTo > _way ? Math.Min(Math.Min(_way + t / WayTakes, _wayTo), most) : Math.Max(_way - t / WayTakes, _wayTo);
        if (_way != _wayTo) return;
        if (_way == 0) _from = null;
        Arrived?.Invoke();
    }
    private static float Softer(float x) => x * x * x * (x * (x * 6 - 15) + 10);

    // ---- Playing ----

    private int _at = first;
    private bool _plays = plays, _press, _locked;
    private float _side, _sideTo, _near, _pushed, _flash, _aimSeen;
    private Vector2? _aimed;
    private Vector2 _lean;
    private double _behind;
    private CraneStand? Stand => _stands[_at];

    // What was won: it is held up, one after the other.
    private readonly Queue<CraneThing> _won = [];
    private CraneThing? _shown;
    private float _shownFor;
    private bool _skip, _over;
    private readonly List<CranePrize> _due = [];

    /// <summary>What they want, in the way the picture is seen now.</summary>
    private Vector2 Steering(CraneGame game)
    {
        var s = legs.Take(Environment.TickCount64);
        var go = s.Go;
        if (s.By == StoreBy.Remote && go.Length() < 0.99f) go *= 0.5f; // One press is a small step.
        if (go != default) _aimed = null;
        else if (_aimed is { } p && Matrix4x4.Invert(_view, out var back))
        {
            // Where the pointer is on the prizes.
            var far = Vector4.Transform(new Vector4(p, 0.01f, 1), back);
            var way = new Vector3(far.X, far.Y, far.Z) / far.W - _eye;
            var high = Stand!.Floor + 0.10f * Stand.Scale;
            if (way.Y < -1e-4f)
            {
                var at = _eye + way * ((high - _eye.Y) / way.Y);
                var d = new Vector2((at.X - Stand.X) / Stand.Scale - game.Carriage.X, -(at.Z / Stand.Scale - game.Carriage.Z));
                var (from, to) = game.Room;
                if (game.Carriage.X <= from.X + 0.001f && d.X < 0 || game.Carriage.X >= to.X - 0.001f && d.X > 0) d.X = 0;
                if (game.Carriage.Z <= from.Y + 0.001f && d.Y > 0 || game.Carriage.Z >= to.Y - 0.001f && d.Y < 0) d.Y = 0;
                // The first moves of the mouse begin no try by themselves.
                if (game.Stage == CraneStage.Steering || d.Length() > 0.05f) go = d.Length() < 0.004f ? default : Vector2.Clamp(d * 9, new(-1), new(1));
            }
            return go;
        }
        return _sideTo > 0.5f ? new(go.Y, -go.X) : go;
    }

    private void Step(float t)
    {
        _pushed -= t;
        _flash = Math.Max(0, _flash - t / 1.6f);
        _behind += t;
        var steps = (int)(_behind * 120);
        _behind -= steps / 120.0;
        for (var i = 0; i < _stands.Length; i++)
        {
            if (_stands[i] is not { } s || Math.Abs(i - _at) > (_plays ? 0 : 1)) continue;
            var mine = i == _at && _plays && !_locked && _shown is null;
            var go = mine ? Steering(s.Game) : default;
            if (i == _at) _lean = s.Game.Stage is CraneStage.Steering or CraneStage.Ready ? go : default;
            for (var k = 0; k < steps; k++) { var was = s.Game.Stage; s.Game.Step(new(go, mine && _press)); if (mine) { _press = false; if (was == CraneStage.Ready && s.Game.Stage != was) { _over = false; Began?.Invoke(); } } }
            if (i == _at) Listen(s, t); else s.Game.Events.Clear();
        }
        if (steps > 0 && _locked) _press = false;
        Show(t);
        if (_ends > 0 && _shown is null && _won.Count == 0 && (_ends -= t) <= 0) Finished?.Invoke();
        var game = Stand?.Game;
        int? drops = game switch { TakoyakiGame b => b.Balls, SweetsGame c => c.Candy, _ => null };
        if (drops != Drops) { Drops = drops; Counts?.Invoke(); }
        var down = game?.Stage is CraneStage.Dropping or CraneStage.Closing or CraneStage.Lifting;
        Ease(ref _near, down ? 1 : 0, 2.6f, t);
        Ease(ref _beside, _plays ? 1 : 0, 4, t);
        if (!_plays && _beside < 0.01f) _beside = 0;
        Ease(ref _side, _plays ? _sideTo : 0, 6, t);
        Ease(ref _aimSeen, _ring && _plays && game?.Stage is CraneStage.Steering or CraneStage.Dropping ? 1 : 0, 9, t);
        int? left = _plays && game?.Left is <= 10 and var l ? (int)Math.Ceiling(l) : null;
        if (left != _left) { _left = left; Hurry?.Invoke(left); if (left is not null) Toys.Crane("tick", 0.5, 0.25f); }
        for (var i = 0; i < _seen.Length; i++) _seen[i] = Math.Clamp(_seen[i] + (_seenTo[i] > _seen[i] ? t / 0.22f : -t / 0.16f), 0, 1);
    }
    private int? _left;
    private static void Ease(ref float x, float to, float quick, float t) => x += (to - x) * (1 - MathF.Exp(-quick * t));

    /// <summary>What happened in the machine is heard, and what was won is celebrated.</summary>
    private void Listen(CraneStand stand, float t)
    {
        var g = stand.Game;
        var loud = _plays ? 1f : 0;
        double Side(Vector3 at) => 0.5 + at.X / g.Size.X * 0.6;
        _heard += t;
        _quiet = Math.Min(4, _quiet + t * 16);
        foreach (var e in g.Events)
            switch (e.Note)
            {
                case CraneNote.Start: Toys.Crane("start", 0.5, 0.35f * loud); break;
                case CraneNote.Drop: Toys.Crane("press", 0.6, 0.4f * loud); Toys.Crane("drop", Side(e.At), 0.28f * loud); break;
                case CraneNote.Grab: Toys.Crane("grab", Side(e.At), 0.40f * loud); break;
                case CraneNote.Open: Toys.Crane("open", Side(e.At), 0.36f * loud); break;
                case CraneNote.Home: Toys.Crane("home", Side(e.At), 0.22f * loud); break;
                case CraneNote.Special when g is TakoyakiGame: Toys.Crane(e.Hard > 1.5f ? "gold" : "blue", Side(e.At), 0.5f * loud); if (e.Hard > 1.5f) _flash = 0.6f; break;
                case CraneNote.Special: Toys.Crane($"candy-{Random.Shared.Next(3) + 1}", Side(e.At), 0.16f * loud, 0.05); break;
                case CraneNote.Hit when _plays && _quiet >= 1:
                    var what = e.Thing switch { null => "metal", { Toy: not null } => "soft", { Form: CraneForm.Capsule, Prize: null } => g is TakoyakiGame ? "ball" : "candy", { Form: CraneForm.Capsule } => "plastic", { Prize: null } => "candy", _ => "box" };
                    // Slow ones can't be heard, and what trembles or rolls is heard once and not all the time.
                    if (e.Hard < (what == "soft" ? 0.35f : 0.22f)) break;
                    if (e.Thing is { } it)
                    {
                        if (_hits.TryGetValue(it, out var before) && _heard - before.At < 0.28 && e.Hard < before.Hard * 1.8f) break;
                        if (_hits.Count > 400) _hits.Clear();
                        _hits[it] = (_heard, e.Hard);
                    }
                    else { if (_heard - _metal < 0.25) break; _metal = _heard; }
                    _quiet--;
                    Toys.Crane(what == "metal" ? what : $"{what}-{Random.Shared.Next(3) + 1}", Side(e.At), Math.Min(0.5f, MathF.Pow(e.Hard, 1.3f) * (what switch { "soft" => 0.34f, "metal" => 0.10f, _ => 0.20f })) * loud, 0.04);
                    break;
                case CraneNote.Won:
                    _won.Enqueue(e.Thing!);
                    if (g is DropGame) { Toys.Crane("gold", 0.5, 0.5f * loud); _flash = 0.7f; }
                    break;
            }
        g.Events.Clear();
        // Motors: the carriage, and the winch.
        var fast = g.CarriageSpeed.Length() / 0.26f;
        Toys.Hum("loop-motor", _plays ? Math.Min(0.16f, fast * 0.16f) : 0, 0.75 + 0.35 * Math.Min(1.2, fast));
        Toys.Hum("loop-winch", _plays && g.Stage is CraneStage.Dropping or CraneStage.Lifting && g is not DropGame ? 0.13f : 0, g.Stage == CraneStage.Dropping ? 0.92 : 1.12);
    }
    /// <summary>How many more knocks there may be in this moment.</summary>
    private float _quiet = 4;
    private double _heard, _metal;
    private readonly Dictionary<CraneThing, (double At, float Hard)> _hits = [];

    private void Show(float t)
    {
        // Where one drops several things in a try, it waits until the last of them.
        if (_shown is null && _won.Count > 0 && (_over || Stand?.Game is not DropGame))
        {
            _shown = _won.Dequeue();
            (_shownFor, _skip, _flash) = (0, false, 1);
            Burst(_shown.Prize!.Rarity);
            Toys.Crane(_shown.Prize.Rarity >= CraneRarity.Epic ? "jackpot" : "win", 0.5, 0.55f, 0);
            Shows?.Invoke(_shown.Prize);
        }
        if (_shown is not null)
        {
            _shownFor += t;
            if (_shownFor > 3.4f + (_shown.Prize!.Rarity >= CraneRarity.Epic ? 1 : 0) + (_shown.Case is null ? 0 : 1.4f) || _won.Count > 0 && _shownFor > 1.7f || _skip && _shownFor > 0.7f) { _due.Add(_shown.Prize); _shown = null; }
        }
        _skip = false;
        // Whoever listens hears of the try first.
        if (_over && _shown is null && _due.Count > 0) { foreach (var p in _due) Shown?.Invoke(p); _due.Clear(); }
        for (var i = _paper.Count - 1; i >= 0; i--)
        {
            var p = _paper[i];
            p.Speed += new Vector3(0, -0.9f, 0) * t;
            p.Speed *= MathF.Exp(-1.6f * t);
            p.At += p.Speed * t;
            p.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(p.Axis, p.Spin * t) * p.Turn);
            p.Left -= t;
            if (p.Left <= 0) _paper.RemoveAt(i);
        }
    }

    private sealed class Paper { public Vector3 At, Speed, Axis, Colour; public Quaternion Turn = Quaternion.Identity; public float Spin, Left; }
    private readonly List<Paper> _paper = [];
    /// <summary>Confetti in front of the eyes, in their space.</summary>
    private void Burst(CraneRarity rarity)
    {
        uint[] c = [0xFF4F7B, 0xFFC23C, 0x4FC3FF, 0x7EE36B, 0xC07BFF, 0xFFFFFF];
        var r = Random.Shared;
        for (var i = 0; i < 90 + 45 * (int)rarity; i++)
        {
            var a = r.NextSingle() * MathF.Tau;
            _paper.Add(new()
            {
                At = new(MathF.Cos(a) * 0.05f, -0.05f + MathF.Sin(a) * 0.05f, 1.15f), Speed = new Vector3(MathF.Cos(a) * (0.3f + r.NextSingle() * 1.5f), 0.25f + MathF.Sin(a) * 0.6f + r.NextSingle() * 1.0f, (r.NextSingle() - 0.55f) * 0.7f),
                Axis = Vector3.Normalize(new(r.NextSingle() - 0.5f, r.NextSingle() - 0.5f, r.NextSingle() - 0.5f + 0.01f)), Spin = 4 + r.NextSingle() * 12, Left = 2.2f + r.NextSingle() * 1.6f, Colour = CraneShape.Lin(c[r.Next(c.Length)]),
            });
        }
    }

    /// <summary>The prize in front of the eyes, with light behind it.</summary>
    private void Held(Vector3 right, Vector3 up, Vector3 ahead)
    {
        _front.Clear();
        Vector3 At(Vector3 p) => _eye + right * p.X + up * p.Y + ahead * p.Z;
        var stand = Stand!;
        foreach (var p in _paper) _front.Blocks.Add(CraneShape.Of(At(p.At), p.Turn, new(0.0055f, 0.0035f, 0.0002f), 0.0003f, p.Colour, 23, -1, 0.25f * Math.Min(1, p.Left * 2)));
        if (_shown is not { } thing) return;
        var k = 1 - MathF.Exp(-6 * _shownFor) * MathF.Cos(_shownFor * 9);
        var size = 0.27f * k / (thing.Toy is not null ? thing.High : Math.Max(thing.Half.X, Math.Max(thing.Half.Y, thing.Half.Z)) * (thing.Form == CraneForm.Capsule ? 2.3f : 1.8f));
        var tone = CraneShape.Lin(CraneGame.ColourOf(thing.Prize!.Rarity));
        var at = At(new(0, 0.045f + 0.008f * MathF.Sin(_shownFor * 2.2f), 1.25f));
        var behind = At(new(0, 0.045f, 1.6f));
        _front.Sparks.Add(new() { X = new(0, 0, 0, behind.X), Y = new(0, 0, 0, behind.Y), Z = new(0, 0, 0, behind.Z), Half = new(0.62f * k, 0.62f * k, 0, 0), Colour = new(Vector3.Lerp(tone, new(1, 0.85f, 0.6f), 0.3f) * 1.3f, 1) });
        // It turns towards one, and a little to and fro.
        var face = Quaternion.CreateFromRotationMatrix(new(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, -ahead.X, -ahead.Y, -ahead.Z, 0, 0, 0, 0, 1));
        var h = thing.Half;
        // A flat box stands up, with its picture to the front.
        var lies = thing.Toy is null && thing.Form == CraneForm.Box ? h.Y < h.Z && h.Y < h.X ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2) : Quaternion.Identity : Quaternion.Identity;
        // A case stands as in a shop, and turns once so that its back can be read.
        if (thing.Case is not null) lies = Quaternion.Inverse(CraneCase.Front(h));
        var round = thing.Case is null ? 0 : MathF.Tau * Soft(Math.Clamp((_shownFor - 1.4f) / 0.7f, 0, 1)) * 0.5f + MathF.Tau * Soft(Math.Clamp((_shownFor - 3.1f) / 0.7f, 0, 1)) * 0.5f;
        var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Sin(_shownFor * 1.7f) * (thing.Case is null ? 0.45f : 0.22f) + round + (1 - Math.Min(1, _shownFor * 1.6f)) * 5);
        stand.Show(_front, thing, at, Quaternion.Normalize(face * spin * lies), size, 0, _shownFor * 2);
    }
    private readonly CraneShapes _front = new(), _none = new();

    // ---- The thread ----

    private readonly StorePainting?[] _words = new StorePainting?[6];
    private readonly StoreSheet?[] _sheets = new StoreSheet?[6];
    private readonly float[] _seen = new float[6], _seenTo = new float[6];
    private Vector3 _eye, _to, _eyeSpeed, _toSpeed;
    private float _in;

    private void Run()
    {
        var clock = Stopwatch.StartNew();
        try
        {
            CranePainter.Prepare();
            // The machine in front first, then the others from the nearest on.
            var from = _at;
            var filled = Task.Run(() => Parallel.ForEach(Enumerable.Range(0, kinds.Count).OrderBy(i => Math.Abs(i - from)), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, i =>
            {
                if (_end) return;
                var game = CraneGame.Of(kinds[i], prizes, pictured, rules: _rules);
                (game.Help, game.Rules) = (help, _rules);
                game.Played += got => { _over = true; if (++_tried == Tries) (_locked, _ends) = (true, 1.2f); if (got.Count == 0) Toys.Crane("miss", 0.5, 0.35f, 0); Played?.Invoke(got); };
                var stand = new CraneStand(game, i * CraneCamera.Apart, i) { CoverOf = p => _slots.TryGetValue(p.Id, out var s) && _covers[s] is not null ? s : -1, ToneOf = p => _slots.TryGetValue(p.Id, out var s) && _tones[s] is { } tone ? tone : new(0.03f) };
                Order(() => _stands[i] = stand);
            }));
            var signs = Task.WhenAll(kinds.Select(k => CraneWords.Sign(CraneLook.Of(k))));
            _painter = new(window);
            var made = clock.ElapsedMilliseconds;
            foreach (var (i, s) in signs.GetAwaiter().GetResult().Index()) _painter.Sign(i, _signs[i] = StoreBlocks.Pack(s.Pixels, CranePainter.SignWide, CranePainter.SignHigh, CranePainter.SignLevels));
            if (prizes.Any(p => CraneCase.Of(p) is not null)) _painter.Kinds(_kinds = StoreBlocks.Pack(StoreWords.Marks().GetAwaiter().GetResult().Pixels, CranePainter.KindsSize, CranePainter.KindsSize, CranePainter.KindsLevels));
            log($"the cranes: programs after {made} ms, signs after {clock.ElapsedMilliseconds} ms");
            Loop(clock);
            filled.GetAwaiter().GetResult();
        }
        catch (Exception e) when (!Debugger.IsAttached) { log($"the cranes stopped: {e}"); if (!_end) Broken?.Invoke(); }
        finally
        {
            foreach (var h in new[] { "loop-motor", "loop-winch" }) Toys.Hum(h, 0);
            foreach (var s in _sheets) s?.Dispose();
            try { _painter?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        }
    }

    private float _scale = 1;
    private int _slow, _quick, _patience = 90, _layers = 14;

    private void Loop(Stopwatch clock)
    {
        double Now() => clock.Elapsed.TotalSeconds;
        var (last, looked, hz, opened, rests) = (Now(), -10.0, 60.0, false, false);
        while (!_end)
        {
            while (_orders.TryDequeue(out var o)) o();
            if (!_visible || Stand is null)
            {
                if (!rests && opened) { _painter!.Rest(); rests = true; foreach (var h in new[] { "loop-motor", "loop-winch" }) Toys.Hum(h, 0); }
                _wake.WaitOne(200);
                last = Now();
                continue;
            }
            if (rests) { rests = false; _slow = _quick = 0; }
            if (Now() - looked > 3) { looked = Now(); hz = Displays.CurrentHz(Displays.Of(window).Device) is > 1 and var h ? h : 60; }
            _painter!.Wait();
            var now = Now();
            // Whole refreshes, so that small differences of the clock don't show.
            var steps = Math.Max(1, Math.Round((now - last) * hz));
            if (opened) { Drawn++; if (steps > 1) { Late++; Worst = Math.Max(Worst, now - last); } }
            last = now;
            var t = (float)Math.Min(steps / hz, 0.05);
            if (!opened) { opened = true; log($"the cranes are open after {clock.ElapsedMilliseconds} ms"); Opened?.Invoke(); }
            _in = Math.Min(1, _in + t / 0.6f);
            Walk(t);
            Step(t);
            if (!_painter.Fit(_scale)) { Lost(); continue; }
            Picture(t, (float)now);
            if (_shoot) { _shoot = false; _photo?.TrySetResult(_painter.Photo()); }
            if (!_painter.Present()) { Lost(); continue; }
            if (_tellsStill) { _tellsStill = false; Covered?.Invoke(); }
            Fits(_painter.Took * hz / 1000);
        }
        log($"the cranes: {Drawn} pictures at {hz:0} Hz, {Late} late, the worst {Worst * 1000:0} ms, the last took {_painter?.Took:0.0} ms at {_scale:0.00} of the size with {_layers} layers");
    }

    private void Picture(float t, float now)
    {
        var painter = _painter!;
        var stand = Stand!;
        var (wide, high) = painter.Size;
        var aspect = (float)wide / high;
        var (eye, to) = _plays ? CraneCamera.Play(stand, _side, _near) : CraneCamera.Row(stand);
        if (_eye == default) (_eye, _to) = (_plays ? eye + new Vector3(0, 0.1f, 0.5f) : eye + new Vector3(0, 0.2f, 1.2f), to);
        Spring(ref _eye, ref _eyeSpeed, eye, 6, t);
        Spring(ref _to, ref _toSpeed, to, 6, t);
        // On a picture that is less wide than usual, one stands further back.
        var lens = CraneCamera.Lens * Math.Max(1, 1.6f / aspect);
        var home = CraneCamera.Home;
        if (_way > 0)
        {
            var (a, b) = _from ?? (eye, to);
            var s = Softer(_way);
            (_eye, _to, _eyeSpeed, _toSpeed) = (Vector3.Lerp(a, home.Eye, s), Vector3.Lerp(b, home.To, s), default, default);
            lens = float.Lerp(lens, CraneCamera.HomeLens(aspect), s);
        }
        var (right, up, ahead) = CraneWords.Axes(_eye, _to);
        var view = _view = CraneWords.View(_eye, _to, lens, aspect);
        var held = _shown is not null ? Math.Min(1, _shownFor * 4) : 0;
        CraneFrameValues Frame(CraneStand s)
        {
            var mine = s == stand;
            var f = s.Frame(view, _eye, right * lens * aspect, up * lens, ahead, now % 3600, mine ? _aimSeen * (1 - held) : 0, (mine ? 1 : _plays ? 0.55f : 0.85f) * (1 - 0.55f * held), mine ? _flash : 0, _layers);
            unsafe
            {
                for (var i = 0; i < Math.Min(8, _stands.Length); i++)
                {
                    if (_stands[i] is not { } o) continue;
                    var g = CraneShape.Lin(o.Look.A) * (1 - 0.6f * held);
                    (f.RoomAt[i * 4], f.RoomAt[i * 4 + 3], f.RoomGlow[i * 4], f.RoomGlow[i * 4 + 1], f.RoomGlow[i * 4 + 2]) = (o.X, o.Wide / 2, g.X, g.Y, g.Z);
                }
            }
            return f;
        }
        painter.Begin(Frame(stand));
        // Those that can be seen, the farthest first.
        foreach (var s in _stands.OfType<CraneStand>().Where(s => s == stand || Math.Abs(s.X - _eye.X) < 3.2f + _way * 4 && _side < 0.3f).OrderByDescending(s => Math.Abs(s.X - stand.X)))
        {
            s.Rich = _scale > 0.7f;
            s.Gather(s == stand ? (float)_behind : 0, s == stand ? _lean : default, s == stand && _pushed > 0, t);
            painter.Machine(Frame(s), s.Inside, s.Outside, s == stand ? _layers : _layers / 3);
        }
        if (_shown is not null || _paper.Count > 0)
        {
            Held(right, up, ahead);
            var f = Frame(stand);
            (f.ViewProj, f.Eye, f.Inside, f.Place, f.GlowA.W, f.Aim) = (view, new(_eye, now % 3600), new(3, 3, 3, 0), new(0, 0, 0, 1), 1, default);
            painter.Machine(f, _none, _front, Math.Max(12, _layers));
        }
        for (var i = 0; i < _words.Length; i++) if (_sheets[i] is null && _words[i] is { } w) _sheets[i] = painter.Sheet(w);
        // The machines come out of the picture from the one that is in it, and spread from there.
        var gone = 1 - _way;
        var reach = 9 * MathF.Pow(Math.Clamp((gone - 0.10f) / 0.66f, 0, 1), 1.7f) - 0.6f;
        painter.End(Panels(wide, high), Soft(_in), before: _keeps && Math.Min(_eye.X, _to.X) < 3 ? new(home.Eye, home.To, CraneCamera.HomeLens(aspect), CraneCamera.HomeWhole, CraneCamera.HomeScale, new(0, 1.2f, 0.2f), reach, 1 - Math.Clamp((gone - 0.72f) / 0.2f, 0, 1), 1, 0.012f * Math.Clamp(_beside, 0, 1)) : null);
    }
    private static float Soft(float x) => x * x * (3 - 2 * x);
    private static void Spring(ref Vector3 x, ref Vector3 v, Vector3 to, float quick, float t)
    {
        var (d, e) = (x - to, MathF.Exp(-quick * t));
        var k = (v + quick * d) * t;
        (x, v) = (to + (d + k) * e, (v - quick * k) * e);
    }

    private readonly List<StorePanel> _panels = [];
    private List<StorePanel> Panels(int wide, int high)
    {
        _panels.Clear();
        var unit = high / 1080f;
        // On a very wide screen the words stay in the middle, as on the pages.
        var page = Math.Min(wide, high * 16f / 9);
        var left = (wide - page) / 2;
        var there = Soft(Math.Clamp(1 - _way * 4, 0, 1));
        if (!_plays) _panels.Add(new(null, new(0, high * 0.52f, wide, high * 0.48f), 0.96f * there, 1, Colour: new(0.006f, 0.004f, 0.012f)));
        void Put(CraneText which, Func<StoreSheet, (float X, float Y)> where)
        {
            if (_sheets[(int)which] is not { } s || _seen[(int)which] <= 0) return;
            var (x, y) = where(s);
            _panels.Add(new(s, new(MathF.Round(x), MathF.Round(y), s.Width, s.Height), Soft(_seen[(int)which]) * there));
        }
        Put(CraneText.Plate, s => (left + 60 * unit, _plays ? 54 * unit : high - 64 * unit - s.Height));
        Put(CraneText.Score, s => (left + page - 60 * unit - s.Width, _plays ? 54 * unit : high - 122 * unit - s.Height));
        Put(CraneText.Hints, s => (left + page - 60 * unit - s.Width, high - 44 * unit - s.Height));
        Put(CraneText.Prize, s => ((wide - s.Width) / 2f, high * 0.735f));
        Put(CraneText.Note, s => ((wide - s.Width) / 2f, high * 0.17f));
        Put(CraneText.Count, s => (left + page - 60 * unit - s.Width, 210 * unit));
        return _panels;
    }

    public long Drawn { get; private set; }
    public long Late { get; private set; }
    public double Worst { get; private set; }
    public string Describe() => $"cranes: at {_at} {(_plays ? "playing" : "choosing")} {Stand?.Game.Stage} carriage {Stand?.Game.Carriage.X:0.000},{Stand?.Game.Carriage.Z:0.000} side {_side:0.0}, {_stands.Count(s => s is not null)} machines, shown {_shown?.Prize?.Id ?? "nothing"}, {Drawn} pictures, {Late} late, worst {Worst * 1000:0} ms, {_painter?.Took:0.00} ms each at {_scale:0.00} with {_layers} layers";

    /// <summary>Draws thinner fur and then fewer dots when the graphics card can't keep up, and more again when it can.</summary>
    /// <param name="took">In parts of the time that there is for a picture.</param>
    private void Fits(double took)
    {
        _slow = took > 0.80 ? _slow + 1 : 0;
        _quick = took < 0.42 ? _quick + 1 : 0;
        if (_slow > 8)
        {
            if (_layers > 8) _layers -= 3; else if (_scale > 0.45f) _scale = Math.Max(0.45f, _scale * 0.84f);
            (_slow, _quick, _patience) = (-6, 0, Math.Min(_patience * 2, 20000));
        }
        else if (_quick > _patience && (_scale < 1 || _layers < 14)) { if (_scale < 1) _scale = Math.Min(1, _scale / 0.84f); else _layers = Math.Min(14, _layers + 3); (_slow, _quick) = (-6, 0); }
    }

    private void Lost()
    {
        log("the graphics card was lost, starting the cranes again");
        for (var i = 0; i < _sheets.Length; i++) { _sheets[i]?.Dispose(); _sheets[i] = null; }
        try { _painter?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        Thread.Sleep(300);
        _painter = new(window);
        for (var i = 0; i < _signs.Length; i++) if (_signs[i] is { } s) _painter.Sign(i, s);
        for (var i = 0; i < _covers.Length; i++) if (_covers[i] is { } c) _painter.Cover(i, c);
        for (var i = 0; i < _wraps.Length; i++) if (_wraps[i] is { } c) _painter.Wrap(i, c);
        if (_kinds is not null) _painter.Kinds(_kinds);
    }

    private volatile bool _shoot;
    private TaskCompletionSource<StorePainting>? _photo;
    /// <summary>What is on the window now, for checks.</summary>
    public Task<StorePainting> Photo()
    {
        var p = new TaskCompletionSource<StorePainting>(TaskCreationOptions.RunContinuationsAsynchronously);
        Order(() => { _photo = p; _shoot = true; });
        return p.Task;
    }
#if DEBUG
    /// <summary>For checks: the next prize falls into the chute.</summary>
    internal void Give() => Order(() => { if (Stand?.Game.Things.FirstOrDefault(t => t is { Prize: not null, Won: false, In: true }) is { } thing) { var by = new Vector3(-0.3f, -0.5f, 0.2f) - thing.Body.At; foreach (var s in thing.Limbs) { s.Wake(); s.At += by; } _over = false; } });
#endif

    public void Dispose() => End(3000);
    /// <summary>Stops it. True when it no longer uses its window, which may go then. While it is still opening, that takes longer than somebody should wait.</summary>
    public bool End(int wait)
    {
        _end = true;
        _wake.Set();
        return _thread is not { IsAlive: true } t || t.Join(wait);
    }
}
