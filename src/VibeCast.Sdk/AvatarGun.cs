using System.Numerics;

namespace VibeCast;

/// <summary>A character with a toy gun that is far too strong for it. Fired into the air it hits nothing on purpose, and aimed it nearly does.</summary>
public sealed partial class Avatar
{
    private const double HoldFor = 1.9;
    private double _gunEnd = -9, _shotAt = -9, _aimEnd = -9, _kickAt = 1e9;
    private float _swing, _swingSpeed, _wild, _back, _drawn, _angle;
    private Vector2 _aim = Vector2.Normalize(new(0.5f, 0.8f));
    private bool _wildly, _loaded;
    private int _side = 1; // The hand with the gun, 1 for the one on the right of the picture.

    /// <summary>It has its gun out.</summary>
    internal bool HasGun { get; private set; }
    /// <summary>The gun is up, so what comes out of it can be shown.</summary>
    internal bool Aims => HasGun && _drawn > 0.75f;
    /// <summary>The shot has yet to leave. That is once arm and gun point where it goes.</summary>
    internal bool Loaded => _loaded;
    /// <summary>It holds the gun at something, and not just anywhere into the air.</summary>
    internal bool AimsAt => !_wildly && (_loaded || HasGun);
    /// <summary>How far it is turned away from whoever looks at it, as in <see cref="AvatarShot"/>. What it points at is meant as they see it.</summary>
    internal float Looked;

    /// <summary>Fires once. Since version 23.</summary>
    /// <param name="at">Which way, as somebody sees it who looks at it: right and up are more than 0. Null for anywhere into the air.</param>
    public void Shoot(Vector2? at)
    {
        _gunEnd = _now + HoldFor;
        _wildly = at is null;
        Toward(at ?? IntoTheAir(_random));
        // The more shots follow each other, the less it knows where they go.
        _wild = Math.Min(1, _now - _shotAt < 0.9 ? _wild + 0.16f : 0.35f);
        (_shotAt, _loaded) = (_now, true);
    }

    /// <summary>Holds the gun this way for a moment without firing. Has to be said again and again while somebody aims. Since version 23.</summary>
    public void Point(Vector2 way)
    {
        Toward(way);
        (_aimEnd, _wildly) = (_now + 0.6, false);
    }

    /// <summary>The way it points from now on, if it has its gun out.</summary>
    internal void Toward(Vector2 way) { if (way.LengthSquared() > 0.001f) _aim = Vector2.Normalize(way); }

    /// <summary>Some way up, past its own head.</summary>
    internal static Vector2 IntoTheAir(Random random) { var angle = 0.42f + 0.88f * random.NextSingle(); return new(MathF.Cos(angle), MathF.Sin(angle)); }

    /// <summary>To the right, up and out of the picture, for whoever looks at it.</summary>
    private (Vector3 Right, Vector3 Up, Vector3 Out) Seen()
    {
        var (sin, cos, down, level) = (MathF.Sin(Looked), MathF.Cos(Looked), MathF.Sin(AvatarPainter.Down), MathF.Cos(AvatarPainter.Down));
        return (V(cos, 0, -sin), V(-sin * down, level, -cos * down), V(sin * level, down, cos * level));
    }

    private Vector3 GunWay
    {
        get
        {
            var (right, up, away) = Seen();
            var angle = _angle + _swing * _side;
            return Vector3.Normalize(right * MathF.Cos(angle) + up * MathF.Sin(angle) + away * 0.10f);
        }
    }

    /// <summary>Its shoulder, from where the arm goes the same way as the gun.</summary>
    internal Vector3 GunArm => Vector3.Transform(AvatarCast.Shoulder with { X = _side * AvatarCast.Shoulder.X }, ChestNow());
    /// <summary>Where the barrel begins, right behind its end.</summary>
    internal static readonly Vector3 GunStart = AvatarCast.GunEnd with { X = 0 };

    /// <summary>The hand with the gun: from the shoulder straight to where it points, and as far in front of the head as it takes to get past it.</summary>
    private Hand GunHand(Vector3 way)
    {
        const float head = 0.92f, arm = 0.84f;
        var (right, up, away) = Seen();
        var from = GunArm;
        var flat = Vector3.Normalize(way - away * Vector3.Dot(way, away));
        var to = HeadPlace(default) - from;
        var beside = (to - away * Vector3.Dot(to, away) - flat * Math.Max(0, Vector3.Dot(to, flat))).Length();
        var before = Math.Clamp(MathF.Sqrt(Math.Max(0, head * head - beside * beside)) + Vector3.Dot(to, away), 0.30f, 0.78f);
        var reach = MathF.Sqrt(arm * arm - before * before) * (1 - 0.42f * _back);
        var across = right * -Vector3.Dot(flat, up) + up * Vector3.Dot(flat, right);
        return new() { At = from + flat * reach + away * before, Fingers = way, Palm = across * _side - away * 0.2f };
    }

    /// <summary>A mouth as wide open as it goes, which trembles.</summary>
    private Vector4 Screaming => new(-0.15f, 1.12f + 0.16f * MathF.Sin((float)_now * 41), 1.15f, 0.65f);

    private Matrix4x4 GunNow()
    {
        var x = GunWay;
        // Its top is up or towards the middle, in either hand.
        var y = Vector3.Normalize(Vector3.Cross(Seen().Out, x)) * _side;
        var z = Vector3.Cross(x, y);
        return Matrix4x4.CreateScale(1.12f * Math.Max(0.05f, _drawn)) * Basis(x, y, z, _hands[_side > 0 ? 0 : 1].At + x * 0.10f);
    }

    private void Armed(float dt, ref Hand a, ref Hand b, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears)
    {
        var up = _now < _gunEnd || _now < _aimEnd;
        _drawn = To(_drawn, up ? 1 : 0, up ? 26 : 12, dt);
        // Behind its back it would hit nothing, so the other hand takes the gun.
        var fresh = !HasGun;
        if (_aim.X * _side < (fresh ? 0 : -0.25f)) (_side, _drawn, fresh) = (-_side, Math.Min(_drawn, 0.3f), true);
        var off = MathF.IEEERemainder(MathF.Atan2(_aim.Y, _aim.X) - _angle, MathF.Tau);
        _angle += fresh ? off : off * (1 - MathF.Exp(-28 * dt));
        // The kick comes when the shot has left, and never before.
        if (_now >= _kickAt)
        {
            _kickAt = 1e9;
            _back = Math.Min(1.3f, _back + (_wildly ? 0.9f : 0.5f));
            _swingSpeed += _wildly ? 3 + 3 * _wild * _random.NextSingle() : 1.8f;
        }
        _back *= MathF.Exp(-6.5f * dt);
        _swingSpeed += (-_swing * 190 - _swingSpeed * 13) * dt;
        _swing = Math.Clamp(_swing + _swingSpeed * dt, -0.6f, 0.6f);
        HasGun = _drawn > 0.06f;
        if (Whirls) HasGun = false;
        if (!HasGun) return;
        (HasPad, HasMorsel) = (false, false);
        var way = GunWay;
        var since = (float)(_now - _shotAt);
        var hand = GunHand(way);
        if (_loaded && (_drawn > 0.9f && MathF.Abs(off) < 0.05f && MathF.Abs(_swing) < 0.06f && Vector3.Distance(hand.At, _hands[_side > 0 ? 0 : 1].At) < 0.10f || since > 0.45f)) (_loaded, _kickAt) = (false, _now + 0.03);
        ref var other = ref (_side > 0 ? ref b : ref a);
        (_side > 0 ? ref a : ref b) = hand;
        if (_now >= _gunEnd && _now >= _aimEnd) return;
        var screams = since < 1.15f;
        if (_wildly)
        {
            // Each shot throws it back into its chair, and it screams all the while.
            var kicked = since < 0.28f && _wild < 0.75f;
            eyes = kicked ? (Eye.Tight, Eye.Tight) : _wild > 0.75f ? (Eye.Star, Eye.Star) : since < 0.9f ? (Eye.Open, Eye.Open) : (Eye.Happy, Eye.Happy);
            (size, mouth, jaw) = (kicked ? 1 : 1.36f, screams ? Screaming : new(0.9f, 0.9f, 1.25f, 0.25f), screams ? 1 : 0.9f);
            brows = new(kicked ? -0.2f : 0.9f, kicked ? 0.8f : -0.2f, 1, 0);
            (tilt, lean, roll) = (-0.34f * _back, lean - way.X * 0.30f * _back + 0.05f * MathF.Sin((float)_now * 17) * _wild, 0.32f * _swing * _side);
            (pitch, yaw, gaze, ears) = (-0.10f - 0.24f * _back, 0.35f * way.X, new(way.X, 0.6f), kicked ? -1 : 1);
            hop = 0.16f * _back + 0.05f * _wild * MathF.Abs(MathF.Sin((float)_now * 14));
            other = new() { At = V(-0.86f * _side, 1.10f + 0.34f * MathF.Sin((float)_now * 19), 0.36f), Fingers = V(-0.6f * _side, 0.9f, 0.1f), Palm = V(0.2f * _side, 0, 1) };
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
