using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A game of the fair: what is won goes to a row in front, and at the end the page gets all of it.</summary>
internal abstract class GameScene : FairScene
{
    private readonly List<(Prize Prize, Follow3 At, float Since, bool Seen)> _won = [];
    private float _over = -1;
    protected Vector2 Mouse;
    protected int Won => _won.Count;
    protected bool Over => _over >= 0;
    /// <summary>Where the first card of the row lies.</summary>
    protected virtual Vector3 Row => new(-1.95f, -0.93f, 2.5f);

    public event Action<Prize>? Got;
    public override void Point(Vector2 at) => Mouse = at;

    /// <summary>A card leaves its place in the game: it shows itself in front, and then goes to the row.</summary>
    protected void Win(Prize p, in Pose3 from) { if (_won.All(w => w.Prize != p)) _won.Add((p, new(from), 0, false)); }
    /// <summary>It is over once all cards were seen.</summary>
    protected void Finish(float after = 0.6f) { if (_over < 0) _over = after; }

    protected abstract void Play(float dt);

    protected sealed override void Move(float dt)
    {
        Play(dt);
        for (var i = 0; i < _won.Count; i++)
        {
            var (p, at, since, seen) = _won[i];
            since += dt;
            var toEye = Vector3.Normalize(Frame.Eye - Frame.At);
            var front = Frame.Eye - toEye * 2.7f + new Vector3(0, 0.05f, 0);
            var stays = 1.15f + 0.22f * (int)p.Rarity;
            var pitch = MathF.Asin(-toEye.Y);
            var to = since < stays ? Pose3.Of(front, since < 0.5f ? MathF.PI * 2 * (1 - Ease(since, 0, 0.5f)) : 0.12f * MathF.Sin(since * 2), pitch, 0, 0.95f)
                : Pose3.Of(Row + new Vector3(i * 0.36f, 0, 0), 0.1f, pitch, 0.04f, 0.31f);
            at.Go(to, dt, since < stays ? 1.9f : 1.5f, 0.75f);
            if (!seen && since > 0.36f) { seen = true; Reveal(p, at.Now.At); Tell(() => Got?.Invoke(p)); }
            _won[i] = (p, at, since, seen);
            Halo(p, at.Now, since < stays && seen ? 1 : 0.25f);
            Frame.Card(p, at.Now, 0, 1);
        }
        if (_over < 0 || _won.Any(w => w.Since < 1.2f + 0.22f * (int)w.Prize.Rarity)) return;
        if ((_over -= dt) > 0) return;
        _over = float.MaxValue;
        End(_won.Select(w => (w.Prize, w.At.Now)));
    }
}

/// <summary>A game where one aims at something. The hand is never quite still.</summary>
internal abstract class AimScene : GameScene
{
    private Vector2 _aim, _to, _speed;
    private bool _byMouse;
    /// <summary>How far one can aim, and where the middle of that is.</summary>
    protected Vector2 Far = new(2.6f, 1.2f), Middle;
    protected float Sway = 0.10f, Plane;
    public override bool Sticks => !Over;
    /// <summary>What one aims at, on the plane of the game.</summary>
    protected Vector3 Aim
    {
        get
        {
            var s = new Vector2(MathF.Sin(Time * 1.9f) + 0.5f * MathF.Sin(Time * 3.7f + 1), MathF.Cos(Time * 1.5f) + 0.5f * MathF.Sin(Time * 4.3f)) * Sway;
            return new(_aim + s, Plane);
        }
    }

    public override void Point(Vector2 at) { base.Point(at); _byMouse = true; }
    protected bool Steer(Nav key)
    {
        var by = key switch { Nav.Left => new Vector2(-1, 0), Nav.Right => new(1, 0), Nav.Up => new(0, 1), Nav.Down => new(0, -1), _ => default };
        if (by == default) return false;
        _byMouse = false;
        _to = Keep(_to + by * 0.26f);
        return true;
    }
    private Vector2 Keep(Vector2 v) => Vector2.Clamp(v, Middle - Far, Middle + Far);
    protected void Start(Vector2 at) => (_aim, _to) = (at, at);

    protected void Aiming(float dt)
    {
        if (Stick.LengthSquared() > 0.03f) { _byMouse = false; _to = Keep(_to + Stick * Stick.Length() * dt * 3.0f); }
        else if (_byMouse)
        {
            var (from, way) = Frame.Line(Mouse, Aspect);
            var p = from + way * ((Plane - from.Z) / way.Z);
            _to = Keep(new(p.X, p.Y));
        }
        var v = new Vector3(_speed, 0);
        var a = Glide(new(_aim, 0), new(_to, 0), ref v, _byMouse ? 0.06f : 0.16f, dt);
        (_aim, _speed) = (new(a.X, a.Y), new(v.X, v.Y));
    }
    protected void Sight(float size = 0.24f)
    {
        var at = Aim;
        var to = Vector3.Normalize(Frame.Eye - at);
        Frame.Spark(at + to * 0.6f, new(size), new(1, 0.92f, 0.7f), 1.5f, 5);
        Frame.Spark(at + to * 0.6f, new(size * 1.5f), new(1, 0.6f, 0.2f), 0.25f);
    }
}
