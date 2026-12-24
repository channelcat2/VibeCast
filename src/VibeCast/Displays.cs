using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

public sealed record DisplayInfo(string Device, string Name, int X, int Y, int Width, int Height, bool Primary);

/// <summary>Monitors, Windows HDR and refresh rate.</summary>
public static unsafe partial class Displays
{
    public static List<DisplayInfo> All()
    {
        var list = new List<DisplayInfo>();
        EnumDisplayMonitors(0, 0, (nint h, nint _, nint _, nint _) =>
        {
            if (Read(h) is { } d) list.Add(d);
            return true;
        }, 0);
        return list;
    }

    private static DisplayInfo? Read(nint monitor)
    {
        var mi = new MonitorInfoEx { Size = sizeof(MonitorInfoEx) };
        if (!GetMonitorInfoW(monitor, &mi)) return null;
        var device = new string(mi.Device);
        return new(device, FriendlyName(device) ?? device.TrimStart('\\', '.'), mi.L, mi.T, mi.R - mi.L, mi.B - mi.T, (mi.Flags & 1) != 0);
    }

    /// <summary>The display most of a window is on.</summary>
    public static DisplayInfo Of(nint hwnd) => Read(MonitorFromWindow(hwnd, 2)) ?? Choose(null);

    public static DisplayInfo Choose(string? device)
    {
        var all = All();
        return all.FirstOrDefault(d => d.Device == device) ?? all.FirstOrDefault(d => d.Primary) ?? all[0];
    }

    // ---- HDR ----

    private static Target? Find(string device)
    {
        uint np, nm;
        if (GetDisplayConfigBufferSizes(2, &np, &nm) != 0) return null;
        var paths = new PathInfo[np];
        var modes = new ModeInfo[nm];
        fixed (PathInfo* p = paths)
        fixed (ModeInfo* m = modes)
            if (QueryDisplayConfig(2, &np, p, &nm, m, 0) != 0) return null;
        for (var i = 0; i < np; i++)
        {
            var name = new SourceName { H = new(1, sizeof(SourceName), paths[i].SourceAdapter, paths[i].SourceId) };
            if (DisplayConfigGetDeviceInfo(&name) == 0 && new string(name.Name) == device)
                return new(paths[i].TargetAdapter, paths[i].TargetId);
        }
        return null;
    }

    private static string? FriendlyName(string device)
    {
        if (Find(device) is not { } t) return null;
        var n = new TargetName { H = new(2, sizeof(TargetName), t.Adapter, t.Id) };
        if (DisplayConfigGetDeviceInfo(&n) != 0) return null;
        var s = new string(n.Friendly);
        return s.Length > 0 ? s : null;
    }

    /// <summary>Whether the display can do HDR, and whether Windows has it on now.</summary>
    public static (bool Supported, bool On) GetHdr(string device) =>
#if DEBUG
        Dev.Hdr is { } fake ? (true, fake.On) :
#endif
        Find(device) is { } t ? ReadHdr(t) is var r ? (r.Supported, r.On) : default : default;

    private static (bool Supported, bool On, bool NewApi) ReadHdr(Target t)
    {
        // Windows 11 24H2 and later separate HDR from wide colour. The older query mixes the two.
        var v2 = new ColorInfo2 { H = new(15, sizeof(ColorInfo2), t.Adapter, t.Id) };
        if (DisplayConfigGetDeviceInfo(&v2) == 0) return ((v2.Bits & 0x10) != 0, (v2.Bits & 0x20) != 0, true);
        var v1 = new ColorInfo { H = new(9, sizeof(ColorInfo), t.Adapter, t.Id) };
        if (DisplayConfigGetDeviceInfo(&v1) == 0) return ((v1.Bits & 1) != 0, (v1.Bits & 2) != 0, false);
        return default;
    }

    /// <summary>How bright Windows shows ordinary white on a display that is in HDR, in nits.</summary>
    public static float White(string device)
    {
        if (Find(device) is not { } t) return 80;
        var white = new WhiteLevel { H = new(11, sizeof(WhiteLevel), t.Adapter, t.Id) };
        return DisplayConfigGetDeviceInfo(&white) == 0 && white.Level > 0 ? white.Level * 80 / 1000f : 80;
    }

    public static bool SetHdr(string device, bool on)
    {
#if DEBUG
        if (Dev.Hdr is { } fake) return fake.Set(on);
#endif
        if (Find(device) is not { } t) return false;
        var state = ReadHdr(t);
        if (!state.Supported) return false;
        var set = new SetState { H = new(state.NewApi ? 16 : 10, sizeof(SetState), t.Adapter, t.Id), Value = on ? 1u : 0u };
        return DisplayConfigSetDeviceInfo(&set) == 0;
    }

    // ---- Refresh rate ----

    public static int CurrentHz(string device)
    {
        var m = NewMode();
        return EnumDisplaySettingsW(device, -1, &m) ? (int)m.Frequency : 0;
    }

    /// <summary>
    /// Picks a rate that shows each film frame evenly. The change is temporary: Windows undoes it if the app exits.
    /// Returns true when the display was switched.
    /// </summary>
    public static bool MatchRefreshRate(string device, double fps)
    {
        var now = NewMode();
        if (!EnumDisplaySettingsW(device, -1, &now)) return false;
        var rates = new List<int>();
        var m = NewMode();
        for (var i = 0; EnumDisplaySettingsW(device, i, &m); i++)
            if (m.Width == now.Width && m.Height == now.Height && m.Bits == now.Bits) rates.Add((int)m.Frequency);
        if (RefreshRate.Pick(fps, (int)now.Frequency, rates) is not { } hz) return false;
        now.Frequency = (uint)hz;
        now.Fields = 0x400000;
        return ChangeDisplaySettingsExW(device, &now, 0, 4, 0) == 0;
    }

    public static void RestoreRefreshRate(string device) => ChangeDisplaySettingsExW(device, null, 0, 0, 0);

    public static void KeepAwake(bool on) => SetThreadExecutionState(on ? 0x80000003u : 0x80000000u);

    private static DevMode NewMode() => new() { Size = (ushort)sizeof(DevMode) };

    private readonly record struct Target(long Adapter, uint Id);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Header(int type, int size, long adapter, uint id) { public int Type = type, Size = size; public long Adapter = adapter; public uint Id = id; }
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct PathInfo
    {
        [FieldOffset(0)] public long SourceAdapter; [FieldOffset(8)] public uint SourceId;
        [FieldOffset(20)] public int TargetLow; [FieldOffset(24)] public int TargetHigh; [FieldOffset(28)] public uint TargetId;
        public readonly long TargetAdapter => (uint)TargetLow | ((long)TargetHigh << 32);
    }
    [StructLayout(LayoutKind.Explicit, Size = 64)] private struct ModeInfo { [FieldOffset(0)] public int Type; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct SourceName { public Header H; public fixed char Name[32]; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TargetName { public Header H; public uint Flags, Tech; public ushort Mfg, Product; public uint Connector; public fixed char Friendly[64]; public fixed char Path[128]; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct ColorInfo { public Header H; public uint Bits, Encoding, BitsPerChannel; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct ColorInfo2 { public Header H; public uint Bits, Encoding, BitsPerChannel, Mode; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct WhiteLevel { public Header H; public uint Level; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] private struct SetState { public Header H; public uint Value; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfoEx { public int Size, L, T, R, B, WL, WT, WR, WB; public uint Flags; public fixed char Device[32]; }
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DevMode
    {
        [FieldOffset(68)] public ushort Size; [FieldOffset(72)] public uint Fields;
        [FieldOffset(168)] public uint Bits; [FieldOffset(172)] public uint Width; [FieldOffset(176)] public uint Height;
        [FieldOffset(184)] public uint Frequency;
    }

    private delegate bool MonitorProc(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint data);
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32")] private static extern bool GetMonitorInfoW(nint monitor, MonitorInfoEx* info);
    [DllImport("user32")] private static extern int GetDisplayConfigBufferSizes(uint flags, uint* paths, uint* modes);
    [DllImport("user32")] private static extern int QueryDisplayConfig(uint flags, uint* np, PathInfo* p, uint* nm, ModeInfo* m, nint topology);
    [DllImport("user32")] private static extern int DisplayConfigGetDeviceInfo(void* packet);
    [DllImport("user32")] private static extern int DisplayConfigSetDeviceInfo(void* packet);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsW(string device, int mode, DevMode* m);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsExW(string device, DevMode* m, nint hwnd, uint flags, nint param);
    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
}
