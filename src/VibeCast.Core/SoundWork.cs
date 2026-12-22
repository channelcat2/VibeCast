namespace VibeCast.Core;

/// <summary>Where a loudspeaker stands. Side and Back are the two pairs of a 7.1 set. A 5.1 set has one of them.</summary>
public enum Speaker { FrontLeft, FrontRight, Centre, Bass, SideLeft, SideRight, BackLeft, BackRight, BackCentre }

/// <summary>
/// A sound mode at work on one film or game. It looks at the pitches of the sound a hundred times a second. What is alike left and right, mostly
/// voices, belongs to the middle. What differs, such as echo, crowds and rain, belongs around the listener. Each part then goes to
/// its speakers. Taken together they are the sound that came in, so nothing is lost when a part is judged wrongly.
/// Used by one thread, except for <see cref="Choice"/>. It allocates nothing while it works.
/// </summary>
public sealed class SoundWork
{
    private const int Slots = 9, Buses = 10, DerivedLeft = 8, DerivedRight = 9, Look = 128;
    private const float Half = 0.70710678f;

    private readonly int _rate, _size, _hop, _bins;
    private readonly int[] _in, _out;
    private readonly bool _hasCentre, _hasAround, _mono, _bothIn, _inBack;
    private readonly bool _outCentre, _outSide, _outBack, _outBackCentre, _both;
    private readonly Fourier _fourier;
    private readonly float[] _window, _voiceShape, _lowShelf, _around, _voiceGain, _restGain;
    private (float, float, float) _toned = (-1, -1, -1);
    private readonly float[][] _past = Rows(Slots), _add = Rows(Buses), _re, _im, _ready;
    private readonly bool[] _uses = new bool[Slots];
    private readonly float[] _workRe, _workIm, _speakers = new float[Slots], _sent = new float[Slots];
    private readonly Pair _front, _back;
    private readonly Delay _sideLeft, _sideRight, _backLeft, _backRight;
    private readonly Smear _smearLeft, _smearRight;
    private readonly Hall _hall;
    private readonly Limiter _limiter;
    private readonly float _glide, _attack, _release, _gainGlide, _detect;
    private float _loud = 1e-4f, _nightGain = 1;
    private const int Calm = 8;
    private readonly bool _passes;
    private int _at, _calm, _warm;
    private bool _passing;
    private SoundMix _mix;
    private volatile SoundChoice _choice;
    private SoundChoice _known;
    private SoundMix _wanted, _before;

    /// <summary>What to do. Can be changed at any time, from any thread.</summary>
    public SoundChoice Choice { get => _choice; set => _choice = value; }

    /// <summary>How many samples later sound comes out than it went in.</summary>
    public int Delayed => _size + Look - 1;

    /// <param name="quick">For games: comes out after about 12 ms instead of 45, and tells deep sounds apart less well.</param>
    public SoundWork(int rate, IReadOnlyList<Speaker> from, IReadOnlyList<Speaker> to, SoundChoice choice, bool quick = false)
    {
        (_rate, _choice, _known, _mix) = (rate, choice, choice, choice.Mix);
        _wanted = _mix;
        _in = [.. from.Select(s => (int)s)];
        _out = [.. to.Select(s => (int)s)];
        _size = quick ? 512 : 2048;
        while (_size * 50000L < rate * (quick ? 512L : 2048L)) _size *= 2;
        (_hop, _bins) = (_size / 4, _size / 2 + 1);

        bool From(Speaker s) => _in.Contains((int)s);
        bool To(Speaker s) => _out.Contains((int)s);
        _mono = _in.Length == 1;
        _passes = !_mono && _in.All(_out.Contains);
        _passing = _passes && _mix.Nothing;
        if (_passing) _calm = Calm;
        _hasCentre = !_mono && From(Speaker.Centre);
        _inBack = From(Speaker.BackLeft);
        _bothIn = _inBack && From(Speaker.SideLeft);
        _hasAround = _inBack || From(Speaker.SideLeft) || From(Speaker.BackCentre);
        (_outCentre, _outSide, _outBack, _outBackCentre) = (To(Speaker.Centre), To(Speaker.SideLeft), To(Speaker.BackLeft), To(Speaker.BackCentre));
        _both = _outSide && (_outBack || _outBackCentre);
        foreach (var s in _in) _uses[s] = true;
        if (_mono) _uses[0] = _uses[1] = true;

        _fourier = new(_size);
        _window = new float[_size];
        for (var i = 0; i < _size; i++) _window[i] = MathF.Sin(MathF.PI * (i + 0.5f) / _size); // Its square, four times over each other, is even.
        for (var i = 0; i < Slots; i++) _past[i] = new float[Look + _size]; // The oldest are only for passing sound on.
        for (var i = 0; i < Buses; i++) _add[i] = new float[_size + _hop];
        _re = Rows(Buses, _bins);
        _im = Rows(Buses, _bins);
        _ready = Rows(_out.Length, _hop);
        (_workRe, _workIm) = (new float[_size], new float[_size]);
        (_front, _back) = (new(_bins), new(_bins));

        (_voiceShape, _lowShelf, _around, _voiceGain, _restGain) = (new float[_bins], new float[_bins], new float[_bins], new float[_bins], new float[_bins]);
        for (var k = 0; k < _bins; k++)
        {
            var hz = (float)k * rate / _size;
            _voiceShape[k] = Rise(hz, 140, 380) * (1 - 0.75f * Rise(hz, 5000, 9000)) * (1 + 0.25f * Rise(hz, 1500, 2500) * (1 - Rise(hz, 3800, 5500)));
            _lowShelf[k] = 1 - Rise(hz, 70, 200);
            _around[k] = Rise(hz, 80, 220); // Deep sound stays in front.
        }

        float After(double seconds, int samples) => (float)(1 - Math.Exp(-samples / (seconds * rate)));
        _glide = After(0.06, _hop);
        _front.Speed = After(quick ? 0.035 : 0.055, _hop);
        _back.Speed = _front.Speed;
        (_attack, _release, _gainGlide, _detect) = (After(0.012, 1), After(0.5, 1), After(0.02, 1), After(1 / (2 * Math.PI * 120), 1));
        int Ms(double ms) => Math.Max(1, (int)(ms * rate / 1000));
        // Later than the front, so that the ear still finds the sound there. Not alike, so that the room does not sound like one point.
        (_sideLeft, _sideRight, _backLeft, _backRight) = (new(Ms(10.3)), new(Ms(11.9)), new(Ms(17.1)), new(Ms(19.3)));
        (_smearLeft, _smearRight) = (new(Ms(4.7), Ms(7.9)), new(Ms(5.3), Ms(8.7)));
        _hall = new(rate);
        _hall.Set(_mix.HallSize, _mix.HallTime);
        _limiter = new(Look, _out.Length);
    }

    private static float[][] Rows(int n, int length = 0) => [.. Enumerable.Range(0, n).Select(_ => new float[length])];
    private static float Rise(float v, float from, float to) { var t = Math.Clamp((v - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Forgets what it has heard, after a jump to another place.</summary>
    public void Flush()
    {
        foreach (var p in _past) Array.Clear(p);
        foreach (var p in _ready) Array.Clear(p);
        (_at, _warm) = (0, 0);
        Forget();
    }

    private void Forget()
    {
        foreach (var p in _add) Array.Clear(p);
        foreach (var d in new[] { _sideLeft, _sideRight, _backLeft, _backRight }) d.Clear();
        _smearLeft.Clear(); _smearRight.Clear(); _hall.Clear(); _limiter.Clear(); _front.Clear(); _back.Clear();
        (_loud, _nightGain) = (1e-4f, 1);
    }

    /// <summary>As many samples come out as go in, for each speaker in turn.</summary>
    public void Work(ReadOnlySpan<float> input, Span<float> output)
    {
        var frames = input.Length / _in.Length;
        for (var done = 0; done < frames;)
        {
            var now = Math.Min(frames - done, _hop - _at);
            for (var c = 0; c < _in.Length; c++)
            {
                var to = _past[_in[c]];
                for (int i = 0, from = done * _in.Length + c, at = Look + _size - _hop + _at; i < now; i++, from += _in.Length, at++) { var v = input[from]; to[at] = float.IsFinite(v) ? v : 0; }
            }
            for (var c = 0; c < _out.Length; c++)
            {
                var from = _ready[c];
                for (int i = 0, to = done * _out.Length + c; i < now; i++, to += _out.Length) output[to] = from[_at + i];
            }
            done += now;
            if ((_at += now) == _hop) { _at = 0; Turn(); }
        }
    }

    private void Turn()
    {
        if (_choice is var choice && choice != _known) (_known, _wanted) = (choice, choice.Mix);
        var nothing = _wanted.Nothing;
        _calm = nothing && _mix.Nothing ? Math.Min(_calm + 1, Calm) : _passing ? Calm : 0;
        if (_passes && _calm == Calm)
        {
            if (!_passing) { Forget(); (_passing, _warm) = (true, 0); }
            // The other way takes a few turns until it is complete, and has the sound for this one meanwhile.
            if (nothing) _warm = 0;
            else { Work(false); if (++_warm == 6) (_passing, _calm) = (false, 0); }
            Pass();
        }
        else Work(true);
        Keep();
    }

    private void Work(bool turning)
    {
        var size = _mix.HallSize;
        _before = _mix;
        if (turning) _mix = SoundMix.Between(_mix, _wanted, _glide);
        if (_mix.HallSize != size) _hall.Clear();
        _hall.Set(_mix.HallSize, _mix.HallTime);

        if (_mono)
        {
            var one = _past[_in[0]];
            if (_in[0] != 0) one.CopyTo(_past[0], 0);
            for (var i = 0; i < one.Length; i++) _past[0][i] *= Half;
            _past[0].CopyTo(_past[1], 0);
        }
        Forward(0, 1);
        if (!_mono) { Forward(2, 3); Forward(4, 5); Forward(6, 7); Forward(8, 8); }
        if (_mono) for (var i = 0; i < _past[0].Length; i++) _past[0][i] *= 1 / Half;

        if (!_mono && _uses[8]) for (var k = 0; k < _bins; k++)
        {
            // One speaker straight behind counts as both.
            _re[6][k] += _re[8][k] * Half; _im[6][k] += _im[8][k] * Half;
            _re[7][k] += _re[8][k] * Half; _im[7][k] += _im[8][k] * Half;
        }
        Array.Clear(_re[8]); Array.Clear(_im[8]); Array.Clear(_re[9]); Array.Clear(_im[9]);
        if (_mono) for (var b = 2; b < 8; b++) { Array.Clear(_re[b]); Array.Clear(_im[b]); }

        Front();
        if (_hasAround && !_bothIn) Behind();
        Tone();
        for (var b = 0; b < Buses; b += 2) if (_hasAround || b is not (4 or 6)) Back(b, b + 1); // Those two are silent then.
        Mix();

        if (_mono) { if (_in[0] != 0) Array.Clear(_past[0]); Array.Clear(_past[1]); }
    }

    /// <summary>With everything off, sound is passed on to the last bit, only later. So a film can keep its place in time while modes come and go.</summary>
    private void Pass()
    {
        for (var c = 0; c < _out.Length; c++)
        {
            if (_uses[_out[c]]) Array.Copy(_past[_out[c]], 1, _ready[c], 0, _hop);
            else Array.Clear(_ready[c]);
        }
    }

    private void Keep()
    {
        foreach (var s in _in) Array.Copy(_past[s], _hop, _past[s], 0, _past[s].Length - _hop);
    }

    /// <summary>Two channels with one transform.</summary>
    private void Forward(int a, int b)
    {
        if (!_uses[a] && !_uses[b]) { Array.Clear(_re[a]); Array.Clear(_im[a]); Array.Clear(_re[b]); Array.Clear(_im[b]); return; }
        var (x, y, one) = (_past[a], _past[b], a == b);
        for (var i = 0; i < _size; i++) (_workRe[i], _workIm[i]) = (x[Look + i] * _window[i], one ? 0 : y[Look + i] * _window[i]);
        _fourier.Do(_workRe, _workIm);
        var (ar, ai, br, bi) = (_re[a], _im[a], _re[b], _im[b]);
        for (var k = 0; k < _bins; k++)
        {
            var n = (_size - k) & (_size - 1);
            var (pr, pi, qr, qi) = (_workRe[k], _workIm[k], _workRe[n], _workIm[n]);
            if (!one) (br[k], bi[k]) = ((pi + qi) / 2, (qr - pr) / 2);
            (ar[k], ai[k]) = ((pr + qr) / 2, (pi - qi) / 2);
        }
    }

    private void Back(int a, int b)
    {
        var (ar, ai, br, bi) = (_re[a], _im[a], _re[b], _im[b]);
        // The transform there and back is the same with real and imaginary part exchanged.
        for (var k = 0; k < _bins; k++)
        {
            var n = (_size - k) & (_size - 1);
            (_workRe[k], _workIm[k]) = (ar[k] - bi[k], ai[k] + br[k]);
            if (n != k) (_workRe[n], _workIm[n]) = (ar[k] + bi[k], br[k] - ai[k]);
        }
        _fourier.Do(_workIm, _workRe);
        var (x, y, scale) = (_add[a], _add[b], 0.5f / _size);
        for (var i = 0; i < _size; i++)
        {
            var w = _window[i] * scale;
            x[i] += _workRe[i] * w;
            y[i] += _workIm[i] * w;
        }
    }

    /// <summary>Takes the two front channels apart.</summary>
    private void Front()
    {
        var m = _mix;
        var (lr, li, rr, ri, cr, ci) = (_re[0], _im[0], _re[1], _im[1], _re[2], _im[2]);
        var (dlr, dli, drr, dri) = (_re[DerivedLeft], _im[DerivedLeft], _re[DerivedRight], _im[DerivedRight]);
        var find = !_hasAround && (m.Ambience > 0 || m.Wide > 0);
        var middle = !_hasCentre && (m.Centre > 0 || m.Voice > 0 || m.Duck > 0);
        if (!find && !middle) return;
        _front.Look(lr, li, rr, ri);
        for (var k = 0; k < _bins; k++)
        {
            var (alike, differ, against, left) = _front.At(k);
            var (l, l2, r, r2) = (lr[k], li[k], rr[k], ri[k]);
            if (middle)
            {
                var (mr, mi) = ((l + r) * 0.5f * alike, (l2 + r2) * 0.5f * alike);
                l -= mr; r -= mr; l2 -= mi; r2 -= mi;
                // Kept at double its share here. Tone makes voices louder and gives the front back what does not go to the middle.
                cr[k] = mr * 2 * Half; ci[k] = mi * 2 * Half;
            }
            if (find)
            {
                var deep = _around[k];
                var (d, a) = (differ * m.Ambience * deep, against * 1.1f * deep);
                var (wl, wr) = (Math.Max(0, left) * m.Wide * 0.8f * deep, Math.Max(0, -left) * m.Wide * 0.8f * deep);
                var (gl, gr) = (d + a + wl, d - a + wr); // Dolby Surround hides its rear channel in what is opposite left and right.
                (dlr[k], dli[k], drr[k], dri[k]) = (l * gl, l2 * gl, r * gr, r2 * gr);
                float Rest(float w) { var t = Math.Min(0.92f, m.Take * differ + against * 0.85f * Math.Min(1, m.Ambience) + w * 0.6f) * deep; return MathF.Sqrt(1 - t * t); }
                var (kl, kr) = (Rest(wl), Rest(wr));
                l *= kl; l2 *= kl; r *= kr; r2 *= kr;
            }
            (lr[k], li[k], rr[k], ri[k]) = (l, l2, r, r2);
        }
    }

    /// <summary>Spreads the two rear channels of a 5.1 film over the four of a 7.1 set.</summary>
    private void Behind()
    {
        var share = _both ? _mix.Rears : 0;
        if (share <= 0) return;
        var (a, b) = _inBack || _uses[8] ? (6, 7) : (4, 5);
        var (lr, li, rr, ri) = (_re[a], _im[a], _re[b], _im[b]);
        _back.Look(lr, li, rr, ri);
        for (var k = 0; k < _bins; k++)
        {
            var alike = _back.At(k).Alike;
            var (l, l2, r, r2) = (lr[k], li[k], rr[k], ri[k]);
            var (mr, mi) = ((l + r) * 0.5f * alike, (l2 + r2) * 0.5f * alike);
            var stay = 1 - share;
            void Put(int side, int back, float v, float v2)
            {
                // What is alike in both belongs straight behind, the rest mostly beside.
                var (s, s2, h, h2) = ((v - mr) * 0.87f, (v2 - mi) * 0.87f, (v - mr) * 0.5f + mr, (v2 - mi) * 0.5f + mi);
                var (o, o2) = (v * stay, v2 * stay);
                (_re[side][k], _im[side][k]) = (s * share + (side == a || side == b ? o : 0), s2 * share + (side == a || side == b ? o2 : 0));
                (_re[back][k], _im[back][k]) = (h * share + (back == a || back == b ? o : 0), h2 * share + (back == a || back == b ? o2 : 0));
            }
            Put(4, 6, l, l2);
            Put(5, 7, r, r2);
        }
    }

    /// <summary>Clearer voices, and less bass at night.</summary>
    private void Tone()
    {
        var m = _mix;
        var give = !_hasCentre ? (1 - m.Centre) * Half : 0;
        var plain = m.Voice <= 0 && m.Duck <= 0 && m.Night <= 0;
        if (plain && give <= 0) return;
        var bass = MathF.Pow(10, (-m.Duck - 8 * m.Night) / 20);
        if (_toned != (m.Voice, m.Duck, m.Night))
        {
            _toned = (m.Voice, m.Duck, m.Night);
            for (var k = 0; k < _bins; k++)
            {
                var low = -6 * m.Night * _lowShelf[k];
                _voiceGain[k] = MathF.Pow(10, (low + m.Voice * _voiceShape[k] - m.Duck * (1 - Math.Min(1, _voiceShape[k]))) / 20);
                _restGain[k] = MathF.Pow(10, (low - m.Duck) / 20);
            }
        }
        if (!plain) for (var b = 0; b < Buses; b++)
        {
            if (b == 2) continue;
            var (re, im) = (_re[b], _im[b]);
            if (b == 3) for (var k = 0; k < _bins; k++) { re[k] *= bass; im[k] *= bass; }
            else for (var k = 0; k < _bins; k++) { re[k] *= _restGain[k]; im[k] *= _restGain[k]; }
        }
        for (var k = 0; k < _bins; k++)
        {
            var voice = plain ? 1 : _voiceGain[k];
            var (cr, ci) = (_re[2][k] * voice, _im[2][k] * voice);
            if (give > 0)
            {
                _re[0][k] += cr * give; _im[0][k] += ci * give; _re[1][k] += cr * give; _im[1][k] += ci * give;
                cr *= m.Centre; ci *= m.Centre;
            }
            (_re[2][k], _im[2][k]) = (cr, ci);
        }
    }

    /// <summary>What is done sample by sample: the way to each speaker, the hall, the night and the limit.</summary>
    private void Mix()
    {
        var m = _mix;
        var both = _both;
        // These go up and down evenly from sample to sample. A step could be heard.
        var o = _before;
        var by = 1f / _hop;
        var (behind, trim, every, wet, night) = (o.Behind, o.Trim, o.Every, o.Hall, o.Night);
        var (dBehind, dTrim, dEvery, dWet, dNight) = ((m.Behind - behind) * by, (m.Trim - trim) * by, (m.Every - every) * by, (m.Hall - wet) * by, (m.Night - night) * by);
        var (isEvery, isHall, isNight) = (m.Every > 0 || every > 0, m.Hall > 0 || wet > 0, m.Night > 0 || night > 0);
        Span<float> s = _speakers;
        for (var i = 0; i < _hop; i++)
        {
            behind += dBehind; trim += dTrim; every += dEvery; wet += dWet; night += dNight;
            for (var b = 0; b < 8; b++) s[b] = _add[b][i];
            var (dl, dr) = (_add[DerivedLeft][i], _add[DerivedRight][i]);
            s[8] = 0;

            // Around the listener.
            var (bl, br) = (_smearLeft.Next(dl), _smearRight.Next(dr));
            var (sl, sr) = (_sideLeft.Next(dl), _sideRight.Next(dr));
            (bl, br) = (_backLeft.Next(bl), _backRight.Next(br));
            if (both) { s[4] += sl * Half; s[5] += sr * Half; s[6] += bl * Half; s[7] += br * Half; }
            else { s[4] += (sl + bl) * 0.6f; s[5] += (sr + br) * 0.6f; } // Not quite alike, so not twice as loud.
            if (isEvery)
            {
                var (el, er) = ((s[0] + s[2] * Half) * every, (s[1] + s[2] * Half) * every);
                s[4] += el; s[5] += er;
                if (both) { s[6] += el; s[7] += er; }
            }
            if (isHall)
            {
                _hall.Next(s[0] + s[2] * Half, s[1] + s[2] * Half, out var hsl, out var hsr, out var hbl, out var hbr);
                s[4] += hsl * wet; s[5] += hsr * wet; s[6] += hbl * wet; s[7] += hbr * wet;
                s[0] += hbr * wet * 0.3f; s[1] += hbl * wet * 0.3f;
            }
            for (var b = 4; b < 8; b++) s[b] *= behind;

            // The speakers there are.
            if (!both)
            {
                if (_outSide) { s[4] += s[6]; s[5] += s[7]; }
                else if (_outBack) { s[6] += s[4]; s[7] += s[5]; }
                else if (_outBackCentre) s[8] = (s[4] + s[5] + s[6] + s[7]) * Half;
                else { s[0] += (s[4] + s[6]) * Half; s[1] += (s[5] + s[7]) * Half; }
            }
            else if (_outBackCentre) { s[8] = (s[6] + s[7]) * (_outBack ? 0.5f : Half); s[6] *= Half; s[7] *= Half; }
            if (!_outCentre) { s[0] += s[2] * Half; s[1] += s[2] * Half; }

            var gain = trim;
            if (isNight) gain *= 1 + (Night(s) - 1) * night;
            for (var c = 0; c < _out.Length; c++) _sent[c] = s[_out[c]] * gain;
            _limiter.Next(_sent, _out.Length, _ready, i);
        }
        foreach (var a in _add) { Array.Copy(a, _hop, a, 0, _size); Array.Clear(a, _size - _hop, _hop); }
    }

    /// <summary>How much louder or quieter this moment has to be. Loud parts come down to about where voices are, quiet ones come up.</summary>
    private float Night(ReadOnlySpan<float> s)
    {
        float sum = 0;
        for (var b = 0; b < 9; b++) if (b != 3) sum += s[b] * s[b];
        _loud += (sum - _loud) * (sum > _loud ? _attack : _release);
        const float wanted = 0.0025f; // -26 dB.
        var over = _loud / wanted;
        var to = over > 1 ? MathF.Pow(over, -0.36f) : _loud < 3e-7f ? 1 : MathF.Min(2.8f, MathF.Pow(over, -0.2f)); // Hiss is not a quiet part.
        return _nightGain += (to - _nightGain) * _gainGlide;
    }

    // ---- The parts ----

    /// <summary>How two channels go together at each pitch, over the last moments.</summary>
    private sealed class Pair(int bins)
    {
        private readonly float[] _l = new float[bins], _r = new float[bins], _re = new float[bins], _im = new float[bins];
        private readonly float[] _alike = new float[bins], _differ = new float[bins], _against = new float[bins], _left = new float[bins];
        public float Speed;

        public void Look(float[] lr, float[] li, float[] rr, float[] ri)
        {
            for (var k = 0; k < bins; k++)
            {
                _l[k] += (lr[k] * lr[k] + li[k] * li[k] - _l[k]) * Speed;
                _r[k] += (rr[k] * rr[k] + ri[k] * ri[k] - _r[k]) * Speed;
                _re[k] += (lr[k] * rr[k] + li[k] * ri[k] - _re[k]) * Speed;
                _im[k] += (li[k] * rr[k] - lr[k] * ri[k] - _im[k]) * Speed;
                var sum = _l[k] + _r[k] + 1e-9f;
                var same = 2 * _re[k] / sum;
                _alike[k] = Rise(same, 0.45f, 0.95f);
                _against[k] = Rise(-same, 0.45f, 0.95f);
                _differ[k] = Math.Clamp((2 * MathF.Sqrt(_l[k] * _r[k]) - 2 * MathF.Sqrt(_re[k] * _re[k] + _im[k] * _im[k])) / sum * 1.25f, 0, 1);
                _left[k] = (_l[k] - _r[k]) / sum;
            }
        }

        /// <summary>With the neighbours on both sides, because a single pitch that is judged differently can be heard as a chirp.</summary>
        public (float Alike, float Differ, float Against, float Left) At(int k)
        {
            var (a, b) = (Math.Max(0, k - 1), Math.Min(bins - 1, k + 1));
            float Of(float[] v) => (v[a] + 2 * v[k] + v[b]) * 0.25f;
            return (Of(_alike), Of(_differ), Of(_against), Of(_left));
        }

        public void Clear() { foreach (var v in new[] { _l, _r, _re, _im }) Array.Clear(v); }
    }

    private sealed class Delay(int samples)
    {
        private readonly float[] _line = new float[samples];
        private int _at;
        public float Next(float v)
        {
            var was = _line[_at];
            _line[_at] = v;
            if (++_at == _line.Length) _at = 0;
            return was;
        }
        public float Oldest => _line[_at];
        public void Clear() => Array.Clear(_line);
    }

    /// <summary>Moves the pitches apart in time without making any of them louder.</summary>
    private sealed class Smear(int a, int b)
    {
        private readonly Delay _a = new(a), _b = new(b);
        public float Next(float v) => Pass(_b, Pass(_a, v));
        private static float Pass(Delay d, float v)
        {
            var old = d.Oldest;
            var into = v + old * 0.5f;
            d.Next(into);
            return old - into * 0.5f;
        }
        public void Clear() { _a.Clear(); _b.Clear(); }
    }

    /// <summary>Eight ways that sound goes around a hall, each passing on to the others.</summary>
    private sealed class Hall
    {
        private static readonly double[] Ms = [21.5, 27.7, 31.7, 37.5, 43.9, 50.7, 57.3, 64.3];
        private readonly float[][] _lines;
        private readonly int[] _length = new int[8];
        private readonly float[] _keep = new float[8], _dull = new float[8], _out = new float[8];
        private readonly int _rate, _mask;
        private readonly float _damp, _cut;
        private float _size, _time, _lowL, _lowR, _open; // An empty hall opens softly, for a sudden beginning echoes as a click.
        private int _at;

        public Hall(int rate)
        {
            _rate = rate;
            var n = 1024;
            while (n < rate * 0.12) n *= 2;
            _mask = n - 1;
            _lines = Rows(8, n);
            _damp = (float)Math.Exp(-2 * Math.PI * 4500 / rate); // Walls swallow high sound first.
            _cut = (float)(1 - Math.Exp(-2 * Math.PI * 180 / rate)); // Deep sound would boom.
        }

        public void Set(float size, float time)
        {
            if (size <= 0) size = 1;
            if (time <= 0) time = 1;
            if (size == _size && time == _time) return;
            (_size, _time) = (size, time);
            for (var i = 0; i < 8; i++)
            {
                _length[i] = Math.Clamp((int)(Ms[i] * size * _rate / 1000), 1, _mask);
                _keep[i] = MathF.Pow(10, -3f * _length[i] / (_rate * time));
            }
        }

        public void Next(float l, float r, out float sideLeft, out float sideRight, out float backLeft, out float backRight)
        {
            _lowL += (l - _lowL) * _cut; _lowR += (r - _lowR) * _cut;
            if (_open < 1) _open = Math.Min(1, _open + 20f / _rate);
            l = (l - _lowL) * _open; r = (r - _lowR) * _open;
            float sum = 0;
            for (var i = 0; i < 8; i++)
            {
                var v = _lines[i][(_at - _length[i]) & _mask] * _keep[i];
                _dull[i] = v + (_dull[i] - v) * _damp + 1e-20f; // Never quite nothing, for numbers close to it are slow.
                sum += _out[i] = _dull[i];
            }
            sum *= 0.25f;
            for (var i = 0; i < 8; i++) _lines[i][_at] = _out[i] - sum + ((i & 1) == 0 ? l : r) * ((i & 2) == 0 ? 0.5f : -0.5f);
            _at = (_at + 1) & _mask;
            (sideLeft, sideRight, backLeft, backRight) = (_out[0] + _out[2], _out[1] + _out[3], _out[4] + _out[6], _out[5] + _out[7]);
        }

        public void Clear() { foreach (var l in _lines) Array.Clear(l); Array.Clear(_dull); (_lowL, _lowR, _open) = (0, 0, 0); }
    }

    /// <summary>Turns everything down for a moment before a peak would be cut off. Until then it changes nothing.</summary>
    private sealed class Limiter
    {
        private const float Most = 0.985f;
        private readonly float[][] _wait;
        private readonly float[] _need, _least, _queue;
        private readonly long[] _when;
        private readonly int _look;
        private double _sum;
        private long _n;
        private int _head, _tail;

        public Limiter(int look, int channels)
        {
            _look = look;
            _wait = Rows(channels, look);
            (_need, _least, _queue, _when) = (new float[look], new float[look], new float[look + 1], new long[look + 1]);
            Clear();
        }

        public void Next(ReadOnlySpan<float> s, int channels, float[][] to, int at)
        {
            float peak = 0;
            for (var c = 0; c < channels; c++) peak = Math.Max(peak, Math.Abs(s[c]));
            var need = peak > Most ? Most / peak : 1;
            // The least of the last ones, then the average of those: it is down in time, and never steps.
            var size = _queue.Length;
            while (_tail != _head && _queue[(_tail + size - 1) % size] >= need) _tail = (_tail + size - 1) % size;
            (_queue[_tail], _when[_tail]) = (need, _n);
            _tail = (_tail + 1) % size;
            if (_when[_head] <= _n - _look) _head = (_head + 1) % size;
            var slot = (int)(_n % _look);
            _sum += _queue[_head] - _least[slot];
            _least[slot] = _queue[_head];
            var gain = (float)Math.Min(1, _sum / _look);
            if (gain > 0.999999f) gain = 1;
            var oldest = (int)((_n + 1) % _look);
            for (var c = 0; c < channels; c++)
            {
                _wait[c][slot] = s[c];
                to[c][at] = Math.Clamp(_wait[c][oldest] * gain, -1, 1);
            }
            _n++;
        }

        public void Clear()
        {
            foreach (var w in _wait) Array.Clear(w);
            Array.Fill(_least, 1);
            (_sum, _n, _head, _tail) = (_look, 0, 0, 0);
        }
    }

    /// <summary>A plain fast Fourier transform, in place.</summary>
    private sealed class Fourier
    {
        private readonly int _n;
        private readonly int[] _swap;
        private readonly float[] _cos, _sin;

        public Fourier(int n)
        {
            _n = n;
            _swap = new int[n];
            for (int i = 1, j = 0; i < n; i++)
            {
                var bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                _swap[i] = j ^= bit;
            }
            // For each step in turn, so that they are read in order.
            (_cos, _sin) = (new float[n], new float[n]);
            for (var half = 1; half < n; half *= 2)
                for (var k = 0; k < half; k++) (_cos[half + k], _sin[half + k]) = ((float)Math.Cos(Math.PI * k / half), (float)-Math.Sin(Math.PI * k / half));
        }

        public void Do(float[] re, float[] im)
        {
            for (var i = 0; i < _n; i++) if (_swap[i] is var j && i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            var wide = System.Numerics.Vector<float>.Count;
            for (var half = 1; half < _n; half *= 2)
            {
                for (var start = 0; start < _n; start += 2 * half)
                {
                    Span<float> ar = re.AsSpan(start, half), ai = im.AsSpan(start, half);
                    Span<float> br = re.AsSpan(start + half, half), bi = im.AsSpan(start + half, half);
                    ReadOnlySpan<float> c = _cos.AsSpan(half, half), s = _sin.AsSpan(half, half);
                    var k = 0;
                    for (; k + wide <= half; k += wide)
                    {
                        System.Numerics.Vector<float> xr = new(br[k..]), xi = new(bi[k..]), wr = new(c[k..]), wi = new(s[k..]), pr = new(ar[k..]), pi = new(ai[k..]);
                        var (tr, ti) = (xr * wr - xi * wi, xr * wi + xi * wr);
                        (pr + tr).CopyTo(ar[k..]); (pi + ti).CopyTo(ai[k..]);
                        (pr - tr).CopyTo(br[k..]); (pi - ti).CopyTo(bi[k..]);
                    }
                    for (; k < half; k++)
                    {
                        var (tr, ti) = (br[k] * c[k] - bi[k] * s[k], br[k] * s[k] + bi[k] * c[k]);
                        (br[k], bi[k]) = (ar[k] - tr, ai[k] - ti);
                        ar[k] += tr; ai[k] += ti;
                    }
                }
            }
        }
    }
}
