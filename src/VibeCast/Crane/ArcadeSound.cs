using System.IO;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Lets the arcade be heard. <see cref="ArcadeFoley"/> makes the sounds and <see cref="ArcadeMixer"/> puts them into the hall; this brings them to the sound
/// output that Windows uses, in surround when that is set to it. The output is only held while something sounds, and a film gets it at once.
/// </summary>
internal sealed class ArcadeSound
{
    /// <summary>Whether it may be heard now: null while a film sends its sound away as it is, and false for a check, which is silent.</summary>
    public static Func<bool?> May { get; set; } = () => null;
    /// <summary>The sound output that a film uses now, by its name at Windows, or null for the usual one.</summary>
    public static Func<string?> Output { get; set; } = () => null;

    private static readonly List<ArcadeSound> All = [];
    /// <summary>Lets go of the sound output at once.</summary>
    public static void Stop() { lock (All) foreach (var s in All) { s._cut = true; s._go.Set(); } }

    private const int LeavesS = 1, RestMs = 1200;
    private readonly AutoResetEvent _go = new(false);
    private Thread? _thread;
    private ArcadeMixer? _mix;
    private volatile ArcadeFoley? _foley;
    private volatile bool _leaves, _wanted, _cut, _sounds = true, _tunes = true;
    private volatile string _state = "not begun";
    private long _pieces;

    /// <summary>Null until the sounds are ready. Without it there is only silence.</summary>
    public ArcadeFoley? Foley => _foley;

    /// <summary>Works the sounds out, and begins as soon as somebody is there.</summary>
    public void Start()
    {
        if (_thread is not null) return;
        lock (All) All.Add(this);
        (_thread = new Thread(Work) { IsBackground = true, Name = "Arcade sound", Priority = ThreadPriority.AboveNormal }).Start();
    }
    public void Hears(bool sounds, bool tunes)
    {
        (_sounds, _tunes) = (sounds, tunes);
        if (_mix is { } m) (m.Sounds, m.Tunes) = (sounds, tunes);
    }
    /// <summary>Told of each picture.</summary>
    public void Follow(in ArcadeMoment moment)
    {
        if (_leaves) return;
        if (!_wanted && moment.Here > 0) { (_wanted, _cut) = (true, false); _go.Set(); }
        _foley?.Follow(moment);
    }
    /// <summary>Nobody sees the machines for now.</summary>
    public void Hush() { _wanted = false; if (_mix is { } m) m.Loud = 0; }
    /// <summary>One goes away, and the hall stays behind. It ends by itself when nothing can be heard any more.</summary>
    public void Leave() { _leaves = true; Hush(); if (_mix is { } m) m.Fades = LeavesS * 0.8f; _go.Set(); }

    private void Work()
    {
        try
        {
            var bank = ArcadeGrains.Bank.GetAwaiter().GetResult();
            while (!_leaves)
            {
                if (!_wanted || _cut) { _state = "waits"; _go.WaitOne(); continue; }
                if (May() is not { } heard) { _state = "a film has the output"; _go.WaitOne(500); continue; }
                try { if (heard) Play(bank); else Pretend(bank); }
                catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException)
                {
                    // The output went away, or there is none. It may come back.
                    if (_state != "no output") VlcEngine.Log($"arcade: no sound output, {e.Message}");
                    _state = "no output";
                    _go.WaitOne(2000);
                }
            }
        }
        finally { _foley = null; _state = "over"; lock (All) All.Remove(this); }
    }

    private ArcadeMixer Ready(int channels, ArcadeBank bank)
    {
        if (_mix is { } old && old.Channels == channels) return old;
        // Whatever was going on begins anew with the next picture.
        _foley = null;
        var m = new ArcadeMixer(channels, Environment.TickCount) { Loud = 0, Sounds = _sounds, Tunes = _tunes };
        _mix = m;
        _foley = new(m, bank, Environment.TickCount);
        Hears(_sounds, _tunes);
        return m;
    }

    /// <summary>Whether to go on. Also ends when it was silent for a while, so that the output can rest.</summary>
    private bool Goes(ArcadeMixer mix, ref long quiet)
    {
        if (_cut || May() is null) return false;
        if (!mix.Silent) quiet = Environment.TickCount64;
        else if (_leaves || !_wanted && Environment.TickCount64 - quiet > RestMs) return false;
        return true;
    }

    private unsafe void Play(ArcadeBank bank)
    {
        var all = (IDeviceEnumerator)new DeviceEnumerator();
        IDevice? device = null;
        var film = Output();
        if (film is not null && all.GetDevice(film, out device) < 0) (film, device) = (null, null);
        if (device is null) Marshal.ThrowExceptionForHR(all.GetDefaultAudioEndpoint(0, 0, out device));
        device!.GetId(out var id);
        Marshal.ThrowExceptionForHR(device.Activate(typeof(IAudioClient).GUID, 23, 0, out var it));
        var client = (IAudioClient)it;
        using var due = new AutoResetEvent(false);
        try
        {
            Marshal.ThrowExceptionForHR(client.GetMixFormat(out var usual));
            int channels = Marshal.ReadInt16(usual, 2);
            if (channels is not (6 or 8)) channels = 2;
            Marshal.FreeCoTaskMem(usual);
            var format = new Format
            {
                Tag = unchecked((short)0xFFFE), Channels = (short)channels, Rate = ArcadeMixer.Rate, Bytes = ArcadeMixer.Rate * 4 * channels, Block = (short)(4 * channels), Bits = 32, More = 22, Valid = 32,
                Mask = channels switch { 8 => 0x63F, 6 => 0x3F, _ => 3 }, Kind = new("00000003-0000-0010-8000-00aa00389b71"), // Numbers with a point.
            };
            // Shared with others, told when there is room, and changed by Windows to what the output takes.
            Marshal.ThrowExceptionForHR(client.Initialize(0, 0x00040000 | unchecked((int)0x80000000) | 0x08000000, 400_000, 0, format, 0));
            Marshal.ThrowExceptionForHR(client.GetBufferSize(out var room));
            Marshal.ThrowExceptionForHR(client.SetEventHandle(due.SafeWaitHandle.DangerousGetHandle()));
            Marshal.ThrowExceptionForHR(client.GetService(typeof(IRenderClient).GUID, out var service));
            var render = (IRenderClient)service;
            var mix = Ready(channels, bank);
            var piece = new float[ArcadeMixer.Piece * channels];
            var (quiet, looked, begun) = (Environment.TickCount64, Environment.TickCount64, false);
            _state = $"plays in {channels} channels";
            try
            {
                while (Goes(mix, ref quiet))
                {
                    Marshal.ThrowExceptionForHR(client.GetCurrentPadding(out var full));
                    for (; room - full >= ArcadeMixer.Piece; full += ArcadeMixer.Piece)
                    {
                        mix.Mix(piece);
                        Marshal.ThrowExceptionForHR(render.GetBuffer(ArcadeMixer.Piece, out var to));
                        Marshal.Copy(piece, 0, to, piece.Length);
                        Marshal.ThrowExceptionForHR(render.ReleaseBuffer(ArcadeMixer.Piece, 0));
                        _pieces++;
                    }
                    if (!begun) { begun = true; Marshal.ThrowExceptionForHR(client.Start()); }
                    due.WaitOne(200);
                    // Somebody may have chosen another output in Windows.
                    if (Environment.TickCount64 - looked < 1500) continue;
                    looked = Environment.TickCount64;
                    if (Output() != film) return;
                    if (film is null && all.GetDefaultAudioEndpoint(0, 0, out var now) >= 0 && now is not null) { now.GetId(out var other); if (other != id) return; }
                }
            }
            finally { if (begun) client.Stop(); }
        }
        finally { Marshal.ReleaseComObject(client); }
    }

    /// <summary>For checks: everything goes on as usual, but no output is touched. VIBECAST_ARCADE_WAV keeps what would have been heard.</summary>
    private void Pretend(ArcadeBank bank)
    {
        var mix = Ready(2, bank);
        var piece = new float[ArcadeMixer.Piece * 2];
        var kept = Environment.GetEnvironmentVariable("VIBECAST_ARCADE_WAV") is { Length: > 0 } ? new List<short>() : null;
        var (quiet, began, done) = (Environment.TickCount64, Environment.TickCount64, 0L);
        _state = "pretends";
        while (Goes(mix, ref quiet))
        {
            for (; done < (Environment.TickCount64 - began) / 10; done++)
            {
                mix.Mix(piece);
                _pieces++;
                if (kept is not null) foreach (var v in piece) kept.Add((short)(v * short.MaxValue));
            }
            Thread.Sleep(5);
        }
        if (kept is null) return;
        using var w = new BinaryWriter(File.Create(Path.Combine(Settings.Folder, $"arcade-{began}.wav")));
        w.Write("RIFF"u8); w.Write(36 + kept.Count * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(192000); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(kept.Count * 2);
        foreach (var v in kept) w.Write(v);
    }

    internal string Describe() => $"arcade sound: {_state}, {_pieces} pieces, {_mix?.Shots ?? 0} at once;";

    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Format { public short Tag, Channels; public int Rate, Bytes; public short Block, Bits, More, Valid; public int Mask; public Guid Kind; }
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice? device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice? device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(in Guid what, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object it);
        void OpenPropertyStore(int access, out nint store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int mode, int flags, long buffer, long period, in Format format, nint session);
        [PreserveSig] int GetBufferSize(out int frames);
        void GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out int frames);
        void IsFormatSupported();
        [PreserveSig] int GetMixFormat(out nint format);
        void GetDevicePeriod(out long usual, out long least);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(nint handle);
        [PreserveSig] int GetService(in Guid what, [MarshalAs(UnmanagedType.IUnknown)] out object it);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IRenderClient
    {
        [PreserveSig] int GetBuffer(int frames, out nint data);
        [PreserveSig] int ReleaseBuffer(int frames, int flags);
    }
}
