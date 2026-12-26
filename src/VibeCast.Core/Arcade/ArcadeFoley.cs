using System.Numerics;
using VibeCast.Core.Physics;

namespace VibeCast.Core;

/// <summary>Where a machine stands in the hall: the place of the middle of its floor, how large it is there, and what is in it.</summary>
public readonly record struct ArcadePlace(CraneGame Game, Vector3 Floor, float Scale)
{
    public Vector3 Of(Vector3 inside) => Floor + inside * Scale;
    public Vector3 Size => Game.Size * Scale;
    /// <summary>One of the two loudspeakers in its sign.</summary>
    public Vector3 Speaker(int side) => Floor + new Vector3(side * Size.X * 0.42f, Size.Y + 0.10f, Size.Z / 2 + 0.05f);
    public Vector3 Desk(float side) => Floor + new Vector3(side, -0.10f, Size.Z / 2 + 0.16f);
    /// <summary>The box behind the flap, where one takes out what was won.</summary>
    public Vector3 Bin => Floor + new Vector3(-Size.X * 0.28f, -0.52f, Size.Z / 2 + 0.06f);
}

/// <summary>How things are when a picture is drawn.</summary>
/// <param name="Front">The machine one stands before. Null while it is still being filled.</param>
/// <param name="Kind">Which one that is.</param>
/// <param name="Plays">One plays it. Otherwise one looks along the row.</param>
/// <param name="Lean">How the lever is held.</param>
/// <param name="Down">The button is held down.</param>
/// <param name="Here">0 while one is somewhere else, 1 in the hall.</param>
public readonly record struct ArcadeMoment(float Time, ArcadeEar Ear, ArcadePlace? Front, CraneKind Kind, bool Plays, Vector2 Lean, bool Down, float Here);

/// <summary>
/// Turns what happens in the machines into sounds, each at its place in the hall: motors go as fast as what they move, contacts sound like what they are made
/// of and how hard they are, and the machine has a voice of its own. It is told of each picture by <see cref="Follow"/>, on the thread that runs the machines.
/// </summary>
public sealed class ArcadeFoley
{
    private readonly ArcadeMixer _mix;
    private readonly ArcadeBank _bank;
    private readonly Random _r;
    private readonly ArcadeMotor _trolley, _winch, _shelf;
    private readonly ArcadeRub _cloth = new(260, 1300, 0.5f, 3) { Inside = true }, _card = new(420, 2300, 0.35f, 4) { Inside = true }, _hard = new(600, 3200, 0.2f, 5) { Inside = true }, _rolls = new(140, 620, 0.6f, 6) { Inside = true };
    private readonly ArcadeHum _hum = new();
    private readonly ArcadePeople[] _people;
    private readonly ArcadeAir _air = new(8) { Echo = 0 };
    private readonly ArcadeBand[] _bands;
    private readonly ArcadeBand _others;
    private readonly float[] _loud = new float[2];
    private readonly Dictionary<object, (double At, float Hard)> _hits = [];
    private readonly Dictionary<string, int> _last = [];
    private readonly Action<Hit> _strike;
    private int _band;
    private CraneKind? _kind;
    private CraneGame? _game;
    private ArcadePlace _place;
    private ArcadeEar _ear;
    private double _now, _duckTill, _call, _far, _jolted = -9, _levered = -9, _refilled = -9, _candied = -9;
    private float _cord, _paid, _budget = 4, _near;
    private bool _plays, _down, _moves, _nearly;
    private Vector2 _lean;
    private CraneStage _stage;
    private readonly Dictionary<CraneThing, Vector3> _were = [];

    public ArcadeFoley(ArcadeMixer mix, ArcadeBank bank, int seed = 1)
    {
        (_mix, _bank, _r, _strike) = (mix, bank, new(seed), Strike);
        _trolley = mix.Add(new ArcadeMotor(58, 62, 11.3f, 1, seed + 1) { Inside = true, Loud = 0 });
        _winch = mix.Add(new ArcadeMotor(88, 74, 8.7f, 1.5f, seed + 2) { Inside = true, Loud = 0 });
        _shelf = mix.Add(new ArcadeMotor(41, 30, 13.1f, 0.5f, seed + 3) { Inside = true, Loud = 0 });
        foreach (var s in new ArcadeStream[] { _cloth, _card, _hard, _rolls, _hum, _air }) mix.Add(s);
        _people = [.. Enumerable.Range(0, 3).Select(i => mix.Add(new ArcadePeople(seed + 10 + i, 4) { Echo = 1.9f, Bright = 1700 }))];
        _bands = [.. Enumerable.Range(0, 2).Select(i => new ArcadeBand(seed + 20 + i) { Loud = 0 })];
        _others = new(seed + 30, false) { Bright = 2600 };
        foreach (var b in _bands.Append(_others).Append(_voice)) { mix.Add(b); mix.Add(b.Other); }
        _call = 5;
        _far = 1.5;
    }

    // ---- Small things ----

    private void Do(string what, Vector3 at, float loud, bool inside = false, float vary = 0.04f, float bright = 20000, float late = 0, float echo = 1, float pitch = 1)
    {
        var all = _bank.Things[what];
        var i = Another(what, all.Length);
        _mix.Play(all[i], at, loud * (0.88f + 0.24f * _r.NextSingle()), inside, bright, pitch * (1 + (_r.NextSingle() * 2 - 1) * vary), late, echo);
    }
    /// <summary>Never the same one twice in a row.</summary>
    private int Another(string what, int of)
    {
        var i = _r.Next(of);
        if (of > 1 && _last.TryGetValue(what, out var was) && was == i) i = (i + 1 + _r.Next(of - 1)) % of;
        return _last[what] = i;
    }
    private void Hits(ArcadeStuff what, Vector3 at, float loud, float bright, bool inside, float pitch = 1, float late = 0)
    {
        var all = _bank.Hits[what];
        _mix.Play(all[Another(what.ToString(), all.Length)], at, loud * (0.9f + 0.2f * _r.NextSingle()), inside, bright, pitch * (0.975f + 0.05f * _r.NextSingle()), late);
    }
    private ArcadeBand Band => _bands[_band];
    private void Say(string line, float loud, bool rich, float duck)
    {
        if (_kind is not { } kind) return;
        // The voice of the machine is no music: whoever has switched that off still hears when something is won.
        var takes = _voice.Say(ArcadeTune.Of(kind), line, loud, rich);
        _mix.Duck = duck;
        _duckTill = Math.Max(_duckTill, _now + takes + 0.15);
    }
    private readonly ArcadeBand _voice = new(77, false);
    private static void Place(ArcadeBand b, ArcadePlace at) => (b.At, b.Other.At) = (at.Speaker(-1), at.Speaker(1));

    // ---- What the page and the scene tell ----

    /// <summary>One goes to another machine of the row, or up to one.</summary>
    public void Walk(int way, bool near)
    {
        lock (_mix.Gate)
        {
            var feet = _ear.At with { Y = 0.05f };
            for (var i = 0; i < (near ? 3 : 2); i++) Do("step", feet + _ear.Right * (way * 0.25f * i + (i % 2 == 0 ? -0.12f : 0.12f)) + _ear.Ahead * (near ? 0.35f * i : 0.2f), 0.20f, late: 0.04f + i * 0.25f, bright: 2600);
        }
    }
    /// <summary>A prize is held up now.</summary>
    public void Shows(CraneRarity rarity)
    {
        lock (_mix.Gate)
        {
            if (_kind is not { } kind) return;
            Say(ArcadeTune.Of(kind).Win, 0.17f, true, 0.10f);
            if (rarity >= CraneRarity.Rare) Do("sparkle", _place.Floor + new Vector3(0, _place.Size.Y * 0.5f, _place.Size.Z / 2 + 0.3f), 0.16f, late: 0.5f, vary: 0);
            if (rarity < CraneRarity.Epic) return;
            Do("sparkle", _place.Speaker(1), 0.18f, late: 1.7f, vary: 0);
            Do("cheer", _ear.At + _ear.Ahead * -2.5f + _ear.Right * 1.6f, 0.34f, late: 0.45f, bright: 3200, echo: 1.8f);
            Do("tokens", _place.Bin, 0.16f, late: 1.2f, bright: 5200);
        }
    }
    /// <summary>A try is over, and nothing was won.</summary>
    public void Missed()
    {
        lock (_mix.Gate) if (_kind is { } kind) Say(_nearly ? ArcadeTune.Of(kind).Near : ArcadeTune.Of(kind).Miss, 0.13f, false, 0.45f);
    }
    /// <summary>Few seconds are left.</summary>
    public void Ticks(int left) { lock (_mix.Gate) if (_kind is { } kind) { var t = ArcadeTune.Of(kind); _voice.Say(t, left <= 3 ? "5':.5" : "1':.5", 0.11f, false); } }
    /// <summary>Somebody of the staff opens the machine and puts things right.</summary>
    public void Helped() { lock (_mix.Gate) { Do("door", _place.Of(new(0, 0.2f, 0)), 0.34f); Do("paper", _place.Of(new(0, 0.1f, 0)), 0.10f, true, late: 0.35f); } }

    /// <summary>Goes on to the next picture.</summary>
    public void Follow(in ArcadeMoment m)
    {
        lock (_mix.Gate)
        {
            _now += m.Time;
            (_ear, _mix.Ear) = (m.Ear, m.Ear);
            _budget = Math.Min(4, _budget + m.Time * 16);
            _mix.Loud = m.Here;
            var eased = 1 - MathF.Exp(-3.2f * m.Time);
            if (_now > _duckTill) _mix.Duck = 1;

            if (_kind != m.Kind)
            {
                // The tune of the one goes, and that of the other comes.
                Band.Take(null);
                _band ^= 1;
                _kind = m.Kind;
                Band.Take(ArcadeTune.Of(m.Kind));
                Let();
            }
            if (m.Front is { } front && (_game != front.Game || _place != front))
            {
                if (_game != front.Game) { Let(); _game = front.Game; _game.Heard = _strike; _stage = _game.Stage; _cord = Long(_game); _were.Clear(); }
                _place = front;
                Place(Band, front);
                Place(_voice, front);
                _mix.Box = front.Of(new(0, front.Game.Size.Y * 0.4f, 0));
                (_hum.At, _hum.Loud) = (front.Speaker(0), 0.016f);
            }
            _plays = m.Plays;
            Band.Mood = !m.Plays ? 0 : _game?.Stage is CraneStage.Dropping or CraneStage.Closing or CraneStage.Lifting or CraneStage.Carrying ? 2 : 1;
            for (var i = 0; i < 2; i++)
            {
                _loud[i] += ((i == _band && _game is not null ? m.Plays ? 0.25f : 0.34f : 0) - _loud[i]) * eased;
                _bands[i].Loud = _bands[i].Other.Loud = _loud[i];
            }
            var far = (_ear.At - _place.Of(new(0, 0.3f, 0))).Length();
            _near += (Math.Clamp((3.3f - far) / 1.25f, 0, 1) - _near) * (1 - MathF.Exp(-9 * m.Time));
            _mix.Near = _near;

            Hall(m);
            if (_game is null) return;
            Hands(m);
            Motors(m.Time);
            Slips();
            foreach (var e in _game.Events) Happens(e);
            _stage = _game.Stage;
        }
    }

    private void Let()
    {
        if (_game is not null) _game.Heard = null;
        _game = null;
        _trolley.Speed = _winch.Speed = _shelf.Speed = 0;
        _cloth.Much = _card.Much = _hard.Much = _rolls.Much = 0;
        _hits.Clear();
    }

    // ---- The hall ----

    private void Hall(in ArcadeMoment m)
    {
        // It is wherever one goes, for the row is short and the hall is large.
        var at = _ear.At;
        _air.At = at + new Vector3(0, 2, -0.5f);
        _air.Loud = 0.030f;
        Vector3[] places = [new(-5.5f, 0, -2.5f), new(6.5f, 0, 1.0f), new(0.5f, 0, 5.5f)];
        for (var i = 0; i < 3; i++) (_people[i].At, _people[i].Loud) = (at + places[i], m.Plays ? 0.34f : 0.50f);
        if ((_far -= m.Time) <= 0)
        {
            // Others play too, somewhere.
            var way = _r.NextSingle() * MathF.Tau;
            var spot = at + new Vector3(MathF.Sin(way), -0.05f, MathF.Cos(way) * 0.8f) * (5 + 5 * _r.NextSingle());
            var what = _r.Next(9);
            if (what < 3) Do("puck", spot, 0.32f, bright: 2600, echo: 1.8f);
            else if (what < 5) Do("coin", spot, 0.30f, bright: 3000, echo: 1.8f);
            else if (what == 5) Do("tokens", spot, 0.20f, bright: 3000, echo: 1.8f);
            else if (what == 6) Do("shut", spot, 0.34f, bright: 1800, echo: 1.8f);
            else for (var i = 0; i < 5; i++) Do("step", spot + new Vector3(i * 0.35f, -1.3f, 0), 0.42f, bright: 1500, late: i * 0.52f + _r.NextSingle() * 0.03f, echo: 1.6f);
            _far = 1.1 + 2.6 * _r.NextDouble();
        }
        if ((_call -= m.Time) > 0) return;
        // Another machine calls for somebody to play it, or somebody there has won.
        var t = ArcadeTune.All[_r.Next(ArcadeTune.All.Length)];
        if (t.Kind != _kind && _now > _duckTill)
        {
            var side = _r.Next(2) * 2 - 1;
            (_others.At, _others.Other.At) = (at + new Vector3(side * (4.2f + 2 * _r.NextSingle()), 0.3f, -2 + 5 * _r.NextSingle()), at + new Vector3(side * 5.5f, 0.3f, -1.5f));
            _others.Say(t, _r.Next(4) switch { 0 => t.Win, 1 => t.Special, _ => t.Start }, 0.16f, false);
        }
        _call = (m.Plays ? 11 : 6) + 9 * _r.NextDouble();
    }

    /// <summary>What one's own hands do.</summary>
    private void Hands(in ArcadeMoment m)
    {
        if (m.Down != _down)
        {
            _down = m.Down;
            Do(_down ? "press" : "release", _place.Desk(0.16f), _down ? 0.26f : 0.14f);
        }
        var lean = m.Plays ? new Vector2(Math.Abs(m.Lean.X) > 0.2f ? MathF.Sign(m.Lean.X) : 0, Math.Abs(m.Lean.Y) > 0.2f ? MathF.Sign(m.Lean.Y) : 0) : default;
        if (lean == _lean) return;
        if (_now - _levered > 0.09) { Do("lever", _place.Desk(-0.16f), lean == default ? 0.050f : 0.085f, bright: 5200); _levered = _now; }
        _lean = lean;
    }

    // ---- The machine ----

    private static float Long(CraneGame g) => (g.Carriage - g.TheArm.Top).Length();

    private void Motors(float t)
    {
        var g = _game!;
        var heavy = g.Kind == CraneKind.Jumbo ? 0.80f : 1;
        var speed = g.CarriageSpeed.Length() / 0.26f;
        var top = _place.Of(g.Carriage);
        _trolley.At = _winch.At = top;
        _trolley.Speed = speed * heavy;
        _trolley.Loud = 0.090f;
        // It pulls harder while it gets going.
        _trolley.Pulls = _moves ? 0.25f : 1;
        var moves = speed > (_moves ? 0.06f : 0.16f);
        if (moves != _moves && _now - _jolted > 0.22) { Do(moves ? "jolt" : "halt", top, moves ? 0.12f : 0.16f, true, pitch: heavy); _jolted = _now; }
        _moves = moves;

        // The winch goes as fast as the cord does. What only swings makes no sound.
        var cord = Long(g);
        var runs = g is not DropGame && (g.Stage == CraneStage.Dropping && speed < 0.12f || g.Stage == CraneStage.Lifting);
        var rate = t > 0 ? Math.Min(0.4f, Math.Abs(cord - _cord) / t) : 0;
        _cord = cord;
        _winch.Speed = runs ? (0.35f + rate / 0.30f) * heavy : 0;
        _winch.Pulls = g.Stage == CraneStage.Lifting ? 1 : 0;
        _winch.Loud = g.Stage == CraneStage.Lifting ? 0.105f : 0.090f;
        if (runs && (_paid += rate * t) > 0.021f * (heavy < 1 ? 1.6f : 1)) { _paid = 0; Do("tooth", top, 0.055f, true, 0.06f); }

        // A shelf that is pushed to and fro.
        var shelf = g is SweetsGame ? g.Built.FirstOrDefault(s => s.Fixed && s.Speed != Vector3.Zero) : null;
        _shelf.Speed = shelf is null ? 0 : Math.Min(1, shelf.Speed.Length() / 0.10f);
        _shelf.Loud = 0.060f;
        _shelf.At = _place.Of(new(0, -0.05f, -g.Size.Z * 0.3f));
    }

    private void Happens(in CraneEvent e)
    {
        var (g, at) = (_game!, _place.Of(e.At));
        var tune = ArcadeTune.Of(g.Kind);
        var top = _place.Of(g.Carriage);
        switch (e.Note)
        {
            case CraneNote.Start:
                Do("coin", _place.Desk(0.10f) + new Vector3(0, -0.22f, 0), 0.17f, vary: 0.02f, bright: 6500);
                Say(tune.Start, 0.12f, false, 0.35f);
                Do("relay", top, 0.12f, true, late: 0.05f);
                _nearly = false;
                _were.Clear();
                foreach (var t in g.Things) if (t is { Prize: not null, Won: false }) _were[t] = t.Body.At;
                break;
            case CraneNote.Drop: Do("relay", top, 0.16f, true); _paid = 0; break;
            case CraneNote.Touch: Do("taut", at, 0.07f, true, bright: 1500); break;
            case CraneNote.Grab: Do("relay", top, 0.13f, true); Do("shut", at, 0.30f, true, late: 0.03f, pitch: g.Kind == CraneKind.Jumbo ? 0.78f : 1); Do("taut", top, 0.15f, true, late: 0.42f); break;
            case CraneNote.Lifted: Do("halt", top, 0.22f, true); break;
            case CraneNote.Open:
                // Something was carried, or moved a good way: that was close.
                _nearly |= g is not DropGame && _were.Any(w => !w.Key.Won && (w.Key.Body.At - w.Value).Length() > 0.045f * (g.Kind == CraneKind.Jumbo ? 2 : 1));
                Do("relay", top, 0.11f, true);
                Do("open", at, g is DropGame ? 0.20f : 0.28f, true, pitch: g.Kind == CraneKind.Jumbo ? 0.78f : 1);
                break;
            case CraneNote.Home: Do("relay", top, 0.10f, true); break;
            case CraneNote.Special when g is TakoyakiGame:
                if (e.Hard > 1.5f) { _nearly = true; Say(tune.Special, 0.17f, true, 0.2f); Do("sparkle", at, 0.12f, true, vary: 0); } else Say("1':.5 2':.5 4':1", 0.13f, false, 0.4f);
                break;
            case CraneNote.Special:
                // Candy goes over the edge and patters into the box below.
                if (_now - _candied > 0.045) { _candied = _now; Hits(ArcadeStuff.Candy, _place.Bin, 0.085f, 5200, false, late: 0.16f + 0.1f * _r.NextSingle()); }
                break;
            case CraneNote.Won: Falls(e.Thing!, at); break;
            case CraneNote.Refill:
                if (_now - _refilled > 4) Do("door", _place.Of(new(0, 0.4f, -g.Size.Z * 0.4f)), 0.12f, true, bright: 1600);
                _refilled = _now;
                break;
        }
    }

    /// <summary>Down the chute, and into the box behind the flap: that is outside of the glass, and right before one's knees.</summary>
    private void Falls(CraneThing t, Vector3 at)
    {
        var what = Of(t, null);
        var big = _game!.Kind == CraneKind.Jumbo ? 1.25f : t.Half.X < 0.035f && t.Toy is null ? 0.6f : 1;
        Do("chute", Vector3.Lerp(at, _place.Bin, 0.5f), 0.28f * big, bright: what == ArcadeStuff.Plush ? 1500 : 3000);
        Hits(ArcadeStuff.Bin, _place.Bin, 0.50f * big, 2200, false, 1 / big, 0.30f);
        Hits(what, _place.Bin, 0.40f * big, ArcadeGrains.Hard(what) * 0.8f, false, 1 / big, 0.303f);
        Hits(what, _place.Bin, 0.11f * big, ArcadeGrains.Hard(what) * 0.5f, false, 1 / big, 0.42f + 0.05f * _r.NextSingle());
        Do("door", _place.Bin + new Vector3(0, 0.05f, 0.06f), 0.15f, late: 0.44f, pitch: 1.25f, bright: 2600);
    }

    // ---- What touches what ----

    private ArcadeStuff Of(CraneThing t, Part? p) => p?.Paint == CranePaint.Gold ? ArcadeStuff.Ring : t switch
    {
        { Toy: not null } => ArcadeStuff.Plush, { Case: not null } => ArcadeStuff.Case, { Prize: null } => _game is TakoyakiGame ? ArcadeStuff.Ball : ArcadeStuff.Candy,
        { Form: CraneForm.Capsule } => ArcadeStuff.Capsule, _ => ArcadeStuff.Carton,
    };
    private ArcadeStuff Of(Solid s, Part p) => s.Tag switch
    {
        CraneThing t => Of(t, p), BucketArm => ArcadeStuff.Acrylic, CraneArm => ArcadeStuff.Claw,
        _ => p.Kind == PartKind.Field ? ArcadeStuff.Pan : p.Paint switch
        {
            CranePaint.None or CranePaint.Acrylic => ArcadeStuff.Acrylic, CranePaint.Felt => ArcadeStuff.Felt, CranePaint.Rubber => ArcadeStuff.Bar, CranePaint.Gold => ArcadeStuff.Pan,
            CranePaint.Chrome or CranePaint.Steel => ArcadeStuff.Claw, _ => ArcadeStuff.Shelf,
        },
    };

    private void Strike(Hit h)
    {
        var (a, b) = (Of(h.A, h.PartA), Of(h.B, h.PartB));
        var soft = a == ArcadeStuff.Plush || b == ArcadeStuff.Plush;
        // Slow ones can't be heard, and what trembles or rolls is heard once and not all the time.
        if (h.Hard < (soft ? 0.32f : 0.20f)) return;
        var thing = (h.B.Tag as CraneThing ?? h.A.Tag as CraneThing) as object ?? h.B;
        if (_hits.TryGetValue(thing, out var before) && _now - before.At < 0.24 && h.Hard < before.Hard * 1.8f) return;
        if (_hits.Count > 400) _hits.Clear();
        _hits[thing] = (_now, h.Hard);
        if (_budget < 1) return;
        _budget--;
        var at = _place.Of(h.At);
        var mass = Math.Min(h.A.Fixed ? 9 : h.A.Mass, h.B.Fixed ? 9 : h.B.Mass);
        var weight = Math.Clamp(MathF.Pow(mass / 0.12f, 0.30f), 0.45f, 1.5f);
        var loud = Math.Min(0.55f, MathF.Pow(h.Hard, 1.25f) * 0.34f) * weight;
        // The harder the blow, the more there is of the high ones; and the softer of the two decides how short it is.
        var bright = Math.Min(ArcadeGrains.Hard(a), ArcadeGrains.Hard(b)) * (0.35f + 0.65f * Math.Min(1, h.Hard / 1.6f));
        var deep = _game!.Kind == CraneKind.Jumbo ? 0.80f : 1;
        Hits(a, at, loud * ArcadeGrains.Rings(a) * (soft && a != ArcadeStuff.Plush ? 0.30f : 1), bright, true, deep * Sized(h.A));
        if (b != a) Hits(b, at, loud * ArcadeGrains.Rings(b) * (soft && b != ArcadeStuff.Plush ? 0.30f : 1), bright, true, deep * Sized(h.B));
    }
    /// <summary>Small ones are higher, and each keeps its own tone.</summary>
    private static float Sized(Solid s) => s.Tag is CraneThing t ? 0.95f + 0.1f * ((uint)(t.Colour * 2654435761u + (uint)(t.Half.X * 1e5f)) % 97 / 97f) : 1;

    private struct Slip { public float Much, Fast; public Vector3 At; }
    private readonly Slip[] _slips = new Slip[4];
    private void Slips()
    {
        Array.Clear(_slips);
        _game!.World.Rubs((a, b, pa, pb, at, fast, force) =>
        {
            var round = (a.Tag ?? b.Tag) is CraneThing { Form: CraneForm.Capsule };
            if (round) fast = (a.Tag is CraneThing ? a : b).Speed.Length();
            if (fast < 0.04f || force < 0.02f) return;
            var (x, y) = (Of(a, pa), Of(b, pb));
            var i = round ? 3 : x == ArcadeStuff.Plush || y == ArcadeStuff.Plush ? 0 : x == ArcadeStuff.Carton || y == ArcadeStuff.Carton ? 1 : 2;
            var much = Math.Min(1, fast / 0.45f) * Math.Min(1, MathF.Sqrt(force / 2));
            ref var s = ref _slips[i];
            (s.Much, s.Fast, s.At) = (s.Much + much, Math.Max(s.Fast, fast), s.At + at * much);
        });
        void Set(ArcadeRub rub, in Slip s, float loud)
        {
            rub.Much = MathF.Min(1, MathF.Sqrt(s.Much) * 0.7f);
            if (s.Much > 0) (rub.At, rub.Fast) = (_place.Of(s.At / s.Much), s.Fast);
            rub.Loud = loud;
        }
        Set(_cloth, _slips[0], 0.16f);
        Set(_card, _slips[1], 0.15f);
        Set(_hard, _slips[2], 0.09f);
        Set(_rolls, _slips[3], 0.16f);
    }
}
