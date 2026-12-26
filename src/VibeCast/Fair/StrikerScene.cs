using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The high striker: a hammer, a tower with a bell on top, and a mark that has to be in the middle at the right moment.</summary>
internal sealed class StrikerScene : GameScene
{
    public const int Levels = 6, Swings = 3;
    private const float Low = -1.05f, High = 1.55f;
    private readonly Prize?[] _levels;
    private int _left = Swings;
    private float _swing = -1, _power, _y, _speed, _best, _phase, _ring, _glow;
    private bool _flies, _passed;
    private int _step;

    public StrikerScene(IReadOnlyList<Prize> prizes) { _levels = [.. prizes.OrderBy(p => p.Rarity).Take(Levels)]; (Frame.Low, Frame.High) = (new(0.022f, 0.010f, 0.016f), new(0.110f, 0.038f, 0.050f)); }
    public override (int Left, int Of)? Tries => (_left, Swings);
    public override IEnumerable<(Nav Key, string Does)> Hints => Over || _left == 0 ? [] : [(Nav.Select, _left == 1 ? "Hit in the green, last swing" : $"Hit in the green, {_left} left")];

    /// <summary>Where the mark is, from -1 to 1. It gets quicker with each swing.</summary>
    private float Mark => MathF.Sin(_phase);
    private static float Height(int level) => Low + 0.30f + (High - Low - 0.30f) * (level / (Levels - 1f));

    public override bool OnNav(Nav key)
    {
        if (key != Nav.Select) return Over && key is not (Nav.Back or Nav.Menu);
        if (_left == 0 || Over || _swing >= 0 || _flies) return true;
        _left--;
        var off = Math.Abs(Mark);
        _power = off < 0.07f ? 1 : MathF.Pow(Math.Max(0, 1 - (off - 0.07f) / 0.93f), 1.35f) * 0.97f;
        _swing = 0;
        Sound("fair-throw", -0.2f, 1.2f, 0.75f);
        Turn();
        return true;
    }

    protected override void Play(float dt)
    {
        var f = Frame;
        Look(new(Mouse.X * 0.12f - 0.15f, 0.30f + (_flies ? 0.10f * _y : 0), 5.8f), new(0.05f, 0.18f + (_flies ? 0.10f * _y : 0), 0), dt, 0.6f);
        Stall(3.0f, -1.55f, 2.35f, -1.0f, FairFrame.Rgb(0x23529E));
        const float x = 0.55f;
        f.Box(new(x, 0.32f, -0.05f), new(0.30f, 1.55f, 0.08f), Red, FairStuff.Paint, 0.04f);
        f.Box(new(x, 0.25f, 0.05f), new(0.055f, 1.42f, 0.02f), FairFrame.Rgb(0x1A1418), FairStuff.Metal, 0.01f, extra: new(0.4f, 0, 0, 0));
        f.Box(new(x, -1.36f, 0.15f), new(0.62f, 0.16f, 0.50f), Pine, FairStuff.Wood, 0.04f);

        if (_swing < 0 && !_flies && _left > 0) _phase += dt * (2.5f + 0.75f * (Swings - _left));
        if (_swing >= 0)
        {
            var before = _swing;
            _swing += dt;
            if (before < 0.20f && _swing >= 0.20f)
            {
                (_flies, _passed, _y, _step, _best) = (true, false, 0, 0, 0);
                // As much as it needs to get that high.
                var to = _power >= 1 ? 1.12f : 0.06f + 0.90f * _power;
                _speed = MathF.Sqrt(2 * 5.2f * to * (High - Low));
                Sound("fair-hammer", -0.1f, 0.7f + 0.5f * _power);
                Sound("fair-rise", 0.2f, 0.5f + 0.7f * _power, 0.8f + 0.5f * _power);
                Shake(0.35f + 0.55f * _power, 160);
                Glitter(new(x - 0.4f, -1.15f, 0.4f), 30 + (int)(60 * _power), 3.2f, new(1, 0.8f, 0.4f), 0.04f, 0.1f, 0.6f, way: new(0, 0.8f, 0.3f));
            }
            if (_swing > 1.1f && !_flies) _swing = -1;
        }
        if (_flies)
        {
            for (var left = dt; left > 0; left -= 0.002f)
            {
                var h = Math.Min(left, 0.002f);
                _speed -= 5.2f * h;
                _y += _speed * h;
                if (_y > High - Low && _speed > 0)
                {
                    _y = High - Low;
                    _speed *= -0.25f;
                    _ring = 1;
                    Sound("fair-bell", 0.15f);
                    Shake(0.9f, 420);
                    Flash(0.20f);
                    Confetti(new(x, High + 0.25f, 0.3f), 160, 5);
                }
                _best = Math.Max(_best, _y);
                while (_step < Levels && _y >= Height(_step) - Low - 0.02f) { Sound("fair-peg", 0.15f, 0.9f, 0.7f + 0.2f * _step); _step++; }
                if (_speed < 0 && !_passed)
                {
                    _passed = true;
                    // What is at this height, or else the next one below, or above.
                    var at = Math.Max(0, _step - 1);
                    var level = Enumerable.Range(0, Levels).Where(i => i < _levels.Length && _levels[i] is not null).OrderBy(i => i <= at ? at - i : 100 + i).FirstOrDefault(-1);
                    if (level >= 0) { var p = _levels[level]!; _levels[level] = null; Win(p, Pose3.Of(Place(level), 0, 0, 0, 0.42f)); }
                    if (_left == 0) { Finish(); Turn(); }
                }
                if (_y < 0) { _y = 0; if (_speed < -0.8f) { Sound("fair-thud", 0.15f, 0.5f); _speed *= -0.25f; } else (_flies, _speed) = (false, 0); }
            }
        }
        _glow += ((_flies ? 1 : 0) - _glow) * (1 - MathF.Exp(-dt * 8));
        Vector3 puck = new(x, Low + _y, 0.12f);
        f.Box(puck, new(0.13f, 0.055f, 0.06f), Gold, FairStuff.Metal, 0.03f);
        if (_glow > 0.02f) f.Spark(puck + new Vector3(0, -0.12f, 0.1f), new(0.35f, 0.5f), new(1, 0.6f, 0.2f), 0.8f * _glow);

        for (var i = 0; i < Levels; i++)
        {
            var y = Height(i);
            var on = _flies && _y > y - Low - 0.02f || _step > i && _flies ? 1f : 0.12f;
            var c = i < _levels.Length ? FairFrame.Rare[Math.Min(4, i * 5 / Levels)] : Gold;
            foreach (var s in new[] { -1, 1 })
            {
                Vector3 lamp = new(x + s * 0.20f, y, 0.06f);
                f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(lamp), new(0.045f), c, FairStuff.Lamp, glow: 0.3f + 5 * on, casts: false);
                f.Spark(lamp, new(0.2f), c, 0.35f * on);
            }
            if (i < _levels.Length && _levels[i] is { } p) f.Card(p, Pose3.Of(Place(i) + new Vector3(0, 0.012f * MathF.Sin(Time * 1.5f + i), 0), (i % 2 == 0 ? -1 : 1) * -0.10f, 0, 0, 0.42f));
        }
        // The bell.
        _ring *= MathF.Exp(-dt * 1.4f);
        f.Add(FairShape.Ball, Matrix4x4.CreateRotationZ(0.10f * _ring * MathF.Sin(Time * 60)) * Matrix4x4.CreateTranslation(x, High + 0.26f, 0.10f), new(0.24f, 0.20f, 0.20f), Gold, FairStuff.Metal, extra: new(0.15f, 0, 0, 0));
        f.Spark(new(x, High + 0.26f, 0.4f), new(1.4f), new(1, 0.7f, 0.25f), 0.10f + 1.2f * _ring);

        // The hammer comes down on the plate.
        var t = _swing < 0 ? 0 : _swing < 0.20f ? _swing / 0.20f : 1 - Ease(_swing, 0.35f, 1.0f);
        var a = 1.35f - 2.35f * t * t;
        var arm = Matrix4x4.CreateRotationZ(a) * Matrix4x4.CreateTranslation(x - 1.42f, -1.10f, 0.35f);
        f.Add(FairShape.Tube, Matrix4x4.CreateRotationZ(-MathF.PI / 2) * Matrix4x4.CreateTranslation(0.45f, 0, 0) * arm, new(0.030f, 0.48f, 0.030f), Pine, FairStuff.Wood);
        f.Add(FairShape.Tube, Matrix4x4.CreateTranslation(0.93f, 0, 0) * arm, new(0.13f, 0.20f, 0.13f), Red, FairStuff.Paint);
        f.Add(FairShape.Tube, Matrix4x4.CreateRotationZ(0) * Matrix4x4.CreateTranslation(x - 0.40f, -1.17f + (t > 0.95f ? -0.03f : 0), 0.35f), new(0.17f, 0.035f, 0.17f), FairFrame.Rgb(0x30313A), FairStuff.Metal);

        // The gauge, with its mark.
        const float gx = -1.75f, gy = 1.12f, wide = 0.82f;
        f.Box(new(gx, gy, 0.4f), new(wide + 0.08f, 0.17f, 0.05f), FairFrame.Rgb(0x15161E), FairStuff.Paint, 0.05f);
        for (var i = 0; i < 25; i++)
        {
            var u = i / 12f - 1;
            var c = Math.Abs(u) < 0.09f ? new Vector3(0.2f, 1, 0.35f) : Vector3.Lerp(new(1, 0.8f, 0.15f), new(1, 0.12f, 0.08f), Math.Min(1, Math.Abs(u) * 1.2f));
            f.Box(new(gx + u * wide, gy, 0.46f), new(0.026f, 0.085f, 0.01f), c, FairStuff.Lamp, 0.008f, false);
        }
        Vector3 mark = new(gx + Mark * wide, gy, 0.52f);
        f.Box(mark, new(0.022f, 0.16f, 0.02f), new(1), FairStuff.Lamp, 0.015f, false);
        f.Spark(mark, new(0.18f, 0.32f), Math.Abs(Mark) < 0.09f ? new(0.3f, 1, 0.4f) : new(1), 0.7f);
    }
    private static Vector3 Place(int level) => new(0.55f + (level % 2 == 0 ? -0.62f : 0.62f), Height(level) + 0.02f, 0.02f);
}
