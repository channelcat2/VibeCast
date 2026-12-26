using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Three discs fall through a wall of pegs, and into one of the slots below.</summary>
internal sealed class DropScene : GameScene
{
    public const int Slots = 9, Discs = 3;
    private const float Gap = 0.52f, Half = Slots * Gap / 2, Top = 1.78f, Floor = -0.72f, DiscR = 0.125f, PegR = 0.036f;
    private readonly Prize[] _slots;
    private readonly List<(Vector2 At, float Lit)> _pegs = [];
    private struct Disc { public Vector2 At, Speed; public float Turn, Spin, Since, Rests; public int In; }
    private readonly List<Disc> _discs = [];
    private readonly float[] _lit = new float[Slots];
    private readonly bool[] _taken = new bool[Slots];
    private int _left = Discs;
    private float _x, _to, _speedX, _rest;
    private bool _byMouse;
    private int _notes;

    public DropScene(IReadOnlyList<Prize> prizes)
    {
        // The middle is where most of them land, so the best ones are further out, but not where the wall helps.
        int[] places = [4, 3, 5, 0, 8, 2, 6, 7, 1];
        _slots = new Prize[Slots];
        var sorted = prizes.OrderBy(p => p.Rarity).ToList();
        for (var i = 0; i < Slots; i++) _slots[places[i]] = sorted[i % sorted.Count];
        for (var row = 0; row < 8; row++)
        {
            var n = row % 2 == 0 ? Slots : Slots - 1;
            for (var i = 0; i < n; i++) _pegs.Add((new((i - (n - 1) / 2f) * Gap, 1.42f - row * 0.265f), 0));
        }
        (Frame.Low, Frame.High) = (new(0.008f, 0.014f, 0.034f), new(0.020f, 0.060f, 0.120f));
    }
    public override bool Sticks => !Over;
    public override (int Left, int Of)? Tries => (_left, Discs);
    public override IEnumerable<(Nav Key, string Does)> Hints => Over || _left == 0 ? [] : [(Nav.Right, "Move"), (Nav.Select, _left == 1 ? "Drop the last disc" : $"Drop, {_left} left")];
    protected override Vector3 Row => new(-2.25f, 0.55f, 1.6f);
    public override void Point(Vector2 at) { base.Point(at); _byMouse = true; }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.Left or Nav.Right) { _byMouse = false; _to = Math.Clamp(_to + (key == Nav.Left ? -1 : 1) * Gap / 2, -Half + 0.2f, Half - 0.2f); return true; }
        if (key != Nav.Select) return Over && key is not (Nav.Back or Nav.Menu);
        if (_left == 0 || Over || _rest > 0) return true;
        _left--;
        _rest = 0.5f;
        _discs.Add(new() { At = new(_x, Top), Speed = new(_speedX * 0.25f + (Chance.NextSingle() - 0.5f) * 0.12f, -0.2f), In = -1, Spin = (Chance.NextSingle() - 0.5f) * 4 });
        Sound("fair-slide", _x / Half);
        Turn();
        return true;
    }

    protected override void Play(float dt)
    {
        var f = Frame;
        _rest -= dt;
        var low = _discs.Count > 0 && _discs.Any(d => d.In < 0) ? _discs.Where(d => d.In < 0).Min(d => d.At.Y) : 0.4f;
        Look(new(Mouse.X * 0.14f, 0.45f, 6.2f), new(0, 0.18f + 0.10f * low, 0), dt, 0.9f);
        f.Box(new(0, -1.75f, 4), new(30, 0.1f, 14), FairFrame.Rgb(0x182440), FairStuff.Floor, casts: false);
        f.Box(new(0, 0.18f, -0.14f), new(Half + 0.12f, 1.78f, 0.08f), FairFrame.Rgb(0x1B3A8C), FairStuff.Paint, 0.05f);
        foreach (var s in new[] { -1, 1 }) f.Box(new(s * (Half + 0.09f), 0.18f, 0.06f), new(0.07f, 1.78f, 0.16f), Gold, FairStuff.Metal, 0.05f);
        f.Box(new(0, -1.56f, 0.06f), new(Half + 0.16f, 0.06f, 0.24f), Gold, FairStuff.Metal, 0.04f);

        if (Math.Abs(Stick.X) > 0.15f) { _byMouse = false; _to = Math.Clamp(_to + Stick.X * dt * 2.6f, -Half + 0.2f, Half - 0.2f); }
        else if (_byMouse) { var (from, way) = f.Line(Mouse, Aspect); _to = Math.Clamp((from + way * (-from.Z / way.Z)).X, -Half + 0.2f, Half - 0.2f); }
        var v = new Vector3(_speedX, 0, 0);
        _x = Glide(new(_x, 0, 0), new(_to, 0, 0), ref v, 0.12f, dt).X;
        _speedX = v.X;

        for (var left = Math.Min(dt, 0.1f); left > 0; left -= 0.0015f) Fall(Math.Min(left, 0.0015f));

        for (var i = 0; i < _pegs.Count; i++)
        {
            var (at, lit) = _pegs[i];
            _pegs[i] = (at, lit * MathF.Exp(-dt * 5));
            var tint = Vector3.Lerp(new(0.9f, 0.9f, 1), new(1, 0.75f, 0.25f), lit);
            f.Add(FairShape.Tube, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(at.X, at.Y, 0.04f), new(PegR, 0.12f, PegR), tint, lit > 0.05f ? FairStuff.Lamp : FairStuff.Metal, glow: lit * 5);
            if (lit > 0.03f) f.Spark(new(at, 0.2f), new(0.22f), tint, lit * 0.8f);
        }
        for (var i = 0; i <= Slots; i++) f.Box(new(-Half + i * Gap, -1.05f, 0.05f), new(0.018f, 0.47f, 0.15f), Gold, FairStuff.Metal, 0.015f);
        for (var i = 0; i < Slots; i++)
        {
            _lit[i] *= MathF.Exp(-dt * 1.6f);
            var x = -Half + (i + 0.5f) * Gap;
            var c = FairFrame.Rare[(int)_slots[i].Rarity];
            f.Spark(new(x, -1.35f, 0.12f), new(0.34f, 0.22f), c, 0.16f + _lit[i]);
            if (!_taken[i]) f.Card(_slots[i], Pose3.Of(new(x, -1.13f, -0.01f), 0, 0, 0, 0.46f));
        }
        if (_left > 0 && !Over)
        {
            Disk(new(_x, Top + 0.02f * MathF.Sin(Time * 4)), Time * 0.6f);
            f.Spark(new(_x, Top - 0.75f, 0.12f), new(0.012f, 0.65f), new(1, 0.8f, 0.4f), 0.35f, 0);
        }
        foreach (var d in _discs) if (d.In < 0 || d.Since < 0.5f) Disk(d.At, d.Turn, d.In < 0 ? 1 : 1 - Ease(d.Since, 0.15f, 0.5f));
        (f.LampA, f.TintA) = (new(-2.4f, 2.0f, 2.4f, 2.2f), new(0.35f, 0.7f, 1, 2.4f));
        (f.LampB, f.TintB) = (new(2.4f, 2.0f, 2.4f, 2.2f), new(1, 0.45f, 0.75f, 2.4f));
    }

    private void Disk(Vector2 at, float turn, float size = 1)
    {
        if (size < 0.02f) return;
        var m = Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateRotationZ(turn) * Matrix4x4.CreateTranslation(at.X, at.Y, 0.06f);
        Frame.Add(FairShape.Tube, m, new(DiscR * size, 0.045f, DiscR * size), FairFrame.Rgb(0xFF3B5C), FairStuff.Paint);
        Frame.Add(FairShape.Tube, m, new(DiscR * 0.62f * size, 0.052f, DiscR * 0.62f * size), Gold, FairStuff.Metal, extra: new(0.2f, 0, 0, 0));
        Frame.Add(FairShape.Box, Matrix4x4.CreateRotationZ(turn) * Matrix4x4.CreateTranslation(at.X, at.Y, 0.112f), new(0.014f * size, 0.055f * size, 0.006f), Red, FairStuff.Paint, 0.004f);
    }

    private void Fall(float h)
    {
        for (var i = 0; i < _discs.Count; i++)
        {
            var d = _discs[i];
            if (d.In >= 0) { d.Since += h; _discs[i] = d; continue; }
            d.Speed.Y -= 6.2f * h;
            d.Speed *= 1 - 0.10f * h;
            d.At += d.Speed * h;
            d.Turn += d.Spin * h;
            for (var k = 0; k < _pegs.Count; k++)
            {
                var away = d.At - _pegs[k].At;
                var far = away.Length();
                if (far >= DiscR + PegR || far < 1e-5f) continue;
                Bounce(ref d, away / far, DiscR + PegR - far, 0.52f, out var hard);
                if (hard < 0.25f) continue;
                _pegs[k] = (_pegs[k].At, 1);
                // Each peg plays the next note, up a scale of five.
                int[] scale = [0, 2, 4, 7, 9];
                var n = _notes++ % 15;
                Sound("fair-peg", d.At.X / Half, Math.Min(1, 0.35f + hard * 0.4f), MathF.Pow(2, (scale[n % 5] + n / 5 * 12 - 12) / 12f));
                Controllers.Shake(Math.Min(0.3f, hard * 0.12f), 25);
                Glitter(new(_pegs[k].At, 0.15f), 3, 1, new(1, 0.8f, 0.4f), 0.022f, 0.02f, 0.4f);
            }
            for (var k = i + 1; k < _discs.Count; k++)
            {
                var o = _discs[k];
                var away = d.At - o.At;
                var far = away.Length();
                if (o.In >= 0 || far >= DiscR * 2 || far < 1e-5f) continue;
                var n = away / far;
                var by = Vector2.Dot(d.Speed - o.Speed, n);
                var push = n * (DiscR * 2 - far) / 2;
                (d.At, o.At) = (d.At + push, o.At - push);
                if (by < 0) { d.Speed -= n * by * 0.85f; o.Speed += n * by * 0.85f; Sound("fair-clink", d.At.X / Half, 0.6f); }
                _discs[k] = o;
            }
            foreach (var s in new[] { -1, 1 }) if (d.At.X * s > Half - DiscR) { Bounce(ref d, new(-s, 0), d.At.X * s - Half + DiscR, 0.5f, out var hard); if (hard > 0.3f) Sound("fair-thud", s, 0.4f, 1.6f); }
            // The walls between the slots end in a round edge.
            for (var k = 1; k < Slots; k++)
            {
                var x = -Half + k * Gap;
                var near = new Vector2(x, Math.Min(d.At.Y, Floor + 0.14f));
                var away = d.At - near;
                var far = away.Length();
                if (far < DiscR + 0.018f && far > 1e-5f) { Bounce(ref d, away / far, DiscR + 0.018f - far, 0.35f, out var hard); if (hard > 0.4f) Sound("fair-clink", d.At.X / Half, 0.5f, 0.8f); }
            }
            if (d.At.Y < Floor - 0.12f)
            {
                var slot = Math.Clamp((int)MathF.Floor((d.At.X + Half) / Gap), 0, Slots - 1);
                (d.In, d.Since) = (slot, 0);
                _lit[slot] = 2.2f;
                var at = new Vector3(-Half + (slot + 0.5f) * Gap, -1.1f, 0.1f);
                Sound("fair-land", at.X / Half);
                Shake(0.3f, 110);
                if (!_taken[slot]) { _taken[slot] = true; Win(_slots[slot], Pose3.Of(at, 0, 0, 0, 0.46f)); }
                else { Say("That one is already yours"); Confetti(at, 30, 3); }
                if (_left == 0 && !_discs.Where((o, k) => k != i && o.In < 0).Any()) { Finish(); Turn(); }
            }
            // One that lies on a peg and leans on the wall or on another disc gets a knock.
            d.Rests = d.Speed.LengthSquared() < 0.03f ? d.Rests + h : Math.Max(0, d.Rests - h * 0.5f);
            if (d.Rests > 0.35f) { d.Rests = 0; d.Speed = new(-Math.Sign(d.At.X) * (0.5f + 0.9f * Chance.NextSingle()), 1.0f + 0.8f * Chance.NextSingle()); Sound("fair-thud", d.At.X / Half, 0.5f, 1.4f); }
            _discs[i] = d;
        }
    }

    private static void Bounce(ref Disc d, Vector2 n, float deep, float back, out float hard)
    {
        d.At += n * deep;
        var by = Vector2.Dot(d.Speed, n);
        hard = Math.Max(0, -by);
        if (by >= 0) return;
        // What slides along it turns the disc.
        var along = new Vector2(-n.Y, n.X);
        var slip = Vector2.Dot(d.Speed, along) - d.Spin * DiscR;
        var rub = Math.Clamp(-slip / 3, 0.18f * by * (1 + back), -0.18f * by * (1 + back));
        d.Speed += n * -by * (1 + back) + along * rub;
        d.Spin -= rub * 2 / DiscR;
    }
}
