using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Emojis that a character acts out with a thing in its hands: it drinks the beer, drops the microphone, and pours one out.</summary>
public sealed partial class Avatar
{
    private EmojiAct? _play;
    private int _cue;
    private Vector3 _thingAt, _thingUp = Vector3.UnitY;
    private float _thingSize;
    private readonly List<string> _happened = [];
    private bool _leftward;

    /// <summary>
    /// It stands at the right edge, so what it acts out goes to the left, into the picture. Everything is thought of as going to the right, and then
    /// mirrored. Counts from the next one on.
    /// </summary>
    internal bool Leftward;
    /// <summary>The thing in its hands is the mirrored one.</summary>
    internal bool ThingMirrored => _leftward && _mood == Mood.Acts;

    /// <summary>The thing it holds, or null.</summary>
    internal string? Thing { get; private set; }
    /// <summary>It can't be seen yet, so it doesn't begin with what it wants to show.</summary>
    internal bool Holds;
    /// <summary>Somebody asks again and again what happened, see <see cref="Happened"/>.</summary>
    internal bool Tells;
    /// <summary>The next one gets to know what happened since the last time: the cues of an <see cref="EmojiAct"/>.</summary>
    internal List<string> Happened() { if (_happened.Count == 0) return Nothing; List<string> all = [.. _happened]; _happened.Clear(); return all; }
    private static readonly List<string> Nothing = [];
    /// <summary>Something comes out of here, or flies from here.</summary>
    internal Vector3 ThingEnd { get; private set; }
    internal Vector3 MouthEnd => MouthPlace + V(0, 0, 0.12f);
    /// <summary>Where the thing and its loose pieces are.</summary>
    private readonly Matrix4x4[] _thing = new Matrix4x4[4];

    private void Play(EmojiAct act)
    {
        // Sent again before it is over: it is already at it.
        if (_mood == Mood.Acts && _now < _moodEnd && _play == act) return;
        (_play, _cue, _thingSize, _leftward) = (act, 0, 0, Leftward);
        _happened.Clear();
        (_mood, _moodStart, _moodEnd) = (Mood.Acts, _now, _now + act.Seconds);
        (_thingAt, _thingUp) = (V(0.45f, 0.55f, 0.5f), Vector3.UnitY);
        AvatarThings.Of(act.Emoji, _leftward); // Made while its hands go there.
    }

    private static Vector4 V4(float x, float y, float z, float w) => new(x, y, z, w);
    private static readonly Matrix4x4 Gone = Matrix4x4.CreateScale(0.0001f);
    /// <summary>From one moment to another, from 0 to 1, softly.</summary>
    private static float Over(float s, float from, float to) => Ease((s - from) / (to - from));

    private static readonly Matrix4x4 Mirror = Matrix4x4.CreateScale(-1, 1, 1);
    private static Hand Mirrored(Hand h) => new() { At = h.At * V(-1, 1, 1), Fingers = h.Fingers * V(-1, 1, 1), Palm = h.Palm * V(-1, 1, 1) };

    private void Acts(float dt, float s, float t, ref Hand a, ref Hand b, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears, ref float tears, ref float blush)
    {
        if (!_leftward) { ActsRight(dt, s, t, ref a, ref b, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref ears, ref tears, ref blush); return; }
        // How it sits now goes in mirrored too, for the thing follows its mouth.
        (_yaw, _roll, _lean) = (-_yaw, -_roll, -_lean);
        Swap(ref a, ref b, ref eyes, ref lean, ref roll, ref yaw, ref gaze);
        ActsRight(dt, s, t, ref a, ref b, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref ears, ref tears, ref blush);
        Swap(ref a, ref b, ref eyes, ref lean, ref roll, ref yaw, ref gaze);
        (_yaw, _roll, _lean) = (-_yaw, -_roll, -_lean);
        for (var i = 0; i < _thing.Length; i++) _thing[i] = Mirror * _thing[i] * Mirror;
        ThingEnd *= V(-1, 1, 1);

        static void Swap(ref Hand a, ref Hand b, ref (Eye A, Eye B) eyes, ref float lean, ref float roll, ref float yaw, ref Vector2 gaze)
        {
            (a, b, eyes) = (Mirrored(b), Mirrored(a), (eyes.B, eyes.A));
            (lean, roll, yaw, gaze.X) = (-lean, -roll, -yaw, -gaze.X);
        }
    }

    private void ActsRight(float dt, float s, float t, ref Hand a, ref Hand b, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears, ref float tears, ref float blush)
    {
        if (_play is not { } play) return;
        Thing = play.Emoji;
        // Where the bucket would be in the way.
        if (play.Emoji is EmojiAct.Drum or EmojiAct.Guitar or EmojiAct.Champagne or EmojiAct.Extinguisher or EmojiAct.Popper) HasCup = false;
        if (Tells) for (; _cue < play.Cues.Count && play.Cues[_cue].At <= s; _cue++) if (_happened.Count < 60) _happened.Add(play.Cues[_cue].What);
        var left = (float)play.Seconds - s;
        _thingSize = Math.Clamp(Math.Min(s / 0.16f, left / 0.16f), 0.01f, 1);

        var m = MouthPlace;
        var (at, up, front) = (V(0.45f, 0.95f, 0.62f), Vector3.UnitY, Vector3.UnitZ);
        var end = V(0, 0.3f, 0);
        // Where its right hand holds the thing, and how, in the space of the thing. Without it the hands go their own way.
        Vector3? grip = V(0.17f, 0, 0);
        var (fingers, palm) = (V(-0.55f, 0.35f, 0.75f), V(-0.8f, 0, -0.5f));
        var quick = 13f;
        var show = true;
        for (var i = 1; i < 4; i++) _thing[i] = Gone;
        Func<Matrix4x4, Matrix4x4>? one = null, two = null, three = null;
        Matrix4x4? alone = null; // Not in a hand.
        (yaw, pitch, gaze) = (yaw * 0.4f, 0, new(0.1f, 0));

        // It sits there small, so what is small in a hand is a little too large.
        var large = play.Emoji switch { EmojiAct.Mic => 1.45f, EmojiAct.Cash or EmojiAct.Cracker => 1.35f, EmojiAct.Can or EmojiAct.Coffee or EmojiAct.Popper => 1.25f, EmojiAct.Beer or EmojiAct.Rose or EmojiAct.Tomato => 1.12f, _ => 1 };

        // Up to the mouth from the side, and higher the emptier it is.
        void Drink(float full, float high, float from, float to, float empty)
        {
            var tip = 0.35f + 1.35f * Math.Clamp((s - from) / (to - from), 0, 1);
            var x = V(-MathF.Sin(tip), MathF.Cos(tip), -0.12f);
            (up, at) = (x, m + V(0.09f, -0.02f, 0.10f) - x * high * large);
        }

        switch (play.Emoji)
        {
            case EmojiAct.Beer:
            {
                (grip, end) = (V(0.36f, 0, 0), V(0, 0.3f, 0));
                var gulp = MathF.Sin(s * 15);
                if (s < 0.9f) { (at, up, eyes, mouth, jaw, hop) = (V(0.50f, 1.34f - 0.06f * MathF.Sin(s * 9), 0.66f), V(-0.12f, 1, 0.05f), (Eye.Happy, Eye.Happy), new(1, 0.6f, 1.15f, 0), 0.6f, 0.06f * MathF.Sin(Math.Min(1, s / 0.5f) * 3.14f)); }
                else if (s < 3.1f)
                {
                    Drink(1, 0.29f, 0.95f, 3.0f, 0);
                    (eyes, mouth, jaw, pitch, tilt) = ((Eye.Asleep, Eye.Asleep), new(0, 0.55f + 0.15f * gulp, 0.6f, 1), 0.5f, -0.10f - 0.24f * Over(s, 1, 3), -0.12f);
                    (hop, blush) = (0.025f * gulp, 0.4f + 0.6f * Over(s, 1, 3));
                }
                else
                {
                    var burp = s is > 3.4f and < 3.95f;
                    (at, up, blush) = (V(0.56f, 0.72f, 0.58f), Vector3.UnitY, 1);
                    (eyes, mouth, jaw) = burp ? ((Eye.Tight, Eye.Tight), V4(0, 1 + 0.1f * MathF.Sin(s * 60), 0.8f, 1f), 1f) : ((Eye.Happy, Eye.Happy), V4(1, 0.25f, 1f, 0f), 0.2f);
                    (pitch, tilt, roll, hop) = (burp ? -0.10f : 0.04f, burp ? 0.12f : 0, 0.10f * MathF.Sin(s * 4), burp ? 0.05f : 0);
                }
                var full = 1 - 0.93f * Over(s, 1.0f, 3.0f);
                one = q => Matrix4x4.CreateScale(1, full, 1) * Matrix4x4.CreateTranslation(0, -0.18f, 0) * q;
                two = q => Matrix4x4.CreateScale(1, 0.4f + 0.6f * full, 1) * Matrix4x4.CreateTranslation(0, -0.18f + 0.44f * full, 0) * q;
                if (s > 1.3f) three = _ => Matrix4x4.CreateScale(1.15f * Over(s, 1.3f, 1.6f)) * Matrix4x4.CreateTranslation(0, AvatarCast.Of(Id).Face.MouthY + 0.10f, Front(AvatarCast.Of(Id).Face.MouthY + 0.10f) + 0.02f) * HeadNow();
                break;
            }
            case EmojiAct.Can:
            {
                (grip, end) = (V(0.17f, -0.03f, 0), V(0, 0.26f, 0));
                b = new() { At = V(-0.30f, 0.62f, 0.52f), Fingers = V(0.6f, 0.2f, 0.7f), Palm = V(0.4f, 0, -1) };
                var crushed = 1 - 0.55f * Over(s, 3.1f, 3.25f);
                if (s < 1.15f)
                {
                    var pull = Over(s, 0.55f, 0.75f);
                    (at, up) = (V(0.10f, 0.86f, 0.78f), V(0, 1, 0.25f));
                    b = new() { At = V(-0.16f, 1.16f + 0.10f * pull, 0.72f - 0.06f * pull), Fingers = V(0.6f, -0.35f, 0.35f), Palm = V(0.2f, -1, 0) };
                    (eyes, mouth, brows, pitch, gaze) = (s > 0.75f ? (Eye.Happy, Eye.Happy) : (Eye.Open, Eye.Open), new(0.6f, s > 0.75f ? 0.5f : 0, 0.9f, 0), new(0.1f, 0.5f, 1, 0), 0.20f, new(0, -0.6f));
                    hop = s is > 0.75f and < 0.95f ? 0.07f : 0;
                }
                else if (s < 2.95f)
                {
                    Drink(1, 0.25f, 1.15f, 2.7f, 0);
                    (eyes, mouth, jaw, pitch, tilt, hop) = ((Eye.Tight, Eye.Tight), new(0, 0.6f + 0.2f * MathF.Sin(s * 18), 0.6f, 1), 0.6f, -0.34f * Over(s, 1.1f, 2.2f), -0.14f, 0.03f * MathF.Sin(s * 18));
                    b = new() { At = V(-0.55f, 0.62f, 0.42f), Fingers = V(0.4f, 0.2f, 0.9f), Palm = V(1, 0, 0) };
                }
                else if (s < 3.55f)
                {
                    (at, up) = (V(0.42f, 1.0f, 0.70f), V(-0.1f, 1, 0));
                    (eyes, mouth, brows, jaw, lean) = ((Eye.Open, Eye.Open), new(-0.2f, 0.5f, 1.1f, 0), new(-0.5f, 1.2f, 1, 0), 0.4f, 0.02f * MathF.Sin(s * 70));
                }
                else
                {
                    // Back over the shoulder, and away with it.
                    var goes = Over(s, 3.92f, 4.02f);
                    (at, up, quick) = (Vector3.Lerp(V(0.80f, 1.42f, -0.10f), V(0.86f, 1.30f, 0.80f), goes), V(0.3f, 1, 0), 22);
                    show = s < 4.0f;
                    (eyes, mouth, brows, lean, tilt) = (s < 4 ? (Eye.Open, Eye.Open) : (Eye.Happy, Eye.Open), new(0.8f, s < 4 ? 0.2f : 0.45f, 1, 0), new(-0.1f, 0.6f, 1, 0), s < 3.95f ? 0.14f : -0.16f, s < 3.95f ? -0.16f : 0.14f);
                    hop = s is > 3.95f and < 4.15f ? 0.08f : 0;
                }
                (size, blush) = (1.05f, 0.5f);
                var squash = crushed;
                if (crushed < 0.99f) alone = Matrix4x4.CreateScale(1 + 0.25f * (1 - crushed), crushed, 1 + 0.25f * (1 - crushed)) * Matrix4x4.CreateRotationZ(0.3f * (1 - crushed));
                one = q => (s > 0.75f ? Matrix4x4.CreateRotationX(-0.9f) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(0, 0.255f, 0) * q;
                break;
            }
            case EmojiAct.Pour:
            {
                (grip, end) = (V(0.16f, -0.08f, 0), V(0, 0.50f, 0));
                var pours = Over(s, 0.55f, 1.0f) * (1 - Over(s, 3.3f, 3.7f));
                (at, up) = (Vector3.Lerp(V(0.40f, 0.80f, 0.70f), V(0.80f, 1.06f, 0.74f), pours), Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, V(1, -0.75f, 0.05f), pours) + V(0.001f, 0, 0)));
                // The other hand on its heart, and it looks after every drop.
                b = new() { At = V(-0.16f, 0.72f, 0.52f), Fingers = V(1, 0.25f, 0.05f), Palm = V(0, 0, -1) };
                (eyes, mouth, brows, tears) = (s is > 2.3f and < 3.3f ? (Eye.Asleep, Eye.Asleep) : (Eye.Open, Eye.Open), new(-0.7f, 0, 0.7f, 0), new(0.5f, -1.1f, 1, 0), Over(s, 1.8f, 2.6f));
                (pitch, yaw, roll, gaze, ears) = (s < 3.8f ? 0.24f : -0.20f, s < 3.8f ? 0.30f : 0, s < 3.8f ? -0.10f : 0, s < 3.8f ? new(0.7f, -0.8f) : new(0, 0.9f), -0.8f);
                fingers = V(-0.8f, 0.1f, 0.5f);
                break;
            }
            case EmojiAct.Champagne:
            {
                (grip, end) = (V(0.10f, 0.26f, 0), V(0, 0.52f, 0));
                b = new() { At = V(-0.20f, 0.68f, 0.72f), Fingers = V(0.8f, 0.1f, 0.4f), Palm = V(0.4f, 0.8f, 0) };
                var shake = s < 1.3f ? MathF.Sin(s * 34) * 0.16f * Over(s, 0.1f, 0.4f) : 0;
                (at, up, quick) = s < 1.35f ? (V(0.10f, 0.82f + shake, 0.80f), V(0.12f, 1, 0.10f), 40) : (V(0.26f, 0.98f + 0.02f * MathF.Sin(s * 50), 0.76f), V(0.42f + 0.22f * MathF.Sin(s * 5), 1, 0.05f), 14);
                if (s < 1.35f) (eyes, mouth, jaw, brows) = ((Eye.Tight, Eye.Tight), new(0.8f, 0.4f, 1.1f, 0), 0.4f, new(-0.3f, 0.9f, 1, 0));
                else (eyes, mouth, jaw, size, blush) = ((Eye.Star, Eye.Star), new(1, 1, 1.25f, 0.1f), 1, 1.3f, 0.9f);
                (hop, roll, ears) = (s < 1.35f ? shake * 0.25f : 0.10f * MathF.Abs(MathF.Sin(s * 7)), 0.08f * MathF.Sin(s * 5), 0.6f);
                if (s < 1.38f) one = q => Matrix4x4.CreateTranslation(0, 0.52f, 0) * q;
                break;
            }
            case EmojiAct.Coffee:
            {
                (grip, end) = (V(0.30f, 0, 0), V(0, 0.2f, 0));
                (at, up) = (V(0.44f, 0.86f, 0.70f), Vector3.UnitY);
                if (s is > 0.35f and < 1.35f)
                {
                    Drink(1, 0.20f, 0.35f, 2.4f, 0);
                    (eyes, mouth, pitch) = ((Eye.Asleep, Eye.Asleep), new(0.2f, 0.3f, 0.5f, 1), -0.06f);
                }
                else if (s is >= 1.35f and < 1.72f) (eyes, size, mouth, brows, blush) = ((Eye.Open, Eye.Open), 1.42f, new(0, 0, 0.5f, 1), new(1, 0, 1, 0), 1); // Both cheeks full.
                else if (s is >= 1.72f and < 2.25f) (eyes, mouth, jaw, tilt, pitch, lean, hop) = ((Eye.Tight, Eye.Tight), new(0, 1.1f, 0.9f, 1), 1, 0.24f, 0.04f, -0.10f, 0.06f);
                else if (s >= 2.25f)
                {
                    var cough = MathF.Max(0, MathF.Sin((s - 2.5f) * 11)) * (s is > 2.5f and < 3.3f ? 1 : 0);
                    (eyes, size, mouth, jaw, brows, pitch, hop, tears) = (cough > 0.3f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open), 1.15f, new(-0.5f, 0.2f + 0.6f * cough, 0.8f, 0.4f), cough, new(0.6f, -0.6f, 1, 0), 0.10f + 0.14f * cough, 0.05f * cough, 0.5f);
                    b = new() { At = V(-0.14f, 0.96f, 0.60f), Fingers = V(0.8f, 0.6f, 0), Palm = V(0, 0.3f, -1) };
                }
                break;
            }
            case EmojiAct.Tomato:
            {
                (grip, end, quick) = (V(0.14f, -0.05f, 0), default, 20);
                var goes = Over(s, 0.72f, 0.84f);
                at = s < 0.35f ? V(0.52f, 1.0f, 0.62f) : Vector3.Lerp(V(0.86f, 1.40f, -0.16f), V(0.74f, 1.20f, 0.92f), goes);
                show = s < 0.80f;
                (eyes, mouth, brows, jaw) = s < 1.3f ? ((Eye.Open, Eye.Tight), V4(-0.4f, 0.35f, 1, 0), V4(-0.6f, 1.4f, 1f, 0f), 0.3f) : ((Eye.Happy, Eye.Happy), V4(1, 0.7f + 0.3f * MathF.Sin(s * 21), 1.2f, 0f), brows, 0.7f);
                (lean, tilt, hop) = (s < 0.72f ? 0.18f : -0.14f, s < 0.72f ? -0.18f : s < 1.3f ? 0.24f : -0.05f, s is > 0.74f and < 0.95f ? 0.09f : s > 1.3f ? 0.04f * MathF.Abs(MathF.Sin(s * 10)) : 0);
                break;
            }
            case EmojiAct.Pie:
            {
                (grip, end, quick) = (V(0.24f, -0.08f, 0.10f), V(0, 0.2f, 0), 20);
                var hit = s >= 1.08f;
                var ready = Over(s, 0.75f, 0.95f) * (1 - Over(s, 0.98f, 1.08f));
                var face = Over(s, 0.98f, 1.08f) * (1 - Over(s, 1.75f, 2.0f));
                (at, up) = (Vector3.Lerp(V(0.10f, 0.72f - 0.06f * ready, 0.86f + 0.10f * ready), m + V(0.0f, 0.12f, 0.22f), face), Vector3.Lerp(V(0, 1, 0.45f), V(0.02f, 0.10f, -1), face));
                front = Vector3.Lerp(Vector3.UnitZ, Vector3.UnitY, face);
                show = s < 1.95f;
                b = new() { At = _thingAt + V(-0.30f, -0.10f, 0.02f), Fingers = V(0.5f, 0.5f, 0.6f), Palm = V(0.6f, 0.5f, -0.3f) };
                if (s > 1.95f) (grip, b) = (null, s < 3.3f ? new() { At = V(-0.50f, 0.98f, 0.62f), Fingers = V(0.4f, 1, 0.1f), Palm = V(0.4f, 0, -1) } : b);
                (eyes, mouth, jaw, size) = !hit ? ((Eye.Heart, Eye.Heart), V4(1, 0.5f, 1.1f, 0f), 0.5f, 1.1f) : s < 2.9f ? ((Eye.Open, Eye.Open), V4(0, 0.12f, 0.6f, 0.5f), 0f, 1.3f) : ((Eye.Happy, Eye.Happy), V4(1, 0.35f + 0.25f * MathF.Sin(s * 14), 1.1f, 0f), 0.5f, 1f);
                (tilt, pitch, hop) = (hit && s < 1.4f ? -0.30f : 0, hit && s < 1.4f ? -0.16f : !hit ? 0.12f : 0, hit && s < 1.3f ? 0.10f : 0);
                if (s > 1.12f && left > 0.15f) one = _ => Matrix4x4.CreateScale(1, 1 + 0.12f * Over(s, 1.8f, 3.6f), 1) * Matrix4x4.CreateTranslation(0, -0.10f - 0.05f * Over(s, 1.8f, 3.6f), Math.Min(Front(-0.12f) - 0.05f, 0.71f)) * HeadNow();
                break;
            }
            case EmojiAct.Rose:
            {
                (grip, end, quick) = (V(0.05f, -0.22f, 0), V(0, 0.4f, 0), 18);
                var beat = (s - 0.3f) % 0.6f;
                var goes = s is > 0.3f and < 2.0f ? Over(beat, 0.22f, 0.34f) * (1 - Over(beat, 0.42f, 0.58f)) : 0;
                (at, up) = (Vector3.Lerp(V(0.40f, 1.04f, 0.62f), V(0.70f, 1.28f, 0.92f), goes), Vector3.Lerp(V(0.1f, 1, 0), V(0.5f, 0.8f, 0.5f), goes));
                if (s > 2.05f) { show = false; grip = null; a = Cheek(1); b = Cheek(-1); }
                (eyes, mouth, blush, roll, lean, hop) = ((Eye.Heart, Eye.Heart), new(1, 0.4f, 1, 0), 1, 0.16f * MathF.Sin(s * 4), 0.05f * MathF.Sin(s * 4), 0.06f * goes);
                break;
            }
            case EmojiAct.Mic:
            {
                (grip, end) = (V(0.09f, -0.12f, 0), V(0, 0, 0));
                (at, up) = s < 0.45f ? (m + V(0.16f, -0.40f, 0.16f), V(-0.25f, 1, -0.05f)) : (V(0.98f, 1.10f, 0.66f), V(0.05f, 1, 0));
                show = s < 1.0f;
                (fingers, palm) = s < 1 ? (V(-0.3f, 0.1f, 1), V(-1, 0, 0)) : (V(0.75f, -0.35f, 0.5f), V(0.2f, -1, 0));
                if (s > 1.7f) { grip = null; a = new() { At = V(0.40f, 0.70f, 0.52f), Fingers = V(-1, 0.25f, 0.1f), Palm = V(0, -0.3f, -1) }; b = new() { At = V(-0.36f, 0.62f, 0.56f), Fingers = V(1, 0.25f, 0.1f), Palm = V(0, -0.3f, -1) }; }
                (eyes, mouth, brows, tilt, roll, pitch) = (s < 0.45f ? (Eye.Tight, Eye.Tight) : (Eye.Happy, Eye.Happy), new(0.85f, s < 0.45f ? 0.8f : 0, 1.1f, 0), new(0.5f, 0.5f, 1, 0), s > 0.5f ? -0.16f : 0.05f, s > 0.5f ? 0.14f : 0, s > 1.7f ? 0.08f * MathF.Sin(s * 6) : -0.10f);
                (jaw, yaw) = (s < 0.45f ? 0.7f : 0, s > 1.7f ? -0.25f : 0.1f);
                break;
            }
            case EmojiAct.Trumpet:
            {
                // Four notes, each sadder, and the last one can't be ended.
                var note = s < 0.4f ? 0 : Math.Min(4, 1 + (int)((s - 0.4f) / 0.5f));
                var sound = s is > 0.4f and < 3.3f && ((s - 0.4f) % 0.5f < 0.40f || note == 4);
                var shake = note == 4 ? 0.05f * MathF.Sin(s * 30) : 0;
                (up, grip, end) = (V(0.72f, -0.06f * note - 0.02f + shake, 0.62f), V(0.0f, 0.0f, 0.12f), V(0, 0.6f, 0));
                (at, quick, front) = (m + V(0.03f, -0.03f, 0.10f) + Vector3.Normalize(up) * 0.52f, 20, V(0, 1, 0));
                (fingers, palm) = (V(-0.6f, 0.4f, 0.4f), V(-0.4f, -0.8f, 0));
                b = new() { At = _thingAt + V(-0.24f, -0.18f, -0.02f), Fingers = V(0.8f, 0.45f, 0.3f), Palm = V(0, 1, 0) };
                (eyes, mouth, blush, brows, pitch) = (sound ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open), new(-0.2f, 0.12f, 0.4f, 1), sound ? 1 : 0.4f, new(0.5f, -1, 1, 0), 0.05f * note - 0.06f);
                (tilt, ears, tears) = (0.03f * note, -0.25f * note, note == 4 ? 0.7f : 0);
                break;
            }
            case EmojiAct.Drum:
            {
                quick = 45;
                // Ba, dum, and the cymbal.
                float Hit(float at) => MathF.Exp(-MathF.Abs(s - at) * 13);
                var (right, last) = (Hit(0.37f), Hit(1.04f));
                var other = Hit(0.62f);
                var drum = V(0, 0.52f, 0.70f);
                var cymbal = V(0.62f, 1.02f, 0.62f);
                (up, at) = last > 0.05f && s > 0.75f ? (Vector3.Normalize(V(0.35f, 0.75f - 1.1f * last, 0.5f)), V(0.42f, 1.20f - 0.14f * last, 0.40f)) : (Vector3.Normalize(V(-0.30f, 0.65f - 1.0f * right, 0.75f)), V(0.36f, 0.84f - 0.10f * right, 0.36f));
                (grip, front, end) = (default(Vector3), V(1, 0, 0), V(0, 0.5f, 0));
                (fingers, palm) = (up, V(-0.3f, -1, 0));
                b = new() { At = V(-0.36f, 0.82f - 0.10f * other, 0.32f), Fingers = V(0.30f, 0.65f - 1.0f * other, 0.75f), Palm = V(0.3f, -1, 0) };
                one = _ => Held(_hands[1].At + _hands[1].Fingers * 0.12f, _hands[1].Fingers, V(1, 0, 0));
                two = _ => Matrix4x4.CreateRotationX(0.35f) * Matrix4x4.CreateTranslation(drum + V(0, _hop * 0.8f, 0));
                three = _ => Matrix4x4.CreateRotationZ(0.35f * last * MathF.Sin(s * 40) - 0.12f) * Matrix4x4.CreateRotationX(0.25f) * Matrix4x4.CreateTranslation(cymbal);
                (eyes, mouth, brows, hop) = (s < 1.2f ? (Eye.Open, Eye.Open) : (Eye.Open, Eye.Tight), new(1, s < 1.2f ? 0.1f : 0.5f, 1.15f, 0), new(0.7f, 0.2f, 1, 0), 0.05f * (right + other + last));
                (roll, gaze, pitch) = (s > 1.2f ? 0.16f : 0, s < 1 ? new(0.1f, -0.5f) : default, s < 1 ? 0.10f : -0.05f);
                break;
            }
            case EmojiAct.Megaphone:
            {
                var loud = s is > 0.45f and < 1.9f;
                up = V(0.70f, 0.14f, 0.70f);
                (at, grip, end, front, quick) = (m + V(0.02f, -0.02f, 0.10f) + Vector3.Normalize(up) * (0.20f + (loud ? 0.02f * MathF.Sin(s * 60) : 0)), V(0, -0.10f, -0.30f), V(0, 0.45f, 0), V(0, 1, 0), 24);
                (fingers, palm) = (V(-0.45f, 0.8f, 0.3f), V(-0.8f, 0, 0));
                b = new() { At = V(-0.72f, 1.16f + 0.12f * MathF.Sin(s * 13), 0.42f), Fingers = V(-0.2f, 1, 0.1f), Palm = V(0.4f, 0, 1) };
                (eyes, mouth, jaw, brows, blush, hop) = (loud ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open), new(0, loud ? 1.1f : 0.2f, 1.1f, 0.5f), loud ? 1 : 0.2f, new(-0.5f, 1.3f, 1, 0), 0.9f, loud ? 0.05f * MathF.Abs(MathF.Sin(s * 13)) : 0);
                (tilt, ears) = (loud ? 0.12f : -0.05f, loud ? 0.9f : 0);
                break;
            }
            case EmojiAct.Cash:
            {
                // The stack lies in one hand, and the other sends one bill after the other away.
                var beat = (s * 5.8f) % 1;
                var on = s is > 0.4f and < 3.2f;
                (at, up, grip, end) = (V(0.24f, 0.98f, 0.80f), V(0.18f, 1, 0.42f), V(0.06f, -0.10f, -0.06f), V(0.28f, 0.10f, 0));
                (fingers, palm) = (V(-0.35f, 0.15f, 1), V(0, 1, 0));
                if (on) b = new() { At = V(-0.26f + 0.62f * beat, 1.14f + 0.10f * MathF.Sin(beat * 3.14f), 0.74f), Fingers = V(0.9f, 0.1f, 0.4f), Palm = V(0, -1, 0) };
                (eyes, mouth, brows, blush) = (s % 1.3f < 0.75f ? (Eye.Star, Eye.Star) : (Eye.Happy, Eye.Happy), new(1, on ? 0.35f : 0.1f, 1.2f, 0), new(0.4f, 0.5f, 1, 0), 0.5f);
                (tilt, roll, lean, hop, size) = (-0.16f, 0.16f * MathF.Sin(s * 5.8f), 0.08f * MathF.Sin(s * 5.8f), 0.05f * MathF.Abs(MathF.Sin(s * 5.8f)), 1.15f);
                var thin = 1 - 0.75f * Over(s, 0.4f, 3.2f);
                one = null;
                alone = Matrix4x4.CreateScale(1, thin, 1);
                break;
            }
            case EmojiAct.Popper:
            {
                (grip, end, quick) = (V(0.05f, -0.10f, 0), V(0, 0.3f, 0), 18);
                var bang = s > 0.75f;
                (at, up) = (V(0.42f, bang && s < 0.95f ? 0.84f : 0.98f, 0.70f), V(0.42f, 1, 0.12f));
                b = new() { At = V(0.18f, bang ? 0.52f : 0.70f, 0.66f), Fingers = V(0.8f, 0.2f, 0.4f), Palm = V(0.4f, 0, -1) };
                (eyes, mouth, jaw, hop) = !bang ? ((Eye.Tight, Eye.Tight), V4(0.5f, 0.1f, 0.9f, 0f), 0f, 0f) : ((Eye.Happy, Eye.Happy), V4(1, 0.9f, 1.25f, 0.1f), 0.8f, 0.10f * MathF.Abs(MathF.Sin(s * 9)));
                if (s > 1.3f) b = new() { At = V(-0.80f, 1.36f + 0.16f * MathF.Sin(s * 18), 0.34f), Fingers = V(-0.4f, 1, 0.1f), Palm = V(0.2f, 0, 1) };
                (roll, ears, blush) = (0.10f * MathF.Sin(s * 9), 0.6f, 0.8f);
                break;
            }
            case EmojiAct.Pizza:
            {
                var bite = s < 0.45f ? -1 : (s - 0.45f) % 0.9f;
                var bites = Math.Min(3, (int)Math.Max(0, (s + 0.1f) / 0.9f));
                var near = s < 3.0f && bite is > 0 and < 0.45f;
                up = V(-0.75f, 0.55f, -0.1f);
                var tip = 0.40f - 0.17f * bites;
                (at, grip, end, front) = (near ? m + V(0.04f, 0.02f, 0.10f) - Vector3.Normalize(up) * (tip + 0.02f) : V(0.42f, 1.02f, 0.72f), V(0, -0.30f, 0), V(0, 0.2f, 0), V(0.35f, 0.5f, 1));
                show = s < 3.45f;
                alone = Matrix4x4.CreateTranslation(0, 0.28f, 0) * Matrix4x4.CreateScale(1, 1 - 0.27f * bites, 1) * Matrix4x4.CreateTranslation(0, -0.28f, 0);
                var chew = MathF.Max(0, MathF.Sin(s * 19));
                (eyes, mouth, jaw, blush) = ((Eye.Happy, Eye.Happy), near && bite < 0.36f ? new(0.4f, 0.9f, 1.1f, 0.4f) : new(0.8f, 0.30f * chew, 0.9f, 0.2f), near ? 0.9f : 0.4f * chew, 0.9f);
                (roll, hop) = (0.09f * MathF.Sin(s * 6), 0.02f * chew);
                fingers = V(-0.8f, 0.45f, 0.4f);
                break;
            }
            case EmojiAct.Guitar:
            {
                quick = 30;
                var strum = MathF.Sin(s * 15.7f);
                (up, at, front, end) = (V(-0.80f, 0.52f, 0.05f), V(0.12f, 0.56f, 0.62f), V(0, 0.12f, 1), V(0, 0, 0.1f));
                grip = null;
                a = new() { At = V(0.36f, 0.60f + 0.13f * strum, 0.80f), Fingers = V(-0.75f, -0.2f, 0.1f), Palm = V(0, 0, -1) };
                b = new() { At = V(-0.60f + 0.10f * MathF.Sin(s * 4), 1.06f - 0.06f * MathF.Sin(s * 4), 0.66f), Fingers = V(0.4f, 0.8f, 0.3f), Palm = V(0.3f, 0, 1) };
                (eyes, mouth, jaw, brows) = (s % 1.6f < 1 ? (Eye.Tight, Eye.Tight) : (Eye.Star, Eye.Star), new(0.7f, 0.9f, 1.2f, 0.3f), 0.8f, new(-0.2f, 1, 1, 0));
                (pitch, roll, lean, hop, ears) = (0.20f * MathF.Sin(s * 15.7f), 0.14f * MathF.Sin(s * 7.8f), 0.14f * MathF.Sin(s * 3.9f), 0.07f * MathF.Abs(MathF.Sin(s * 7.8f)), 0.5f);
                break;
            }
            case EmojiAct.Crown:
            {
                grip = null;
                // It comes down from above, and is a little too large.
                var fall = s < 0.5f ? 1 - s * s * 4 : 0.10f * MathF.Exp(-(s - 0.5f) * 5) * MathF.Abs(MathF.Sin((s - 0.5f) * 16));
                var top = AvatarCast.Of(Id).Top;
                alone = Matrix4x4.CreateScale(1.18f) * Matrix4x4.CreateRotationZ(-0.10f * Over(s, 0.5f, 0.7f)) * Matrix4x4.CreateTranslation(0.04f, Math.Min(top, 0.74f) - 0.03f + fall * 0.9f, 0.02f) * HeadNow();
                (eyes, mouth, brows, blush) = (s < 0.5f ? (Eye.Open, Eye.Open) : s is > 1.5f and < 2.1f ? (Eye.Happy, Eye.Tight) : (Eye.Happy, Eye.Happy), new(0.9f, s < 0.5f ? 0.5f : 0.1f, 1.1f, 0), new(0.6f, 0.4f, 1, 0), 0.7f);
                (pitch, tilt, hop, gaze) = (s < 0.5f ? -0.25f : -0.12f, -0.14f, s is > 0.5f and < 0.66f ? -0.10f : 0, s < 0.5f ? new(0, 1) : default);
                if (s > 0.9f) { a = new() { At = V(0.42f, 0.62f, 0.50f), Fingers = V(-1, 0.1f, 0), Palm = V(0, -0.4f, -1) }; b = new() { At = V(-0.92f - 0.05f * MathF.Sin(s * 7), 1.16f, 0.42f), Fingers = V(-0.1f - 0.3f * MathF.Sin(s * 7), 1, 0.1f), Palm = V(0.1f, 0, 1) }; }
                break;
            }
            case EmojiAct.Cracker:
            {
                (grip, end) = (V(0.13f, -0.06f, 0), V(0, 0.44f - 0.20f * Over(s, 0.2f, 1.9f), 0));
                (at, quick) = (V(0.34f, 1.02f, 0.78f), 16);
                var fuse = 1 - 0.95f * Math.Clamp((s - 0.2f) / 1.7f, 0, 1);
                if (s < 1.9f)
                {
                    var fear = Over(s, 0.8f, 1.5f);
                    (eyes, size, mouth, brows, gaze) = ((Eye.Open, Eye.Open), 1 + 0.45f * fear, new(0.7f - 1.2f * fear, 0.2f + 0.6f * fear, 1, 0.5f * fear), new(fear, -fear, 1, 0), new(0.5f, -0.4f));
                    (lean, roll) = (0.03f * fear * MathF.Sin(s * 60), 0.12f * fear);
                    one = q => Matrix4x4.CreateScale(1, fuse, 1) * Matrix4x4.CreateTranslation(0, 0.23f, 0) * q;
                    two = q => Matrix4x4.CreateRotationZ(s * 31) * Matrix4x4.CreateScale(0.8f + 0.4f * MathF.Abs(MathF.Sin(s * 40))) * Matrix4x4.CreateTranslation(0.0f, 0.23f + 0.25f * fuse, 0) * q;
                }
                else
                {
                    // It still stands there as if it held it.
                    show = false;
                    (eyes, size, mouth, brows, blush) = (s % 0.9f < 0.12f ? (Eye.Asleep, Eye.Asleep) : (Eye.Open, Eye.Open), 1.35f, new(-0.1f, s < 2.4f ? 0.5f : 0.05f, 0.5f, 1), new(1, 0, 1, 0), 0);
                    (tilt, hop, roll, ears) = (s < 2.1f ? -0.35f : 0, s < 2.05f ? 0.20f : 0, 0.10f * MathF.Sin(s * 5) * MathF.Exp(-(s - 1.9f)), -1);
                    fingers = V(-0.3f, 0.9f, 0.3f);
                }
                break;
            }
            case EmojiAct.Extinguisher:
            {
                var on = s is > 0.58f and < 2.65f;
                (at, up, grip, end, quick) = (V(0.06f + (on ? 0.02f * MathF.Sin(s * 47) : 0), 0.74f, 0.80f), V(-0.06f + 0.18f * MathF.Sin(s * 3.6f), 1, 0.05f), V(0.02f, 0.30f, -0.05f), V(0.52f, 0.24f, 0), 20);
                (fingers, palm) = (V(-0.6f, 0.1f, 0.6f), V(0, -1, 0));
                b = new() { At = V(-0.24f, 0.50f, 0.76f), Fingers = V(0.8f, 0, 0.5f), Palm = V(0.4f, 0.8f, 0) };
                (eyes, mouth, jaw, brows) = on ? ((Eye.Tight, Eye.Tight), V4(-0.3f, 0.7f, 1.15f, 0), 0.7f, V4(-0.5f, 1.2f, 1f, 0f)) : s > 2 ? ((Eye.Happy, Eye.Happy), V4(1, 0.3f, 1.1f, 0), 0.2f, V4(0.6f, 0f, 1f, 0f)) : ((Eye.Open, Eye.Open), V4(0, 0.5f, 0.8f, 0.7f), 0.5f, V4(0.6f, -0.8f, 1f, 0f));
                (tilt, lean, hop) = (on ? -0.14f : 0, on ? 0.12f + 0.02f * MathF.Sin(s * 47) : 0, on ? 0.02f * MathF.Sin(s * 31) : 0);
                break;
            }
        }

        _thingAt = To(_thingAt, at, quick, dt);
        _thingUp = Vector3.Normalize(To(_thingUp, Vector3.Normalize(up), quick, dt) + V(0, 0.0001f, 0));
        var place = Matrix4x4.CreateScale(large) * Held(_thingAt, _thingUp, front);
        if (grip is { } g)
        {
            var hold = Vector3.Transform(g, place);
            fingers = Vector3.Normalize(fingers);
            a = new() { At = hold - fingers * 0.13f, Fingers = fingers, Palm = palm };
        }
        var small = Matrix4x4.CreateScale(_thingSize);
        _thing[0] = !show ? Gone : play.Emoji == EmojiAct.Crown ? small * alone!.Value : small * (alone ?? Matrix4x4.Identity) * place;
        if (one is not null && (show || play.Emoji == EmojiAct.Pie)) _thing[1] = small * one(place);
        if (two is not null && show) _thing[2] = small * two(place);
        if (three is not null) _thing[3] = small * three(place);
        ThingEnd = Vector3.Transform(end, place);
    }

    /// <summary>How far to the front its head goes in the middle at this height, with its snout.</summary>
    private float Front(float y)
    {
        if (_front is { } known && known.Y == y) return known.Z;
        var far = AvatarCast.Of(Id).Parts.Where(p => p.Face).SelectMany(p => p.Mesh.Points).Where(p => Math.Abs(p.At.X) < 0.12f && Math.Abs(p.At.Y - y) < 0.06f).Select(p => p.At.Z).DefaultIfEmpty(0.72f).Max();
        _front = (y, far);
        return far;
    }
    private (float Y, float Z)? _front;

    private static Matrix4x4 Held(Vector3 at, Vector3 up, Vector3 front)
    {
        var y = Vector3.Normalize(up);
        var z = front - y * Vector3.Dot(front, y);
        z = z.LengthSquared() < 1e-4f ? Vector3.Normalize(Vector3.Cross(y, Math.Abs(y.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)) : Vector3.Normalize(z);
        return Basis(Vector3.Cross(y, z), y, z, at);
    }
}
