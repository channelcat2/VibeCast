using System.Runtime.InteropServices;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What there is to show of a volume. The level goes from 0 to 1. With a message there is no volume to show.</summary>
public sealed record VolumeLook(double Level, bool Muted, string Value, bool AtEnd = false, string? Message = null);

/// <summary>
/// The volume of VibeCast alone, for when the sound does not go to a receiver. Other programs and the volume of Windows stay as they are. It is
/// the volume that Windows' own mixer has for a program, and it is set for everything that sounds here: VibeCast itself, with films, games and
/// menus, and the browser processes of its streaming apps. Until somebody turns it for the first time, nothing is touched.
/// </summary>
public sealed class OwnVolume
{
    private readonly Dispatcher _ui;
    private readonly Settings _settings;
    private readonly Func<string?> _filmOutput;
    private readonly Lock _gate = new();
    private Task _work = Task.CompletedTask;
    private bool _muted, _waiting, _ended;

    // What the worker goes by. Always replaced as a whole.
    private sealed record Wanted(int? Percent, bool Muted, bool Receiver, bool Always);
    private sealed record Outputs(string? Usual, IReadOnlyDictionary<string, OutputForm> Forms);
    private volatile Wanted _wanted;
    private volatile Outputs _outputs = new(null, new Dictionary<string, OutputForm>());

    /// <summary>How it was before a press, and how it is now.</summary>
    public event Action<VolumeLook, VolumeLook>? Turned;
    /// <summary>The sound goes somewhere else now.</summary>
    public event Action? Moved;

    /// <param name="filmOutput">The output of a film that plays now, or null for the usual one of Windows.</param>
    public OwnVolume(Dispatcher ui, Settings settings, Func<string?> filmOutput)
    {
        (_ui, _settings, _filmOutput) = (ui, settings, filmOutput);
        _wanted = Want();
#if DEBUG
        if (Pretended)
        {
            // A check never touches the sound of the PC it runs on. VIBECAST_OUTPUT=3 pretends headphones, by the number of the OutputForm.
            if (int.TryParse(Environment.GetEnvironmentVariable("VIBECAST_OUTPUT"), out var form)) _outputs = new("it", new Dictionary<string, OutputForm> { ["it"] = (OutputForm)form });
            return;
        }
#endif
        Do(Listen);
    }

#if DEBUG
    private static bool Pretended => Dev.Size is not null && Environment.GetEnvironmentVariable("VIBECAST_VOLUME") is not ("real" or "web");
    /// <summary>Websites may be heard in a check as well: only with a page that makes a sound nobody hears.</summary>
    internal static bool WithWeb => Environment.GetEnvironmentVariable("VIBECAST_VOLUME") == "web";
#else
    private static bool Pretended => false;
    internal static bool WithWeb => false;
#endif

    private Wanted Want() => new(_settings.AppVolume, _muted, _settings.ReceiverVolume && _settings.Receivers.Count > 0, _settings.ReceiverAlways);

    /// <summary>The volume buttons are for the receiver: there is one, and the sound goes to it.</summary>
    public bool IsReceivers => LeadsToReceiver(Want(), _outputs, _filmOutput());

    private static bool LeadsToReceiver(Wanted w, Outputs all, string? output) =>
        w.Receiver && (w.Always || (output ?? all.Usual) is not { } id || !all.Forms.TryGetValue(id, out var form)
            || VolumeSteps.LeadsToReceiver(form, all.Forms.Values.Any(VolumeSteps.IsDigital)));

    private int Percent => _settings.AppVolume ?? 100;
    private int _last = 100; // What Mute brings back when the slider was moved all the way down.
    public bool Muted => _muted || Percent == 0;
    public string Status => Muted ? "Muted" : $"{Percent}%";
    /// <summary>For a slider, from 0 for muted to 1.</summary>
    public double Level => Muted ? 0 : Percent / 100.0;

    public void SetLevel(double level) => Turn((int)Math.Round(Math.Clamp(level, 0, 1) * 100), false, 0);
    public void Slide(int by) => Turn(VolumeSteps.Slide(Muted ? 0 : Percent, _muted ? Percent : _last, by), false, by);

    /// <summary>One press up (1), down (-1) or of Mute (0).</summary>
    public void Press(int way)
    {
        if (way == 0 && Percent == 0) { Turn(_last, false, 0); return; }
        var (to, silent) = VolumeSteps.After(Percent, _muted, way);
        Turn(to, silent, way);
    }

    private void Turn(int to, bool silent, int way)
    {
        var (percent, muted) = (Percent, _muted);
        if (way == 0 && (to, silent) == (percent, muted)) return; // The mouse has not moved far enough.
        if (percent > 0) _last = percent;
        (_settings.AppVolume, _muted) = (to, silent);
        Refresh();
        Turned?.Invoke(Look(percent, muted), Look(to, _muted, way > 0 && !muted && percent == 100));
    }

    private static VolumeLook Look(int percent, bool muted, bool atEnd = false) => new(percent / 100.0, muted || percent == 0, $"{percent}", atEnd);

    /// <summary>Something that it goes by may be different.</summary>
    public void Refresh()
    {
        var now = Want();
        if (now == _wanted) return;
        _wanted = now;
        if (!Pretended) Do(Say);
        Again();
    }

    private string _said = "";

    /// <summary>Writes down whose volume the buttons change and why, whenever that is different.</summary>
    private void Say()
    {
        var (w, all) = (_wanted, _outputs);
        var form = all.Usual is { } id && all.Forms.TryGetValue(id, out var f) ? f.ToString() : "nothing known";
        var why = !w.Receiver ? "no receiver is set, or its volume is not used"
            : w.Always ? "chosen in Settings"
            : $"a receiver is set and this is where the sound goes";
        var line = $"volume: the buttons are for {(LeadsToReceiver(w, all, null) ? "the receiver" : "VibeCast")}, because {why}. Usual output: {form}, all: {string.Join(", ", all.Forms.Values.Order())}";
        if (line == _said) return;
        _said = line;
        InputLog.Note(line);
    }

    // ---- Windows. Its sound service can take its time, so all of this happens away from the page, one after the other. ----

    private IDeviceEnumerator? _all;
    private readonly Dictionary<string, (IManager Manager, NewSessions Told)> _managers = [];
    private Devices? _devices;

    private void Do(Action what)
    {
        lock (_gate) _work = _work.ContinueWith(_ => Try(what), TaskScheduler.Default);
    }

    private static void Try(Action what)
    {
        try { what(); }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException or InvalidOperationException) { InputLog.Note($"volume: {e.Message}"); }
    }

    /// <summary>Sets everything. Many presses at once need that only once.</summary>
    private void Again()
    {
        if (Pretended) return;
        lock (_gate) { if (_waiting || _ended) return; _waiting = true; }
        Do(() => { lock (_gate) _waiting = false; Apply(); });
    }

    private void Listen()
    {
        _all = (IDeviceEnumerator)new DeviceEnumerator();
        _all.RegisterEndpointNotificationCallback(_devices = new Devices(() => Do(Look)));
        Look();
    }

    /// <summary>Which outputs there are now.</summary>
    private void Look()
    {
        if (_all is null || _ended) return;
        string? usual = null;
        if (_all.GetDefaultAudioEndpoint(0, 0, out var first) >= 0 && first is not null) first.GetId(out usual);
        var forms = new Dictionary<string, OutputForm>();
        _all.EnumAudioEndpoints(0, 1, out var active);
        active.GetCount(out var count);
        for (var i = 0; i < count; i++) Try(() =>
        {
            active.Item(i, out var device);
            device.GetId(out var id);
            forms[id] = Form(device);
            if (_managers.ContainsKey(id)) return;
            device.Activate(typeof(IManager).GUID, 23, 0, out var it);
            var manager = (IManager)it;
            var told = new NewSessions(s => OnNew(id, s));
            manager.RegisterSessionNotification(told);
            manager.GetSessionEnumerator(out _); // Without it Windows tells of no new ones.
            _managers[id] = (manager, told);
        });
        foreach (var gone in _managers.Keys.Except(forms.Keys).ToList())
        {
            Try(() => _managers[gone].Manager.UnregisterSessionNotification(_managers[gone].Told));
            _managers.Remove(gone);
        }
        var changed = usual != _outputs.Usual || !forms.OrderBy(f => f.Key).SequenceEqual(_outputs.Forms.OrderBy(f => f.Key));
        _outputs = new(usual, forms);
        if (!changed) return;
        Say();
        Apply();
        _ui.BeginInvoke(() => Moved?.Invoke());
    }

    private static OutputForm Form(IDevice device)
    {
        device.OpenPropertyStore(0, out var store);
        store.GetValue(new Key(new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0), out var value);
        return value.Type == 19 && value.Number <= (int)OutputForm.Unknown ? (OutputForm)value.Number : OutputForm.Unknown;
    }

    /// <summary>Something begins to sound. It gets its volume before anybody hears it, and again a little later, for a player may set one of its own when it starts.</summary>
    private void OnNew(string output, object session)
    {
        if (_wanted.Percent is null || _ended) return;
        Try(() => Set(output, (IControl)session, Parents()));
        _ = Task.Run(async () => { foreach (var ms in (int[])[150, 850]) { await Task.Delay(ms); Again(); } });
    }

    private void Apply()
    {
        if (_wanted.Percent is null || _ended) return;
        var parents = Parents();
        Each((output, session) => Set(output, session, parents));
    }

    private void Each(Action<string, IControl> what)
    {
        foreach (var (output, (manager, _)) in _managers) Try(() =>
        {
            manager.GetSessionEnumerator(out var sessions);
            sessions.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                sessions.GetSession(i, out var session);
                Try(() => what(output, (IControl)session));
            }
        });
    }

    private void Set(string output, IControl session, Dictionary<int, (int Parent, string Name)> parents)
    {
        if (!IsOurs(session, parents, out _)) return;
        var w = _wanted;
        // What goes to the receiver goes there as it is.
        var (gain, muted) = LeadsToReceiver(w, _outputs, output) ? (1f, false) : (VolumeSteps.Gain(w.Percent ?? 100), w.Muted);
        Set((ISound)session, gain, muted);
    }

    private static void Set(ISound sound, float gain, bool muted)
    {
        sound.GetMasterVolume(out var now);
        if (Math.Abs(now - gain) > 0.0001f) sound.SetMasterVolume(gain, 0);
        sound.GetMute(out var silent);
        if (silent != muted) sound.SetMute(muted, 0);
    }

    /// <summary>VibeCast itself, or a process of the browser in it. Not a game or Steam, which VibeCast may have started too.</summary>
    private static bool IsOurs(IControl session, Dictionary<int, (int Parent, string Name)> parents, out bool browser)
    {
        browser = false;
        if (session.GetProcessId(out var id) < 0 || id == 0) return false;
        if (id == Environment.ProcessId) return true;
        for (var (at, steps) = (id, 0); steps < 6 && parents.TryGetValue(at, out var p) && p.Name.Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase); at = p.Parent, steps++)
            if (p.Parent == Environment.ProcessId) return browser = true;
        return false;
    }

    /// <summary>
    /// Before the browser is closed. Windows keeps the volume of a program for the next time, and other programs use the same browser, so theirs
    /// would start as quiet as VibeCast was. The pages have to be silent by then, or they would be loud for a moment.
    /// </summary>
    public async Task Stop()
    {
        if (Pretended) return;
        if (_wanted.Percent is not null) await Task.Delay(80); // Until the browser has heard that its pages are silent.
        Do(() =>
        {
            _ended = true;
            if (_devices is not null) _all?.UnregisterEndpointNotificationCallback(_devices);
            foreach (var (manager, told) in _managers.Values) Try(() => manager.UnregisterSessionNotification(told));
            if (_wanted.Percent is null) return;
            var parents = Parents();
            Each((_, session) =>
            {
                if (IsOurs(session, parents, out var browser) && browser) Set((ISound)session, 1, false);
            });
        });
        await Task.WhenAny(_work, Task.Delay(500));
    }

    /// <summary>How loud VibeCast itself and the browsers in it are at this moment, from 0 to 1 at their loudest, as Windows' mixer has it.</summary>
    /// <param name="told">On a thread of its own.</param>
    internal void Hear(int browsers, Action<double, double> told)
    {
        if (Pretended) return;
        Do(() =>
        {
            if (_ended) return;
            if (_kin.At != browsers || Environment.TickCount64 - _kin.When > 5000) _kin = (browsers, Environment.TickCount64, Parents());
            var (own, web) = (0f, 0f);
            Each((_, session) =>
            {
                if (session.GetProcessId(out var id) < 0 || id != Environment.ProcessId && id != browsers && !(_kin.All.TryGetValue(id, out var p) && p.Parent == browsers)) return;
                ((IMeter)session).GetPeakValue(out var peak);
                if (id == Environment.ProcessId) own = Math.Max(own, peak); else web = Math.Max(web, peak);
            });
            told(own, web);
        });
    }
    private (int At, long When, Dictionary<int, (int Parent, string Name)> All) _kin = (0, 0, []);

#if DEBUG
    /// <summary>Every sound of this PC, for checks: whose it is and how loud.</summary>
    internal async Task<string> Describe()
    {
        var said = $"own volume {Status}, receiver={IsReceivers}, usual={(_outputs.Usual is { } u && _outputs.Forms.TryGetValue(u, out var f) ? f : "none")}, outputs {string.Join(' ', _outputs.Forms.Values)}";
        if (Pretended) return said + ", pretended";
        Do(() =>
        {
            var parents = Parents();
            Each((_, s) =>
            {
                s.GetProcessId(out var id);
                s.GetState(out var state);
                ((ISound)s).GetMasterVolume(out var gain);
                ((ISound)s).GetMute(out var muted);
                said += $"\n  {(IsOurs(s, parents, out var b) ? b ? "browser" : "self" : "other")} {(parents.TryGetValue(id, out var p) ? p.Name : id)} state={state} gain={gain:0.0000} muted={muted}";
            });
        });
        await _work;
        return said;
    }
#endif

    private static Dictionary<int, (int Parent, string Name)> Parents()
    {
        var all = new Dictionary<int, (int, string)>();
        var list = CreateToolhelp32Snapshot(2, 0);
        if (list == -1) return all;
        try
        {
            var e = new Entry { Size = Marshal.SizeOf<Entry>() };
            for (var more = Process32First(list, ref e); more; more = Process32Next(list, ref e)) all[e.Id] = (e.Parent, e.Name);
        }
        finally { CloseHandle(list); }
        return all;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public int Size, Usage, Id; public nint Heap; public int Module, Threads, Parent, Priority, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }
    [DllImport("kernel32")] private static extern nint CreateToolhelp32Snapshot(uint what, int process);
    [DllImport("kernel32", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode)] private static extern bool Process32First(nint list, ref Entry e);
    [DllImport("kernel32", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode)] private static extern bool Process32Next(nint list, ref Entry e);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);

    // Windows calls these on threads of its own and must not be kept waiting.
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class Devices(Action changed) : IDevicesChanged
    {
        public void OnDeviceStateChanged(string id, int state) => changed();
        public void OnDeviceAdded(string id) { }
        public void OnDeviceRemoved(string id) => changed();
        public void OnDefaultDeviceChanged(int flow, int role, string? id) { if (flow == 0 && role == 0) changed(); }
        public void OnPropertyValueChanged(string id, Key key) { }
    }

    [ClassInterface(ClassInterfaceType.None)]
    private sealed class NewSessions(Action<object> begins) : ISessionsChanged
    {
        public void OnSessionCreated(object session) => begins(session);
    }

    [StructLayout(LayoutKind.Sequential)] private readonly struct Key(Guid set, int id) { public readonly Guid Set = set; public readonly int Id = id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] private struct Value { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public uint Number; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class DeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out IDeviceList devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice? device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
        void RegisterEndpointNotificationCallback(IDevicesChanged told); void UnregisterEndpointNotificationCallback(IDevicesChanged told);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceList { void GetCount(out int count); void Item(int at, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(in Guid what, int context, nint options, [MarshalAs(UnmanagedType.IUnknown)] out object it);
        void OpenPropertyStore(int access, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore { void GetCount(out int count); void GetAt(int at, out Key key); void GetValue(in Key key, out Value value); }
    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevicesChanged
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? id);
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, Key key);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IManager
    {
        void GetAudioSessionControl(); void GetSimpleAudioVolume();
        void GetSessionEnumerator(out ISessions sessions);
        void RegisterSessionNotification(ISessionsChanged told); void UnregisterSessionNotification(ISessionsChanged told);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessions { void GetCount(out int count); void GetSession(int at, [MarshalAs(UnmanagedType.IUnknown)] out object session); }
    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionsChanged { void OnSessionCreated([MarshalAs(UnmanagedType.IUnknown)] object session); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IControl
    {
        void GetState(out int state); void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath(); void GetGroupingParam(); void SetGroupingParam();
        void RegisterAudioSessionNotification(); void UnregisterAudioSessionNotification(); void GetSessionIdentifier(); void GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out int id);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMeter { void GetPeakValue(out float peak); }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISound
    {
        void SetMasterVolume(float level, nint context); void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, nint context); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
