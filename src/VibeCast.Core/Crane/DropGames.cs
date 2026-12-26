using System.Numerics;
using VibeCast.Core.Physics;

namespace VibeCast.Core;

/// <summary>A small bucket of two halves that open below. It holds what was put into it, and sways as it goes.</summary>
public sealed class BucketArm : CraneArm
{
    private readonly Solid _head;
    private readonly Hinge[] _halves = new Hinge[2];
    private readonly Guide _guide;
    private readonly float _long, _k;

    public BucketArm(Physical world, Vector3 carriage, float @long, float k)
    {
        (_long, _k) = (@long, k);
        Vector3 V(float x, float y, float z) => new Vector3(x, y, z) * k;
        _head = world.Add(new Solid([Part.Block(V(0, -0.016f, 0.050f), V(0.050f, 0.006f, 0.003f), round: 0.003f * k).Of(0.3f, paint: CranePaint.White), Part.Block(V(0, -0.016f, -0.050f), V(0.050f, 0.006f, 0.003f), round: 0.003f * k).Of(0.3f, paint: CranePaint.White),
            Part.Rod(V(-0.050f, -0.016f, -0.050f), V(-0.050f, -0.016f, 0.050f), 0.006f * k).Of(0.3f, paint: CranePaint.Pink), Part.Rod(V(0.050f, -0.016f, -0.050f), V(0.050f, -0.016f, 0.050f), 0.006f * k).Of(0.3f, paint: CranePaint.Pink),
            Part.Rod(V(0, 0.02f, 0), V(0, 0.035f, 0), 0.010f * k).In(CranePaint.Chrome, true), Part.Rod(V(0, 0.022f, 0), V(0, -0.012f, 0.050f), 0.003f * k).In(CranePaint.Chrome, true), Part.Rod(V(0, 0.022f, 0), V(0, -0.012f, -0.050f), 0.003f * k).In(CranePaint.Chrome, true)], mass: 0.6f)
        { Restless = true, Family = 1, SpinDrag = 2, Tag = this });
        _head.Put(carriage - Vector3.UnitY * _long, Quaternion.Identity);
        Pieces.Add(_head);
        for (var i = 0; i < 2; i++)
        {
            var g = i == 0 ? -1 : 1;
            Part Plate(float x0, float y0, float x1, float y1)
            {
                var (a, b) = (V(g * x0, y0, 0), V(g * x1, y1, 0));
                return Part.Block((a + b) / 2, new(Vector3.Distance(a, b) / 2, 0.0008f * k, 0.047f * k), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(b.Y - a.Y, b.X - a.X)), 0.0014f * k).Of(0.12f, 0.1f, paint: CranePaint.Acrylic);
            }
            Part End(float z) => Part.Block(V(g * 0.0265f, -0.050f, z), V(0.0265f, 0.030f, 0.0008f), round: 0.0012f * k).Of(0.12f, 0.1f, paint: CranePaint.Acrylic);
            var half = world.Add(new Solid([Plate(0.054f, -0.018f, 0.054f, -0.058f), Plate(0.054f, -0.058f, 0.001f, -0.084f), End(0.047f), End(-0.047f)], mass: 0.08f) { Restless = true, Family = 1, SpinDrag = 1, Tag = this });
            half.Put(_head.Origin, Quaternion.Identity);
            Pieces.Add(half);
            _halves[i] = world.Add(new Hinge(_head, half, _head.Origin + V(g * 0.050f, -0.016f, 0), new(0, 0, g)) { Least = 0, Most = 1.25f });
        }
        _guide = world.Add(new Guide(_head, Vector3.Zero) { Side = (4, 0.85f, 40), Rise = (16, 1, 40), Lean = (4, 0.9f, 2) });
    }
    public override Vector3 Tip => _head.Out(new(0, -0.084f * _k, 0));
    public override Vector3 Top => _head.Out(new(0, 0.03f * _k, 0));
    public Vector3 Inside => _head.Out(new(0, -0.045f * _k, 0));
    public override bool Touches => false;
    public override bool Lower() => true;
    public override bool Raise() => true;
    public override void Hold() { }
    public override bool Close(float grip) { var all = true; foreach (var h in _halves) { (h.Wish, h.Strength) = (-9, 1.5f); all &= h.Angle < 0.03f; } return all; }
    public override bool Open() { foreach (var h in _halves) (h.Wish, h.Strength) = (16, 1.5f); return true; }
    internal override void Hang(Vector3 carriage, Vector3 speed) => (_guide.To, _guide.ToSpeed) = (carriage - Vector3.UnitY * _long, speed);
}

/// <summary>Machines where one lets something fall, and does so while one steers: the way the arm swings goes along.</summary>
public abstract class DropGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : CraneGame(prizes, pictured, seed)
{
    /// <summary>How many times one may still drop something in this try.</summary>
    public int Balls { get; protected set; }
    /// <summary>What is in the bucket.</summary>
    protected List<CraneThing> Loaded { get; } = [];
    protected override float Grip(bool home) => 1;
}

/// <summary>Takoyaki: balls hop over a plate full of hollows, like the pan for the dumplings of that name. One that stays in the golden hollow opens the flap under the prize.</summary>
public sealed class TakoyakiGame : DropGame
{
    public override CraneKind Kind => CraneKind.Takoyaki;
    public const int Wide = 6, Deep = 5;
    public const float Pitch = 0.0660f, Mouth = 0.0250f, Ball = 0.0190f;
    private const float Hollow = 0.0275f; // The radius of the ball that such a hollow is cut with.
    private static readonly float Lift = MathF.Sqrt(Hollow * Hollow - Mouth * Mouth);
    /// <summary>The middle of the plate, and which hollow is which: 0 plain, 1 gives another ball, 2 wins.</summary>
    public static readonly Vector3 Plate = new(0.170f, 0, -0.03f);
    public int[] Hollows { get; } = new int[Wide * Deep];
    private readonly Solid _flap;
    private readonly Vector3 _stage = new(-0.305f, 0.10f, -0.04f);
    private readonly List<CraneThing> _prizes = [];
    private float _open, _next;
    private readonly HashSet<CraneThing> _counted = [];

    public TakoyakiGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : base(prizes, pictured, seed)
    {
        Size = new(0.92f, 0.72f, 0.60f);
        (Fast, Quick) = (0.30f, 1.1f);
        var (w, d) = (Size.X / 2, Size.Z / 2);
        var (hx, hz) = (Wide * Pitch / 2 + 0.006f, Deep * Pitch / 2 + 0.006f);
        Build([.. Glass(), Part.Ground(Surface).Of(0.35f, 0.2f), Part.Block(Plate - new Vector3(0, 0.02f + 0.03f, 0), new(hx, 0.001f, hz)).In(CranePaint.Red, true),
            // A wall between the plate and the prize, and a low rim that balls can leap over.
            Part.Block(new(-0.115f, 0.10f, 0), new(0.003f, 0.24f, d)).Of(0.15f, 0.4f, paint: CranePaint.Acrylic),
            Part.Rod(Plate + new Vector3(-hx, 0.002f, -hz), Plate + new Vector3(hx, 0.002f, -hz), 0.005f).Of(0.2f, 0.5f, paint: CranePaint.Gold), Part.Rod(Plate + new Vector3(-hx, 0.002f, hz), Plate + new Vector3(hx, 0.002f, hz), 0.005f).Of(0.2f, 0.5f, paint: CranePaint.Gold),
            Part.Rod(Plate + new Vector3(-hx, 0.002f, -hz), Plate + new Vector3(-hx, 0.002f, hz), 0.005f).Of(0.2f, 0.5f, paint: CranePaint.Gold), Part.Rod(Plate + new Vector3(hx, 0.002f, -hz), Plate + new Vector3(hx, 0.002f, hz), 0.005f).Of(0.2f, 0.5f, paint: CranePaint.Gold)]);
        _flap = Build([Part.Block(new(0.10f, 0, 0), new(0.10f, 0.006f, 0.12f), round: 0.002f).Of(0.4f, paint: CranePaint.White)]);
        _flap.Put(_stage + new Vector3(-0.10f, -0.008f, 0), Quaternion.Identity);
        Room = (new(-0.02f, -d + 0.075f), new(w - 0.075f, d - 0.075f));
        Home = new(-0.02f, d - 0.10f);
        Carriage = new(Home.X, Size.Y - 0.05f, Home.Y);
        Arm = new BucketArm(World, Carriage, 0.18f, 0.62f);
        Built.AddRange(Arm.Pieces);
    }

    /// <summary>The middle of a hollow, at the height of the plate.</summary>
    public static Vector3 At(int i) => Plate + new Vector3((i % Wide - (Wide - 1) / 2f) * Pitch, 0, (i / Wide - (Deep - 1) / 2f) * Pitch);

    /// <summary>The plate with its hollows. Beside it is nothing: what goes over the rim is gone.</summary>
    private static Vector4 Surface(Vector3 p)
    {
        var (x, z) = (p.X - Plate.X, p.Z - Plate.Z);
        var (hx, hz) = (Wide * Pitch / 2 + 0.006f, Deep * Pitch / 2 + 0.006f);
        if (Math.Abs(x) > hx || Math.Abs(z) > hz)
        {
            var edge = new Vector3(Math.Clamp(x, -hx, hx), Math.Min(p.Y, 0), Math.Clamp(z, -hz, hz));
            var o = new Vector3(x, p.Y, z) - edge;
            var l = o.Length();
            return p.Y < -0.05f || l < 1e-5f ? new(0, 1, 0, 1) : new(o / l, l);
        }
        // What fell beside the plate may roll on under it. Were it still in the plate there, it would be shot up through it.
        if (p.Y < -0.03f) return new(0, 1, 0, 1);
        var i = Math.Clamp((int)MathF.Floor(x / Pitch + Wide / 2f), 0, Wide - 1) + Wide * Math.Clamp((int)MathF.Floor(z / Pitch + Deep / 2f), 0, Deep - 1);
        var d = p - At(i);
        var flat = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        if (flat >= Mouth) return new(0, 1, 0, p.Y);
        var c = d - new Vector3(0, Lift, 0);
        var far = c.Length();
        if (far > 1e-5f && c.Y / far * Hollow < -Lift) return new(-c / far, Hollow - far);
        // Over the opening: the rim is the nearest.
        var rim = (flat < 1e-5f ? Vector3.UnitX : new Vector3(d.X, 0, d.Z) / flat) * Mouth;
        var away = d - rim;
        var k = away.Length();
        return k < 1e-5f ? new(0, 1, 0, 0) : new(away / k, k);
    }

    protected override float Below => -0.30f;
    protected override bool Falls(CraneThing t) => t.Body.At.Y < Below;
    protected override void Fill() { Deal(); Place(); Settle(1.5f); Load(); Settle(1); }

    private void Deal()
    {
        Array.Clear(Hollows);
        void Mark(int what) { for (var tries = 0; tries < 200; tries++) { var i = Chance.Next(1, Wide - 1) + Wide * Chance.Next(1, Deep - 1); if (Hollows[i] == 0) { Hollows[i] = what; return; } } }
        for (var i = 0; i < (Easy ? 10 : Luck > 0.75f ? 3 : Luck > 0.3f ? 2 : 1); i++) Mark(2);
        for (var i = 0; i < 4; i++) Mark(1);
    }

    private void Place()
    {
        _prizes.Clear();
        // For easy wins there are two or three, one behind the other.
        var many = Easy ? Chance.Next(2, 4) : 1;
        for (var i = 0; i < many; i++) Place((i - (many - 1) / 2f) * 0.062f);
    }
    private void Place(float z)
    {
        var p = Next();
        var t = FormOf(p, CraneForm.Plush) == CraneForm.Plush ? Toy(p, 0.20f * SizeOf(p)) : Box(p, Sized(p, new Vector3(0.062f, 0.088f, 0.036f) * SizeOf(p)), 150);
        t.Put(_stage + new Vector3(0, t.Toy is null ? t.Half.Y + 0.001f : t.High * 0.5f, z), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.25f));
        _prizes.Add(t);
    }

    /// <summary>One ball into the closed bucket.</summary>
    private void Load()
    {
        Arm.Close(1);
        var t = Capsule(null, Ball, 0xFF8A2B, 60, 0.60f - 0.25f * Luck, 0.0006f);
        t.Body.Drag = 0.15f;
        t.Body.Put(((BucketArm)Arm).Inside + new Vector3(0, 0.004f, 0), Quaternion.Identity);
        t.Body.Speed = CarriageSpeed;
        Loaded.Add(t);
        _next = 0;
    }

    protected override void Lost(CraneThing t) => t.Body.Away = true;
    protected override bool Calm => _open == 0 && Things.Where(t => t.Prize is null && !t.Won && !Loaded.Contains(t)).All(t => t.Body.Asleep || t.Body.Speed.LengthSquared() < 0.0004f) || false;
    protected override bool Release(bool begins)
    {
        if (begins)
        {
            // The balls of the last try roll away, and the hollows are dealt anew.
            foreach (var t in Things.Where(t => t.Prize is null && !Loaded.Contains(t)).ToList()) Remove(t);
            _counted.Clear();
            Balls = Easy ? 4 : 3;
            return true;
        }
        if (Loaded.Count == 0) return true;
        Balls--;
        Loaded.Clear();
        _next = 0.001f;
        Events.Add(new(CraneNote.Open, Arm.Tip));
        return true;
    }
    protected override bool Over => Balls <= 0 && Loaded.Count == 0 && _next == 0 && Calm;
    protected override bool Opens => _next is > 0 and < 0.45f;

    protected override void Before()
    {
        if (_next > 0) { _next += Dt; if (_next > 0.8f) { if (Balls > 0) Load(); else _next = 0; } }
        else if (Loaded.Count == 0 && Stage == CraneStage.Ready) Load();
        foreach (var t in Things)
        {
            if (t.Prize is not null || t.Won || Loaded.Contains(t) || _counted.Contains(t) || t.Body.Speed.LengthSquared() > 0.0025f || t.Body.At.Y > Ball) continue;
            for (var i = 0; i < Hollows.Length; i++)
            {
                var d = t.Body.At - At(i);
                if (d.X * d.X + d.Z * d.Z > 0.008f * 0.008f) continue;
                _counted.Add(t);
                if (Hollows[i] == 1) { Balls++; Events.Add(new(CraneNote.Special, t.Body.At, 1, t)); if (_next == 0 && Loaded.Count == 0) _next = 0.001f; }
                if (Hollows[i] == 2 && _open == 0) { _open = Dt; Events.Add(new(CraneNote.Special, t.Body.At, 2, t)); }
                break;
            }
        }
        // The flap swings away under the prize.
        _flap.Spin = Vector3.Zero;
        if (_open <= 0) return;
        _open += Dt;
        if (_open is > 0.5f and < 0.85f) _flap.Spin = new(0, 0, -MathF.PI / 2 / 0.35f);
        _flap.At = _stage + new Vector3(-0.10f, -0.008f, 0) + Vector3.Transform(_flap.Middle, _flap.Turn);
        if (_open > 0.5f) foreach (var s in _prizes.SelectMany(p => p.Limbs)) s.Wake();
        if (_open < 2.2f || _prizes.Any(p => !p.Won) && _open < 5) return;
        _flap.Put(_stage + new Vector3(-0.10f, -0.008f, 0), Quaternion.Identity);
        _open = 0;
        _fresh = true;
    }
    private bool _fresh;
    protected override void After()
    {
        if (!_fresh || Stage != CraneStage.Ready || Since < 0.5f) return;
        _fresh = false;
        foreach (var old in _prizes) if (Things.Contains(old)) Remove(old);
        Deal();
        Place();
        Events.Add(new(CraneNote.Refill, _prizes[0].Body.At, 0, _prizes[0]));
    }
    protected override void Again() => Deal();
}

/// <summary>Sweets: a bucket of candy falls on a shelf that goes to and fro and pushes everything towards the edge. The prizes that go over it are won.</summary>
public sealed class SweetsGame : DropGame
{
    public override CraneKind Kind => CraneKind.Sweets;
    private const float Edge = 0.150f, Out = 0.010f, In = -0.110f, High = 0.045f, Back = -0.150f;
    private readonly Solid _pusher;
    private float _time, _next;
    /// <summary>How many sweets went over the edge.</summary>
    public int Candy { get; private set; }
    private const int Sweets_ = 96;
    private int Prizes_ => Easy ? 12 : 5;
    private int Each => Easy ? 15 : 9;

    public SweetsGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : base(prizes, pictured, seed)
    {
        Size = new(0.62f, 0.72f, 0.60f);
        (Fast, Quick) = (0.26f, 1.1f);
        var (w, d) = (Size.X / 2, Size.Z / 2);
        Build([.. Glass(), Part.Block(new(0, -0.03f, (Edge - d) / 2), new(w, 0.03f, (Edge + d) / 2)).Of(0.22f, paint: CranePaint.Mint), Part.Rod(new(-w, -0.010f, Edge), new(w, -0.010f, Edge), 0.010f).Of(0.2f, paint: CranePaint.Pink),
            Part.Block(new(0, High + 0.004f + 0.13f, (Back - d) / 2), new(w, 0.13f, (Back + d) / 2)).Of(0.15f, paint: CranePaint.Violet)]);
        _pusher = Build([Part.Block(Vector3.Zero, new(w - 0.001f, High / 2, 0.16f)).Of(0.42f, paint: CranePaint.Yellow), Part.Rod(new(-w, 0, 0.1555f), new(w, 0, 0.1555f), 0.009f).In(CranePaint.Pink, true)]);
        Room = (new(-w + 0.075f, -0.08f), new(w - 0.075f, 0.06f));
        Home = new(0, 0);
        Carriage = new(0, Size.Y - 0.05f, 0);
        Arm = new BucketArm(World, Carriage, 0.17f, 1);
        Built.AddRange(Arm.Pieces);
        Push();
    }
    private float Way => Out + (In - Out) * (0.5f - 0.5f * MathF.Cos(_time * MathF.Tau / 3.6f));
    private void Push()
    {
        var was = Way;
        _time += Dt;
        _pusher.Speed = new(0, 0, (Way - was) / Dt);
        _pusher.At = new(0, High / 2 + 0.0005f, was - 0.16f);
    }
    protected override float Below => -0.20f;

    private CraneThing Sweet()
    {
        uint[] c = [0xFF5C8A, 0xFFC23C, 0x58C7F3, 0x7ED957, 0xB57BFF, 0xFF8A3C, 0xFFF3E2];
        var colour = c[Chance.Next(c.Length)];
        var r = Between(0.0115f, 0.0135f);
        return Chance.Next(3) switch
        {
            0 => Capsule(null, r, colour, 500, 0.15f, 0.0010f),
            _ => Lozenge(new(r * 1.15f, r * 0.62f, r * 0.85f), colour),
        };
    }
    private CraneThing Lozenge(Vector3 half, uint colour)
    {
        var s = World.Add(new Solid([Part.Block(Vector3.Zero, half * 0.7f, round: half.Y * 0.3f).Of(0.34f, 0.1f, density: 500)]) { Drag = 0.1f, SpinDrag = 0.6f });
        var t = new CraneThing(s, null) { Half = half, Form = CraneForm.Box, Colour = colour };
        s.Tag = t;
        Things.Add(t);
        return t;
    }
    private CraneThing Treat()
    {
        var p = Next();
        return FormOf(p, CraneForm.Capsule) == CraneForm.Box ? Box(p, Sized(p, new Vector3(0.030f, 0.043f, 0.015f) * SizeOf(p)), 210, 0.34f) : Capsule(p, 0.027f * SizeOf(p), ColourOf(p.Rarity), 170, 0.2f, 0.0016f);
    }

    protected override void Fill()
    {
        var w = Size.X / 2 - 0.03f;
        for (var i = 0; i < Sweets_; i++) Sweet().Body.Put(new(Between(-w, w), 0.07f + i * 0.004f, Between(-0.10f, Edge - 0.02f)), Any());
        for (var i = 0; i < Prizes_; i++) Treat().Body.Put(new(-w + 0.03f + (i + 0.5f) * (2 * w - 0.06f) / Prizes_, 0.52f + 0.02f * i, 0.075f), Any());
        for (var i = 0; i < 900; i++) { Push(); Arm.Close(1); Arm.Hang(Carriage, default); World.Step(); }
        foreach (var t in Things.Where(t => t.Body.At.Y < -0.02f).ToList()) Remove(t);
        while (Things.Count(t => t.Prize is not null) < 3) Treat().Body.Put(new(Between(-w, w), 0.16f, 0.05f), Any());
        Load();
        for (var i = 0; i < 100; i++) { Push(); Arm.Close(1); Arm.Hang(Carriage, default); World.Step(); }
    }

    private void Load()
    {
        var at = ((BucketArm)Arm).Inside;
        for (var i = 0; i < Each; i++)
        {
            var t = Sweet();
            t.Body.Put(at + new Vector3((i % 3 - 1) * 0.024f, 0.002f + i / 3 * 0.026f, Between(-0.024f, 0.024f)), Any());
            t.Body.Speed = CarriageSpeed;
            Loaded.Add(t);
        }
        _next = 0;
    }

    protected override void Lost(CraneThing t) { Candy++; Events.Add(new(CraneNote.Special, t.Body.At, 0, t)); }
    /// <summary>The shelf never stands still, so one waits for what the last bucket has set moving.</summary>
    protected override bool Calm => _since > 5.5f;
    private float _since;
    protected override bool Release(bool begins)
    {
        if (begins) { Balls = Easy ? 4 : 3; return true; }
        if (Loaded.Count == 0) return true;
        Balls--;
        Loaded.Clear();
        (_next, _since) = (0.001f, 0);
        Events.Add(new(CraneNote.Open, Arm.Tip));
        return true;
    }
    protected override bool Over => Balls <= 0 && Loaded.Count == 0 && _next == 0 && _since > 4;
    protected override bool Opens => _next is > 0 and < 0.7f;
    protected override void Before()
    {
        Push();
        _since += Dt;
        if (_next > 0) { _next += Dt; if (_next > 1.1f) { if (Balls > 0) Load(); else _next = 0; } }
        else if (Loaded.Count == 0 && Stage == CraneStage.Ready) Load();
    }
    protected override void After()
    {
        foreach (var t in Things) if (t.Body.At.Y < -0.7f && t.Won) { Remove(t); break; }
        if (Stage != CraneStage.Ready || Since < 0.6f) return;
        if (Things.Count(t => t.Prize is not null && !t.Won) >= Prizes_) { Full(); return; }
        if (!Refills) return;
        // The next one comes down behind, so it takes its time to the edge.
        var made = Treat();
        made.Body.Put(new(Between(-0.2f, 0.2f), 0.24f, -0.06f), Any());
        Events.Add(new(CraneNote.Refill, made.Body.At, 0, made));
    }
    protected override void Again() { foreach (var t in Things) if (t.Prize is not null && !t.Won) t.Body.Push(new Vector3(0, 0.4f, 0.35f) * t.Body.Mass, t.Body.At); }
}
