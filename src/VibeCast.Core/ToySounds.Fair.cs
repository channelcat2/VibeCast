namespace VibeCast.Core;

// What is heard at the packs and games of Discover.
public static partial class ToySounds
{
    /// <summary>Each with how loud it is played, from 0 to 1.</summary>
    public static IReadOnlyDictionary<string, (float Loud, Func<float[]> Make)> Fair { get; } = new Dictionary<string, (float, Func<float[]>)>
    {
        // Packs and cards.
        ["fair-crinkle"] = (0.20f, () => Join(0.16, (0, Crackle(0.14, 150, 4200, 51)), (0, Mul(Crackle(0.12, 260, 7600, 52), 0.6f)))),
        ["fair-rip"] = (0.42f, () => Join(0.42, (0, Hiss(0.38, t => 2600 + 9000 * t, 0.5, t => (0.5 + 0.5 * Math.Abs(Math.Sin(t * 210))) * Math.Sin(Math.PI * Math.Min(1, t / 0.38)))), (0, Mul(Crackle(0.38, 320, 5200, 53), 0.8f)))),
        ["fair-open"] = (0.40f, () => Join(1.5, (0, Mul(Whoosh(0.5, 400, 3200), 0.7f)), (0.10, Mul(Shimmer(1.3, 1046, 9), 0.7f)))),
        ["fair-slide"] = (0.22f, () => Hiss(0.16, t => 1800 + 7000 * t, 0.7, t => Math.Sin(Math.PI * Math.Pow(t / 0.16, 0.7)))),
        ["fair-flip"] = (0.34f, () => Join(0.16, (0, Hiss(0.09, t => 3000 + 26000 * t, 0.7, t => Math.Sin(Math.PI * t / 0.09))), (0.075, Mul(Bang(0.4), 0.45f)))),
        ["fair-common"] = (0.26f, () => Join(0.5, (0, Mul(Pluck(0.45, 523), 1)), (0.05, Mul(Pluck(0.4, 784), 0.5f)))),
        ["fair-uncommon"] = (0.30f, () => Join(0.9, (0, Pluck(0.5, 587)), (0.07, Pluck(0.5, 740)), (0.14, Pluck(0.7, 880)))),
        ["fair-rare"] = (0.38f, () => Join(1.6, (0, Mul(Boom(0.4), 0.5f)), (0, Pluck(0.6, 659)), (0.08, Pluck(0.6, 831)), (0.16, Pluck(0.6, 988)), (0.24, Pluck(1.1, 1319)), (0.24, Mul(Shimmer(1.2, 1319, 5), 0.4f)))),
        ["fair-epic"] = (0.48f, () => Join(2.4, (0, Mul(Boom(0.7), 0.9f)), (0, Chord(2.2, [220, 277, 330, 440], 0.5)), (0.05, Pluck(0.7, 880)), (0.13, Pluck(0.7, 1109)), (0.21, Pluck(0.7, 1319)), (0.29, Pluck(1.4, 1760)), (0.29, Mul(Shimmer(1.8, 1760, 6), 0.6f)))),
        ["fair-legendary"] = (0.62f, () => Join(3.6, [(0, Mul(Boom(0.95), 1)), (0, Mul(Cymbal(1.8), 0.45f)), (0, Chord(1.0, [196, 247, 294, 392], 0.8)), (0.55, Chord(2.9, [262, 330, 392, 523, 659], 1)), (0.55, Mul(Boom(0.6), 0.6f)), .. new[] { 784.0, 988, 1175, 1568, 1976, 2349, 3136 }.Select((p, i) => (0.10 + i * 0.075, Mul(Pluck(1.4, p), 0.8f))), (0.6, Mul(Shimmer(2.8, 2093, 8), 0.7f))])),
        ["fair-swell"] = (0.36f, () => Make(1.5, t => 0.35 * Math.Pow(t / 1.5, 2) * (Math.Sin(2 * Math.PI * (70 * t + 22 * t * t)) + 0.6 * Math.Sin(2 * Math.PI * (140 * t + 60 * t * t)) + 0.3 * Math.Sin(2 * Math.PI * (281 * t + 150 * t * t))))),
        // Games.
        ["fair-throw"] = (0.36f, () => Whoosh(0.26, 700, 2400)),
        ["fair-pop"] = (0.80f, () => Join(0.45, (0, Bang(1)), (0, Hiss(0.10, _ => 2600, 0.9, t => 1.3 * Math.Exp(-t / 0.018))), (0.01, Mul(Chirp(0.07, 900, 260, 0.6), 0.5f)), (0.05, Mul(Crackle(0.30, 40, 2600, 57), 0.12f)))),
        ["fair-thud"] = (0.55f, () => Join(0.3, (0, Drum(0.12, 150, 0.1)), (0, Mul(Bang(0.6), 0.45f)))),
        ["fair-clank"] = (0.45f, () => Join(0.5, (0, Clunk(0.42, 1)), (0, Mul(Bang(0.4), 0.35f)))),
        ["fair-clink"] = (0.30f, () => Clunk(0.35, 1.5)),
        ["fair-peg"] = (0.24f, () => Join(0.35, (0, Pluck(0.33, 880)), (0, Mul(Bang(0.2), 0.12f)))),
        ["fair-tick"] = (0.26f, () => Join(0.06, (0, Hiss(0.03, _ => 3400, 0.5, t => Math.Exp(-t / 0.005))), (0, Mul(Drum(0.05, 420, 0), 0.6f)))),
        ["fair-land"] = (0.46f, () => Join(1.2, (0, Drum(0.18, 180, 0.1)), (0.03, Pluck(0.8, 784)), (0.12, Pluck(1.0, 1175)))),
        ["fair-hammer"] = (0.85f, () => Join(0.9, (0, Boom(0.45)), (0, Bang(1)), (0.02, Mul(Clunk(0.7, 0.4), 0.7f)))),
        ["fair-rise"] = (0.24f, () => Slide(0.9, 240, 1500, 0.4, 0.8, 0.01)),
        ["fair-bell"] = (0.60f, () => Join(2.4, (0, Mul(Bang(0.6), 0.4f)), (0, Bell(2.3, 1244, 0.7)), (0.004, Mul(Bell(2.0, 1864, 0.5), 0.6f)), (0.002, Mul(Bell(2.0, 622, 0.8), 0.4f)))),
        ["fair-win"] = (0.42f, () => Join(1.9, [.. new[] { 523.0, 659, 784, 1047, 784, 1047 }.Select((p, i) => (i * 0.095, Mul(Brass(i == 5 ? 0.9 : 0.12, p, 0), i == 5 ? 1 : 0.8f))), (0.475, Mul(Brass(0.9, 659, 0), 0.6f)), (0.475, Mul(Shimmer(1.3, 2093, 6), 0.4f))])),
        ["fair-miss"] = (0.30f, () => Join(0.8, (0, Brass(0.22, 311, 0)), (0.24, Brass(0.42, 233, 0.05)))),
        ["fair-deal"] = (0.24f, () => Join(0.5, [.. Enumerable.Range(0, 5).Select(i => (i * 0.07, Hiss(0.07, t => 2600 + 22000 * t, 0.7, t => Math.Sin(Math.PI * t / 0.07))))])),
        ["fair-pick"] = (0.34f, () => Join(0.9, (0, Pluck(0.5, 784)), (0.06, Pluck(0.8, 1175)))),
    };

    /// <summary>A string that is plucked: bright at first, and round after that.</summary>
    private static float[] Pluck(double seconds, double pitch) => Make(seconds, t =>
    {
        var v = 0.0;
        for (var k = 1; k <= 7; k++) v += Math.Sin(2 * Math.PI * pitch * k * (1 + 0.0004 * k * k) * t) / Math.Pow(k, 1.5) * Math.Exp(-t * (3.2 + k * 2.6) / seconds * 0.8);
        return v * 0.5;
    });

    private static float[] Chord(double seconds, double[] pitches, double loud) => Make(seconds, t =>
    {
        var v = 0.0;
        foreach (var p in pitches) for (var k = 1; k <= 5; k++) v += (Math.Sin(2 * Math.PI * p * k * 1.0025 * t) + Math.Sin(2 * Math.PI * p * k * 0.9975 * t)) / (k * k);
        return v / pitches.Length * 0.4 * loud * Math.Min(1, t / 0.03) * Math.Exp(-t / seconds * 2.6);
    });

    /// <summary>Many small bells, one after the other.</summary>
    private static float[] Shimmer(double seconds, double pitch, int seed)
    {
        var r = new Random(seed);
        double[] steps = [1, 1.125, 1.25, 1.5, 1.6875, 2, 2.25, 2.5];
        return Join(seconds, [.. Enumerable.Range(0, (int)(seconds * 16)).Select(i => { var at = r.NextDouble() * seconds * 0.7; return (at, Mul(Bell(Math.Min(0.7, seconds - at), pitch * steps[r.Next(steps.Length)], 0.12), (float)(0.5 * (1 - at / seconds)))); })]);
    }

    /// <summary>A heavy bottle of tin.</summary>
    private static float[] Clunk(double seconds, double high) => Make(seconds, t =>
        0.42 * high * (Math.Sin(2 * Math.PI * 611 * high * t) * Math.Exp(-t / 0.07) + 0.8 * Math.Sin(2 * Math.PI * 1427 * high * t) * Math.Exp(-t / 0.05) + 0.5 * Math.Sin(2 * Math.PI * 2310 * high * t) * Math.Exp(-t / 0.035) + 0.3 * Math.Sin(2 * Math.PI * 3790 * high * t) * Math.Exp(-t / 0.02)));
}
