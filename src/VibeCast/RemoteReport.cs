using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Microsoft.Win32.SafeHandles;
using VibeCast.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace VibeCast;

/// <summary>
/// Notes what a remote sends while its buttons are tried, to find out why some do not arrive. It holds button codes and versions,
/// and neither sound nor the address or serial number of anything.
/// </summary>
public sealed partial class Remotes
{
    private const int MostNotes = 400;
    private readonly List<string> _notes = [];
    private readonly Stopwatch _noting = new();
    private const int MostFirst = 80, FirstSeconds = 60;
    private readonly List<string> _first = []; // From the first minute, to see what keeps the buttons waiting after a start.
    private readonly Stopwatch _since = Stopwatch.StartNew();
    private const int MostLately = 80;
    private readonly Queue<string> _lately = []; // About the connection and the microphone only. Which buttons were pressed is nobody's business.
    private CancellationTokenSource? _examining;
    private int _sounds;

    /// <summary>There is something to copy.</summary>
    public bool HasReport => _notes.Count > 0;

    private void Note(string what)
    {
        if (_first.Count < MostFirst && _since.Elapsed.TotalSeconds < FirstSeconds) _first.Add($"{_since.Elapsed.TotalSeconds,7:0.00} {what}");
        else if (!what.StartsWith("helper: button") && !what.StartsWith("Windows: ") && !what.StartsWith("key service: "))
        {
            _lately.Enqueue($"{DateTime.Now:HH:mm:ss} {what}");
            if (_lately.Count > MostLately) _lately.Dequeue();
        }
        if (_examining is null || _notes.Count >= MostNotes) return;
        _notes.Add($"{_noting.Elapsed.TotalSeconds,7:0.00} {what}");
    }

    /// <summary>Starts or ends the notes.</summary>
    public void Examine(bool on)
    {
        if (!on)
        {
            if (_examining is null) return;
            if (_sounds > 0) Note($"sound: {_sounds} parts");
            Note("end");
            _examining.Cancel();
            _examining = null;
            return;
        }
        _examining?.Cancel();
        _examining = new CancellationTokenSource();
        _notes.Clear();
        _sounds = 0;
        _noting.Restart();
        foreach (var link in _links.Values) _ = Examine(link, _examining.Token);
    }

    public string Report() => $"""
        VibeCast {Updates.Version}, Windows {Environment.OSVersion.Version}
        {string.Join(Environment.NewLine, _notes)}
        The first minute after the start:
        {string.Join(Environment.NewLine, _first)}
        Lately, without the buttons, until {DateTime.Now:HH:mm:ss}:
        {string.Join(Environment.NewLine, _lately)}
        """;

    private async Task Examine(Link link, CancellationToken end)
    {
        Note($"{link.Remote.Name}, helper {Helper.Status}, {(link.Remote.Connected ? "connected" : "not connected")}, battery {link.Remote.Battery?.ToString() ?? "?"}, microphone {link.Remote.HasVoice?.ToString() ?? "?"}");
        var mine = link.Remote.Address.ToString("x12");
        var paths = Inputs().Where(p => p.Contains(mine)).ToList();
        if (paths.Count == 0) Note("Windows has no input device for it");
        foreach (var path in paths) _ = Task.Run(() => Poll(path, mine, end), CancellationToken.None);
        try
        {
            foreach (var (id, name) in new[] { (0x2A24, "model"), (0x2A26, "firmware"), (0x2A27, "hardware"), (0x2A28, "software") })
                if (await link.Read(GattServiceUuids.DeviceInformation, BluetoothUuidHelper.FromShortId((uint)id)) is { } bytes) Note($"{name} {Encoding.UTF8.GetString(bytes).TrimEnd('\0')}");
            Note("input service: " + await link.LookAt(GattServiceUuids.HumanInterfaceDevice));
            Note("key service: " + await link.LookAt(KeyService));
        }
        catch (Exception e) when (Expected(e) || e is ObjectDisposedException) { Note("reading failed: " + e.Message); }
    }

    /// <summary>Asks Windows again and again which buttons are down, instead of waiting to be told. Only notes what it says.</summary>
    private void Poll(string path, string address, CancellationToken end)
    {
        void Say(string what) => Do(() => Note(what));
        var name = "input " + (path.IndexOf("&col", StringComparison.Ordinal) is > 0 and var c ? path.Substring(c + 1, 5) : "device");
        using var device = CreateFileW(path, 0, 3, 0, 3, 0, 0);
        if (device.IsInvalid) { Say($"{name}: cannot be opened, error {Marshal.GetLastWin32Error()}"); return; }
        if (!HidD_GetPreparsedData(device, out var layout)) { Say($"{name}: no layout, error {Marshal.GetLastWin32Error()}"); return; }
        var caps = new short[32];
        HidP_GetCaps(layout, caps);
        HidD_FreePreparsedData(layout);
        var (usage, page, length) = (caps[0], caps[1], caps[2]);
        Say($"{name}: page {page:X2} usage {usage:X2}, {length} bytes");
        if (page != 0x0C || length <= 0) return;
        // Asking keeps the remote busy, so first see what comes by itself.
        // With the helper there is nothing to find out, and asking could cost presses.
        if (end.WaitHandle.WaitOne(address == "" ? 0 : 10000) || Helper.Ready) return;
        Say($"{name}: asking from now on");
        var last = "";
        for (byte id = 1; id <= 2; id++)
        {
            var report = new byte[length];
            report[0] = id;
            if (!HidD_GetInputReport(device, report, length)) { Say($"{name}: asking for report {id} failed, error {Marshal.GetLastWin32Error()}"); continue; }
            while (!end.IsCancellationRequested)
            {
                var now = Convert.ToHexString(report);
                if (now != last) Say($"{name}: asked, says {last = now}");
                if (end.WaitHandle.WaitOne(60)) return;
                Array.Clear(report);
                report[0] = id;
                if (!HidD_GetInputReport(device, report, length)) { Say($"{name}: stopped answering, error {Marshal.GetLastWin32Error()}"); return; }
            }
            return;
        }
    }

    /// <summary>The paths of everything Windows takes input from.</summary>
    private static List<string> Inputs() => [.. Listed().Select(d => d.Path)];

    private static (int Page, int Usage) CapsOf(byte[] layout)
    {
        var caps = new short[32];
        HidP_GetCaps(layout, caps);
        return ((ushort)caps[1], (ushort)caps[0]);
    }

    private static List<(nint Device, string Path)> Listed()
    {
        uint count = 0, size = (uint)Marshal.SizeOf<RawListed>();
        GetRawInputDeviceList(null, ref count, size);
        var all = new RawListed[count];
        if (count == 0 || GetRawInputDeviceList(all, ref count, size) == uint.MaxValue) return [];
        var paths = new List<(nint, string)>();
        foreach (var d in all)
        {
            uint length = 0;
            GetRawInputDeviceInfoW(d.Device, 0x20000007, (char[]?)null, ref length);
            var name = new char[length + 1];
            GetRawInputDeviceInfoW(d.Device, 0x20000007, name, ref length);
            paths.Add((d.Device, new string(name).TrimEnd('\0').ToLowerInvariant()));
        }
        return paths;
    }

    private sealed partial class Link
    {
        public async Task<byte[]?> Read(Guid service, Guid part)
        {
            var found = await _device.GetGattServicesForUuidAsync(service, BluetoothCacheMode.Cached);
            byte[]? bytes = null;
            foreach (var s in found.Services)
            {
                using var _ = s;
                if (bytes is null && (await s.GetCharacteristicsForUuidAsync(part, BluetoothCacheMode.Cached)).Characteristics.FirstOrDefault() is { } c
                    && await c.ReadValueAsync(BluetoothCacheMode.Uncached) is { Status: GattCommunicationStatus.Success } r) bytes = r.Value.ToArray();
            }
            return bytes;
        }

        public async Task<string> LookAt(Guid service)
        {
            if (_services.Any(s => s.Uuid == service)) return "open";
            var found = await _device.GetGattServicesForUuidAsync(service, BluetoothCacheMode.Cached);
            var said = found.Services.Count == 0 ? $"none ({found.Status})" : "";
            foreach (var s in found.Services)
            {
                using var _ = s;
                var parts = await s.GetCharacteristicsAsync(BluetoothCacheMode.Cached);
                said += $"{parts.Status}, {parts.Characteristics.Count} parts ";
            }
            return said.Trim();
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct RawListed { public nint Device; public uint Type; }
    [DllImport("user32")] private static extern uint GetRawInputDeviceList([Out] RawListed[]? list, ref uint count, uint size);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("hid", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out nint layout);
    [DllImport("hid")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_FreePreparsedData(nint layout);
    [DllImport("hid")] private static extern uint HidP_GetCaps(nint layout, [Out] short[] caps);
    [DllImport("hid")] private static extern uint HidP_GetCaps(byte[] layout, [Out] short[] caps);
    [DllImport("hid", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_GetInputReport(SafeFileHandle device, byte[] report, int length);
}
