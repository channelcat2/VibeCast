using System.Numerics;

namespace VibeCast.Core;

/// <summary>From where one listens in the arcade: the place of the ears, and the ways to the right and ahead. Metres, up is +Y.</summary>
public readonly record struct ArcadeEar(Vector3 At, Vector3 Right, Vector3 Ahead)
{
    public static ArcadeEar Of(Vector3 eye, Vector3 to)
    {
        var ahead = Vector3.Normalize(to - eye);
        return new(eye, Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)), ahead);
    }
}

/// <summary>Something in the arcade that goes on sounding, such as a motor. It is asked for more all the time.</summary>
public abstract class ArcadeStream
{
    public const int Rate = ArcadeMixer.Rate;
    public Vector3 At { get; set; }
    /// <summary>It is behind the glass of a machine.</summary>
    public bool Inside { get; init; }
    /// <summary>How loud it is meant to be. It gets there softly.</summary>
    public float Loud { get; set; } = 1;
    /// <summary>What is above this many vibrations a second is taken away.</summary>
    public float Bright { get; set; } = 20000;
    /// <summary>How much of it one hears from the room and not from itself: 1 is the usual, more is farther away.</summary>
    public float Echo { get; init; } = 1;
    /// <summary>Belongs to the music, which has a switch of its own.</summary>
    public bool Music { get; init; }
    /// <summary>It is over, and can be forgotten.</summary>
    public virtual bool Done => false;
    /// <summary>Writes the next piece, from about -1 to 1. Everything in <paramref name="to"/> is 0 before.</summary>
    public abstract void Fill(Span<float> to);
    internal readonly ArcadeMixer.Way Way = new();
}

/// <summary>
/// The room of the arcade for the ears. Each sound has a place: it gets quieter and duller with the distance, comes from its side, sounds muffled from
/// behind the glass of a machine, and is thrown back by the box it is in and by the hall. What comes out never gets louder than <see cref="Ceiling"/>.
/// It knows no sound output. Can be used from several threads.
/// </summary>
public sealed class ArcadeMixer
{
    public const int Rate = 48000, Piece = 480;
    public const float Ceiling = 0.72f;
    private const int Most = 40;

    /// <summary>How something comes to the ears, kept from one piece to the next so that nothing jumps.</summary>
    internal sealed class Way
    {
        public readonly float[] Now = new float[8];
        public float Hall, Box, Cut = -1, A, B;
        public bool Begun;
    }

    private sealed class Shot
    {
        public required float[] What;
        public double At, Step;
        public float Loud, Bright, Echo;
        public Vector3 Place;
        public bool Inside, Music;
        public readonly Way Way = new();
    }

    /// <summary>Where the loudspeakers stand, in degrees to the right of what one looks at. The one for the deepest sounds is left alone (999).</summary>
    private static float[] Speakers(int channels) => channels switch { 8 => [-30, 30, 0, 999, -145, 145, -90, 90], 6 => [-30, 30, 0, 999, -110, 110], _ => [-30, 30] };

    public int Channels { get; }
    /// <summary>To hold on to while several things are changed at once.</summary>
    public Lock Gate { get; } = new();
    private readonly float[] _speakers;
    private readonly List<Shot> _shots = [];
    private readonly List<ArcadeStream> _streams = [];
    private readonly float[] _one = new float[Piece], _hallIn = new float[Piece], _boxIn = new float[Piece];
    private readonly ArcadeHall _hall;
    private readonly ArcadeBox _box = new();
    private readonly Way _boxWay = new();
    private readonly ArcadeLimit _limit;
    private float _master, _music = 1, _duck = 1;
    private readonly Random _any;

    public ArcadeMixer(int channels = 2, int seed = 1)
    {
        Channels = channels is 6 or 8 ? channels : 2;
        (_speakers, _hall, _limit, _any) = (Speakers(Channels), new(Channels), new(Channels), new(seed));
    }

    public ArcadeEar Ear { get; set; } = new(new(0, 1.4f, 3), Vector3.UnitX, -Vector3.UnitZ);
    /// <summary>The middle of the machine that is played: what happens in it is also heard from its glass and its walls.</summary>
    public Vector3 Box { get; set; }
    /// <summary>How open the glass sounds, from 0 far away to 1 with one's nose at it.</summary>
    public float Near { get; set; } = 1;
    /// <summary>How loud all of it is meant to be, and how many seconds it takes from nothing to there.</summary>
    public float Loud { get; set; } = 1;
    public float Fades { get; set; } = 0.6f;
    /// <summary>Whether music and all other things can be heard.</summary>
    public bool Sounds { get; set; } = true;
    public bool Tunes { get; set; } = true;
    /// <summary>1 leaves the music alone, less makes room for something else.</summary>
    public float Duck { get; set; } = 1;
    /// <summary>Nothing can be heard any more.</summary>
    public bool Silent => Loud <= 0 && _master <= 0;
    public int Shots { get { lock (Gate) return _shots.Count; } }

    public T Add<T>(T stream) where T : ArcadeStream { lock (Gate) _streams.Add(stream); return stream; }

    /// <summary>Plays something once.</summary>
    /// <param name="inside">It is behind the glass.</param>
    /// <param name="bright">What is above is taken away: a soft contact has nothing high in it.</param>
    /// <param name="late">Begins so many seconds later.</param>
    public void Play(float[] what, Vector3 at, float loud, bool inside = false, float bright = 20000, float pitch = 1, float late = 0, float echo = 1, bool music = false)
    {
        if (loud <= 0.0005f) return;
        lock (Gate)
        {
            if (_shots.Count >= Most)
            {
                // The one that has the least left to say goes. Never one that has just begun: that would click.
                var old = _shots.Where(s => s.At > s.What.Length * 0.5).MinBy(s => s.Loud);
                if (old is null) return;
                _shots.Remove(old);
            }
            _shots.Add(new() { What = what, At = -late * Rate, Step = pitch, Loud = loud, Bright = bright, Echo = echo, Place = at, Inside = inside, Music = music });
        }
    }

    /// <summary>The next <see cref="Piece"/> moments, all channels of a moment beside each other.</summary>
    public void Mix(Span<float> into)
    {
        lock (Gate)
        {
            into[..(Piece * Channels)].Clear();
            Array.Clear(_hallIn);
            Array.Clear(_boxIn);
            _music += ((Tunes ? 1 : 0) - _music) * 0.06f;
            _duck += (Duck - _duck) * (Duck < _duck ? 0.12f : 0.012f);
            for (var i = _streams.Count - 1; i >= 0; i--)
            {
                var s = _streams[i];
                if (s.Done) { _streams.RemoveAt(i); continue; }
                Array.Clear(_one);
                s.Fill(_one);
                Send(_one, s.Way, s.At, s.Loud * Share(s.Music), s.Inside, s.Bright, s.Echo, into);
            }
            for (var i = _shots.Count - 1; i >= 0; i--)
            {
                var s = _shots[i];
                if (s.At + Piece * s.Step <= 0) { s.At += Piece * s.Step; continue; }
                for (var k = 0; k < Piece; k++, s.At += s.Step)
                {
                    var n = (int)s.At;
                    _one[k] = s.At < 0 || n + 1 >= s.What.Length ? 0 : s.What[n] + (s.What[n + 1] - s.What[n]) * (float)(s.At - n);
                }
                Send(_one, s.Way, s.Place, s.Loud * Share(s.Music), s.Inside, s.Bright, s.Echo, into);
                if (s.At + 1 >= s.What.Length) _shots.RemoveAt(i);
            }
            // The box of the machine answers, and that goes through its glass as well.
            _box.Go(_boxIn, _one);
            Send(_one, _boxWay, Box, 1, true, 20000, 1, into, false);
            _hall.Go(_hallIn, into);
            var step = Fades <= 0 ? 1 : 1 / (Fades * Rate);
            for (var i = 0; i < Piece; i++)
            {
                _master = Loud > _master ? Math.Min(Loud, _master + step) : Math.Max(Loud, _master - step);
                var m = _master * _master * (3 - 2 * _master);
                for (var c = 0; c < Channels; c++) into[i * Channels + c] *= m;
            }
            _limit.Go(into[..(Piece * Channels)]);
        }
    }
    private float Share(bool music) => music ? _music * _duck : Sounds ? 1 : 0;

    /// <summary>How loud something is at a distance: 1 where one stands when one plays.</summary>
    public static float Fall(float far) => MathF.Pow(1.6f / Math.Max(far, 0.7f), 1.15f);

    private void Send(float[] what, Way way, Vector3 at, float loud, bool inside, float bright, float echo, Span<float> into, bool boxed = true)
    {
        var d = at - Ear.At;
        var far = Math.Max(0.05f, d.Length());
        d /= far;
        var (x, z) = (Vector3.Dot(d, Ear.Right), Vector3.Dot(d, Ear.Ahead));
        // Air and carpets take the high ones first, and glass takes most of them.
        var cut = Math.Min(bright, 17000 / (1 + far * far * 0.045f));
        var glass = inside ? 0.62f + 0.38f * Near : 1;
        if (inside) cut = Math.Min(cut, 1500 + 6200 * Near * Near);
        // What is behind one is duller too.
        if (z < 0) cut *= 1 + 0.45f * z;
        if (way.Cut < 0) way.Cut = cut; else way.Cut += (cut - way.Cut) * 0.25f;
        var k = 1 - MathF.Exp(-MathF.Tau * Math.Min(way.Cut, 20000) / Rate);
        for (var i = 0; i < Piece; i++)
        {
            way.A += (what[i] - way.A) * k;
            way.B += (way.A - way.B) * k;
            what[i] = way.B;
        }
        // Few numbers that never come to an end cost a lot of time.
        if (Math.Abs(way.A) + Math.Abs(way.B) < 1e-15f) way.A = way.B = 0;

        var direct = loud * glass * Fall(far) / (0.6f + 0.4f * echo);
        Span<float> to = stackalloc float[8];
        Aim(x, z, to);
        for (var c = 0; c < Channels; c++)
        {
            var (from, till) = (way.Begun ? way.Now[c] : to[c] * direct, to[c] * direct);
            way.Now[c] = till;
            if (from == 0 && till == 0) continue;
            var g = from;
            var by = (till - from) / Piece;
            for (var i = 0; i < Piece; i++, g += by) into[i * Channels + c] += what[i] * g;
        }
        // The hall gets the same from everywhere: that is what tells how far away something is.
        var hall = loud * glass * echo * 0.30f * MathF.Pow(1.6f / Math.Max(far, 0.7f), 0.35f);
        var box = inside && boxed ? loud * 0.5f * Math.Clamp(1.6f - (at - Box).Length(), 0, 1) : 0;
        if (!way.Begun) (way.Hall, way.Box) = (hall, box);
        var (h, b) = (way.Hall, way.Box);
        var (hs, bs) = ((hall - h) / Piece, (box - b) / Piece);
        for (var i = 0; i < Piece; i++, h += hs, b += bs) { _hallIn[i] += what[i] * h; _boxIn[i] += what[i] * b; }
        (way.Hall, way.Box, way.Begun) = (hall, box, true);
    }

    /// <summary>Shares a sound among the loudspeakers, so that all together stay as loud wherever it is.</summary>
    private void Aim(float x, float z, Span<float> to)
    {
        to.Clear();
        if (Channels == 2)
        {
            // The machine fills the screen, and the loudspeakers stand beside it: a small way in the picture is a large one between them.
            var side = Math.Clamp(x * 1.7f, -0.88f, 0.88f);
            var a = (side + 1) * MathF.PI / 4;
            var back = z < 0 ? 1 + 0.25f * z : 1;
            (to[0], to[1]) = (MathF.Cos(a) * back, MathF.Sin(a) * back);
            return;
        }
        var angle = MathF.Atan2(x, z) * 180 / MathF.PI;
        if (Math.Abs(angle) < 60) angle *= 1.5f - Math.Abs(angle) / 120; // As above, and nothing changes at 60.
        // Between the two loudspeakers it lies between.
        var (l, r, dl, dr) = (-1, -1, 361f, 361f);
        for (var c = 0; c < Channels; c++)
        {
            if (_speakers[c] > 360) continue;
            var by = _speakers[c] - angle;
            by -= 360 * MathF.Floor(by / 360);
            if (by < dr) (r, dr) = (c, by);
            by = by == 0 ? 0 : 360 - by;
            if (by < dl) (l, dl) = (c, by);
        }
        if (l == r) to[l] = 1;
        else { var a = dl / Math.Max(0.001f, dl + dr) * MathF.PI / 2; (to[l], to[r]) = (MathF.Cos(a), MathF.Sin(a)); }
        // A little comes from its neighbours, or it would stick to one loudspeaker.
        var sum = 0f;
        for (var c = 0; c < Channels; c++) if (_speakers[c] < 360) { to[c] += 0.10f; sum += to[c] * to[c]; }
        sum = 1 / MathF.Sqrt(sum);
        for (var c = 0; c < Channels; c++) to[c] *= sum;
    }

    public float Any() => _any.NextSingle();
}

/// <summary>What a hall with carpets, people and machines throws back: a few early answers, and then a short and soft tail, different in each loudspeaker.</summary>
internal sealed class ArcadeHall
{
    private const int Lines = 8;
    private static readonly int[] Long = [1433, 1601, 1867, 2053, 2251, 2399, 2617, 2797];
    // When the first answers come, in thousandths of a second, one line for each channel.
    private static readonly float[][] First =
    [
        [11.3f, 19.7f, 27.1f, 38.9f], [13.1f, 17.3f, 29.9f, 36.1f], [15.7f, 24.1f, 33.3f, 41.7f], [], [21.1f, 30.7f, 39.7f, 49.3f], [22.9f, 28.3f, 42.1f, 47.9f], [17.9f, 26.3f, 35.9f, 45.1f], [18.7f, 25.1f, 37.3f, 43.7f],
    ];
    private readonly float[][] _lines = [.. Long.Select(n => new float[n])];
    private readonly int[] _at = new int[Lines];
    private readonly float[] _damp = new float[Lines], _gain;
    private readonly float[] _past = new float[4096];
    private readonly int _channels;
    private int _now;
    private float _low, _high;

    /// <param name="seconds">Until the tail is a thousandth of what it was.</param>
    public ArcadeHall(int channels, float seconds = 0.75f)
    {
        _channels = channels;
        _gain = [.. Long.Select(n => MathF.Pow(10, -3f * n / ArcadeMixer.Rate / seconds))];
    }

    public void Go(ReadOnlySpan<float> what, Span<float> into)
    {
        Span<float> o = stackalloc float[Lines];
        for (var i = 0; i < what.Length; i++)
        {
            // Nothing deep, which would only boom, and nothing sharp.
            _low += (what[i] - _low) * 0.018f;
            _high += (what[i] - _low - _high) * 0.42f;
            _past[_now & 4095] = _high;
            var sum = 0f;
            for (var k = 0; k < Lines; k++)
            {
                _damp[k] += (_lines[k][_at[k]] - _damp[k]) * 0.36f;
                o[k] = _damp[k] * _gain[k];
                sum += o[k];
            }
            var late = _past[(_now - 624) & 4095];
            for (var k = 0; k < Lines; k++)
            {
                _lines[k][_at[k]] = o[k] - sum * 2 / Lines + late * (k % 2 == 0 ? 0.35f : -0.35f) + 1e-18f;
                if (++_at[k] == Long[k]) _at[k] = 0;
            }
            for (var c = 0; c < _channels; c++)
            {
                if (First[c].Length == 0) continue;
                var early = 0f;
                for (var e = 0; e < 4; e++) early += _past[(_now - (int)(First[c][e] * 48)) & 4095] * (0.42f - 0.08f * e) * (e == 1 || e == 2 ? -1 : 1);
                // Each hears the lines in another mixture.
                var tail = 0f;
                for (var k = 0; k < Lines; k++) tail += (BitOperations.PopCount((uint)(k & (c + 1))) % 2 == 0 ? 1 : -1) * o[k];
                into[i * _channels + c] += (early * (c < 3 ? 1 : 0.8f) + tail * 0.55f) * (_channels > 2 ? 0.8f : 1);
            }
            _now++;
        }
    }
}

/// <summary>The inside of a cabinet: glass on four sides, so what happens in it comes back at once, a few times, and dies away quickly.</summary>
internal sealed class ArcadeBox
{
    private static readonly int[] Long = [113, 149, 191, 251];
    private readonly float[][] _lines = [.. Long.Select(n => new float[n])];
    private readonly int[] _at = new int[4];
    private readonly float[] _damp = new float[4];
    private float _low;
    public void Go(ReadOnlySpan<float> what, Span<float> to)
    {
        Span<float> o = stackalloc float[4];
        for (var i = 0; i < what.Length; i++)
        {
            _low += (what[i] - _low) * 0.03f;
            var x = what[i] - _low;
            var sum = 0f;
            for (var k = 0; k < 4; k++) { _damp[k] += (_lines[k][_at[k]] - _damp[k]) * 0.30f; o[k] = _damp[k] * 0.74f; sum += o[k]; }
            for (var k = 0; k < 4; k++) { _lines[k][_at[k]] = o[k] - sum / 2 + x * 0.5f + 1e-18f; if (++_at[k] == Long[k]) _at[k] = 0; }
            to[i] = (o[0] - o[1] + o[2] - o[3]) * 0.5f;
        }
    }
}

/// <summary>Sees a little ahead, and turns down before something gets too loud. All channels at once, so that nothing moves aside.</summary>
internal sealed class ArcadeLimit(int channels)
{
    private const int Ahead = 192;
    private readonly float[] _held = new float[Ahead * channels], _peaks = new float[Ahead];
    private int _at;
    private float _gain = 1;
    public void Go(Span<float> all)
    {
        for (var i = 0; i < all.Length; i += channels)
        {
            var peak = 0f;
            for (var c = 0; c < channels; c++) peak = Math.Max(peak, Math.Abs(all[i + c]));
            _peaks[_at] = peak;
            var most = 0f;
            foreach (var p in _peaks) most = Math.Max(most, p);
            var wish = most > ArcadeMixer.Ceiling ? ArcadeMixer.Ceiling / most : 1;
            _gain += (wish - _gain) * (wish < _gain ? 0.045f : 0.00016f);
            for (var c = 0; c < channels; c++)
            {
                var out_ = _held[_at * channels + c] * _gain;
                _held[_at * channels + c] = all[i + c];
                all[i + c] = Math.Clamp(out_, -ArcadeMixer.Ceiling, ArcadeMixer.Ceiling);
            }
            _at = (_at + 1) % Ahead;
        }
    }
}
