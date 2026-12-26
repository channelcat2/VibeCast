using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The card packs. One is chosen from all of them, or a new one is made: cards fly into it, and it is sealed. When it is ripped its top is torn off, by pulling along with the mouse or a stick, or press by press, and the
/// cards are turned over one after the other, the best one last.
/// </summary>
internal sealed class PackScene : FairScene
{
    private enum Part { Choose, Make, Tear, Torn, Cards, Done }
    private readonly List<PackKind> _kinds;
    private readonly FairPicture[] _fronts;
    private readonly Follow3[] _packs;
    private Part _part;
    private int _on;
    private float _turn, _torn, _tornTo, _since, _strain, _heat;
    private bool _ready, _waits;
    private Vector2 _mouse;
    private float _pulled = -1;
    // The strip that comes off.
    private Vector3 _stripAt, _stripSpeed;
    private float _stripTurn;
    // The cards.
    private readonly List<(Prize Prize, Follow3 At, float Turned, bool Open, bool Seen, float Bend)> _cards = [];
    private float _wait, _opens = -1;

    /// <summary>The pack in front was taken.</summary>
    public event Action<PackKind>? Took;
    /// <summary>The new pack is sealed, and lies among the others.</summary>
    public event Action<PackKind>? Sealed;
    /// <summary>Another pack is in front now.</summary>
    public event Action<PackKind>? Picked;
    /// <summary>A card was turned over.</summary>
    public event Action<Prize>? Shown;
    public PackKind On => _kinds[_on];
    public bool Choosing => _part == Part.Choose;

    /// <param name="rip">There is only one, which is ripped open here. The page fills it, see <see cref="Fill"/>.</param>
    /// <param name="make">The one in front is new, and is being made until <see cref="Seal"/>.</param>
    public PackScene(IReadOnlyList<PackKind> kinds, int on = 0, bool rip = false, bool make = false)
    {
        if (rip) (_part, _waits) = (Part.Tear, true);
        if (make) _part = Part.Make;
        _kinds = [.. kinds];
        _fronts = [.. kinds.Select(Front)];
        _on = Math.Clamp(on, 0, kinds.Count - 1);
        _turn = _on;
        _packs = [.. kinds.Select((_, i) => new Follow3(Place(i) with { At = Place(i).At + new Vector3(0, -4 - Math.Abs(i - _on) * 0.8f, 0) }))];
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

    public void Start() { Turn(); Tell(() => Picked?.Invoke(On)); }

    private bool _seals;
    /// <summary>All that belongs in the new pack is there.</summary>
    /// <param name="kind">What it is called in the end.</param>
    public void Seal(PackKind kind)
    {
        if (kind != On) (_kinds[_on], _fronts[_on]) = (kind, Front(kind));
        _seals = true;
    }

    public override IEnumerable<(Nav Key, string Does)> Hints => _part switch
    {
        Part.Choose => [(Nav.Right, "Look through the packs"), (Nav.Select, On.Id == "make" ? "Make a pack" : "Take this pack")],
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

    private Pose3 Place(int i)
    {
        var d = i - _turn;
        var a = Math.Clamp(d, -4.5f, 4.5f);
        var side = Math.Sign(d) * Math.Min(1, Math.Abs(d));
        return Pose3.Of(new(a * 0.98f + side * 0.62f, 0.12f, -Math.Min(1, Math.Abs(d)) * 1.35f - Math.Abs(a) * 0.22f), -side * 0.62f, 0, 0, 1.0f);
    }

    public override bool OnNav(Nav key)
    {
        switch (_part)
        {
            case Part.Choose:
                if (key is Nav.Left or Nav.Right)
                {
                    var to = Math.Clamp(_on + (key == Nav.Left ? -1 : 1), 0, _kinds.Count - 1);
                    if (to == _on) return true;
                    _on = to;
                    Sound("fair-crinkle", key == Nav.Left ? -0.3f : 0.3f);
                    Start();
                    return true;
                }
                if (key != Nav.Select) return false;
                _packs[_on].Push(new(0, 0.9f, 2.2f), new(0, 4, 0));
                Sound("fair-crinkle", 0, 1.6f, 0.8f);
                Shake(0.18f);
                var kind = On;
                Tell(() => Took?.Invoke(kind));
                return true;
            case Part.Make: return key is not (Nav.Back or Nav.Menu);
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
        if (_part == Part.Choose)
        {
            // The one under the pointer comes to the middle, and the one in the middle is taken.
            var (from, way) = Frame.Line(at, Aspect);
            var under = Enumerable.Range(0, _packs.Length).Where(i => { var c = _packs[i].Now; var p = from + way * ((c.At.Z - from.Z) / way.Z) - c.At; return Math.Abs(p.X) < (i == _on ? 0.75f : 0.42f) && Math.Abs(p.Y) < 1.1f; }).OrderBy(i => Math.Abs(i - _on)).ToList();
            if (under.Count == 0) return;
            if (under[0] == _on) OnNav(Nav.Select); else { _on = under[0]; Sound("fair-crinkle"); Start(); }
        }
        else if (_part == Part.Cards) OnNav(Nav.Select);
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
        f.Box(new(0, -1.34f, 4), new(30, 0.1f, 14), FairFrame.Rgb(0x1C1836), FairStuff.Floor, casts: false);
        var cards = _part is Part.Cards or Part.Done;
        Look(_part switch { Part.Choose => new(_mouse.X * 0.12f, 0.36f, 6.5f), Part.Make => new(_mouse.X * 0.12f, 0.62f, 6.0f), Part.Tear => new(_mouse.X * 0.12f, 0.35f, 3.9f), Part.Torn => new(0, 0.3f, 4.4f), _ => new(0, 0.05f, 6.0f) }, cards ? new(0, -0.05f, 0) : new(0, _part is Part.Choose or Part.Make ? -0.09f : 0.02f, 0), dt, 0.55f);
        _turn = Glide(new(_turn, 0, 0), new(_on, 0, 0), ref _slide, 0.22f, dt).X;
        var c = Vector3.Lerp(FairFrame.Rgb(On.One), FairFrame.Rgb(On.Two), 0.5f);
        (f.TintA, f.TintB) = (new(Vector3.Lerp(FairFrame.Rgb(On.One), new(0.8f), 0.12f) * 1.4f, 1.8f), new(Vector3.Lerp(FairFrame.Rgb(On.Two), new(0.8f), 0.12f) * 1.2f, 1.8f));

        if (_part == Part.Tear) Tearing(dt);
        if (_part == Part.Make) Making(dt);
        for (var i = 0; i < _packs.Length; i++) Pack(i, dt, c);
        if (_part >= Part.Torn) Strip(dt);
        if (_part is Part.Torn or Part.Cards or Part.Done) Cards(dt);
    }
    private Vector3 _slide;

    private readonly List<(Vector3 From, float Turn, float Since)> _flying = [];
    private float _next, _stuffed;
    private int _went;
    private static readonly Prize Blank = new() { Key = "blank", Name = "", Picture = new(_ => Task.FromResult<byte[]?>(null)), Poster = _ => Task.FromResult<System.Windows.Media.Imaging.BitmapSource?>(null) };

    /// <summary>Cards come from all around and slip into the open pack, until it is full and gets its seal.</summary>
    private void Making(float dt)
    {
        var top = _packs[_on].Now.At + new Vector3(0, 0.62f, 0.02f);
        _next -= dt;
        if (_since > 0.45f && _next <= 0 && !(_seals && _went >= 7))
        {
            _next = 0.17f;
            _went++;
            var a = Chance.NextSingle() * MathF.Tau;
            _flying.Add((new(MathF.Cos(a) * 3.4f, 1.0f + 1.1f * Chance.NextSingle(), 0.4f + MathF.Sin(a) * 1.4f), a * 3, 0));
        }
        for (var i = _flying.Count - 1; i >= 0; i--)
        {
            var (from, turn, since) = _flying[i];
            since += dt;
            var k = Ease(since, 0, 0.62f);
            var down = Ease(since, 0.55f, 0.85f);
            if (since > 0.86f)
            {
                _flying.RemoveAt(i);
                _stuffed = Math.Min(1, _stuffed + 0.14f);
                _packs[_on].Push(new(0, -0.55f, 0), new(0, (Chance.NextSingle() - 0.5f) * 2.5f, 0));
                Sound("fair-slide", 0, 0.7f, 0.9f + 0.05f * Math.Min(8, _went));
                Glitter(top, 9, 1.8f, FairFrame.Rgb(On.Two), 0.035f, 0.15f, 0.7f, way: new(0, 0.8f, 0.3f));
                continue;
            }
            _flying[i] = (from, turn, since);
            var over = top + new Vector3(0, 0.95f, 0);
            var at = Vector3.Lerp(from, over, k) + new Vector3(0, 0.5f * MathF.Sin(k * MathF.PI), 0) - new Vector3(0, 1.35f * down, 0);
            var pose = Pose3.Of(at, MathF.PI + turn * (1 - k), 0.9f * (1 - k), turn * 0.4f * (1 - k), 0.86f);
            Frame.Card(Blank, pose);
            Frame.Spark(at - new Vector3(0, 0, 0.3f), new(0.9f), FairFrame.Rgb(On.Two), 0.22f * (1 - down));
        }
        Frame.Spark(top + new Vector3(0, 0.25f, -0.2f), new(0.75f, 0.9f), FairFrame.Rgb(On.Two), 0.25f + 0.10f * MathF.Sin(Time * 7), 4);
        if (!_seals || _went < 7 || _flying.Count > 0 || _since < 1.7f) return;
        // Closed, with a thump.
        _part = Part.Choose;
        _packs[_on].Push(new(0, 1.1f, 2.6f), new(0, 9, 0));
        Sound("fair-land", 0, 1.3f, 0.8f);
        Sound("fair-win", 0, 0.8f);
        Shake(0.45f);
        Flash(0.16f);
        Glitter(top, 110, 3.6f, FairFrame.Rgb(On.Two), 0.05f, 0.4f, 1.1f);
        Confetti(top, 70, 4.2f, FairFrame.Rgb(On.One));
        var kind = On;
        Tell(() => Sealed?.Invoke(kind));
        Turn();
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
            var at = _packs[_on].Now.At + new Vector3(-0.62f + 1.24f * _torn, 0.76f, 0.1f);
            if ((int)(_torn * 16) != (int)(before * 16)) { Sound("fair-rip", _torn * 0.5f - 0.25f, 0.55f + 0.4f * _torn, 0.85f + 0.35f * _torn); Shake(0.12f + 0.12f * _torn, 45); }
            Glitter(at, 2, 1.6f, FairFrame.Rare[(int)_cards[^1].Prize.Rarity], 0.026f, 0.03f, 0.6f, way: new(0.2f, 0.8f, 0.6f));
        }
        if (_torn < 1) return;
        // It is open.
        (_part, _since) = (Part.Torn, 0);
        var p = _packs[_on].Now;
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

    private void Pack(int i, float dt, Vector3 light)
    {
        var mine = i == _on;
        var kind = _kinds[i];
        ref var at = ref _packs[i];
        var to = Place(i);
        var strain = 0f;
        if (_part == Part.Choose)
        {
            if (mine) to = Pose3.Of(to.At + new Vector3(0, 0.03f * MathF.Sin(Time * 1.6f), 0.15f), MathF.Sin(Time * 0.8f) * 0.24f + _mouse.X * 0.12f, MathF.Cos(Time * 0.63f) * 0.07f, 0, 1.06f);
        }
        else if (_part == Part.Make)
        {
            to = mine ? Pose3.Of(new(0, -0.10f + 0.03f * MathF.Sin(Time * 2.1f), 0.2f), 0.35f * MathF.Sin(Time * 1.1f), 0.16f, 0.03f * MathF.Sin(Time * 3), 1.06f) : to with { At = to.At + new Vector3(Math.Sign(i - _on) * 1.6f, -0.2f, -1.4f) };
        }
        else if (!mine) to = to with { At = to.At + new Vector3(Math.Sign(i - _on) * 6, -0.4f, -3) };
        else if (_part == Part.Tear)
        {
            strain = _strain;
            var jerk = _strain * 0.030f;
            to = Pose3.Of(new(jerk * MathF.Sin(Time * 47), 0.04f + 0.02f * MathF.Sin(Time * 1.6f), 0.35f), _waits ? MathF.Sin(Time * 2.2f) * 0.3f : -0.16f + 0.30f * _torn + jerk * MathF.Sin(Time * 39), 0.10f, -0.05f * _strain + jerk * MathF.Cos(Time * 53), 1.06f);
        }
        else to = Pose3.Of(new(0, _since < 0.75f ? -0.80f : -6, 0.2f), 0.1f, 0.12f, 0.05f, 1.06f);
        if (_part >= Part.Torn && mine && _since > 2.4f || _part >= Part.Torn && !mine && _since > 1) return;
        at.Go(to, dt, _part >= Part.Torn && mine ? 0.8f : 1.5f, 0.72f);
        if (Math.Abs(at.Now.At.X) > 7.5f) return;
        var half = new Vector3(0.62f, 0.95f, 0.105f);
        var near = _part == Part.Choose ? 1 - Math.Min(1, Math.Abs(i - _turn)) : mine ? 1 : 0;
        // A puff of air comes out when it is opened.
        var full = _part >= Part.Torn && mine ? 0.55f : 1 - 0.25f * (mine ? Math.Clamp(_torn, 0, 1) : 0);
        // A new one is flat as long as it is empty.
        if (_part == Part.Make && mine) full = 0.18f + 0.82f * _stuffed;
        var tint = Vector3.Lerp(FairFrame.Rgb(kind.One), FairFrame.Rgb(kind.Two), 0.35f);
        var best = mine && _cards.Count > 0 ? _cards[^1].Prize.Rarity : Rarity.Common;
        var torn = mine && _part >= Part.Tear ? Math.Min(1.0f, _torn) : mine && _part == Part.Make ? 1 : 0;
        Frame.Add(FairShape.Pack, at.Now.Matrix, half, tint, FairStuff.Foil, glow: _heat * 0.9f, picture: _fronts[i], rare: best, extra: new(torn, 0, strain, full));
        if (torn > 0 && _part == Part.Tear)
        {
            Frame.Add(FairShape.Pack, at.Now.Matrix, half, tint, FairStuff.Foil, glow: _heat * 0.9f, picture: _fronts[i], rare: best, extra: new(torn, 1, strain, full));
            // The light that waits inside.
            var m = at.Now.Matrix;
            var c = FairFrame.Rare[(int)best];
            var wide = 0.60f * torn;
            Frame.Spark(Vector3.Transform(new(-0.62f + wide, 0.80f, 0.02f), m), new(wide * 1.1f, 0.10f + 0.10f * torn), c, 1.2f * torn);
            Frame.Spark(Vector3.Transform(new(-0.62f + wide, 0.76f + 0.50f * torn, 0), m), new(wide * 1.05f, 0.55f * torn), c, (0.55f + 0.25f * (int)best / 4f) * torn, 4);
        }
        if (_part == Part.Choose && near > 0.02f) Frame.Spark(at.Now.At - new Vector3(0, 0, 0.7f), new(2.0f, 1.9f), light, 0.42f * near);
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
        Frame.Add(FairShape.Pack, place, new(0.62f, 0.95f, 0.105f), Vector3.Lerp(FairFrame.Rgb(kind.One), FairFrame.Rgb(kind.Two), 0.35f), FairStuff.Foil, picture: _fronts[_on], extra: new(1, 1, 0.4f, 0.8f));
    }

    private void Cards(float dt)
    {
        if (_part == Part.Torn && _since > 1.05f)
        {
            _part = Part.Cards;
            Sound("fair-deal");
            Turn();
        }
        var next = _cards.FindIndex(c => !c.Open);
        for (var i = 0; i < _cards.Count; i++)
        {
            var (p, at, turned, open, seen, bend) = _cards[i];
            Pose3 to;
            var quick = 1.7f;
            if (_part == Part.Torn && _since < 0.72f)
            {
                // They slide out of the pack, whichever way that leans.
                var inside = _packs[_on].Now;
                var slides = new Vector3(0, 1.62f * Ease(_since, 0.12f, 0.70f) - 0.05f, 0.006f * (_cards.Count / 2f - i)) * inside.Size;
                at = new(new(inside.At + Vector3.Transform(slides, inside.Turn), Quaternion.Normalize(inside.Turn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI)), 0.92f * inside.Size));
                to = at.Now;
            }
            else if (_part == Part.Torn) to = Pose3.Of(new(0, 0.35f, 0.25f + 0.012f * (_cards.Count - i)), MathF.PI, 0, 0, 0.98f);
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
