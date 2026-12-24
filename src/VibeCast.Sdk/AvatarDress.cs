using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>How a part of something that is worn moves by itself.</summary>
internal enum AvatarTwirl { None, /// <summary>Round and round, faster when it hops.</summary>
    Spin, /// <summary>Slowly around.</summary>
    Turn, /// <summary>To and fro, after the head.</summary>
    Sway, /// <summary>In the air, a little up and down.</summary>
    Float }

/// <summary>One thing to wear. A hat is made around the middle of its opening, which is 0.5 wide to each side, and things for the face around the place they sit on.</summary>
internal sealed record AvatarDress(AvatarPart[] Parts)
{
    /// <summary>What it has on without this stays there under it.</summary>
    public bool Hoodie { get; init; }
    public bool Hands { get; init; } = true;
    public bool Legs { get; init; } = true;
    public bool Tail { get; init; } = true;
    /// <summary>How high a hat is.</summary>
    public float Top { get; init; }
    public AvatarTwirl Twirl { get; init; }
    public Vector3 Pivot { get; init; }
    /// <summary>Where wings or a cape are fastened on the left, and how often they flap in a second.</summary>
    public Vector3 Back { get; init; }
    public float Flaps { get; init; }
    public float Flap { get; init; } = 0.4f;
    /// <summary>For the face: where it sits.</summary>
    public AvatarPlace Place { get; init; }
}
internal enum AvatarPlace { Eyes, Nose, Lip }

// What a character wears, and how it changes. A new hat only drops onto its head, but for a new outfit it whirls around in a cloud from which its clothes fly.
public sealed partial class Avatar
{
    private readonly AvatarDress?[] _worn = new AvatarDress?[3], _old = new AvatarDress?[3], _new = new AvatarDress?[3];
    private string _clothes = "", _has = "", _gets = "";
    private double _change = -9;
    private bool _changing, _whirl, _swapped, _landed;
    private float _tall, _spun;
    private Vector4 _way; // Where the old hat flies.

    // When what happens, in seconds since it began: for a whirl, and for a hat or something for the face alone.
    private const double Out = 0.95, Whirled = 1.55, WhirlFor = 3.0, HatFor = 2.1;
    private (double From, double To) Off => _whirl ? (0.30, 0.80) : (0.14, 0.56);
    private (double From, double To) Falls => _whirl ? (1.62, 1.95) : (0.66, 0.98);
    private float Since => (float)(_now - _change);

    /// <summary>What it wears, or will once that is made, such as "wizard.robe". Empty for only its hoodie.</summary>
    internal string Clothes => _clothes;
    /// <summary>Who it is and what it wears, as others are told: "fox:wizard.robe", or only "fox". Since version 25.</summary>
    public string Whole => _clothes.Length == 0 ? Id : Id + ":" + _clothes;
    internal bool Changing => _changing;
    /// <summary>It is in the middle of its cloud, with nothing in its hands.</summary>
    internal bool Whirls => _changing && _whirl && Since < WhirlFor - 0.3;
    /// <summary>How far what it wears reaches over the middle of its head.</summary>
    internal float Tall => _tall;
    internal bool DressReady => _has.Length == 0 || AvatarCloset.Ready(_has);

    private static readonly Dictionary<string, string> Wardrobes = [];

    /// <summary>Everybody who stands for this person wears this from now on, wherever they are drawn, and those who can be seen change their clothes.</summary>
    /// <returns>Whether that is something else than before.</returns>
    internal static bool Dress(string person, string? avatar)
    {
        var clothes = Wardrobe.Clothes(avatar);
        lock (Known) if (Wardrobes.GetValueOrDefault(person, "") == clothes) return false; else Wardrobes[person] = clothes;
        AvatarView.TellAll(person, a => a.Wear(avatar));
        return true;
    }

    /// <summary>What somebody wears now, also while the server doesn't know it yet.</summary>
    internal static string LookOf(Person p)
    {
        lock (Known) return Wardrobes.TryGetValue(p.Id, out var clothes) ? Wardrobe.Dress(IdOf(p.Avatar, p.Face), clothes) : LookOf(p.Avatar, p.Face);
    }

    private void WearOwn(string person)
    {
        string? clothes;
        lock (Known) if (!Wardrobes.TryGetValue(person, out clothes)) return;
        Wear(":" + clothes, _clock == 0);
    }

    /// <summary>Puts on what this avatar wears, such as "fox:wizard.robe", and takes everything else off. It is seen to do so, as soon as that is made. Since version 25.</summary>
    /// <param name="now">It has had it on all along.</param>
    public void Wear(string? avatar, bool now = false)
    {
        var clothes = Wardrobe.Clothes(avatar);
        if (clothes == _clothes && !now) return;
        _clothes = clothes;
        AvatarCloset.Warm(clothes);
        if (!now) return;
        (_has, _changing, _change) = (clothes, false, -9);
        // Until it is made, nobody is drawn.
        if (!AvatarCloset.Ready(clothes)) { Array.Clear(_worn); _late = true; return; }
        AvatarCloset.Set(clothes, _worn);
        _tall = 0;
    }
    private bool _late;

    private void Begin()
    {
        if (_late && AvatarCloset.Ready(_has)) { AvatarCloset.Set(_has, _worn); (_late, _tall) = (false, 0); }
        if (_late || _clothes == _has || !AvatarCloset.Ready(_clothes) || !AvatarCloset.CloudReady) return;
        if (_changing && Since < (_whirl ? 1.9 : 1.0)) return;
        _worn.CopyTo(_old, 0);
        AvatarCloset.Set(_clothes, _new);
        (_gets, _changing, _change, _swapped, _landed, _whirl) = (_clothes, true, _now, false, false, _old[1] != _new[1]);
        _way = new(_random.Next(2) == 0 ? -1 : 1, 0.6f + 0.6f * _random.NextSingle(), 5 + 4 * _random.NextSingle(), _random.NextSingle());
        if (_whirl) (_gunEnd, _aimEnd, _drawn) = (-9, -9, 0);
        if (_mood != Mood.None && _now < _moodEnd) _moodEnd = _now;
    }

    private void Dressing(float dt, ref Hand a, ref Hand b, ref (Eye, Eye) eyes, ref Vector4 mouth, ref Vector4 brows, ref float size, ref float jaw, ref float hop, ref float lean, ref float tilt, ref float roll, ref float pitch, ref float yaw, ref Vector2 gaze, ref float ears, ref float blush)
    {
        Begin();
        var fit = AvatarCast.Of(Id).Fit;
        _tall = _tall == 0 && _worn[0] is { } first ? fit.Up + first.Top * fit.Size : To(_tall, _worn[0] is { } h ? fit.Up + h.Top * fit.Size : 0, 5, dt);
        if (!_changing) return;
        var t = Since;
        if (t > (_whirl ? WhirlFor : HatFor)) { _changing = false; return; }
        var hats = _old[0] != _new[0];
        // The hat goes on in the air, everything else in the thick of it.
        if (!_swapped && t > (_whirl ? Out : _old[2] != _new[2] && !hats ? 0.48 : 0.60)) { _swapped = true; _new.CopyTo(_worn, 0); _has = _gets; }
        if (hats && _new[0] is not null && !_landed && t > Falls.To) { _landed = true; _hopSpeed -= 1.5f; }
        if (Thing is not null && !_whirl) return; // Its hands are busy with that, so only the hat comes.
        (yaw, gaze, blush) = (0, Vector2.Zero, 0.6f);
        (HasCup, HasMorsel) = (HasCup && !_whirl, false);
        var bump = _landed ? MathF.Exp(-(t - (float)Falls.To) * 7) : 0;
        if (_whirl && t < 1.62f)
        {
            if (t < 0.32f)
            {
                // Looks down at itself, and has an idea.
                (eyes, gaze, pitch, brows, mouth) = ((Eye.Open, Eye.Open), new(0, -0.9f), 0.20f, new(0.6f, -0.1f, 0.8f, 0), new(0.7f, 0, 0.7f, 0));
                (hop, tilt, size) = (-0.05f, 0.08f, 1.1f);
                a = Lap(1); b = Lap(-1);
                return;
            }
            // Arms and all go around.
            eyes = (t * 5) % 1 < 0.5f ? (Eye.Tight, Eye.Tight) : (Eye.Open, Eye.Open);
            (mouth, jaw, ears, size) = (new(0.5f, 0.75f, 0.9f, 0.6f), 0.8f, 0.9f, 1.25f);
            (roll, lean, tilt, pitch) = (0.16f * MathF.Sin(t * 21), 0.10f * MathF.Sin(t * 17), 0, -0.06f);
            hop = 0.05f + 0.07f * MathF.Abs(MathF.Sin(t * 14));
            a = new() { At = V(0.95f, 1.00f + 0.30f * MathF.Sin(t * 23), 0.25f), Fingers = V(1, 0.4f, 0.2f), Palm = V(0, -1, 0) };
            b = new() { At = V(-0.95f, 1.00f + 0.30f * MathF.Sin(t * 19 + 1), 0.25f), Fingers = V(-1, 0.4f, 0.2f), Palm = V(0, -1, 0) };
            return;
        }
        if (hats && _new[0] is not null && t < Falls.To + 0.12)
        {
            // It sees it come, and holds still for it.
            (eyes, gaze, pitch, size, brows, mouth) = ((Eye.Open, Eye.Open), new(0, 1), -0.10f, 1.2f, new(0.9f, 0, 0.8f, 0), new(0.3f, 0.35f, 0.6f, 0.6f));
            if (t > Falls.To) (eyes, pitch) = ((Eye.Tight, Eye.Tight), 0.16f);
            if (_whirl) { a = new() { At = V(0.86f, 0.70f, 0.40f), Fingers = V(0.8f, 0.2f, 0.4f), Palm = V(0, -1, 0) }; b = new() { At = V(-0.86f, 0.70f, 0.40f), Fingers = V(-0.8f, 0.2f, 0.4f), Palm = V(0, -1, 0) }; }
            return;
        }
        var left = (float)((_whirl ? WhirlFor : HatFor) - t);
        var beat = t - (_whirl ? 1.62f : 0.95f);
        (pitch, blush, ears) = (0.20f * bump - 0.04f, 0.8f, 0.6f);
        if (_whirl)
        {
            // Here it is!
            eyes = beat < 0.95f ? (Eye.Star, Eye.Star) : (Eye.Happy, Eye.Happy);
            (mouth, jaw, size, roll, tilt) = (new(1, 0.8f, 1.2f, 0), 0.7f, 1.2f, 0.08f * MathF.Sin(beat * 7), -0.08f);
            hop = beat < 0.5f && !hats ? 0.18f * MathF.Sin(beat / 0.5f * MathF.PI) : 0.05f * MathF.Abs(MathF.Sin(beat * 7));
            var up = 0.06f * MathF.Sin(beat * 16);
            a = new() { At = V(1.02f, 1.30f + up, 0.36f), Fingers = V(0.7f, 0.8f, 0.1f), Palm = V(-0.2f, 0, 1) };
            b = new() { At = V(-1.02f, 1.30f - up, 0.36f), Fingers = V(-0.7f, 0.8f, 0.1f), Palm = V(0.2f, 0, 1) };
            if (left < 0.45f) { a = Lap(1); b = Lap(-1); hop = 0; }
            return;
        }
        // It feels whether it sits well, and likes it. Whoever plays keeps their hands where they are.
        var gone = hats ? _new[0] is null : _new[2] is null;
        eyes = gone ? (Eye.Open, Eye.Open) : beat is > 0.35f and < 0.75f ? (Eye.Open, Eye.Tight) : (Eye.Happy, Eye.Happy);
        (mouth, roll) = (gone ? new(0.2f, 0.25f, 0.55f, 0.8f) : new(1, 0.45f, 1.1f, 0), 0.12f * MathF.Sin(beat * 6));
        if (gone) (gaze, brows) = (new(0, 0.9f), new(0.8f, -0.3f, 0.8f, 0));
        if (left > 0.4f && Act != AvatarAct.Play) b = hats ? new() { At = HeadPlace(V(-0.86f, fit.Up - 0.04f, 0.40f)), Fingers = V(0.4f, 0.9f, 0), Palm = V(0.8f, -0.2f, 0) } : new() { At = HeadPlace(V(-0.74f, -0.02f, 0.66f)), Fingers = V(0.6f, 0.8f, 0.1f), Palm = V(0.6f, 0, -0.6f) };
    }

    // ---- Where all of it is ----

    private static float Part(double t, double from, double to) => (float)Math.Clamp((t - from) / (to - from), 0, 1);

    /// <summary>The bones of what it wears, after all others.</summary>
    private void Dressed(AvatarBody body)
    {
        var (b, t, now) = (Bones, Since, (float)_now + _phase);
        var head = b[Bone.Head];
        var fit = body.Fit;
        // The old hat flies away, and the new one falls from above and gives a little when it lands.
        var hat = Matrix4x4.Identity;
        if (_changing && _old[0] != _new[0])
        {
            if (!_swapped)
            {
                var x = Part(t, Off.From, Off.To);
                hat = Matrix4x4.CreateRotationZ(-_way.X * _way.Z * x) * Matrix4x4.CreateRotationX(x * 2 * _way.W) * Matrix4x4.CreateTranslation(_way.X * _way.Y * x * 1.6f, x * (3.4f - 0.8f * x), 0.3f * x);
            }
            else
            {
                var x = Part(t, Falls.From, Falls.To);
                var after = Math.Max(0, t - (float)Falls.To);
                var give = x < 1 ? 0 : MathF.Exp(-after * 9) * MathF.Cos(after * 26);
                hat = Matrix4x4.CreateScale(1 + 0.16f * give, 1 - 0.28f * give, 1 + 0.16f * give) * Matrix4x4.CreateRotationZ(0.5f * (1 - x) * MathF.Sin(t * 13)) * Matrix4x4.CreateTranslation(0, 2.6f * (1 - x * x), 0);
            }
        }
        var tilt = Matrix4x4.CreateRotationX(-fit.Back) * Matrix4x4.CreateRotationZ(-fit.Side);
        var onHead = Matrix4x4.CreateScale(fit.Size) * tilt * Matrix4x4.CreateTranslation(0, fit.Up, fit.Front) * head;
        b[Bone.Hat] = hat * onHead;
        if (_worn[0] is { Twirl: not AvatarTwirl.None } h)
        {
            _spun = (_spun + _span * (h.Twirl == AvatarTwirl.Spin ? 5 + 18 * Math.Min(1, Math.Abs(_hopSpeed) + _hot) : 0.9f)) % MathF.Tau;
            var own = h.Twirl switch
            {
                AvatarTwirl.Spin or AvatarTwirl.Turn => Matrix4x4.CreateRotationY(_spun),
                AvatarTwirl.Sway => Matrix4x4.CreateRotationZ(MathF.Sin(now * 2.3f) * 0.07f + (_roll - _lean) * 0.5f) * Matrix4x4.CreateRotationX(MathF.Sin(now * 1.7f) * 0.04f - _hopSpeed * 0.22f),
                _ => Matrix4x4.CreateRotationZ(0.09f * MathF.Sin(now * 1.9f) + _roll * 0.4f) * Matrix4x4.CreateRotationY(0.25f * MathF.Sin(now * 0.8f)) * Matrix4x4.CreateTranslation(0.05f * MathF.Sin(now * 1.3f), 0.05f * MathF.Sin(now * 2.6f) - _hopSpeed * 0.05f, 0),
            };
            b[Bone.Twirl] = Matrix4x4.CreateTranslation(-h.Pivot) * own * Matrix4x4.CreateTranslation(h.Pivot) * b[Bone.Hat];
        }
        if (_worn[2] is { } f)
        {
            var at = f.Place switch { AvatarPlace.Eyes => body.EyesAt, AvatarPlace.Nose => body.NoseAt, _ => body.LipAt };
            // Glasses are as wide as the eyes are apart.
            var wide = f.Place == AvatarPlace.Eyes ? Math.Clamp(body.Face.EyeX / 0.32f, 0.72f, 1.35f) : Math.Clamp(body.Face.EyeX / 0.32f, 0.8f, 1.1f);
            var off = Matrix4x4.Identity;
            if (_changing && _old[2] != _new[2])
            {
                var x = _whirl ? _swapped ? 1 - Part(t, 1.0, 1.2) : Part(t, 0.6, 0.9) : _swapped ? 1 - Part(t, 0.55, 0.85) : Part(t, 0.10, 0.42);
                off = Matrix4x4.CreateScale(1 - 0.8f * x * x) * Matrix4x4.CreateRotationZ(_way.X * 2.2f * x) * Matrix4x4.CreateTranslation(_way.X * 0.3f * x, 0.9f * x, 0.7f * x);
            }
            b[Bone.Front] = Matrix4x4.CreateScale(wide) * off * Matrix4x4.CreateTranslation(at) * head;
        }
        if (_worn[1] is { Flaps: > 0 } wings)
            for (var i = 0; i < 2; i++)
            {
                var p = wings.Back with { X = i == 0 ? wings.Back.X : -wings.Back.X };
                var way = wings.Flap * MathF.Sin(now * wings.Flaps * MathF.Tau) * (1 + Math.Min(1.5f, Math.Abs(_hopSpeed))) + _hopSpeed * 0.10f;
                b[Bone.BackA + i] = Matrix4x4.CreateTranslation(-p) * Matrix4x4.CreateRotationZ((i == 0 ? 1 : -1) * way) * Matrix4x4.CreateTranslation(p) * b[Bone.Chest];
            }
        if (!Whirls) return;

        // All of it goes around, first slowly, then as fast as it can, and stops with a jerk.
        var turn = Matrix4x4.CreateRotationY(MathF.Tau * 5 * Ease((t - 0.30) / 1.30));
        for (var i = 0; i <= Bone.Dangle; i++) b[i] *= turn;
        for (var i = Bone.Hat; i < Bone.Count; i++) b[i] *= turn;
        var thick = Ease((t - 0.28) / 0.34);
        var bursts = Part(t, Whirled - 0.08, Whirled + 0.42);
        for (var i = 0; i < AvatarCloset.Puffs; i++)
        {
            var (row, one) = (i % 2, i * 0.618f % 1);
            var angle = i * MathF.Tau / AvatarCloset.Puffs + t * 11;
            var far = (row == 0 ? 0.72f : 0.80f) + 0.10f * MathF.Sin(t * 9 + i * 2.1f) + 0.9f * bursts;
            var scale = thick * (0.85f + 0.30f * MathF.Sin(t * 12 + i * 1.7f) * 0.5f + 0.25f * one) * (1 - bursts * bursts);
            b[Bone.FirstButton + i] = Matrix4x4.CreateScale(scale < 0.03f ? 0 : scale) * Matrix4x4.CreateRotationZ(t * 4 + i) * Matrix4x4.CreateTranslation(MathF.Sin(angle) * far, (row == 0 ? 0.12f : 0.72f) + 0.16f * one + 0.5f * bursts * one, MathF.Cos(angle) * far * 0.85f + 0.12f);
        }
        for (var i = 0; i < AvatarCloset.Flying; i++)
        {
            // Out of the cloud in a high bow, one after the other.
            var x = t - 0.55f - i * 0.13f;
            var side = i % 2 == 0 ? 1 : -1;
            var k = Bone.FirstButton + AvatarCloset.Puffs + i;
            b[k] = x is < 0 or > 1.3f ? Matrix4x4.CreateScale(0) : Matrix4x4.CreateScale(Math.Min(1, x * 7) * Math.Min(1, (1.3f - x) * 5)) * Matrix4x4.CreateRotationZ(side * x * (6 + i)) * Matrix4x4.CreateRotationY(x * 3)
                * Matrix4x4.CreateTranslation(side * (0.35f + (0.62f + 0.09f * i) * x), 0.75f + (3.2f + 0.15f * (i % 3)) * x - 3.1f * x * x, 0.72f + 0.25f * x);
        }
    }

    /// <summary>A controller is seen in its hands.</summary>
    internal bool HoldsPad => HasPad && !HasGun && !Whirls && Thing is null;

    /// <summary>All that can be seen of it now, and how much of its own light each piece has.</summary>
    internal void Pieces(AvatarBody body, bool chair, Action<AvatarPart, float> add)
    {
        float Light(AvatarPart p) => p.Blinks <= 0 ? 0 : Math.Clamp(0.5f + 2.5f * MathF.Sin(((float)_now * p.Blinks + p.Later) * MathF.Tau), 0, 1) * 1.3f;
        var (hat, dress, front) = (_worn[0], _worn[1], _worn[2]);
        // One that flew away is gone, and one that comes is not there yet.
        if (_changing && _old[0] != _new[0] && (_swapped ? Since < Falls.From : Since > Off.To)) hat = null;
        if (Thing == EmojiAct.Crown && _now - _moodStart > 0.62) hat = null; // The crown takes its place as it lands.
        foreach (var p in body.Parts)
        {
            if (p.Cap && hat is not null || dress is { Tail: false } && p.Mesh.Points[0].One == Bone.Tail) continue;
            add(p, 0);
        }
        if (dress is null or { Hoodie: true }) foreach (var p in body.Hoodie) add(p, 0);
        if (dress is null or { Hands: true }) add(body.Hands, 0);
        if (body.Legs is { } legs && dress is null or { Legs: true }) add(body.Legs!, 0);
        foreach (var worn in new[] { hat, dress, front })
            if (worn is not null)
                foreach (var p in worn.Parts)
                    if (body.Legs is not null || p.Mesh.Points[0] is not { One: Bone.Hips, Two: Bone.LegA or Bone.LegB }) add(body.Own(p), Light(p));
        var props = AvatarCast.Props.Value;
        if (chair && Seated) add(props[0], 0);
        if (HasCup) { add(props[1], 0); add(props[2], 0); }
        if (HasMorsel) add(props[3], 0);
        if (Snores) for (var i = 4; i < 7; i++) add(props[i], 0);
        if (Whirls) foreach (var p in AvatarCloset.Cloud.Value) add(p, 0);
        else if (HasGun) foreach (var p in (HasLaser ? AvatarCast.Laser : AvatarCast.Gun).Value) add(p, 0);
        else if (Thing is { } thing) { foreach (var p in AvatarThings.Of(thing, ThingMirrored) ?? []) add(p, 0); }
        else if (HasPad)
        {
            // The body comes first. A button lights up while it is held, or from afar nobody saw it.
            var pad = (Pad ?? AvatarPad.Plain).Parts;
            for (var i = 0; i < pad.Length; i++) add(pad[i], i > 0 ? Held(i - 1) : 0);
        }
    }
}
