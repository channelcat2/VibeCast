using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What can be won goes round in a ring above the choices.</summary>
internal sealed class HubScene : FairScene
{
    private sealed class Card(Prize prize) { public readonly Prize Prize = prize; public Follow3 At; public float Since; public bool Leaves; }
    private readonly List<Card> _all = [];
    private Vector2 _mouse;
    private float _turn, _speed = 0.10f, _spin;
    private const int Shown = 16;

    /// <summary>Another selection: the cards there were fall away, and the new ones fly in.</summary>
    public void Set(IReadOnlyList<Prize> prizes)
    {
        foreach (var c in _all) { if (!c.Leaves) c.At.Push(new(Chance.NextSingle() * 2 - 1, 1.5f + Chance.NextSingle(), 0), Any() * 6); (c.Leaves, c.Since) = (true, 0); }
        // The best ones, and some of all the others.
        var some = prizes.OrderByDescending(p => p.Rarity).Take(5).Concat(prizes.OrderByDescending(p => p.Rarity).Skip(5).OrderBy(_ => Chance.Next())).Take(Shown).OrderBy(_ => Chance.Next()).ToList();
        for (var i = 0; i < some.Count; i++)
            _all.Add(new(some[i]) { Since = -0.05f * i, At = new(Pose3.Of(new((Chance.NextSingle() - 0.5f) * 6, 5.5f, -2 + Chance.NextSingle() * 3), Chance.NextSingle() * 6, 1, 0, 0.8f)) });
        _spin = 1.6f;
        if (some.Count > 0) Sound("fair-deal", 0, 0.8f);
    }

    public override bool OnNav(Nav key) => false;
    public override void Point(Vector2 at) => _mouse = at;

    protected override void Move(float dt)
    {
        Look(new(_mouse.X * 0.25f, 0.55f + _mouse.Y * 0.10f, 7.9f), new(0, -0.42f, 0), dt);
        _spin *= MathF.Exp(-dt * 1.4f);
        _turn += dt * (_speed + _spin);
        Frame.Box(new(0, -1.30f, 0), new(30, 0.1f, 20), FairFrame.Rgb(0x241A3E), FairStuff.Floor, casts: false);
        _all.RemoveAll(c => c.Leaves && c.Since > 1.6f);
        var here = _all.Where(c => !c.Leaves).ToList();
        for (var i = 0; i < _all.Count; i++)
        {
            var c = _all[i];
            c.Since += dt;
            Pose3 to;
            if (c.Leaves) to = Pose3.Of(c.At.Now.At + new Vector3(0, -3.5f * c.Since, 0.4f), c.Since * 3, c.Since * 2, 0, 0.8f);
            else
            {
                if (c.Since < 0) continue;
                var a = here.IndexOf(c) * MathF.Tau / Math.Max(1, here.Count) + _turn;
                var (s, k) = MathF.SinCos(a);
                to = Pose3.Of(new(s * 3.5f, 0.30f + 0.05f * MathF.Sin(Time * 1.1f + i), k * 2.5f - 0.6f), s * 0.55f, 0, 0, 0.80f);
            }
            c.At.Go(to, dt, 1.0f, 0.85f);
            var at = c.At.Now;
            var far = Math.Clamp((1.2f - at.At.Z) / 4.6f, 0, 1);
            if (!c.Leaves) Halo(c.Prize, at, 0.5f * (1 - far));
            Frame.Card(c.Prize, at, 0, 1, 0.55f * far);
        }
    }
}
