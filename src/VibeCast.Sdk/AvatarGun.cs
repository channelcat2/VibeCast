using System.Numerics;

namespace VibeCast;

/// <summary>A character with a toy gun that is far too strong for it. Fired into the air it hits nothing on purpose, and aimed it nearly does.</summary>
public sealed partial class Avatar
{
    private const double HoldFor = 2.3;
    private double _gunEnd = -9, _shotAt = -9, _aimEnd = -9, _kickAt = 1e9;
    private float _swing, _swingSpeed, _wild, _back, _drawn, _angle;
    private Vector2 _aim = Vector2.Normalize(new(0.5f, 0.8f));
    private bool _wildly, _loaded;
    // What the kick of a shot into the air does to it: which of the mishaps, since when, how badly, and what that does to the gun.
    private enum Mishap { Thrown, Flails, Drops, Lifted, Spins }
    private Mishap _mishap;
    private double _mishapAt = -9;
    private float _hard = 1, _flail, _spin;
    private Vector3 _toss;
    private int _side = 1; // The hand with the gun, 1 for the one on the right of the picture.

    /// <summary>It has its gun out.</summary>
    internal bool HasGun { get; private set; }
    /// <summary>What it has out is a laser pointer and no gun. It is held and turned the same way.</summary>
    internal bool HasLaser { get; private set; }
    private bool _lit;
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
        (_shotAt, _loaded, HasLaser) = (_now, true, false);
    }

    /// <summary>Holds the gun this way for a moment without firing. Has to be said again and again while somebody aims. Since version 23.</summary>
    public void Point(Vector2 way)
    {
        Toward(way);
        (_aimEnd, _wildly, HasLaser) = (_now + 0.6, false, false);
    }

    /// <summary>Holds a laser pointer this way for a moment, as <see cref="Point"/> does with the gun.</summary>
    /// <param name="lit">It shines.</param>
    internal void Shine(Vector2 way, bool lit)
    {
        Point(way);
        // No kick or shot of a gun it had a moment ago.
        (HasLaser, _lit, _loaded, _kickAt, _gunEnd) = (true, lit, false, 1e9, -9);
    }

    /// <summary>The way it points from now on, if it has its gun out.</summary>
    internal void Toward(Vector2 way) { if (way.LengthSquared() > 0.001f) _aim = Vector2.Normalize(way); }

    /// <summary>Anywhere but down, and now and then past its own head to the other side.</summary>
    internal static Vector2 IntoTheAir(Random random) { var angle = random.Next(4) > 0 ? 0.10f + 1.35f * random.NextSingle() : 1.45f + 1.45f * random.NextSingle(); return new(MathF.Cos(angle), MathF.Sin(angle)); }

    /// <summary>To the right, up and out of the picture, for whoever looks at it.</summary>
    private (Vector3 Right, Vector3 Up, Vector3 Out) Seen()
    {
        var (sin, cos, down, level) = (MathF.Sin(Looked), MathF.Cos(Looked), MathF.Sin(AvatarPainter.Down), MathF.Cos(AvatarPainter.Down));
        return (V(cos, 0, -sin), V(-sin * down, level, -cos * down), V(sin * level, down, cos * level));
    }

    private Vector3 GunWay => Way(_angle + (_swing + _flail) * _side);

    private Vector3 Way(float angle)
    {
        var (right, up, away) = Seen();
        return Vector3.Normalize(right * MathF.Cos(angle) + up * MathF.Sin(angle) + away * 0.10f);
    }

    /// <summary>Its shoulder, from where the arm goes the same way as the gun.</summary>
    internal Vector3 GunArm => Vector3.Transform(AvatarCast.Shoulder with { X = _side * AvatarCast.Shoulder.X }, ChestNow());
    /// <summary>Where the barrel begins, right behind its end.</summary>
    internal Vector3 BarrelStart => BarrelEnd with { X = 0 };
    internal Vector3 BarrelEnd => HasLaser ? AvatarCast.LaserEnd : AvatarCast.GunEnd;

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
        var x = Way(_angle + (_swing + _flail + _spin) * _side);
        // Its top is up or towards the middle, in either hand.
        var y = Vector3.Normalize(Vector3.Cross(Seen().Out, x)) * _side;
        var z = Vector3.Cross(x, y);
        return Matrix4x4.CreateScale(1.12f * Math.Max(0.05f, _drawn)) * Basis(x, y, z, _hands[_side > 0 ? 0 : 1].At + x * 0.10f + _toss);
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
            if (_wildly)
            {
                // Never the same twice in a row.
                (_mishap, _mishapAt) = ((Mishap)(((int)_mishap + 1 + _random.Next(4)) % 5), _now);
                _hard = (0.85f + 0.35f * _random.NextSingle()) * (_random.Next(2) == 0 ? -1 : 1);
            }
        }
        _back *= MathF.Exp(-6.5f * dt);
        _swingSpeed += (-_swing * 190 - _swingSpeed * 13) * dt;
        _swing = Math.Clamp(_swing + _swingSpeed * dt, -0.6f, 0.6f);
        (_flail, _spin, _toss) = (0, 0, default);
        var fit = (float)(_now - _mishapAt);
        if (_wildly && fit < 1.5f) Struggles(fit);
        HasGun = _drawn > 0.06f;
        if (Whirls) HasGun = false;
        if (!HasGun) return;
        (HasPad, HasMorsel) = (false, false);
        var way = GunWay;
        var since = (float)(_now - _shotAt);
        var hand = GunHand(way);
        // Into the air it goes off as soon as it is out, wherever it points by then.
        if (_loaded && (_wildly ? _drawn > 0.88f && since > 0.05f : _drawn > 0.9f && MathF.Abs(off) < 0.05f && MathF.Abs(_swing) < 0.06f && Vector3.Distance(hand.At, _hands[_side > 0 ? 0 : 1].At) < 0.10f || since > 0.45f)) (_loaded, _kickAt) = (false, _now + 0.03);
        ref var other = ref (_side > 0 ? ref b : ref a);
        (_side > 0 ? ref a : ref b) = hand;
        if (_now >= _gunEnd && _now >= _aimEnd) return;
        var screams = since < 1.15f;
        if (_wildly)
        {
            Wild(fit, way, since, ref (_side > 0 ? ref a : ref b), ref other, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref ears);
            return;
        }
        if (HasLaser)
        {
            // Quite the lecturer, and pleased with it.
            (eyes, size, brows) = ((Eye.Open, Eye.Open), _lit ? 1.12f : 1.04f, new(0.3f, 0.1f, 1, 0));
            (mouth, jaw) = (_lit ? new(1, 0.45f, 1.1f, 0) : new(0.8f, 0.05f, 0.9f, 0), _lit ? 0.4f : 0.05f);
            (yaw, pitch, gaze, roll, ears) = (way.X * 0.5f, -way.Y * 0.30f, new(way.X * 0.8f, way.Y * 0.8f), 0.06f, 0.6f);
            return;
        }
        // One eye closed, and the mouth wide open once it fires.
        eyes = since < 0.12f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Tight);
        (mouth, brows, size) = (screams ? Screaming : new(0.35f, 0.08f, 0.6f, 0), new(-0.2f, 0.7f, 1, 0), 1.08f);
        if (screams) jaw = 1;
        (yaw, pitch, gaze) = (way.X * 0.5f, -way.Y * 0.30f - 0.10f * _back, new(way.X * 0.6f, way.Y * 0.6f));
        (tilt, hop, roll) = (tilt - 0.20f * _back, 0.06f * _back, 0.10f);
    }

    /// <summary>What the gun does while its owner tries to keep hold of it.</summary>
    private void Struggles(float s)
    {
        var (hard, calms) = (MathF.Abs(_hard), MathF.Exp(-s * 2.4f) * Over(1.5f - s, 0, 0.4f));
        switch (_mishap)
        {
            case Mishap.Thrown: _flail = 1.5f * hard * MathF.Exp(-s * 5) * MathF.Cos(s * 5) * Over(s, 0, 0.06f); break;
            case Mishap.Flails: _flail = 1.9f * _hard * MathF.Sin(s * 13) * calms; break;
            case Mishap.Drops:
                // Up it goes, around and around, and with luck it comes down again.
                var flies = Math.Clamp((s - 0.05f) / 0.85f, 0, 1);
                (_toss, _spin) = (Seen().Up * (3.6f * hard * flies * (1 - flies)) + Seen().Right * (0.35f * _hard * MathF.Sin(flies * MathF.PI)), MathF.Tau * (hard > 1 ? 3 : 2) * flies);
                if (s > 0.9f) _flail = 0.5f * MathF.Sin(s * 30) * MathF.Exp(-(s - 0.9f) * 7);
                break;
            case Mishap.Lifted: _flail = 0.35f * MathF.Sin(s * 21) * calms; break;
            case Mishap.Spins: var round = Over(s, 0, 0.95f); _flail = MathF.Tau * (_hard > 0 ? 2 : -2) * round; break;
        }
    }

    private void Wild(float s, Vector3 way, float since, ref Hand gun, ref Hand other, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears)
    {
        var (t, side, hard) = ((float)_now, (float)_side, MathF.Abs(_hard));
        // Before it goes off, it is quite sure of itself.
        (eyes, size, mouth, jaw, brows) = ((Eye.Open, Eye.Open), 1.1f, new(1, 0.1f, 1, 0), 0.1f, new(-0.2f, 0.9f, 1, 0));
        (yaw, pitch, gaze) = (0.35f * way.X, -0.10f, new(way.X, 0.6f));
        other = new() { At = V(-0.86f * side, 1.10f + 0.10f * MathF.Sin(t * 19), 0.36f), Fingers = V(-0.6f * side, 0.9f, 0.1f), Palm = V(0.2f * side, 0, 1) };
        if (_loaded || s > 1.5f && since > 1.2f)
        {
            if (!_loaded) (eyes, mouth, jaw, brows, ears) = ((Eye.Happy, Eye.Happy), new(1, 0.7f, 1.3f, 0), 0.7f, new(0.6f, 0, 1, 0), 0.8f); // Again!
            return;
        }
        var kicked = s < 0.16f;
        var calms = Over(1.4f - s, 0, 0.6f);
        (eyes, size, mouth, jaw) = (kicked ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open), kicked ? 1 : 1.45f, Screaming, 1);
        (brows, ears) = (kicked ? new(-0.2f, 0.8f, 1, 0) : new(1, -0.5f, 1, 0), kicked ? -1 : 1);
        // Holds on with both hands.
        Hand Both(in Hand first) => new() { At = first.At + way * 0.16f - V(0, 0.16f, -0.04f), Fingers = way + V(0, 0.2f, 0), Palm = V(side * 0.6f, 0, 0.5f) };
        switch (_mishap)
        {
            case Mishap.Thrown:
            {
                var away = MathF.Exp(-s * 2.6f) * calms;
                (tilt, lean, hop) = (-0.85f * hard * away, -way.X * 0.5f * away, 0.42f * MathF.Exp(-s * 5) - 0.16f * away);
                (pitch, roll) = (-0.5f * away, 0.3f * _hard * MathF.Sin(s * 12) * away);
                other = new() { At = V(-1.0f * side, 1.35f + 0.25f * MathF.Sin(s * 24), 0.3f), Fingers = V(-0.5f * side, 1, 0), Palm = V(0, 0, 1) };
                break;
            }
            case Mishap.Flails:
            {
                var w = MathF.Sin(s * 13 - 0.7f) * calms;
                (lean, roll, yaw) = (-0.48f * _hard * w * side, 0.45f * _hard * w * side, 0.8f * _hard * MathF.Sin(s * 13) * calms * side);
                hop = 0.16f * MathF.Abs(MathF.Sin(s * 13)) * calms;
                var round = s * 24 * side;
                other = new() { At = V(-0.80f * side + 0.34f * MathF.Cos(round), 1.10f + 0.40f * MathF.Sin(round), 0.42f), Fingers = V(-0.4f * side, 1, 0), Palm = V(0, 0, 1) };
                break;
            }
            case Mishap.Drops:
                if (s < 0.9f)
                {
                    // Both hands grab at it, one after the other, and none gets it.
                    Hand Grabs(float at, float later) => new() { At = V(at, 1.42f + 0.24f * MathF.Sin(s * 26 + later), 0.55f), Fingers = V(-at * 0.2f, 1, 0.1f), Palm = V(-at, 0, 0.6f) };
                    var under = gun;
                    other = Grabs(-0.62f * side, 2.4f);
                    // The hand with the gun stays where it is for the gun, which is that much higher.
                    gun = under with { At = under.At + V(0, 0.10f * MathF.Sin(s * 26), 0) };
                    (pitch, gaze, tilt, yaw) = (-0.55f, new(0.2f * side, 1), -0.16f, 0.25f * side);
                    lean = 0.20f * MathF.Sin(s * 11) * _hard;
                    hop = 0.10f * MathF.Abs(MathF.Sin(s * 13));
                }
                else
                {
                    // Got it. Phew.
                    other = Both(gun);
                    (eyes, size, mouth, jaw, brows, hop) = ((Eye.Asleep, Eye.Asleep), 1, new(0.4f, 0.35f, 0.6f, 0.6f), 0.3f, new(0.9f, -0.6f, 1, 0), -0.10f);
                }
                break;
            case Mishap.Lifted:
            {
                // It takes its owner along, out of the chair.
                var up = MathF.Sin(MathF.PI * Math.Clamp(s / 0.85f, 0, 1));
                var lands = s > 0.85f ? MathF.Exp(-(s - 0.85f) * 6) * MathF.Cos((s - 0.85f) * 20) : 0;
                (hop, lean, roll) = (0.62f * hard * up - 0.22f * lands, 0.36f * _hard * MathF.Sin(s * 14) * up, -0.30f * _hard * MathF.Sin(s * 14 + 0.6f) * up);
                other = Both(gun);
                (pitch, gaze) = (-0.25f * up, new(0, up > 0.3f ? -0.9f : 0.3f));
                break;
            }
            default:
            {
                var dizzy = Over(s, 0.5f, 0.9f) * calms;
                (yaw, lean) = (0.9f * MathF.Sin(s * 13) * (1 - dizzy) * calms, 0.32f * MathF.Sin(s * 13 + 0.8f) * calms);
                (roll, gaze) = (0.35f * MathF.Sin(s * 9) * calms, new(MathF.Cos(s * 17), MathF.Sin(s * 17)));
                hop = 0.10f * calms;
                break;
            }
        }
    }
}
