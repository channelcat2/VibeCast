using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Sound modes for films. A small part of its own inside VLC (vlc/vibecast.c) hands the sound over on its way to the output, so VLC goes on
/// keeping time and choosing the output. Without a mode that part is not in the way at all: VLC then does exactly what it always did, and Dolby and DTS
/// still leave untouched.
/// </summary>
internal static unsafe class FilmSound
{
    // VLC's speakers, in the order that they have in its sound.
    private static readonly (int Mask, Speaker Speaker)[] Order =
        [(0x2, Speaker.FrontLeft), (0x4, Speaker.FrontRight), (0x100, Speaker.SideLeft), (0x200, Speaker.SideRight), (0x20, Speaker.BackLeft), (0x40, Speaker.BackRight), (0x10, Speaker.BackCentre), (0x1, Speaker.Centre), (0x1000, Speaker.Bass)];

    private sealed class Run(SoundWork work, int ins, int outs)
    {
        public readonly SoundWork Work = work;
        public readonly int Ins = ins, Outs = outs;
    }

    private static readonly Lock Gate = new();
    private static readonly List<Run> Running = [];
    private static SoundChoice s_choice = new();
    private static delegate* unmanaged[Cdecl]<nint, int, int, int, int> s_use;
    private static delegate* unmanaged[Cdecl]<int*, int> s_late;
    private static bool s_tried;

    /// <summary>
    /// How much later than the picture the sound of a film leaves this PC, in milliseconds by VLC's clock. Below 0 it is early. Null while nobody knows:
    /// VLC only tells this part of it with a sound mode, or when Dolby and DTS go out undecoded. What a TV or receiver adds isn't in it.
    /// </summary>
    public static double? LateMs { get { int us; return s_late is not null && s_late(&us) != 0 ? us / 1000.0 : null; } }

    /// <summary>How many speakers the sound comes for and goes to, while a mode works on it. Null while none does.</summary>
    public static (int From, int To)? Now { get { lock (Gate) return Running.Count > 0 ? (Running[^1].Ins, Running[^1].Outs) : null; } }

    /// <summary>Puts this choice on what a player plays now or next. False when that is not possible here.</summary>
    /// <param name="player">VLC's own, from LibVLCSharp.</param>
    /// <param name="device">The output it goes to, or null for the one of Windows.</param>
    /// <param name="passthrough">What mmdevice-passthrough takes. Counts from the next time that a sound track starts.</param>
    /// <param name="stay">Leaves the part in VLC without a mode, where it passes the sound on as it is. Taking it out of a film that plays costs a second or two of silence.</param>
    public static bool Use(nint player, SoundChoice choice, string? device, int passthrough, bool stay = false)
    {
        lock (Gate)
        {
            s_choice = choice;
            foreach (var r in Running) r.Work.Choice = choice;
        }
        if (!Load()) return false;
        var on = choice.Active || stay;
        var all = on ? AllSpeakers(device) : 0;
        var outputs = s_use(player, on ? 1 : 0, all, passthrough);
        VlcEngine.Log($"sound mode {choice.Name}, speakers {all:x}, {outputs} outputs");
        return true;
    }

    /// <summary>VLC has to be there already, because this part needs a library of it.</summary>
    [SuppressMessage("Design", "CA1031")]
    private static bool Load()
    {
        if (s_tried) return s_use is not null;
        s_tried = true;
        try
        {
            var dll = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64", "plugins", "audio_filter", "libvibecast_plugin.dll"));
            var connect = (delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<int, int, int, int*, nint>, delegate* unmanaged[Cdecl]<nint, float*, float*, int, void>, delegate* unmanaged[Cdecl]<nint, void>, delegate* unmanaged[Cdecl]<nint, void>, void>)
                NativeLibrary.GetExport(dll, "vibecast_connect");
            connect(&Open, &Work, &Flush, &Close);
            s_use = (delegate* unmanaged[Cdecl]<nint, int, int, int, int>)NativeLibrary.GetExport(dll, "vibecast_use");
            s_late = (delegate* unmanaged[Cdecl]<int*, int>)NativeLibrary.GetExport(dll, "vibecast_late");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { VlcEngine.Log($"no sound modes: {e.Message}"); }
        return s_use is not null;
    }

    /// <summary>The speakers that Windows is set up for at an output, in VLC's masks. 0 when that can't be read.</summary>
    private static int AllSpeakers(string? device)
    {
        try
        {
            var all = (IDeviceEnumerator)new DeviceEnumerator();
            IDevice output;
            if (device is not { Length: > 0 }) all.GetDefaultAudioEndpoint(0, 0, out output); // VLC takes the one for the console too.
            else all.GetDevice(device, out output);
            output.Activate(typeof(IAudioClient).GUID, 1, 0, out var o);
            ((IAudioClient)o).GetMixFormat(out var format);
            try
            {
                var (kind, channels, size) = ((ushort)Marshal.ReadInt16(format), Marshal.ReadInt16(format, 2), Marshal.ReadInt16(format, 16));
                var wave = kind == 0xFFFE && size >= 22 ? Marshal.ReadInt32(format, 20) : channels == 2 ? 3 : 0;
                return Windows.Where(w => (wave & w.Wave) != 0).Sum(w => w.Vlc) is var mask && System.Numerics.BitOperations.PopCount((uint)mask) == channels ? mask : 0;
            }
            finally { Marshal.FreeCoTaskMem(format); }
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { return 0; } // Gone, or none at all.
    }

    // The same speakers in the masks of Windows.
    private static readonly (int Wave, int Vlc)[] Windows = [(0x1, 0x2), (0x2, 0x4), (0x4, 0x1), (0x8, 0x1000), (0x10, 0x20), (0x20, 0x40), (0x100, 0x10), (0x200, 0x100), (0x400, 0x200)];

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out nint devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice { void Activate(in Guid what, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object it); }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(); void GetBufferSize(); void GetStreamLatency(); void GetCurrentPadding(); void IsFormatSupported();
        void GetMixFormat(out nint format);
    }

    private static Speaker[] Speakers(int mask) => [.. Order.Where(o => (mask & o.Mask) != 0).Select(o => o.Speaker)];

    // VLC calls these on its own threads. Nothing may be thrown out of them.

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint Open(int rate, int from, int to, int* delay)
    {
        try
        {
            var (ins, outs) = (Speakers(from), Speakers(to));
            // Without both front speakers there is nothing to spread. VLC then goes on without a mode.
            if (rate < 8000 || ins.Length == 0 || !outs.Contains(Speaker.FrontLeft) || !outs.Contains(Speaker.FrontRight) || ins.Length > 1 && !ins.Contains(Speaker.FrontLeft)) return 0;
            lock (Gate)
            {
                var run = new Run(new(rate, ins, outs, s_choice), ins.Length, outs.Length);
                Running.Add(run);
                *delay = run.Work.Delayed;
                VlcEngine.Log($"sound mode {s_choice.Name}: {string.Join(' ', ins)} to {string.Join(' ', outs)} at {rate}");
                return GCHandle.ToIntPtr(GCHandle.Alloc(run));
            }
        }
        catch (Exception e) { VlcEngine.Log($"sound mode failed: {e}"); return 0; }
    }

    private static Run Of(nint handle) => (Run)GCHandle.FromIntPtr(handle).Target!;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Work(nint handle, float* from, float* to, int frames)
    {
        var run = Of(handle);
        var output = new Span<float>(to, frames * run.Outs);
        try { run.Work.Work(new(from, frames * run.Ins), output); }
        catch (Exception e) { output.Clear(); VlcEngine.Log($"sound mode failed: {e}"); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Flush(nint handle)
    {
        try { Of(handle).Work.Flush(); }
        catch (Exception e) { VlcEngine.Log($"sound mode failed: {e}"); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Close(nint handle)
    {
        lock (Gate) Running.Remove(Of(handle));
        GCHandle.FromIntPtr(handle).Free();
    }
}
