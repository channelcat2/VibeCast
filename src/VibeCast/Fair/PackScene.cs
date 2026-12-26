using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// A card pack that is ripped open. Its top is torn off, by pulling along with the mouse or a stick, or press by press. Then it sinks to the bottom of the screen,
/// and one card after the other slides up out of it to its place, without a pause between. There they are turned over, the best one last.
/// </summary>
internal sealed class PackScene : FairScene
{
    private enum Part { Tear, Torn, Cards, Done }
    private readonly FairPicture _front;
    private Follow3 _pack;
    private Part _part = Part.Tear;
    private float _torn, _tornTo, _since, _strain, _heat;
    private bool _ready, _waits = true;
    private Vector2 _mouse;
    private float _pulled = -1;
    // The strip that comes off.
    private Vector3 _stripAt, _stripSpeed;
    private float _stripTurn;
    // The cards.
    private readonly List<(Prize Prize, Follow3 At, float Turned, bool Open, bool Seen, float Bend)> _cards = [];
    private float _wait, _opens = -1;

    /// <summary>A card was turned over.</summary>
    public event Action<Prize>? Shown;
    public PackKind On { get; }

    /// <param name="kind">The page fills it, see <see cref="Fill"/>.</param>
    public PackScene(PackKind kind)
    {
        (On, _front) = (kind, Front(kind));
        _pack = new(Pose3.Of(new(0, -3.88f, 0)));
        (Frame.Low, Frame.High) = (new(0.010f, 0.010f, 0.030f), new(0.075f, 0.040f, 0.140f));
    }

    private static readonly Dictionary<string, FairPicture> Fronts = [];
    internal static FairPicture Front(PackKind k)
    {
        // The ones that come with VibeCast stay the same, so their pictures do too.
        if (Fronts.TryGetValue(k.Id, out var there)) return there;
        var made = new FairPicture(ct => FairArt.Pack(k, ct));
        return PackKind.All.Contains(k) || k.Id is "make" or "mix" ? Fronts[k.Id] = made : made;
    }

    public override IEnumerable<(Nav Key, string Does)> Hints => _part switch
    {
        Part.Tear => _ready ? [(Nav.Right, "Tear"), (Nav.Select, "Rip it open")] : [],
        Part.Cards => [(Nav.Select, "Turn over"), (Nav.Down, "Turn over all")],
        _ => [],
    };
    public override bool Sticks => _part == Part.Tear;

    /// <summary>What is in the pack, the best one last. Without anything it goes back to the others.</summary>
    public void Fill(IReadOnlyList<Prize> cards)
    {
        if (_part != Part.Tear || cards.Count == 0) return;
        _cards.AddRange(cards.Select(c => (c, default(Follow3), 0f, false, false, 0f)));
        (_ready, _waits) = (true, false);
        Turn();
    }

    public override bool OnNav(Nav key)
    {
        switch (_part)
        {
            case Part.Tear:
                if (key is Nav.Right or Nav.Left or Nav.Select or Nav.Down or Nav.Up)
                {
                    if (!_ready || _since < 0.4f) return true;
                    if (key == Nav.Select) Tear(1.05f); else Tear(_tornTo + 0.13f);
                    return true;
                }
                return key == Nav.Back && _tornTo > 0;
            case Part.Torn: return key is not Nav.Menu;
            case Part.Cards:
                if (key is Nav.Select or Nav.Right) { Open(); return true; }
                if (key == Nav.Down) { while (_cards.Any(c => !c.Open)) Open(true); return true; }
                return key is Nav.Left or Nav.Up or Nav.Back;
            default: return key == Nav.Select;
        }
    }

    private void Tear(float to)
    {
        if (_part != Part.Tear || !_ready || to <= _tornTo) return;
        if (_tornTo <= 0) Sound("fair-crinkle", -0.3f, 1.4f, 0.9f);
        _tornTo = Math.Min(1.05f, to);
    }

    public override void Point(Vector2 at) => _mouse = at;
    public override void Click(Vector2 at)
    {
        _mouse = at;
        if (_part == Part.Cards) OnNav(Nav.Select);
        else if (_part == Part.Tear) Tear(_tornTo + 0.2f);
    }
    public override void Pull(Vector2 from, Vector2 to)
    {
        if (_part != Part.Tear) return;
        // Along the top of the pack, from one side to the other.
        if (_pulled < 0) _pulled = _tornTo;
        Tear(_pulled + Math.Abs(to.X - from.X) * 1.7f);
    }
    public override void LetGo() => _pulled = -1;

    private void Open(bool all = false)
    {
        var i = _cards.FindIndex(c => !c.Open);
        if (i < 0 || !all && _opens >= 0 && Time - _opens < 0.32f) return;
        var c = _cards[i];
        c.Open = true;
        c.At.Push(new(0, 0.4f, 2.8f), new(0, all ? 5 : 3, 0));
        _cards[i] = c;
        (_opens, _wait) = (Time, 0);
        Sound("fair-flip", Slot(i).X / 3, 1, 1 + i * 0.05f);
    }

    /// <summary>Where a card lies after it was turned over.</summary>
    private Vector3 Slot(int i) => new((i - (_cards.Count - 1) / 2f) * 1.22f, 0.05f, 0);

    protected override void Move(float dt)
    {
        _since += dt;
        var f = Frame;
        f.Box(new(0, -1.34f - (_part == Part.Tear ? 0 : 2.2f * Ease(_since, 0, 0.55f)), 4), new(30, 0.1f, 14), FairFrame.Rgb(0x1C1836), FairStuff.Floor, casts: false);
        Look(_part == Part.Tear ? new(_mouse.X * 0.12f, 0.35f, 3.9f) : new(0, 0.05f, 6.0f), new(0, _part == Part.Tear ? 0.02f : -0.05f, 0), dt, 0.55f);
        var c = Vector3.Lerp(FairFrame.Rgb(On.One), FairFrame.Rgb(On.Two), 0.5f);
        (f.TintA, f.TintB) = (new(Vector3.Lerp(FairFrame.Rgb(On.One), new(0.8f), 0.12f) * 1.4f, 1.8f), new(Vector3.Lerp(FairFrame.Rgb(On.Two), new(0.8f), 0.12f) * 1.2f, 1.8f));

        if (_part == Part.Tear) Tearing(dt);
        Pack(dt);
        if (_part >= Part.Torn) Strip(dt);
        if (_part is Part.Torn or Part.Cards or Part.Done) Cards(dt);
    }
    private void Tearing(float dt)
    {
        if (_ready && Stick.Length() > 0.35f && _since > 0.4f) Tear(_tornTo + Stick.Length() * dt * 1.1f);
        var before = _torn;
        // The foil gives way in little jerks.
        var speed = Math.Clamp((_tornTo - _torn) * 9, 0, 3.2f) * (0.65f + 0.5f * MathF.Abs(MathF.Sin(_torn * 41)));
        _torn = Math.Min(_tornTo, _torn + speed * dt);
        _strain += ((_torn > before ? 1 : 0) - _strain) * (1 - MathF.Exp(-dt * 10));
        _heat += (Math.Clamp(_torn, 0, 1) - _heat) * (1 - MathF.Exp(-dt * 6));
        if (_torn > before)
        {
            var at = _pack.Now.At + new Vector3(-0.62f + 1.24f * _torn, 0.76f, 0.1f);
            if ((int)(_torn * 16) != (int)(before * 16)) { Sound("fair-rip", _torn * 0.5f - 0.25f, 0.55f + 0.4f * _torn, 0.85f + 0.35f * _torn); Shake(0.12f + 0.12f * _torn, 45); }
            Glitter(at, 2, 1.6f, FairFrame.Rare[(int)_cards[^1].Prize.Rarity], 0.026f, 0.03f, 0.6f, way: new(0.2f, 0.8f, 0.6f));
        }
        if (_torn < 1) return;
        // It is open.
        (_part, _since) = (Part.Torn, 0);
        var p = _pack.Now;
        (_stripAt, _stripSpeed) = (p.At, new(1.5f, 1.9f, 1.7f));
        var best = _cards[^1].Prize.Rarity;
        Sound("fair-rip", 0.3f, 1.2f, 1.25f);
        Sound("fair-open");
        Shake(0.45f);
        Flash(best >= Rarity.Epic ? 0.22f : 0.08f);
        Glitter(p.At + new Vector3(0, 0.72f, 0.1f), 90, 3.2f, FairFrame.Rare[(int)best], 0.05f, 0.35f, 1.1f, way: new(0, 1.1f, 0.4f));
        for (var i = 0; i < _cards.Count; i++) _cards[i] = _cards[i] with { At = new(Pose3.Of(p.At + new Vector3(0, -0.05f, 0.012f * (_cards.Count / 2f - i)), MathF.PI, 0, 0, 0.92f)) };
        Turn();
    }

    private void Pack(float dt)
    {
        Pose3 to;
        var strain = 0f;
        if (_part == Part.Tear)
        {
            strain = _strain;
            var jerk = _strain * 0.030f;
            to = Pose3.Of(new(jerk * MathF.Sin(Time * 47), 0.04f + 0.02f * MathF.Sin(Time * 1.6f), 0.35f), _waits ? MathF.Sin(Time * 2.2f) * 0.3f : -0.16f + 0.30f * _torn + jerk * MathF.Sin(Time * 39), 0.10f, -0.05f * _strain + jerk * MathF.Cos(Time * 53), 1.06f);
        }
        else if (_since < Out) to = Pose3.Of(new(0, -1.66f + 0.012f * MathF.Sin(Time * 3), 0.3f), 0.05f * MathF.Sin(Time * 1.7f), 0.20f, 0.02f * MathF.Sin(Time * 2.3f), 1.06f);
        else to = Pose3.Of(new(0.5f, -6.5f, 0.6f), 1.2f, 0.7f, -0.8f, 1.06f); // It is empty.
        if (_part >= Part.Torn && _since > Out + 2.2f) return;
        _pack.Go(to, dt, _part == Part.Tear ? 1.5f : _since < Out ? 1.35f : 0.55f, _part == Part.Tear ? 0.72f : 0.85f);
        var half = new Vector3(0.62f, 0.95f, 0.105f);
        // A puff of air comes out when it is opened.
        var full = _part >= Part.Torn ? 0.55f : 1 - 0.25f * Math.Clamp(_torn, 0, 1);
        var tint = Vector3.Lerp(FairFrame.Rgb(On.One), FairFrame.Rgb(On.Two), 0.35f);
        var best = _cards.Count > 0 ? _cards[^1].Prize.Rarity : Rarity.Common;
        var torn = Math.Min(1.0f, _torn);
        Frame.Add(FairShape.Pack, _pack.Now.Matrix, half, tint, FairStuff.Foil, glow: _heat * 0.9f, picture: _front, rare: best, extra: new(torn, 0, strain, full));
        if (torn > 0 && _part == Part.Tear)
        {
            Frame.Add(FairShape.Pack, _pack.Now.Matrix, half, tint, FairStuff.Foil, glow: _heat * 0.9f, picture: _front, rare: best, extra: new(torn, 1, strain, full));
            // The light that waits inside.
            var m = _pack.Now.Matrix;
            var c = FairFrame.Rare[(int)best];
            var wide = 0.60f * torn;
            Frame.Spark(Vector3.Transform(new(-0.62f + wide, 0.80f, 0.02f), m), new(wide * 1.1f, 0.10f + 0.10f * torn), c, 1.2f * torn);
            Frame.Spark(Vector3.Transform(new(-0.62f + wide, 0.76f + 0.50f * torn, 0), m), new(wide * 1.05f, 0.55f * torn), c, (0.55f + 0.25f * (int)best / 4f) * torn, 4);
        }
    }

    private void Strip(float dt)
    {
        if (_since > 2.2f) return;
        _stripSpeed += (new Vector3(0, -5.2f, 0) - _stripSpeed * 0.9f) * dt;
        _stripAt += _stripSpeed * dt;
        _stripTurn += dt;
        var kind = On;
        // It turns around its own middle, which is near the top of the pack.
        var place = Matrix4x4.CreateTranslation(-0.2f, -0.84f, 0) * Matrix4x4.CreateFromYawPitchRoll(_stripTurn * 3.1f, _stripTurn * 5.3f, _stripTurn * -4.0f) * Matrix4x4.CreateTranslation(_stripAt + new Vector3(0.2f, 0.84f, 0));
        Frame.Add(FairShape.Pack, place, new(0.62f, 0.95f, 0.105f), Vector3.Lerp(FairFrame.Rgb(kind.One), FairFrame.Rgb(kind.Two), 0.35f), FairStuff.Foil, picture: _front, extra: new(1, 1, 0.4f, 0.8f));
    }

    // How the cards leave the pack: when the first one does, how long after it each other one, and how long one takes to its place.
    private const float Begins = 0.42f, Apart = 0.21f, Takes = 0.72f;
    /// <summary>The last card is out of the pack, so that can go.</summary>
    private float Out => Begins + Apart * (_cards.Count - 1) + 0.40f;

    /// <summary>A card on its way: straight up out of the pack, whichever way that leans, and in one bow on to its place.</summary>
    private Pose3 Slides(int i, float dt)
    {
        var inside = _pack.Now;
        var t = _since - Begins - Apart * i;
        var from = inside.At + Vector3.Transform(new Vector3(0, -0.05f, 0.006f * (_cards.Count / 2f - i)) * inside.Size, inside.Turn);
        var lies = Quaternion.Normalize(inside.Turn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI));
        if (t < 0) return new(from, lies, 0.92f * inside.Size);
        if (t < dt)
        {
            Sound("fair-flip", Slot(i).X / 4, 0.75f, 1.15f + i * 0.07f);
            _pack.Push(new(0, -0.9f, 0), new(0, 0, (i % 2 == 0 ? 1 : -1) * 0.7f));
            Glitter(from + new Vector3(0, 0.95f, 0.1f), 10, 1.5f, FairFrame.Rare[(int)_cards[^1].Prize.Rarity], 0.035f, 0.25f, 0.8f, way: new(0, 1, 0.2f));
        }
        // Quick out of the pack, and soft into its place.
        var k = 1 - MathF.Pow(1 - Math.Clamp(t / Takes, 0, 1), 2.4f);
        var up = Vector3.Transform(Vector3.UnitY, inside.Turn);
        var (a, b, c, d) = (from, from + up * 1.95f, Slot(i) + new Vector3(0, 0.62f, 0.42f), Slot(i));
        var n = 1 - k;
        var at = a * (n * n * n) + b * (3 * n * n * k) + c * (3 * n * k * k) + d * (k * k * k);
        // It turns to its place once it is out, and leans into the bow.
        var turn = Quaternion.Slerp(lies, Quaternion.CreateFromYawPitchRoll(MathF.PI, 0, 0), Ease(k, 0.35f, 1));
        var lean = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Slot(i).X * 0.16f * MathF.Sin(MathF.PI * Ease(k, 0.3f, 1)));
        return new(at, Quaternion.Normalize(lean * turn), float.Lerp(0.92f * inside.Size, 0.94f, k));
    }

    private void Cards(float dt)
    {
        if (_part == Part.Torn && _since > Begins + Apart * (_cards.Count - 1) + Takes)
        {
            _part = Part.Cards;
            Turn();
        }
        var next = _cards.FindIndex(c => !c.Open);
        for (var i = 0; i < _cards.Count; i++)
        {
            var (p, at, turned, open, seen, bend) = _cards[i];
            Pose3 to;
            var quick = 1.7f;
            if (_part == Part.Torn)
            {
                at = new(Slides(i, dt));
                to = at.Now;
            }
            else if (!open)
            {
                var up = i == next ? 1 : 0;
                // The next one leans forward, and what is special already glows at its edges.
                to = Pose3.Of(Slot(i) + new Vector3(0, up * (0.07f + 0.02f * MathF.Sin(Time * 2.4f)), up * 0.45f), MathF.PI + up * 0.22f * MathF.Sin(Time * 1.4f), up * 0.05f, 0, 0.94f);
                if (up == 1 && p.Rarity >= Rarity.Epic)
                {
                    _wait += dt;
                    var k = Math.Min(1, _wait / 1.2f);
                    if (_wait - dt <= 0.05f && _wait > 0.05f) Sound("fair-swell", 0, p.Rarity == Rarity.Legendary ? 1.2f : 0.8f, p.Rarity == Rarity.Legendary ? 0.8f : 1);
                    Halo(p, at.Now, k * (0.5f + 0.2f * MathF.Sin(Time * 9)));
                    var tremble = k * (p.Rarity == Rarity.Legendary ? 0.022f : 0.012f);
                    to = to with { At = to.At + new Vector3(MathF.Sin(Time * 61), MathF.Sin(Time * 73 + 1), 0) * tremble };
                    if (Chance.NextSingle() < dt * 26 * k) Glitter(at.Now.At + new Vector3((Chance.NextSingle() - 0.5f) * 1.1f, -0.7f, 0.1f), 1, 0.7f, FairFrame.Rare[(int)p.Rarity], 0.035f, 0.05f, 1.1f, -1.4f, new(0, 1, 0));
                }
            }
            else
            {
                turned += dt;
                var k = Ease(turned, 0, 0.34f);
                var front = Ease(turned, 0.02f, 0.25f) * (1 - Ease(turned, 0.62f + 0.12f * (int)p.Rarity, 1.0f + 0.12f * (int)p.Rarity));
                to = Pose3.Of(Slot(i) + new Vector3(0, 0.10f * front + 0.015f * MathF.Sin(Time * 1.4f + i), 0.9f * front), MathF.PI * (1 - k) + (1 - front) * 0.08f * MathF.Sin(Time * 0.9f + i), 0, 0, 0.98f + front * 0.20f);
                quick = 2.6f;
                bend = MathF.Sin(k * MathF.PI) * 0.22f;
                if (!seen && turned > 0.26f)
                {
                    seen = true;
                    Reveal(p, at.Now.At + new Vector3(0, 0, 0.2f));
                    Tell(() => Shown?.Invoke(p));
                }
                if (seen) Halo(p, at.Now, 0.35f + 0.65f * front);
            }
            at.Go(to, dt, quick, 0.70f);
            _cards[i] = (p, at, turned, open, seen, bend);
            Frame.Card(p, at.Now, bend, 1);
        }
        if (_part == Part.Cards && _cards.All(c => c.Seen) && _cards.Min(c => c.Turned) > 1.35f + 0.12f * (int)_cards[^1].Prize.Rarity)
        {
            _part = Part.Done;
            End(_cards.Select(c => (c.Prize, c.At.Now)));
        }
    }

    /// <summary>For checks.</summary>
    internal string Describe() => $"packs {_part} on {On.Id}, torn {_torn:0.00}, {_cards.Count(c => c.Seen)} of {_cards.Count} seen";
}
