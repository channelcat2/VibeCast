namespace VibeCast.Core;

/// <summary>What the toy gun of a party sounds like, and the things that characters act out an emoji with. All of it is worked out here, as one channel of 48000 samples a second from -1 to 1, so there are no sound files.</summary>
public static partial class ToySounds
{
    public const int Rate = 48000;

    /// <summary>What comes out of the gun: a pistol, never twice quite the same.</summary>
    public static IReadOnlyList<(string Name, Func<float[]> Make)> Shots { get; } = [.. Enumerable.Range(0, 9).Select(i => ($"pistol{i}", (Func<float[]>)(() => Pistol(i))))];

    /// <summary>When it hits the picture.</summary>
    public static IReadOnlyList<(string Name, Func<float[]> Make)> Hits { get; } =
    [
        ("glass", () => Join(0.75, (0, Bang(0.3)), (0.02, Glass(0.70, 1)))),
        ("glass2", () => Join(0.75, (0, Bang(0.3)), (0.015, Glass(0.70, 7)))),
        ("ricochet", () => Join(0.85, (0, Bang(0.3)), (0.03, Slide(0.60, 3300, 900, 0.40, 0.28, wobble: 0.035)), (0.02, Mul(Glass(0.6, 3), 0.6f)))),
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

    /// <summary>A shot as one hears it from beside: the crack, the pressure of it, the slide that goes back and forth, and what the walls send back.</summary>
    private static float[] Pistol(int seed)
    {
        var r = new Random(seed * 7919 + 5);
        double Some(double from, double to) => from + (to - from) * r.NextDouble();
        var (deep, sharp, hard, rings, back, forth) = (Some(58, 76), Some(0.0025, 0.0045), Some(0.020, 0.032), Some(0.15, 0.24), Some(0.058, 0.075), Some(0.100, 0.130));
        var walls = new[] { (At: Some(0.028, 0.045), Loud: 0.20), (At: Some(0.075, 0.105), Loud: 0.16), (At: Some(0.150, 0.200), Loud: 0.12) };
        double Low(ref double state, double value, double pitch) => state += (value - state) * (1 - Math.Exp(-2 * Math.PI * pitch / Rate));
        var (noise, last, blast, blast2, tail, tail2, turn) = (Noise(seed + 31), 0.0, 0.0, 0.0, 0.0, 0.0, 0.0);
        var shot = Make(0.95, t =>
        {
            var n = noise();
            var crack = (n - last) * Math.Exp(-t / sharp);
            last = n;
            var open = 2400 + 11000 * Math.Exp(-t / 0.018);
            Low(ref blast2, Low(ref blast, n, open), open);
            turn += 2 * Math.PI * (deep + 190 * Math.Exp(-t / 0.011)) / Rate;
            Low(ref tail2, Low(ref tail, n, 900 + 3200 * Math.Exp(-t / 0.10)), 4200);
            return Math.Tanh(3.0 * (1.3 * crack + 3.4 * blast2 * Math.Exp(-t / hard) + 0.55 * Math.Sin(turn) * Math.Exp(-t / 0.038))) + 1.1 * tail2 * Math.Exp(-t / rings) * Math.Min(1, t / 0.012);
        }, 0.0004, 0.08);
        var dull = 0.0;
        var echo = shot.Select(v => (float)Low(ref dull, v, 2600)).ToArray();
        return Join(1.0, [(0, shot), .. walls.Select(w => (w.At, Mul(echo, (float)w.Loud))), (back, Mul(Clack(seed, 2500), 0.11f)), (forth, Mul(Clack(seed + 50, 1900), 0.15f))]);
    }

    /// <summary>Metal on metal.</summary>
    private static float[] Clack(int seed, double pitch)
    {
        var noise = Noise(seed);
        return Make(0.05, t => 0.6 * noise() * Math.Exp(-t / 0.004) + Math.Exp(-t / 0.010) * (0.5 * Math.Sin(2 * Math.PI * pitch * t) + 0.35 * Math.Sin(2 * Math.PI * pitch * 1.73 * t) + 0.2 * Math.Sin(2 * Math.PI * pitch * 2.61 * t)), 0.0005);
    }

    /// <summary>A dull blow.</summary>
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
