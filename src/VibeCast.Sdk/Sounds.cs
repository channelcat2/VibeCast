using System.Runtime.InteropServices;

namespace VibeCast;

public enum Cue { Move, Select, Back, Open, Home, /// <summary>A toy gun fired into the air. Since version 23.</summary>
    Shot, /// <summary>One that hits the screen. Since version 23.</summary>
    Hit, /// <summary>Something falls on a head. Since version 23.</summary>
    Bonk }

/// <summary>
/// Short, quiet sounds for the menus. They are worked out when first needed, so there are no sound files. Windows plays one at a time,
/// and a new one takes over from the last, so a held button stays a soft tick.
/// </summary>
public static class Sounds
{
    private const int Rate = 48000;
    private static readonly Dictionary<Cue, byte[]> Made = [];
    private static long _last;
#if DEBUG
    internal static readonly List<Cue> Played = [];
#endif

    /// <summary>Says whether sounds may play now.</summary>
    public static Func<bool> Allowed { get; set; } = () => false;

    /// <summary>Whether one may play over what is on.</summary>
    internal static Func<bool> OverAllowed { get; set; } = () => false;

    /// <summary>Plays one that belongs to what is on, also over a film, unless that has the sound output to itself.</summary>
    internal static void Over(Cue cue)
    {
#if DEBUG
        Played.Add(cue);
#endif
        if (OverAllowed()) PlaySoundW(Data(cue), 0, 0x1 | 0x2 | 0x4);
    }

    public static void Play(Cue cue)
    {
#if DEBUG
        Played.Add(cue);
#endif
        if (!Allowed()) return;
        var now = Environment.TickCount64;
        if (cue == Cue.Move && now - _last < 60) return;
        _last = now;
        PlaySoundW(Data(cue), 0, 0x1 | 0x2 | 0x4); // In the background, no default beep, from memory.
    }

    /// <summary>Lets go of the sound output, so a film can have it.</summary>
    public static void Stop() => PlaySoundW(null, 0, 0);

    /// <summary>A wave file in memory that never moves, because Windows goes on reading it.</summary>
    internal static byte[] Data(Cue cue)
    {
        if (Made.TryGetValue(cue, out var ready)) return ready;
        var samples = cue switch
        {
            Cue.Move => Mix(0.05, (1175, 0, 0.045, 0.012)),
            Cue.Select => Mix(0.16, (659, 0, 0.06, 0.035), (988, 0.035, 0.06, 0.04)),
            Cue.Back => Mix(0.15, (784, 0, 0.05, 0.03), (523, 0.035, 0.055, 0.04)),
            Cue.Open => Mix(0.75, (392, 0, 0.045, 0.16), (587, 0.06, 0.045, 0.17), (784, 0.12, 0.05, 0.18), (1175, 0.18, 0.025, 0.16)),
            Cue.Shot => Pop(0.26, 620, 0.085, 0),
            Cue.Hit => Pop(0.42, 540, 0.075, 0.022),
            Cue.Bonk => Mix(0.22, (420, 0, 0.09, 0.035), (285, 0.05, 0.06, 0.05)),
            _ => Mix(0.6, (784, 0, 0.035, 0.13), (587, 0.06, 0.04, 0.15), (392, 0.12, 0.05, 0.16)),
        };
        var wave = GC.AllocateUninitializedArray<byte>(44 + samples.Length * 2, pinned: true);
        var header = new Writer(wave);
        header.Text("RIFF").Int(36 + samples.Length * 2).Text("WAVEfmt ").Int(16).Short(1).Short(1).Int(Rate).Int(Rate * 2).Short(2).Short(16)
            .Text("data").Int(samples.Length * 2);
        for (var i = 0; i < samples.Length; i++) header.Short((short)(samples[i] * short.MaxValue));
        return Made[cue] = wave;
    }

    /// <summary>Soft bell notes: pitch, start, loudness and how fast each dies away.</summary>
    private static double[] Mix(double seconds, params (double Pitch, double Start, double Loud, double Decay)[] notes)
    {
        var s = new double[(int)(seconds * Rate)];
        foreach (var n in notes)
            for (var i = (int)(n.Start * Rate); i < s.Length; i++)
            {
                var t = i / (double)Rate - n.Start;
                var swell = Math.Min(1, t / 0.004); // A sudden start would click.
                var w = 2 * Math.PI * n.Pitch * t;
                s[i] += n.Loud * swell * Math.Exp(-t / n.Decay) * (Math.Sin(w) + 0.18 * Math.Exp(-t / n.Decay) * Math.Sin(2 * w));
            }
        var fade = Math.Min(s.Length, Rate / 100);
        for (var i = 0; i < fade; i++) s[^(i + 1)] *= i / (double)fade; // So would a sudden end.
        return s;
    }

    /// <summary>A toy gun: a tone that falls quickly with a little noise in it, and after it some glass. Quieter than what people say in a film.</summary>
    private static double[] Pop(double seconds, double pitch, double loud, double glass)
    {
        var s = new double[(int)(seconds * Rate)];
        var random = new Random(5);
        var (turn, dull) = (0.0, 0.0);
        for (var i = 0; i < s.Length; i++)
        {
            var t = i / (double)Rate;
            turn += 2 * Math.PI * (90 + (pitch - 90) * Math.Exp(-t / 0.028)) / Rate;
            dull += (random.NextDouble() * 2 - 1 - dull) * 0.35;
            s[i] = Math.Min(1, t / 0.002) * loud * (Math.Sin(turn) * Math.Exp(-t / 0.055) + 1.1 * dull * Math.Exp(-t / 0.018));
        }
        if (glass > 0)
            foreach (var (p, at) in new[] { (3130.0, 0.05), (4210, 0.08), (3720, 0.13), (5080, 0.17), (4460, 0.24) })
                for (var i = (int)(at * Rate); i < s.Length; i++) { var t = i / (double)Rate - at; s[i] += glass * Math.Min(1, t / 0.001) * Math.Exp(-t / 0.035) * Math.Sin(2 * Math.PI * p * t); }
        var fade = Math.Min(s.Length, Rate / 100);
        for (var i = 0; i < fade; i++) s[^(i + 1)] *= i / (double)fade;
        return s;
    }

    private sealed class Writer(byte[] to)
    {
        private int _at;
        public Writer Text(string s) { foreach (var c in s) to[_at++] = (byte)c; return this; }
        public Writer Int(int v) { BitConverter.TryWriteBytes(to.AsSpan(_at), v); _at += 4; return this; }
        public Writer Short(short v) { BitConverter.TryWriteBytes(to.AsSpan(_at), v); _at += 2; return this; }
    }

    [DllImport("winmm")] private static extern bool PlaySoundW(byte[]? sound, nint module, uint flags);
}
