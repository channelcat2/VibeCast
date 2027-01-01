namespace VibeCast.Core;

/// <summary>What something is made of, for the ears.</summary>
public enum ArcadeStuff { Plush, Carton, Case, Capsule, Candy, Ball, Claw, Acrylic, Bar, Pan, Shelf, Felt, Ring, Bin }

/// <summary>
/// The short sounds of the arcade, all worked out here. There are several of each, so that no two contacts are the same. What is hit has no melody: its
/// tones don't fit together, never slide up or down, and are gone at once. Otherwise a heap of toys sounds like a cartoon.
/// </summary>
public static class ArcadeGrains
{
    private const int Rate = ArcadeMixer.Rate;
    private static readonly Lazy<Task<ArcadeBank>> Made = new(() => Task.Run(Make));
    /// <summary>Works them out, which takes a moment and happens once.</summary>
    public static Task<ArcadeBank> Bank => Made.Value;

    private static ArcadeBank Make()
    {
        var hits = Enum.GetValues<ArcadeStuff>().AsParallel().ToDictionary(s => s, s => Enumerable.Range(0, 7).Select(i => Hit(s, 100 * (int)s + i)).ToArray());
        var things = All.AsParallel().ToDictionary(t => t.Key, t => Enumerable.Range(0, t.Value.Many).Select(i => Level(t.Value.Make(7919 * (i + 1) + t.Key.Length * 31), 0.8f)).ToArray());
        return new(hits, things);
    }

    // ---- Contacts ----

    private static float[] Hit(ArcadeStuff what, int seed) => Level(what switch
    {
        // Cloth is a dull breath with some rustling, and the stuffing under it.
        ArcadeStuff.Plush => Sum(0.24, Breath(seed, 230, 0.036, 1), Mul(Breath(seed + 1, 95, 0.045, 1), 0.7f), Mul(Rustle(seed, 0.10, 2300, 0.030), 0.10f)),
        ArcadeStuff.Felt => Sum(0.26, Breath(seed, 170, 0.040, 1), Mul(Tones(seed, 0.26, 0.004, (74, 1, 0.034), (131, 0.4, 0.022)), 0.55f)),
        // An empty box: a flat slap, and the air in it.
        ArcadeStuff.Carton => Sum(0.22, Slap(seed, 0.0040, 1100), Tones(seed, 0.22, 0.0016, (176, 0.75, 0.024), (268, 0.45, 0.018), (447, 0.40, 0.012), (802, 0.22, 0.008), (1330, 0.10, 0.005))),
        // The case of a film: thin plastic with a disc in it that rattles.
        ArcadeStuff.Case => Sum(0.20, Mul(Slap(seed, 0.0022, 2600), 0.8f), Tones(seed, 0.20, 0.0008, (412, 0.30, 0.014), (887, 0.34, 0.011), (1513, 0.26, 0.008), (2390, 0.14, 0.006)), Late(0.009 + seed % 4 * 0.002, Mul(Slap(seed + 9, 0.0016, 3000), 0.22f))),
        // Two halves of a ball with something in it.
        ArcadeStuff.Capsule => Sum(0.18, Mul(Slap(seed, 0.0018, 2800), 0.6f), Tones(seed, 0.18, 0.0007, (521, 0.30, 0.015), (1093, 0.34, 0.011), (1787, 0.20, 0.008), (2903, 0.09, 0.005)), Late(0.013 + seed % 5 * 0.003, Mul(Slap(seed + 9, 0.0020, 1500), 0.20f))),
        ArcadeStuff.Candy => Sum(0.08, Mul(Slap(seed, 0.0011, 4200), 0.6f), Tones(seed, 0.08, 0.0004, (1471, 0.24, 0.006), (2633, 0.22, 0.005), (4019, 0.10, 0.003))),
        // A ping-pong ball: a thin shell with nothing in it, short and high.
        ArcadeStuff.Ball => Sum(0.12, Mul(Slap(seed, 0.0009, 3600), 0.6f), Tones(seed, 0.12, 0.0004, (1013, 0.42, 0.011), (2089, 0.24, 0.007), (4703, 0.11, 0.004))),
        // Bent steel: many tones, none of them loud.
        ArcadeStuff.Claw => Sum(0.42, Mul(Slap(seed, 0.0016, 2600), 0.6f), Tones(seed, 0.42, 0.0006, (617, 0.16, 0.030), (1181, 0.20, 0.046), (2027, 0.15, 0.052), (3119, 0.09, 0.038), (4733, 0.035, 0.024))),
        ArcadeStuff.Acrylic => Sum(0.20, Mul(Slap(seed, 0.0020, 2000), 0.7f), Tones(seed, 0.20, 0.0009, (337, 0.36, 0.020), (709, 0.30, 0.014), (1279, 0.18, 0.009), (2111, 0.08, 0.006))),
        // A steel pipe in a sleeve of rubber: it rings, but not for long.
        ArcadeStuff.Bar => Sum(0.50, Mul(Slap(seed, 0.0030, 1300), 0.6f), Tones(seed, 0.50, 0.0013, (229, 0.40, 0.075), (631, 0.26, 0.060), (1213, 0.12, 0.036), (1973, 0.045, 0.020))),
        // The iron pan with its hollows.
        ArcadeStuff.Pan => Sum(0.34, Mul(Slap(seed, 0.0018, 1900), 0.4f), Tones(seed, 0.34, 0.0010, (391, 0.26, 0.050), (677, 0.22, 0.042), (1109, 0.16, 0.030), (1871, 0.07, 0.018))),
        ArcadeStuff.Shelf => Sum(0.26, Mul(Slap(seed, 0.0030, 1300), 0.7f), Tones(seed, 0.26, 0.0014, (143, 0.55, 0.034), (311, 0.35, 0.022), (587, 0.20, 0.013), (1013, 0.08, 0.008))),
        ArcadeStuff.Ring => Sum(0.60, Tones(seed, 0.60, 0.0005, (1607, 0.20, 0.090), (2741, 0.16, 0.110), (4177, 0.07, 0.070)), Mul(Slap(seed, 0.0010, 3500), 0.2f)),
        // The box behind the flap where prizes land: sheet metal with a mat on it.
        _ => Sum(0.45, Breath(seed, 420, 0.030, 1), Tones(seed, 0.45, 0.0030, (83, 0.70, 0.055), (157, 0.45, 0.046), (293, 0.22, 0.032), (541, 0.10, 0.020))),
    }, 0.8f);

    /// <summary>How hard it is, as the highest thing that a fast contact with it has. The softer of two decides.</summary>
    public static float Hard(ArcadeStuff what) => what switch
    {
        ArcadeStuff.Plush => 900, ArcadeStuff.Felt => 1100, ArcadeStuff.Carton => 3200, ArcadeStuff.Bin => 2600, ArcadeStuff.Bar => 3400, ArcadeStuff.Shelf => 4200, ArcadeStuff.Ball => 7000,
        ArcadeStuff.Capsule => 5600, ArcadeStuff.Case => 5600, ArcadeStuff.Acrylic => 6000, ArcadeStuff.Pan => 5000, ArcadeStuff.Candy => 7000, _ => 7500,
    };

    /// <summary>How loud it is when it is hit, next to the others.</summary>
    public static float Rings(ArcadeStuff what) => what switch
    {
        ArcadeStuff.Plush => 0.95f, ArcadeStuff.Felt => 0.80f, ArcadeStuff.Carton => 0.62f, ArcadeStuff.Case => 0.44f, ArcadeStuff.Capsule => 0.40f, ArcadeStuff.Candy => 0.17f, ArcadeStuff.Ball => 0.50f,
        ArcadeStuff.Claw => 0.24f, ArcadeStuff.Acrylic => 0.34f, ArcadeStuff.Bar => 0.42f, ArcadeStuff.Pan => 0.30f, ArcadeStuff.Shelf => 0.46f, ArcadeStuff.Ring => 0.16f, _ => 0.9f,
    };

    // ---- Everything else that happens once ----

    private static readonly Dictionary<string, (int Many, Func<int, float[]> Make)> All = new()
    {
        // A large round button with a spring under it, down and up again.
        ["press"] = (4, s => Sum(0.14, Tones(s, 0.14, 0.0016, (214, 0.55, 0.016), (483, 0.40, 0.010), (1127, 0.18, 0.006)), Mul(Slap(s, 0.0026, 2100), 0.7f), Late(0.012, Mul(Slap(s + 1, 0.0012, 3800), 0.30f)))),
        ["release"] = (4, s => Sum(0.10, Tones(s, 0.10, 0.0012, (311, 0.30, 0.010), (742, 0.26, 0.007)), Mul(Slap(s, 0.0018, 2600), 0.5f))),
        // The small switches under a lever.
        ["lever"] = (6, s => Sum(0.07, Mul(Slap(s, 0.0009, 4200), 0.8f), Tones(s, 0.07, 0.0005, (1240, 0.30, 0.004), (2310, 0.22, 0.003)), Late(0.006, Mul(Slap(s + 1, 0.0010, 3000), 0.35f)))),
        ["relay"] = (4, s => Sum(0.10, Mul(Slap(s, 0.0014, 2400), 0.8f), Tones(s, 0.10, 0.0009, (640, 0.35, 0.007), (1490, 0.18, 0.005)), Late(0.004, Mul(Slap(s + 1, 0.0010, 3000), 0.4f)))),
        // The trolley starts to pull on its belt, and comes to a stand.
        ["jolt"] = (4, s => Sum(0.22, Tones(s, 0.22, 0.0040, (118, 0.70, 0.030), (247, 0.40, 0.020), (559, 0.14, 0.012)), Mul(Slap(s, 0.0050, 800), 0.6f))),
        ["halt"] = (4, s => Sum(0.26, Tones(s, 0.26, 0.0050, (102, 0.80, 0.036), (219, 0.40, 0.024), (466, 0.12, 0.014)), Mul(Slap(s, 0.0060, 600), 0.5f), Late(0.045, Mul(Slap(s + 1, 0.0030, 900), 0.25f)))),
        // The magnet that shuts the claw, and its spring that opens it.
        ["shut"] = (4, s => Sum(0.34, Tones(s, 0.34, 0.0022, (163, 0.65, 0.024), (377, 0.40, 0.018), (911, 0.16, 0.020)), Mul(Slap(s, 0.0030, 1700), 0.7f), Late(0.050, Mul(Hit(ArcadeStuff.Claw, s % 997), 0.35f)))),
        ["open"] = (4, s => Sum(0.40, Mul(Slap(s, 0.0024, 2000), 0.6f), Tones(s, 0.40, 0.0018, (207, 0.40, 0.020), (461, 0.30, 0.016)), Late(0.030, Mul(Hit(ArcadeStuff.Claw, s % 991), 0.45f)), Late(0.090, Mul(Hit(ArcadeStuff.Claw, s % 983), 0.18f)))),
        // One tooth of the winch, and the cord that lies down on the drum.
        ["tooth"] = (8, s => Sum(0.05, Mul(Slap(s, 0.0011, 2300), 0.8f), Tones(s, 0.05, 0.0006, (890, 0.25, 0.004), (1730, 0.14, 0.003)))),
        ["taut"] = (3, s => Sum(0.30, Tones(s, 0.30, 0.0030, (137, 0.55, 0.050), (283, 0.25, 0.032), (601, 0.08, 0.018)), Mul(Rustle(s, 0.12, 1800, 0.030), 0.10f))),
        // A coin goes through the slot, down its rail, and falls on the others.
        ["coin"] = (4, Coin),
        ["door"] = (3, s => Sum(0.55, Tones(s, 0.55, 0.0050, (96, 0.60, 0.050), (203, 0.35, 0.034), (431, 0.12, 0.022)), Mul(Slap(s, 0.0060, 900), 0.6f), Late(0.17, Mul(Slap(s + 2, 0.0040, 1100), 0.35f)), Late(0.30, Mul(Slap(s + 3, 0.0040, 900), 0.12f)))),
        // Down the chute: something light slides over smooth plastic, and swells a little until it is out.
        ["chute"] = (4, s => Sum(0.44, Scrape(s, 0.40, 900, 330))),
        ["step"] = (6, s => Sum(0.22, Breath(s, 260, 0.030, 1), Late(0.055, Mul(Breath(s + 1, 520, 0.022, 1), 0.40f)), Mul(Rustle(s, 0.12, 1500, 0.030), 0.05f))),
        ["paper"] = (3, s => Sum(0.50, Rustle(s, 0.45, 2600, 0.14))),
        // A puff of small bright bells, for when something very special falls.
        ["sparkle"] = (3, Sparkle),
        ["cheer"] = (2, Cheer),
        // What others do on the other side of the hall.
        ["puck"] = (4, s => Sum(0.16, Slap(s, 0.0020, 2200), Tones(s, 0.16, 0.0010, (520, 0.5, 0.014), (1240, 0.3, 0.009)))),
        ["tokens"] = (3, Tokens),
    };

    private static float[] Coin(int seed)
    {
        var r = new Random(seed);
        float[] Ring(double loud, double shorter) => Mul(Tones(seed + r.Next(99), 0.30, 0.0004, (2437, 0.30, 0.060 * shorter), (4051, 0.26, 0.050 * shorter), (5903, 0.12, 0.032 * shorter), (1210, 0.10, 0.020 * shorter)), loud);
        var parts = new List<float[]> { Mul(Slap(seed, 0.0016, 2600), 0.5f), Ring(0.40, 0.5) };
        // It rolls on its edge, taps the rail a few times, and lands.
        var at = 0.09;
        foreach (var i in Enumerable.Range(0, 5)) { parts.Add(Late(at, Ring(0.20 - i * 0.018, 0.35))); at += 0.050 - i * 0.004 + r.NextDouble() * 0.012; }
        parts.Add(Late(at + 0.07, Ring(0.55, 1)));
        parts.Add(Late(at + 0.07, Mul(Tones(seed, 0.2, 0.003, (190, 0.5, 0.020), (420, 0.3, 0.014)), 0.45f)));
        parts.Add(Late(at + 0.115, Ring(0.22, 0.8)));
        parts.Add(Late(at + 0.150, Ring(0.10, 0.6)));
        return Sum(0.85, [.. parts]);
    }

    private static float[] Tokens(int seed)
    {
        var r = new Random(seed);
        return Sum(1.9, [.. Enumerable.Range(0, 22).Select(i => Late(i * 0.062 + r.NextDouble() * 0.04, Mul(Tones(seed + i, 0.22, 0.0005, (2210 + r.Next(400), 0.3, 0.035), (3870 + r.Next(500), 0.22, 0.028)), 0.25 + r.NextDouble() * 0.35)))]);
    }

    private static float[] Sparkle(int seed)
    {
        var r = new Random(seed);
        int[] notes = [84, 86, 88, 91, 93, 96, 98, 100];
        return Sum(1.6, [.. Enumerable.Range(0, 16).Select(i => { var f = 440 * Math.Pow(2, (notes[Math.Min(7, i / 2 + r.Next(3) - (i > 13 ? 1 : 0))] - 69) / 12.0); return Late(i * 0.048 + r.NextDouble() * 0.02, Mul(Pure(0.7, f, 0.16), 0.30 * (1 - i * 0.035))); })]);
    }
    private static float[] Pure(double seconds, double f, double fades) => Fill(seconds, t => Math.Exp(-t / fades) * (Math.Sin(Math.Tau * f * t) + 0.22 * Math.Exp(-t / 0.04) * Math.Sin(Math.Tau * f * 2.76 * t)), 0.002);

    /// <summary>A few people somewhere in the hall who are happy for somebody. Each has a voice of their own, and none says a word.</summary>
    private static float[] Cheer(int seed)
    {
        var r = new Random(seed);
        return Sum(2.0, [.. Enumerable.Range(0, 11).Select(i =>
        {
            var voice = new ArcadeVoice(r.Next(), i % 3 == 0 ? 118 + r.Next(40) : 215 + r.Next(90));
            var (late, @long, up) = (r.NextDouble() * 0.28, 0.7 + r.NextDouble() * 0.6, 1.10 + r.NextDouble() * 0.16);
            return Late(late, Mul(Fill(@long, t => { var x = t / @long; return voice.Say(0.7f + 0.2f * (float)x, (float)(1 + (up - 1) * Math.Sin(Math.PI * Math.Min(1, x * 1.15))), 0.35f) * Math.Sin(Math.PI * Math.Pow(x, 0.55)); }, 0.05), 0.4));
        }), Mul(Fill(1.9, Claps(seed), 0.2), 0.30f)]);
    }
    private static Func<double, double> Claps(int seed)
    {
        var (r, low, band, left) = (new Random(seed), 0.0, 0.0, 0.0);
        return t =>
        {
            if (r.NextDouble() < 46.0 / Rate * Math.Sin(Math.PI * Math.Min(1, t / 1.9))) left = 0.5 + r.NextDouble() * 0.5;
            left *= 0.9970;
            var n = (r.NextDouble() * 2 - 1) * left;
            low += (n - low) * 0.22; band += (low - band) * 0.09;
            return (low - band) * 2;
        };
    }

    // ---- What they are made of ----

    internal static float[] Fill(double seconds, Func<double, double> at, double attack = 0.0006)
    {
        var s = new float[(int)(seconds * Rate)];
        for (var i = 0; i < s.Length; i++)
        {
            var t = i / (double)Rate;
            s[i] = (float)(at(t) * Math.Min(1, t / attack) * Math.Min(1, (seconds - t) / 0.02)); // A sudden start or end would click.
        }
        return s;
    }
    private static float[] Mul(float[] s, double by) { for (var i = 0; i < s.Length; i++) s[i] *= (float)by; return s; }
    private static float[] Late(double by, float[] s) { var n = (int)(by * Rate); var o = new float[n + s.Length]; s.CopyTo(o, n); return o; }
    private static float[] Sum(double seconds, params float[][] parts)
    {
        var s = new float[(int)(seconds * Rate)];
        foreach (var p in parts) for (var i = 0; i < Math.Min(p.Length, s.Length); i++) s[i] += p[i];
        var fade = Math.Min(s.Length / 4, Rate / 60);
        for (var i = 0; i < fade; i++) s[^(i + 1)] *= i / (float)fade;
        return s;
    }
    private static float[] Level(float[] s, float to) { var most = s.Max(Math.Abs); return Mul(s, to / Math.Max(most, 1e-6f)); }
    private static Func<double> Noise(int seed) { var r = new Random(seed); return () => r.NextDouble() * 2 - 1; }
    private static double K(double high) => 1 - Math.Exp(-Math.Tau * high / Rate);

    /// <summary>The tones of what was hit. Those of another copy are a little different.</summary>
    /// <param name="touch">For how long the two touch. The longer, the less there is of the high ones.</param>
    private static float[] Tones(int seed, double seconds, double touch, params (double Pitch, double Loud, double Fades)[] tones)
    {
        var r = new Random(seed);
        var own = tones.Select(x => (P: Math.Tau * x.Pitch * (0.965 + r.NextDouble() * 0.07), L: x.Loud * (0.7 + r.NextDouble() * 0.6), F: x.Fades * (0.85 + r.NextDouble() * 0.3))).ToArray();
        return Fill(seconds, t => { var v = 0.0; foreach (var (p, l, f) in own) v += l * Math.Exp(-t / f) * Math.Sin(p * t); return v; }, touch);
    }
    /// <summary>The moment two things meet: very short noise.</summary>
    private static float[] Slap(int seed, double fades, double bright)
    {
        var (n, a, b, k) = (Noise(seed), 0.0, 0.0, K(bright));
        return Fill(Math.Max(0.02, fades * 9), t => { a += (n() - a) * k; b += (a - b) * k; return 2.2 * b * Math.Exp(-t / fades); }, 0.0005);
    }
    /// <summary>Noise with nothing high in it, that swells and is gone.</summary>
    private static float[] Breath(int seed, double high, double fades, double loud)
    {
        var (n, a, b, c, k) = (Noise(seed), 0.0, 0.0, 0.0, K(high));
        return Mul(Level(Fill(fades * 7, t => { a += (n() - a) * k; b += (a - b) * k; c += (b - c) * 0.004; return (b - c) * (1 - Math.Exp(-t / 0.004)) * Math.Exp(-t / fades); }, 0.002), 1), loud);
    }
    /// <summary>Fibres and folds: many tiny crackles.</summary>
    private static float[] Rustle(int seed, double seconds, double high, double fades)
    {
        var (r, a, b, g, k) = (new Random(seed), 0.0, 0.0, 0.0, K(high));
        return Level(Fill(seconds, t => { if (r.NextDouble() < 0.008) g = r.NextDouble(); g *= 0.9975; a += ((r.NextDouble() * 2 - 1) * (0.15 + g) - a) * k; b += (a - b) * 0.05; return (a - b) * Math.Exp(-t / fades); }, 0.006), 1);
    }
    private static float[] Scrape(int seed, double seconds, double high, double low)
    {
        var (n, a, b, c, w) = (Noise(seed), 0.0, 0.0, 0.0, 0.0);
        var lo = K(low);
        return Level(Fill(seconds, t => { var x = t / seconds; var k = K(high * (0.7 + 0.6 * x)); w += (n() - w) * 0.002; a += (n() - a) * k; b += (a - b) * k; c += (b - c) * lo; return (b - c) * Math.Sin(Math.PI * Math.Pow(x, 0.7)) * (1 + 12 * w); }, 0.01), 1);
    }
}

/// <summary>All short sounds, ready to be played.</summary>
public sealed class ArcadeBank(IReadOnlyDictionary<ArcadeStuff, float[][]> hits, IReadOnlyDictionary<string, float[][]> things)
{
    public IReadOnlyDictionary<ArcadeStuff, float[][]> Hits => hits;
    public IReadOnlyDictionary<string, float[][]> Things => things;
}

/// <summary>A voice without words: a buzz, and the hollows of a mouth that shape it. Only for people far away.</summary>
internal sealed class ArcadeVoice(int seed, float pitch)
{
    private readonly Random _r = new(seed);
    private float _turn, _shake, _shakeTo, _breath;
    private readonly float[] _x = new float[6];
    // The three hollows for a, e, i, o, u.
    private static readonly (float A, float B, float C)[] Mouths = [(740, 1180, 2500), (520, 1800, 2520), (320, 2150, 2900), (500, 900, 2450), (350, 780, 2300)];
    public float Pitch => pitch;

    /// <param name="mouth">From 0 to 4 through the vowels.</param>
    /// <param name="high">How much higher than usual.</param>
    public float Say(float mouth, float high, float breath)
    {
        if (_r.NextSingle() < 0.0006f) _shakeTo = _r.NextSingle() * 2 - 1;
        _shake += (_shakeTo - _shake) * 0.0008f;
        _turn += pitch * high * (1 + 0.025f * _shake) / ArcadeMixer.Rate;
        _turn -= MathF.Floor(_turn);
        // As vocal cords do it: slowly open, quickly shut.
        var x = _turn < 0.6f ? MathF.Sin(MathF.PI * _turn / 0.6f) : 0;
        _breath += (_r.NextSingle() - 0.5f - _breath) * 0.4f;
        x = (x - 0.38f) * (1 - breath * 0.5f) + _breath * breath;
        var i = Math.Clamp((int)mouth, 0, 3);
        var f = Math.Clamp(mouth - i, 0, 1);
        var ((a1, b1, c1), (a2, b2, c2)) = (Mouths[i], Mouths[i + 1]);
        return Hollow(0, x, a1 + (a2 - a1) * f, 80) + 0.55f * Hollow(2, x, b1 + (b2 - b1) * f, 110) + 0.2f * Hollow(4, x, c1 + (c2 - c1) * f, 170);
    }
    private float Hollow(int at, float x, float f, float wide)
    {
        var w = 2 * MathF.Sin(MathF.PI * f / ArcadeMixer.Rate);
        var low = _x[at] += w * _x[at + 1];
        _x[at + 1] += w * (x - low - wide / f * _x[at + 1]);
        return _x[at + 1] * wide / f * 2;
    }
}
