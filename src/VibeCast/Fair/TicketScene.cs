using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What one can play for, as a long strip of tickets of the fair that bends around a corner to each side. The one in front stands out, and is torn off when it
/// is taken. A new one comes out of a little machine, line by line, and gets its stamp.
/// </summary>
internal sealed class TicketScene : FairScene
{
    private static readonly Vector3 Half = new(0.96f, 0.64f, 0.012f);
    private const float Around = 3.5f, Apart = 0.555f, High = 0.22f, Slot = -0.62f;
    private sealed class One(PackKind kind, FairPicture front, Follow3 at) { public PackKind Kind = kind; public FairPicture Front = front; public Follow3 At = at; public float Gone; }
    private readonly List<One> _all;
    private readonly List<One> _gone = []; // Deleted ones, on their way out.
    private readonly Func<PackKind, IReadOnlyList<FairMark>> _marks;
    private int _on;
    private float _turn, _since, _comes = 0.10f, _next = 0.35f, _out, _glow;
    private bool _makes, _seals, _taken;
    private PackKind? _goes; // It is on its way, and the page hears of it once that was seen.
    private Vector2 _mouse;
    private Vector3 _slide;

    /// <summary>The ticket in front was taken.</summary>
    public event Action<PackKind>? Took;
    /// <summary>The new ticket is ready, and hangs among the others.</summary>
    public event Action<PackKind>? Sealed;
    /// <summary>Another ticket is in front now.</summary>
    public event Action<PackKind>? Picked;
    public PackKind On => _all[_on].Kind;

    /// <param name="make">The one in front is new, and is being printed until <see cref="Seal"/>.</param>
    /// <param name="marks">The signs of the sources of a ticket.</param>
    public TicketScene(IReadOnlyList<PackKind> kinds, int on, bool make, Func<PackKind, IReadOnlyList<FairMark>> marks)
    {
        (_makes, _marks) = (make, marks);
        _turn = _on = Math.Clamp(on, 0, kinds.Count - 1);
        _all = [.. kinds.Select((k, i) => new One(k, Front(k), new(make ? i == _on ? Coming() : Aside(i) : Place(i) with { At = Place(i).At + new Vector3(0, 3.2f + Math.Abs(i - _on) * 0.5f, 0) })))];
        (Frame.Low, Frame.High) = (new(0.022f, 0.008f, 0.020f), new(0.110f, 0.032f, 0.070f));
    }

    private static readonly Dictionary<string, FairPicture> Fronts = [];
    private FairPicture Front(PackKind k)
    {
        // The ones that come with VibeCast stay the same, so their pictures do too.
        if (Fronts.TryGetValue(k.Id, out var there)) return there;
        var marks = _marks(k);
        var made = new FairPicture(ct => FairArt.Ticket(k, marks, ct));
        return PackKind.All.Contains(k) || k.Id is "make" or "mix" ? Fronts[k.Id] = made : made;
    }

    public void Start() { Turn(); Tell(() => Picked?.Invoke(On)); }

    /// <summary>What can be won with the new ticket is known.</summary>
    /// <param name="kind">What it is called in the end.</param>
    public void Seal(PackKind kind)
    {
        if (kind != On) (_all[_on].Kind, _all[_on].Front) = (kind, Front(kind));
        _seals = true;
    }

    /// <summary>The one in front falls out of the strip, and the next one takes its place.</summary>
    /// <returns>Where it was, or -1 when it can't go now.</returns>
    public int Remove()
    {
        if (_makes || _taken || _all.Count < 2) return -1;
        var (at, one) = (_on, _all[_on]);
        _all.RemoveAt(at);
        _gone.Add(one);
        one.At.Push(new(-0.8f, 2.4f, 1.4f), new(-2.2f, 1.2f, 3.4f));
        Sound("fair-rip", 0, 0.7f, 0.85f);
        Shreds(one.At.Now.At, 12, 1.2f, Cream);
        _on = Math.Min(at, _all.Count - 1);
        // The strip closes from the right, or from the left when it was the last.
        _turn = _on < at ? _on + 1 : _on - 0.6f;
        Start();
        return at;
    }

    /// <summary>A deleted one comes back to where it was.</summary>
    public void Return(PackKind kind, int at)
    {
        if (_makes || _taken) return;
        _on = Math.Clamp(at, 0, _all.Count);
        _turn = _on;
        _gone.RemoveAll(g => g.Kind.Id == kind.Id);
        _all.Insert(_on, new(kind, Front(kind), new(Pose3.Of(new(0, -2.6f, 0.9f), 0.4f, 0, -0.5f, 1))));
        Sound("fair-land", 0, 0.8f, 1.15f);
        Glitter(new(0, High, 0.4f), 26, 2.2f, FairFrame.Rgb(kind.Two), 0.04f, 0.6f, 0.7f);
        Start();
    }

    public override IEnumerable<(Nav Key, string Does)> Hints => _makes ? [] : _all.Count == 1 ? [(Nav.Select, "Play for this")] : [(Nav.Right, "Look through the tickets"), (Nav.Select, On.Id == PackKind.Make.Id ? "Make your own" : "Play for this")];

    private Pose3 Place(int i)
    {
        var a = Math.Clamp((i - _turn) * Apart, -2.4f, 2.4f);
        var front = 1 - Math.Min(1, Math.Abs(i - _turn));
        var (s, c) = MathF.SinCos(a);
        return Pose3.Of(new(s * Around, High + 0.02f * MathF.Sin(Time * 1.1f + i * 0.8f), (c - 1) * Around - 0.35f + 0.75f * front), a, 0, 0, 1);
    }
    private Pose3 Aside(int i) => Place(i) is var p ? p with { At = p.At + new Vector3(Math.Sign(i - _on) * 3.2f, 0, -1.6f) } : default;
    /// <summary>Out of the slot, as far as it has been printed.</summary>
    private Pose3 Coming() => Pose3.Of(new(0, Slot - Half.Y + 2 * Half.Y * _comes, 0.35f), 0, -0.05f, 0, 1);

    public override bool OnNav(Nav key)
    {
        if (_makes) return key is not (Nav.Back or Nav.Menu);
        if (key is Nav.Left or Nav.Right)
        {
            var to = Math.Clamp(_on + (key == Nav.Left ? -1 : 1), 0, _all.Count - 1);
            if (to != _on) Go(to);
            return true;
        }
        if (key != Nav.Select) return false;
        if (_taken) return true;
        var kind = On;
        // The machine that makes one's own opens a page, and the strip stays whole behind it.
        if (kind.Id != PackKind.Make.Id)
        {
            (_taken, _goes) = (true, kind);
            _out = 0;
            var at = _all[_on].At.Now.At;
            _all[_on].At.Push(new(0, 1.2f, 3.4f), new(-2.5f, 1.5f, -1.2f));
            Sound("fair-rip", 0, 0.75f, 1.45f);
            Shake(0.22f);
            foreach (var side in new[] { -1, 1 }) Shreds(at + new Vector3(side * Half.X, 0, 0), 9, 1.3f, Cream);
            Glitter(at, 26, 2.2f, FairFrame.Rgb(kind.Two), 0.04f, 0.6f, 0.7f);
        }
        else
        {
            Sound("fair-pick");
            Tell(() => Took?.Invoke(kind));
        }
        return true;
    }

    private void Go(int to)
    {
        Sound("fair-slide", to < _on ? -0.3f : 0.3f, 0.9f, 1.05f);
        _on = to;
        Start();
    }

    public override void Point(Vector2 at) => _mouse = at;
    public override void Click(Vector2 at)
    {
        _mouse = at;
        if (_makes) return;
        // The one under the pointer comes to the front, and the one in front is taken.
        var (from, way) = Frame.Line(at, Aspect);
        var under = Enumerable.Range(0, _all.Count).Where(i => Math.Abs(i - _on) <= 3 && Hit(_all[i].At.Now)).OrderBy(i => Math.Abs(i - _on)).ToList();
        if (under.Count == 0) return;
        if (under[0] == _on) OnNav(Nav.Select); else Go(under[0]);

        bool Hit(Pose3 p)
        {
            var n = Vector3.Transform(Vector3.UnitZ, p.Turn);
            var d = Vector3.Dot(way, n);
            if (Math.Abs(d) < 0.02f) return false;
            var on = Vector3.Transform(from + way * (Vector3.Dot(p.At - from, n) / d) - p.At, Quaternion.Conjugate(p.Turn));
            return Math.Abs(on.X) < Half.X && Math.Abs(on.Y) < Half.Y;
        }
    }

    protected override void Move(float dt)
    {
        _since += dt;
        _out += dt;
        var f = Frame;
        Look(new(_mouse.X * 0.14f, 0.36f + _mouse.Y * 0.05f, 6.1f), new(0, -0.10f, 0), dt, 0.55f);
        _turn = Glide(new(_turn, 0, 0), new(_on, 0, 0), ref _slide, 0.24f, dt).X;
        f.Box(new(0, -1.34f, 4), new(30, 0.1f, 14), FairFrame.Rgb(0x2B1626), FairStuff.Floor, casts: false);
        // A heavy curtain, in folds that move a little.
        for (var i = 0; i < 84; i++)
        {
            var x = (i - 41.5f) * 0.36f;
            f.Add(FairShape.Tube, Matrix4x4.CreateTranslation(x + 0.03f * MathF.Sin(Time * 0.5f + i * 0.35f), 1.2f, -4.6f + 0.10f * MathF.Sin(i * 1.9f)), new(0.24f, 3.2f, 0.24f), FairFrame.Rgb(i % 2 == 0 ? 0x5A0F20u : 0x3C0A18u), FairStuff.Paint, casts: false);
        }
        // Lamps on a line above, that light up one after the other.
        for (var i = 0; i < 27; i++)
        {
            var x = (i - 13) * 0.77f;
            Vector3 at = new(x, 1.98f + 0.05f * x * x / 5 + 0.05f * MathF.Sin(i * 1.7f), -2.6f), c = new(1, 0.66f, 0.28f);
            var on = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(Time * 2.3f - i * 0.9f), 3);
            f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(at), new(0.06f), c, FairStuff.Lamp, glow: 0.6f + 2.4f * on, casts: false);
            f.Spark(at, new(0.36f), c, 0.08f + 0.18f * on);
        }
        (f.TintA, f.TintB) = (new(Vector3.Lerp(FairFrame.Rgb(On.One), new(1, 0.62f, 0.34f), 0.4f) * 1.3f, 1.8f), new(Vector3.Lerp(FairFrame.Rgb(On.Two), new(1, 0.62f, 0.34f), 0.4f) * 1.1f, 1.8f));

        if (_goes is { } gone && _out > 0.36f) { _goes = null; Tell(() => Took?.Invoke(gone)); }
        if (_makes) Print(dt);
        _glow += ((_makes || _taken ? 0 : 1) - _glow) * (1 - MathF.Exp(-dt * 6));
        var fast = Math.Clamp(_slide.X, -6, 6);
        for (var i = 0; i < _all.Count; i++)
        {
            var mine = i == _on;
            var to = _makes ? mine ? Coming() : Aside(i) : Place(i);
            if (mine && !_makes)
            {
                to = Pose3.Of(to.At, (i - _turn) * Apart + MathF.Sin(Time * 0.8f) * 0.10f + _mouse.X * 0.10f, MathF.Cos(Time * 0.63f) * 0.05f - _mouse.Y * 0.04f, 0.012f * MathF.Sin(Time * 1.3f), 1.10f);
                if (_taken) to = Pose3.Of(new(0, 0.42f, 1.6f), 0.12f, 0.05f, -0.05f, 1);
            }
            if (_makes && mine) _all[i].At = new(to);
            else _all[i].At.Go(to, dt, _taken && mine ? 1.2f : 1.7f, 0.74f);
            var (at, kind) = (_all[i].At.Now, _all[i].Kind);
            if (Math.Abs(at.At.X) > 6.5f || Math.Abs(i - _turn) * Apart > 1.9f) continue;
            var near = 1 - Math.Min(1, Math.Abs(i - _turn));
            if (mine) f.Spark(at.At - new Vector3(0, 0, 0.6f), new(2.3f, 1.6f), Vector3.Lerp(FairFrame.Rgb(On.One), FairFrame.Rgb(On.Two), 0.5f), 0.42f * near * _glow);
            // The strip flutters when it runs along.
            var bend = 0.035f * MathF.Sin(Time * 1.4f + i * 1.1f) + (mine ? 0 : -0.10f) + fast * 0.02f;
            f.Add(FairShape.Card, at.Matrix, Half, Vector3.Lerp(FairFrame.Rgb(kind.One), FairFrame.Rgb(kind.Two), 0.35f), FairStuff.Ticket, picture: _all[i].Front, extra: new(bend, 0, 0, mine ? 0 : 0.42f * (1 - near)));
        }
        foreach (var g in _gone)
        {
            g.Gone += dt;
            g.At.Go(Pose3.Of(new(-0.7f, -3.4f, 1.6f), -0.7f, 0.9f, 1.3f, 0.8f), dt, 0.55f, 0.95f);
            f.Add(FairShape.Card, g.At.Now.Matrix, Half, Vector3.Lerp(FairFrame.Rgb(g.Kind.One), FairFrame.Rgb(g.Kind.Two), 0.35f), FairStuff.Ticket, picture: g.Front, extra: new(-0.25f * Math.Min(1, g.Gone * 2), 0, 0, 0.2f * Math.Min(1, g.Gone)));
        }
        _gone.RemoveAll(g => g.Gone > 1.5f);
        // It is only taken for as long as the page needs to go on, for it can also come back here.
        if (_taken && _out > 1.6f) _taken = false;
    }

    /// <summary>The ticket comes out of the machine line by line. It only gets out completely once it is known what is on it.</summary>
    private void Print(float dt)
    {
        var f = Frame;
        var on = FairFrame.Rgb(On.One);
        var leaves = Ease(_since, 0, 0.35f);
        var y = Slot - 0.44f - 1.2f * (1 - leaves);
        f.Box(new(0, y, 0.35f), new(1.30f, 0.42f, 0.42f), Red, FairStuff.Paint, 0.10f);
        f.Box(new(0, y + 0.43f, 0.35f), new(1.16f, 0.035f, 0.20f), Gold, FairStuff.Metal, 0.03f);
        f.Box(new(0, y + 0.455f, 0.35f), new(1.02f, 0.020f, 0.050f), new(0.01f), FairStuff.Paint, 0.01f);
        f.Box(new(0, y, 0.78f), new(0.92f, 0.20f, 0.02f), FairFrame.Rgb(0x2A0A12), FairStuff.Paint, 0.02f);
        for (var i = 0; i < 7; i++)
        {
            Vector3 at = new((i - 3) * 0.24f, y, 0.82f), c = Vector3.Lerp(new(1, 0.66f, 0.28f), on, 0.25f);
            var lit = MathF.Pow(0.5f + 0.5f * MathF.Sin(Time * 9 - i * 0.9f), 3);
            f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(at), new(0.055f), c, FairStuff.Lamp, glow: 0.4f + 4 * lit, casts: false);
            f.Spark(at + new Vector3(0, 0, 0.05f), new(0.24f), c, 0.05f + 0.35f * lit);
        }
        _next -= dt;
        var most = _seals ? 1.02f : 0.70f;
        if (_next <= 0)
        {
            // While it is still being looked for, the machine goes on humming and shaking.
            _next = _comes < most - 0.03f ? 0.115f : 0.55f;
            var by = _comes < most - 0.03f ? 0.062f : 0;
            _comes = Math.Min(most, _comes + by);
            Sound(by > 0 ? "fair-slide" : "fair-tick", 0, by > 0 ? 0.5f : 0.4f, by > 0 ? 1.35f + 0.25f * _comes : 0.7f);
            if (by > 0) { Shake(0.07f, 25); Glitter(new((Chance.NextSingle() - 0.5f) * 1.8f, Slot + 0.02f, 0.5f), 3, 0.7f, FairFrame.Rgb(On.Two), 0.025f, 0.1f, 0.5f, way: new(0, 1, 0.3f)); }
        }
        f.Spark(new(0, Slot + 0.02f, 0.45f), new(1.3f, 0.16f), FairFrame.Rgb(On.Two), 0.45f + 0.15f * MathF.Sin(Time * 11));
        if (!_seals || _comes < 1 || _since < 1.5f) return;
        // Out, with a jump and a turn, and the stamp comes down.
        _makes = false;
        _all[_on].At.Push(new(0, 2.6f, 2.0f), new(0, 13, 0));
        var top = new Vector3(0, 0.1f, 0.4f);
        Sound("fair-land", 0, 1.1f, 1.1f);
        Sound("fair-win", 0, 0.8f);
        Shake(0.4f);
        Flash(0.14f);
        Glitter(top, 90, 3.4f, FairFrame.Rgb(On.Two), 0.05f, 0.5f, 1.1f);
        Confetti(top, 80, 4.2f, on);
        var kind = On;
        Tell(() => Sealed?.Invoke(kind));
        Turn();
    }

    /// <summary>For checks.</summary>
    internal string Describe() => $"{_all.Count} tickets on {On.Id}{(_makes ? $", printed {_comes:0.00}" : "")}{(_taken ? ", taken" : "")}";
}
