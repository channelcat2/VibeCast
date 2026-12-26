using System.Collections.Concurrent;
using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Something that one plays or looks at in three dimensions. The thread of <see cref="FairView"/> moves it and draws it, and the page sends it what is
/// pressed. Both hold a lock on the scene while they do.
/// </summary>
internal abstract class FairScene
{
    public readonly FairFrame Frame = new();
    protected readonly Random Chance = new();
    protected float Time, Aspect = 16f / 9;
    private readonly ConcurrentQueue<Action> _told = new();
    private readonly List<Bit> _bits = [];
    private float _shake, _flash;
    private Vector3 _eye, _at, _eyeSpeed, _atSpeed;
    private bool _looked;

    /// <summary>What was won, and where each card is as the eye sees it.</summary>
    public event Action<IReadOnlyList<(Prize Prize, Pose3 Seen)>>? Ended;
    /// <summary>A line for the page: what just happened, or what to do.</summary>
    public event Action<string>? Said;
    /// <summary>The line at the bottom should be asked for again.</summary>
    public event Action? Turned;

    /// <summary>What the buttons do now.</summary>
    public virtual IEnumerable<(Nav Key, string Does)> Hints => [];
    /// <summary>How many tries are left, and of how many. Null when there is nothing to count.</summary>
    public virtual (int Left, int Of)? Tries => null;
    /// <summary>The stick of a controller, to the right and up, from -1 to 1.</summary>
    public Vector2 Stick;
    /// <summary>Whether it takes the stick, instead of presses of the directions.</summary>
    public virtual bool Sticks => false;

    /// <returns>False when it has no use for it.</returns>
    public abstract bool OnNav(Nav key);
    /// <summary>The mouse, from -1 to 1 with up as more.</summary>
    public virtual void Point(Vector2 at) { }
    public virtual void Click(Vector2 at) { Point(at); OnNav(Nav.Select); }
    /// <summary>The mouse is pulled along with its button held.</summary>
    public virtual void Pull(Vector2 from, Vector2 to) { }
    public virtual void LetGo() { }

    protected abstract void Move(float dt);

    public void Step(float dt, float aspect)
    {
        Aspect = aspect;
        Frame.Clear();
        Frame.Time = Time += dt;
        Move(dt);
        Bits(dt);
        if (_shake > 0.001f)
        {
            var s = _shake * _shake;
            var by = new Vector3(MathF.Sin(Time * 71), MathF.Sin(Time * 83 + 1), 0) * s * 0.10f;
            (Frame.Eye, Frame.At, Frame.Roll) = (Frame.Eye + by, Frame.At + by * 0.6f, MathF.Sin(Time * 57) * s * 0.02f);
            _shake = Math.Max(0, _shake - dt * 1.9f);
        }
        Frame.Flash = _flash;
        _flash *= MathF.Exp(-dt * 7);
    }

    /// <summary>Does what the scene told, on the thread of the page and without the lock.</summary>
    public void Hear() { while (_told.TryDequeue(out var a)) a(); }
    protected void Tell(Action what) => _told.Enqueue(what);
    protected void Say(string line) => Tell(() => Said?.Invoke(line));
    protected void Turn() => Tell(() => Turned?.Invoke());
    protected void End(IEnumerable<(Prize Prize, Pose3 At)> won)
    {
        var view = Frame.View;
        Matrix4x4.Decompose(view, out _, out var turn, out _);
        var all = won.Select(w => (w.Prize, new Pose3(Vector3.Transform(w.At.At, view), Quaternion.Normalize(turn * w.At.Turn), w.At.Size))).ToList();
        Tell(() => Ended?.Invoke(all));
    }

    /// <summary>The eye glides to a place. The first time it is there at once.</summary>
    protected void Look(Vector3 eye, Vector3 at, float dt, float time = 0.45f)
    {
        if (!_looked) (_eye, _at, _looked) = (eye, at, true);
        (_eye, _at) = (Glide(_eye, eye, ref _eyeSpeed, time, dt), Glide(_at, at, ref _atSpeed, time, dt));
        (Frame.Eye, Frame.At) = (_eye, _at);
    }
    protected static Vector3 Glide(Vector3 now, Vector3 to, ref Vector3 speed, float time, float dt)
    {
        var w = 2 / time;
        var e = MathF.Exp(-w * dt);
        var (d, t) = (now - to, (speed + (now - to) * w) * dt);
        speed = (speed - t * w) * e;
        return to + (d + t) * e;
    }
    /// <summary>From 0 to 1 between two moments, softly.</summary>
    protected static float Ease(float t, float from, float to) { var x = Math.Clamp((t - from) / (to - from), 0, 1); return x * x * (3 - 2 * x); }

    // ---- What one feels ----

    protected void Shake(float much, int ms = 0) { _shake = Math.Max(_shake, Math.Min(1, much)); if (!Quiet) Controllers.Shake(much, ms > 0 ? ms : (int)(90 + 220 * much)); }
    protected void Flash(float much) => _flash = Math.Max(_flash, much);
    /// <param name="x">Where it is, from -1 at the left to 1.</param>
    protected static void Sound(string cue, float x = 0, float loud = 1, float pitch = 1) { if (!Quiet) Toys.Play(cue, 0.5 + x * 0.35, loud, pitch); }
    /// <summary>For a trial without anybody, see FairScreen.Try.</summary>
    [ThreadStatic] internal static bool Quiet;
    protected float Side(Vector3 at) { var p = Vector4.Transform(new Vector4(at, 1), Frame.Look(Aspect)); return p.W > 0.01f ? Math.Clamp(p.X / p.W, -1, 1) : 0; }

    // ---- Small things that fly around ----

    private struct Bit { public Vector3 At, Speed, Spin, Tint; public Quaternion Turn; public Vector2 Half; public float Left, Lives, Weight, Drag, Glow; public int Kind; }

    /// <summary>Pieces of paper that burst from a point and come down slowly.</summary>
    protected void Confetti(Vector3 from, int count, float speed, Vector3? tint = null, Vector3? way = null)
    {
        for (var i = 0; i < count && _bits.Count < 1400; i++)
            _bits.Add(new()
            {
                At = from, Speed = (Any() + (way ?? new(0, 0.7f, 0.25f))) * speed * (0.35f + Chance.NextSingle()), Spin = Any() * 14, Turn = Quaternion.CreateFromYawPitchRoll(Chance.NextSingle() * 6, Chance.NextSingle() * 6, 0), Kind = -1,
                Tint = tint is { } t && Chance.Next(3) > 0 ? t * (0.6f + Chance.NextSingle() * 0.7f) : Festive(Chance.Next(8)), Half = new(0.018f + 0.014f * Chance.NextSingle(), 0.030f + 0.016f * Chance.NextSingle()), Left = 2.6f + Chance.NextSingle() * 1.6f, Lives = 4, Weight = 2.6f, Drag = 2.4f,
            });
    }
    /// <summary>Points of light.</summary>
    protected void Glitter(Vector3 from, int count, float speed, Vector3 tint, float size = 0.05f, float spread = 0, float lives = 0.9f, float weight = 1.2f, Vector3 way = default)
    {
        for (var i = 0; i < count && _bits.Count < 1400; i++)
        {
            var life = lives * (0.4f + 0.8f * Chance.NextSingle());
            _bits.Add(new() { At = from + Any() * spread, Speed = (Any() + way) * speed * (0.3f + Chance.NextSingle()), Kind = Chance.Next(3) == 0 ? 1 : 0, Tint = tint, Half = new(size * (0.5f + Chance.NextSingle())), Left = life, Lives = life, Weight = weight, Drag = 2.2f, Glow = 2.4f });
        }
    }
    /// <summary>Pieces of something that burst.</summary>
    protected void Shreds(Vector3 from, int count, float speed, Vector3 tint)
    {
        for (var i = 0; i < count && _bits.Count < 1400; i++)
            _bits.Add(new() { At = from + Any() * 0.12f, Speed = Any() * speed * (0.4f + Chance.NextSingle()) + new Vector3(0, 0, speed * 0.3f), Spin = Any() * 22, Turn = Quaternion.Identity, Kind = -2, Tint = tint, Half = new(0.03f + 0.05f * Chance.NextSingle(), 0.02f + 0.04f * Chance.NextSingle()), Left = 1.4f, Lives = 1.4f, Weight = 7, Drag = 1.6f });
    }
    protected Vector3 Any() { while (true) { var v = new Vector3(Chance.NextSingle(), Chance.NextSingle(), Chance.NextSingle()) * 2 - Vector3.One; if (v.LengthSquared() is < 1 and > 0.01f) return v; } }
    protected static Vector3 Festive(int i) => FairFrame.Rgb((i & 7) switch { 0 => 0xFF3B5C, 1 => 0xFFB52E, 2 => 0x2ED3A2, 3 => 0x3AA0FF, 4 => 0xB15CFF, 5 => 0xFF7AC6, 6 => 0xFFE45C, _ => 0xF2F2F2 });

    private void Bits(float dt)
    {
        for (var i = _bits.Count - 1; i >= 0; i--)
        {
            var b = _bits[i];
            if ((b.Left -= dt) <= 0) { _bits[i] = _bits[^1]; _bits.RemoveAt(_bits.Count - 1); continue; }
            b.Speed += (new Vector3(0, -b.Weight, 0) - b.Speed * b.Drag) * dt;
            if (b.Kind == -1) b.Speed += new Vector3(MathF.Sin(Time * 5 + i), 0, MathF.Cos(Time * 4 + i * 2)) * dt * 1.4f;
            b.At += b.Speed * dt;
            var a = b.Left / b.Lives;
            if (b.Kind >= 0) Frame.Spark(b.At, b.Half * (b.Kind == 1 ? 2.2f : 1), b.Tint, b.Glow * a * (b.Kind == 1 ? 0.6f + 0.4f * MathF.Sin(Time * 30 + i) : 1), b.Kind, i);
            else
            {
                var s = b.Spin.Length();
                if (s > 0.01f) b.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(b.Spin / s, s * dt) * b.Turn);
                Frame.Add(FairShape.Box, Matrix4x4.CreateFromQuaternion(b.Turn) * Matrix4x4.CreateTranslation(b.At), new Vector3(b.Half * Math.Min(1, b.Left * 3), 0.0015f), b.Tint, FairStuff.Paint, 0.001f, 0.05f, casts: false);
            }
            _bits[i] = b;
        }
    }

    /// <summary>How a card shows how rare it is, at the moment it is seen for the first time.</summary>
    protected void Reveal(Prize p, Vector3 at)
    {
        var c = FairFrame.Rare[(int)p.Rarity];
        var x = Side(at);
        Sound("fair-" + p.Rarity.ToString().ToLowerInvariant(), x);
        switch (p.Rarity)
        {
            case Rarity.Common: Glitter(at, 10, 1.6f, c, 0.03f, 0.3f); break;
            case Rarity.Uncommon: Glitter(at, 26, 2.2f, c, 0.04f, 0.4f); break;
            case Rarity.Rare: Glitter(at, 60, 3.2f, c, 0.05f, 0.5f); Shake(0.25f); break;
            case Rarity.Epic: Glitter(at, 120, 4.4f, c, 0.06f, 0.6f, 1.2f); Confetti(at, 60, 4.5f, c); Shake(0.5f); Flash(0.10f); break;
            default: Glitter(at, 200, 5.5f, c, 0.07f, 0.6f, 1.6f); Confetti(at, 240, 6.5f, c); Shake(0.85f, 450); Flash(0.35f); break;
        }
    }
    /// <summary>The light behind a card that is rare.</summary>
    protected void Halo(Prize p, in Pose3 at, float much)
    {
        if (much <= 0 || p.Rarity < Rarity.Rare) return;
        var c = FairFrame.Rare[(int)p.Rarity];
        var to = Vector3.Normalize(at.At - Frame.Eye);
        var k = p.Rarity switch { Rarity.Rare => 0.35f, Rarity.Epic => 0.65f, _ => 1 };
        Frame.Spark(at.At + to * 0.35f * at.Size, new Vector2(1.5f + k * 0.5f) * at.Size, c, much * k * 0.55f);
        if (p.Rarity > Rarity.Rare) { Frame.Spark(at.At + to * 0.38f * at.Size, new Vector2(2.3f) * at.Size, c, much * k * 0.8f, 3, Time * 0.25f, 3); Frame.Spark(at.At + to * 0.4f * at.Size, new Vector2(2.0f) * at.Size, c, much * k * 0.5f, 3, -Time * 0.17f, 9); }
    }

    // ---- A stall of the fair ----

    protected static readonly Vector3 Cream = FairFrame.Rgb(0xF3E3C3), Gold = FairFrame.Rgb(0xE8B04A), Pine = FairFrame.Rgb(0x9A6238), Red = FairFrame.Rgb(0xC4202F);

    /// <summary>Cloth behind, an awning with lamps above, posts at the sides and a floor.</summary>
    protected void Stall(float half, float low, float top, float back, Vector3 tint)
    {
        var f = Frame;
        f.Box(new(0, low - 0.1f, back + 6), new(30, 0.1f, 14), FairFrame.Rgb(0x2B2030), FairStuff.Floor, casts: false);
        f.Box(new(0, (low + top) / 2, back - 0.08f), new(half + 0.2f, (top - low) / 2, 0.05f), tint, FairStuff.Cloth, extra: new(MathF.Round(half * 5), 0, 0, 0));
        foreach (var s in new[] { -1, 1 })
        {
            f.Add(FairShape.Tube, Matrix4x4.CreateTranslation(s * (half + 0.22f), (low + top) / 2, back + 1.4f), new(0.09f, (top - low) / 2, 0.09f), Gold, FairStuff.Metal, extra: new(0.3f, 0, 0, 0));
            f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(s * (half + 0.22f), top + 0.62f, back + 1.4f), new(0.16f), Gold, FairStuff.Metal);
        }
        // The awning leans forward, and hangs down in scallops.
        f.Add(FairShape.Box, Matrix4x4.CreateRotationX(0.42f) * Matrix4x4.CreateTranslation(0, top + 0.35f, back + 0.75f), new(half + 0.34f, 0.04f, 0.92f), tint, FairStuff.Cloth, extra: new(MathF.Round(half * 5), 0, 0, 0), casts: false);
        var n = (int)MathF.Round(half * 5);
        for (var i = 0; i < n; i++)
        {
            var x = ((i + 0.5f) / n * 2 - 1) * (half + 0.34f);
            f.Add(FairShape.Tube, Matrix4x4.CreateRotationX(MathF.PI / 2 + 0.06f * MathF.Sin(Time * 1.7f + i * 0.6f)) * Matrix4x4.CreateTranslation(x, top - 0.02f, back + 1.60f), new((half + 0.34f) / n * 0.98f, 0.018f, 0.24f), i % 2 == 0 ? tint : Cream, FairStuff.Paint, casts: false);
        }
        var lamps = n + 1;
        for (var i = 0; i < lamps; i++)
        {
            var x = (i / (lamps - 1f) * 2 - 1) * (half + 0.28f);
            var on = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(Time * 3.1f - i * 1.05f), 3);
            Vector3 at = new(x, top + 0.10f, back + 1.66f), c = new(1, 0.66f, 0.28f);
            f.Add(FairShape.Ball, Matrix4x4.CreateTranslation(at), new(0.052f), c, FairStuff.Lamp, glow: 0.8f + 4 * on, casts: false);
            f.Spark(at, new(0.30f), c, 0.10f + 0.30f * on);
        }
        (f.LampA, f.TintA) = (new(-half * 0.7f, top - 0.2f, back + 2.2f, 2.2f), new(1, 0.62f, 0.34f, 2.4f));
        (f.LampB, f.TintB) = (new(half * 0.7f, top - 0.2f, back + 2.2f, 2.2f), new(1, 0.50f, 0.42f, 2.4f));
    }
}
