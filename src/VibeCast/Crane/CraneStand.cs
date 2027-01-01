using System.Numerics;
using VibeCast.Core;
using VibeCast.Core.Physics;

namespace VibeCast;

/// <summary>How a machine is dressed.</summary>
/// <param name="Paper">The wallpaper behind the prizes: 0 sun rays, 1 dots, 2 waves, 3 stars.</param>
/// <param name="How">What one does there, in one line.</param>
internal sealed record CraneLook(CraneKind Kind, string Name, string How, bool Skill, uint Body, uint A, uint B, int Paper)
{
    public static readonly CraneLook[] All =
    [
        new(CraneKind.Classic, "Cuddle Claw", "Hang the claw over a prize and drop it.", false, 0xE8294B, 0xFF3D7F, 0xFFB02E, 0),
        new(CraneKind.Bridge, "Bridge Walk", "The box is too heavy to carry. Lift one end after the other until it falls between the bars.", true, 0x2A3FA8, 0x2FB8FF, 0x8A5CFF, 2),
        new(CraneKind.Capsules, "Capsule Rush", "Scoop a capsule out of the pile.", false, 0xF2A516, 0xFFB72B, 0xFF4FA0, 1),
        new(CraneKind.Rings, "Ring Pull", "Put a prong through the ring and pull the box over the edge.", true, 0x0F8F78, 0x25E0B0, 0x2F9BFF, 3),
        new(CraneKind.Jumbo, "Big Hug", "Huge prizes and a huge claw.", false, 0x7A34C9, 0xB45CFF, 0xFF5CB8, 0),
        new(CraneKind.Tower, "Tumble Tower", "Pull at the right spot. All that comes down in front is yours.", true, 0xD9480F, 0xFF7A2B, 0xFFD23C, 1),
        new(CraneKind.Takoyaki, "Takoyaki Drop", "Scoop up ping-pong balls, then drop them. A golden hollow wins, a blue one gives you another scoop.", true, 0xB81D24, 0xFF4B33, 0xFFC23C, 2),
        new(CraneKind.Sweets, "Sweet Push", "Drop candy on the moving shelf and push the prizes over the edge.", false, 0xE0559B, 0xFF6FB5, 0x62D9FF, 1),
    ];
    public static CraneLook Of(CraneKind kind) => All.First(l => l.Kind == kind);
}

/// <summary>A machine in the room: its cabinet, and everything in it as <see cref="CranePainter"/> wants it. Belongs to one thread, but not always to the same.</summary>
internal sealed class CraneStand(CraneGame game, float x, int number)
{
    private static readonly Vector3 White = Vector3.One;
    private const int Body = 17, LampA = 18, LampB = 19, Paper = 20, Sign = 21, Panel = 22, Glowing = 23, Sweet = 24, Pong = 25, Cover = 26, Plate = 27, Pit = 28, Dome = 29, Cased = 31, Glass = 30, Bulb = 32, Digits = 33, Coins = 34, Card = 35, Grille = 36, Flap = 37;

    public CraneGame Game => game;
    public CraneLook Look { get; } = CraneLook.Of(game.Kind);
    public int Number => number;
    public float X => x;
    /// <summary>How large it stands in the room, and how high its floor is there. The largest machine would hide those beside it.</summary>
    public float Scale { get; } = game.Kind == CraneKind.Jumbo ? 0.72f : 1;
    public float Floor => 0.92f;
    public float Wide => (game.Size.X + 0.14f * Unit) * Scale;
    /// <summary>How large its details are, next to one of the usual size.</summary>
    private float Unit => game.Kind == CraneKind.Jumbo ? 1.6f : 1;
    /// <summary>Where the pictures of its prizes are, or -1.</summary>
    public Func<CranePrize, int> CoverOf { get; set; } = _ => -1;
    /// <summary>The colour that goes with the picture of a prize.</summary>
    public Func<CranePrize, Vector3> ToneOf { get; set; } = _ => new(0.03f);

    public CraneShapes Inside { get; } = new();
    public CraneShapes Outside { get; } = new();

    // ---- The cabinet ----

    private readonly List<CraneShape> _blocks = [], _rods = [], _panes = [];
    private void Block(Vector3 at, Vector3 half, float round, int paint, float more = -1, float shine = 0, Vector3? colour = null, Quaternion? turn = null)
    {
        round = Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.98f);
        _blocks.Add(CraneShape.Of(at, turn ?? Quaternion.Identity, half - new Vector3(round), round, colour ?? White, paint, more, shine));
    }

    /// <summary>The lever and the button before the glass, as they are now.</summary>
    private Vector2 _lean;
    private float _pressed;
    private Vector3 _desk;
    private Quaternion _tilt;

    /// <summary>With its bulbs, its mascot and all small parts. A slow graphics card does without.</summary>
    public bool Rich { get; set; } = true;
    private readonly List<CraneShape> _more = [], _moreRods = [];
    private float _roof, _signAt;
    /// <summary>Who sits on the roof.</summary>
    private int Mascot => Array.FindIndex(ToyModel.All, t => t.Id == game.Kind switch
    {
        CraneKind.Bridge => "dragon", CraneKind.Capsules => "chick", CraneKind.Rings => "axolotl", CraneKind.Jumbo => "whale", CraneKind.Tower => "dino", CraneKind.Takoyaki => "octopus", CraneKind.Sweets => "bunny", _ => "bear",
    });

    /// <summary>What makes a cabinet a rich one: bulbs around the sign, chrome around the glass, and all that is on its front.</summary>
    private void Trim(float low, float ground, float front, float sh)
    {
        var (w, h, d, u) = (game.Size.X / 2, game.Size.Y, game.Size.Z / 2, Unit);
        var post = 0.030f * u;
        void Piece(Vector3 at, Vector3 half, float round, int paint, float more = -1, Quaternion? turn = null)
        {
            round = Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.98f);
            _more.Add(CraneShape.Of(at, turn ?? Quaternion.Identity, half - new Vector3(round), round, White, paint, more));
        }
        void Bar(Vector3 a, Vector3 b, float r, int paint) => _moreRods.Add(CraneShape.Rod(a, b, r, White, paint));
        // Bulbs that run around the sign, each in a socket of chrome.
        var (bw, bh, bz) = (w + post * 2.4f, sh + 0.036f * u, front + post * 1.5f);
        var (nx, ny) = ((int)MathF.Round(bw * 2 / (0.052f * u)), (int)MathF.Round(bh * 2 / (0.052f * u)));
        var all = 2 * (nx + ny);
        for (var i = 0; i < all; i++)
        {
            var (x, y) = i < nx ? (-1 + 2f * i / nx, 1f) : i < nx + ny ? (1f, 1 - 2f * (i - nx) / ny) : i < 2 * nx + ny ? (1 - 2f * (i - nx - ny) / nx, -1f) : (-1f, -1 + 2f * (i - 2 * nx - ny) / ny);
            var at = new Vector3(x * bw, _signAt + y * bh, bz);
            _moreRods.Add(CraneShape.Rod(at - new Vector3(0, 0, 0.010f * u), at - new Vector3(0, 0, 0.004f * u), 0.0125f * u, White, CranePaint.Gold));
            _moreRods.Add(CraneShape.Rod(at, at, 0.0100f * u, White, Bulb) with { More = new(-1, i, 0, 0) });
        }
        // A step of gold for the one on the roof.
        Piece(new(0, _roof + 0.012f * u, d * 0.45f), new(w * 0.72f, 0.012f * u, d * 0.42f), 0.008f * u, CranePaint.Gold);
        Piece(new(0, _roof + 0.032f * u, d * 0.45f), new(w * 0.58f, 0.012f * u, d * 0.34f), 0.008f * u, Body);
        // Chrome around the glass, with a bolt in each corner.
        var (gw, z) = (w - 0.002f, front + post * 0.2f);
        foreach (var gx in new[] { -1, 1 })
        {
            Bar(new(gx * gw, 0.004f, z), new(gx * gw, h - 0.012f, z), 0.0050f * u, CranePaint.Chrome);
            foreach (var y in new[] { 0.02f, 0.5f, 0.98f }) { var at = new Vector3(gx * (w + post * 1.55f), y * h, front + post * 1.02f); Bar(at, at + new Vector3(0, 0, 0.002f * u), 0.0058f * u, CranePaint.Chrome); }
        }
        Bar(new(-gw, h - 0.018f * u, z), new(gw, h - 0.018f * u, z), 0.0050f * u, CranePaint.Chrome);
        // The front below: where the coins go in, a card that says how it is played, the loudspeaker, and a plate against shoes.
        var face = front + post - 0.006f;
        var (mid, tall) = ((low + ground) / 2, (low - ground) / 2);
        var side = w * 0.44f;
        Piece(new(side, mid + tall * 0.10f, face), new(0.082f * u, Math.Min(0.150f * u, tall * 0.44f), 0.010f), 0.008f, CranePaint.Chrome);
        Piece(new(side, mid + tall * 0.10f, face + 0.006f), new(0.075f * u, Math.Min(0.143f * u, tall * 0.42f), 0.008f), 0.005f, Coins);
        Piece(new(-w + 0.135f * u, mid - tall * 0.50f, face), new(0.090f * u, 0.048f * u, 0.006f), 0.004f, Grille);
        Piece(new(0, ground + 0.055f, face), new(w + post * 1.6f, 0.050f, 0.008f), 0.004f, CranePaint.Steel);
        foreach (var gx in new[] { -1, 1 }) foreach (var gz in new[] { -1, 1 }) Bar(new(gx * w, ground + 0.004f, gz * d), new(gx * w, ground + 0.02f, gz * d), 0.028f * u, CranePaint.Rubber);
        // The card lies on the desk, under glass, and rims of chrome go around the lever and the button.
        var up = Vector3.Transform(Vector3.UnitY, _tilt);
        Piece(_desk + new Vector3(0, 0, 0.012f * u) + up * 0.0205f * u, new(0.062f * u, 0.0012f, 0.040f * u), 0.0008f, Card, turn: _tilt);
        foreach (var gx in new[] { -1, 1 }) Bar(_desk + new Vector3(gx * 0.16f * u, 0, 0) + up * 0.0005f * u, _desk + new Vector3(gx * 0.16f * u, 0, 0) + up * 0.0010f * u, (gx < 0 ? 0.0365f : 0.0405f) * u, CranePaint.Chrome);
        // The clock stands behind it.
        Piece(Clock - new Vector3(0, 0, 0.004f * u), new(0.046f * u, 0.024f * u, 0.010f * u), 0.006f * u, CranePaint.Black, turn: Leans);
    }
    private float High => Math.Min(0.34f, game.Size.X * 0.46f);
    /// <summary>How high it is with the one on its roof, in the room.</summary>
    public float Tall => Floor + (game.Size.Y + 0.14f * Unit + (game.Size.X + 0.12f * Unit) * 0.25f + High) * Scale;
    private Vector3 Clock => _desk + new Vector3(0, 0.040f, -0.050f) * Unit;
    private static readonly Quaternion Leans = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.45f);

    /// <summary>The seconds that are left, and the mascot in its light.</summary>
    private void Lively()
    {
        var u = Unit;
        Outside.Blocks.AddRange(_more);
        Outside.Rods.AddRange(_moreRods);
        var left = game.Left is { } l ? Math.Clamp((int)Math.Ceiling((double)l), 0, 99) : -1;
        Outside.Blocks.Add(CraneShape.Of(Clock + Vector3.Transform(new(0, 0, 0.0065f * u), Leans), Leans, new Vector3(0.040f, 0.0185f, 0.0004f) * u, 0.0004f, White, Digits, left));
        var time = Environment.TickCount64 % 1000000 * 0.001f;
        var high = High;
        var at = new Vector3(0, _roof + 0.043f * u + high / 2 + MathF.Abs(MathF.Sin(time * 2.1f + number)) * 0.012f * u, game.Size.Z * 0.225f);
        var turn = Quaternion.CreateFromYawPitchRoll(MathF.Sin(time * 0.7f + number) * 0.30f, 0, MathF.Sin(time * 2.1f + number) * 0.035f);
        Outside.Dolls[Mascot].Add(CraneShape.Of(at, turn, new(high, 0, 0), 0, White, 0) with { More = new(-1, 0, -1, 0) });
        var glow = Vector3.Lerp(CraneShape.Lin(Look.B), White, 0.25f) * 0.55f;
        var behind = at + new Vector3(0, 0, -game.Size.Z * 0.24f);
        Outside.Sparks.Add(new() { X = new(0, 0, 0, behind.X), Y = new(0, 0, 0, behind.Y), Z = new(0, 0, 0, behind.Z), Half = new(high * 1.25f, high * 1.25f, 0, 0), Colour = new(glow, 1) });
        // Two stars turn beside it.
        foreach (var gx in new[] { -1, 1 })
        {
            var star = new Vector3(gx * game.Size.X * 0.39f, _roof + 0.095f * u, game.Size.Z * 0.225f);
            Outside.Rods.Add(CraneShape.Rod(star - new Vector3(0, 0.09f * u, 0), star, 0.004f * u, White, CranePaint.Chrome));
            var q = Quaternion.CreateFromYawPitchRoll(time * 1.4f * gx, 0, MathF.PI / 4);
            foreach (var by in new[] { 0f, MathF.PI / 4 }) Outside.Blocks.Add(CraneShape.Of(star, Quaternion.CreateFromYawPitchRoll(time * 1.4f * gx, 0, by), new Vector3(0.026f, 0.026f, 0.004f) * u, 0.004f * u, White, CranePaint.Gold));
        }
    }

    private void Build()
    {
        var (w, h, d, u) = (game.Size.X / 2, game.Size.Y, game.Size.Z / 2, Unit);
        var post = 0.030f * u;
        var ground = -Floor / Scale;
        var front = d + post;
        // Posts with a lamp in each.
        foreach (var gx in new[] { -1, 1 })
        {
            foreach (var gz in new[] { -1, 1 }) Block(new(gx * (w + post), h / 2, gz * (d + post)), new(post, h / 2 + 0.01f, post), 0.008f * u, Body);
            _rods.Add(CraneShape.Rod(new(gx * (w + post), 0.03f, front + post), new(gx * (w + post), h - 0.02f, front + post), 0.0075f * u, White, gx < 0 ? LampA : LampB));
            _rods.Add(CraneShape.Rod(new(gx * (w - 0.004f), 0.02f, -d + 0.004f), new(gx * (w - 0.004f), h - 0.04f, -d + 0.004f), 0.006f * u, White, gx < 0 ? LampA : LampB));
        }
        // The wall behind the prizes, down to where they fall.
        Block(new(0, h / 2 - 0.30f * u, -d - 0.012f), new(w, h / 2 + 0.30f * u, 0.01f), 0, Paper);
        // The roof with its lamps.
        Block(new(0, h + 0.030f * u, 0), new(w + post * 2, 0.030f * u, d + post * 2), 0.010f * u, Body);
        foreach (var gx in new[] { -1, 1 }) Block(new(gx * w * 0.55f, h - 0.002f, 0), new(0.030f * u, 0.004f, d * 0.85f), 0.003f, Panel);
        _rods.Add(CraneShape.Rod(new(-w, h - 0.006f, front), new(w, h - 0.006f, front), 0.006f * u, White, LampA));
        // The sign above.
        var sh = (w + post * 2) * 0.25f;
        Block(new(0, h + 0.075f * u + sh, d * 0.45f), new(w + post * 2, sh + 0.018f * u, d * 0.55f + post), 0.022f * u, Body);
        Block(new(0, h + 0.075f * u + sh, front + post * 1.05f), new((w + post * 2) * 0.955f, (w + post * 2) * 0.955f * 0.25f, 0.006f * u), 0.004f * u, Sign, number);
        foreach (var gy in new[] { -1, 1 }) _rods.Add(CraneShape.Rod(new(-(w + post * 1.6f), h + 0.075f * u + sh * (1 + gy), front + post * 1.05f), new(w + post * 1.6f, h + 0.075f * u + sh * (1 + gy), front + post * 1.05f), 0.0065f * u, White, gy < 0 ? LampB : LampA));
        (_signAt, _roof) = (h + 0.075f * u + sh, h + 0.075f * u + sh * 2 + 0.018f * u);
        // Its lower half, with the flap the prizes come out of.
        var low = game is ClawGame ? -0.022f * u : -0.075f;
        var mid = (low + ground) / 2;
        var tall = (low - ground) / 2;
        Block(new(0, mid, front - 0.006f), new(w + post * 2, tall, post), 0.012f * u, Body);
        foreach (var gx in new[] { -1, 1 }) Block(new(gx * (w + post), mid, 0), new(post, tall, d + post * 2), 0.010f * u, Body);
        var door = new Vector3(-w + 0.135f * u, mid + tall * 0.05f, front + post);
        Block(door, new(0.105f * u, 0.095f * u, 0.010f * u), 0.010f * u, CranePaint.Black);
        Block(door + new Vector3(0, 0, 0.007f * u), new(0.082f * u, 0.070f * u, 0.006f * u), 0.004f * u, Flap);
        foreach (var gx in new[] { -1, 1 }) _rods.Add(CraneShape.Rod(new(gx * (w + post), ground + 0.05f, front + post * 0.9f), new(gx * (w + post), low - 0.10f * u, front + post * 0.9f), 0.006f * u, White, gx < 0 ? LampA : LampB));
        // The dark that things fall into.
        Block(new(0, (game is ClawGame ? -0.55f : -0.30f) * u, 0), new(w, 0.01f, d), 0, Pit);
        // The desk.
        _tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.24f);
        _desk = new(0, low - 0.052f * u, front + post + 0.052f * u);
        Block(_desk, new(w + post * 1.7f, 0.020f * u, 0.075f * u), 0.014f * u, Body, turn: _tilt);
        Block(_desk + new Vector3(0, -0.045f * u, -0.020f * u), new(w + post * 1.6f, 0.050f * u, 0.050f * u), 0.012f * u, Body);
        _rods.Add(CraneShape.Rod(_desk + new Vector3(-w - post * 1.5f, -0.012f * u, 0.074f * u), _desk + new Vector3(w + post * 1.5f, -0.012f * u, 0.074f * u), 0.005f * u, White, LampA));
        Trim(low, ground, front, sh);
        // Panes on the sides and in front.
        foreach (var gx in new[] { -1, 1 }) _panes.Add(CraneShape.Of(new(gx * (w + 0.001f), h / 2, 0), Quaternion.Identity, new(0.0005f, h / 2, d), 0, White, Glass));
        _panes.Add(CraneShape.Of(new(0, (h + low) / 2, d + 0.002f), Quaternion.Identity, new(w, (h - low) / 2, 0.0005f), 0, White, Glass));
    }

    // ---- What moves ----

    /// <summary>Everything as it is now. Between two steps of the machine, things are where they are going.</summary>
    /// <param name="ahead">How far into the next step it is, in seconds.</param>
    /// <param name="hidden">A prize that is shown somewhere else.</param>
    public void Gather(float ahead, Vector2 lean, bool pressed, float t, CraneThing? hidden = null)
    {
        if (_blocks.Count == 0) Build();
        Inside.Clear();
        Outside.Clear();
        Outside.Blocks.AddRange(_blocks);
        Outside.Rods.AddRange(_rods);
        Outside.Panes.AddRange(_panes);
        if (Rich) Lively();
        Desk(lean, pressed, t);
        Gantry(ahead);

        foreach (var s in game.Built)
        {
            var (at, turn) = Where(s, ahead);
            foreach (var p in s.Parts) if (p.Paint != 0) Add(p, at, turn);
        }
        Presses();
        foreach (var thing in game.Things) if (thing.In && thing != hidden && thing.Body.At.Y > -0.75f * Unit) Add(thing, ahead);
        if (game is TakoyakiGame) Inside.Plates.Add(CraneShape.Of(TakoyakiGame.Plate, Quaternion.Identity, new(1), 0, White, Plate));
        // From the back to the front, for what one looks through.
        Inside.Domes.Sort((a, b) => a.Z.W.CompareTo(b.Z.W));
    }

    private static (Vector3 At, Quaternion Turn) Where(Solid s, float ahead)
    {
        if (s.Asleep || s.Fixed && s.Speed == default && s.Spin == default) return (s.At, s.Turn);
        var spin = s.Spin * ahead;
        var a = spin.Length();
        return (s.At + s.Speed * ahead, a < 1e-6f ? s.Turn : Quaternion.Normalize(Quaternion.CreateFromAxisAngle(spin / a, a) * s.Turn));
    }

    private void Add(Part p, Vector3 at, Quaternion turn)
    {
        Vector3 Out(Vector3 v) => at + Vector3.Transform(v, turn); // Parts are kept around the middle of the weight.
        if (p.Kind == PartKind.Rod) { Inside.Rods.Add(CraneShape.Rod(Out(p.A), Out(p.B), p.Radius, White, p.Paint)); return; }
        if (p.Kind != PartKind.Block) return;
        // No edge is perfectly sharp.
        var (half, round) = (p.Half, p.Radius);
        if (round < 0.0012f) { round = Math.Min(0.0016f, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.8f); half -= new Vector3(round); }
        (p.Paint == CranePaint.Acrylic ? Inside.Panes : Inside.Blocks).Add(CraneShape.Of(Out(p.A), turn * p.Turn, half, round, White, p.Paint));
    }

    private void Add(CraneThing thing, float ahead)
    {
        var (at, turn) = Where(thing.Body, ahead);
        if (thing.Toy is not null) { Soft(thing, at - Vector3.Transform(thing.Body.Middle, turn), turn, ahead); return; }
        Show(Inside, thing, at - Vector3.Transform(thing.Body.Middle, turn), turn, 1);
        if (thing.Toy is null && thing.Form == CraneForm.Box) foreach (var p in thing.Body.Parts) if (p.Paint != 0) Add(p, at, turn);
    }

    // ---- Soft toys ----

    private readonly record struct Press(Vector3 At, Vector3 Out, float Wide, float Deep);
    private readonly Dictionary<CraneThing, List<Press>> _presses = [];
    private const int MostPresses = 12;

    /// <summary>Finds where toys are pressed in just now.</summary>
    private void Presses()
    {
        foreach (var l in _presses.Values) l.Clear();
        game.World.Pressed((a, b, pa, pb, at, n, deep) =>
        {
            // How wide it is flat follows from how round both are there.
            static float Round(Part p) => p.Kind == PartKind.Rod ? 1 / p.Radius : 0;
            var wide = MathF.Sqrt(2 * deep / Math.Max(Round(pa) + Round(pb), 1f)) * 1.15f + 0.002f;
            var both = pa.Soft > 0 && pb.Soft > 0;
            void On(Solid s, Part p, Vector3 way)
            {
                if (p.Soft <= 0 || s.Tag is not CraneThing { Toy: not null } t) return;
                if (!_presses.TryGetValue(t, out var list)) _presses[t] = list = [];
                list.Add(new(both ? at : at - way * deep * 0.5f, way, wide, both ? deep * 0.5f : deep));
            }
            On(a, pa, n);
            On(b, pb, -n);
        });
        foreach (var l in _presses.Values) if (l.Count > MostPresses) { l.Sort((x, y) => y.Deep.CompareTo(x.Deep)); l.RemoveRange(MostPresses, l.Count - MostPresses); }
    }

    private void Soft(CraneThing thing, Vector3 at, Quaternion turn, float ahead)
    {
        var (toy, back, high) = (thing.Toy!, Quaternion.Conjugate(turn), thing.High);
        var from = Inside.Bends.Count;
        for (var i = 1; i < thing.Limbs.Count; i++)
        {
            var s = thing.Limbs[i];
            var (a, q) = Where(s, ahead);
            a -= Vector3.Transform(s.Middle, q);
            Bone(Inside.Bends, Vector3.Transform(a - at, back) / high, back * q);
        }
        var many = 0;
        // Pressed in is it where it is now, so what moves on meanwhile takes the place along.
        var (was, wasTurn) = (thing.Body.Origin, Quaternion.Conjugate(thing.Body.Turn));
        if (_presses.TryGetValue(thing, out var presses))
            foreach (var p in presses)
            {
                Inside.Bends.Add(new(Vector3.Transform(p.At - was, wasTurn) / high, p.Wide / high));
                Inside.Bends.Add(new(Vector3.Transform(p.Out, wasTurn), p.Deep / high));
                many++;
            }
        Inside.Toys[Array.IndexOf(ToyModel.All, toy)].Add(CraneShape.Of(at, turn, new(high, thing.Limbs.Count - 1, many), 0, White, 0) with { More = new(-1, 0, from, 0) });
    }

    private static void Bone(List<Vector4> to, Vector3 at, Quaternion turn)
    {
        var m = Matrix4x4.CreateFromQuaternion(turn);
        to.Add(new(m.M11, m.M21, m.M31, at.X));
        to.Add(new(m.M12, m.M22, m.M32, at.Y));
        to.Add(new(m.M13, m.M23, m.M33, at.Z));
    }

    /// <summary>A toy that somebody holds: its head and ears nod a little after it.</summary>
    private static int Nods(CraneShapes to, ToyModel toy, float swing)
    {
        var from = to.Bends.Count;
        Span<(Vector3 At, Quaternion Turn)> all = stackalloc (Vector3, Quaternion)[toy.Bones];
        all[0] = (default, Quaternion.Identity);
        for (var i = 1; i < toy.Bones; i++)
        {
            var seam = toy.Seams[i - 1];
            var limp = 4 / seam.Hertz;
            var q = Quaternion.CreateFromYawPitchRoll(MathF.Sin(swing * 1.3f + i) * 0.03f * limp, (MathF.Sin(swing * 2.1f + i * 1.7f) * 0.06f + 0.05f) * limp, MathF.Sin(swing * 1.7f + i * 2.3f) * 0.07f * limp);
            var (at, turn) = all[seam.To];
            // Around its seam.
            all[i] = (at + Vector3.Transform(seam.At - Vector3.Transform(seam.At, q), turn), turn * q);
            Bone(to.Bends, all[i].At, all[i].Turn);
        }
        return from;
    }

    /// <summary>A prize or a ball, at any size.</summary>
    /// <param name="swing">A toy nods with this time, or lies still.</param>
    /// <param name="at">Where the space of its parts begins, not the middle of its weight.</param>
    public void Show(CraneShapes to, CraneThing thing, Vector3 at, Quaternion turn, float size, float shine = 0, float? swing = null)
    {
        if (thing.Toy is { } toy) { to.Toys[Array.IndexOf(ToyModel.All, toy)].Add(CraneShape.Of(at, turn, new(thing.High * size, toy.Bones - 1, 0), 0, White, 0) with { More = new(-1, shine, swing is { } t ? Nods(to, toy, t) : -1, 0) }); return; }
        var colour = CraneShape.Lin(thing.Colour);
        if (thing.Form == CraneForm.Capsule)
        {
            var r = thing.Half.X * size;
            if (thing.Prize is not { } prize) { to.Rods.Add(CraneShape.Of(at, turn, default, r, colour, game is TakoyakiGame ? Pong : Sweet)); return; }
            to.Cups.Add(CraneShape.Of(at, turn, default, r, colour, 4));
            to.Domes.Add(CraneShape.Of(at, turn, default, r, Vector3.Lerp(White, colour, 0.5f), Dome));
            // In it is the toy itself, or a small card with the picture.
            // A film in its case, as small as it has to be.
            if (CraneCase.Of(prize) is { } own) { var h = own.In(new Vector3(0.40f, 0.60f, 0.045f) * r); Put(to, prize, own, at + Vector3.Transform(new(0, r * 0.10f, 0), turn), turn, h, r * 0.02f); }
            else if (CoverOf(prize) is >= 0 and var card && prize.Form != CraneForm.Plush && ToyModel.All.All(t => t.Id != prize.Id)) to.Blocks.Add(CraneShape.Of(at + Vector3.Transform(new(0, r * 0.18f, 0), turn), turn, new Vector3(0.40f, 0.60f, 0.045f) * r, r * 0.02f, White, Cover, card));
            else { var i = Array.IndexOf(ToyModel.All, Small(prize)); to.Dolls[i].Add(CraneShape.Of(at + Vector3.Transform(new(0, r * 0.08f, 0), turn), turn, new(r * 1.42f, 0, 0), 0, White, 0) with { More = new(-1, 0, -1, 0) }); }
            return;
        }
        if (thing.Prize is null)
        {
            var h = thing.Half * size;
            var thin = h.Y * 0.95f;
            to.Blocks.Add(CraneShape.Of(at, turn, Vector3.Max(h - new Vector3(thin), new(0.0001f)), thin, colour, Sweet));
            return;
        }
        var round = 0.0018f * Math.Max(1, Unit) * size;
        if (thing.Case is { } box) Put(to, thing.Prize, box, at, turn, thing.Half * size, box.Print == CraneCase.Card ? 0.0006f * size : box.Format.Round * Math.Max(thing.Half.X, Math.Max(thing.Half.Y, thing.Half.Z)) * 2 * size / box.Format.High);
        else to.Blocks.Add(CraneShape.Of(at, turn, thing.Half * size - new Vector3(round), round, colour, Cover, CoverOf(thing.Prize)));
    }
    /// <summary>A case or a box with all that is printed on it.</summary>
    private void Put(CraneShapes to, CranePrize prize, CraneCase box, Vector3 at, Quaternion turn, Vector3 half, float round)
    {
        round = Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z)) * 0.6f);
        to.Blocks.Add(CraneShape.Of(at, turn, half - new Vector3(round), round, ToneOf(prize), Cased) with { More = new(CoverOf(prize), 0, box.Print, 0) });
    }
    private static ToyModel Small(CranePrize p) => ToyModel.All.FirstOrDefault(t => t.Id == p.Id) ?? ToyModel.All[(int)((uint)p.Id.Sum(c => c * 31) % (uint)ToyModel.All.Length)];

    private void Desk(Vector2 lean, bool pressed, float t)
    {
        var u = Unit;
        _lean += (lean - _lean) * (1 - MathF.Exp(-18 * t));
        _pressed += ((pressed ? 1 : 0) - _pressed) * (1 - MathF.Exp(-26 * t));
        var up = Vector3.Transform(Vector3.UnitY, _tilt);
        var stick = _desk + new Vector3(-0.16f * u, 0, 0) + up * 0.019f * u;
        var way = Vector3.Normalize(up + new Vector3(_lean.X * 0.42f, 0, -_lean.Y * 0.42f));
        Outside.Rods.Add(CraneShape.Rod(stick, stick + up * 0.003f * u, 0.028f * u, White, CranePaint.Black));
        Outside.Rods.Add(CraneShape.Rod(stick, stick + way * 0.062f * u, 0.006f * u, White, CranePaint.Chrome));
        Outside.Rods.Add(CraneShape.Rod(stick + way * 0.075f * u, stick + way * 0.075f * u, 0.0185f * u, White, CranePaint.Red));
        var button = _desk + new Vector3(0.16f * u, 0, 0) + up * 0.021f * u;
        Outside.Rods.Add(CraneShape.Rod(button - up * 0.012f * u, button - up * 0.010f * u, 0.034f * u, White, CranePaint.Black));
        var blink = game.Steers || game.Stage == CraneStage.Ready ? 1.1f + 0.7f * MathF.Sin(Environment.TickCount64 % 100000 * 0.005f) : 0.25f;
        var press = up * (0.006f - 0.009f * _pressed) * u;
        Outside.Blocks.Add(CraneShape.Of(button + press + up * 0.004f * u, _tilt, new Vector3(0.012f, 0.0005f, 0.012f) * u, 0.013f * u, CraneShape.Lin(0xFFC23C), Glowing, -1, blink));
    }

    /// <summary>The rails under the roof, and the cord or the pole of the arm.</summary>
    private void Gantry(float ahead)
    {
        var (w, h, d, u) = (game.Size.X / 2, game.Size.Y, game.Size.Z / 2, Unit);
        var at = game.Carriage + game.CarriageSpeed * ahead;
        var y = at.Y + 0.030f * u;
        var o = Outside;
        foreach (var gz in new[] { -1, 1 }) o.Rods.Add(CraneShape.Rod(new(-w, y + 0.012f * u, gz * (d - 0.025f * u)), new(w, y + 0.012f * u, gz * (d - 0.025f * u)), 0.007f * u, White, CranePaint.Steel));
        foreach (var gx in new[] { -1, 1 }) o.Rods.Add(CraneShape.Rod(new(at.X + gx * 0.026f * u, y, -d + 0.02f * u), new(at.X + gx * 0.026f * u, y, d - 0.02f * u), 0.006f * u, White, CranePaint.Chrome));
        o.Blocks.Add(CraneShape.Of(new(at.X, y, at.Z), Quaternion.Identity, new Vector3(0.036f, 0.010f, 0.030f) * u, 0.007f * u, White, Body));
        o.Blocks.Add(CraneShape.Of(new(at.X, y, at.Z + 0.037f * u), Quaternion.Identity, new Vector3(0.012f, 0.003f, 0.001f) * u, 0.002f * u, White, CranePaint.Lamp));
        var top = game.TheArm.Pieces[0];
        var (ta, tq) = Where(top, ahead);
        // Where it is tied on: in the middle of the arm, or on the handle of a bucket.
        var end = ta + Vector3.Transform(Vector3.Transform(game.TheArm.Top - top.At, Quaternion.Conjugate(top.Turn)), tq);
        var up = Vector3.Transform(Vector3.UnitY, tq);
        var k = game is TakoyakiGame ? 0.9f : u;
        // It comes out of the trolley through a bush, so there is never a gap between them.
        var from = new Vector3(at.X, y - 0.006f * u, at.Z);
        if (game is UfoGame)
        {
            // A pole that comes out of a wider one. The head hangs in a joint under it, so it may lean while the pole stands.
            o.Rods.Add(CraneShape.Rod(from, from - new Vector3(0, 0.016f * u, 0), 0.0185f * u, White, CranePaint.Black));
            o.Rods.Add(CraneShape.Rod(from, Vector3.Lerp(from, end, 0.5f), 0.0125f * u, White, CranePaint.Steel));
            Inside.Rods.Add(CraneShape.Rod(Vector3.Lerp(from, end, 0.4f), end, 0.0085f * u, White, CranePaint.Chrome));
            Inside.Rods.Add(CraneShape.Rod(end + up * 0.010f * u, end, 0.0125f * u, White, CranePaint.Black));
            return;
        }
        o.Rods.Add(CraneShape.Rod(from, from - new Vector3(0, 0.014f * u, 0), 0.0125f * u, White, CranePaint.Steel));
        o.Rods.Add(CraneShape.Rod(from - new Vector3(0, 0.014f * u, 0), from - new Vector3(0, 0.020f * u, 0), 0.0085f * u, White, CranePaint.Black));
        // A sleeve on the arm that gets thinner towards the cord, as on every plug.
        for (var i = 0; i < 4; i++) Inside.Rods.Add(CraneShape.Rod(end - up * 0.004f * k, end + up * (0.004f + 0.006f * i) * k, (0.0098f - 0.0014f * i) * k, White, CranePaint.Black));
        // The cord leaves both of them straight, and hangs through when the claw lies on something.
        var start = from - new Vector3(0, 0.012f * u, 0);
        var far = Vector3.Distance(start, end);
        var slack = Math.Max(0, Length(game) - Vector3.Distance(at, end));
        var bend = Math.Min(0.35f * far, 0.055f * u + slack);
        var (b1, b2) = (start - Vector3.UnitY * bend, end + up * bend);
        var side = MathF.Sqrt(slack * Math.Max(far, 0.01f)) * 0.55f;
        var last = start;
        const int parts = 18;
        for (var i = 1; i <= parts; i++)
        {
            var t = i / (float)parts;
            var r = 1 - t;
            var wave = MathF.Sin(t * MathF.PI);
            var p = start * (r * r * r) + b1 * (3 * r * r * t) + b2 * (3 * r * t * t) + end * (t * t * t) + new Vector3(wave * wave * side, 0, 0);
            Inside.Rods.Add(CraneShape.Rod(last, p, 0.0046f * k, White, CranePaint.Rubber));
            last = p;
        }
    }
    private static float Length(CraneGame g) => g.World.Links.OfType<Cord>().FirstOrDefault()?.Long ?? 0;

    /// <summary>What the painter has to know about it.</summary>
    /// <param name="eye">In the room.</param>
    /// <param name="aim">How much of the ring under the claw is seen.</param>
    /// <param name="light">1 for the one that is played, less for those beside it.</param>
    public CraneFrameValues Frame(in Matrix4x4 viewProj, Vector3 eye, Vector3 rayX, Vector3 rayY, Vector3 rayZ, float time, float aim, float light, float flash, int layers)
    {
        var place = new Vector3(x, Floor, 0);
        var size = game.Size;
        const float beside = 0.10f;
        var top = size.Y + 0.05f;
        var f = new CraneFrameValues
        {
            ViewProj = Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateTranslation(place) * viewProj,
            Eye = new((eye - place) / Scale, time), Inside = new(size, (int)game.Kind),
            GlowA = new(CraneShape.Lin(Look.A), light), GlowB = new(CraneShape.Lin(Look.B), Look.Paper), Body = new(CraneShape.Lin(Look.Body), 0),
            Aim = new(game.Carriage.X, game.Carriage.Z, game switch { UfoGame => 0.110f, TakoyakiGame => 0.055f, DropGame => 0.018f, _ => 0.085f * (game.Size.X / 0.82f) }, aim),
            Shade = new(1 / (size.X + beside), 1 / (size.Z + beside), top, 1 / (top + 0.65f * Unit)),
            Fur = new(layers, flash, 0, 0), Place = new(place, Scale), RayX = new(rayX, 0), RayY = new(rayY, 0), RayZ = new(rayZ, 0),
            Claw = new(game.TheArm.Tip, game switch { UfoGame => 0.088f, TakoyakiGame => 0.047f, DropGame => 0.052f, _ => 0.092f * (game.Size.X / 0.82f) }),
        };
        if (game is TakoyakiGame t)
            unsafe { for (var i = 0; i < t.Hollows.Length; i++) f.Marks[i / 16] |= (uint)t.Hollows[i] << i % 16 * 2; }
        return f;
    }
}
