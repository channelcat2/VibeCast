using System.Numerics;

namespace VibeCast.Core;

/// <summary>A small electric motor with its gears. It takes a moment to get going and to run down, as heavy things do.</summary>
/// <param name="pitch">How often its shaft turns when it hardly moves, and how much more at full speed.</param>
/// <param name="gears">How many teeth go by in one turn.</param>
/// <param name="buzz">How much one hears of its brushes.</param>
internal sealed class ArcadeMotor(float pitch, float more, float gears, float buzz, int seed) : ArcadeStream
{
    /// <summary>How fast it is meant to go, 1 for as fast as usual, and how hard it has to pull, from 0 to 1.</summary>
    public float Speed { get; set; }
    public float Pulls { get; set; }
    private readonly Random _r = new(seed);
    private float _now, _pulls, _turn, _teeth, _wear, _n1, _n2, _n3;
    public override void Fill(Span<float> to)
    {
        for (var i = 0; i < to.Length; i++)
        {
            _now += (Speed - _now) * (Speed > _now ? 0.00030f : 0.00016f);
            _pulls += (Pulls - _pulls) * 0.0002f;
            if (_now < 0.004f && Speed <= 0) { _now = 0; continue; }
            _wear += ((_r.NextSingle() - 0.5f) * 0.6f - _wear) * 0.0006f;
            var f = (pitch + more * _now) * (1 - 0.09f * _pulls) * (1 + _wear * 0.25f);
            _turn += f / Rate;
            _teeth += f * gears / Rate;
            _turn -= MathF.Floor(_turn);
            _teeth -= MathF.Floor(_teeth);
            var a = MathF.Tau * _turn;
            var hum = MathF.Sin(a) * 0.50f + MathF.Sin(2 * a + 0.6f) * 0.34f + MathF.Sin(3 * a + 1.9f) * 0.17f + MathF.Sin(4 * a + 0.3f) * 0.13f * buzz + MathF.Sin(6 * a + 2.2f) * 0.10f * buzz + MathF.Sin(9 * a) * 0.05f * buzz;
            var gear = MathF.Sin(MathF.Tau * _teeth) * (0.10f + 0.06f * MathF.Sin(a));
            // Its wheels on the rail.
            var n = _r.NextSingle() * 2 - 1;
            _n1 += (n - _n1) * 0.075f;
            _n2 += (_n1 - _n2) * 0.075f;
            _n3 += (_n2 - _n3) * 0.010f;
            var loud = MathF.Sqrt(Math.Min(1.2f, _now));
            to[i] = ((hum * (0.75f + 0.45f * _pulls) + gear) * 0.55f + (_n2 - _n3) * 2.2f * _now) * loud * Math.Min(1, _now * 12);
        }
    }
}

/// <summary>Things that slip over each other. The faster, the brighter; and it is never quite even.</summary>
internal sealed class ArcadeRub(float dull, float bright, float grain, int seed) : ArcadeStream
{
    /// <summary>How fast, in metres a second.</summary>
    public float Fast { get; set; }
    private readonly Random _r = new(seed);
    private float _loud, _fast, _a, _b, _c, _g, _w;
    /// <summary>How much of it there is, from 0 to 1.</summary>
    public float Much { get; set; }
    public override void Fill(Span<float> to)
    {
        for (var i = 0; i < to.Length; i++)
        {
            _loud += (Much - _loud) * (Much > _loud ? 0.0020f : 0.0005f);
            _fast += (Fast - _fast) * 0.001f;
            if (_loud < 0.0004f && Much <= 0) { _loud = 0; continue; }
            var f = Math.Min(bright, dull + (bright - dull) * Math.Min(1, _fast * 1.6f));
            var k = MathF.Tau * f / Rate;
            k /= 1 + k;
            if (_r.NextSingle() < 0.004f + 0.01f * _fast) _g = _r.NextSingle();
            _g *= 0.996f;
            _w += (_r.NextSingle() - 0.5f - _w) * 0.0009f;
            var n = (_r.NextSingle() * 2 - 1) * (1 - grain + grain * 2.5f * _g);
            _a += (n - _a) * k;
            _b += (_a - _b) * k;
            _c += (_b - _c) * 0.030f;
            to[i] = (_b - _c) * 3.2f * _loud * Math.Clamp(1 + _w * 14, 0.4f, 1.6f);
        }
    }
}

/// <summary>The lamps and the transformer of a machine: a very quiet hum that tells one that it is on.</summary>
internal sealed class ArcadeHum : ArcadeStream
{
    private float _turn;
    public override void Fill(Span<float> to)
    {
        for (var i = 0; i < to.Length; i++)
        {
            _turn += 120f / Rate;
            _turn -= MathF.Floor(_turn);
            var a = MathF.Tau * _turn;
            to[i] = 0.6f * MathF.Sin(a) + 0.3f * MathF.Sin(2 * a + 1) + 0.12f * MathF.Sin(3 * a + 2) + 0.08f * MathF.Sin(5 * a);
        }
    }
}

/// <summary>The air of a large hall.</summary>
internal sealed class ArcadeAir(int seed) : ArcadeStream
{
    private readonly Random _r = new(seed);
    private float _a, _b, _c, _w;
    public override void Fill(Span<float> to)
    {
        for (var i = 0; i < to.Length; i++)
        {
            _w += (_r.NextSingle() - 0.5f - _w) * 0.00004f;
            _a += (_r.NextSingle() * 2 - 1 - _a) * 0.045f;
            _b += (_a - _b) * 0.045f;
            _c += (_b - _c) * 0.008f;
            to[i] = (_b - _c) * 4 * (1 + _w * 20);
        }
    }
}

/// <summary>
/// People who talk on the other side of the hall. One hears that somebody speaks, how high their voices are, and when they stop, but no word. Each talks
/// for a while, listens, and talks again.
/// </summary>
internal sealed class ArcadePeople : ArcadeStream
{
    private sealed class One(int seed, float pitch)
    {
        public readonly ArcadeVoice Voice = new(seed, pitch);
        public float Mouth, To, Loud, LoudTo, High = 1, HighTo = 1;
        public int Next, Left;
        public bool Talks;
    }
    private readonly One[] _all;
    private readonly Random _r;
    public ArcadePeople(int seed, int many)
    {
        _r = new(seed);
        _all = [.. Enumerable.Range(0, many).Select(i => new One(seed * 31 + i, i % 2 == 0 ? 98 + _r.Next(45) : 175 + _r.Next(75)) { Left = _r.Next(6), Talks = i % 3 != 0 })];
    }
    public override void Fill(Span<float> to)
    {
        foreach (var o in _all)
            for (var i = 0; i < to.Length; i++)
            {
                if (--o.Next <= 0)
                {
                    // The next syllable, or the end of what they had to say.
                    if (o.Left-- <= 0) (o.Talks, o.Left) = (!o.Talks, o.Talks ? 3 + _r.Next(9) : 6 + _r.Next(18));
                    o.Next = (int)(Rate * (0.11f + 0.13f * _r.NextSingle()));
                    (o.To, o.LoudTo) = (_r.NextSingle() * 4, o.Talks ? 0.35f + 0.65f * _r.NextSingle() : 0);
                    o.HighTo = (0.92f + 0.20f * _r.NextSingle()) * (o.Left < 2 ? 0.92f : 1);
                }
                if (o.Loud < 0.001f && o.LoudTo == 0) { i += Math.Min(o.Next, to.Length - i) - 1; o.Next = Math.Max(1, o.Next - Math.Min(o.Next, to.Length)); continue; }
                o.Mouth += (o.To - o.Mouth) * 0.0006f;
                o.High += (o.HighTo - o.High) * 0.0003f;
                // Between two syllables the lips are nearly shut.
                o.Loud += ((o.Next < 1500 ? o.LoudTo * 0.25f : o.LoudTo) - o.Loud) * 0.0009f;
                to[i] += o.Voice.Say(o.Mouth, o.High, 0.12f) * o.Loud * 0.4f;
            }
    }
}
