using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What a character does while nothing else happens.</summary>
public enum AvatarAct
{
    /// <summary>Sits and looks at whoever looks at it.</summary>
    Idle,
    /// <summary>Watches a film, with popcorn.</summary>
    Watch,
    /// <summary>Plays, with a controller in its hands.</summary>
    Play,
    /// <summary>Something loads, and it waits.</summary>
    Wait,
    /// <summary>Is not there, and sleeps.</summary>
    Away,
    /// <summary>Stands in front of a shelf and looks for something. Since version 17.</summary>
    Browse,
}

/// <summary>
/// A character that stands for somebody: how it moves and what it feels. It is told what happens, and works out by itself how it looks at any
/// moment. An <see cref="AvatarPainter"/> draws it, and an AvatarView shows it on a page. Used by one thread at a time; a painter locks it meanwhile. Since version 16.
/// </summary>
public sealed partial class Avatar
{
    /// <summary>Everybody there is to choose from: the id, and the name for people.</summary>
    public static IReadOnlyList<(string Id, string Name)> All => AvatarCast.All;
    public static string NameOf(string id) => AvatarCast.All.FirstOrDefault(a => a.Id == id).Name ?? "";
    /// <summary>The character of somebody who has these. One that this VibeCast does not know, such as from a newer one, is the icon's, and at last the first of all.</summary>
    public static string IdOf(string? avatar, string face)
    {
        var id = avatar?.Split(':')[0];
        return id is not null && AvatarCast.Knows(id) ? id : AvatarCast.Knows(face) ? face : AvatarCast.All[0].Id;
    }
    /// <summary>The same with all of its clothes that this VibeCast knows, such as "fox:wizard.robe". Since version 25.</summary>
    public static string LookOf(string? avatar, string face) => VibeCast.Core.Wardrobe.Dress(IdOf(avatar, face), VibeCast.Core.Wardrobe.Clothes(avatar));

    public string Id { get; }
    /// <summary>The colour of its clothes, as for <see cref="Faces.Tone"/>.</summary>
    public int Colour { get; set; }
    public AvatarAct Act { get; set; }
    /// <summary>Where what it watches is, from its own place: to the right of whoever looks, and up. Both from -1 to 1.</summary>
    public Vector2 Screen { get; set; }
    /// <summary>What it holds while it plays. Null for one like that of most consoles.</summary>
    public AvatarPad? Pad { get; set; }
    /// <summary>It sits in a chair.</summary>
    public bool Seated { get; set; } = true;

    /// <param name="id">Which one, and since version 25 also what it wears, such as "fox:wizard.robe".</param>
    public Avatar(string id, int colour)
    {
        (Id, Colour) = (IdOf(id, ""), colour);
        _random = new Random(HashCode.Combine(Id, colour, Interlocked.Increment(ref _count)));
        _blink = 1 + _random.NextDouble() * 3;
        _bite = 1.5 + _random.NextDouble() * 5;
        _glance = 4 + _random.NextDouble() * 8;
        (_phase, _hands) = (_random.NextSingle() * 6, [Lap(1), Lap(-1)]);
        Wear(id, true);
    }
    private static int _count;

    // ---- Whose it is ----

    private static readonly List<(string Person, WeakReference<Avatar> One)> Known = [];

    /// <summary>It stands for this person of the server, so what they feel and write reaches it, wherever a plugin draws it.</summary>
    public void StandFor(string person) { lock (Known) { Known.RemoveAll(k => !k.One.TryGetTarget(out _)); Known.Add((person, new(this))); } lock (this) WearOwn(person); }

    internal static void TellAll(string person, Action<Avatar> what)
    {
        List<Avatar> all = [];
        lock (Known) foreach (var (p, one) in Known) if (p == person && one.TryGetTarget(out var a)) all.Add(a);
        foreach (var a in all) lock (a) what(a);
    }

    // ---- What happens to it ----

    /// <summary>It feels this for a moment. One of the reactions of a party; anything else only cheers it up.</summary>
    public void Feel(string emoji)
    {
        if (emoji == Reaction.Gun) { Shoot(null); return; }
        if (EmojiAct.All.TryGetValue(emoji.TrimEnd('\uFE0F'), out var play)) { Play(play); return; }
        var what = emoji.TrimEnd('\uFE0F') switch
        {
            "\u2764" or "\U0001F60D" or "\U0001F308" => Mood.Love, "\U0001F602" or "\U0001F4A9" => Mood.Laugh, "\U0001F923" or "\U0001F921" => Mood.Roll, "\U0001F44D" or "\U0001F4AF" => Mood.Good, "\U0001F62E" => Mood.Wow,
            "\U0001F525" or "\U0001F929" or "\u2B50" => Mood.Fire, "\U0001F44F" => Mood.Clap, "\U0001F622" => Mood.Sad, "\U0001F62D" => Mood.Sob, "\U0001F389" or "\U0001F973" or "\U0001F37A" or "\U0001F4B8" => Mood.Party, "\U0001F44B" => Mood.Wave,
            "\U0001F92F" or "\U0001F9E8" => Mood.Blown, "\U0001F480" => Mood.Dead, "\U0001F631" => Mood.Scream, "\U0001F914" => Mood.Think, "\U0001F634" => Mood.Doze, "\U0001F60E" or "\U0001F451" => Mood.Cool, "\U0001F971" => Mood.Yawn,
            "\U0001F621" => Mood.Angry, "\U0001F92E" => Mood.Sick, "\U0001F644" => Mood.Roller, "\U0001FAE1" => Mood.Salute, "\U0001F37F" or "\U0001F355" => Mood.Munch, "\U0001F440" => Mood.Peek, "\U0001F648" => Mood.Hide,
            "\U0001F44E" => Mood.Boo, "\U0001F47B" => Mood.Haunt, "\U0001F926" => Mood.Palm, "\U0001F918" or "\U0001F3B8" => Mood.Rock, "\U0001F64F" => Mood.Beg, "\U0001F986" or "\U0001F414" => Mood.Flap, "\U0001F680" => Mood.Leap,
            "\U0001FAE0" => Mood.Melt, "\U0001F483" => Mood.Dance, _ => Mood.Good,
        };
        if (_mood != what || _now > _moodEnd) _moodStart = _now;
        (_mood, _moodEnd) = (what, _now + (what switch { Mood.Wave => 2.2, Mood.Yawn => YawnFor, _ => 3.2 }));
    }

    /// <summary>It moves a lot right now, so it should be drawn often.</summary>
    public bool Moved => _changing || _now < _moodEnd + 0.4 || HasGun || _now < _talkEnd || _now - _biteStart < 2 || Act == AvatarAct.Play;

    /// <summary>It waves at whoever sits in front of the screen, so it should be turned to them.</summary>
    internal bool Waves => _changing || _now < _moodEnd && _mood is (Mood.Wave or Mood.Wake or Mood.Hey or Mood.Does or Mood.Gets);

    /// <summary>The mouse came to it: it looks up at whoever has it, with a small hop. Not while it feels something.</summary>
    public void Notice()
    {
        if (_now < _moodEnd) return;
        (_mood, _moodStart, _moodEnd) = (Mood.Hey, _now, _now + 1.1);
    }

    /// <summary>It says something for so long.</summary>
    public void Talk(int ms) => _talkEnd = _now + ms / 1000.0;

    /// <summary>The buttons that are held, by the numbers its <see cref="Pad"/> has for them, and how far the sticks are. Right and down are more than 0.</summary>
    public void Press(int buttons, float x, float y, float otherX, float otherY)
    {
        if ((buttons & ~_held) != 0) _hot = Math.Min(1, _hot + 0.10f);
        (_held, _stick, _other, _live) = (buttons, new(x, y), new(otherX, otherY), true);
    }

    // ---- How it looks now ----

    private enum Mood { None, Love, Laugh, Good, Wow, Fire, Clap, Sad, Party, Wave, Yawn, Wake, Hey, Roll, Sob, Blown, Dead, Scream, Think, Doze, Cool, Angry, Sick, Roller, Salute, Munch, Peek, Hide, Boo, Haunt, Palm, Rock, Beg, Flap, Leap, Melt, Dance, Acts, Does, Gets }
    internal enum Eye { Open, Happy, Heart, Star, Asleep, Tight }

    /// <summary>Everything about the face, for the graphics card.</summary>
    internal struct Look
    {
        public Vector4 Eyes; // The shape and how open it is, for A and for B.
        public Vector4 Gaze; // To the side, up, how large the eyes are, tears.
        public Vector4 Brows; // How high, how they lean, how strong, blush.
        public Vector4 Mouth; // How it smiles, how open, how wide, how round.
    }

    /// <summary>A hand: where its wrist is, where its fingers point, and where its palm looks.</summary>
    private struct Hand { public Vector3 At, Fingers, Palm; }

    private readonly Random _random;
    private readonly float _phase;
    private double _now, _moodStart, _moodEnd, _talkEnd, _blink, _bite, _glance, _biteStart = -9, _glanceEnd, _gazeNext, _tap;
    private Mood _mood;
    private int _held;
    private Vector2 _stick, _other, _gaze, _gazeTo, _glanceTo;
    private bool _live;
    private float _hot, _open = 1, _yaw, _pitch, _roll, _lean, _tilt, _hop, _hopSpeed, _jaw, _awake = 1, _ear, _size = 1, _padUp, _thumbDown;
    private (Eye A, Eye B) _eyes;
    private Vector4 _brows, _mouth;
    private float _tears, _blush;
    private Hand[] _hands;
    private Vector3 _padAt = new(0, 0.30f, 0.52f);
    private readonly float[] _down = new float[AvatarPad.Most];

    internal Matrix4x4[] Bones { get; } = [.. Enumerable.Repeat(Matrix4x4.Identity, Bone.Count)];
    internal Look Face;
    /// <summary>What it has with it right now.</summary>
    internal bool HasPad, HasCup, HasMorsel, Snores;

    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static Hand Lap(int s) => new() { At = V(s * 0.40f, 0.32f, 0.30f), Fingers = V(-s * 0.35f, -0.1f, 1), Palm = V(0, -1, 0) };
    private static float To(float from, float to, float speed, float dt) => to + (from - to) * MathF.Exp(-speed * dt);
    private static Vector3 To(Vector3 from, Vector3 to, float speed, float dt) => to + (from - to) * MathF.Exp(-speed * dt);
    private static Vector4 To(Vector4 from, Vector4 to, float speed, float dt) => to + (from - to) * MathF.Exp(-speed * dt);
    private static float Ease(double t) { var x = (float)Math.Clamp(t, 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>Goes on to this moment, in seconds of any clock.</summary>
    internal void Step(double now)
    {
        var body = AvatarCast.Of(Id);
        var gone = now - _clock;
        _clock = now;
        if (gone is < 0 or > 0.5) gone = 0.016; // It was not seen for a while.
        _span = (float)gone;
        // In small steps, so that nothing depends on how often it is drawn.
        for (var left = gone; left > 0; left -= 0.012) Move((float)Math.Min(left, 0.012));
        _gone = 0;
        Pose(body);
    }
    private double _clock;

    private void Move(float dt)
    {
        _now += dt;
        var t = (float)_now + _phase;
        // It dozes off with a yawn, and wakes with a stretch and a wave. One that is made asleep just sleeps.
        var asleep = Act == AvatarAct.Away;
        if (asleep != _slept)
        {
            if (asleep && _now > 1) (_mood, _moodStart, _moodEnd) = (Mood.Yawn, _now, _now + YawnFor);
            else if (!asleep && _now - _sleptAt > 1) (_mood, _moodStart, _moodEnd) = (Mood.Wake, _now, _now + WakeFor);
            else if (_mood is Mood.Yawn or Mood.Wake) _moodEnd = _now;
            (_slept, _sleptAt) = (asleep, _now);
        }
        if (Holds && _mood == Mood.Acts && _now - _moodStart < 0.05) (_moodStart, _moodEnd) = (_moodStart + dt, _moodEnd + dt);
        var mood = _now < _moodEnd ? _mood : Mood.None;
        var since = (float)(_now - _moodStart);
        var talking = _now < _talkEnd;
        var act = Act;
        // Somebody who sleeps wakes up for a moment.
        if (act == AvatarAct.Away && (mood != Mood.None || talking || _changing)) act = AvatarAct.Idle;
        var awake = act == AvatarAct.Away ? 0f : 1f;
        _awake = To(_awake, awake, 3, dt);
        _hot *= MathF.Exp(-0.35f * dt);
        Steps(dt);

        // Where it looks.
        var (yaw, pitch, roll, lean, tilt) = (0f, 0f, 0f, 0f, 0f);
        var look = act is AvatarAct.Watch or AvatarAct.Play or AvatarAct.Browse ? Screen : Vector2.Zero;
        if (_now > _glance)
        {
            // Now and then it looks at the others, or at whoever sits in front of the screen.
            _glance = _now + 7 + _random.NextDouble() * 12;
            _glanceEnd = _now + 0.9 + _random.NextDouble() * 1.1;
            _glanceTo = act == AvatarAct.Wait ? new(_random.NextSingle() * 1.6f - 0.8f, _random.NextSingle() * 0.7f) : _random.Next(3) == 0 ? Vector2.Zero : new(_random.Next(2) == 0 ? -0.9f : 0.9f, 0);
        }
        var glances = _now < _glanceEnd && act is not (AvatarAct.Play or AvatarAct.Away);
        if (glances) look = _glanceTo;
        if (_now > _gazeNext) { _gazeNext = _now + 0.5 + _random.NextDouble() * 2.2; _gazeTo = new((_random.NextSingle() - 0.5f) * 0.5f, (_random.NextSingle() - 0.5f) * 0.35f); }
        yaw = look.X * 0.62f;
        pitch = -look.Y * 0.38f;
        roll = MathF.Sin(t * 0.53f) * 0.035f;
        lean = MathF.Sin(t * 0.41f) * 0.02f;
        var gaze = _gazeTo + look * 0.55f;
        var brows = new Vector4(0, 0, 0, 0);
        var mouth = new Vector4(0.55f, 0, 1, 0);
        var (eyes, size, tears, blush, jaw) = ((Eye.Open, Eye.Open), 1f, 0f, 0.35f, 0f);
        var hop = 0f;
        var (a, b) = _up > 0.5f ? (Side(1), Side(-1)) : (Lap(1), Lap(-1));
        var (earTo, thumb) = (0f, 0f);
        HasPad = act == AvatarAct.Play;
        HasCup = act == AvatarAct.Watch;
        Snores = _awake < 0.4f;
        HasMorsel = false;

        switch (act)
        {
            case AvatarAct.Watch:
                tilt = -0.07f;
                a = new() { At = V(0.50f, 0.34f, 0.34f), Fingers = V(-0.25f, 0.1f, 1), Palm = V(-1, 0, 0) };
                b = new() { At = V(-0.74f, 0.50f, 0.18f), Fingers = V(-0.12f, -0.12f, 1), Palm = V(0, -1, 0.05f) };
                if (_now > _bite && mood == Mood.None && !talking) { _bite = _now + 4.5 + _random.NextDouble() * 9; _biteStart = _now; }
                var bite = _now - _biteStart;
                if (bite < 1.9 && mood == Mood.None)
                {
                    // Into the bucket, up to the mouth, and back.
                    var dip = new Hand { At = V(-0.02f, 0.86f, 0.44f), Fingers = V(0.4f, -0.9f, 0.1f), Palm = V(0.6f, -0.3f, -0.4f) };
                    var eat = new Hand { At = MouthPlace + V(-0.24f, -0.18f, 0.10f), Fingers = V(0.55f, 0.65f, -0.35f), Palm = V(0.2f, 0.1f, -1) };
                    b = bite < 0.65 ? dip : bite < 1.45 ? eat : b;
                    HasMorsel = bite is > 0.6 and < 1.3;
                    if (bite is > 0.95 and < 1.35) (mouth.Y, jaw) = (0.75f, 0.8f);
                }
                else if (bite < 4) { var chew = MathF.Max(0, MathF.Sin((float)bite * 13)); mouth = new(0.35f, 0.10f * chew, 0.8f + chew * 0.15f, 0.2f); jaw = 0.3f * chew; }
                break;
            case AvatarAct.Play:
                // Leans into the curve with the stick, as everybody does.
                roll -= _stick.X * 0.13f;
                lean -= _stick.X * 0.10f;
                tilt = 0.05f + _hot * 0.07f;
                pitch += 0.05f;
                brows = new(-0.15f * _hot, 0.55f * _hot, _hot, 0);
                mouth = new(0.35f - 0.2f * _hot, _hot > 0.55f ? 0.22f : 0, 0.85f, 0.1f);
                break;
            case AvatarAct.Wait:
                // Drums on the arm of the chair, and looks around.
                roll += MathF.Sin(t * 1.1f) * 0.07f;
                var drum = MathF.Max(0, MathF.Sin(t * 9)) * (MathF.Sin(t * 0.9f) > -0.2f ? 1 : 0);
                b = new() { At = V(-0.74f, 0.50f + drum * 0.05f, 0.18f), Fingers = V(-0.12f, -0.12f + drum * 0.3f, 1), Palm = V(0, -1, 0.05f) };
                a = new() { At = V(0.36f, 1.00f, 0.42f), Fingers = V(-0.45f, 0.9f, 0.1f), Palm = V(-0.3f, 0.3f, -1) }; // Its chin in the other hand.
                mouth = new(0.02f, 0, 0.7f, 0);
                brows = new(0.25f, -0.1f, 0.6f, 0);
                gaze += new Vector2(MathF.Sin(t * 0.8f) * 0.4f, 0.35f);
                break;
            case AvatarAct.Browse:
                Browses(t, ref a, ref b, ref mouth, ref brows, ref roll);
                break;
            case AvatarAct.Away:
                pitch = 0.13f + MathF.Sin(t * 1.3f) * 0.035f;
                roll = 0.24f;
                eyes = (Eye.Asleep, Eye.Asleep);
                mouth = new(0.15f, 0.12f + 0.10f * MathF.Sin(t * 1.3f), 0.5f, 1);
                blush = 0.2f;
                break;
        }

        // Feelings come over whatever it does.
        var beat = (float)Math.Clamp(Math.Min(since * 5, (_moodEnd - _now) * 3.5), 0, 1);
        switch (mood)
        {
            case Mood.Love:
                eyes = (Eye.Heart, Eye.Heart);
                (size, blush, mouth) = (1.15f + 0.10f * MathF.Sin(t * 9), 1, new(0.9f, 0.45f, 0.9f, 0));
                roll = MathF.Sin(since * 4.2f) * 0.20f; lean = MathF.Sin(since * 4.2f) * 0.07f;
                if (act != AvatarAct.Play) { a = Cheek(1); b = Cheek(-1); }
                earTo = 0.5f;
                break;
            case Mood.Laugh:
                eyes = since % 1.6f < 0.9f ? (Eye.Tight, Eye.Tight) : (Eye.Happy, Eye.Happy);
                mouth = new(1, 0.75f + 0.25f * MathF.Sin(since * 21), 1.25f, 0);
                (tears, blush, jaw) = (Ease(since - 0.7), 0.8f, 0.6f + 0.4f * MathF.Sin(since * 21));
                pitch = -0.22f + 0.05f * MathF.Sin(since * 21); tilt = -0.10f; roll = 0.10f * MathF.Sin(since * 3);
                hop = 0.045f * MathF.Abs(MathF.Sin(since * 10.5f));
                if (act != AvatarAct.Play) { a = new() { At = V(0.36f, 0.42f, 0.42f), Fingers = V(-1, 0.05f, 0.2f), Palm = V(0, 0, -1) }; b = new() { At = V(-0.38f, 0.50f, 0.40f), Fingers = V(1, 0.05f, 0.2f), Palm = V(0, 0, -1) }; }
                earTo = -0.4f;
                break;
            case Mood.Hey:
                eyes = (Eye.Open, Eye.Open);
                (size, mouth, brows, blush) = (1.12f, new(1, 0.25f, 1.05f, 0), new(0.7f, 0, 0.6f, 0), 0.6f);
                (gaze, yaw, pitch, roll) = (Vector2.Zero, 0, -0.06f, 0.10f);
                hop = since < 0.32f ? 0.10f * MathF.Sin(since / 0.32f * 3.14f) : 0; earTo = 0.6f;
                break;
            case Mood.Good:
                eyes = since is > 0.35f and < 1.5f ? (Eye.Open, Eye.Happy) : (Eye.Happy, Eye.Happy);
                mouth = new(1, 0.35f, 1.1f, 0); blush = 0.6f; roll = -0.12f;
                pitch = 0.10f * MathF.Sin(since * 7) * (since < 1.4f ? 1 : 0);
                b = new() { At = V(-0.60f, 0.92f + 0.05f * MathF.Sin(since * 9) * MathF.Exp(-since * 2), 0.50f), Fingers = V(0.75f, 0.10f, 0.45f), Palm = V(0.35f, 0, -1) };
                thumb = 1;
                break;
            case Mood.Wow:
                eyes = (Eye.Open, Eye.Open);
                (size, mouth, brows, jaw) = (1.32f, new(0, 0.95f, 0.62f, 1), new(1, -0.1f, 1, 0), 1);
                gaze = look * 0.4f; tilt = -0.16f; pitch = -0.08f;
                if (act != AvatarAct.Play) { a = Cheek(1); b = Cheek(-1); }
                hop = since < 0.35f ? 0.12f * MathF.Sin(since / 0.35f * 3.14f) : 0; earTo = 0.8f;
                break;
            case Mood.Fire:
                eyes = (Eye.Star, Eye.Star);
                (size, mouth, brows, blush) = (1.2f, new(0.9f, 0.6f, 1.15f, 0), new(-0.2f, 0.9f, 1, 0), 0.7f);
                b = new() { At = V(-0.86f, 1.08f + 0.20f * MathF.Sin(since * 11), 0.42f), Fingers = V(0.25f, 1, -0.1f), Palm = V(0.6f, 0, -1) };
                hop = 0.05f * MathF.Max(0, MathF.Sin(since * 11)); tilt = 0.06f; jaw = 0.5f; earTo = 0.6f;
                break;
            case Mood.Clap:
                eyes = (Eye.Happy, Eye.Happy);
                (mouth, blush, jaw) = (new(1, 0.5f, 1.1f, 0), 0.6f, 0.4f);
                var apart = 0.10f + 0.20f * MathF.Abs(MathF.Sin(since * 9.5f));
                a = new() { At = V(apart + 0.02f, 0.72f, 0.66f), Fingers = V(-0.15f, 0.85f, 0.35f), Palm = V(-1, 0, 0) };
                b = new() { At = V(-apart - 0.02f, 0.72f, 0.66f), Fingers = V(0.15f, 0.85f, 0.35f), Palm = V(1, 0, 0) };
                hop = 0.025f * MathF.Abs(MathF.Sin(since * 9.5f)); roll = 0.06f * MathF.Sin(since * 4.7f);
                break;
            case Mood.Sad:
                eyes = (Eye.Open, Eye.Open);
                (size, tears, mouth, brows, blush) = (1.08f, 1, new(-0.9f, 0.10f + 0.08f * MathF.Sin(since * 15), 0.8f, 0), new(0.35f, -1, 1, 0), 0.5f);
                pitch = 0.17f; roll = 0.10f + 0.012f * MathF.Sin(since * 24); tilt = 0.07f; gaze = new(0, -0.3f); earTo = -1;
                if (act != AvatarAct.Play) b = new() { At = V(-0.42f, 1.32f + 0.05f * MathF.Sin(since * 7), 0.62f), Fingers = V(0.5f, 0.8f, 0.1f), Palm = V(0.2f, 0, -1) };
                break;
            case Mood.Party:
                eyes = (Eye.Happy, Eye.Happy);
                (mouth, blush, jaw) = (new(1, 0.85f, 1.25f, 0), 0.8f, 0.8f);
                var wave = MathF.Sin(since * 12);
                a = new() { At = V(1.02f + 0.08f * wave, 1.50f + 0.08f * wave, 0.34f), Fingers = V(0.35f + 0.25f * wave, 1, 0), Palm = V(-0.3f, 0, 1) };
                b = new() { At = V(-1.02f + 0.08f * wave, 1.50f - 0.08f * wave, 0.34f), Fingers = V(-0.35f + 0.25f * wave, 1, 0), Palm = V(0.3f, 0, 1) };
                hop = 0.13f * MathF.Abs(MathF.Sin(since * 6)); roll = 0.12f * MathF.Sin(since * 6); earTo = 0.6f;
                break;
            case Mood.Wave:
                eyes = since < 1.2f ? (Eye.Happy, Eye.Happy) : (Eye.Open, Eye.Open);
                (mouth, blush, yaw, pitch, gaze) = (new(1, 0.45f, 1.05f, 0), 0.6f, 0, 0, Vector2.Zero);
                var swing = MathF.Sin(since * 11);
                b = new() { At = V(-0.92f - 0.05f * swing, 1.24f, 0.42f), Fingers = V(-0.15f - 0.55f * swing, 1, 0.1f), Palm = V(0.1f, 0, 1) };
                roll = -0.12f;
                hop = since < 0.4f ? 0.12f * MathF.Sin(since / 0.4f * MathF.PI) : 0;
                break;
            case Mood.Roll:
                // Laughs until it falls from one side to the other.
                eyes = since % 1.2f < 0.8f ? (Eye.Tight, Eye.Tight) : (Eye.Happy, Eye.Happy);
                (mouth, tears, blush, jaw) = (new(1, 0.9f, 1.3f, 0), 1, 0.9f, 0.7f + 0.3f * MathF.Sin(since * 23));
                roll = 0.42f * MathF.Sin(since * 5.2f); lean = 0.30f * MathF.Sin(since * 5.2f); tilt = -0.16f; pitch = -0.12f;
                hop = 0.09f * MathF.Abs(MathF.Sin(since * 10.4f)); earTo = -0.3f;
                a = new() { At = V(0.36f, 0.42f, 0.42f), Fingers = V(-1, 0.05f, 0.2f), Palm = V(0, 0, -1) }; b = new() { At = V(-0.80f, 0.62f + 0.14f * MathF.Sin(since * 16), 0.36f), Fingers = V(-0.2f, -0.2f, 1), Palm = V(0, -1, 0) };
                break;
            case Mood.Sob:
                eyes = (Eye.Tight, Eye.Tight);
                (tears, mouth, brows, blush, jaw) = (1, new(-0.8f, 0.80f + 0.2f * MathF.Sin(since * 13), 1.2f, 0), new(0.5f, -1, 1, 0), 0.8f, 0.7f);
                (pitch, roll, tilt, earTo) = (-0.16f + 0.05f * MathF.Sin(since * 13), 0.05f * MathF.Sin(since * 26), 0.04f, -1);
                a = Cheek(1); b = Cheek(-1);
                break;
            case Mood.Blown:
                // First it swells, and then it goes off.
                var fuse = Math.Min(1, since / 0.55f);
                eyes = since < 0.55f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open);
                (size, mouth, brows, jaw) = (since < 0.55f ? 1 : 1.42f, since < 0.55f ? new(-0.2f, 0, 0.6f, 0) : new(0, 1, 0.75f, 1), new(1, 0, 1, 0), since < 0.55f ? 0 : 1);
                (roll, gaze) = (since < 0.55f ? 0.07f * fuse * MathF.Sin(since * 60) : 0, Vector2.Zero);
                hop = since is > 0.55f and < 1.05f ? 0.30f * MathF.Sin((since - 0.55f) / 0.5f * MathF.PI) : 0; tilt = since < 0.55f ? 0.10f : -0.18f; earTo = 1;
                var burst = since < 0.55f ? 0 : 0.10f * MathF.Sin(since * 20);
                a = since < 0.55f ? Cheek(1) : new() { At = V(1.00f, 1.42f + burst, 0.30f), Fingers = V(0.8f, 0.8f, 0), Palm = V(0, 0, 1) };
                b = since < 0.55f ? Cheek(-1) : new() { At = V(-1.00f, 1.42f + burst, 0.30f), Fingers = V(-0.8f, 0.8f, 0), Palm = V(0, 0, 1) };
                break;
            case Mood.Dead:
                // Falls over, with one last twitch.
                eyes = (Eye.Tight, Eye.Tight);
                var fall = Ease(since / 0.35f);
                (mouth, jaw, roll, lean, tilt, pitch) = (new(-0.1f, 0.5f, 0.7f, 0.6f), 0.5f, 0.75f * fall, 0.42f * fall, -0.20f * fall, 0.12f * fall);
                a = new() { At = V(0.92f, 0.20f + (since is > 1.6f and < 1.9f ? 0.22f : 0), 0.40f), Fingers = V(0.5f, -0.6f, 0.6f), Palm = V(0, 0.6f, 0.6f) }; b = new() { At = V(-0.80f, 0.20f, 0.42f), Fingers = V(-0.4f, -0.6f, 0.6f), Palm = V(0, 0.6f, 0.6f) };
                earTo = -1;
                break;
            case Mood.Scream:
                eyes = (Eye.Open, Eye.Open);
                (size, mouth, brows, jaw, gaze) = (1.40f, new(-0.1f, 1, 0.70f, 1), new(1, -0.8f, 1, 0), 1, Vector2.Zero);
                (roll, yaw, tilt, earTo) = (0.035f * MathF.Sin(since * 47), 0.05f * MathF.Sin(since * 53), -0.14f, 1);
                a = Cheek(1); b = Cheek(-1);
                hop = 0.03f * MathF.Abs(MathF.Sin(since * 22));
                break;
            case Mood.Think:
                eyes = (Eye.Open, Eye.Open);
                (mouth, brows, gaze) = (new(-0.15f + 0.1f * MathF.Sin(since * 2), 0, 0.55f, 0), new(0.7f, 0.35f, 1, 0), new(-0.6f, 0.8f));
                (roll, pitch, yaw) = (0.20f, -0.05f, 0.10f);
                b = new() { At = V(-0.16f + 0.03f * MathF.Sin(since * 5), 1.12f, 0.66f), Fingers = V(0.55f, 0.75f, 0.1f), Palm = V(0.2f, 0.2f, -1) };
                break;
            case Mood.Doze:
                // Nods off, and starts up again.
                var nod = since < 2.3f ? Ease(since / 1.9f) : 0;
                eyes = since < 2.3f ? (Eye.Asleep, Eye.Asleep) : (Eye.Open, Eye.Open);
                (pitch, roll, mouth, Snores) = (0.42f * nod, 0.16f * nod, new(0.1f, 0.2f + 0.1f * MathF.Sin(since * 3), 0.5f, 1), false);
                if (since > 2.3f) (size, hop, earTo) = (1.25f, since < 2.6f ? 0.14f * MathF.Sin((since - 2.3f) / 0.3f * MathF.PI) : 0, 0.8f);
                break;
            case Mood.Cool:
                eyes = (Eye.Happy, since is > 0.9f and < 1.5f ? Eye.Tight : Eye.Happy);
                (mouth, brows, blush) = (new(0.8f, 0, 1.1f, 0), new(0.4f, 0.4f, 1, 0), 0.2f);
                (pitch, roll, lean, tilt) = (0.07f * MathF.Sin(since * 6), 0.12f, -0.12f, -0.16f);
                a = new() { At = V(0.42f, 0.66f, 0.46f), Fingers = V(-1, 0.1f, 0), Palm = V(0, -0.4f, -1) }; b = new() { At = V(-0.42f, 0.58f, 0.50f), Fingers = V(1, 0.1f, 0), Palm = V(0, -0.4f, -1) };
                break;
            case Mood.Angry:
                eyes = (Eye.Open, Eye.Open);
                (size, brows, mouth, blush, jaw) = (1.1f, new(-0.6f, 1.3f, 1, 0), new(-0.9f, 0.35f + 0.25f * MathF.Sin(since * 19), 1, 0), 1, 0.4f);
                (roll, tilt, pitch, earTo) = (0.03f * MathF.Sin(since * 40), 0.14f, 0.08f, -0.8f);
                var pound = MathF.Abs(MathF.Sin(since * 8));
                a = new() { At = V(0.70f, 0.40f + 0.45f * pound, 0.52f), Fingers = V(-0.2f, 0.1f, 1), Palm = V(0, -1, 0) }; b = new() { At = V(-0.70f, 0.40f + 0.45f * (1 - pound), 0.52f), Fingers = V(0.2f, 0.1f, 1), Palm = V(0, -1, 0) };
                hop = 0.03f * pound;
                break;
            case Mood.Sick:
                eyes = (Eye.Tight, Eye.Tight);
                var heave = MathF.Max(0, MathF.Sin(since * 4.2f - 0.6f));
                (mouth, jaw, blush, brows) = (new(-0.4f, 0.15f + 0.85f * heave, 0.9f, 0.7f), heave, 0, new(0.3f, -0.8f, 1, 0));
                (pitch, tilt, earTo) = (0.10f + 0.32f * heave, 0.06f + 0.24f * heave, -0.9f);
                a = new() { At = V(0.32f, 0.44f, 0.46f), Fingers = V(-1, 0, 0.2f), Palm = V(0, 0, -1) }; b = new() { At = V(-0.32f, 0.38f, 0.46f), Fingers = V(1, 0, 0.2f), Palm = V(0, 0, -1) };
                break;
            case Mood.Roller:
                // Its eyes go all the way around, and its head comes along.
                eyes = (Eye.Open, Eye.Open);
                var turn = Math.Min(since * 3.4f, MathF.Tau);
                (gaze, size, mouth, brows) = (new Vector2(-MathF.Sin(turn - 0.6f), 0.35f + 0.8f * MathF.Cos(turn - 0.6f)) * 1.1f, 1.18f, new(-0.35f, 0, 0.8f, 0), new(0.5f, -0.2f, 0.8f, 0));
                (roll, pitch, yaw) = (-0.16f * MathF.Sin(turn), -0.10f, 0);
                break;
            case Mood.Salute:
                eyes = (Eye.Open, Eye.Open);
                (mouth, brows, tilt, yaw, pitch, gaze) = (new(0.15f, 0, 0.8f, 0), new(-0.1f, 0.5f, 1, 0), -0.10f, 0, -0.04f, Vector2.Zero);
                b = since < 2.5f ? new() { At = HeadPlace(V(-0.62f, 0.30f, 0.56f)), Fingers = V(0.75f, 0.45f, -0.05f), Palm = V(0.2f, -0.7f, 0.4f) } : b;
                hop = since < 0.3f ? 0.08f * MathF.Sin(since / 0.3f * MathF.PI) : 0;
                break;
            case Mood.Munch:
                eyes = (Eye.Open, Eye.Open);
                var bites = since * 2.6f % 1;
                (size, mouth, jaw, blush) = (1.15f, new(0.5f, bites is > 0.35f and < 0.7f ? 0.8f : 0.15f * MathF.Abs(MathF.Sin(since * 24)), 0.9f, 0.2f), bites is > 0.35f and < 0.7f ? 0.9f : 0.2f, 0.7f);
                b = bites < 0.35f ? new() { At = V(-0.02f, 0.86f, 0.44f), Fingers = V(0.4f, -0.9f, 0.1f), Palm = V(0.6f, -0.3f, -0.4f) } : new() { At = MouthPlace + V(-0.22f, -0.18f, 0.10f), Fingers = V(0.55f, 0.65f, -0.35f), Palm = V(0.2f, 0.1f, -1) };
                (HasMorsel, HasCup) = (bites is > 0.2f and < 0.6f, act != AvatarAct.Play);
                break;
            case Mood.Peek:
                eyes = (Eye.Open, Eye.Open);
                var side = MathF.Sin(since * 3.6f) > 0 ? 1 : -1;
                (size, gaze, yaw, pitch, brows, mouth) = (1.30f, new(side, 0), side * 0.30f, 0.02f, new(0.8f, 0, 0.7f, 0), new(0, 0, 0.5f, 0));
                (tilt, earTo) = (0.12f, 0.9f);
                break;
            case Mood.Hide:
                // Both hands over its eyes, and now and then a look between them.
                var peeps = since % 1.5f > 1.0f;
                eyes = peeps ? (Eye.Open, Eye.Open) : (Eye.Tight, Eye.Tight);
                (size, mouth, blush, pitch, tilt, earTo) = (1.05f, new(-0.2f, 0, 0.6f, 0), 0.9f, 0.10f, 0.06f, -0.7f);
                var gap = peeps ? 0.24f : 0;
                a = new() { At = HeadPlace(V(0.44f + gap, -0.10f - gap, 0.88f)), Fingers = V(-0.35f, 1, 0), Palm = V(0, 0, -1) }; b = new() { At = HeadPlace(V(-0.44f, -0.10f, 0.88f)), Fingers = V(0.35f, 1, 0), Palm = V(0, 0, -1) };
                break;
            case Mood.Boo:
                eyes = (Eye.Open, Eye.Open);
                (mouth, brows, yaw, blush) = (new(-0.8f, 0.2f, 0.9f, 0), new(-0.3f, 0.9f, 1, 0), 0.24f * MathF.Sin(since * 7), 0.2f);
                b = new() { At = V(-0.72f, 0.72f + 0.08f * MathF.Sin(since * 9), 0.52f), Fingers = V(0.5f, -0.1f, 0.6f), Palm = V(-0.35f, 0, 1) };
                (thumb, earTo) = (1, -0.5f);
                break;
            case Mood.Haunt:
                eyes = (Eye.Open, Eye.Open);
                (size, mouth, jaw, brows) = (1.25f, new(0.3f, 0.85f, 0.8f, 1), 0.8f, new(0.6f, 0.4f, 0.8f, 0));
                (roll, lean, yaw, gaze) = (0.16f * MathF.Sin(since * 4), 0.10f * MathF.Sin(since * 4), 0, Vector2.Zero);
                a = new() { At = V(0.66f, 1.34f + 0.10f * MathF.Sin(since * 9), 0.56f), Fingers = V(0, 0.2f, 1), Palm = V(0, -1, 0.3f) }; b = new() { At = V(-0.66f, 1.34f - 0.10f * MathF.Sin(since * 9), 0.56f), Fingers = V(0, 0.2f, 1), Palm = V(0, -1, 0.3f) };
                hop = 0.05f + 0.05f * MathF.Sin(since * 4);
                break;
            case Mood.Palm:
                eyes = (Eye.Asleep, Eye.Asleep);
                (mouth, pitch, roll, tilt, earTo) = (new(-0.5f, 0, 0.7f, 0), 0.16f, 0.05f + 0.10f * MathF.Sin(since * 3.2f), 0.08f, -0.7f);
                b = since < 0.12f ? new() { At = V(-0.6f, 1.2f, 0.8f), Fingers = V(0.2f, 1, 0), Palm = V(0, 0, -1) } : new() { At = HeadPlace(V(-0.12f, -0.16f, 0.92f)), Fingers = V(0.12f, 1, -0.1f), Palm = V(0, 0, -1) };
                break;
            case Mood.Rock:
                eyes = (Eye.Tight, Eye.Tight);
                var beats = MathF.Sin(since * 13);
                (mouth, jaw, brows, blush) = (new(0.7f, 0.7f, 1.1f, 0), 0.6f, new(-0.2f, 0.9f, 1, 0), 0.5f);
                (pitch, tilt, roll, earTo) = (0.10f + 0.30f * beats, 0.08f * beats, 0.10f * MathF.Sin(since * 6.5f), 0.8f * beats);
                a = new() { At = V(0.36f, 0.56f + 0.03f * beats, 0.52f), Fingers = V(-1, 0.1f, 0.2f), Palm = V(0, 0, -1) }; b = new() { At = V(-0.92f, 1.46f + 0.10f * beats, 0.32f), Fingers = V(-0.1f, 1, 0.1f), Palm = V(0.2f, 0, 1) };
                hop = 0.04f * MathF.Max(0, beats);
                break;
            case Mood.Beg:
                eyes = since % 1.8f < 1.2f ? (Eye.Open, Eye.Open) : (Eye.Tight, Eye.Tight);
                (size, brows, mouth, gaze, pitch) = (1.22f, new(0.6f, -0.9f, 1, 0), new(-0.2f, 0.12f, 0.6f, 0), Vector2.Zero, 0.06f);
                var rub = 0.03f * MathF.Sin(since * 14);
                a = new() { At = V(0.10f, 0.86f + rub, 0.66f), Fingers = V(-0.1f, 1, 0.15f), Palm = V(-1, 0, 0) }; b = new() { At = V(-0.10f, 0.86f - rub, 0.66f), Fingers = V(0.1f, 1, 0.15f), Palm = V(1, 0, 0) };
                (lean, earTo) = (0.05f * MathF.Sin(since * 5), -0.6f);
                break;
            case Mood.Flap:
                // Its hands at its shoulders, and the elbows are wings.
                eyes = (Eye.Open, Eye.Open);
                var flaps = MathF.Sin(since * 15);
                (size, mouth, jaw, brows) = (1.15f, new(0.2f, 0.4f + 0.4f * MathF.Sin(since * 9), 0.55f, 0.6f), 0.5f + 0.5f * MathF.Sin(since * 9), new(0.6f, 0, 0.6f, 0));
                (pitch, hop, earTo) = (0.14f * MathF.Sin(since * 9), 0.10f * MathF.Max(0, flaps), 0.4f * flaps);
                a = new() { At = V(0.72f + 0.10f * flaps, 0.78f + 0.34f * flaps, 0.10f), Fingers = V(0.9f, 0.5f * flaps, 0), Palm = V(0, -1, 0) }; b = new() { At = V(-0.72f - 0.10f * flaps, 0.78f + 0.34f * flaps, 0.10f), Fingers = V(-0.9f, 0.5f * flaps, 0), Palm = V(0, -1, 0) };
                break;
            case Mood.Leap:
                eyes = (Eye.Happy, Eye.Happy);
                var up = since % 0.8f / 0.8f;
                (mouth, jaw, blush, hop) = (new(1, 0.8f, 1.2f, 0), 0.8f, 0.7f, up < 0.65f ? 0.42f * MathF.Sin(up / 0.65f * MathF.PI) : 0);
                a = new() { At = V(0.30f, 1.95f, 0.30f), Fingers = V(-0.25f, 1, 0), Palm = V(-1, 0, 0) }; b = new() { At = V(-0.30f, 1.95f, 0.30f), Fingers = V(0.25f, 1, 0), Palm = V(1, 0, 0) };
                (pitch, earTo) = (-0.16f, up < 0.3f ? -1 : 1);
                break;
            case Mood.Melt:
                // Slides down, still with a smile.
                var warm = Ease(since / 1.8f) * Ease((float)(_moodEnd - _now) / 0.4f);
                eyes = since < 1.6f ? (Eye.Open, Eye.Open) : (Eye.Happy, Eye.Happy);
                (mouth, blush, hop, lean, roll, tilt, pitch, earTo) = (new(0.7f, 0, 1.2f, 0), 0.7f, -0.13f * warm, 0.26f * warm, 0.40f * warm, 0.10f * warm, 0.12f * warm, -warm);
                break;
            case Mood.Dance:
                eyes = (Eye.Happy, Eye.Happy);
                var step = MathF.Sin(since * 7.5f);
                (mouth, blush, jaw) = (new(1, 0.4f, 1.1f, 0), 0.7f, 0.3f);
                (lean, roll, yaw, hop) = (0.20f * step, -0.22f * step, 0.30f * MathF.Sin(since * 3.75f), 0.08f * MathF.Abs(step));
                a = new() { At = V(0.72f, step > 0 ? 1.56f : 0.62f, 0.36f), Fingers = V(0.4f, step > 0 ? 1 : -0.2f, 0.3f), Palm = V(0, 0, 1) }; b = new() { At = V(-0.72f, step > 0 ? 0.62f : 1.56f, 0.36f), Fingers = V(-0.4f, step > 0 ? -0.2f : 1, 0.3f), Palm = V(0, 0, 1) };
                break;
            case Mood.Yawn:
                var gape = Ease(since / 0.5f) * Ease((1.45f - since) / 0.35f);
                eyes = since < 0.25f ? (Eye.Open, Eye.Open) : (Eye.Asleep, Eye.Asleep);
                (mouth, jaw, brows) = (new(0, 0.95f * gape, 0.75f, 1), gape, new(0.7f * gape, -0.2f, 0.6f, 0));
                (pitch, tilt, roll) = (-0.22f * gape + 0.10f * (1 - gape), -0.10f * gape, 0.10f);
                if (since < 1.4f) b = new() { At = MouthPlace + V(-0.16f, -0.10f, 0.22f), Fingers = V(0.6f, 0.75f, -0.1f), Palm = V(0.1f, 0.1f, -1) };
                earTo = -0.5f * gape;
                break;
            case Mood.Wake when since < 0.95f:
                // Both arms up, as far as they go.
                eyes = since < 0.55f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open);
                (size, mouth, jaw, pitch, tilt) = (1.1f, new(0.3f, 0.5f, 0.8f, 0.6f), 0.5f, -0.18f, -0.12f);
                a = new() { At = V(0.86f, 1.52f, 0.20f), Fingers = V(0.3f, 1, 0), Palm = V(-0.3f, 0, 1) };
                b = new() { At = V(-0.86f, 1.52f, 0.20f), Fingers = V(-0.3f, 1, 0), Palm = V(0.3f, 0, 1) };
                (roll, earTo) = (0.05f * MathF.Sin(since * 16), 0.7f);
                break;
            case Mood.Wake:
                eyes = (Eye.Happy, Eye.Happy);
                (mouth, blush, jaw, yaw, pitch, gaze) = (new(1, 0.7f, 1.2f, 0), 0.8f, 0.5f, 0, 0, Vector2.Zero);
                var hello = MathF.Sin(since * 12);
                b = new() { At = V(-0.92f - 0.05f * hello, 1.24f, 0.42f), Fingers = V(-0.15f - 0.55f * hello, 1, 0.1f), Palm = V(0.1f, 0, 1) };
                hop = since < 1.8f ? 0.14f * MathF.Abs(MathF.Sin((since - 0.95f) * 7.4f)) : 0;
                (roll, earTo) = (-0.10f, 0.6f);
                break;
        }
        Thing = null;
        if (mood == Mood.Acts) Acts(dt, since, t, ref a, ref b, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref earTo, ref tears, ref blush);
        if (mood is Mood.Does or Mood.Gets) { _pokeStep = dt; Among(mood, since, ref a, ref b, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref earTo, ref blush); }
        Armed(dt, ref a, ref b, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref earTo);
        Dressing(dt, ref a, ref b, ref eyes, ref mouth, ref brows, ref size, ref jaw, ref hop, ref lean, ref tilt, ref roll, ref pitch, ref yaw, ref gaze, ref earTo, ref blush);
        if (talking)
        {
            var say = 0.5f + 0.5f * MathF.Sin(t * 17) * MathF.Sin(t * 7.3f + 1);
            mouth.Y = Math.Max(mouth.Y * 0.4f, 0.15f + 0.5f * say); jaw = say * 0.8f; pitch += 0.03f * MathF.Sin(t * 8);
        }

        // Both hands are at the controller, but for one that is needed elsewhere.
        var free = mood is Mood.Good or Mood.Fire or Mood.Wave ? 1 : mood is Mood.Clap or Mood.Party || mood == Mood.Wake && since < 0.95f ? 2 : mood is Mood.Wake or Mood.Yawn or Mood.Think or Mood.Salute or Mood.Boo or Mood.Palm ? 1 : mood >= Mood.Roll && mood is not (Mood.Doze or Mood.Roller or Mood.Peek or Mood.Melt) ? 2 : 0;
        if (HasGun || Whirls) (free, Thing) = (2, null);
        if (Thing is not null) (HasPad, HasMorsel) = (false, false);
        Pads(dt, act == AvatarAct.Play ? free : 2, ref a, ref b);

        // Everything goes there softly.
        var shoves = HasGun && _wildly && _now - _mishapAt < 1.5 ? 22 : 0; // Hardly softly, when a gun does it.
        _yaw = To(_yaw, yaw, 7 + shoves, dt); _pitch = To(_pitch, pitch, 9 + shoves, dt); _roll = To(_roll, roll, 8 + shoves, dt); _lean = To(_lean, lean, 7 + shoves, dt); _tilt = To(_tilt, tilt, 7 + shoves, dt);
        var pull = (hop - _hop) * 420 - _hopSpeed * 26;
        _hopSpeed += pull * dt; _hop += _hopSpeed * dt;
        _gaze = Vector2.Lerp(gaze, _gaze, MathF.Exp(-22 * dt));
        _brows = To(_brows, brows with { W = 0 }, 12, dt); _mouth = To(_mouth, mouth, 17, dt);
        _tears = To(_tears, tears, 5, dt); _blush = To(_blush, blush, 5, dt); _jaw = To(_jaw, jaw, 20, dt); _size = To(_size, size, 13, dt);
        _ear = To(_ear, earTo + 0.05f * MathF.Sin(t * 1.9f), 9, dt); _thumbDown = To(_thumbDown, thumb, 12, dt);
        var quick = HasGun || Whirls || mood is Mood.Clap or Mood.Party or Mood.Wave or Mood.Fire or Mood.Angry or Mood.Flap or Mood.Rock or Mood.Dance or Mood.Blown or Mood.Acts or Mood.Does or Mood.Gets || mood == Mood.Wake && since > 0.95f ? 26f : _padUp > 0.5f ? 20 : 9;
        for (var i = 0; i < 2; i++)
        {
            var to = i == 0 ? a : b;
            ref var h = ref _hands[i];
            h.At = To(h.At, to.At, quick, dt);
            h.Fingers = To(h.Fingers, Vector3.Normalize(to.Fingers), quick, dt);
            h.Palm = To(h.Palm, Vector3.Normalize(to.Palm), quick, dt);
        }

        // Eyes change their shape while they are closed, which is over in a moment.
        if (_now > _blink) (_blinkEnd, _blink) = (_now + 0.09, _now + (_random.Next(6) == 0 ? 0.3 : 2.2 + _random.NextDouble() * 4.5));
        var close = eyes != _eyes || _eyes is (Eye.Open, Eye.Open) && _now < _blinkEnd;
        _open = Math.Clamp(_open + (close ? -dt / 0.05f : dt / 0.09f), 0, 1);
        if (_open <= 0) _eyes = eyes;
    }
    private double _blinkEnd, _sleptAt;
    private bool _slept;
    private const double YawnFor = 1.9, WakeFor = 2.6;

    private Hand Cheek(int s) => new() { At = HeadPlace(V(s * 0.66f, -0.52f, 0.52f)), Fingers = V(-s * 0.15f, 1, 0.05f), Palm = V(-s * 0.7f, 0, -0.7f) };
    private Vector3 HeadPlace(Vector3 p) => Vector3.Transform(p, HeadNow());
    private Vector3 MouthPlace => HeadPlace(V(0, AvatarCast.Of(Id).Face.MouthY, 0.80f));

    private Matrix4x4 ChestNow() => Matrix4x4.CreateRotationX(_tilt) * Matrix4x4.CreateRotationZ(-_lean) * Matrix4x4.CreateRotationY(_yaw * 0.25f) * Matrix4x4.CreateTranslation(0, _hop + Bob, 0);
    private Matrix4x4 HeadNow()
    {
        var breath = MathF.Sin(((float)_now + _phase) * (_awake > 0.5f ? 1.9f : 1.3f)) * 0.008f;
        return Matrix4x4.CreateTranslation(0, AvatarCast.HeadY, 0.06f) * Matrix4x4.CreateRotationZ(_roll) * Matrix4x4.CreateRotationX(_pitch - _tilt) * Matrix4x4.CreateRotationY(_yaw * 0.75f) * Matrix4x4.CreateTranslation(0, AvatarCast.NeckY + breath * 1.5f, 0) * ChestNow();
    }

    // ---- The controller ----

    private Matrix4x4 PadNow()
    {
        // It looks up and a little to whoever watches, or nobody saw what is pressed.
        var lift = _padUp;
        var m = new Matrix4x4(-1, 0, 0, 0, 0, -0.53f, 0.848f, 0, 0, 0.848f, 0.53f, 0, 0, 0, 0, 1);
        var shake = _live ? new Vector3(-_stick.X * 0.02f, 0, -_stick.Y * 0.015f) : default;
        return Matrix4x4.CreateRotationZ(_stick.X * 0.13f * lift) * m * Matrix4x4.CreateTranslation(_padAt + shake * lift + V(0, _hop * 0.6f, 0));
    }

    /// <summary>How far that button of its controller is pressed, from 0 to 1.</summary>
    internal float Held(int button) => _down[button];

    private Vector3 _thumbA, _thumbB;
    private bool _thumbsOnPad;

    private void Pads(float dt, int free, ref Hand a, ref Hand b)
    {
        var pad = Pad ?? AvatarPad.Plain;
        var on = Act == AvatarAct.Play && free < 2;
        _padUp = To(_padUp, on ? 1 : 0, 9, dt);
        _padAt = To(_padAt, on ? V(0, 0.70f, 0.62f) : V(0, 0.36f, 0.44f), 9, dt);
        _thumbsOnPad = Act == AvatarAct.Play && !HasGun && !Whirls;
        if (Act != AvatarAct.Play) { _live = false; return; }
        if (!_live && _now > _tap)
        {
            // Nobody says what is pressed, so it only plays along.
            _tap = _now + 0.12 + _random.NextDouble() * 0.5;
            _held = _random.Next(3) == 0 ? 0 : 1 << pad.Buttons[_random.Next(pad.Buttons.Count)].Bit;
            _stick = pad.Buttons.Any(k => k.Knob) && _random.Next(3) > 0 ? new(_random.NextSingle() * 1.6f - 0.8f, _random.NextSingle() * 1.2f - 0.6f) : default;
        }
        var m = PadNow();
        Hand Grip(int s)
        {
            Vector3 D(float x, float y, float z) => Vector3.TransformNormal(V(x, y, z), m);
            // The hand comes along when its thumb has far to go.
            var (thumb, rest) = s > 0 ? (_thumbA, pad.RestA) : (_thumbB, pad.RestB);
            var along = _padUp > 0.5f ? new Vector2(thumb.X - rest.X, thumb.Y - rest.Y) * 0.55f : default;
            return new() { At = Vector3.Transform(V(-s * (pad.Wide / 2 - 0.015f) + along.X, -0.15f + along.Y * 0.8f, -0.05f), m), Fingers = D(s * 0.12f, 1, -0.25f), Palm = D(s, 0, 0.12f) };
        }
        if (!HasGun && !Whirls) a = Grip(1);
        if (free == 0) b = Grip(-1);
        for (var i = 0; i < pad.Buttons.Count; i++) _down[i] = To(_down[i], (_held & 1 << pad.Buttons[i].Bit) != 0 ? 1 : 0, 45, dt);

        // A thumb goes to what is pressed on its side, to the stick when that moves, and otherwise waits over the middle.
        Vector3 Thumb(bool left, Vector3 before)
        {
            Vector3? to = null;
            foreach (var (k, i) in pad.Buttons.Select((k, i) => (k, i)))
            {
                if (k.Shoulder || k.At.X < 0 != left && !k.Knob) continue;
                var pressed = (_held & 1 << k.Bit) != 0;
                if (k.Knob)
                {
                    if (k.At.X < 0.1f != left && !(k.Other && !left)) continue;
                    var s = k.Other ? _other : _stick;
                    if (s.LengthSquared() > 0.02f || pressed) to ??= V(k.At.X + s.X * 0.05f, k.At.Y - s.Y * 0.05f, 0.17f);
                }
                else if (pressed) to = V(k.At.X, k.At.Y, 0.105f - 0.03f * _down[i]);
            }
            var rest = left ? pad.RestA : pad.RestB;
            return To(before, to ?? V(rest.X, rest.Y, 0.14f), 38, dt);
        }
        _thumbA = Thumb(true, _thumbA);
        _thumbB = Thumb(false, _thumbB);
    }

    // ---- The bones ----

    private void Pose(AvatarBody body)
    {
        var t = (float)_now + _phase;
        var breath = MathF.Sin(t * (_awake > 0.5f ? 1.9f : 1.3f));
        var chest = Matrix4x4.CreateScale(1 + breath * 0.012f, 1 + breath * 0.008f, 1 + breath * 0.018f) * ChestNow();
        var hips = Matrix4x4.CreateTranslation(0, _hop * 0.8f + Bob, 0);
        var head = HeadNow();
        var b = Bones;
        (b[Bone.Hips], b[Bone.Chest], b[Bone.Head]) = (hips, chest, head);
        static Matrix4x4 About(Vector3 p, Matrix4x4 m) => Matrix4x4.CreateTranslation(-p) * m * Matrix4x4.CreateTranslation(p);
        var twitch = MathF.Pow(MathF.Max(0, MathF.Sin(t * 0.7f)), 40) * MathF.Sin(t * 30) * 0.16f - _hopSpeed * 0.12f;
        b[Bone.EarA] = About(body.EarA, Matrix4x4.CreateRotationZ(_ear * 0.22f + twitch)) * head;
        b[Bone.EarB] = About(body.EarA with { X = -body.EarA.X }, Matrix4x4.CreateRotationZ(-_ear * 0.22f + twitch * 0.4f)) * head;
        b[Bone.Jaw] = About(V(0, -0.17f, 0.62f), Matrix4x4.CreateRotationX(_jaw * 0.55f)) * head;
        b[Bone.Dangle] = About(V(0, 0.62f, 0), Matrix4x4.CreateRotationZ(MathF.Sin(t * 2.3f) * 0.05f + (_roll - _lean) * 0.35f) * Matrix4x4.CreateRotationX(-_hopSpeed * 0.18f)) * head;
        b[Bone.Tail] = About(V(0.1f, 0.15f, -0.38f), Matrix4x4.CreateRotationZ(MathF.Sin(t * (_mood != Mood.None && _now < _moodEnd ? 11 : 2.1f)) * 0.13f)) * hips;
        for (var i = 0; i < 2; i++)
        {
            var s = i == 0 ? 1 : -1;
            var swing = MathF.Sin(t * 1.3f + i * 1.4f) * 0.05f * _awake + _hop * 1.8f;
            b[Bone.LegA + i] = About(AvatarCast.Leg with { X = s * AvatarCast.Leg.X }, Leg(i, s, swing, t)) * hips;
            Arm(i, s, chest);
        }

        // What it has in its hands.
        var padNow = PadNow();
        b[Bone.Pad] = HasGun ? GunNow() : padNow;
        var pad = Pad ?? AvatarPad.Plain;
        for (var i = 0; i < pad.Buttons.Count; i++)
        {
            var k = pad.Buttons[i];
            var at = V(k.At.X, k.At.Y, 0);
            var stick = k.Other ? _other : _stick;
            b[Bone.FirstButton + i] = (k.Knob ? Matrix4x4.CreateRotationX(stick.Y * 0.42f) * Matrix4x4.CreateRotationY(stick.X * 0.42f) * Matrix4x4.CreateTranslation(0, 0, -_down[i] * 0.02f)
                : k.Shoulder ? Matrix4x4.CreateTranslation(0, -_down[i] * 0.035f, 0) : Matrix4x4.CreateTranslation(0, 0, -_down[i] * 0.032f)) * Matrix4x4.CreateTranslation(at) * padNow;
        }
        if (Thing is not null) for (var i = 0; i < 4; i++) b[i == 0 ? AvatarThings.Main : AvatarThings.One + i - 1] = _thing[i];
        b[Bone.Cup] = Matrix4x4.CreateRotationZ(-0.06f) * Matrix4x4.CreateTranslation(0.20f, 0.44f + _hop * 0.8f, 0.52f);
        var hand = Vector3.Transform(V(-(AvatarCast.Shoulder.X + AvatarCast.Upper + AvatarCast.Lower + 0.24f), AvatarCast.Shoulder.Y - 0.05f, AvatarCast.Shoulder.Z), b[Bone.HandB]);
        b[Bone.Morsel] = Matrix4x4.CreateTranslation(hand);
        for (var i = 0; i < 3; i++)
        {
            var up = (t * 0.33f + i / 3f) % 1;
            b[Bone.Snore + i] = Matrix4x4.CreateScale((0.7f + 0.9f * up) * Math.Min(1, Math.Min(up * 6, (1 - up) * 4)) * (1 - _awake)) * Matrix4x4.CreateRotationZ(MathF.Sin(t + i) * 0.2f) * Matrix4x4.CreateTranslation(HeadPlace(V(-0.55f - up * 0.35f + 0.08f * MathF.Sin(up * 9), 0.55f + up * 0.75f, 0.45f)));
        }

        Dressed(body);

        Face.Eyes = new((float)_eyes.A, _open, (float)_eyes.B, _open);
        Face.Gaze = new(_gaze.X, _gaze.Y, _size, _tears);
        Face.Brows = _brows with { W = _blush };
        Face.Mouth = _mouth;
    }

    /// <summary>Bends an arm so that its hand is where it should be. When that is too far, the arm gets a little longer, which nobody minds in somebody made of plush.</summary>
    private void Arm(int i, int s, Matrix4x4 chest)
    {
        var from = Vector3.Transform(AvatarCast.Shoulder with { X = s * AvatarCast.Shoulder.X }, chest);
        var h = _hands[i];
        var way = h.At - from;
        var far = Math.Max(0.12f, way.Length());
        way /= far;
        var stretch = Math.Max(1, far / ((AvatarCast.Upper + AvatarCast.Lower) * 0.985f));
        var (l1, l2) = (AvatarCast.Upper * stretch, AvatarCast.Lower * stretch);
        var along = Math.Clamp((far * far + l1 * l1 - l2 * l2) / (2 * far), -l1, l1);
        var out_ = V(s * 0.8f, -0.75f, -0.35f);
        out_ = Vector3.Normalize(out_ - way * Vector3.Dot(out_, way));
        var elbow = from + way * along + out_ * MathF.Sqrt(Math.Max(0, l1 * l1 - along * along));
        var (sx, sy, sz) = (AvatarCast.Shoulder.X, AvatarCast.Shoulder.Y, AvatarCast.Shoulder.Z);

        Matrix4x4 Along(float bind, Vector3 at, Vector3 to, float longer)
        {
            var x = Vector3.Normalize(to - at) * s;
            var z = Vector3.Normalize(Vector3.Cross(x, -out_));
            return Matrix4x4.CreateTranslation(-s * bind, -sy, -sz) * Matrix4x4.CreateScale(longer, 1, 1) * Basis(x, Vector3.Cross(z, x), z, at);
        }
        var b = Bones;
        b[i == 0 ? Bone.UpperA : Bone.UpperB] = Along(sx, from, elbow, stretch);
        b[i == 0 ? Bone.LowerA : Bone.LowerB] = Along(sx + AvatarCast.Upper, elbow, h.At, stretch);
        var fx = Vector3.Normalize(h.Fingers) * s;
        var fz = Vector3.Normalize(Vector3.Cross(fx, -h.Palm));
        var wrist = sx + AvatarCast.Upper + AvatarCast.Lower;
        var hand = Matrix4x4.CreateTranslation(-s * wrist, -sy, -sz) * Basis(fx, Vector3.Cross(fz, fx), fz, h.At);
        b[i == 0 ? Bone.HandA : Bone.HandB] = hand;

        // The thumb: on a button, up for "good", or beside the hand.
        var root = V(s * (wrist + 0.06f), sy, sz + 0.08f);
        var thumb = hand;
        if (_thumbsOnPad && (i == 0 || Vector3.Distance(h.At, _hands[0].At) < 1.3f && _thumbDown < 0.3f && _padUp > 0.5f))
        {
            var (at, to) = (Vector3.Transform(root, hand), Vector3.Transform(i == 0 ? _thumbA : _thumbB, PadNow()));
            if (Vector3.Distance(at, to) is > 0.03f and < 0.5f)
            {
                var z = Vector3.Normalize(to - at);
                var x = Vector3.Normalize(Vector3.Cross(V(0, 1, 0), z));
                thumb = Matrix4x4.CreateTranslation(-root) * Matrix4x4.CreateScale(1, 1, Vector3.Distance(at, to) / 0.155f) * Basis(x, Vector3.Cross(z, x), z, at);
            }
        }
        else if (i == 1 && _thumbDown > 0.01f) thumb = Matrix4x4.CreateTranslation(-root) * Matrix4x4.CreateScale(1 + 0.25f * _thumbDown, 1 + 0.25f * _thumbDown, 1 + 0.75f * _thumbDown) * Matrix4x4.CreateTranslation(root) * hand;
        b[i == 0 ? Bone.ThumbA : Bone.ThumbB] = thumb;
    }

    private static Matrix4x4 Basis(Vector3 x, Vector3 y, Vector3 z, Vector3 at) => new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
}
