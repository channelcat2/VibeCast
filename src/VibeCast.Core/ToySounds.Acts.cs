namespace VibeCast.Core;

// What is heard while a character acts out an emoji, by the cues of EmojiAct.
public static partial class ToySounds
{
    /// <summary>Each with how loud it is played, from 0 to 1.</summary>
    public static IReadOnlyDictionary<string, (float Loud, Func<float[]> Make)> Acts { get; } = new Dictionary<string, (float, Func<float[]>)>
    {
        ["clink"] = (0.30f, () => Join(0.9, (0, Bell(0.9, 2350, 0.22)), (0.012, Mul(Bell(0.8, 3120, 0.16), 0.7f)))),
        ["gulp"] = (0.42f, () => Join(0.26, (0, Chirp(0.11, 170, 420, 0.9)), (0.12, Chirp(0.09, 240, 560, 0.55)))),
        ["burp"] = (0.55f, () => Join(0.75, (0, Voice(0.70, x => 104 - 34 * x + 9 * Math.Sin(x * 40), x => 430 + 420 * Math.Sin(Math.PI * Math.Min(1, x * 1.2)), 0.5, 7)), (0, Mul(Raspberry(0.62), 0.16f)))),
        ["crack"] = (0.50f, () => Join(0.75, (0, Bang(0.7)), (0.004, Mul(Bell(0.12, 3300, 0.03), 0.5f)), (0.035, Hiss(0.70, _ => 6500, 0.8, t => 0.9 * Math.Exp(-t / 0.16))))),
        ["crunch"] = (0.45f, () => Join(0.50, (0, Crackle(0.42, 60, 2600, 5)), (0.02, Mul(Bell(0.2, 820, 0.05), 0.5f)), (0.14, Mul(Bell(0.2, 640, 0.05), 0.5f)))),
        ["chuck"] = (0.45f, () => Whoosh(0.42, 500, 2100)),
        ["whoosh"] = (0.40f, () => Whoosh(0.34, 700, 2600)),
        ["clank"] = (0.45f, () => Join(1.25, [.. new[] { (0.0, 1.0f, 1180.0), (0.40, 0.55f, 1260), (0.58, 0.32f, 1220), (0.68, 0.20f, 1300), (0.75, 0.12f, 1250) }.Select(h => (h.Item1, Mul(Tin(h.Item3), h.Item2)))])),
        ["pour"] = (0.32f, () => Pouring(2.5)),
        ["sniff"] = (0.45f, () => Join(1.15, (0, Hiss(0.22, t => 2200 + 6000 * t, 0.5, t => 0.8 * Math.Sin(Math.PI * t / 0.22))), (0.30, Hiss(0.30, t => 2000 + 6000 * t, 0.5, t => Math.Sin(Math.PI * t / 0.30))), (0.66, Voice(0.45, x => 430 - 130 * x + 22 * Math.Sin(x * 34), _ => 620, 0.16, 2)))),
        ["shake"] = (0.35f, () => Join(1.15, [.. Enumerable.Range(0, 11).Select(i => (i * 0.094, Mul(Hiss(0.085, _ => i % 2 == 0 ? 1500 : 2100, 0.6, t => Math.Sin(Math.PI * t / 0.085)), 0.4f + 0.05f * i)))])),
        ["cork"] = (0.75f, () => Join(0.60, (0, Cork()), (0, Mul(Boom(0.30), 0.55f)), (0.02, Hiss(0.55, _ => 5200, 0.7, t => 0.35 * Math.Exp(-t / 0.14))))),
        ["spray"] = (0.30f, () => Join(2.1, (0, Hiss(2.1, t => 5200 - 900 * t, 0.7, t => Math.Exp(-t / 1.3))))),
        ["slurp"] = (0.36f, () => { var n = Noise(31); var soft = 0.0; return Join(0.70, (0, Hiss(0.68, t => 900 + 2600 * t, 0.16, t => { soft += (n() - soft) * 0.004; return Math.Sin(Math.PI * t / 0.68) * (0.55 + 0.45 * Math.Sin(2 * Math.PI * 23 * t) + 6 * soft); }))); }),
        ["spit"] = (0.65f, () => Join(0.65, (0, Hiss(0.50, t => 3600 - 4200 * t, 0.8, t => Math.Exp(-t / 0.16))), (0, Mul(Raspberry(0.45), 0.55f)), (0.03, Mul(Voice(0.35, x => 320 - 90 * x, _ => 900, 0.4, 3), 0.5f)))),
        ["cough"] = (0.45f, () => Join(0.80, [.. new[] { 0.0, 0.27, 0.50 }.Select((at, i) => (at, Mul(Join(0.24, (0, Hiss(0.20, _ => 1700, 0.7, t => Math.Exp(-t / 0.05))), (0.005, Voice(0.17, x => 290 - 120 * x, _ => 780, 0.5, 5))), 1 - 0.18f * i)))])),
        ["splat"] = (0.70f, () => Join(0.62, (0, Mul(Bang(1), 0.8f)), (0, Hiss(0.35, t => 1900 * Math.Exp(-t / 0.10) + 260, 0.5, t => 1.3 * Math.Exp(-t / 0.07))), (0.05, Chirp(0.12, 520, 160, 0.4)), (0.16, Crackle(0.40, 26, 700, 8)))),
        ["yum"] = (0.36f, () => Join(0.85, (0, Voice(0.45, x => 235 + 90 * Math.Sin(Math.PI * x), _ => 300, 0.34, 1)), (0.42, Voice(0.40, x => 330 - 110 * x, x => x < 0.35 ? 420 + 1500 * x : 950 - 900 * (x - 0.35), 0.36, 1)))),
        ["thunk"] = (0.60f, () => Join(1.70, (0, Mul(Boom(0.45), 0.9f)), (0.30, Mul(Bang(0.6), 0.5f)), (0.40, Feedback(1.25)))),
        ["womp"] = (0.50f, () => Join(3.05, (0, Brass(0.42, 294, 0.0)), (0.5, Brass(0.42, 277, 0.0)), (1.0, Brass(0.42, 262, 0.0)), (1.5, Brass(1.50, 247, 0.06)))),
        ["rimshot"] = (0.60f, () => Join(1.95, (0.02, Drum(0.22, 190, 0.8)), (0.27, Drum(0.26, 118, 0.35)), (0.69, Mul(Boom(0.30), 0.55f)), (0.69, Cymbal(1.25)))),
        ["shout"] = (0.30f, () => Join(1.55, (0, Horned(0.42, x => 330 + 150 * x)), (0.47, Horned(0.42, x => 350 + 170 * x)), (0.94, Horned(0.58, x => 380 + 230 * Math.Sin(Math.PI * Math.Min(1, x * 1.4)))))),
        ["kaching"] = (0.40f, () => Join(1.10, (0, Mul(Bang(0.6), 0.5f)), (0.07, Crackle(0.10, 90, 3000, 3)), (0.16, Bell(0.90, 2093, 0.26)), (0.165, Mul(Bell(0.90, 2794, 0.24), 0.8f)))),
        ["flick"] = (0.20f, () => Join(0.11, (0, Hiss(0.10, t => 2600 + 38000 * t, 0.6, t => Math.Sin(Math.PI * Math.Pow(t / 0.10, 0.6)))))),
        ["bang"] = (0.75f, () => Join(0.90, (0, Mul(Boom(0.25), 0.9f)), (0, Bang(0.9)), (0.05, Mul(Crackle(0.80, 60, 4200, 11), 0.35f)))),
        ["munch"] = (0.36f, () => Join(0.62, [.. Enumerable.Range(0, 4).Select(i => (i * 0.15, Mul(Crackle(0.11, 110 - 15 * i, 1500 - 150 * i, 17 + i), 1 - 0.15f * i)))])),
        ["riff"] = (0.22f, () => Riff()),
        ["ding"] = (0.42f, () => Join(1.10, (0, Mul(Bang(0.4), 0.35f)), (0, Bell(1.05, 1568, 0.32)), (0.05, Mul(Bell(0.9, 2349, 0.28), 0.6f)))),
        ["fanfare"] = (0.40f, () => Join(1.55, (0, Brass(0.15, 392, 0)), (0.17, Brass(0.15, 392, 0)), (0.34, Brass(0.15, 523, 0)), (0.51, Mul(Brass(1.0, 659, 0.02), 1)), (0.51, Mul(Brass(1.0, 523, 0.02), 0.7f)))),
        ["fuse"] = (0.26f, () => Join(1.72, (0, Hiss(1.70, _ => 6200, 0.6, t => 0.5 + 0.2 * t)), (0, Mul(Crackle(1.70, 70, 5200, 23), 0.7f)))),
        // What people do to each other, by the ids of Pokes.
        ["slap"] = (0.70f, () => Join(0.40, (0, Bang(1)), (0, Hiss(0.12, _ => 2300, 0.8, t => 1.3 * Math.Exp(-t / 0.022))), (0.02, Mul(Boom(0.18), 0.4f)))),
        ["bonk"] = (0.55f, () => Join(0.75, (0, Drum(0.20, 210, 0.2)), (0.01, Chirp(0.11, 620, 1700, 0.55)), (0.13, Chirp(0.20, 1500, 640, 0.45)), (0.36, Mul(Bell(0.35, 1320, 0.10), 0.3f)))),
        ["tickle"] = (0.42f, () => Join(1.50, [.. Enumerable.Range(0, 9).Select(i => (i * 0.155, Mul(Voice(0.12, x => 430 + 25 * (i % 3) - 90 * x, x => 700 + 500 * x, 0.42, 2), 1 - 0.07f * i)))])),
        ["highfive"] = (0.70f, () => Join(0.45, (0, Mul(Bang(0.9), 0.9f)), (0.006, Hiss(0.16, _ => 1500, 0.9, t => 1.2 * Math.Exp(-t / 0.03))), (0.10, Mul(Bell(0.3, 2093, 0.12), 0.25f)))),
        ["hug"] = (0.36f, () => Join(1.05, (0, Voice(1.0, x => 250 + 75 * Math.Sin(Math.PI * Math.Min(1, x * 1.5)) - 50 * x, x => 780 - 250 * x, 0.36, 1)))),
        ["kiss"] = (0.55f, () => Join(0.40, (0, Hiss(0.13, t => 2600 + 9000 * t, 0.2, t => 0.6 * Math.Pow(t / 0.13, 2))), (0.13, Chirp(0.07, 480, 1500, 0.9)), (0.135, Mul(Bang(0.4), 0.3f)))),
        ["popcorn"] = (0.42f, () => Join(0.55, (0, Crackle(0.35, 45, 1900, 37)), (0.02, Mul(Crackle(0.45, 26, 1100, 39), 0.7f)))),
        ["snowball"] = (0.60f, () => Join(0.50, (0, Hiss(0.40, t => 3400 * Math.Exp(-t / 0.12) + 700, 0.7, t => 1.2 * Math.Exp(-t / 0.06))), (0, Mul(Boom(0.14), 0.5f)), (0.04, Crackle(0.35, 70, 3400, 41)))),
        ["balloon"] = (0.65f, () => Join(0.95, [(0, Mul(Bang(0.8), 0.7f)), (0.01, Hiss(0.70, t => 2600 * Math.Exp(-t / 0.2) + 500, 0.7, t => Math.Exp(-t / 0.14))), .. Enumerable.Range(0, 9).Select(i => (0.18 + i * 0.075, Chirp(0.05, 700 + 170 * (i * 5 % 7), 1500 + 210 * (i * 3 % 5), 0.25)))])),
        ["pillow"] = (0.75f, () => Join(0.45, (0, Mul(Boom(0.30), 0.8f)), (0, Hiss(0.34, _ => 650, 0.8, t => 1.1 * Math.Exp(-t / 0.07))))),
        ["duck"] = (0.50f, () => Join(0.60, (0, Mul(Drum(0.10, 260, 0.1), 0.6f)), (0.01, Voice(0.16, x => 720 + 420 * Math.Sin(Math.PI * x), _ => 1700, 0.55, 2)), (0.27, Mul(Voice(0.22, x => 800 + 300 * Math.Sin(Math.PI * x), _ => 1500, 0.5, 2), 0.7f)))),
        ["rose"] = (0.36f, () => Join(1.0, [.. new[] { 1047.0, 1319, 1568, 2093 }.Select((f, i) => (i * 0.075, Mul(Bell(0.7, f, 0.2), 0.5f)))])),
        ["boom"] = (0.95f, () => Join(1.50, (0, Boom(0.95)), (0, Mul(Bang(1), 0.7f)), (0.10, Mul(Crackle(0.9, 40, 1400, 29), 0.30f)), (0.55, Mul(Slide(0.80, 1500, 420, 0.5, 0.9, 0.02), 0.22f)))),
    };

    // ---- What they are made of ----

    /// <summary>Metal or glass that was struck.</summary>
    private static float[] Bell(double seconds, double pitch, double fades) => Make(seconds, t =>
    {
        var v = 0.0;
        foreach (var (by, loud) in new[] { (1.0, 0.5), (2.01, 0.22), (2.76, 0.30), (5.40, 0.16), (8.1, 0.06) }) if (pitch * by < 18000) v += loud * Math.Exp(-t * Math.Sqrt(by) / fades) * Math.Sin(2 * Math.PI * pitch * by * t);
        return v;
    }, 0.0008, 0.05);

    /// <summary>An empty can.</summary>
    private static float[] Tin(double pitch) => Make(0.35, t =>
    {
        var v = 0.0;
        foreach (var (by, loud) in new[] { (1.0, 0.5), (1.47, 0.4), (2.09, 0.35), (2.93, 0.25), (4.11, 0.2) }) v += loud * Math.Exp(-t * by / 0.075) * Math.Sin(2 * Math.PI * pitch * by * t);
        return v;
    }, 0.0006, 0.05);

    private static float[] Chirp(double seconds, double from, double to, double loud)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            turn += 2 * Math.PI * from * Math.Pow(to / from, t / seconds) / Rate;
            return loud * Math.Sin(turn) * Math.Sin(Math.PI * Math.Pow(t / seconds, 0.6));
        });
    }

    /// <summary>Air or water: noise around a pitch.</summary>
    /// <param name="wide">From 0 for almost a whistle to 1 for a wide rush.</param>
    private static float[] Hiss(double seconds, Func<double, double> pitch, double wide, Func<double, double> loud)
    {
        var (noise, low, band) = (Noise(41), 0.0, 0.0);
        return Make(seconds, t =>
        {
            var f = 2 * Math.Sin(Math.PI * Math.Min(7000, pitch(t)) / Rate);
            var high = noise() - low - (0.1 + 1.1 * wide) * band;
            band += f * high;
            low += f * band;
            return loud(t) * band;
        }, 0.004, 0.02);
    }

    private static float[] Whoosh(double seconds, double from, double to) => Join(seconds, (0, Hiss(seconds, t => from + (to - from) * Math.Sin(Math.PI * t / seconds), 0.25, t => Math.Pow(Math.Sin(Math.PI * t / seconds), 2))));

    /// <summary>Many small breaks, one after the other.</summary>
    private static float[] Crackle(double seconds, double each, double pitch, int seed)
    {
        var r = new Random(seed);
        var (v, turn, tone) = (0.0, 0.0, pitch);
        return Make(seconds, t =>
        {
            if (r.NextDouble() < each / Rate) (v, tone) = (0.4 + 0.6 * r.NextDouble(), pitch * (0.6 + 0.8 * r.NextDouble()));
            v *= 0.9965;
            turn += 2 * Math.PI * tone / Rate;
            return v * (0.6 * Math.Sin(turn) + 0.7 * (r.NextDouble() * 2 - 1));
        }, 0.002, 0.03);
    }

    /// <summary>Out of a bottle: glug, glug, and a splash below.</summary>
    private static float[] Pouring(double seconds)
    {
        List<(double, float[])> all = [(0, Hiss(seconds, t => 1500 + 500 * Math.Sin(t * 9), 0.6, t => 0.28 * Math.Min(1, t * 5)))];
        var r = new Random(8);
        for (var t = 0.03; t < seconds - 0.2; t += 0.13 + 0.05 * r.NextDouble()) all.Add((t, Chirp(0.12, 210 + 60 * r.NextDouble() + 90 * t, 430 + 120 * r.NextDouble() + 120 * t, 0.8)));
        for (var i = 0; i < 60; i++) all.Add((r.NextDouble() * (seconds - 0.1), Chirp(0.03, 900 + 900 * r.NextDouble(), 1500 + 1500 * r.NextDouble(), 0.16)));
        return Join(seconds, [.. all]);
    }

    /// <summary>A microphone that hears itself.</summary>
    private static float[] Feedback(double seconds)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            turn += 2 * Math.PI * (2150 + 40 * Math.Sin(2 * Math.PI * 5 * t)) / Rate;
            var grows = Math.Min(1, Math.Pow(t / 0.35, 2)) * (t < 0.6 ? 1 : Math.Exp(-(t - 0.6) / 0.16));
            return 0.30 * grows * Math.Tanh(2 * (Math.Sin(turn) + 0.3 * Math.Sin(1.5 * turn)));
        }, 0.02, 0.1);
    }

    /// <summary>A trumpet or a trombone. It droops at the end when it is sad.</summary>
    private static float[] Brass(double seconds, double pitch, double sad)
    {
        var turn = 0.0;
        return Make(seconds, t =>
        {
            var x = t / seconds;
            var f = pitch * (0.97 + 0.03 * Math.Min(1, t / 0.04)) * (1 - sad * 1.6 * Math.Pow(x, 3)) * (1 + (sad > 0 ? 0.022 * Math.Min(1, t * 2) * Math.Sin(2 * Math.PI * 5.6 * t) : 0));
            turn += 2 * Math.PI * f / Rate;
            // The hand before the bell opens: wah.
            var (v, open) = (0.0, 700 + 1300 * Math.Sin(Math.PI * Math.Min(1, 0.15 + x * (sad > 0 ? 0.85 : 1))));
            for (var k = 1; k <= 18 && k * f < 9000; k++) v += Math.Sin(k * turn) / Math.Sqrt(k) * (0.25 + Near(k * f, open, 600));
            return 0.34 * v * (1 - 0.35 * x);
        }, 0.018, 0.05);
    }

    private static float[] Drum(double seconds, double pitch, double wires)
    {
        var (noise, turn, last) = (Noise(51), 0.0, 0.0);
        return Make(seconds, t =>
        {
            turn += 2 * Math.PI * pitch * (1 + 0.8 * Math.Exp(-t / 0.012)) / Rate;
            var n = noise();
            var v = Math.Sin(turn) * Math.Exp(-t / 0.055) + wires * (n - 0.6 * last) * Math.Exp(-t / 0.045);
            last = n;
            return v * 0.8;
        }, 0.0006, 0.03);
    }

    private static float[] Cymbal(double seconds)
    {
        var (noise, one, two) = (Noise(61), 0.0, 0.0);
        return Make(seconds, t =>
        {
            var n = noise();
            var v = 0.0;
            foreach (var f in new[] { 3170.0, 4290, 5410, 6730, 8210, 9870 }) v += Math.Sin(2 * Math.PI * f * t + 3 * Math.Sin(2 * Math.PI * f * 0.37 * t));
            var high = n - 1.6 * one + 0.7 * two;
            (two, one) = (one, n);
            return (0.10 * v + 0.32 * high) * Math.Exp(-t / 0.32);
        }, 0.0008, 0.1);
    }

    /// <summary>Somebody shouts "hey" through a megaphone, which leaves only the middle of the voice.</summary>
    private static float[] Horned(double seconds, Func<double, double> pitch)
    {
        var voice = Voice(seconds, pitch, x => 700 + 900 * Math.Min(1, x * 3), 0.6, 2);
        var (low, high) = (0.0, 0.0);
        for (var i = 0; i < voice.Length; i++)
        {
            var v = Math.Tanh(3.5 * voice[i]);
            low += (v - low) * 0.36;
            high += (low - high) * 0.10;
            voice[i] = (float)(0.8 * (low - high) * Math.Min(1, (voice.Length - i) / (0.05 * Rate)));
        }
        return voice;
    }

    /// <summary>An electric guitar, far too loud for its amplifier.</summary>
    private static float[] Riff()
    {
        (double At, double For, int Note)[] notes = [(0, 0.36, 0), (0.40, 0.17, 0), (0.60, 0.36, 5), (1.0, 0.17, 0), (1.2, 0.17, 7), (1.4, 0.36, 10), (1.8, 0.17, 8), (2.0, 1.05, 12)];
        return Join(3.1, [.. notes.Select(n =>
        {
            var root = 110 * Math.Pow(2, n.Note / 12.0);
            double[] at = [0, 0, 0];
            var soft = 0.0;
            return (n.At, Make(n.For, t =>
            {
                var bend = n.For > 1 ? 1 + 0.012 * Math.Min(1, t * 2) * Math.Sin(2 * Math.PI * 6 * t) : 1;
                var v = 0.0;
                for (var i = 0; i < 3; i++) { at[i] = (at[i] + root * bend * (i == 0 ? 1 : i == 1 ? 1.4983 : 2.003) / Rate) % 1; v += 2 * at[i] - 1; }
                var loud = Math.Tanh(4.5 * v * Math.Exp(-t / (n.For * 1.6)));
                soft += (loud - soft) * 0.30;
                return 0.55 * soft;
            }, 0.004, 0.03));
        })]);
    }
}
