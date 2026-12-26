using System.Numerics;

namespace VibeCast.Core;

/// <summary>What somebody in the video store does with their legs and eyes.</summary>
public enum StoreLeg { Ahead, Back, Left, Right, TurnLeft, TurnRight, Quick, Onward, Homeward }

/// <summary>Where somebody stands in the video store, on the floor, and where they look: to the entrance at a yaw of 0, to the back wall at half a turn.</summary>
public readonly record struct StorePose(Vector3 At, float Yaw, float Pitch)
{
    /// <summary>The axis of the building that they look along most.</summary>
    public Vector3 Way => Square(Yaw) is var y ? new(MathF.Round(MathF.Sin(y)), 0, MathF.Round(MathF.Cos(y))) : default;
    /// <summary>The nearest quarter of a turn.</summary>
    public static float Square(float yaw) => MathF.Round(yaw / (MathF.PI / 2)) * (MathF.PI / 2);
    public Vector3 Ahead => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), MathF.Cos(Yaw) * MathF.Cos(Pitch));
    private const string Mark = "walk";
    /// <summary>For the others in a party.</summary>
    public string Say() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Mark} {At.X:0.00} {At.Z:0.00} {Yaw:0.00} {Pitch:0.00}");
    /// <summary>What <see cref="Say"/> gave, or null.</summary>
    public static StorePose? Read(string? said)
    {
        if (said?.Split(' ') is not [Mark, .. { Length: 4 } four]) return null;
        var n = new float[4];
        for (var i = 0; i < 4; i++) if (!float.TryParse(four[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n[i]) || !(Math.Abs(n[i]) < 1000)) return null;
        return new(new(n[0], 0, n[1]), n[2], Math.Clamp(n[3], -1.5f, 1.5f));
    }
}

/// <summary>With what somebody walks.</summary>
public enum StoreBy { None, Stick, Keys, Remote, Mouse }

/// <summary>Where somebody wants to go in this picture.</summary>
/// <param name="Go">To the right and ahead, never longer than 1.</param>
/// <param name="Look">How quickly to turn to the right and up, from -1 to 1.</param>
/// <param name="Drag">How far the mouse has turned them since the picture before.</param>
/// <param name="Hurry">0 for walking, 1 for as quick as it goes.</param>
public readonly record struct StoreStride(Vector2 Go, Vector2 Look, Vector2 Drag, float Hurry, StoreBy By)
{
    /// <summary>They walk with arrows that only know ahead and back, so they are led along the middle of the way.</summary>
    public bool Straight { get; init; }
    /// <summary>They want to walk, and not to go from box to box. Only looking around with the right stick belongs to both.</summary>
    public bool Walks => By != StoreBy.None;
    public bool Any => Walks || Look != default;
}

/// <summary>
/// Collects what controllers, keys, a remote and the mouse say about walking, on any thread, and gives it to whoever draws the next picture. A remote
/// only sends presses, and repeats while a button is held, so each of them lasts until the next one should have come.
/// </summary>
public sealed class StoreLegs
{
    /// <summary>How long the first press lasts, each of those that follow it, and how soon they have to follow. In milliseconds.</summary>
    public const int First = 430, Again = 260, Soon = 650;

    private readonly Lock _lock = new();
    private readonly HashSet<StoreLeg> _held = [];
    private readonly Dictionary<StoreLeg, (long At, long Until, bool Goes)> _pushed = [];
    private Vector2 _drag;

    /// <summary>The left stick, down being more than 0, the right one, and how far the trigger for hurrying is held. Asked on the thread that draws.</summary>
    public Func<(Vector2 Left, Vector2 Right, float Hurry)> Sticks { get; init; } = () => default;
    /// <summary>Something has begun that no stick says.</summary>
    public event Action? Woken;

    /// <summary>A key goes down or up. True when that changes anything.</summary>
    public bool Hold(StoreLeg leg, bool down)
    {
        bool changed;
        lock (_lock) changed = down ? _held.Add(leg) : _held.Remove(leg);
        if (changed && down) Woken?.Invoke();
        return changed;
    }

    /// <summary>A press of a remote.</summary>
    public void Push(StoreLeg leg, long now)
    {
        lock (_lock)
        {
            var again = _pushed.TryGetValue(leg, out var p) && now - p.At < Soon;
            // Another direction ends the one before, or one would go in a curve.
            _pushed.Clear();
            _pushed[leg] = (now, now + (again ? Again : First), again);
        }
        Woken?.Invoke();
    }

    /// <summary>The mouse turns the eyes so far to the right and up.</summary>
    public void Turn(float right, float up) { lock (_lock) _drag += new Vector2(right, up); Woken?.Invoke(); }

    /// <summary>Everything is let go, because somebody looks at something else.</summary>
    public void Rest() { lock (_lock) { _held.Clear(); _pushed.Clear(); _drag = default; } }

    /// <summary>Nobody wants anything just now.</summary>
    public bool Idle(long now)
    {
        var (left, right, _) = Sticks();
        if (Bent(left, 0.16f) != default || right != default) return false;
        lock (_lock) return _drag == default && !_held.Any(l => l != StoreLeg.Quick) && !_pushed.Values.Any(p => now < p.Until);
    }

    public StoreStride Take(long now)
    {
        var (left, right, hurry) = Sticks();
        var (go, look) = (Bent(left, 0.16f) * new Vector2(1, -1), Curved(right) * new Vector2(1, -1));
        var by = go != default ? StoreBy.Stick : StoreBy.None;
        lock (_lock)
        {
            var (keys, turn) = (Vector2.Zero, 0f);
            foreach (var leg in _held) Add(leg, 1);
            if (keys != default || turn != 0) by = StoreBy.Keys;
            foreach (var (leg, p) in _pushed)
            {
                if (now >= p.Until) continue;
                Add(leg, p.Goes ? 1 : 0.6f); // A single press is a small step.
                by = StoreBy.Remote;
            }
            go += keys;
            look.X = Math.Clamp(look.X + turn, -1, 1);
            if (_held.Contains(StoreLeg.Quick)) hurry = 1;
            var drag = _drag;
            _drag = default;
            if (drag != default && by == StoreBy.None) by = StoreBy.Mouse;
            var straight = _held.Contains(StoreLeg.Onward) || _held.Contains(StoreLeg.Homeward) || _pushed.Any(p => p.Key is StoreLeg.Onward or StoreLeg.Homeward && now < p.Value.Until);
            return new(go.LengthSquared() > 1 ? Vector2.Normalize(go) : go, look, drag, Math.Clamp(hurry, 0, 1), by) { Straight = straight };

            void Add(StoreLeg leg, float much)
            {
                switch (leg)
                {
                    case StoreLeg.Ahead or StoreLeg.Onward: keys.Y += much; break;
                    case StoreLeg.Back or StoreLeg.Homeward: keys.Y -= much; break;
                    case StoreLeg.Left: keys.X -= much; break;
                    case StoreLeg.Right: keys.X += much; break;
                    case StoreLeg.TurnLeft: turn -= much * 0.8f; break;
                    case StoreLeg.TurnRight: turn += much * 0.8f; break;
                }
            }
        }
    }

    /// <summary>A stick never rests exactly in the middle, and is pushed far more often than it is meant to be exact.</summary>
    private static Vector2 Bent(Vector2 v, float rest)
    {
        var l = v.Length();
        return l <= rest ? default : v / l * MathF.Pow(Math.Min(1, (l - rest) / (0.94f - rest)), 1.4f);
    }
    /// <summary>The right stick comes without its middle already.</summary>
    private static Vector2 Curved(Vector2 v) => new(MathF.CopySign(MathF.Pow(Math.Min(1, Math.Abs(v.X)), 1.6f), v.X), MathF.CopySign(MathF.Pow(Math.Min(1, Math.Abs(v.Y)), 1.6f), v.Y));
}
