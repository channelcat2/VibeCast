namespace VibeCast.Core;

/// <summary>What is heard in the arcade.</summary>
public static partial class ToySounds
{
    /// <summary>By name. Those that begin with "loop" have no beginning and no end.</summary>
    public static IReadOnlyDictionary<string, Func<float[]>> Crane { get; } = new Dictionary<string, Func<float[]>>
    {
        ["loop-motor"] = () => Loop(1, (110, 0.30), (220, 0.22), (331, 0.10), (442, 0.08), (663, 0.05), (884, 0.035), (47, 0.12)),
        ["loop-winch"] = () => Loop(1, (165, 0.22), (330, 0.20), (497, 0.12), (828, 0.09), (1159, 0.06), (1656, 0.03), (23, 0.10)),
        ["press"] = () => Join(0.10, (0, Click(1500, 0.004, 0.5)), (0.045, Click(1100, 0.005, 0.35))),
        ["start"] = () => Notes(0.075, 0.16, 0.5, 72, 76, 79, 84),
        ["drop"] = () => Slide(0.55, 1250, 330, 0.30, 0.40, 0.012),
        ["grab"] = () => Join(0.32, (0, Servo(0.22, 260, 420)), (0.21, Click(700, 0.014, 0.7))),
        ["open"] = () => Join(0.26, (0, Click(800, 0.010, 0.5)), (0.02, Servo(0.18, 420, 300))),
        ["home"] = () => Join(0.14, (0, Click(420, 0.018, 0.6)), (0.05, Click(520, 0.012, 0.4))),
        ["soft"] = () => Thud(150, 0.050, 0.06),
        ["box"] = () => Join(0.16, (0, Thud(230, 0.030, 0.30)), (0, Click(620, 0.012, 0.5))),
        ["plastic"] = () => Join(0.09, (0, Click(2300, 0.007, 0.6)), (0, Click(3700, 0.004, 0.3)), (0.004, Click(1350, 0.010, 0.4))),
        ["candy"] = () => Join(0.06, (0, Click(3400, 0.005, 0.6)), (0, Click(5100, 0.003, 0.35))),
        ["ball"] = () => Join(0.13, (0, Click(880, 0.016, 0.7)), (0, Click(1980, 0.006, 0.3))),
        ["metal"] = () => Join(0.45, (0, Ding(0.45, 2650, 0.10)), (0, Ding(0.45, 3970, 0.07)), (0, Click(1500, 0.006, 0.4))),
        ["blue"] = () => Notes(0.07, 0.30, 0.5, 79, 86, 91),
        ["gold"] = () => Notes(0.08, 0.50, 0.5, 72, 79, 84, 88, 91, 96),
        ["miss"] = () => Notes(0.17, 0.30, 0.45, 67, 64, 60),
        ["tick"] = () => Notes(0.05, 0.07, 0.4, 84),
        ["win"] = () => Fanfare(false),
        ["jackpot"] = () => Fanfare(true),
        ["loop-music"] = Music,
    };

    private static double Pitch(double note) => 440 * Math.Pow(2, (note - 69) / 12);

    /// <summary>Whole swings in a second, so that its end fits its beginning.</summary>
    private static float[] Loop(double seconds, params (int Pitch, double Loud)[] parts)
    {
        var s = new float[(int)(seconds * Rate)];
        for (var i = 0; i < s.Length; i++)
        {
            var t = i / (double)Rate;
            var shake = 1 + 0.25 * Math.Sin(2 * Math.PI * 23 * t) + 0.12 * Math.Sin(2 * Math.PI * 31 * t);
            s[i] = (float)(parts.Sum(p => p.Loud * Math.Sin(2 * Math.PI * p.Pitch * t + p.Pitch)) * shake);
        }
        return s;
    }

    private static float[] Click(double pitch, double fades, double loud)
    {
        var noise = Noise((int)pitch);
        return Make(Math.Max(0.03, fades * 7), t => loud * Math.Exp(-t / fades) * (Math.Sin(2 * Math.PI * pitch * t) + 0.45 * noise() * Math.Exp(-t / 0.0015)), 0.0004);
    }
    private static float[] Ding(double seconds, double pitch, double fades) => Make(seconds, t => 0.4 * Math.Exp(-t / fades) * (Math.Sin(2 * Math.PI * pitch * t) + 0.5 * Math.Sin(2 * Math.PI * pitch * 1.507 * t) * Math.Exp(-t / 0.05)), 0.0006, 0.05);

    private static float[] Thud(double pitch, double fades, double hiss)
    {
        var (noise, low, turn) = (Noise(31), 0.0, 0.0);
        return Make(0.20, t =>
        {
            low += (noise() - low) * 0.09;
            turn += 2 * Math.PI * pitch * (0.55 + 0.45 * Math.Exp(-t / 0.02)) / Rate;
            return 0.8 * Math.Sin(turn) * Math.Exp(-t / fades) + (2.2 * low + hiss * noise()) * Math.Exp(-t / (fades * 0.6)) * 0.7;
        }, 0.0015);
    }

    private static float[] Servo(double seconds, double from, double to)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            turn += (from + (to - from) * t / seconds) / Rate;
            var x = turn % 1;
            return 0.16 * (x < 0.5 ? 1 : -1) + 0.12 * Math.Sin(2 * Math.PI * turn * 2) + 0.10 * Math.Sin(2 * Math.PI * turn * 5);
        }, 0.008, 0.02);
    }

    /// <summary>A small organ of the kind that arcades have: a square that is not quite even, with a bell on top.</summary>
    private static float[] Tone(double seconds, double note, double loud, double fades, double even = 0.5)
    {
        var f = Pitch(note);
        return Make(seconds, t =>
        {
            var v = 0.0;
            for (var k = 1; k <= 9 && k * f < 14000; k++) v += Math.Sin(Math.PI * k * even) / k * Math.Sin(2 * Math.PI * k * f * t);
            return loud * Math.Exp(-t / fades) * (v * 0.8 + 0.35 * Math.Sin(2 * Math.PI * f * 4 * t) * Math.Exp(-t / 0.06));
        }, 0.002, 0.02);
    }

    private static float[] Notes(double apart, double last, double loud, params int[] notes) =>
        Join(apart * (notes.Length - 1) + last + 0.05, [.. notes.Select((n, i) => (i * apart, Tone(i == notes.Length - 1 ? last : apart * 1.6, n, loud, 0.16)))]);

    private static float[] Fanfare(bool large)
    {
        var parts = new List<(double, float[])>();
        void Chord(double at, double seconds, double loud, params int[] notes) { foreach (var n in notes) parts.Add((at, Tone(seconds, n, loud / notes.Length * 1.6, 0.30, 0.42))); }
        Chord(0.00, 0.14, 0.6, 67, 72); Chord(0.13, 0.14, 0.6, 67, 72); Chord(0.26, 0.14, 0.6, 67, 72);
        Chord(0.39, 0.34, 0.7, 72, 76, 79); Chord(0.72, 0.18, 0.6, 71, 74, 79); Chord(0.90, large ? 0.45 : 1.0, 0.8, 72, 76, 79, 84);
        if (large) { Chord(1.32, 0.20, 0.7, 77, 81, 84); Chord(1.52, 0.20, 0.7, 79, 83, 86); Chord(1.72, 1.4, 0.9, 72, 79, 84, 88, 91); }
        var from = large ? 1.74 : 0.92;
        for (var i = 0; i < (large ? 26 : 12); i++) parts.Add((from + i * 0.055, Mul(Ding(0.35, Pitch(new[] { 84, 88, 91, 96 }[i % 4] + 12 * (i / 4 % 2)), 0.09), 0.35f)));
        return Join(large ? 3.4 : 2.1, [.. parts]);
    }

    /// <summary>Eight bars that go around: a bouncy bass, broken chords, a tune and a light beat. Written for VibeCast.</summary>
    private static float[] Music()
    {
        const double beat = 60 / 126.0;
        var length = (int)(32 * beat * Rate);
        var s = new float[length];
        void Put(double at, float[] what) { for (int i = 0, to = (int)(at * beat * Rate); i < what.Length; i++) s[(to + i) % length] += what[i]; }
        int[][] chords = [[60, 64, 67], [57, 60, 64], [53, 57, 60], [55, 59, 62], [60, 64, 67], [52, 55, 59], [53, 57, 60], [55, 59, 65]];
        for (var bar = 0; bar < 8; bar++)
        {
            var c = chords[bar];
            for (var k = 0; k < 8; k++)
            {
                if (k % 2 == 0 || k == 5) Put(bar * 4 + k * 0.5, Tone(0.20, c[0] - 24 + (k is 4 or 5 ? 7 : 0), 0.30, 0.14, 0.5));
                Put(bar * 4 + k * 0.5 + 0.25, Tone(0.16, c[k % 3] + 12, 0.085, 0.07, 0.25));
                Put(bar * 4 + k * 0.5, Mul(Click(k % 2 == 0 ? 5200 : 7800, 0.006, 0.6), 0.10f));
            }
            Put(bar * 4 + 1, Mul(Thud(330, 0.03, 0.9), 0.13f));
            Put(bar * 4 + 3, Mul(Thud(330, 0.03, 0.9), 0.13f));
        }
        (double At, int Note, double Long)[] tune =
        [
            (0, 79, 0.75), (0.75, 76, 0.25), (1, 79, 0.5), (1.5, 84, 1), (3, 83, 0.5), (3.5, 79, 0.5), (4, 81, 0.75), (4.75, 79, 0.25), (5, 76, 0.5), (5.5, 72, 1.5),
            (8, 77, 0.5), (8.5, 81, 0.5), (9, 84, 0.5), (9.5, 81, 1), (11, 79, 0.5), (11.5, 77, 0.5), (12, 79, 1.5), (14, 74, 0.5), (14.5, 77, 0.5), (15, 83, 1),
            (16, 84, 0.75), (16.75, 83, 0.25), (17, 84, 0.5), (17.5, 88, 1), (19, 86, 0.5), (19.5, 84, 0.5), (20, 83, 0.75), (20.75, 79, 0.25), (21, 76, 0.5), (21.5, 79, 1.5),
            (24, 81, 0.5), (24.5, 84, 0.5), (25, 89, 0.5), (25.5, 88, 0.5), (26, 86, 0.5), (26.5, 84, 0.5), (27, 81, 1), (28, 83, 0.5), (28.5, 86, 0.5), (29, 83, 0.5), (29.5, 79, 1.5),
        ];
        foreach (var (at, note, @long) in tune) Put(at, Tone(@long * beat * 1.1, note, 0.17, 0.30, 0.35));
        return Mul(s, 0.8f / s.Max(Math.Abs));
    }
}
