using System.Numerics;
using VibeCast.Core.Physics;

namespace VibeCast.Core;

/// <summary>A claw of three or four prongs that swings on a cord, as in the machines that stand everywhere.</summary>
public sealed class ClawArm : CraneArm
{
    /// <summary>From where the cord is tied on to the ends of the closed prongs.</summary>
    public const float High = 0.250f;
    private const float Opens = 0.66f;
    private readonly Solid _hub;
    private readonly Hinge[] _prongs;
    private readonly Cord _cord;
    private readonly Guide _guide;
    private readonly float _k, _least, _most, _fast, _strong, _shut;
    private float _long, _pace;

    /// <param name="k">How many times larger than the usual one.</param>
    public ClawArm(Physical world, float k, int prongs, Vector3 carriage, float least, float most, float strong)
    {
        (_k, _least, _most, _fast, _strong) = (k, least, most, 0.26f * MathF.Sqrt(k), strong * k * k * k * k);
        _shut = prongs == 4 ? -0.03f : 0.12f;
        Vector3 V(float x, float y, float z = 0) => new Vector3(x, y, z) * k;
        _hub = world.Add(new Solid([
            Part.Rod(V(0, -0.030f), V(0, -0.062f), 0.027f * k).Of(0.3f, paint: CranePaint.White), Part.Rod(V(0, -0.072f), V(0, -0.076f), 0.033f * k).Of(0.3f, paint: CranePaint.Pink),
            Part.Rod(V(0, -0.004f), V(0, -0.02f), 0.009f * k).In(CranePaint.Chrome, true), Part.Rod(V(0, -0.10f), V(0, -0.112f), 0.011f * k).In(CranePaint.Lamp, true)], mass: 0.85f * k * k * k)
        { Restless = true, Family = 1, Drag = 0.5f, SpinDrag = 1.6f, Tag = this });
        _hub.Put(carriage - Vector3.UnitY * least, Quaternion.Identity);
        Pieces.Add(_hub);
        _prongs = new Hinge[prongs];
        for (var i = 0; i < prongs; i++)
        {
            var a = i * MathF.Tau / prongs + (prongs == 4 ? MathF.PI / 4 : MathF.PI / 6);
            var (sin, cos) = MathF.SinCos(a);
            var (e, side) = (new Vector3(cos, 0, sin), new Vector3(-sin, 0, cos));
            Vector3 P(float r, float y) => (e * r + Vector3.UnitY * y) * k;
            var (p0, p1, p2, p3, p4) = (P(0.032f, -0.085f), P(0.080f, -0.112f), P(0.094f, -0.165f), P(0.066f, -0.217f), P(0.017f, -0.241f));
            var way = Vector3.Normalize(p4 - p3);
            var up = Vector3.Normalize(Vector3.Cross(side, way));
            var lies = Quaternion.CreateFromRotationMatrix(new(way.X, way.Y, way.Z, 0, up.X, up.Y, up.Z, 0, side.X, side.Y, side.Z, 0, 0, 0, 0, 1));
            var half = new Vector3(Vector3.Distance(p3, p4) / 2, 0.0020f * k, (prongs == 4 ? 0.014f : 0.012f) * k);
            var prong = world.Add(new Solid([
                Part.Rod(p0, p1, 0.0062f * k).Of(0.35f, paint: CranePaint.Chrome), Part.Rod(p1, p2, 0.0062f * k).Of(0.35f, paint: CranePaint.Chrome), Part.Rod(p2, p3, 0.0062f * k).Of(0.45f, paint: CranePaint.Chrome),
                Part.Block((p3 + p4) / 2, half, lies, 0.0022f * k).Of(0.5f, paint: CranePaint.Chrome), Part.Ball(p0, 0.0095f * k).In(CranePaint.Steel, true)], mass: 0.075f * k * k * k)
            { Restless = true, Family = 1, SpinDrag = 1, Tag = this });
            prong.Put(_hub.Origin, Quaternion.Identity);
            Pieces.Add(prong);
            _prongs[i] = world.Add(new Hinge(_hub, prong, _hub.Origin + p0, Vector3.Cross(e, Vector3.UnitY)) { Least = _shut, Most = Opens });
        }
        _cord = world.Add(new Cord(_hub, Vector3.Zero) { From = carriage, Long = least });
        _guide = world.Add(new Guide(_hub, Vector3.Zero) { Side = (0.9f / MathF.Sqrt(k), 8f, 12 * k * k * k), Rise = (1, 1, 0), Lean = (6f / MathF.Sqrt(k), 7f, 1.6f * k * k * k * k) });
        _long = least;
    }

    public override Vector3 Tip => _hub.Out(new(0, -0.225f * _k, 0));
    public override Vector3 Top => _hub.Out(Vector3.Zero);
    public override bool Touches => _cord.Slack > 0.004f * _k;
    public override bool Lower()
    {
        if (_cord.Slack > 0.020f * _k || _long >= _most) { _pace = 0; return true; }
        _pace = Math.Min(_fast, _pace + 1.6f * CraneGame.Dt);
        return false;
    }
    public override bool Raise()
    {
        if (_long <= _least) { _pace = 0; return true; }
        // Gently at first, so that nothing is torn out of the claw.
        _pace = Math.Max(-Math.Min(_fast * 0.85f, MathF.Sqrt(2 * 0.7f * (_long - _least)) + 0.02f), Math.Min(_pace, 0) - 0.55f * CraneGame.Dt);
        return false;
    }
    public override void Hold() => _pace = 0;
    public override bool Close(float grip)
    {
        var all = true;
        foreach (var p in _prongs) { (p.Wish, p.Strength) = (grip < 0 ? 0.8f : -2.6f, _strong * Math.Abs(grip)); all &= p.Angle < _shut + 0.04f; }
        return all;
    }
    public override bool Open()
    {
        var all = true;
        foreach (var p in _prongs) { (p.Wish, p.Strength) = (3.2f, _strong * 1.2f); all &= p.Angle > Opens - 0.04f; }
        return all;
    }
    internal override void Hang(Vector3 carriage, Vector3 speed)
    {
        var to = Math.Clamp(_long + _pace * CraneGame.Dt, _least, _most);
        _cord.LongSpeed = (to - _long) / CraneGame.Dt;
        (_cord.Long, _cord.From, _cord.FromSpeed) = (_long, carriage, speed);
        // A stiff cord with a spring around it: it still swings, but not for long.
        (_guide.To, _guide.ToSpeed) = (carriage - Vector3.UnitY * _long, speed);
        _long = to;
    }
}

/// <summary>The three machines with such a claw: soft toys, capsules, and one with toys as large as a child.</summary>
public sealed class ClawGame : CraneGame
{
    private readonly float _k, _hole;
    private readonly int _full;
    public override CraneKind Kind { get; }

    public ClawGame(CraneKind kind, IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : base(prizes, pictured, seed)
    {
        Kind = kind;
        _k = kind == CraneKind.Jumbo ? 1.9f : kind == CraneKind.Capsules ? 0.86f : 1;
        _full = kind == CraneKind.Jumbo ? 9 : kind == CraneKind.Capsules ? 70 : 30;
        // Flat cases need less room.
        if (kind != CraneKind.Capsules && Prizes.Any(p => CraneCase.Of(p) is not null)) _full = _full * 3 / 2;
        Size = new Vector3(0.82f, 0.92f, 0.72f) * _k;
        _hole = 0.235f * _k;
        (Fast, Quick) = (0.28f * MathF.Sqrt(_k), 1.25f * MathF.Sqrt(_k));
        var (w, d) = (Size.X / 2, Size.Z / 2);
        var (hx, hz, wall, thin) = (-w + _hole, d - _hole, (kind == CraneKind.Capsules ? 0.11f : 0.15f) * _k, 0.004f * _k);
        Build([.. Glass(0.6f * _k),
            // The floor goes around the chute.
            Part.Block(new((hx + w) / 2, -0.03f, 0), new((w - hx) / 2, 0.03f, d)).Of(0.6f, paint: CranePaint.Felt), Part.Block(new((hx - w) / 2, -0.03f, (hz - d) / 2), new((hx + w) / 2, 0.03f, (hz + d) / 2)).Of(0.6f, paint: CranePaint.Felt),
            Part.Block(new(hx + thin, wall / 2 - 0.06f, (hz + d) / 2), new(thin, wall / 2 + 0.06f, _hole / 2)).Of(0.12f, paint: CranePaint.Acrylic), Part.Block(new((hx - w) / 2 + thin, wall / 2 - 0.06f, hz - thin), new(_hole / 2 + thin, wall / 2 + 0.06f, thin)).Of(0.12f, paint: CranePaint.Acrylic)]);
        var top = Size.Y - 0.07f * _k;
        var edge = 0.115f * _k;
        Room = (new(-w + edge, -d + edge), new(w - edge, d - edge));
        Home = new(-w + _hole / 2 + 0.004f, d - _hole / 2 - 0.004f);
        Room = (new(Math.Min(Room.From.X, Home.X), Room.From.Y), new(Room.To.X, Math.Max(Room.To.Y, Home.Y)));
        Carriage = new(Home.X, top, Home.Y);
        Arm = new ClawArm(World, _k, kind == CraneKind.Capsules ? 4 : 3, Carriage, 0.10f * _k, top - ClawArm.High * _k - 0.014f * _k, kind == CraneKind.Jumbo ? 0.62f : 0.80f);
        Built.AddRange(Arm.Pieces);
    }

    protected override float Below => -0.22f * _k;

    private CraneThing Make()
    {
        var p = Next();
        switch (FormOf(p, Kind == CraneKind.Capsules ? CraneForm.Capsule : CraneForm.Plush))
        {
            case CraneForm.Capsule: return Capsule(p, 0.040f * _k * (Kind == CraneKind.Capsules ? SizeOf(p) : 1.35f), ColourOf(p.Rarity));
            case CraneForm.Plush: return Toy(p, 0.185f * _k * SizeOf(p));
            default:
                if (Kind == CraneKind.Capsules) goto case CraneForm.Capsule;
                // Flat cases are lighter for their size than they would really be, but no feathers.
                var half = Sized(p, new Vector3(0.050f, 0.072f, 0.034f) * _k * SizeOf(p));
                return Box(p, half, CraneCase.Of(p) is null ? 95 / _k : 0.095f * _k * _k * _k / (8 * half.X * half.Y * half.Z));
        }
    }

    protected override void Fill()
    {
        var (w, d) = (Size.X / 2, Size.Z / 2);
        // In layers from above, as somebody pours them in. Nothing goes into the chute.
        var lid = World.Add(new Solid([Part.Block(new(-w + _hole / 2, 1.5f * _k, d - _hole / 2), new(_hole / 2 + 0.008f, 1.5f * _k, _hole / 2 + 0.008f))], true));
        var step = (Kind == CraneKind.Capsules ? 0.10f : 0.20f) * _k;
        var (y, x, z) = (step, -w + step / 2, -d + step / 2);
        for (var i = 0; i < _full; i++)
        {
            while (x < -w + _hole + step * 0.5f && z > d - _hole - step * 0.5f) Along();
            var t = Make();
            t.Put(new(x + Between(-0.01f, 0.01f), y, z + Between(-0.01f, 0.01f)), Kind == CraneKind.Capsules ? Any() : Quaternion.CreateFromYawPitchRoll(Between(-0.9f, 0.9f), Between(-0.5f, 0.3f), Between(-0.6f, 0.6f)));
            Along();
        }
        void Along() { x += step; if (x > w - step / 2 + 0.001f) { x = -w + step / 2; z += step; if (z > d - step / 2 + 0.001f) (z, y) = (-d + step / 2, y + step); } }
        // The claw is above it all meanwhile.
        foreach (var s in Arm.Pieces) s.Away = true;
        var arm = World.Links.Where(l => l is not Seam).ToList();
        foreach (var l in arm) l.Loose = true;
        Settle(6);
        foreach (var s in Arm.Pieces) s.Away = false;
        foreach (var l in arm) l.Loose = false;
        World.Remove(lid);
        Settle(2);
    }

    private float _wait;
    protected override void After()
    {
        // The machine is filled up from behind.
        if (Stage is not CraneStage.Ready || (_wait += Dt) < 0.5f) return;
        _wait = 0;
        var (inside, gone) = (Things.Count(t => !t.Won), Things.FirstOrDefault(t => t.Won && t.Body.At.Y < -0.5f * _k));
        if (gone is not null) Remove(gone);
        if (inside >= _full) { Full(); return; }
        if (!Refills) return;
        var made = Make();
        made.Put(new(Between(-0.2f, 0.3f) * _k, Size.Y * 0.72f, -Size.Z * 0.27f), Any());
        Events.Add(new(CraneNote.Refill, made.Body.At, 0, made));
    }

    /// <summary>
    /// When the claw is meant to hold on, what lies under it comes a little towards it while it closes, so that the prongs get around it and don't only
    /// scratch along its side. It is never more than twice its weight, so nothing flies, and whatever slips out is let go.
    /// </summary>
    protected override void Before()
    {
        if (Easy) { base.Before(); return; }
        if (Stage is CraneStage.Closing && _mine is null && Since > 0.05f) { _mine = Things.Where(t => !t.Won && Off(t) < 0.105f * _k).MinBy(Off); _pulls = Rules.Grip switch { CraneGrip.Strong => 1, CraneGrip.Real => Holds ? 1 : 0, _ => Chance.NextSingle() < 0.25f + Luck ? 1 : 0 }; }
        if (Stage is not (CraneStage.Closing or CraneStage.Lifting or CraneStage.Carrying)) _mine = null;
        if (_mine is not { } t || _pulls <= 0) return;
        if (Off(t) > 0.14f * _k) { _pulls = 0; return; }
        var hub = Arm.Pieces[0];
        var to = Middle - Core(t);
        // A soft spring to the middle between the prongs, as strong as what it holds is heavy.
        var a = to * (420 / _k) + (hub.Speed - t.Body.Speed) * 14 + new Vector3(0, 7, 0);
        if (a.Length() > 24) a *= 24 / a.Length();
        a *= _pulls * Math.Min(1, Since / 0.25f + (Stage == CraneStage.Closing ? 0 : 1));
        foreach (var s in t.Limbs) { s.Wake(); s.Speed += a * Dt; }
    }
    // What lies in a corner is out of its reach.
    protected override bool Reaches(CraneThing t) => t.Body.At is var at && at.X > Room.From.X - 0.04f * _k && at.X < Room.To.X + 0.04f * _k && at.Z > Room.From.Y - 0.04f * _k && at.Z < Room.To.Y + 0.04f * _k;
    private CraneThing? _mine;
    private float _pulls;
    protected override float Large => _k;
    private float Off(CraneThing t) => (Core(t) - Middle).Length();

    protected override void Again()
    {
        foreach (var t in Things.Where(t => !t.Won)) t.Toss(new Vector3(Between(-0.5f, 0.2f), Between(1.0f, 1.8f), Between(0, 0.6f)) * MathF.Sqrt(_k), new Vector3(Between(-4, 4), Between(-2, 2), Between(-4, 4)) / _k);
    }

    /// <summary>
    /// It closes firmly and then holds a little less, as such machines do: what lies well between the prongs stays there. A real one has its own strength
    /// for the way up and for the way home. It lifts nearly everything a little, and lets most of it slip before the top.
    /// </summary>
    protected override float Grip(bool home)
    {
        if (Rules.Grip is CraneGrip.Strong or CraneGrip.Easy || Rules.Grip == CraneGrip.Real && Holds) return 1;
        if (Rules.Grip == CraneGrip.Real) return Weak + (home ? 0 : ((Kind == CraneKind.Capsules ? 0.05f : 0.36f) - Weak) * Math.Clamp(1 - (Since - 0.45f) / 0.7f, 0, 1));
        return Usual(home);
    }
    private float Weak => Kind == CraneKind.Capsules ? -0.025f : 0.012f;
    private float Usual(bool home) => (Kind == CraneKind.Capsules ? 0.10f : 0.055f) + (home ? 0.42f : 0.55f) * Luck * Luck;
}
