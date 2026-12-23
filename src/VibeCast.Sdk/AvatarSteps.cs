using System.Numerics;

namespace VibeCast;

// How a character stands and walks. Everything here is still while it sits.
public sealed partial class Avatar
{
    /// <summary>It is on its feet, for <see cref="AvatarAct.Idle"/> and <see cref="AvatarAct.Browse"/>. It gets up and sits down softly. Since version 17.</summary>
    public bool Standing { get; set; }

    /// <summary>It has gone so far since the last time, in its own units, and its legs go along. Told for every picture; without it, it stands still. Since version 17.</summary>
    public void Walk(float far) => _gone += Math.Abs(far);

    // One step of each leg takes it this far, so that its feet don't slide.
    private const float Swing = 0.62f, Round = 4 * 0.76f * 0.58f;
    private float _gone, _up, _pace, _step;

    private void Steps(float dt)
    {
        _up = To(_up, Standing ? 1 : 0, 9, dt);
        // What was told since the last picture is walked in as many small steps as that picture has.
        var speed = _span > 0 ? _gone / _span : 0;
        _pace = To(_pace, speed > 0.05f ? 1 : 0, speed > 0.05f ? 16 : 10, dt);
        _step = (_step + speed * dt / Round * MathF.Tau) % MathF.Tau;
    }
    private float _span;

    /// <summary>How much lower it is while its legs are apart.</summary>
    private float Bob => -_up * _pace * 0.76f * (1 - MathF.Cos(Swing * MathF.Sin(_step)));

    /// <summary>Its hands while it stands: at its sides, and to and fro while it walks.</summary>
    private Hand Side(int s) => new()
    {
        At = V(s * 0.66f, 0.30f + 0.06f * _pace, 0.10f + s * 0.30f * _pace * MathF.Sin(_step)), Fingers = V(s * 0.12f, -1, 0.15f + s * 0.45f * _pace * MathF.Sin(_step)), Palm = V(-s, 0, 0),
    };

    /// <summary>In front of a shelf: now it points at what it looks at, now it thinks with a hand at its chin.</summary>
    private void Browses(float t, ref Hand a, ref Hand b, ref Vector4 mouth, ref Vector4 brows, ref float roll)
    {
        if (_pace > 0.3f) return;
        var s = Screen.X >= 0 ? 1 : -1;
        var what = (t * 0.16f) % 1;
        ref var near = ref s > 0 ? ref a : ref b;
        if (what < 0.42f)
        {
            var tap = 0.03f * MathF.Sin(t * 6);
            near = new() { At = V(s * (0.52f + 0.22f * Math.Abs(Screen.X)), 0.98f + 0.30f * Screen.Y + tap, 0.62f), Fingers = V(s * 0.45f * Math.Abs(Screen.X), 0.35f + 0.5f * Screen.Y, 1), Palm = V(-s, 0.2f, 0) };
            mouth = new(0.8f, 0.25f, 1, 0);
        }
        else if (what < 0.75f)
        {
            near = new() { At = V(s * 0.30f, 0.98f, 0.52f), Fingers = V(-s * 0.45f, 0.9f, 0.1f), Palm = V(-s * 0.3f, 0.3f, -1) };
            (mouth, brows) = (new(0.1f, 0, 0.7f, 0), new(0.3f, -0.1f, 0.5f, 0));
            roll += s * 0.10f;
        }
    }

    /// <summary>A leg: forward while it sits, down while it stands, and to and fro while it walks.</summary>
    private Matrix4x4 Leg(int i, int s, float swing, float t)
    {
        var walk = MathF.Sin(_step + (i == 0 ? 0 : MathF.PI));
        // The one that goes forward is lifted.
        var lift = _up * _pace * 0.13f * Math.Max(0, MathF.Cos(_step + (i == 0 ? 0 : MathF.PI)));
        return Matrix4x4.CreateRotationY(s * (0.10f + 0.04f * MathF.Sin(t * 0.9f + i)) * (1 - 0.6f * _up)) * Matrix4x4.CreateRotationX(_up * (MathF.PI / 2 - Swing * _pace * walk) - swing * (1 - _up)) * Matrix4x4.CreateTranslation(0, lift, 0);
    }
}
