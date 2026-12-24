using System.Numerics;

namespace VibeCast;

/// <summary>A character with a toy gun that is far too strong for it. Fired into the air it hits nothing on purpose, and aimed it nearly does.</summary>
public sealed partial class Avatar
{
    private const double HoldFor = 1.9;
    private double _gunEnd = -9, _shotAt = -9, _aimEnd = -9;
    private float _swing, _swingSpeed, _wild, _back, _drawn;
    private Vector2 _aim = new(0.5f, 0.8f);
    private bool _wildly;

    /// <summary>It has its gun out.</summary>
    internal bool HasGun { get; private set; }
    /// <summary>The gun is up and points where it should, so what comes out of it can be shown.</summary>
    internal bool Aims => HasGun && _drawn > 0.75f;

    /// <summary>Fires once. Since version 23.</summary>
    /// <param name="at">Which way, as somebody sees it who looks at it: right and up are more than 0. Null for anywhere into the air.</param>
    public void Shoot(Vector2? at)
    {
        _gunEnd = _now + HoldFor;
        _wildly = at is null;
        if (at is { } way) Point(way);
        // The more shots follow each other, the less it knows where they go.
        _wild = Math.Min(1, _now - _shotAt < 0.9 ? _wild + 0.16f : 0.35f);
        _shotAt = _now;
        _back = Math.Min(1.3f, _back + (_wildly ? 0.8f : 0.45f));
        _swingSpeed += _wildly ? (_random.Next(2) == 0 ? -1 : 1) * (5 + 9 * _wild * _random.NextSingle()) : 2.2f;
    }

    /// <summary>Holds the gun this way for a moment without firing. Has to be said again and again while somebody aims. Since version 23.</summary>
    public void Point(Vector2 way)
    {
        if (way.LengthSquared() > 0.001f) _aim = Vector2.Normalize(way);
        (_aimEnd, _wildly) = (_now + 0.6, false);
    }

    private Vector3 GunWay
    {
        get
        {
            var angle = (_wildly ? MathF.PI / 2 + MathF.Sin((float)_now * 9.1f) * 0.30f * _wild : MathF.Atan2(_aim.Y, _aim.X)) + _swing;
            return Vector3.Normalize(V(MathF.Cos(angle), MathF.Sin(angle), _wildly ? 0.18f : 0.30f));
        }
    }

    /// <summary>A mouth as wide open as it goes, which trembles.</summary>
    private Vector4 Screaming => new(-0.15f, 1.12f + 0.16f * MathF.Sin((float)_now * 41), 1.15f, 0.65f);

    private Matrix4x4 GunNow()
    {
        var x = GunWay;
        // Upside down when it points to the other side would be odd, so its top is always up or towards the middle.
        var side = V(0, 0, 1);
        var y = Vector3.Normalize(Vector3.Cross(side, x));
        if (y.Y < -0.05f) y = -y;
        var z = Vector3.Cross(x, y);
        return Matrix4x4.CreateScale(1.12f * Math.Max(0.05f, _drawn)) * Basis(x, y, z, _hands[0].At + _hands[0].Fingers * 0.10f);
    }

    private void Armed(float dt, ref Hand a, ref Hand b, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears)
    {
        var up = _now < _gunEnd || _now < _aimEnd;
        _drawn = To(_drawn, up ? 1 : 0, up ? 26 : 12, dt);
        _back *= MathF.Exp(-6.5f * dt);
        _swingSpeed += (-_swing * 150 - _swingSpeed * 9) * dt;
        _swing = Math.Clamp(_swing + _swingSpeed * dt, -1.25f, 1.25f);
        HasGun = _drawn > 0.06f;
        if (Whirls) HasGun = false;
        if (!HasGun) return;
        (HasPad, HasMorsel) = (false, false);
        var way = GunWay;
        var since = (float)(_now - _shotAt);
        a = new() { At = (_wildly ? V(0.74f, 1.12f, 0.42f) : V(0.42f, 0.92f, 0.34f)) + way * ((_wildly ? 0.44f : 0.52f) - 0.26f * _back), Fingers = way, Palm = V(-way.Y, way.X, -0.2f) };
        if (_now >= _gunEnd && _now >= _aimEnd) return;
        var screams = since < 1.15f;
        if (_wildly)
        {
            // Each shot throws it back into its chair, and it screams all the while.
            var kicked = since < 0.28f && _wild < 0.75f;
            eyes = kicked ? (Eye.Tight, Eye.Tight) : _wild > 0.75f ? (Eye.Star, Eye.Star) : since < 0.9f ? (Eye.Open, Eye.Open) : (Eye.Happy, Eye.Happy);
            (size, mouth, jaw) = (kicked ? 1 : 1.36f, screams ? Screaming : new(0.9f, 0.9f, 1.25f, 0.25f), screams ? 1 : 0.9f);
            brows = new(kicked ? -0.2f : 0.9f, kicked ? 0.8f : -0.2f, 1, 0);
            (tilt, lean, roll) = (-0.34f * _back, lean - way.X * 0.30f * _back + 0.05f * MathF.Sin((float)_now * 17) * _wild, 0.32f * _swing);
            (pitch, yaw, gaze, ears) = (-0.10f - 0.24f * _back, 0.35f * way.X, new(way.X, 0.6f), kicked ? -1 : 1);
            hop = 0.16f * _back + 0.05f * _wild * MathF.Abs(MathF.Sin((float)_now * 14));
            b = new() { At = V(-0.86f, 1.10f + 0.34f * MathF.Sin((float)_now * 19), 0.36f), Fingers = V(-0.6f, 0.9f, 0.1f), Palm = V(0.2f, 0, 1) };
            return;
        }
        // One eye closed, and the mouth wide open once it fires.
        eyes = since < 0.12f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Tight);
        (mouth, brows, size) = (screams ? Screaming : new(0.35f, 0.08f, 0.6f, 0), new(-0.2f, 0.7f, 1, 0), 1.08f);
        if (screams) jaw = 1;
        (yaw, pitch, gaze) = (way.X * 0.5f, -way.Y * 0.30f - 0.10f * _back, new(way.X * 0.6f, way.Y * 0.6f));
        (tilt, hop, roll) = (tilt - 0.20f * _back, 0.06f * _back, 0.10f);
    }
}
