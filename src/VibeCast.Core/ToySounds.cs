namespace VibeCast.Core;

/// <summary>What the toy gun of a party sounds like, and the things that characters act out an emoji with. All of it is worked out here, as one channel of 48000 samples a second from -1 to 1, so there are no sound files.</summary>
public static partial class ToySounds
{
    public const int Rate = 48000;

    /// <summary>What comes out of the gun: never quite what one expects.</summary>
    public static IReadOnlyList<(string Name, Func<float[]> Make)> Shots { get; } =
    [
        ("pew", () => Join(0.42, (0, Bang(0.5)), (0, Slide(0.30, 2600, 210, 0.75, 0.10, wobble: 0.05)))),
        ("boing", () => Join(0.85, (0, Bang(0.55)), (0.02, Boing(0.80)))),
        ("honk", () => Join(0.50, (0, Bang(0.45)), (0.03, Horn(0.16, 330)), (0.21, Horn(0.24, 262)))),
        ("quack", () => Join(0.42, (0, Bang(0.5)), (0.03, Quack(0.24)))),
        ("raspberry", () => Join(0.60, (0, Bang(0.4)), (0.02, Raspberry(0.52)))),
        ("cork", () => Join(0.55, (0, Cork()), (0.07, Slide(0.40, 520, 2100, 0.42, 0.40, wobble: 0.02)))),
        ("cannon", () => Join(0.80, (0, Boom(0.55)), (0.34, Squeak(0.13, 1500)), (0.52, Squeak(0.16, 1900)))),
    ];

    /// <summary>When it hits the picture.</summary>
    public static IReadOnlyList<(string Name, Func<float[]> Make)> Hits { get; } =
    [
        ("glass", () => Join(0.75, (0, Bang(0.6)), (0.02, Glass(0.70, 1)))),
        ("glass2", () => Join(0.75, (0, Bang(0.55)), (0.015, Glass(0.70, 7)))),
        ("ricochet", () => Join(0.85, (0, Bang(0.6)), (0.03, Slide(0.60, 3300, 900, 0.40, 0.28, wobble: 0.035)), (0.02, Mul(Glass(0.6, 3), 0.6f)))),
    ];

    /// <summary>What whoever fires screams meanwhile. Each is a voice of its own, and played faster or slower it is that of somebody else.</summary>
    public static IReadOnlyList<(string Name, Func<float[]> Make)> Screams { get; } =
    [
        ("aaah", () => Scream(1.25, x => 430 + 520 * Math.Sin(Math.PI * Math.Pow(x, 0.6)), _ => 1, 0.05, 6.5, 0.35)),
        ("goat", () => Scream(1.15, x => 470 - 90 * x, x => 0.62 + 0.38 * Math.Sign(Math.Sin(2 * Math.PI * 9.5 * x * 1.15)), 0.03, 9.5, 0.75)),
        ("yodel", () => Scream(1.30, x => (int)(x * 9) % 2 == 0 ? 480 : 800, _ => 1, 0.02, 6, 0.15)),
        ("squeal", () => Scream(1.20, x => 900 + 620 * Math.Min(1, x * 3) - 500 * Math.Max(0, x - 0.75) * 4, _ => 1, 0.07, 8, 0.25)),
        ("maniac", () => Scream(1.35, x => 760 - 300 * x + 240 * Math.Abs(Math.Sin(Math.PI * 7 * x)), x => Math.Pow(Math.Abs(Math.Sin(Math.PI * 7 * x)), 0.5), 0.02, 6, 0.30)),
        ("falling", () => Scream(1.40, x => 980 * Math.Pow(0.30, x), _ => 1, 0.06, 5.5, 0.45)),
    ];

    // ---- What they are made of ----

    private static float[] Make(double seconds, Func<double, double> at, double attack = 0.002, double release = 0.012)
    {
        var s = new float[(int)(seconds * Rate)];
        for (var i = 0; i < s.Length; i++)
        {
            var t = i / (double)Rate;
            s[i] = (float)(at(t) * Math.Min(1, t / attack) * Math.Min(1, (seconds - t) / release)); // A sudden start or end would click.
        }
        return s;
    }

    /// <summary>Puts them together, each from its own moment on, and as loud as each other.</summary>
    private static float[] Join(double seconds, params (double From, float[] What)[] parts)
    {
        var s = new float[(int)(seconds * Rate)];
        foreach (var (from, what) in parts)
            for (int i = 0, to = (int)(from * Rate); i < what.Length && to + i < s.Length; i++) s[to + i] += what[i];
        var fade = Rate / 60;
        for (var i = 0; i < fade; i++) s[^(i + 1)] *= i / (float)fade;
        var peak = Math.Max(0.01f, s.Max(Math.Abs));
        return Mul(s, 0.9f / peak);
    }

    private static float[] Mul(float[] s, float by) => [.. s.Select(v => v * by)];

    private static Func<double> Noise(int seed) { var r = new Random(seed); return () => r.NextDouble() * 2 - 1; }

    /// <summary>The start of each shot, so that it is still a gun.</summary>
    private static float[] Bang(double loud)
    {
        var (noise, low, turn) = (Noise(3), 0.0, 0.0);
        return Make(0.16, t =>
        {
            low += (noise() - low) * (0.10 + 0.6 * Math.Exp(-t / 0.012));
            turn += 2 * Math.PI * (70 + 330 * Math.Exp(-t / 0.018)) / Rate;
            return loud * (1.5 * low * Math.Exp(-t / 0.030) + 0.9 * Math.Sin(turn) * Math.Exp(-t / 0.045));
        }, 0.0008);
    }

    private static float[] Boom(double seconds)
    {
        var (noise, low, turn) = (Noise(9), 0.0, 0.0);
        return Make(seconds, t =>
        {
            low += (noise() - low) * (0.03 + 0.4 * Math.Exp(-t / 0.03));
            turn += 2 * Math.PI * (52 + 160 * Math.Exp(-t / 0.05)) / Rate;
            return Math.Tanh(2.4 * (1.8 * low * Math.Exp(-t / 0.13) + Math.Sin(turn) * Math.Exp(-t / 0.17))) * 0.8;
        }, 0.0008);
    }

    /// <summary>A slide whistle.</summary>
    private static float[] Slide(double seconds, double from, double to, double loud, double fades, double wobble)
    {
        var (noise, turn) = (Noise(5), 0.0);
        return Make(seconds, t =>
        {
            var pitch = from * Math.Pow(to / from, t / seconds) * (1 + wobble * Math.Sin(2 * Math.PI * 9 * t));
            turn += 2 * Math.PI * pitch / Rate;
            return loud * Math.Exp(-t / fades) * (Math.Sin(turn) + 0.25 * Math.Sin(2 * turn) + 0.10 * Math.Sin(3 * turn) + 0.03 * noise());
        }, 0.006, 0.03);
    }

    /// <summary>A door spring that was let go.</summary>
    private static float[] Boing(double seconds)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            var shake = Math.Exp(-t / 0.28);
            var pitch = 165 * (1 + 0.55 * shake * Math.Sin(2 * Math.PI * (13 + 9 * t) * t)) * (1 + 0.5 * t);
            turn += 2 * Math.PI * pitch / Rate;
            return 0.75 * Math.Exp(-t / 0.30) * (Math.Sin(turn) + 0.7 * Math.Sin(2 * turn) + 0.55 * Math.Sin(3 * turn) + 0.4 * Math.Sin(5 * turn));
        }, 0.003, 0.05);
    }

    /// <summary>The horn of a clown.</summary>
    private static float[] Horn(double seconds, double pitch)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            turn += 2 * Math.PI * pitch * (1 + 0.10 * Math.Exp(-t / 0.02) - 0.10 * t / seconds) / Rate;
            var v = 0.0;
            for (var k = 1; k <= 12; k++) v += Math.Sin(k * turn) * Near(k * pitch, 950, 420) + 0.5 * Math.Sin(k * turn) * Near(k * pitch, 2300, 500);
            return 0.42 * v;
        }, 0.008, 0.03);
    }

    private static double Near(double pitch, double middle, double wide) => Math.Exp(-(pitch - middle) * (pitch - middle) / (2 * wide * wide)) + 0.06;

    /// <summary>A buzzing voice through a mouth that opens and closes.</summary>
    private static float[] Voice(double seconds, Func<double, double> pitch, Func<double, double> mouth, double loud, double rough)
    {
        var (noise, turn, drift) = (Noise(11), 0.0, 0.0);
        return Make(seconds, t =>
        {
            drift += (noise() - drift) * 0.01;
            var f = pitch(t / seconds) * (1 + rough * drift);
            turn += 2 * Math.PI * f / Rate;
            var (v, open) = (0.0, mouth(t / seconds));
            for (var k = 1; k <= 22 && k * f < 9000; k++) v += Math.Sin(k * turn + k * k * 0.3) * (Near(k * f, open, 260) + 0.7 * Near(k * f, open * 2.1, 380));
            return loud * v;
        }, 0.006, 0.03);
    }

    private static float[] Quack(double seconds) => Voice(seconds, x => 300 - 95 * x, x => 800 + 900 * Math.Sin(Math.PI * Math.Min(1, x * 1.3)), 0.30, 2.5);

    /// <summary>A mouth wide open, and a voice that is far too much for it.</summary>
    /// <param name="pitch">From the start at 0 to the end at 1, and so is how loud it is.</param>
    /// <param name="rough">How hoarse, from 0 to 1.</param>
    private static float[] Scream(double seconds, Func<double, double> pitch, Func<double, double> loud, double shake, double shakes, double rough)
    {
        var (noise, turn, drift, f, l) = (Noise(17), 0.0, 0.0, pitch(0), 0.0);
        return Join(seconds, (0, Make(seconds, t =>
        {
            var x = t / seconds;
            f += (pitch(x) - f) * 0.0025; // A voice slides.
            l += (loud(x) - l) * 0.004;
            drift += (noise() - drift) * 0.02;
            var now = f * (1 + shake * Math.Sin(2 * Math.PI * shakes * t) * Math.Min(1, t * 4) + 0.25 * rough * drift);
            turn += 2 * Math.PI * now / Rate;
            var (v, wide) = (0.0, 0.75 + 0.25 * Math.Min(1, t / 0.12)); // From "w" to "aah".
            for (var k = 1; k * now < 7000; k++)
                v += Math.Sin(k * turn + k * k * 0.4) * (Near(k * now, 950 * wide, 260) + 0.8 * Near(k * now, 1500 * wide, 300) + 0.45 * Near(k * now, 3000, 450));
            v *= 1 + 0.55 * rough * Math.Sin(turn / 2); // Breaks at every other beat.
            return l * Math.Tanh(0.42 * v + 0.10 * rough * noise());
        }, 0.02, 0.12)));
    }

    private static float[] Raspberry(double seconds)
    {
        var (noise, turn, wander, soft) = (Noise(21), 0.0, 0.0, 0.0);
        return Make(seconds, t =>
        {
            var x = t / seconds;
            wander += (noise() - wander) * 0.004;
            turn += (92 - 40 * x + 26 * Math.Sin(x * 11)) * (1 + 6 * wander) / Rate;
            var flap = Math.Pow(Math.Abs(Math.Sin(Math.PI * turn)), 0.35) * 2 - 1; // Lips that meet again and again.
            soft += (flap + 0.35 * noise() * Math.Max(0, flap) - soft) * 0.22;
            return 0.85 * soft * (1 - 0.6 * x);
        }, 0.01, 0.06);
    }

    private static float[] Cork()
    {
        var turn = 0.0;
        return Make(0.09, t =>
        {
            turn += 2 * Math.PI * (380 + 900 * t / 0.09) / Rate;
            return 1.1 * Math.Sin(turn) * Math.Exp(-t / 0.022);
        }, 0.001);
    }

    /// <summary>A rubber toy.</summary>
    private static float[] Squeak(double seconds, double pitch)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            var x = t / seconds;
            turn += 2 * Math.PI * pitch * (0.75 + 0.45 * Math.Sin(Math.PI * Math.Min(1, x * 1.15))) / Rate;
            return 0.40 * (Math.Sin(turn) + 0.5 * Math.Sin(2 * turn) + 0.3 * Math.Sin(3 * turn));
        }, 0.008, 0.03);
    }

    private static float[] Glass(double seconds, int seed)
    {
        var r = new Random(seed);
        var rings = Enumerable.Range(0, 16).Select(i => (Pitch: 2300 + r.NextDouble() * 5200, At: i < 5 ? r.NextDouble() * 0.03 : 0.05 + r.NextDouble() * 0.40, Loud: i < 5 ? 0.20 : 0.05 + 0.10 * r.NextDouble(), Fades: 0.02 + r.NextDouble() * 0.07)).ToList();
        var noise = Noise(seed + 1);
        var last = 0.0;
        return Make(seconds, t =>
        {
            var n = noise();
            var v = 0.35 * (n - last) * Math.Exp(-t / 0.025);
            last = n;
            foreach (var g in rings) if (t >= g.At) v += g.Loud * Math.Exp(-(t - g.At) / g.Fades) * Math.Sin(2 * Math.PI * g.Pitch * (t - g.At));
            return v;
        }, 0.0008, 0.05);
    }
}
