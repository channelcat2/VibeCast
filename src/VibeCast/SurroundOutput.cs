using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The format that Windows sends to a sound output, as in the settings of the output under Advanced. There is no documented way to set it. This is
/// what those settings use themselves, and what other programs that switch it do. See <see cref="SurroundSwitch"/>.
/// </summary>
internal static class SurroundOutput
{
    /// <summary>Outputs that said they take surround and then refused it, and until when they are not asked again, for each time costs a wait. Another program may only have held one.</summary>
    private static readonly Dictionary<string, long> Refused = [];
    private const int RefusedMs = 5 * 60_000;

    /// <summary>The output that Windows uses. Null without one.</summary>
    public static string? Default() => Try("the default output", () =>
    {
        ((IDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 0, out var d);
        d.GetId(out var id);
        return id;
    });

    /// <summary>Whether an output can play more than stereo, and whether it does.</summary>
    public static (bool Supported, bool On) Read(string output) =>
#if DEBUG
        Dev.Surround is { } fake ? (true, fake.On) :
#endif
        Try("reading the output", () =>
        {
            var client = Client(output);
            // What is mixed counts: with Atmos in Windows that is surround too.
            client.GetMixFormat(out var mix);
            if (SoundFormat.Channels(Take(mix)) > 2) return (true, true);
            lock (Refused) if (Refused.GetValueOrDefault(output) > Environment.TickCount64) return (false, false);
            return (Find(client, Format(output)) is not null, false);
        });

    /// <summary>What Windows sends to its output now, for the log.</summary>
    public static string Tell() =>
#if DEBUG
        Dev.Surround is { } fake ? $"{(fake.On ? 8 : 2)} channels, pretended" :
#endif
        Default() is { } output && Try("reading the output", () => Format(output)) is { } now ? SoundFormat.Tell(now) : "nothing";

    /// <summary>The output that has to be put back. Null when there is none, or when somebody has chosen another format in Windows since: then theirs stays.</summary>
    public static string? Owed(Settings settings)
    {
        if (settings.SurroundToRestore is not { } output) return null;
#if DEBUG
        if (Dev.Surround is not null) return output;
#endif
        if (Try("reading the output", () => Format(output)) is not { } now || settings.SurroundSet is not { } set || SoundFormat.Same(now, Convert.FromBase64String(set))) return output;
        VlcEngine.Log($"sound output has {SoundFormat.Channels(now)} channels at {SoundFormat.Rate(now)} by now, which stays");
        settings.SurroundToRestore = null;
        settings.Save();
        return null;
    }

    /// <summary>Sets it to surround, or puts back what was there before. False when Windows refused.</summary>
    public static bool Write(string output, bool on, Settings settings)
    {
#if DEBUG
        if (Dev.Surround is { } fake) return fake.Set(on);
#endif
        return Try("setting the output", () =>
        {
            var now = Format(output);
            byte[]? to;
            if (on)
            {
                if (SoundFormat.Channels(now) > 2) return true;
                if ((to = Find(Client(output), now)) is null) { InputLog.Note($"Sound output stays at {SoundFormat.Tell(now)}, it takes no surround"); return false; }
                (settings.SurroundBefore, settings.SurroundSet) = (Convert.ToBase64String(now), Convert.ToBase64String(to)); // First, so that it can be put back whatever happens.
                settings.Save();
            }
            else
            {
                if (settings.SurroundBefore is not { Length: > 0 } before) return false;
                to = Convert.FromBase64String(before);
            }
            var done = Set(output, now, to);
            if (!done && on) lock (Refused) Refused[output] = Environment.TickCount64 + RefusedMs;
            return done;
        });
    }

    private static bool Set(string output, byte[] now, byte[] to)
    {
        var (format, mix) = (Give(to), Give(SoundFormat.Mix(to)));
        try
        {
            var result = ((IPolicyConfig)new PolicyConfig()).SetDeviceFormat(output, format, mix);
            InputLog.Note($"Sound output from {SoundFormat.Tell(now)} to {SoundFormat.Tell(to)}, Windows answers {result:x}");
            return result >= 0;
        }
        finally { Marshal.FreeCoTaskMem(format); Marshal.FreeCoTaskMem(mix); }
    }

    // ---- The format for music, see IPluginHost.UseMusicFormat ----

    /// <summary>Whether an output can play music as it was made, and whether it does. Never with Atmos in Windows, which has a format of its own.</summary>
    public static (bool Supported, bool On) ReadMusic(string output) =>
#if DEBUG
        Dev.Music is { } fake ? (true, fake.On) :
#endif
        Try("reading the output", () =>
        {
            var now = Format(output);
            if (SoundFormat.IsMusic(now)) return (true, true);
            return (!SpatialSound.Read(output).On && Find(Client(output), SoundFormat.Music(now)) is not null, false);
        });

    /// <summary>As <see cref="Owed"/>, for the format of music.</summary>
    public static string? OwedMusic(Settings settings)
    {
        if (settings.MusicToRestore is not { } output) return null;
#if DEBUG
        if (Dev.Music is not null) return output;
#endif
        if (Try("reading the output", () => Format(output)) is not { } now || settings.MusicSet is not { } set || SoundFormat.Same(now, Convert.FromBase64String(set))) return output;
        settings.MusicToRestore = null; // Somebody chose another one in Windows since. Theirs stays.
        settings.Save();
        return null;
    }

    /// <summary>Sets it to the format of music, or puts back what was there before. False when Windows refused.</summary>
    public static bool WriteMusic(string output, bool on, Settings settings)
    {
#if DEBUG
        if (Dev.Music is { } fake) return fake.Set(on);
#endif
        return Try("setting the output", () =>
        {
            var now = Format(output);
            if (!on) return settings.MusicBefore is { Length: > 0 } before && Set(output, now, Convert.FromBase64String(before));
            if (SoundFormat.IsMusic(now)) return true;
            if (Find(Client(output), SoundFormat.Music(now)) is not { } to) return false;
            (settings.MusicBefore, settings.MusicSet) = (Convert.ToBase64String(now), Convert.ToBase64String(to)); // First, so that it can be put back whatever happens.
            settings.Save();
            return Set(output, now, to);
        });
    }

    /// <summary>The best surround format that goes to the TV or receiver as it is.</summary>
    private static byte[]? Find(IAudioClient client, byte[] now) => Find(client, SoundFormat.Surround(now));
    private static byte[]? Find(IAudioClient client, IEnumerable<byte[]> formats) => formats.FirstOrDefault(f =>
    {
        var p = Give(f);
        try { return client.IsFormatSupported(1, p, 0) == 0; } // 1: without Windows' mixer, which would say yes to nearly anything.
        finally { Marshal.FreeCoTaskMem(p); }
    });

    private static byte[] Format(string output)
    {
        Marshal.ThrowExceptionForHR(((IPolicyConfig)new PolicyConfig()).GetDeviceFormat(output, 0, out var p));
        return Take(p);
    }

    private static IAudioClient Client(string output)
    {
        ((IDeviceEnumerator)new DeviceEnumerator()).GetDevice(output, out var device);
        device.Activate(typeof(IAudioClient).GUID, 1, 0, out var client);
        return (IAudioClient)client;
    }

    private static byte[] Take(nint p)
    {
        try
        {
            var bytes = new byte[18 + (ushort)Marshal.ReadInt16(p, 16)];
            Marshal.Copy(p, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    private static nint Give(byte[] format)
    {
        var p = Marshal.AllocCoTaskMem(format.Length);
        Marshal.Copy(format, 0, p, format.Length);
        return p;
    }

    /// <summary>An output can disappear at any moment, for example with the TV that was switched off.</summary>
    private static T? Try<T>(string what, Func<T> ask)
    {
        try { return ask(); }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or FormatException or UnauthorizedAccessException or NotImplementedException)
        {
            VlcEngine.Log($"{what} failed: {e.Message}");
            return default;
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator;
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] private class PolicyConfig;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out nint devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(in Guid what, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object it);
        void OpenPropertyStore(int access, out nint store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize(); void GetBufferSize(); void GetStreamLatency(); void GetCurrentPadding();
        [PreserveSig] int IsFormatSupported(int mode, nint format, nint closest);
        void GetMixFormat(out nint format);
    }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void GetMixFormat();
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int original, out nint format);
        void ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, nint format, nint mix);
    }
}
