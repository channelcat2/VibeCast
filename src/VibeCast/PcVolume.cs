using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>What there is to show of a volume. The level goes from 0 to 1. With a message there is no volume to show.</summary>
public sealed record VolumeLook(double Level, bool Muted, string Value, bool AtEnd = false, string? Message = null);

/// <summary>
/// The volume of this PC, for when no receiver is turned. VibeCast turns it itself while it is in front: Windows would show a display of its own over
/// the picture for a press of a key. It is the same volume that Windows' keys turn, in the same steps.
/// </summary>
public sealed class PcVolume(Dispatcher ui)
{
    private const int Step = 2;
    private readonly Lock _gate = new();
    private Task _work = Task.CompletedTask;

    /// <summary>How it was before a press, and how it is now.</summary>
    public event Action<VolumeLook, VolumeLook>? Turned;

    /// <summary>One press up (1), down (-1) or of Mute (0).</summary>
    public void Press(int way)
    {
        // Windows' sound service can take its time, and the page must not wait for it. One press after the other.
        lock (_gate) _work = _work.ContinueWith(_ =>
        {
            var (before, now) = Do(way);
            ui.BeginInvoke(() => Turned?.Invoke(before, now));
        }, TaskScheduler.Default);
    }

    /// <summary>Where a press leads, in whole percent. Up and down also end the silence, as with a receiver.</summary>
    internal static (int Percent, bool Muted) After(int percent, bool muted, int way) => way switch
    {
        0 => (percent, !muted),
        > 0 => (Math.Min(100, (percent / Step + 1) * Step), false),
        _ => (Math.Max(0, (percent + Step - 1) / Step * Step - Step), false),
    };

    private static VolumeLook Look(int percent, bool muted, bool atEnd = false) => new(percent / 100.0, muted, $"{percent}", atEnd);

    private static (VolumeLook, VolumeLook) Do(int way)
    {
#if DEBUG
        // A check never touches the volume of the PC it runs on.
        if (Dev.Size is not null)
        {
            var (p, m) = s_pretended;
            s_pretended = After(p, m, way);
            return (Look(p, m), Look(s_pretended.Percent, s_pretended.Muted, way > 0 && !m && p == 100));
        }
#endif
        object? all = null, output = null, volume = null;
        try
        {
            all = new DeviceEnumerator();
            ((IDeviceEnumerator)all).GetDefaultAudioEndpoint(0, 0, out var device);
            output = device;
            device.Activate(typeof(IEndpointVolume).GUID, 1, 0, out volume);
            var v = (IEndpointVolume)volume;
            v.GetMasterVolumeLevelScalar(out var level);
            v.GetMute(out var muted);
            var percent = (int)Math.Round(level * 100);
            var (to, silent) = After(percent, muted, way);
            if (to != percent) v.SetMasterVolumeLevelScalar(to / 100f, 0);
            if (silent != muted) v.SetMute(silent, 0);
            return (Look(percent, muted), Look(to, silent, way > 0 && !muted && percent == 100));
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            VolumeLook none = new(0, false, "", Message: "No sound output");
            return (none, none);
        }
        finally { foreach (var o in new[] { volume, output, all }) if (o is not null) Marshal.ReleaseComObject(o); }
    }
#if DEBUG
    private static (int Percent, bool Muted) s_pretended = (40, false);
#endif

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out nint devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice { void Activate(in Guid what, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object it); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointVolume
    {
        void RegisterControlChangeNotify(nint to); void UnregisterControlChangeNotify(nint to); void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float db, nint context); void SetMasterVolumeLevelScalar(float level, nint context);
        void GetMasterVolumeLevel(out float db); void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float db, nint context); void SetChannelVolumeLevelScalar(uint channel, float level, nint context);
        void GetChannelVolumeLevel(uint channel, out float db); void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, nint context); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
