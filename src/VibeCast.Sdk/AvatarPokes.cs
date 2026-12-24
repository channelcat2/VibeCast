using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What a character does to another one, and how that one takes it, see <see cref="Pokes"/>.</summary>
public sealed partial class Avatar
{
    /// <summary>The toy hammer among <see cref="AvatarThings"/>, which belongs to no emoji.</summary>
    internal const string Hammer = "hammer";

    private string _poke = "";
    private int _pokeSide = 1;

    /// <summary>It is busy with somebody beside it.</summary>
    internal bool Poking => _now < _moodEnd && _mood is (Mood.Does or Mood.Gets);

    /// <summary>It does this to somebody at that side: 1 is to the right of the picture, and -1 to the left. Done again meanwhile, it begins anew.</summary>
    internal void Does(PokeKind kind, int side)
    {
        if (kind.Id == Pokes.Bonk) AvatarThings.Of(Hammer); // Made while it goes there.
        (_poke, _pokeSide, _mood, _moodStart, _moodEnd) = (kind.Id, side < 0 ? -1 : 1, Mood.Does, _now, _now + kind.Seconds);
    }

    /// <summary>Somebody at that side did this to it just now.</summary>
    internal void Gets(PokeKind kind, int side) =>
        (_poke, _pokeSide, _mood, _moodStart, _moodEnd) = (kind.Id, side < 0 ? -1 : 1, Mood.Gets, _now, _now + (kind.Id switch { Pokes.HighFive => 1.2, Pokes.Tickle or Pokes.Hug or Pokes.Bonk => 2.4, _ => 2.0 }));

    /// <summary>Somebody beside it shoots wildly about, so it takes cover for a moment. Unless it is busy.</summary>
    internal void Cower()
    {
        if (_now < _moodEnd || HasGun) return;
        (_poke, _pokeSide, _mood, _moodStart, _moodEnd) = (Cowers, 1, Mood.Gets, _now, _now + 1.1 + 0.5 * _random.NextDouble());
    }
    private const string Cowers = "cowers";

    private void Among(Mood mood, float s, ref Hand a, ref Hand b, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears, ref float blush)
    {
        float side = _pokeSide;
        ref var near = ref side > 0 ? ref a : ref b;
        ref var far = ref side > 0 ? ref b : ref a;
        HasMorsel = false;
        if (mood == Mood.Gets) { Takes(s, side, ref near, ref far, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref ears, ref blush); return; }

        var kind = Pokes.Of(_poke);
        if (kind is null) return;
        var hit = (float)kind.Hits;
        var left = (float)kind.Seconds - s;
        // It looks at whoever it is about.
        (yaw, pitch, gaze, roll, tilt, lean) = (side * 0.75f, 0, new(side * 0.6f, 0), 0, 0, side * 0.08f);
        eyes = (Eye.Open, Eye.Open);
        switch (kind.Id)
        {
            case Pokes.Slap:
                if (s < hit - 0.13f)
                {
                    // Far back with the arm first.
                    var back = Over(s, 0.25f, 0.65f);
                    near = new() { At = V(side * 0.75f, 0.70f + 0.75f * back, 0.35f - 0.35f * back), Fingers = V(side * 0.2f, 1, 0), Palm = V(side, 0, 0.3f) };
                    (brows, mouth, lean) = (new(-0.4f, 1.1f, 1, 0), new(0.5f, 0, 0.8f, 0), -side * 0.16f * back);
                }
                else if (s < hit + 0.40f)
                {
                    var through = Over(s, hit - 0.13f, hit + 0.12f);
                    near = new() { At = V(side * 1.32f, 1.36f - 0.18f * through, 0.10f + 0.70f * through), Fingers = V(side, 0.35f, 0.4f * through), Palm = V(-side * 0.3f, 0, 1) };
                    (brows, mouth, jaw, lean, hop) = (new(-0.5f, 1.2f, 1, 0), new(0.6f, 0.6f, 1.1f, 0), 0.5f, side * 0.26f, 0.05f);
                }
                else
                {
                    // Dusts its hands off.
                    var clap = MathF.Sin(s * 22);
                    near = new() { At = V(side * 0.12f, 0.88f + 0.07f * clap, 0.66f), Fingers = V(-side * 0.2f, 0.9f, 0.4f), Palm = V(-side, 0, 0) };
                    far = new() { At = V(-side * 0.12f, 0.88f - 0.07f * clap, 0.66f), Fingers = V(side * 0.2f, 0.9f, 0.4f), Palm = V(side, 0, 0) };
                    (eyes, mouth, yaw, brows) = ((Eye.Happy, Eye.Happy), new(1, 0, 1, 0), side * 0.25f, new(0.3f, 0.5f, 1, 0));
                }
                break;
            case Pokes.Bonk:
            {
                Thing = Hammer;
                HasCup = false;
                _thingSize = Math.Clamp(Math.Min(s / 0.2f, left / 0.2f), 0.01f, 1);
                var up = Over(s, 0.2f, 0.75f) * (1 - Over(s, hit - 0.12f, hit));
                var down = Over(s, hit - 0.12f, hit) * (1 - Over(s, hit + 0.5f, hit + 0.9f));
                var bounce = s > hit ? 0.16f * MathF.Abs(MathF.Sin((s - hit) * 13)) * MathF.Exp(-(s - hit) * 5) : 0;
                var at = V(side * (0.62f + 0.34f * up + 0.35f * down), 0.80f + 0.72f * up + 0.62f * down + bounce, 0.50f);
                var way = Vector3.Normalize(V(side * (0.12f * up + 1.0f * down + 0.05f), 1 - 0.72f * down + bounce, 0.05f));
                (_thingAt, _thingUp) = (To(_thingAt, at, 24, _pokeStep), Vector3.Normalize(To(_thingUp, way, 24, _pokeStep) + V(0, 0.0001f, 0)));
                var place = Held(_thingAt, _thingUp, Vector3.UnitZ);
                for (var i = 1; i < 4; i++) _thing[i] = Gone;
                _thing[0] = Matrix4x4.CreateScale(_thingSize) * place;
                ThingEnd = Vector3.Transform(V(0, 0.62f, 0), place);
                near = new() { At = _thingAt - V(0, 0, 0.12f), Fingers = V(-side * 0.5f, 0.2f, 0.8f), Palm = V(-side * 0.7f, 0, 0.5f) };
                far = new() { At = _thingAt - _thingUp * 0.20f - V(0, 0, 0.12f), Fingers = V(side * 0.5f, 0.2f, 0.8f), Palm = V(side * 0.7f, 0, 0.5f) };
                (brows, mouth, jaw) = s < hit ? (V4(-0.3f, 1, 1, 0), V4(0.8f, 0.1f, 1, 0), 0.1f) : (V4(0.6f, 0, 1, 0), V4(1, 0.6f, 1.2f, 0), 0.5f);
                if (s > hit + 0.1f) eyes = (Eye.Happy, Eye.Happy);
                (hop, lean) = (0.14f * up, side * 0.16f * down);
                break;
            }
            case Pokes.Tickle:
            {
                var on = Over(s, 0.35f, 0.7f) * Over(left, 0.2f, 0.5f);
                Hand Fidgets(float later, float high) => new() { At = V(side * (0.5f + 0.72f * on) + 0.05f * MathF.Sin(s * 23 + later), high + 0.10f * MathF.Sin(s * 19 + later), 0.58f), Fingers = V(side, 0.35f * MathF.Sin(s * 27 + later), 0.2f), Palm = V(0, -0.4f, 1) };
                (near, far) = (Fidgets(0, 0.92f), Fidgets(2.2f, 0.62f));
                (eyes, mouth, jaw, lean, brows) = ((Eye.Happy, Eye.Happy), new(1, 0.5f, 1.2f, 0), 0.4f + 0.3f * MathF.Sin(s * 14), side * (0.12f + 0.12f * on), new(0.5f, 0.6f, 1, 0));
                break;
            }
            case Pokes.HighFive:
            {
                var up = Over(s, 0.2f, 0.6f);
                var hits = Over(s, hit - 0.12f, hit) * (1 - Over(s, hit + 0.15f, hit + 0.4f));
                yaw = side * 0.45f;
                near = new() { At = V(side * (1.02f + 0.26f * hits), 0.75f + 0.88f * up, 0.45f), Fingers = V(0.1f * side, 1, 0), Palm = V(side, 0, 0.35f) };
                (eyes, mouth, jaw, hop, blush) = (s > hit ? (Eye.Happy, Eye.Happy) : (Eye.Open, Eye.Open), new(1, 0.6f, 1.2f, 0), 0.5f, 0.16f * hits, 0.4f);
                break;
            }
            case Pokes.Hug:
            {
                var on = Over(s, 0.45f, hit) * Over(left, 0.15f, 0.6f);
                var rocks = MathF.Sin(s * 4.5f) * on;
                near = new() { At = V(side * (0.75f + 0.55f * on), 0.95f, 0.60f - 0.05f * on), Fingers = V(side * on + 0.01f, 0.25f, 1 - 0.7f * on), Palm = V(side * (1 - on), 0, -on - 0.05f) };
                far = new() { At = V(side * (-0.75f + 1.75f * on), 0.72f, 0.72f), Fingers = V(side * on + 0.01f, 0.1f, 1 - 0.9f * on), Palm = V(side * (1 - on), 0, -on - 0.05f) };
                (eyes, mouth, blush, lean, roll) = (on > 0.4f ? (Eye.Happy, Eye.Happy) : (Eye.Open, Eye.Open), new(1, 0, 1.1f, 0), 1, side * 0.24f * on + 0.05f * rocks, -side * 0.18f * on);
                break;
            }
            case Pokes.Kiss:
                if (s < 0.55f)
                {
                    near = new() { At = MouthPlace + V(side * 0.05f, -0.22f, 0.16f), Fingers = V(-side * 0.1f, 1, 0), Palm = V(0, 0, -1) };
                    (eyes, mouth, blush) = ((Eye.Asleep, Eye.Asleep), new(0.1f, 0.1f, 0.35f, 1), 0.8f);
                }
                else
                {
                    var goes = Over(s, 0.55f, 0.8f);
                    near = new() { At = V(side * (0.35f + 0.55f * goes), 1.12f, 0.80f), Fingers = V(side, 0.2f, 0.5f), Palm = V(0, 1, 0.1f) };
                    (eyes, mouth, blush, lean) = (s < 1.2f ? (Eye.Open, Eye.Asleep) : (Eye.Happy, Eye.Happy), s < 1 ? V4(0, 0.15f, 0.4f, 1) : V4(1, 0, 1, 0), 1, side * 0.14f * goes);
                }
                break;
            default:
            {
                // Throws overarm.
                var back = 1 - Over(s, 0.18f, 0.34f);
                var after = Over(s, 0.6f, 1.0f);
                near = new() { At = V(side * (1.28f - 0.30f * back - 0.40f * after), 1.22f + 0.42f * back - 0.45f * after, 0.70f - 0.65f * back), Fingers = V(side * (1 - back) + 0.01f, 0.4f + 0.6f * back, 0.4f), Palm = V(side * 0.4f, -0.6f * (1 - back), 0.6f) };
                far = new() { At = V(-side * 0.55f, 0.62f + 0.20f * back, 0.52f), Fingers = V(side * 0.4f, 0.2f, 0.8f), Palm = V(0, -1, 0) };
                (lean, hop, mouth, jaw) = (side * (0.20f - 0.38f * back) * (1 - after), 0.06f * (1 - back) * (1 - after), new(1, 0.45f, 1.1f, 0), 0.35f);
                if (s > 0.8f) (eyes, blush) = ((Eye.Happy, Eye.Happy), kind.Id == Pokes.Rose ? 1 : 0.4f);
                else brows = new(-0.2f, 0.9f, 1, 0);
                break;
            }
        }
    }
    private float _pokeStep;

    private void Takes(float s, float side, ref Hand near, ref Hand far, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears, ref float blush)
    {
        (pitch, roll, tilt, lean) = (0, 0, 0, 0);
        // Away from where it came, and back again with a wobble.
        var kick = MathF.Exp(-s * 4.2f) * MathF.Cos(s * 9);
        void Knocked(float hard, ref float yaw, ref float roll, ref float lean, ref float ears) => (yaw, roll, lean, ears) = (-side * 0.85f * hard * kick, side * 0.42f * hard * kick, -side * 0.30f * hard * kick, -0.8f * hard);
        // Both hands over the face, and off with it.
        void Wipes(float from, float to, ref Hand near, ref Hand far)
        {
            if (s < from || s > to) return;
            var w = MathF.Sin((s - from) * 15);
            near = new() { At = HeadPlace(V(side * (0.26f + 0.10f * w), -0.12f, 0.92f)), Fingers = V(-side * 0.3f, 1, -0.1f), Palm = V(0, 0, -1) };
            far = new() { At = HeadPlace(V(-side * (0.26f - 0.10f * w), -0.16f, 0.92f)), Fingers = V(side * 0.3f, 1, -0.1f), Palm = V(0, 0, -1) };
        }
        switch (_poke)
        {
            case Pokes.Slap:
                Knocked(1.25f, ref yaw, ref roll, ref lean, ref ears);
                (eyes, size, mouth, jaw, brows, blush) = s < 0.32f ? ((Eye.Tight, Eye.Tight), 1f, V4(-0.4f, 0.7f, 1.1f, 0.3f), 0.8f, V4(-0.3f, 0.6f, 1, 0), 1f) : ((Eye.Open, Eye.Open), 1.35f, V4(-0.5f, 0.25f, 0.5f, 1), 0.2f, V4(0.9f, -0.7f, 1, 0), 1f);
                if (s > 0.30f) { near = Cheek((int)side); (yaw, gaze) = (yaw + side * 0.35f * Over(s, 0.6f, 0.9f), new(side * 0.6f, 0)); }
                break;
            case Pokes.Bonk:
            {
                // Down into the chair, and up again, with stars around it.
                var dizzy = Over(s, 0.25f, 0.5f) * (1 - Over(s, 1.8f, 2.3f));
                (hop, tilt) = (-0.20f * MathF.Exp(-s * 5) * MathF.Cos(s * 13), 0.10f * MathF.Exp(-s * 5));
                (eyes, size, mouth, jaw, brows) = s < 0.28f ? ((Eye.Tight, Eye.Tight), 1f, V4(-0.2f, 0.5f, 1, 0), 0.5f, V4(-0.4f, 0, 1, 0)) : ((Eye.Open, Eye.Open), 1.2f, V4(0.2f, 0.3f, 0.6f, 0.6f), 0.3f, V4(0.7f, -0.5f, 0.8f, 0));
                (gaze, roll, lean, yaw, ears) = (new(0.9f * MathF.Sin(s * 11) * dizzy, 0.6f * MathF.Cos(s * 11) * dizzy), 0.24f * MathF.Sin(s * 5.5f) * dizzy, 0.12f * MathF.Sin(s * 5.5f + 1) * dizzy, 0, -1);
                break;
            }
            case Pokes.Tickle:
            {
                var w = MathF.Sin(s * 19) * Over(2.4f - s, 0, 0.5f);
                (eyes, mouth, jaw, blush) = ((Eye.Tight, Eye.Tight), new(1, 0.85f + 0.12f * w, 1.25f, 0), 0.8f + 0.2f * w, 1);
                (lean, roll, tilt, hop, pitch, yaw) = (-side * 0.14f + 0.12f * w, 0.12f * MathF.Sin(s * 13), -0.10f, 0.05f * MathF.Abs(w), -0.14f, 0);
                near = new() { At = V(side * (0.55f + 0.08f * w), 0.72f, 0.45f), Fingers = V(-side * 0.6f, 0.3f, 0.7f), Palm = V(-side, 0, 0) };
                far = new() { At = V(-side * (0.72f + 0.08f * w), 1.10f + 0.20f * w, 0.35f), Fingers = V(-side * 0.3f, 1, 0.2f), Palm = V(0, 0, 1) };
                ears = w;
                break;
            }
            case Cowers:
            {
                var peeks = Over(s, 0.75f, 0.95f);
                var shakes = MathF.Sin(s * 48) * (1 - peeks);
                (hop, tilt, pitch, yaw) = (-0.26f + 0.12f * peeks, 0.16f, 0.30f - 0.25f * peeks, 0);
                (eyes, size, mouth, jaw, brows, ears) = (peeks < 0.5f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Tight), 1.2f, new(-0.5f, 0.12f, 1, 0), 0.1f, new(0.9f, -0.8f, 1, 0), -1);
                roll = 0.03f * shakes;
                near = new() { At = HeadPlace(V(0.44f, 0.52f, 0.48f)), Fingers = V(-0.8f, 0.5f, 0), Palm = V(-0.2f, -1, -0.3f) };
                far = new() { At = HeadPlace(V(-0.44f, 0.52f, 0.48f)), Fingers = V(0.8f, 0.5f, 0), Palm = V(0.2f, -1, -0.3f) };
                break;
            }
            case Pokes.HighFive:
                near = new() { At = V(side * (1.12f - 0.25f * Over(s, 0.35f, 0.8f)), 1.60f - 0.55f * Over(s, 0.35f, 0.8f), 0.45f), Fingers = V(0.1f * side, 1, 0), Palm = V(side, 0, 0.35f) };
                (eyes, mouth, jaw, hop, blush, yaw) = ((Eye.Happy, Eye.Happy), new(1, 0.6f, 1.2f, 0), 0.5f, 0.12f * MathF.Exp(-s * 3), 0.4f, side * 0.4f);
                break;
            case Pokes.Hug:
            {
                var on = 1 - Over(s, 1.6f, 2.2f);
                (eyes, mouth, blush, lean, roll, yaw) = ((Eye.Happy, Eye.Happy), new(1, 0.1f, 1.1f, 0), 1, side * 0.16f * on + 0.05f * MathF.Sin(s * 4.5f), -side * 0.22f * on, side * 0.15f);
                near = new() { At = V(side * 0.42f, 0.95f, 0.66f), Fingers = V(side * 0.7f, 0.5f, 0.2f), Palm = V(0, 0, -1) };
                ears = 0.8f;
                break;
            }
            case Pokes.Kiss or Pokes.Rose:
                (eyes, mouth, blush, roll, hop, yaw) = ((Eye.Heart, Eye.Heart), new(1, 0.25f, 1, 0), 1, 0.12f * MathF.Sin(s * 5), 0.07f * MathF.Abs(MathF.Sin(s * 6)), side * 0.2f);
                if (_poke == Pokes.Kiss) near = Cheek((int)side);
                else near = new() { At = HeadPlace(V(side * 0.30f, -0.52f, 0.86f)), Fingers = V(-side * 0.4f, 0.9f, 0.1f), Palm = V(-side * 0.3f, 0, -1) }; // At its nose.
                ears = 0.8f;
                break;
            case Pokes.Popcorn:
                // Some of it goes right into its mouth.
                Knocked(0.30f, ref yaw, ref roll, ref lean, ref ears);
                (eyes, mouth, jaw, brows) = s < 0.5f ? ((Eye.Tight, Eye.Tight), V4(0.4f, 0.8f, 0.9f, 0.4f), 0.9f, V4(0.5f, 0, 1, 0)) : ((Eye.Happy, Eye.Happy), V4(0.9f, 0.15f + 0.2f * MathF.Abs(MathF.Sin(s * 12)), 0.9f, 0), 0.5f * MathF.Abs(MathF.Sin(s * 12)), V4(0.5f, 0, 0.6f, 0));
                break;
            case Pokes.Pillow:
                Knocked(1.5f, ref yaw, ref roll, ref lean, ref ears);
                (eyes, mouth, jaw) = s < 0.45f ? ((Eye.Tight, Eye.Tight), V4(0, 0.5f, 0.9f, 0.5f), 0.5f) : ((Eye.Happy, Eye.Happy), V4(1, 0.5f, 1.2f, 0), 0.4f + 0.3f * MathF.Sin(s * 14));
                break;
            case Pokes.Duck:
                Knocked(0.55f, ref yaw, ref roll, ref lean, ref ears);
                (eyes, size, mouth, brows, gaze) = s < 0.2f ? ((Eye.Tight, Eye.Tight), 1f, V4(0, 0.1f, 0.5f, 0.5f), V4(0, 0, 1, 0), Vector2.Zero) : ((Eye.Open, Eye.Open), 1.2f, V4(-0.1f, 0.05f, 0.5f, 0.4f), V4(0.7f, 0.3f, 1, 0), new(-side * 0.3f, -0.8f));
                if (s > 0.5f) (roll, pitch) = (side * 0.22f, 0.12f);
                break;
            case Pokes.Snowball or Pokes.Balloon:
            {
                Knocked(0.8f, ref yaw, ref roll, ref lean, ref ears);
                var cold = Over(s, 0.35f, 0.55f);
                var shivers = MathF.Sin(s * 70) * cold;
                (eyes, mouth, jaw, brows) = ((Eye.Tight, Eye.Tight), new(-0.4f, 0.25f, 1.1f, 0), 0.25f + 0.15f * shivers, new(0.2f, -0.8f, 1, 0));
                if (_poke == Pokes.Balloon && s is > 0.5f and < 1.1f) yaw = 0.6f * MathF.Sin(s * 26); // As a wet dog does.
                lean += 0.02f * shivers;
                if (cold > 0) { near = new() { At = V(-side * 0.10f, 0.82f, 0.60f + 0.01f * shivers), Fingers = V(-side, 0.4f, 0), Palm = V(0, 0, -1) }; far = new() { At = V(side * 0.10f, 0.70f, 0.66f + 0.01f * shivers), Fingers = V(side, 0.4f, 0), Palm = V(0, 0, -1) }; }
                break;
            }
            default: // In the face, with whatever is in it.
                Knocked(0.9f, ref yaw, ref roll, ref lean, ref ears);
                (eyes, mouth, jaw, brows) = ((Eye.Tight, Eye.Tight), new(-0.4f, s < 0.4f ? 0.7f : 0.1f, 1, 0), s < 0.4f ? 0.7f : 0, new(-0.3f, 0.5f, 1, 0));
                Wipes(0.5f, 1.35f, ref near, ref far);
                if (s > 1.35f) (eyes, size, mouth, brows) = ((Eye.Open, Eye.Open), 1.15f, new(-0.3f, 0, 0.7f, 0), new(-0.1f, 1.1f, 1, 0));
                break;
        }
    }
}
