using System.Numerics;
using VibeCast.Core.Physics;

namespace VibeCast.Core;

/// <summary>Two prongs under a head on a pole, as in Japanese arcades. The head gives way when it comes down on something, and sways a little.</summary>
public sealed class UfoArm : CraneArm
{
    /// <summary>From the end of the pole to the ends of the prongs.</summary>
    public const float High = 0.236f;
    private const float Shuts = 0.56f;
    private readonly Solid _head;
    private readonly Hinge[] _prongs = new Hinge[2];
    private readonly Guide _guide;
    private readonly float _least, _most, _strong;
    private float _long, _pace;

    /// <param name="smooth">The ends of the prongs are steep and polished, so that what is too heavy for them slides off.</param>
    public UfoArm(Physical world, Vector3 carriage, float least, float most, float strong, bool smooth = false)
    {
        (_least, _most, _strong, _long) = (least, most, strong, least);
        _head = world.Add(new Solid([
            Part.Block(new(0, -0.040f, 0), new(0.066f, 0.014f, 0.034f), round: 0.016f).Of(0.3f, paint: CranePaint.White), Part.Block(new(0, -0.044f, 0), new(0.070f, 0.004f, 0.038f), round: 0.0155f).In(CranePaint.Pink, true),
            Part.Rod(new(0, 0, 0), new(0, -0.02f, 0), 0.014f).In(CranePaint.Chrome, true), Part.Ball(new(0, -0.070f, 0), 0.010f).In(CranePaint.Lamp, true),
            Part.Ball(new(-0.028f, -0.040f, 0.048f), 0.0085f).In(CranePaint.Black, true), Part.Ball(new(0.028f, -0.040f, 0.048f), 0.0085f).In(CranePaint.Black, true)], mass: 0.95f)
        { Restless = true, Family = 1, Drag = 0.3f, SpinDrag = 2, Tag = this });
        _head.Put(carriage - Vector3.UnitY * least, Quaternion.Identity);
        Pieces.Add(_head);
        for (var i = 0; i < 2; i++)
        {
            var g = i == 0 ? -1 : 1;
            Vector3 P(float x, float y) => new(g * x, y, 0);
            var (p0, p1, p2, p3) = (P(0.060f, -0.066f), P(0.110f, -0.094f), P(0.120f, -0.208f), smooth ? P(0.100f, -0.236f) : P(0.094f, -0.232f));
            var way = Vector3.Normalize(p3 - p2);
            var up = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, way));
            var lies = Quaternion.CreateFromRotationMatrix(new(way.X, way.Y, way.Z, 0, up.X, up.Y, up.Z, 0, 0, 0, 1, 0, 0, 0, 0, 1));
            var prong = world.Add(new Solid([
                Part.Rod(p0, p1, 0.0060f).Of(0.35f, paint: CranePaint.Chrome), Part.Rod(p1, p2, 0.0060f).Of(0.35f, paint: CranePaint.Chrome),
                Part.Block((p2 + p3) / 2, new(Vector3.Distance(p2, p3) / 2, 0.0014f, 0.0115f), lies, 0.0022f).Of(smooth ? 0.10f : 0.55f, paint: CranePaint.Chrome), Part.Ball(p0, 0.010f).In(CranePaint.Steel, true), Part.Ball(p1, 0.0078f).In(CranePaint.Pink, true)], mass: 0.09f)
            { Restless = true, Family = 1, SpinDrag = 1, Tag = this });
            prong.Put(_head.Origin, Quaternion.Identity);
            Pieces.Add(prong);
            // Turned so that a larger angle is more closed.
            _prongs[i] = world.Add(new Hinge(_head, prong, _head.Origin + p0, new(0, 0, -g)) { Least = 0, Most = Shuts });
        }
        _guide = world.Add(new Guide(_head, Vector3.Zero) { Side = (5, 0.9f, 45), Rise = (16, 1, 45), Down = 7, Lean = (7, 0.95f, 3.2f) });
    }

    public override Vector3 Tip => _head.Out(new(0, -0.21f, 0));
    public override Vector3 Top => _head.Out(Vector3.Zero);
    private float Off => _head.Origin.Y - _guide.To.Y;
    public override bool Touches => Off > 0.005f;
    public override bool Lower()
    {
        if (Off > 0.013f || _long >= _most) { _pace = 0; return true; }
        _pace = Math.Min(0.24f, _pace + 1.5f * CraneGame.Dt);
        return false;
    }
    public override bool Raise()
    {
        if (_long <= _least) { _pace = 0; return true; }
        _pace = Math.Max(-Math.Min(0.20f, MathF.Sqrt(2 * 0.6f * (_long - _least)) + 0.02f), Math.Min(_pace, 0) - 0.5f * CraneGame.Dt);
        return false;
    }
    public override void Hold() => _pace = 0;
    public override bool Close(float grip) { var all = true; foreach (var p in _prongs) { (p.Wish, p.Strength) = (2.0f, _strong * grip); all &= p.Angle > Shuts - 0.02f; } return all; }
    public override bool Open() { var all = true; foreach (var p in _prongs) { (p.Wish, p.Strength) = (-2.4f, 0.8f); all &= p.Angle < 0.03f; } return all; }
    internal override void Hang(Vector3 carriage, Vector3 speed)
    {
        var to = Math.Clamp(_long + _pace * CraneGame.Dt, _least, _most);
        _guide.ToSpeed = speed - Vector3.UnitY * ((to - _long) / CraneGame.Dt);
        _guide.To = carriage - Vector3.UnitY * _long;
        _long = to;
    }
}

/// <summary>What the machines with such an arm share.</summary>
public abstract class UfoGame : CraneGame
{
    /// <param name="low">How far below the ground of the prizes the ends of the prongs can go.</param>
    protected UfoGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed, Vector3 size, float low, float strong, bool smooth = false) : base(prizes, pictured, seed)
    {
        Size = size;
        (Fast, Quick) = (0.22f, 1.5f);
        var (w, d, top) = (size.X / 2, size.Z / 2, size.Y - 0.05f);
        Room = (new(-w + 0.10f, -d + 0.07f), new(w - 0.10f, d - 0.07f));
        Home = new(-w + 0.13f, d - 0.10f);
        Carriage = new(Home.X, top, Home.Y);
        Arm = new UfoArm(World, Carriage, 0.11f, top - UfoArm.High + low, strong, smooth);
        Built.AddRange(Arm.Pieces);
    }
    public override bool Stops => true;
    protected override float Grip(bool home) => 0.30f + 0.70f * Luck;

    /// <summary>A place where prizes stand one after the other.</summary>
    protected sealed class Stand { public required Vector3 At; public CraneThing? On; public float Free; public float Turn; public int Tries; public float Deep = 0.10f; }
    protected List<Stand> Stands { get; } = [];
    protected abstract CraneThing Set(Stand on);
    protected override void After()
    {
        var refills = Refills;
        if (Stands.All(s => s.On is { Won: false })) Full();
        foreach (var s in Stands)
        {
            if (s.On is { Won: false }) continue;
            s.Free += Dt;
            if (Stage != CraneStage.Ready || s.Free < 0.7f || !refills) continue;
            // Others may lie where the next one belongs.
            if (Things.Any(t => !t.Won && t != s.On && Math.Abs(t.Body.At.X - s.At.X) < 0.10f && Math.Abs(t.Body.At.Z - s.At.Z) < s.Deep && Math.Abs(t.Body.At.Y - s.At.Y - t.Half.Y) < 0.05f)) continue;
            if (s.On is { } old) Remove(old);
            (s.On, s.Free) = (Set(s), 0);
            Events.Add(new(CraneNote.Refill, s.On.Body.At, 0, s.On));
        }
    }
    protected override void Fill() { foreach (var s in Stands) s.On = Set(s); Settle(2); }
    protected override void Again()
    {
        foreach (var s in Stands) if (s.On is { Won: false } on) { Remove(on); var p = on.Prize!; _again = p; s.On = Set(s); _again = null; }
        Settle(1);
    }
    private CranePrize? _again;
    protected CranePrize One() => _again ?? Next();
}

/// <summary>Bridge: a box lies across two bars. It is far too heavy to carry away, so one lifts one end after the other until it tips and falls between them.</summary>
public sealed class BridgeGame : UfoGame
{
    public override CraneKind Kind => CraneKind.Bridge;
    public const float Gap = 0.066f, Thick = 0.0085f;
    public BridgeGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : base(prizes, pictured, seed, new(0.88f, 0.74f, 0.60f), 0.060f, 0.84f, true)
    {
        var w = Size.X / 2;
        Build([.. Glass(), .. new[] { -Gap, Gap }.SelectMany(z => new[] { Part.Rod(new(-w, -Thick, z), new(w, -Thick, z), Thick).Of(0.35f, paint: CranePaint.Rubber), Part.Rod(new(-w, -Thick, z), new(-w + 0.03f, -Thick, z), Thick * 1.5f).In(CranePaint.Pink, true), Part.Rod(new(w - 0.03f, -Thick, z), new(w, -Thick, z), Thick * 1.5f).In(CranePaint.Pink, true) })]);
        Stands.Add(new() { At = new(-0.06f, 0, 0) });
        Stands.Add(new() { At = new(0.26f, 0, 0) });
    }
    protected override void Fill()
    {
        // For easy wins there are two on each place, one on the other.
        if (Easy) foreach (var s in Stands.ToList()) Stands.Add(new() { At = s.At + new Vector3(0, 0.090f, 0) });
        base.Fill();
    }
    protected override float Below => -0.24f;
    /// <summary>
    /// In a real arcade the prongs can hold up a little more than half of the box. So one end comes up a few centimetres and then slides off, and lies a little
    /// further when it comes down. Taken in the middle, the box stays where it is. That goes for every try: there is no luck in this machine, and nothing is
    /// put back between two tries. It takes some five good ones.
    /// </summary>
    protected override float Grip(bool home) => Rules.Grip switch
    {
        CraneGrip.Real => 0.23f * (home ? 0 : 1 - Math.Clamp((Arm.Tip.Y - _low - 0.033f) / 0.015f, 0, 1)),
        CraneGrip.Kind => (0.23f + 0.05f * Luck) * (home ? 0 : 1 - Math.Clamp((Arm.Tip.Y - _low - 0.060f) / 0.015f, 0, 1)),
        _ => 1,
    };
    /// <summary>How high the prongs were when they closed.</summary>
    private float _low;
    protected override void Before() { if (Stage == CraneStage.Closing) _low = Arm.Tip.Y; base.Before(); }
    protected override CraneThing Set(Stand on)
    {
        var p = One();
        var k = SizeOf(p);
        var half = Sized(p, new Vector3(0.0530f, 0.0425f, 0.096f) * new Vector3(Math.Min(k, 1.08f), Math.Min(k, 1.1f), k));
        var t = Box(p, half, 0.52f / (8 * half.X * half.Y * half.Z), 0.40f);
        t.Body.Put(on.At + new Vector3(0, half.Y + 0.0005f, Between(-0.004f, 0.004f)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Between(-0.10f, 0.10f)));
        return t;
    }
}

/// <summary>Rings: boxes with a ring on top stand on a shelf. A prong goes through the ring, and pulls the box over the edge.</summary>
public sealed class RingGame : UfoGame
{
    public override CraneKind Kind => CraneKind.Rings;
    private const float Edge = 0.045f;
    public RingGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : base(prizes, pictured, seed, new(0.88f, 0.80f, 0.60f), -0.10f, 0.21f)
    {
        var (w, d) = (Size.X / 2, Size.Z / 2);
        Build([.. Glass(), Part.Block(new(0, -0.02f, (Edge - d) / 2), new(w, 0.02f, (Edge + d) / 2)).Of(0.34f, paint: CranePaint.White), Part.Rod(new(-w, -0.012f, Edge), new(w, -0.012f, Edge), 0.012f).Of(0.30f, paint: CranePaint.Pink)]);
        foreach (var x in new[] { -0.16f, 0.07f, 0.30f }) Stands.Add(new() { At = new(x, 0, Edge - 0.075f) });
    }
    protected override void Fill()
    {
        // For easy wins there is a second row behind the first.
        if (Easy) foreach (var s in Stands.ToList()) { s.Deep = 0.04f; Stands.Add(new() { At = s.At - new Vector3(0, 0, 0.085f), Deep = 0.04f }); }
        base.Fill();
    }
    protected override float Below => -0.24f;
    protected override float Grip(bool home) => Rules.Grip == CraneGrip.Real ? 0.52f : base.Grip(home);
    protected override CraneThing Set(Stand on)
    {
        var p = One();
        var half = Sized(p, new Vector3(0.054f, 0.072f, 0.040f) * SizeOf(p));
        // The ring stands upright, in line with the way to the front.
        const float ring = 0.030f, thin = 0.0034f;
        var c = new Vector3(0, half.Y + ring + 0.004f, 0.004f);
        Vector3 On(int i) { var (s, o) = MathF.SinCos(i * MathF.Tau / 12); return c + new Vector3(0, o * ring, s * ring); }
        var t = Box(p, half, 0.30f / (8 * half.X * half.Y * half.Z), 0.36f, [.. Enumerable.Range(0, 12).Select(i => Part.Rod(On(i), On(i + 1), thin).Of(0.38f, density: 300, paint: CranePaint.Gold)), Part.Rod(new(0, half.Y - 0.002f, 0.004f), new(0, half.Y + 0.004f, 0.004f), 0.010f).Of(0.3f, density: 300, paint: CranePaint.Gold),
            // A thin case stands on a foot.
            .. half.Z < 0.02f ? [Part.Block(new(0, 0.003f - half.Y, 0), new(half.X * 0.7f, 0.003f, 0.034f), round: 0.0015f).Of(0.36f, density: 900, paint: CranePaint.White)] : Array.Empty<Part>()]);
        t.Body.Put(on.At + new Vector3(0, half.Y + 0.0005f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Between(-0.35f, 0.35f)));
        return t;
    }
}

/// <summary>Tower: small boxes stacked high at the edge of a shelf. One pulls at the right place, and all that comes down in front is won.</summary>
public sealed class TowerGame : UfoGame
{
    public override CraneKind Kind => CraneKind.Tower;
    private const float Edge = 0.06f;
    private static readonly Vector3 Half = new(0.0340f, 0.0165f, 0.0683f);
    private const int Layers = 10;
    private static readonly float[] Places = [-0.07f, 0.21f];
    public TowerGame(IReadOnlyList<CranePrize> prizes, bool pictured, int seed) : base(prizes, pictured, seed, new(0.88f, 0.86f, 0.62f), -0.012f, 0.55f)
    {
        var (w, d) = (Size.X / 2, Size.Z / 2);
        Build([.. Glass(), Part.Block(new(0, -0.02f, (Edge - d) / 2), new(w, 0.02f, (Edge + d) / 2)).Of(0.5f, paint: CranePaint.Yellow), Part.Rod(new(-w, -0.012f, Edge), new(w, -0.012f, Edge), 0.012f).Of(0.4f, paint: CranePaint.Red)]);
    }
    protected override float Below => -0.24f;
    protected override CraneThing Set(Stand on) => throw new NotSupportedException();
    protected override void Fill() { Stack(); Settle(2); }
    private int _all = Layers * 4;
    private void Stack()
    {
        if (Prizes.Any(p => CraneCase.Of(p) is not null)) { Pile(); return; }
        foreach (var x in Places)
            for (var y = 0; y < Layers * 2; y++)
            {
                var across = y / 2 % 2 == 1; // Each layer of two lies across the one below.
                var off = (y % 2 - 0.5f) * (Half.X * 2 + 0.0006f);
                var t = Box(One(), Half, 150, 0.38f);
                t.Body.Put(new(x + (across ? 0 : off), Half.Y + y / 2 * (Half.Y * 2 + 0.0002f), Edge - Half.Z - 0.006f + (across ? off : 0)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, (across ? MathF.PI / 2 : 0) + Between(-0.012f, 0.012f)));
            }
    }
    /// <summary>Films lie flat on each other, as on the table of somebody who has far too many.</summary>
    private void Pile()
    {
        _all = 0;
        foreach (var x in new[] { -0.23f, -0.07f, 0.09f, 0.25f })
        {
            var y = 0f;
            while (y < 0.24f)
            {
                var p = One();
                var half = Sized(p, new Vector3(0.0475f, 0.0165f, 0.0683f));
                var t = Box(p, half, 0.055f / (8 * half.X * half.Y * half.Z), 0.36f);
                // Their names look to the front.
                t.Body.Put(new(x + Between(-0.003f, 0.003f), y + half.Y + 0.0001f, Edge - half.X + 0.028f + Between(-0.003f, 0.003f)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2 + Between(-0.05f, 0.05f)));
                y += half.Y * 2 + 0.0002f;
                _all++;
            }
        }
    }
    protected override void After()
    {
        if (Stage != CraneStage.Ready) return;
        var (left, all) = (Things.Count(t => !t.Won), _all);
        if (left == all) Full();
        // One box here and there is no tower any more, so it is built up anew before the last ones are gone.
        if (left == all || !Refills && left > all * 0.12f || Rules.Refill && left > all * 0.45f) return;
        Again();
        Full();
        Events.Add(new(CraneNote.Refill, new(0.1f, 0.2f, 0)));
    }
    protected override void Again()
    {
        foreach (var t in Things) World.Remove(t.Body);
        Things.Clear();
        Stack();
        Settle(1.5f);
    }
}
