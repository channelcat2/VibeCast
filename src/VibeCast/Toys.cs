using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Plays the sounds of the toy gun and of what characters act out over whatever is on, several at once, each from where it happens on the screen. It has an output of its own at Windows,
/// only while something sounds, so neither a film nor the sounds of the menus end one of them.
/// </summary>
internal static class Toys
{
    private const int Piece = 480, Pieces = 5, Most = 14, StayMs = 2500; // Pieces of 10 ms.
    private sealed class Voice { public required float[] What; public double At, Step; public float Left, Right; }

    /// <summary>Whether it may be heard: 0 for not at all, and null for not even trying.</summary>
    public static Func<float?> Loud { get; set; } = () => null;
    /// <summary>The sound output that a film uses now, by its name at Windows, or null for the usual one.</summary>
    public static Func<string?> Output { get; set; } = () => null;

    private static readonly Lock Gate = new();
    private static readonly List<Voice> Voices = [];
    private static readonly AutoResetEvent Go = new(false);
    private static readonly Random Any = new();
    private static readonly Lazy<Task<(float[][] Shots, float[][] Hits, float[][] Screams)>> Made = new(() => Task.Run(() => (ToySounds.Shots.Select(s => s.Make()).ToArray(), ToySounds.Hits.Select(s => s.Make()).ToArray(), ToySounds.Screams.Select(s => s.Make()).ToArray())));
    private static Thread? _thread;
    private static float _loud;
    private static string? _output;
    private static int _last = -1, _tries;
    private static volatile bool _end;
    internal static long Played, Written;
    internal static string? Trouble;

    /// <summary>Works them out before they are needed.</summary>
    public static void Ready() => _ = (Made.Value, Things.Value);

    /// <param name="side">From 0 at the left of the screen to 1 at the right.</param>
    public static void Shot(double side, bool own) => Say(m => { int i; do i = Any.Next(m.Shots.Length); while (i == _last); return m.Shots[_last = i]; }, side, own ? 0.62f : 0.42f, 0.14);
    public static void Hit(double side, bool own) => Say(m => m.Hits[Any.Next(m.Hits.Length)], side, own ? 0.42f : 0.30f, 0.10);

    /// <summary>Whoever fires screams for as long as they do. Everybody has a voice of their own, and only one.</summary>
    public static void Scream(string who, double side, bool own)
    {
        double voice;
        lock (Gate)
        {
            var now = Environment.TickCount64;
            if (Breath.TryGetValue(who, out var until) && now < until) return;
            voice = 0.82 + who.Aggregate(7, (h, c) => (h * 31 + c) & 0xFFFF) % 8 * 0.075; // The same at all, and each time.
            Breath[who] = now + (long)(1150 / voice);
        }
        Say(m => { int i; do i = Any.Next(m.Screams.Length); while (i == _before); return m.Screams[_before = i]; }, side, own ? 0.36f : 0.25f, 0.05, voice);
    }
    private static readonly Dictionary<string, long> Breath = [];
    private static int _before = -1;

    private static readonly Lazy<Task<Dictionary<string, (float[] What, float Loud)>>> Things = new(() => Task.Run(() => ToySounds.Acts.AsParallel().Select(a => (a.Key, Value: (a.Value.Make(), a.Value.Loud))).ToDictionary(a => a.Key, a => a.Value)));

    /// <summary>One of the cues of an <see cref="EmojiAct"/>. Many of them are only seen.</summary>
    public static async void Cue(string cue, double side, bool own)
    {
        if (!ToySounds.Acts.ContainsKey(cue) || Loud() is null) return;
        var (what, loud) = (await Things.Value)[cue];
        Say(_ => what, side, loud * (own ? 1 : 0.7f), cue is "gulp" or "munch" or "flick" or "clink" or "whoosh" ? 0.08 : 0.02);
    }

    private static async void Say(Func<(float[][] Shots, float[][] Hits, float[][] Screams), float[]> what, double side, float loud, double vary, double speed = 1)
    {
        if (Loud() is not { } may) return;
        var output = Output();
        float[] sound;
        try { sound = what(await Made.Value.ConfigureAwait(false)); }
        catch (InvalidOperationException) { return; }
        lock (Gate)
        {
            (_loud, _end) = (may, false);
            if (_output != output) (_output, _tries) = (output, 0);
            if (Voices.Count >= Most) Voices.RemoveAt(0);
            var pan = (float)Math.Clamp(side, 0.1, 0.9);
            Voices.Add(new() { What = sound, Step = speed * (1 + (Any.NextDouble() * 2 - 1) * vary), Left = loud * MathF.Sqrt(2 * (1 - pan)), Right = loud * MathF.Sqrt(2 * pan) });
            Played++;
            if (_thread is null) (_thread = new Thread(Work) { IsBackground = true, Name = "Toys", Priority = ThreadPriority.AboveNormal }).Start();
        }
        Go.Set();
    }

    /// <summary>Lets go of the sound output at once.</summary>
    public static void Stop() { lock (Gate) Voices.Clear(); _end = true; Go.Set(); }

    private static void Mix(short[] into)
    {
        var both = new float[Piece * 2];
        float loud;
        lock (Gate)
        {
            loud = _loud;
            foreach (var v in Voices)
                for (var i = 0; i < Piece; i++, v.At += v.Step)
                {
                    var n = (int)v.At;
                    if (n + 1 >= v.What.Length) break;
                    var s = v.What[n] + (v.What[n + 1] - v.What[n]) * (float)(v.At - n);
                    (both[i * 2], both[i * 2 + 1]) = (both[i * 2] + s * v.Left, both[i * 2 + 1] + s * v.Right);
                }
            Voices.RemoveAll(v => v.At + 1 >= v.What.Length);
        }
        // Many at once get no louder than one that shouts.
        for (var i = 0; i < both.Length; i++) into[i] = (short)(MathF.Tanh(both[i] * 1.1f) * 0.85f * loud * short.MaxValue);
    }

    private static unsafe void Work()
    {
        while (true)
        {
            Go.WaitOne();
            string? output;
            lock (Gate) { if (Voices.Count == 0) continue; output = _output; }
            using var done = new AutoResetEvent(false);
            var format = new Format { Tag = 1, Channels = 2, Rate = ToySounds.Rate, Bytes = ToySounds.Rate * 4, Block = 4, Bits = 16 };
            nint wave = 0;
            var error = waveOutOpen(out wave, Find(output), format, done.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000);
            if (error != 0)
            {
                Trouble = $"no sound output, {error}";
                if (_tries++ == 0) VlcEngine.Log("toys: " + Trouble);
                lock (Gate) Voices.Clear();
                continue;
            }
            Trouble = null;
            var pieces = Enumerable.Range(0, Pieces).Select(_ => GC.AllocateArray<short>(Piece * 2, pinned: true)).ToArray();
            var heads = GC.AllocateArray<Head>(Pieces, pinned: true);
            var size = Marshal.SizeOf<Head>();
            for (var i = 0; i < Pieces; i++)
            {
                heads[i] = new() { Data = Marshal.UnsafeAddrOfPinnedArrayElement(pieces[i], 0), Length = Piece * 4 };
                waveOutPrepareHeader(wave, Marshal.UnsafeAddrOfPinnedArrayElement(heads, i), size);
                heads[i].Flags |= 1; // As if it had been played.
            }
            var quiet = Environment.TickCount64;
            while (!_end)
            {
                var failed = false;
                for (var i = 0; i < Pieces; i++)
                {
                    if ((Volatile.Read(ref heads[i].Flags) & 1) == 0) continue;
                    Mix(pieces[i]);
                    heads[i].Flags &= ~1;
                    failed |= waveOutWrite(wave, Marshal.UnsafeAddrOfPinnedArrayElement(heads, i), size) != 0;
                    Written++;
                }
                lock (Gate) if (Voices.Count > 0) { quiet = Environment.TickCount64; if (_output != output) break; }
                if (failed || Environment.TickCount64 - quiet > StayMs) break;
                if (!done.WaitOne(500)) break; // The output went away.
            }
            waveOutReset(wave);
            for (var i = 0; i < Pieces; i++) waveOutUnprepareHeader(wave, Marshal.UnsafeAddrOfPinnedArrayElement(heads, i), size);
            waveOutClose(wave);
            lock (Gate) if (Voices.Count > 0 && !_end) Go.Set(); // They go on at the other output.
        }
    }

    /// <summary>The number of that output, for this old and simple way of playing something. The usual one when it isn't there.</summary>
    private static uint Find(string? output)
    {
        if (output is null) return uint.MaxValue;
        for (uint i = 0; i < waveOutGetNumDevs(); i++)
        {
            if (waveOutMessage((nint)i, 0x811, out int bytes, 0) != 0 || bytes is < 2 or > 2000) continue; // DRV_QUERYFUNCTIONINSTANCEIDSIZE
            var name = new char[bytes / 2];
            if (waveOutMessage((nint)i, 0x812, name, bytes) == 0 && new string(name).TrimEnd('\0').Equals(output, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return uint.MaxValue;
    }

    internal static string Describe() { lock (Gate) return $"toys played={Played} written={Written} now={Voices.Count} trouble={Trouble ?? "none"}"; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Format { public short Tag, Channels; public int Rate, Bytes; public short Block, Bits, More; }
#pragma warning disable CS0649 // Windows fills in the rest.
    private struct Head { public nint Data; public int Length, Recorded; public nint User; public int Flags, Loops; public nint Next, Reserved; }
#pragma warning restore CS0649
    [DllImport("winmm")] private static extern int waveOutOpen(out nint wave, uint device, in Format format, nint done, nint instance, uint flags);
    [DllImport("winmm")] private static extern int waveOutPrepareHeader(nint wave, nint head, int size);
    [DllImport("winmm")] private static extern int waveOutUnprepareHeader(nint wave, nint head, int size);
    [DllImport("winmm")] private static extern int waveOutWrite(nint wave, nint head, int size);
    [DllImport("winmm")] private static extern int waveOutReset(nint wave);
    [DllImport("winmm")] private static extern int waveOutClose(nint wave);
    [DllImport("winmm")] private static extern uint waveOutGetNumDevs();
    [DllImport("winmm")] private static extern int waveOutMessage(nint device, uint message, out int one, nint two);
    [DllImport("winmm", CharSet = CharSet.Unicode)] private static extern int waveOutMessage(nint device, uint message, [Out] char[] one, nint two);
}
