using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A large wheel with pegs, which a tongue of leather brakes. The rarer a prize, the narrower its piece.</summary>
/// <param name="even">All pieces are as wide as each other, when the wheel only decides between what several people won.</param>
internal sealed class WheelScene : GameScene
{
    public const int Pieces = 12;
    private const float R = 1.72f;
    private static readonly Vector3 Hub = new(0, 0.18f, 0);
    private readonly (Prize Prize, float Middle, float Half)[] _all;
    private float _angle, _speed, _tongue, _tongueSpeed, _calm, _lit;
    private bool _spun, _done;
    private int _won = -1;
    private float _pull, _pulledAt;

    public WheelScene(IReadOnlyList<Prize> prizes, bool even = false)
    {
        // A few are there more than once, so that the wheel is full.
        var all = new List<Prize>();
        while (prizes.Count > 0 && all.Count < (even ? Math.Max(6, prizes.Count) : Math.Min(6, Pieces)) || all.Count > 0 && all.Count % prizes.Count != 0) all.Add(prizes[all.Count % prizes.Count]);
        // Large and small ones take turns.
        var order = even ? all : [.. all.OrderBy(p => p.Rarity).Select((p, i) => (p, i)).OrderBy(x => x.i % 2 == 0 ? x.i : all.Count - x.i + 0.5f).Select(x => x.p)];
        float[] wide = even ? [1, 1, 1, 1, 1] : [1.2f, 1.05f, 0.88f, 0.70f, 0.52f];
        var sum = order.Sum(p => wide[(int)p.Rarity]);
        var at = 0f;
        _all = [.. order.Select(p => { var h = wide[(int)p.Rarity] / sum * MathF.PI; at += h * 2; return (p, at - h, h); })];
        _angle = Chance.NextSingle() * MathF.Tau;
        (Frame.Low, Frame.High) = (new(0.012f, 0.012f, 0.034f), new(0.045f, 0.040f, 0.130f));
    }
    public override (int Left, int Of)? Tries => (_spun ? 0 : 1, 1);
    public override IEnumerable<(Nav Key, string Does)> Hints => _spun ? [] : [(Nav.Select, "Spin when the lamps are full")];

    private float Power => 0.5f + 0.5f * MathF.Sin(Time * 2.6f - 1.2f);

    public override bool OnNav(Nav key)
    {
        if (key != Nav.Select) return _spun && key is not (Nav.Back or Nav.Menu);
        if (!_spun) Spin(6.5f + 7.5f * Power + Chance.NextSingle() * 1.5f);
        return true;
    }
    private void Spin(float speed)
    {
        (_spun, _speed) = (true, speed);
        Sound("fair-throw", 0, 1.2f, 0.7f);
        Shake(0.2f + 0.25f * Power);
        Turn();
    }
    public override void Pull(Vector2 from, Vector2 to)
    {
        if (_spun) return;
        var d = (to.X - _pull) * (to.Y > 0 ? 1 : -1) * 1.6f;
        if (_pulledAt > 0 && Time > _pulledAt) { _speed = d / Math.Max(0.008f, Time - _pulledAt) * 0.6f; _angle += d; }
        (_pull, _pulledAt) = (to.X, Time);
    }
    public override void LetGo()
    {
        _pulledAt = 0;
        if (!_spun && Math.Abs(_speed) > 2.5f) Spin(Math.Sign(_speed) * Math.Clamp(Math.Abs(_speed), 7, 15)); else if (!_spun) _speed = 0;
    }

    /// <summary>The piece under the tongue.</summary>
    private int Under()
    {
        var a = ((-_angle) % MathF.Tau + MathF.Tau) % MathF.Tau;
        for (var i = 0; i < _all.Length; i++) if (a < _all[i].Middle + _all[i].Half) return i;
        return _all.Length - 1;
    }

    protected override void Play(float dt)
    {
        var f = Frame;
        Look(new(Mouse.X * 0.15f, 0.25f + Mouse.Y * 0.08f, _done ? 5.4f : 6.1f - 0.4f * Math.Min(1, Math.Abs(_speed) / 8)), new(0, 0.18f, 0), dt, 0.8f);
        f.Box(new(0, -1.75f, 4), new(30, 0.1f, 14), FairFrame.Rgb(0x231C3A), FairStuff.Floor, casts: false);

        if (_spun && !_done)
            for (var left = dt; left > 0; left -= 0.002f)
            {
                var h = Math.Min(left, 0.002f);
                var before = Under();
                _speed -= Math.Sign(_speed) * Math.Min(Math.Abs(_speed), (0.45f + 0.32f * Math.Abs(_speed)) * h);
                _angle += _speed * h;
                if (Under() != before)
                {
                    // Each peg bends the tongue, which costs a little. Without that much left, the wheel is thrown back.
                    const float cost = 0.045f;
                    var e = _speed * _speed;
                    if (e < cost) { _angle -= _speed * h * 2; _speed *= -0.45f; }
                    else _speed = Math.Sign(_speed) * MathF.Sqrt(e - cost);
                    _tongueSpeed += Math.Sign(_speed) * (5 + Math.Min(14, Math.Abs(_speed) * 2.2f));
                    var slow = 1 - Math.Min(1, Math.Abs(_speed) / 6);
                    Sound("fair-tick", 0, 0.7f + 0.6f * slow, 0.85f + 0.5f * (1 - slow));
                    Controllers.Shake(0.10f + 0.25f * slow, 30);
                }
                _calm = Math.Abs(_speed) < 0.02f ? _calm + h : 0;
            }
        for (var left = dt; left > 0; left -= 0.002f)
        {
            var h = Math.Min(left, 0.002f);
            _tongueSpeed += (-_tongue * 1400 - _tongueSpeed * 26) * h;
            _tongue = Math.Clamp(_tongue + _tongueSpeed * h, -0.7f, 0.7f);
        }
        if (_spun && !_done && _calm > 0.35f)
        {
            _done = true;
            _won = Under();
            var p = _all[_won].Prize;
            Sound("fair-win");
            Shake(0.4f);
            Win(p, Pose3.Of(Hub + new Vector3(0, R * 0.66f, 0.2f), 0, 0, 0, 0.35f));
            Finish(0.4f);
        }
        _lit += ((_done ? 1 : 0) - _lit) * (1 - MathF.Exp(-dt * 5));

        var under = Under();
        for (var i = 0; i < _all.Length; i++)
        {
            var (p, middle, half) = _all[i];
            var a = middle + _angle;
            var on = i == under ? (_done ? 0.6f + 0.4f * MathF.Sin(Time * 10) : 0.22f) : 0;
            f.Add(FairShape.Slice, Matrix4x4.CreateRotationZ(-a) * Matrix4x4.CreateTranslation(Hub + new Vector3(0, 0, i == _won ? 0.05f * _lit : 0)), new(half, R, 0.05f), p.Colour, FairStuff.Slice, picture: p.Middle ?? p.Picture, rare: p.Rarity, extra: new(on, 0, 0, 0));
            var (s, c) = MathF.SinCos(a + half);
            f.Add(FairShape.Tube, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(Hub + new Vector3(s * R * 0.965f, c * R * 0.965f, 0.09f)), new(0.026f, 0.055f, 0.026f), Gold, FairStuff.Metal);
        }
        f.Add(FairShape.Tube, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(Hub), new(0.30f, 0.13f, 0.30f), Gold, FairStuff.Metal, extra: new(0.2f, 0, 0, 0));
        f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(Hub + new Vector3(0, 0, 0.12f)), new(0.17f, 0.17f, 0.08f), Red, FairStuff.Paint);
        // The rim with its lamps: how many are lit is how strong the push will be, and while it turns they run along.
        f.Add(FairShape.Ring, Matrix4x4.CreateTranslation(Hub), new(R + 0.12f, R + 0.12f, 1.1f), Red, FairStuff.Paint);
        const int lamps = 36;
        for (var i = 0; i < lamps; i++)
        {
            var a = i * MathF.Tau / lamps;
            var (s, c) = MathF.SinCos(a);
            var part = Math.Abs(a > MathF.PI ? MathF.Tau - a : a) / MathF.PI;
            var on = _done ? (MathF.Sin(Time * 14 + i * MathF.PI) > 0 ? 1 : 0.1f) : _spun ? MathF.Pow(0.5f + 0.5f * MathF.Cos(a * 3 - _angle * 3), 6) : 1 - part < Power ? 1 : 0.06f;
            Vector3 at = Hub + new Vector3(s * (R + 0.13f), c * (R + 0.13f), 0.16f), tint = _spun ? new(1, 0.68f, 0.28f) : Vector3.Lerp(new(0.3f, 1, 0.4f), new(1, 0.25f, 0.15f), 1 - part);
            f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(at), new(0.040f), tint, FairStuff.Lamp, glow: 0.2f + 4 * on, casts: false);
            f.Spark(at, new(0.20f), tint, 0.30f * on);
        }
        f.Box(new(0, -0.85f, -0.35f), new(0.16f, 1.0f, 0.12f), Pine, FairStuff.Wood);
        f.Box(new(0, -1.62f, -0.2f), new(0.9f, 0.08f, 0.5f), Pine, FairStuff.Wood);
        var tip = Matrix4x4.CreateTranslation(0, -0.17f, 0) * Matrix4x4.CreateRotationZ(-_tongue) * Matrix4x4.CreateTranslation(Hub + new Vector3(0, R + 0.24f, 0.18f));
        f.Add(FairShape.Box, tip, new(0.045f, 0.19f, 0.02f), Cream, FairStuff.Paint, 0.02f);
        f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(Hub + new Vector3(0, R + 0.25f, 0.20f)), new(0.075f), Gold, FairStuff.Metal);
        (f.LampA, f.TintA) = (new(-2.6f, 2.2f, 3, 2.6f), new(1, 0.45f, 0.5f, 2.2f));
        (f.LampB, f.TintB) = (new(2.6f, 2.2f, 3, 2.6f), new(0.4f, 0.55f, 1, 2.2f));
        if (_done) f.Spark(Hub + new Vector3(0, R * 0.7f, 0.4f), new(1.4f), FairFrame.Rare[(int)_all[_won].Prize.Rarity], 0.5f * _lit);
    }
}
