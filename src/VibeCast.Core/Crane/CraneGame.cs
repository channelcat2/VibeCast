using System.Numerics;
using VibeCast.Core.Physics;

namespace VibeCast.Core;

public enum CraneStage { Ready, Steering, Dropping, Closing, Lifting, Carrying, Aiming, Opening, Homing }

public enum CraneNote { Start, Drop, Touch, Grab, Lifted, Open, Home, Hit, Won, Refill, Special }

/// <summary>Something to hear, or to celebrate.</summary>
public readonly record struct CraneEvent(CraneNote Note, Vector3 At, float Hard = 0, CraneThing? Thing = null, int Paint = 0);

/// <summary>What the person wants in this step.</summary>
/// <param name="Go">To the right and away from oneself, never longer than 1.</param>
/// <param name="Press">The button, once.</param>
public readonly record struct CraneInput(Vector2 Go, bool Press);

/// <summary>How a claw holds on.</summary>
public enum CraneGrip
{
    /// <summary>As in a real arcade: it closes firmly, then lets up on the way. Only now and then it holds on all the way.</summary>
    Real,
    /// <summary>It always holds a little, and more after each try that wins nothing.</summary>
    Kind,
    Strong,
    /// <summary>For whoever plays for something to watch: what lies near the claw comes along, often several at once, and hardly anything is dropped.</summary>
    Easy,
}

/// <summary>What the owner of a real machine sets behind its door.</summary>
/// <param name="Once">With <see cref="CraneGrip.Real"/>: the claw holds on all the way about once in so many tries.</param>
/// <param name="Refill">Each prize that was won is replaced at once. Otherwise only when somebody leaves, or when nothing is left.</param>
public sealed record CraneRules(CraneGrip Grip = CraneGrip.Kind, int Once = 6, bool Refill = false);

/// <summary>Something loose in the machine: a prize, or what it is played with.</summary>
public sealed class CraneThing(Solid body, CranePrize? prize)
{
    public Solid Body => body;
    public CranePrize? Prize => prize;
    /// <summary>The soft toy it is, how high it is, or null for a box or a capsule.</summary>
    public ToyModel? Toy { get; init; }
    public float High { get; init; }
    /// <summary>What it lies in, when that is known.</summary>
    public CraneCase? Case { get; init; }
    /// <summary>Half the size of a box. A capsule has its radius in all three.</summary>
    public Vector3 Half { get; init; }
    public CraneForm Form { get; init; }
    public uint Colour { get; init; }
    public bool Won { get; internal set; }
    /// <summary>It is in the machine, and not waiting outside for its turn.</summary>
    public bool In => !body.Away;
    /// <summary>The pieces of a soft toy, the body first. Anything else is all of one piece.</summary>
    public IReadOnlyList<Solid> Limbs { get; init; } = [body];
    /// <summary>Puts all of it somewhere, at rest.</summary>
    public void Put(Vector3 at, Quaternion turn) { foreach (var s in Limbs) s.Put(at, turn); }
    /// <summary>Gives all of it a push.</summary>
    public void Toss(Vector3 speed, Vector3 spin = default) { foreach (var s in Limbs) { s.Wake(); s.Speed += speed + Vector3.Cross(spin, s.At - body.At); s.Spin += spin; } }
}

/// <summary>
/// A crane machine: what is in it, how its arm moves, and what falls into the chute. It knows nothing about pictures or sounds. The floor that prizes lie
/// on is at 0, right is +X, up is +Y, and the person stands at +Z. <see cref="Step"/> goes on by 1/120 of a second. Belongs to one thread.
/// </summary>
public abstract class CraneGame
{
    public const float Dt = 1 / Physical.Rate;
    /// <summary>Whoever does nothing drops the claw after so many seconds.</summary>
    public const float Time = 45;

    public abstract CraneKind Kind { get; }
    public Physical World { get; } = new();
    /// <summary>How wide, high and deep it is inside.</summary>
    public Vector3 Size { get; protected init; }
    /// <summary>What belongs to the machine and is drawn from its parts: the floor, bars, walls of the chute, and the arm.</summary>
    public List<Solid> Built { get; } = [];
    public List<CraneThing> Things { get; } = [];
    /// <summary>Since the last time somebody took them out.</summary>
    public List<CraneEvent> Events { get; } = [];
    /// <summary>Hears of everything that hits something, with both sides of it.</summary>
    public Action<Hit>? Heard { get; set; }

    public CraneStage Stage { get; private set; } = CraneStage.Ready;
    /// <summary>For how long it has been in this stage.</summary>
    public float Since { get; private set; }
    /// <summary>What was won in this try so far, and in the last one.</summary>
    public IReadOnlyList<CranePrize> Got => _got;
    private readonly List<CranePrize> _got = [];
    /// <summary>A try is over, with what was won in it.</summary>
    public event Action<IReadOnlyList<CranePrize>>? Played;
    /// <summary>The seconds that are left to steer, or null while nobody does.</summary>
    public float? Left => Steers ? Math.Max(0, Time - Since) : null;

    /// <summary>The stick moves the arm now.</summary>
    public bool Steers => Stage is CraneStage.Steering or CraneStage.Aiming;

    /// <summary>How kind the machine is, from 0 to 1, and how many tries in a row have won nothing.</summary>
    public float Help { get; set; } = 0.35f;
    public int Misses { get; private set; }
    protected float Luck => Rules.Grip switch { CraneGrip.Real => 0.35f, CraneGrip.Strong or CraneGrip.Easy => 1, _ => Math.Clamp(Help + Misses * 0.09f, 0, 1) };
    /// <summary>Can be changed at any time, and counts from the next try on.</summary>
    public CraneRules Rules { get; set; } = new();
    /// <summary>In this try the claw holds on all the way. Nobody is told.</summary>
    protected bool Holds { get; private set; }
    private int _weak;
    private bool _helped;
    private void Decide()
    {
        // As the counter in such a machine does it: by chance, but it never lets anybody wait for much longer than it should.
        Holds = _helped || Chance.NextSingle() * Rules.Once < 1 || _weak + 1 >= Rules.Once * 1.6f;
        (_weak, _helped) = (Holds ? 0 : _weak + 1, false);
    }

    protected Random Chance { get; }
    protected IReadOnlyList<CranePrize> Prizes { get; }
    /// <summary>The prizes have pictures, so they are boxes where nothing else is asked for.</summary>
    protected bool Pictured { get; }
    private int _next;

    // ---- The arm ----

    /// <summary>Where the carriage is under the roof, and how it moves.</summary>
    public Vector3 Carriage { get; protected set; }
    public Vector3 CarriageSpeed { get; private set; }
    protected float Fast = 0.26f, Quick = 1.3f;
    /// <summary>Where the carriage may go, in X and Z, and where it goes when nobody steers.</summary>
    public (Vector2 From, Vector2 To) Room { get; protected set; }
    protected Vector2 Home { get; set; }
    protected CraneArm Arm { get; set; } = null!;
    public CraneArm TheArm => Arm;
    /// <summary>A second press while the arm goes down stops it there.</summary>
    public virtual bool Stops => false;
    /// <summary>What falls below this has been won.</summary>
    protected virtual float Below => -0.16f;

    protected CraneGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed)
    {
        Prizes = prizes.Count > 0 ? prizes : [.. ToyModel.All.Select(t => new CranePrize(t.Id, t.Name) { Rarity = t.Rarity })];
        (Pictured, Chance) = (pictured, new Random(seed));
        // In no order, so that a heap looks different each time.
        _bag = [.. Prizes.OrderBy(_ => Chance.Next())];
    }

    public static CraneGame Of(CraneKind kind, IReadOnlyList<CranePrize> prizes, bool pictured = false, int? seed = null, CraneRules? rules = null)
    {
        var s = seed ?? Random.Shared.Next();
        CraneGame g = kind switch
        {
            CraneKind.Classic or CraneKind.Capsules or CraneKind.Jumbo => new ClawGame(kind, prizes, pictured, s),
            CraneKind.Bridge => new BridgeGame(prizes, pictured, s),
            CraneKind.Rings => new RingGame(prizes, pictured, s),
            CraneKind.Tower => new TowerGame(prizes, pictured, s),
            CraneKind.Takoyaki => new TakoyakiGame(prizes, pictured, s),
            _ => new SweetsGame(prizes, pictured, s),
        };
        if (rules is not null) g.Rules = rules;
        g.Fill();
        g.Events.Clear();
        return g;
    }

    /// <summary>Puts everything in and lets it come to rest. Takes a moment, so not on the thread of the pages.</summary>
    protected abstract void Fill();
    /// <summary>Somebody of the staff comes and puts the prizes back to where they were.</summary>
    public void Tidy() { foreach (var t in Things) if (!t.Won) t.Body.Wake(); Misses++; _helped = true; Again(); Events.Add(new(CraneNote.Refill, default)); }
    /// <summary>Somebody leaves the machine: what was won is replaced for the next one.</summary>
    public void Restock() => _restocks = true;
    private bool _restocks;
    /// <summary>What was won may be replaced now. Not while somebody plays, unless nothing is left.</summary>
    protected bool Refills { get { if (!Things.Any(t => t is { Prize: not null, Won: false } && Reaches(t))) _restocks = true; return Rules.Refill || _restocks; } }
    /// <summary>The arm can get to it.</summary>
    protected virtual bool Reaches(CraneThing t) => true;
    /// <summary>All of it is there again.</summary>
    protected void Full() => _restocks = false;
    protected void Remove(CraneThing t) { foreach (var s in t.Limbs) World.Remove(s); Things.Remove(t); }
    protected virtual void Again() { }

    // ---- What there is to win ----

    private readonly List<CranePrize> _bag;
    protected CranePrize Next() => _bag[_next++ % _bag.Count];
    protected CraneForm FormOf(CranePrize p, CraneForm usual) => p.Form != CraneForm.Auto ? p.Form : Pictured || p.Kind != CraneKindOf.None ? CraneForm.Box : usual;
    protected static float SizeOf(CranePrize p) => p.Size switch { CraneSize.Small => 0.88f, CraneSize.Large => 1.12f, _ => 1f };
    public static uint ColourOf(CraneRarity r) => r switch { CraneRarity.Uncommon => 0x3FBF5F, CraneRarity.Rare => 0x2F8CFF, CraneRarity.Epic => 0xA24BFF, CraneRarity.Legendary => 0xFFB01F, _ => 0xD9DEE6 };

    protected CraneThing Toy(CranePrize p, float high)
    {
        var toy = ToyModel.All.FirstOrDefault(t => t.Id == p.Id) ?? ToyModel.All[(int)((uint)Hash(p.Id) % (uint)ToyModel.All.Length)];
        // Its head, arms and ears are pieces of their own, sewn on. They don't mind each other.
        var family = 100 + _toys++;
        Solid[] limbs = [.. Enumerable.Range(0, toy.Bones).Select(b => World.Add(new Solid(toy.Parts(high, b)) { Drag = b == 0 ? 0.25f : 0.5f, SpinDrag = b == 0 ? 1.4f : 3, Family = family }))];
        foreach (var s in limbs) s.Put(default, Quaternion.Identity);
        foreach (var (i, s) in toy.Seams.Index()) World.Add(new Seam(limbs[s.To], limbs[i + 1], s.At * high, s.Hertz * MathF.Sqrt(0.185f / high)));
        return Put(new(limbs[0], p) { Toy = toy, High = high, Form = CraneForm.Plush, Limbs = limbs });
    }
    protected CraneThing Box(CranePrize p, Vector3 half, float density = 170, float friction = 0.42f, IEnumerable<Part>? more = null) =>
        Put(new(World.Add(new Solid([Part.Block(Vector3.Zero, half).Of(friction, 0.08f, density: density), .. more ?? []]) { Drag = 0.1f, SpinDrag = 0.5f }), p) { Half = half, Form = CraneForm.Box, Colour = ColourOf(p.Rarity), Case = CraneCase.Of(p) });
    /// <summary>Half the size of what lies where a plain box of that half would.</summary>
    protected static Vector3 Sized(CranePrize p, Vector3 half) => CraneCase.Of(p)?.In(half) ?? half;
    protected CraneThing Capsule(CranePrize? p, float radius, uint colour, float density = 160, float bounce = 0.30f, float roll = 0.0012f) =>
        Put(new(World.Add(new Solid([Part.Ball(Vector3.Zero, radius).Of(0.40f, bounce, roll: roll, density: density)]) { Drag = 0.1f, SpinDrag = 0.5f }), p) { Half = new(radius), Form = CraneForm.Capsule, Colour = colour });
    private CraneThing Put(CraneThing t) { foreach (var s in t.Limbs) s.Tag = t; Things.Add(t); return t; }
    private int _toys;
    private static int Hash(string s) { var h = 17; foreach (var c in s) h = h * 31 + c; return h; }

    protected Quaternion Any() => Quaternion.CreateFromYawPitchRoll(Chance.NextSingle() * 6.28f, Chance.NextSingle() * 6.28f, Chance.NextSingle() * 6.28f);
    protected float Between(float a, float b) => a + (b - a) * Chance.NextSingle();

    protected Solid Build(IEnumerable<Part> parts) { var s = World.Add(new Solid(parts, true)); Built.Add(s); return s; }
    /// <summary>Goes on without anybody looking until things lie still, or for so long.</summary>
    protected void Settle(float seconds) { for (var i = 0; i < seconds * Physical.Rate; i++) { Hang(); World.Step(); if (i > 60 && Things.All(t => t.Body.Asleep || t.Body.Away)) break; } }

    /// <summary>Four walls of glass around what is inside, down into the chute.</summary>
    protected IEnumerable<Part> Glass(float deep = 0.6f)
    {
        var (w, h, d) = (Size.X / 2, (Size.Y + deep) / 2, Size.Z / 2);
        var y = h - deep;
        foreach (var g in new[] { -1, 1 })
        {
            yield return Part.Block(new(g * (w + 0.05f), y, 0), new(0.05f, h, d + 0.1f)).Of(0.18f, 0.1f);
            yield return Part.Block(new(0, y, g * (d + 0.05f)), new(w + 0.1f, h, 0.05f)).Of(0.18f, 0.1f);
        }
    }

    // ---- Playing ----

    private void Turn(CraneStage to) => (Stage, Since) = (to, 0);
    private float _late;
    private bool _touched;

    public void Step(in CraneInput input)
    {
        Since += Dt;
        var press = input.Press;
        switch (Stage)
        {
            case CraneStage.Ready:
                if (this is DropGame) Arm.Close(1); else Arm.Open();
                if (input.Go != default || press)
                {
                    _got.Clear();
                    Decide();
                    Release(true);
                    Turn(CraneStage.Steering);
                    Events.Add(new(CraneNote.Start, Carriage));
                    if (input.Go == default) break;
                    goto case CraneStage.Steering;
                }
                Steer(default);
                break;
            case CraneStage.Steering:
                Steer(input.Go);
                if (this is DropGame)
                {
                    if (press && Since > 0.15f || Since > Time && Since % 1 < Dt) Release(false);
                    if (Opens) Arm.Open(); else Arm.Close(1);
                    if (Done) { Turn(CraneStage.Homing); _late = 0; }
                    break;
                }
                if (press && Since > 0.15f || Since > Time) { _touched = false; Turn(CraneStage.Dropping); Events.Add(new(CraneNote.Drop, Carriage)); }
                break;
            case CraneStage.Dropping:
                Steer(default);
                if (CarriageSpeed.LengthSquared() > 0.0009f) break;
                var landed = Arm.Lower();
                if (Arm.Touches && !_touched) { _touched = true; Events.Add(new(CraneNote.Touch, Arm.Tip)); }
                if (landed || press && Stops && Since > 0.2f) { Turn(CraneStage.Closing); Events.Add(new(CraneNote.Grab, Arm.Tip)); }
                break;
            case CraneStage.Closing:
                Steer(default);
                Arm.Hold();
                if (Arm.Close(1) && Since > 0.35f || Since > 1.1f) Turn(CraneStage.Lifting);
                break;
            case CraneStage.Lifting:
                Steer(default);
                Arm.Close(Grip(false));
                if (Arm.Raise()) { Turn(Empty ? CraneStage.Steering : CraneStage.Carrying); Events.Add(new(CraneNote.Lifted, Arm.Tip)); }
                break;
            case CraneStage.Carrying:
                Arm.Close(Grip(true));
                Arm.Hold();
                if (GoTo(Over) && Since > 0.3f)
                {
                    if (Aims) { Turn(CraneStage.Aiming); break; } Turn(CraneStage.Opening);
                    Events.Add(new(CraneNote.Open, Arm.Tip));
                }
                break;
            case CraneStage.Aiming:
                Steer(input.Go);
                Arm.Close(1);
                if (press && Since > 0.15f || Since > Time) { Turn(CraneStage.Opening); Events.Add(new(CraneNote.Open, Arm.Tip)); }
                break;
            case CraneStage.Opening:
                Steer(default);
                if (Arm.Open() && Since > 0.7f || Since > 1.4f) { Turn(CraneStage.Homing); _late = 0; }
                break;
            case CraneStage.Homing:
                GoTo(Rest);
                Arm.Raise();
                // What still rolls may fall in yet.
                _late += Dt;
                if (_late > 0.6f && Calm || _late > Patience)
                {
                    if (Another(_got.Count > 0)) { Turn(CraneStage.Steering); Events.Add(new(CraneNote.Home, Carriage)); break; }
                    Misses = _got.Count == 0 ? Misses + 1 : 0;
                    Turn(CraneStage.Ready);
                    Events.Add(new(CraneNote.Home, Carriage));
                    Played?.Invoke([.. _got]);
                }
                break;
        }
        Before();
        Hang();
        World.Step();
        if (Heard is { } heard) foreach (var h in World.Hits) heard(h);
        foreach (var h in World.Hits) if (h.Hard > 0.12f) Events.Add(new(CraneNote.Hit, h.At, h.Hard, h.B.Tag as CraneThing ?? h.A.Tag as CraneThing, h.A.Tag is null ? h.PartA.Paint : h.B.Tag is null ? h.PartB.Paint : 0));
        foreach (var t in Things)
        {
            if (t.Won || t.Body.Away || !Falls(t)) continue;
            t.Won = true;
            if (t.Prize is not { } p) { Lost(t); continue; }
            _got.Add(p);
            Events.Add(new(CraneNote.Won, t.Body.At, 0, t));
        }
        After();
        if (Events.Count > 400) Events.RemoveRange(0, 200);
    }

    /// <summary>For machines where one drops something while one steers: a try begins, or the button was pressed.</summary>
    protected virtual bool Release(bool begins) => false;
    /// <summary>Nothing is left to drop in this try, and the bucket is open just now.</summary>
    protected virtual bool Done => false;
    protected virtual bool Opens => false;

    /// <summary>One also steers what the arm holds, and lets it go with another press.</summary>
    protected virtual bool Aims => false;
    /// <summary>The arm came up with nothing, and that doesn't count.</summary>
    protected virtual bool Empty => false;
    /// <summary>Where the arm goes by itself with what it holds.</summary>
    protected virtual Vector2 Over => Home;
    /// <summary>The arm may go down once more in the same try.</summary>
    protected virtual bool Another(bool won) => false;
    /// <summary>For how many seconds what still moves is waited for.</summary>
    protected virtual float Patience => 4;

    /// <summary>Where the carriage waits for the next try.</summary>
    protected virtual Vector2 Rest => Home;
    protected virtual bool Falls(CraneThing t) => t.Body.At.Y < Below;
    /// <summary>Something that is no prize went down.</summary>
    protected virtual void Lost(CraneThing t) { }
    /// <summary>Whether anything could still fall in.</summary>
    protected virtual bool Calm => Things.All(t => t.Won || t.Body.Away || t.Body.Asleep || t.Body.Speed.LengthSquared() < 0.0016f);
    /// <summary>How strongly the arm holds on, from 0 to 1, while it goes up and while it goes home.</summary>
    protected virtual float Grip(bool home) => 0.45f + 0.55f * Luck;
    protected virtual void Before() => Gather();

    // ---- What comes along by itself ----

    /// <summary>Everything about the grip is made for easy wins.</summary>
    protected bool Easy => Rules.Grip == CraneGrip.Easy;
    /// <summary>How many times larger than the usual one the claw is.</summary>
    protected virtual float Large => 1;
    /// <summary>The middle between its prongs.</summary>
    protected virtual Vector3 Middle => Arm.Tip + new Vector3(0, 0.045f * Large, 0);
    private readonly List<(CraneThing Thing, Vector3 Off)> _along = [];
    private bool _gathered;
    /// <summary>
    /// With the easy grip some of what lies nearest comes with the claw, one to four of them. They keep how they lie to each other, a little closer together,
    /// and are pulled by springs that let go only when something is really stuck. Everything still pushes and leans on everything.
    /// </summary>
    private void Gather()
    {
        if (!Easy || this is DropGame) return;
        if (Stage is not (CraneStage.Closing or CraneStage.Lifting or CraneStage.Carrying)) { _along.Clear(); _gathered = false; return; }
        if (!_gathered && Since > 0.05f)
        {
            _gathered = true;
            var most = Chance.Next(10) switch { < 4 => 1, < 7 => 2, < 9 => 3, _ => 4 };
            var near = Things.Where(t => t is { Prize: not null, Won: false, In: true }).Select(t => (Thing: t, Far: Reach(t))).Where(t => t.Far < 0.17f * Large).OrderBy(t => t.Far).Take(most).Select(t => t.Thing).ToList();
            if (near.Count == 0) return;
            var all = near.Aggregate(Vector3.Zero, (a, t) => a + Core(t)) / near.Count;
            foreach (var t in near) _along.Add((t, (Core(t) - all) * new Vector3(0.75f, 1, 0.75f)));
        }
        var hub = Arm.Pieces[0];
        var soft = Stage == CraneStage.Closing ? Math.Min(1, Since / 0.3f) : 1;
        for (var i = _along.Count - 1; i >= 0; i--)
        {
            var (t, off) = _along[i];
            var to = Middle + off - Core(t);
            if (to.Length() > 0.30f * Large) { _along.RemoveAt(i); continue; }
            var a = to * (300 / Large) + (hub.Speed - t.Body.Speed) * 24 + new Vector3(0, 9.81f, 0);
            if (a.Length() > 45) a *= 45 / a.Length();
            foreach (var s in t.Limbs) { s.Wake(); s.Speed += a * soft * Dt; s.Spin *= 1 - 3 * soft * Dt; }
        }
    }
    /// <summary>How far it is from the middle of the claw. Across counts less than up and down when the claw lies on top of a heap.</summary>
    private float Reach(CraneThing t) => ((Core(t) - Middle) * new Vector3(1, 0.7f, 1)).Length();
    /// <summary>The middle of all its weight.</summary>
    protected static Vector3 Core(CraneThing t)
    {
        var (sum, all) = (Vector3.Zero, 0f);
        foreach (var s in t.Limbs) (sum, all) = (sum + s.At * s.Mass, all + s.Mass);
        return sum / all;
    }
    /// <summary>For what has to be done in each step, such as filling up.</summary>
    protected virtual void After() { }

    private void Steer(Vector2 go)
    {
        if (go.LengthSquared() > 1) go = Vector2.Normalize(go);
        var wish = new Vector3(go.X, 0, -go.Y) * Fast;
        var d = wish - CarriageSpeed;
        var most = Quick * Dt;
        CarriageSpeed += d.Length() > most ? d * (most / d.Length()) : d;
        Go();
    }

    protected bool GoTo(Vector2 to)
    {
        var d = new Vector3(to.X - Carriage.X, 0, to.Y - Carriage.Z);
        var l = d.Length();
        if (l < 0.0015f) { Steer(default); return CarriageSpeed.Length() < 0.01f; }
        var pace = Math.Min(Fast, MathF.Sqrt(2 * Quick * 0.55f * l));
        var wish = d / l * pace;
        var e = wish - CarriageSpeed;
        var most = Quick * Dt;
        CarriageSpeed += e.Length() > most ? e * (most / e.Length()) : e;
        Go();
        return false;
    }

    private void Go()
    {
        var was = Carriage;
        var to = Carriage + CarriageSpeed * Dt;
        to.X = Math.Clamp(to.X, Room.From.X, Room.To.X);
        to.Z = Math.Clamp(to.Z, Room.From.Y, Room.To.Y);
        Carriage = to;
        CarriageSpeed = (to - was) / Dt;
    }

    private void Hang() => Arm.Hang(Carriage, CarriageSpeed);
}

/// <summary>What hangs under the carriage.</summary>
public abstract class CraneArm
{
    /// <summary>Its pieces, to draw them.</summary>
    public List<Solid> Pieces { get; } = [];
    /// <summary>Between its prongs, at their ends.</summary>
    public abstract Vector3 Tip { get; }
    /// <summary>Where the cord or the pole begins at the arm.</summary>
    public abstract Vector3 Top { get; }
    /// <summary>It lies on something.</summary>
    public abstract bool Touches { get; }
    /// <summary>One step down. True when it can't go on.</summary>
    public abstract bool Lower();
    /// <summary>One step up. True when it is at the top.</summary>
    public abstract bool Raise();
    /// <summary>It neither goes up nor down.</summary>
    public abstract void Hold();
    /// <summary>True when it is as closed as it gets. Less than nothing lets the prongs of a claw sag open.</summary>
    public abstract bool Close(float grip);
    public abstract bool Open();
    internal abstract void Hang(Vector3 carriage, Vector3 speed);
}
