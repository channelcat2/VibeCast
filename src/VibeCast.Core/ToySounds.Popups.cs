namespace VibeCast.Core;

// What is heard with popups over a film, by the names of PopupSounds.
public static partial class ToySounds
{
    /// <summary>Each with how loud it is played, from 0 to 1. A film goes on below them, so none is long.</summary>
    public static IReadOnlyDictionary<string, (float Loud, Func<float[]> Make)> Popups => field ??= new Dictionary<string, (float, Func<float[]>)>
    {
        ["pop"] = (0.34f, () => Join(0.14, (0, Chirp(0.10, 320, 980, 1)))),
        ["ding"] = Acts["ding"], ["tick"] = Fair["fair-tick"], ["kaching"] = Acts["kaching"], ["fanfare"] = Acts["fanfare"], ["big_win"] = Fair["fair-legendary"], ["win"] = Fair["fair-win"],
        ["chime"] = Acts["rose"],
        ["correct"] = (0.34f, () => Join(0.9, (0, Bell(0.4, 988, 0.2)), (0.11, Bell(0.8, 1319, 0.3)))),
        ["wrong"] = (0.26f, () => Join(0.75, (0, Buzz(0.22, 165)), (0.28, Buzz(0.42, 131)))),
        ["coin"] = (0.26f, () => Join(0.7, (0, Mul(Bell(0.10, 988, 0.2), 0.7f)), (0.075, Bell(0.6, 1319, 0.24)))),
        ["level_up"] = (0.32f, () => Join(1.3, [.. new[] { 392.0, 523, 659, 784, 1047, 1319 }.Select((p, i) => (i * 0.07, Pluck(i == 5 ? 0.9 : 0.35, p)))])),
        ["drumroll"] = (0.42f, () => Rolling(2.0)),
        ["rimshot"] = Acts["rimshot"], ["sad_trombone"] = Acts["womp"], ["aww"] = Fair["fair-miss"],
        ["applause"] = (0.34f, () => Clapping(3.2)),
        ["crickets"] = (0.20f, () => Join(2.6, [.. new[] { 0.0, 0.62, 1.24, 1.86 }.SelectMany(at => Enumerable.Range(0, 4).Select(i => (at + i * 0.062, Make(0.045, t => Math.Sin(2 * Math.PI * 4350 * t) * Math.Sin(Math.PI * t / 0.045), 0.004, 0.01))))])),
        ["gong"] = (0.55f, () => Join(3.6, (0, Mul(Boom(0.35), 0.35f)), (0, Gong(3.5)))),
        ["bell"] = Fair["fair-bell"], ["suspense"] = Fair["fair-swell"], ["thud"] = Fair["fair-thud"],
        ["heartbeat"] = (0.70f, () => Join(2.4, [.. Enumerable.Range(0, 3).SelectMany(i => new[] { (i * 0.8, Drum(0.20, 62, 0)), (i * 0.8 + 0.22, Mul(Drum(0.18, 54, 0), 0.7f)) })])),
        ["magic"] = (0.34f, () => Join(2.2, [.. Enumerable.Range(0, 14).Select(i => (i * 0.045, Mul(Pluck(0.8, 392 * Math.Pow(2, new[] { 0, 2, 4, 7, 9 }[i % 5] / 12.0 + i / 5)), 0.5f))), (0.55, Mul(Shimmer(1.6, 1568, 21), 0.7f))])),
        ["whoosh"] = Acts["whoosh"], ["boom"] = Acts["bang"], ["splat"] = Acts["splat"], ["guitar"] = Acts["riff"], ["cheers"] = Acts["clink"], ["gulp"] = Acts["gulp"], ["cork"] = Acts["cork"], ["burp"] = Acts["burp"], ["quack"] = Acts["duck"], ["kiss"] = Acts["kiss"],
        ["glass"] = (0.45f, () => Join(0.85, (0, Mul(Bang(0.6), 0.6f)), (0.01, Glass(0.8, 5)))),
        ["airhorn"] = (0.30f, () => Join(1.5, [.. new[] { (0.0, 0.14), (0.2, 0.14), (0.4, 0.95) }.Select(h => (h.Item1, Horn(h.Item2)))])),
        ["pistol"] = (0.45f, () => Recorded("pistol0.wav")),
    };

    private static float[] Buzz(double seconds, double pitch) => Make(seconds, t =>
    {
        var v = 0.0;
        for (var k = 1; k <= 15; k += 2) v += Math.Sin(2 * Math.PI * pitch * k * t) / k + 0.6 * Math.Sin(2 * Math.PI * pitch * 1.012 * k * t) / k;
        return 0.5 * v;
    }, 0.005, 0.03);

    /// <summary>Several horns at once, a little apart from each other.</summary>
    private static float[] Horn(double seconds) => Make(seconds, t =>
    {
        var v = 0.0;
        foreach (var p in new[] { 466.0, 554, 698 }) for (var k = 1; k <= 9; k++) v += Math.Sin(2 * Math.PI * p * k * t * (1 - 0.03 * Math.Exp(-t / 0.03))) / Math.Pow(k, 0.9);
        return 0.7 * Math.Tanh(0.6 * v);
    }, 0.012, 0.05);

    /// <summary>Two sticks that get faster and louder, and a stroke at the end.</summary>
    private static float[] Rolling(double seconds)
    {
        List<(double, float[])> all = [];
        var r = new Random(4);
        for (var t = 0.0; t < seconds; t += 0.034 + 0.006 * r.NextDouble()) all.Add((t, Mul(Drum(0.12, 185 + 14 * r.NextDouble(), 0.9), (float)(0.18 + 0.5 * Math.Pow(t / seconds, 1.6)))));
        all.Add((seconds + 0.03, Drum(0.3, 120, 0.8)));
        all.Add((seconds + 0.03, Mul(Cymbal(1.1), 0.8f)));
        return Join(seconds + 1.2, [.. all]);
    }

    /// <summary>Many hands, each with its own pace, that come in and tire again.</summary>
    private static float[] Clapping(double seconds)
    {
        var r = new Random(12);
        float[][] claps = [.. Enumerable.Range(0, 9).Select(i => { var (noise, low, band) = (Noise(70 + i), 0.0, 0.0); var f = 2 * Math.Sin(Math.PI * (950 + 170 * i) / Rate); return Make(0.05, t => { var high = noise() - low - 0.7 * band; band += f * high; low += f * band; return band * Math.Exp(-t / 0.009); }, 0.0006, 0.01); })];
        List<(double, float[])> all = [];
        for (var hand = 0; hand < 34; hand++)
        {
            var (pace, clap, loud, until) = (0.17 + 0.10 * r.NextDouble(), claps[r.Next(claps.Length)], 0.35 + 0.65 * r.NextDouble(), seconds * (0.72 + 0.28 * r.NextDouble()));
            for (var t = 0.35 * r.NextDouble(); t < until; t += pace * (0.9 + 0.2 * r.NextDouble())) all.Add((t, Mul(clap, (float)(loud * Math.Min(1, 1.6 * (seconds - t) / seconds)))));
        }
        return Join(seconds, [.. all]);
    }

    /// <summary>It grows for a moment after the stroke, and shimmers as it goes.</summary>
    private static float[] Gong(double seconds)
    {
        var r = new Random(17);
        var parts = Enumerable.Range(0, 26).Select(i => (Pitch: 82 * Math.Pow(1 + i * 0.46, 1.06) * (1 + 0.02 * r.NextDouble()), Turn: r.NextDouble() * 6, Loud: 1 / (1 + i * 0.22), Slow: 0.02 + 0.012 * i, Fades: 1.5 / (1 + i * 0.12))).ToArray();
        return Make(seconds, t => { var v = 0.0; foreach (var p in parts) v += p.Loud * (1 - Math.Exp(-t / p.Slow)) * Math.Exp(-t / p.Fades) * Math.Sin(2 * Math.PI * p.Pitch * t + p.Turn); return 0.16 * v; }, 0.001, 0.3);
    }
}
