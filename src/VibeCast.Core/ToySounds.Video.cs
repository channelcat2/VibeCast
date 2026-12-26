namespace VibeCast.Core;

/// <summary>What is heard in the video store, and in the room where its films are watched.</summary>
public static partial class ToySounds
{
    public static IReadOnlyDictionary<string, Func<float[]>> Video { get; } = new Dictionary<string, Func<float[]>>
    {
        // On carpet: mostly the weight of a step, and a little of the shoe.
        ["step"] = () => Join(0.24, (0, Soft(0.16, 700, 0.030, 0.9)), (0, Mul(Thud(74, 0.040, 0.02), 0.5f)), (0.055, Soft(0.12, 1500, 0.022, 0.30))),
        ["take"] = () => Join(0.34, (0, Rub(0.20, 1700, 3400, 0.45)), (0.16, Mul(Click(1250, 0.008, 0.5), 0.7f))),
        ["back"] = () => Join(0.30, (0, Rub(0.12, 2600, 1500, 0.35)), (0.11, Mul(Thud(210, 0.028, 0.25), 0.55f)), (0.11, Click(900, 0.010, 0.35))),
        ["open"] = () => Join(0.42, (0, Click(2100, 0.006, 0.8)), (0.004, Click(950, 0.016, 0.6)), (0.03, Rub(0.30, 1200, 2600, 0.18))),
        ["pop"] = () => Join(0.20, (0, Click(1500, 0.007, 0.8)), (0.01, Ding(0.18, 3100, 0.035))),
        ["slide"] = () => Rub(0.55, 900, 2100, 0.42),
        // A cassette: the flap, the pull of the motor, and the heads that come to rest on the tape.
        ["tape"] = () => Join(2.3, (0, Click(760, 0.020, 0.7)), (0.10, Rub(0.34, 700, 1100, 0.3)), (0.36, Mul(Servo(0.52, 118, 96), 1.0f)), (0.90, Mul(Thud(120, 0.045, 0.3), 0.9f)), (0.90, Click(520, 0.022, 0.8)),
            (1.12, Mul(Servo(0.46, 210, 260), 0.55f)), (1.60, Click(840, 0.014, 0.6)), (1.66, Soft(0.6, 2600, 0.25, 0.10))),
        ["tray"] = () => Join(0.95, (0, Click(1100, 0.008, 0.4)), (0.03, Mul(Servo(0.72, 190, 176), 0.45f)), (0.76, Mul(Thud(170, 0.030, 0.25), 0.6f)), (0.76, Click(700, 0.012, 0.5))),
        ["disc"] = () => Join(0.30, (0, Click(2400, 0.006, 0.5)), (0.05, Click(1700, 0.008, 0.35)), (0, Rub(0.14, 3000, 4200, 0.12))),
        ["spin"] = Spin,
        ["on"] = () => Join(1.1, (0, Click(420, 0.022, 0.9)), (0.01, Mul(Thud(62, 0.12, 0.05), 0.7f)), (0.04, Make(1.0, t => 0.030 * Math.Exp(-t / 0.4) * Math.Sin(2 * Math.PI * 9800 * t), 0.02))),
        ["snow"] = () => { var noise = Noise(77); return Make(0.75, t => 0.22 * noise() * (0.8 + 0.2 * Math.Sin(2 * Math.PI * 60 * t)), 0.004, 0.02); },
        ["lamp"] = () => Join(0.12, (0, Click(1900, 0.005, 0.6)), (0.018, Click(1300, 0.007, 0.4))),
        ["sit"] = () => Join(0.8, (0, Soft(0.45, 420, 0.13, 1.0)), (0.05, Rub(0.5, 500, 260, 0.30)), (0, Mul(Thud(58, 0.09, 0.05), 0.5f))),
        ["menu"] = Menu,
        ["soar"] = () => { var (noise, low) = (Noise(12), 0.0); return Make(1.5, t => { low += (noise() - low) * (0.01 + 0.10 * t / 1.5); return 1.1 * low * Math.Pow(t / 1.5, 1.6); }, 0.05, 0.25); },
    };

    /// <summary>Dull noise that dies away.</summary>
    private static float[] Soft(double seconds, double pitch, double fades, double loud)
    {
        var (noise, a, b) = (Noise((int)pitch), 0.0, 0.0);
        var k = 1 - Math.Exp(-2 * Math.PI * pitch / Rate);
        return Make(seconds, t => { a += (noise() - a) * k; b += (a - b) * k; return 3.2 * loud * b * Math.Exp(-t / fades); }, 0.004, 0.02);
    }

    /// <summary>Something rubs along something else.</summary>
    private static float[] Rub(double seconds, double from, double to, double loud)
    {
        var (noise, low, band) = (Noise((int)(from + to)), 0.0, 0.0);
        return Make(seconds, t =>
        {
            var k = 2 * Math.Sin(Math.PI * Math.Min(0.24, (from + (to - from) * t / seconds) / Rate));
            low += k * band;
            band += k * (noise() - low - 0.7 * band);
            return loud * band * Math.Pow(Math.Sin(Math.PI * t / seconds), 0.7);
        }, 0.004, 0.02);
    }

    /// <summary>A disc begins to turn.</summary>
    private static float[] Spin()
    {
        var (turn, noise, low) = (0.0, Noise(4), 0.0);
        return Make(1.7, t =>
        {
            turn += (40 + 330 * (1 - Math.Exp(-t / 0.55))) / Rate;
            low += (noise() - low) * 0.12;
            return (0.10 * Math.Sin(2 * Math.PI * turn) + 0.05 * Math.Sin(4 * Math.PI * turn) + 0.12 * low) * Math.Min(1, t * 2) * Math.Exp(-Math.Max(0, t - 1) / 0.25);
        }, 0.02, 0.1);
    }

    /// <summary>The menu of a disc opens: three soft chords. Written for VibeCast.</summary>
    private static float[] Menu()
    {
        var parts = new List<(double, float[])>();
        double[][] chords = [[48, 60, 64, 67, 71], [53, 60, 65, 69, 72], [55, 62, 67, 71, 74]];
        for (var i = 0; i < chords.Length; i++)
            foreach (var n in chords[i])
            {
                var f = Pitch(n);
                parts.Add((i * 0.52, Make(2.2, t => 0.055 * Math.Exp(-t / 0.75) * (Math.Sin(2 * Math.PI * f * t) + 0.4 * Math.Sin(4 * Math.PI * f * t) * Math.Exp(-t / 0.2)), 0.05, 0.2)));
            }
        return Join(3.2, [.. parts]);
    }
}
