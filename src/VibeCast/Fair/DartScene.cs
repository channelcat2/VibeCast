using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Three darts and a wall of balloons, with a card behind each. The rarer it is, the smaller its balloon, and the less it keeps still.</summary>
internal sealed class DartScene : AimScene
{
    public const int Balloons = 15, Darts = 3;
    private static readonly float[] Sizes = [0.33f, 0.30f, 0.275f, 0.25f, 0.225f];
    private readonly record struct Balloon(Prize Prize, Vector2 Home, bool There, float Phase);
    private struct Dart { public Vector3 From, To, At; public float Gone; public bool Stuck; public float Trembles; }
    private readonly Balloon[] _all;
    private readonly List<Dart> _darts = [];
    private int _left = Darts;
    private float _wait;

    public DartScene(IReadOnlyList<Prize> prizes)
    {
        // Mixed, so that the rare ones are anywhere.
        var mixed = prizes.OrderBy(_ => Chance.Next()).ToList();
        var wide = 5;
        _all = [.. mixed.Take(Balloons).Select((p, i) => new Balloon(p, new((i % wide - 2) * 0.98f, 1.22f - i / wide * 0.80f), true, i * 1.7f))];
        (Far, Middle, Plane) = (new(2.4f, 1.15f), new(0, 0.42f), 0.25f);
        Start(new(0, 0.42f));
        (Frame.Low, Frame.High) = (new(0.020f, 0.008f, 0.022f), new(0.085f, 0.030f, 0.075f));
    }
    public override (int Left, int Of)? Tries => (_left, Darts);
    public override IEnumerable<(Nav Key, string Does)> Hints => Over ? [] : [(Nav.Right, "Aim"), (Nav.Select, _left == 1 ? "Throw the last dart" : $"Throw, {_left} left")];
    protected override Vector3 Row => new(-2.05f, -0.98f, 2.4f);

    private Vector3 At(in Balloon b)
    {
        var lively = 0.015f + 0.040f * (int)b.Prize.Rarity;
        return new(b.Home + new Vector2(MathF.Sin(Time * 1.7f + b.Phase), MathF.Cos(Time * 1.35f + b.Phase * 2)) * lively, 0.30f);
    }

    public override bool OnNav(Nav key)
    {
        if (Over) return key != Nav.Back && key != Nav.Menu;
        if (Steer(key)) return true;
        if (key != Nav.Select) return false;
        if (_left == 0 || _wait > 0) return true;
        _left--;
        _wait = 0.55f;
        _darts.Add(new() { From = Frame.Eye + new Vector3(0.45f, -0.75f, -1.0f), To = Aim with { Z = 0.0f }, At = Frame.Eye });
        Sound("fair-throw", 0.2f);
        Shake(0.12f, 60);
        Turn();
        return true;
    }

    protected override void Play(float dt)
    {
        var f = Frame;
        Look(new(Mouse.X * 0.10f, 0.45f + Mouse.Y * 0.05f, 5.4f), new(0, 0.28f, 0), dt);
        Stall(2.75f, -1.35f, 1.75f, -0.35f, FairFrame.Rgb(0xB3233A));
        f.Box(new(0, 0.42f, -0.12f), new(2.62f, 1.28f, 0.10f), FairFrame.Rgb(0x7A4A2A), FairStuff.Wood);
        foreach (var y in new[] { -0.88f, 1.72f }) f.Box(new(0, y, 0), new(2.72f, 0.06f, 0.10f), Gold, FairStuff.Metal, 0.03f);
        f.Box(new(0, -1.22f, 1.1f), new(3.0f, 0.12f, 0.45f), Pine, FairStuff.Wood, 0.03f);
        Aiming(dt);
        _wait -= dt;
        for (var i = 0; i < _all.Length; i++)
        {
            ref var b = ref _all[i];
            if (!b.There)
            {
                f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(new(b.Home.X, b.Home.Y + 0.05f, 0.0f)), new(0.022f), Gold, FairStuff.Metal);
                continue;
            }
            var at = At(b);
            var r = Sizes[(int)b.Prize.Rarity];
            var tint = b.Prize.Rarity switch { Rarity.Legendary => FairFrame.Rgb(0xFFC53A), Rarity.Epic => FairFrame.Rgb(0xA04BFF), Rarity.Rare => FairFrame.Rgb(0x2E8BFF), Rarity.Uncommon => FairFrame.Rgb(0x36C774), _ => FairFrame.Rgb((i % 3) switch { 0 => 0xFF4F6E, 1 => 0xFF8A5C, _ => 0xF5F0EA }) };
            var squash = 1 + 0.02f * MathF.Sin(Time * 5 + b.Phase);
            f.Add(FairShape.Balloon, Matrix4x4.CreateRotationZ(0.08f * MathF.Sin(Time * 1.7f + b.Phase)) * Matrix4x4.CreateTranslation(at), new(r * squash, r * 1.12f / squash, r * squash), tint, FairStuff.Balloon);
            if (b.Prize.Rarity == Rarity.Legendary) f.Spark(at + new Vector3(0, 0, 0.3f), new(0.5f), tint, 0.16f + 0.08f * MathF.Sin(Time * 4));
        }
        for (var i = 0; i < _darts.Count; i++)
        {
            var d = _darts[i];
            var way = Vector3.Normalize(d.To - d.From);
            if (!d.Stuck)
            {
                var before = d.At;
                d.Gone += dt / 0.34f;
                var t = Math.Min(1, d.Gone);
                Vector3 P(float k) => Vector3.Lerp(d.From, d.To, k) + new Vector3(0, 0.55f * k * (1 - k), 0);
                d.At = P(t);
                way = Vector3.Normalize(P(Math.Min(1, t + 0.02f)) - P(t - 0.02f));
                if (t > 0.75f) Hit(before, d.At);
                if (d.Gone >= 1)
                {
                    (d.Stuck, d.At, d.Trembles) = (true, d.To, 1);
                    Sound("fair-thud", Side(d.At));
                    Shake(0.14f, 60);
                    if (_left == 0 && !Over)
                    {
                        // Nobody goes home with nothing.
                        if (Won == 0) { _left = 1; Say("One more dart, on the house"); Turn(); }
                        else { Finish(); Turn(); }
                    }
                }
            }
            else d.Trembles *= MathF.Exp(-dt * 6);
            _darts[i] = d;
            var turn = Matrix4x4.CreateRotationX(d.Trembles * 0.16f * MathF.Sin(Time * 85));
            f.Add(FairShape.Dart, turn * Matrix4x4.CreateRotationZ(d.Gone * 9) * Facing(-way) * Matrix4x4.CreateTranslation(d.At), new(0.62f), d.Stuck || true ? Red : Gold, FairStuff.Paint);
        }
        // Those that are left lie in front.
        for (var i = 0; i < _left; i++) f.Add(FairShape.Dart, Matrix4x4.CreateRotationY(-0.5f) * Matrix4x4.CreateRotationX(0.05f) * Matrix4x4.CreateTranslation(0.9f + i * 0.26f, -1.03f, 1.0f), new(0.55f), Red, FairStuff.Paint);
        if (!Over && _left > 0) Sight(0.20f);
    }

    /// <summary>Turns something that looks along +z into a direction.</summary>
    internal static Matrix4x4 Facing(Vector3 way)
    {
        var x = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way));
        var y = Vector3.Cross(way, x);
        return new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, way.X, way.Y, way.Z, 0, 0, 0, 0, 1);
    }

    private void Hit(Vector3 from, Vector3 to)
    {
        for (var i = 0; i < _all.Length; i++)
        {
            ref var b = ref _all[i];
            if (!b.There) continue;
            var c = At(b);
            var way = to - from;
            var k = Math.Clamp(Vector3.Dot(c - from, way) / Math.Max(1e-6f, way.LengthSquared()), 0, 1);
            var r = Sizes[(int)b.Prize.Rarity];
            if (Vector3.Distance(from + way * k, c) > r) continue;
            b = b with { There = false };
            var tint = b.Prize.Rarity == Rarity.Common ? Festive(i) : FairFrame.Rare[(int)b.Prize.Rarity];
            Sound("fair-pop", Side(c), 1, 0.9f + 0.6f * (0.36f - r) / 0.13f);
            Shake(0.45f, 90);
            Flash(0.04f);
            Shreds(c, 16, 3.4f, tint);
            Confetti(c, 36, 3.2f, tint);
            f(c);
            Win(b.Prize, Pose3.Of(new(b.Home.X, b.Home.Y, 0.1f), MathF.PI, 0, 0, 0.3f));
        }
        void f(Vector3 at) => Glitter(at, 24, 3, new(1, 0.9f, 0.7f), 0.04f, 0.1f, 0.5f);
    }
}
