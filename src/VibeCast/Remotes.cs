using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using VibeCast.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace VibeCast;

/// <summary>A Bluetooth remote that is paired with this PC.</summary>
public sealed class Remote(string id, string name, ulong address)
{
    public string Id => id;
    public string Name => name;
    public ulong Address => address;
    public bool Connected { get; internal set; }
    public int? Battery { get; internal set; }
    /// <summary>It has a microphone VibeCast can listen to. Null until that is known.</summary>
    public bool? HasVoice { get; internal set; }
    /// <summary>A button press has arrived since VibeCast started.</summary>
    public bool Pressed { get; internal set; }

    public string Status => !Connected ? "Asleep. Press a button" : Battery is { } b ? $"Connected, battery {b}%" : "Connected";
}

/// <summary>A remote nearby that is waiting to be paired.</summary>
public sealed record NearbyRemote(ulong Address, BluetoothAddressType Kind, string Name, int Signal, bool Known, RemotePairingAction Action = RemotePairingAction.Pair);

/// <summary>
/// Google's Bluetooth remotes, such as the one that comes with a Chromecast. Finds and pairs them, and passes on their buttons and microphone.
/// Windows pairs such a remote as an input device but knows few of its buttons, and some versions of the remote send reports that Windows drops.
/// So buttons are read in three ways: as raw input, from the helper that sees what Windows drops, and from a service of Google's own, where a remote that controls a TV sends its volume, mute, power and input.
/// Everything happens on the thread that made this.
/// </summary>
public sealed partial class Remotes
{
    private static readonly Guid VoiceService = new("ab5e0001-5a21-4f05-bc7d-af01f617b664"), VoiceCommand = new("ab5e0002-5a21-4f05-bc7d-af01f617b664"),
        VoiceSound = new("ab5e0003-5a21-4f05-bc7d-af01f617b664"), VoiceControl = new("ab5e0004-5a21-4f05-bc7d-af01f617b664"), KeyService = new("d343bfc0-5a21-4f05-bc7d-af01f617b664");
    private const int RemoteKind = 6; // "Remote control", in the appearance a Bluetooth device gives itself.

    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly Dictionary<string, Link> _links = [];
    private readonly Dictionary<ulong, NearbyRemote> _nearby = [];
    private readonly HashSet<string> _others = []; // Paired devices that are not remotes.
    private readonly HashSet<string> _forgetting = []; // Do not open a connection as its pairing is being removed.
    private readonly List<Remote> _all = [];
    private DeviceWatcher? _watcher, _adapters;
    private int _arrivals;
    private BluetoothLEAdvertisementWatcher? _scanner;
    private readonly Dictionary<string, Link> _traced = []; // By the numbers the helper gives to connections.
    private nint _window;
    private readonly Dictionary<string, Link> _tracedBefore = []; // By the helper's numbers for remotes, which last longer than a connection.
    private Link? _greeted;
    private readonly Dictionary<string, string[]> _followed = []; // What the helper said about remotes that are not in the list yet, by label.
    private bool _closed;

    public IReadOnlyList<Remote> All => _all;
    /// <summary>Those that are surely Google's first, then the strongest.</summary>
    public List<NearbyRemote> Nearby => [.. _nearby.Values.OrderByDescending(n => n.Known).ThenByDescending(n => n.Signal)];
    /// <summary>Reads the buttons that Windows throws away, if it was turned on.</summary>
    public RemoteHelper Helper { get; } = new();
    /// <summary>What shows whether Windows passes on the buttons of a remote.</summary>
    public RemoteSigns? Signs { get; set; }
    public event Action? SignsChanged;
    /// <summary>A remote here is surely one whose buttons Windows throws away, and the helper knows how to read it.</summary>
    public bool NeedsHelper => _links.Values.Any(l => l.HelperReads && Signs?.Needs(l.Label) == true)
#if DEBUG
        || _all.Any(r => Signs?.Needs(r.Id) == true)
#endif
        ;
    public bool Scanning => _scanner is not null;

    /// <summary>The list of remotes, or something about one, changed.</summary>
    public event Action? Changed;
    /// <summary>A button went down or up. The last part is true when Windows acts on this press by itself too.</summary>
    public event Action<RemoteButton, bool, bool>? Button;
    /// <summary>The same for a button that is pressed while another one is held, on a remote that tells of both.</summary>
    public event Action<RemoteButton, bool>? Second;
    /// <summary>The button is down, as far as the remote said.</summary>
    public bool IsDown(RemoteButton b) => _links.Values.Any(l => l.Held == b || l.Also == b);
    /// <summary>A button of any other device went down or up, by its page and usage. See <see cref="OtherRemotes"/>.</summary>
    public event Action<int, int, bool>? Loose;
    public event Action? VoiceStarted;
    public event Action<short[]>? Heard;
    public event Action<VoiceEnd>? VoiceEnded;
    /// <summary>The microphone button was pressed and no sound came. The connection to the microphone is made anew.</summary>
    public event Action? VoiceSilent;
    /// <summary>The connection of a remote in use broke, and is not back after a moment. Not when it goes to sleep.</summary>
    public event Action? Broke;
    /// <summary>A remote is connected again.</summary>
    public event Action? Back;

    /// <summary>What Windows turns into media and browser keys. These reach the window in use by themselves.</summary>
    private static bool WindowsKnows(RemoteButton b) => b is RemoteButton.Back or RemoteButton.Home or RemoteButton.Mute or RemoteButton.VolumeUp or RemoteButton.VolumeDown
        or RemoteButton.PlayPause or RemoteButton.Play or RemoteButton.Pause or RemoteButton.Stop or RemoteButton.Next or RemoteButton.Previous or RemoteButton.Forward or RemoteButton.Rewind;

    [GeneratedRegex(@"chromecast|google|android ?tv|\bonn\b|\bg[12]0s?\b|remote|\brc\b|\brcu\b", RegexOptions.IgnoreCase)] private static partial Regex RemoteName();
    [GeneratedRegex(@"chromecast|google tv|^onn|android ?tv", RegexOptions.IgnoreCase)] private static partial Regex GoogleName();

    private void Do(Action what) => _ui.BeginInvoke(DispatcherPriority.Input, () => { if (!_closed) what(); });
    private static bool Expected(Exception e) => e is COMException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or NotSupportedException
        or OperationCanceledException or TimeoutException or System.IO.IOException;

    /// <summary>Windows sometimes never answers when a remote falls asleep at the wrong moment. Whoever waited on would keep the microphone dead until VibeCast restarts.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    /// <summary>Not on the thread of the picture, as Windows can hold up even the beginning of a call while a remote comes and goes.</summary>
    private static Task<T> Soon<T>(Func<Windows.Foundation.IAsyncOperation<T>> what) => Aside.Run(() => what().AsTask(), Patience);
    private Task _leaving = Task.CompletedTask; // The connections that are being closed. A new one waits for them.

    // ---- The remotes that are paired ----

    public void Start(nint window)
    {
        _window = window;
        Note($"looking for remotes, {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds:0.0} s after the start");
        Helper.Said += OnHelper;
        ListenToWindows(true);
        try
        {
            _watcher = DeviceInformation.CreateWatcher(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), [], DeviceInformationKind.AssociationEndpoint);
            _watcher.Added += (_, d) => Do(() => Add(d.Id));
            _watcher.Removed += (_, d) => Do(() => Remove(d.Id));
            _watcher.Updated += (_, _) => { }; // Windows only goes on reporting when somebody listens to all three.
            _watcher.Start();
            _adapters = DeviceInformation.CreateWatcher(BluetoothAdapter.GetDeviceSelector());
            var listed = false;
            _adapters.Added += (_, _) => { if (Volatile.Read(ref listed)) Do(AdapterArrived); };
            _adapters.EnumerationCompleted += (_, _) => Volatile.Write(ref listed, true);
            _adapters.Removed += (_, _) => { };
            _adapters.Updated += (_, _) => { };
            _adapters.Start();
        }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); } // No Bluetooth here.
    }

    /// <summary>The Bluetooth adapter was plugged in. Connections from before it was pulled out are dead and say nothing about it, so all are made anew.</summary>
    private async void AdapterArrived()
    {
        var arrival = ++_arrivals;
        Note("Bluetooth adapter plugged in");
        Helper.AdapterArrived();
        var ids = _links.Keys.ToList();
        foreach (var id in ids) Remove(id);
        foreach (var wait in new[] { 1000, 3000, 6000, 12000 }) // Windows needs a moment to know its devices again.
        {
            await Task.Delay(wait);
            if (_closed || arrival != _arrivals) return;
            try
            {
                // A removed adapter can also remove its endpoints from the watcher; there may be no old link left to retry.
                var paired = await Soon(() => DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), [], DeviceInformationKind.AssociationEndpoint));
                if (_closed || arrival != _arrivals) return;
                foreach (var d in paired) Add(d.Id);
            }
            catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
            foreach (var id in ids) Add(id); // Does nothing when it is there.
        }
    }

    private async void Add(string id)
    {
        if (_links.ContainsKey(id) || _others.Contains(id) || _forgetting.Contains(id) || _closed) return;
        BluetoothLEDevice? device = null;
        try
        {
            try { await _leaving.WaitAsync(Patience); } catch (TimeoutException) { Note("an old connection is still being closed"); }
            device = await Soon(() => BluetoothLEDevice.FromIdAsync(id));
            if (device is null) return;
            var mine = RemoteName().IsMatch(device.Name) || device.Appearance.Category == RemoteKind;
            if (!mine)
            {
                // Only what Windows remembers of it, so that nobody's watch or mouse is bothered.
                var services = await Soon(() => device.GetGattServicesForUuidAsync(VoiceService, BluetoothCacheMode.Cached));
                mine = services.Services.Count > 0;
                await Task.Run(() => { foreach (var s in services.Services) s.Dispose(); });
            }
            if (!mine) _others.Add(id);
            if (!mine || _closed || _forgetting.Contains(id) || _links.ContainsKey(id) || !device.DeviceInformation.Pairing.IsPaired) { device.Dispose(); return; }
            var remote = new Remote(id, device.Name is { Length: > 0 } n ? n : "Remote", device.BluetoothAddress);
            _all.Add(remote);
            if (_links.Count == 0) Helper.Connect();
            LetGo();
            var link = _links[id] = new Link(this, remote, device);
            Note($"there is a remote, {(remote.Connected ? "connected" : "not connected")}");
            if (_followed.Remove(link.Label, out var words)) Trace(link, words);
            Changed?.Invoke();
        }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); device?.Dispose(); }
    }

    private void Remove(string id, bool keepHelper = false)
    {
        _others.Remove(id);
        if (!_links.Remove(id, out var link)) return;
        _leaving = Task.WhenAll(_leaving, link.Close());
        _all.Remove(link.Remote);
        Untrace(link);
        foreach (var (number, l) in _tracedBefore.ToList()) if (l == link) _tracedBefore.Remove(number);
        if (_links.Count == 0 && !keepHelper) Helper.Disconnect();
        Changed?.Invoke();
    }

    public void Shutdown()
    {
        _closed = true;
        StopScan();
        Helper.Disconnect();
        try { if (_watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) _watcher.Stop(); }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
        try { if (_adapters?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) _adapters.Stop(); }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
        Task.WhenAll([_leaving, .. _links.Values.Select(l => l.Close())]).Wait(1000); // Windows closes what is left when VibeCast is gone.
        _links.Clear();
    }

    /// <summary>Closes the microphone. Without <paramref name="keep"/>, what was said is forgotten.</summary>
    public void StopListening(bool keep) { foreach (var l in _links.Values) if (keep) l.Voice.Stop(); else l.Voice.Cancel(); }

    // ---- Adding and removing one ----

    /// <summary>Looks for remotes that are waiting to be paired. Says what is wrong if it cannot.</summary>
    public async Task<string?> Scan()
    {
        StopScan();
        try
        {
            if (await BluetoothAdapter.GetDefaultAsync() is not { IsLowEnergySupported: true } adapter) return "This PC has no Bluetooth that works with remotes. A small USB Bluetooth adapter adds it.";
            if (await adapter.GetRadioAsync() is { State: not RadioState.On }) return "Bluetooth is turned off. Turn it on in Windows: Settings, Bluetooth & devices.";
            _nearby.Clear();
            var seen = new Dictionary<ulong, (string Name, bool Input, bool Remote)>();
            var scanner = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            scanner.Received += (_, e) =>
            {
                var ad = e.Advertisement;
                var input = ad.ServiceUuids.Contains(GattServiceUuids.HumanInterfaceDevice);
                var kind = ad.GetSectionsByType(BluetoothLEAdvertisementDataTypes.Appearance).Select(s => s.Data.ToArray()).Any(d => d.Length == 2 && (d[0] | d[1] << 8) >> 6 == RemoteKind);
                var (address, type, name, signal) = (e.BluetoothAddress, e.BluetoothAddressType, ad.LocalName, (int)e.RawSignalStrengthInDBm);
                Do(() =>
                {
                    if (_scanner != scanner) return;
                    // A name and the rest often come in separate messages.
                    var was = seen.GetValueOrDefault(address, (Name: "", Input: false, Remote: false));
                    var now = seen[address] = (name.Length > 0 ? name : was.Name, was.Input || input, was.Remote || kind);
                    // A paired remote's address is sufficient, even if this advertisement does not include its name or services.
                    var paired = _all.FirstOrDefault(r => r.Address == address);
                    var label = now.Name.Length > 0 ? now.Name : paired?.Name ?? "Remote";
                    var google = GoogleName().IsMatch(label);
                    if (paired is null && !now.Remote && !google && !(now.Input && RemoteName().IsMatch(now.Name))) return;
                    var action = RemotePairing.For(paired is not null, paired?.Connected == true);
                    if (action == RemotePairingAction.Ignore)
                    {
                        if (_nearby.Remove(address)) Changed?.Invoke();
                        return;
                    }
                    var known = google && (paired is not null || now.Remote || now.Input); // A Chromecast itself also has "Chromecast" in its name.
                    var fresh = !_nearby.TryGetValue(address, out var old) || old.Name != label || old.Known != known || old.Action != action
                        || RemotePairing.Automatic(old.Action, old.Known, old.Signal) != RemotePairing.Automatic(action, known, signal);
                    if (paired is null && !known && google && !now.Name.Contains("remote", StringComparison.OrdinalIgnoreCase)) return;
                    _nearby[address] = new(address, type, label, signal, known, action);
                    if (fresh) Changed?.Invoke();
                });
            };
            scanner.Stopped += (_, _) => Do(() => { if (_scanner == scanner) { _scanner = null; Changed?.Invoke(); } });
            _scanner = scanner;
            scanner.Start();
            return null;
        }
        catch (Exception e) when (Expected(e)) { _scanner = null; return "Bluetooth isn't responding. " + e.Message; }
    }

    public void StopScan()
    {
        var scanner = _scanner;
        _scanner = null;
        try { scanner?.Stop(); }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
    }

    /// <summary>Pairs a remote with this PC. Says what went wrong, or nothing.</summary>
    public async Task<string?> Pair(NearbyRemote found)
    {
        const string again = "Hold Back and Home again until its light blinks, then try again.";
        const string already = "Windows already has a pairing for this remote. If its buttons don't work, choose it under Your remotes and select Repair pairing.";
        StopScan();
        try
        {
            using var device = await Soon(() => BluetoothLEDevice.FromBluetoothAddressAsync(found.Address, found.Kind));
            if (device is null) return "The connection to the remote was lost. " + again;
            var pairing = device.DeviceInformation.Pairing;
            if (pairing.IsPaired)
            {
                // A Windows pairing is not proof of a working connection. Discover it under Your remotes so it can be repaired.
                var id = device.DeviceInformation.Id;
                Do(() => Add(id));
                Note("pairing: Windows already has this remote");
                return device.ConnectionStatus == BluetoothConnectionStatus.Connected ? null : already;
            }
            pairing.Custom.PairingRequested += (_, e) => { if (e.PairingKind == DevicePairingKinds.ConfirmOnly) e.Accept(); };
            var result = await pairing.Custom.PairAsync(DevicePairingKinds.ConfirmOnly, DevicePairingProtectionLevel.Encryption);
            Note($"pairing: {result.Status}");
            if (result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired)
            {
                var id = device.DeviceInformation.Id;
                Do(() => Add(id));
            }
            return result.Status switch
            {
                DevicePairingResultStatus.Paired => null,
                DevicePairingResultStatus.AlreadyPaired => device.ConnectionStatus == BluetoothConnectionStatus.Connected ? null : already,
                DevicePairingResultStatus.AccessDenied or DevicePairingResultStatus.RejectedByHandler => "Windows blocked the connection. Try pairing it in Windows: Settings, Bluetooth & devices, Add device.",
                _ => "The remote refused the connection. " + again,
            };
        }
        catch (Exception e) when (Expected(e)) { return $"Couldn't connect. {e.Message} {again}"; }
    }

    /// <summary>Removes the pairing from Windows.</summary>
    public async Task<bool> Forget(Remote remote)
    {
        if (!_forgetting.Add(remote.Id)) return false;
        var forgotten = false;
        try
        {
            // Release MaintainConnection and GATT services first, or they can reconnect to the stale bond while Windows removes it.
            Remove(remote.Id, keepHelper: true);
            await _leaving.WaitAsync(Patience);
            var device = await Soon(() => DeviceInformation.CreateFromIdAsync(remote.Id, [], DeviceInformationKind.AssociationEndpoint));
            var result = await Soon(() => device.Pairing.UnpairAsync());
            if (result.Status is not (DeviceUnpairingResultStatus.Unpaired or DeviceUnpairingResultStatus.AlreadyUnpaired)) return false;
            forgotten = true;
            // Keep the helper connected until it has been told to forget this address, even when it is the last remote.
            try { await Helper.Forget(remote.Address.ToString("x12")).WaitAsync(Patience); }
            catch (TimeoutException) { Note("helper did not answer when removing the pairing"); }
            Signs?.Forget(remote.Address.ToString("x12"));
            SignsChanged?.Invoke();
            Note("pairing: removed");
            return true;
        }
        catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); Note($"removing pairing failed: {e.GetType().Name}"); return false; }
        finally
        {
            _forgetting.Remove(remote.Id);
            if (_links.Count == 0 && _forgetting.Count == 0) Helper.Disconnect();
            if (!forgotten && !_closed) Add(remote.Id);
        }
    }

    // ---- Buttons ----

    /// <summary>An arrow or OK shows that Windows passes the buttons on. Others, such as the volume, may have a way of their own. Back and Home say nothing either way.</summary>
    private void Weigh(Link link, RemoteButton button, bool fromWindows)
    {
        if (fromWindows && button is RemoteButton.Up or RemoteButton.Down or RemoteButton.Left or RemoteButton.Right or RemoteButton.Ok)
        {
            if (Signs?.Delivered(link.Label) == true) { Note("Windows passes on the buttons of this remote"); SignsChanged?.Invoke(); }
        }
        else if (button is not (RemoteButton.Back or RemoteButton.Home)) Sign(link, RemoteSign.Button);
    }

    /// <summary>The remote is in use, as this shows. With the helper there is nothing to find out.</summary>
    private void Sign(Link link, RemoteSign sign)
    {
        if (!Helper.Installed && Signs?.Seen(link.Label, sign, Environment.TickCount64) == true) Signed(link);
    }

    private void Signed(Link link)
    {
        if (Signs!.Needs(link.Label)) Note("Windows passes on no arrows of this remote, so it needs the helper");
        SignsChanged?.Invoke();
    }

    /// <summary>The buttons were tested for a while, and somebody was asked to press every one.</summary>
    /// <param name="heard">Something arrived.</param>
    public void Tested(bool heard)
    {
        // With two remotes nobody knows which one it was.
        if (!Helper.Installed && _links.Values.Where(l => l.Remote.Connected).ToList() is [var link] && Signs?.Tested(link.Label, heard) == true) Signed(link);
    }

    private void Report(Link link, RemoteButton? button, bool fromWindows, RemoteButton? second = null, string? by = null)
    {
        if (button is { } pressed && (fromWindows || by is not null)) Weigh(link, pressed, fromWindows); // Not what the helper reads.
        if (button is not null && link.Presses.Came(by ??= fromWindows ? "Windows" : "the helper", Environment.TickCount64) is { } news) Note(news); // Never which button.
        if (fromWindows) link.WindowsDelivers = true;
        if (button is not null) link.Heard(button.Value);
        if (button is not null && !link.Remote.Pressed) { link.Remote.Pressed = true; Changed?.Invoke(); }
        var (held, also) = (link.Held, link.Also);
        (link.Held, link.Also) = (button, second);
        if (button != held)
        {
            if (held is { } old) Button?.Invoke(old, false, fromWindows && WindowsKnows(old));
            if (button is { } b) Button?.Invoke(b, true, fromWindows && WindowsKnows(b));
        }
        if (also is { } a && a != button && a != second) Second?.Invoke(a, false);
        if (second is { } s && s != also) Second?.Invoke(s, true);
    }

    /// <summary>What the helper sees of the remote's buttons, by way of Windows' Bluetooth driver.</summary>
    private void OnHelper(string line)
    {
        if (_closed) return;
        var words = line.Split(' ');
        Note("helper: " + string.Join(' ', words.Take(3))); // The rest is the remote's address.
        switch (words[0])
        {
            case "ready": foreach (var l in _links.Values) l.Greet(); break;
            case "gone": foreach (var l in _traced.Values) Report(l, null, false); _traced.Clear(); _tracedBefore.Clear(); _followed.Clear(); break;
            case "found" when words.Length >= 2:
                if (words.Length > 3) // It may be one that was greeted before VibeCast restarted.
                {
                    if (_links.Values.FirstOrDefault(l => l.Label == words[3]) is { } named) Trace(named, words); else _followed[words[3]] = words;
                    break;
                }
                var before = words.Length > 2 ? _tracedBefore.GetValueOrDefault(words[2]) : null;
                if ((before ?? _greeted) is not { } found) break;
                Trace(found, words);
                break;
            case "lost" when words.Length == 2 && _followed.FirstOrDefault(f => f.Value[1] == words[1]).Key is { } label: _followed.Remove(label); break;
            case "lost" when words.Length == 2 && _traced.Remove(words[1], out var lost): Report(lost, null, false); break;
            case "button" when words.Length == 3 && _traced.TryGetValue(words[1], out var link):
                byte[] bytes;
                try { bytes = Convert.FromHexString(words[2]); } catch (FormatException) { return; }
                if (RemoteButtons.TryRead(bytes, out var button)) Report(link, button, false, RemoteButtons.Second(bytes));
                else if (_unknown.Add(words[2])) Note($"an unknown button: {words[2]}");
                break;
        }
    }

    private readonly HashSet<string> _unknown = []; // Each is noted once.

    /// <summary>The helper follows this remote, as it said in these words.</summary>
    private void Trace(Link link, string[] words)
    {
        Untrace(link);
        _traced[words[1]] = link;
        link.Founds++;
        if (words.Length > 2) _tracedBefore[words[2]] = link;
    }

    private void Untrace(Link link) { foreach (var (number, l) in _traced.ToList()) if (l == link) _traced.Remove(number); }

    private bool ListenToWindows(bool on)
    {
        // The page of media and remote buttons, also while another window is in front, and the one of Media Center remotes.
        RawDevice Page(int page, int usage) => new() { Page = (ushort)page, Usage = (ushort)usage, Flags = on ? 0x100u : 1u, Window = on ? _window : 0 };
        if (RegisterRawInputDevices([Page(OtherButtons.ConsumerPage, 1), Page(OtherButtons.MediaCenterPage, OtherButtons.MediaCenterCollection)], 2, (uint)Marshal.SizeOf<RawDevice>())) return true;
        Debug.WriteLine($"Raw input: {Marshal.GetLastWin32Error()}");
        return false;
    }

    /// <summary>The window got WM_INPUT. From the remotes in the list, or from any other device.</summary>
    public unsafe void OnInput(nint input)
    {
        uint size = 0, head = (uint)sizeof(RawHeader);
        if (GetRawInputData(input, 0x10000003, null, ref size, head) != 0 || size < head + 8 || size > 4096) return;
        var data = new byte[size];
        fixed (byte* p = data)
        {
            if (GetRawInputData(input, 0x10000003, p, ref size, head) != data.Length) return;
            var header = *(RawHeader*)p;
            if (header.Type != 2) return;
            var link = Find(header.Device);
            var (each, count) = (*(int*)(p + head), *(int*)(p + head + 4));
            if (each <= 0 || count <= 0 || head + 8 + (long)each * count > data.Length) return;
            for (var i = 0; i < count; i++)
            {
                var report = p + head + 8 + i * each;
                if (link is null) { ReadLoose(header.Device, report, each); continue; }
                var known = Read(header.Device, report, each, out var button, out var second);
                Note($"Windows: {Convert.ToHexString(new ReadOnlySpan<byte>(report, Math.Min(each, 16)))} = {(known ? button?.ToString() ?? "let go" : "unknown")}");
                if (known) Report(link, button, true, second); else ReadLoose(header.Device, report, each);
            }
        }
    }

    private readonly Dictionary<nint, string> _paths = [];
    private Link? Find(nint device)
    {
        if (!_paths.TryGetValue(device, out var path))
        {
            uint length = 0;
            GetRawInputDeviceInfoW(device, 0x20000007, (char[]?)null, ref length);
            var name = new char[length + 1];
            GetRawInputDeviceInfoW(device, 0x20000007, name, ref length);
            _paths[device] = path = new string(name).TrimEnd('\0').ToLowerInvariant();
        }
        // The path of a Bluetooth device contains its address.
        return _links.Values.FirstOrDefault(l => path.Contains(l.Remote.Address.ToString("x12")));
    }

    private readonly Dictionary<nint, byte[]> _layouts = [];
    private byte[] Layout(nint device)
    {
        if (_layouts.TryGetValue(device, out var layout)) return layout;
        uint size = 0;
        GetRawInputDeviceInfoW(device, 0x20000005, (byte[]?)null, ref size);
        layout = new byte[size];
        if (size > 0) GetRawInputDeviceInfoW(device, 0x20000005, layout, ref size);
        return _layouts[device] = layout;
    }

    private readonly Dictionary<(nint Device, byte Report), (int Page, ushort[] Usages)> _loose = [];
    /// <summary>What is down on a device that is no remote of the list. Each kind of report only speaks of its own buttons.</summary>
    private unsafe void ReadLoose(nint device, byte* report, int length)
    {
        var layout = Layout(device);
        if (layout.Length == 0 || length < 1) return;
        var usages = stackalloc ushort[16];
        foreach (var page in (ReadOnlySpan<int>)[OtherButtons.ConsumerPage, OtherButtons.MediaCenterPage])
        {
            uint count = 16;
            if (HidP_GetUsages(0, (ushort)page, 0, usages, ref count, layout, report, (uint)length) != 0x110000) continue;
            var now = new ReadOnlySpan<ushort>(usages, (int)Math.Min(count, 16)).ToArray().Where(u => u != 0).Distinct().ToArray();
            var before = _loose.TryGetValue((device, report[0]), out var was) ? was.Usages : [];
            _loose[(device, report[0])] = (page, now);
            foreach (var u in before.Except(now)) Loose?.Invoke(page, u, false);
            foreach (var u in now.Except(before)) Loose?.Invoke(page, u, true);
            return;
        }
    }

    /// <summary>Whoever reads the next report may not know what was down, and then nobody would hear that it was let go.</summary>
    private void LetGo()
    {
        var down = _loose.ToList();
        _loose.Clear();
        foreach (var ((_, _), (page, usages)) in down) foreach (var u in usages) Loose?.Invoke(page, u, false);
    }

    private unsafe bool Read(nint device, byte* report, int length, out RemoteButton? button, out RemoteButton? second)
    {
        (button, second) = (null, null);
        var layout = Layout(device);
        if (layout.Length > 0)
        {
            var usages = stackalloc ushort[16];
            uint count = 16;
            if (HidP_GetUsages(0, 0x0C, 0, usages, ref count, layout, report, (uint)length) == 0x110000)
            {
                for (var i = 0; i < count; i++) if (RemoteButtons.FromUsage(usages[i]) is { } one) { if (button is null) button = one; else if (one != button) second ??= one; }
                return count == 0 || button is not null;
            }
        }
        if (length < 2) return false;
        var rest = new ReadOnlySpan<byte>(report + 1, length - 1); // After the number of the report.
        second = RemoteButtons.Second(rest);
        return RemoteButtons.TryRead(rest, out button);
    }

    /// <summary>Devices get new handles when they come back.</summary>
    public void DevicesChanged() { _paths.Clear(); _layouts.Clear(); LetGo(); }

    /// <summary>A FLIRC receiver is plugged in. Media Center's can't be told by their buttons, because wireless mice claim to have them too.</summary>
    public static bool HasFlirc() => Inputs().Any(p => p.Contains("vid_20a0&pid_0006"));

#if DEBUG
    internal void PretendLoose(int page, int usage, bool down) => Loose?.Invoke(page, usage, down);
    /// <summary>Scripted checks have no remote, so they pretend.</summary>
    internal void Pretend(string name, int battery, bool connected) { _all.Add(new Remote(name, name, 1) { Connected = connected, Battery = battery, HasVoice = true }); Changed?.Invoke(); }
    /// <summary>A remote whose buttons Windows throws away, or passes on after all.</summary>
    internal void PretendSigns(string name, bool needs)
    {
        if (_all.All(r => r.Id != name)) Pretend(name, 84, true);
        if (needs) Signs!.Tested(name, true); else Signs!.Delivered(name);
        SignsChanged?.Invoke();
    }
    internal string Check() => $"{_all.Count} remotes, {_others.Count} other devices, watcher {_watcher?.Status}, raw input {ListenToWindows(true)}";
    internal void PretendNearby(string name) { _nearby[2] = new(2, BluetoothAddressType.Public, name, -50, false); Changed?.Invoke(); }
    internal string PretendReport() { Examine(true); foreach (var p in Inputs()) _ = Task.Run(() => Poll(p, "", _examining!.Token)); return $"{Inputs().Count} inputs"; }
    /// <summary>Takes presses from a helper that only plays some packets.</summary>
    internal void PretendHelper()
    {
        RemoteButton? held = null;
        Helper.Said += async line =>
        {
            Heard2 += line + "\n";
            if (line == "ready") await Helper.Expect(0x3B, 0x48, "0123");
            if (line.Split(' ') is not ["button", _, var hex] || !RemoteButtons.TryRead(Convert.FromHexString(hex), out var b)) return;
            if (held is { } old) Button?.Invoke(old, false, false);
            if ((held = b) is { } now) Button?.Invoke(now, true, false);
        };
        Helper.Set(true, true);
        Helper.Connect();
    }
    internal string Heard2 = "";
    internal void PretendSecond(RemoteButton b, bool down) => Second?.Invoke(b, down);
    internal void PretendPress(RemoteButton b, bool down, bool windows) => Button?.Invoke(b, down, windows && WindowsKnows(b));
    internal void PretendVoice(short[] sound)
    {
        VoiceStarted?.Invoke();
        foreach (var part in sound.Chunk(320)) Heard?.Invoke(part);
    }
    internal void PretendSilence() => VoiceSilent?.Invoke();
    internal void PretendBreak(bool back) => (back ? Back : Broke)?.Invoke();
    internal void PretendVoiceEnd(VoiceEnd end) => VoiceEnded?.Invoke(end);
#endif

    // ---- The connection to one remote ----

    private sealed partial class Link
    {
        public Remote Remote { get; }
        public RemoteVoice Voice { get; }
        /// <summary>The remote's name between VibeCast and the helper, also after a restart.</summary>
        public string Label => Remote.Address.ToString("x12");
        public RemoteButton? Held { get; set; }
        /// <summary>A second one that is held with it.</summary>
        public RemoteButton? Also { get; set; }
        public bool WindowsDelivers { get; set; }

        private readonly Remotes _owner;
        private readonly BluetoothLEDevice _device;
        private readonly DispatcherTimer _clock = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly List<GattDeviceService> _services = []; // Kept, because Windows stops the messages of a service that is let go.
        private readonly List<GattCharacteristic> _listening = [];
        private GattSession? _session;
        private GattCharacteristic? _command, _battery;
        private Task _sending = Task.CompletedTask;
        private bool _setting, _done, _closed, _silent;

        public Link(Remotes owner, Remote remote, BluetoothLEDevice device)
        {
            (_owner, Remote, _device) = (owner, remote, device);
            Voice = new RemoteVoice(Send);
            Voice.Started += () => { _begun++; _clock.Start(); _silent = true; _owner.Sign(this, RemoteSign.Voice); _owner.VoiceStarted?.Invoke(); };
            Voice.Sound += s => { _silent = false; _owner.Heard?.Invoke(s); };
            Voice.Ended += how =>
            {
                if (_silent && how == VoiceEnd.Finished) { _done = false; _owner.Note("no sound came"); } // Its sound goes nowhere. Subscribes again in a moment.
                _silent = false;
                _owner.VoiceEnded?.Invoke(how);
            };
            _clock.Tick += (_, _) => { if (Voice.Waiting) Voice.Tick(Environment.TickCount64); else _clock.Stop(); };
            Remote.Connected = device.ConnectionStatus == BluetoothConnectionStatus.Connected;
            device.ConnectionStatusChanged += OnConnection;
            _care.Tick += (_, _) => Care();
            _care.Start();
            Begin();
        }

        private const int AsleepMs = 60000;
        private long _away = Environment.TickCount64;
        /// <summary>It has the microphone by which the helper knows it, and Windows says where its buttons are.</summary>
        public bool HelperReads => Remote.HasVoice == true && _keys.First > 0;

        private void OnConnection(BluetoothLEDevice d, object _)
        {
            // The status may change twice before the UI dispatcher gets to it. Keep the status of this notification.
            var connected = d.ConnectionStatus == BluetoothConnectionStatus.Connected;
            _owner.Do(() => ConnectionChanged(connected));
        }

        private void ConnectionChanged(bool connected)
        {
            if (_closed || Remote.Connected == connected) return;
            var was = Remote.Connected;
            Remote.Connected = connected;
            _owner.Note(Remote.Connected ? "connected" : "connection lost");
            if (was && !Remote.Connected) _away = Environment.TickCount64;
            if (!was && Remote.Connected && Environment.TickCount64 - _away > AsleepMs) _owner.Sign(this, RemoteSign.Woke); // Only a press wakes it.
            if (Remote.Connected) { _connection++; Presses.Connected(Environment.TickCount64); SetUp(); Probe(); _owner.Back?.Invoke(); }
            else
            {
                if (_setting) _done = false; // An interrupted subscription is not a usable subscription.
                if (Presses.InUse(Environment.TickCount64)) Missed();
                _owner.Report(this, null, WindowsDelivers); // Nothing stays held down.
                Voice.Lost();
            }
            _owner.Changed?.Invoke();
        }

        private const int MissedMs = 1000;
        private async void Missed()
        {
            var connection = _connection;
            await Task.Delay(MissedMs); // Often it is back at once.
            if (!_closed && !_owner._closed && connection == _connection && !Remote.Connected) _owner.Broke?.Invoke();
        }

        private async void Begin()
        {
            try
            {
                var session = await Soon(() => GattSession.FromDeviceIdAsync(_device.BluetoothDeviceId));
                if (_closed) { session?.Dispose(); return; }
                _session = session;
                if (session is not null) await Task.Run(() => session.MaintainConnection = true); // Comes back by itself when a button wakes the remote.
            }
            catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
            if (Remote.Connected) SetUp();
        }

        /// <summary>Subscribes to everything the remote has to say. After a reconnection only the greeting is needed.</summary>
        private async void SetUp()
        {
            if (_setting || _closed) return;
            _setting = true;
            var connection = _connection;
            try
            {
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    if (attempt > 0) await Task.Delay(attempt switch { 1 => 300, 2 => 1000, 3 => 3000, _ => 8000 });
                    if (_closed || !Remote.Connected || connection != _connection) return;
                    try
                    {
                        if (!_done)
                        {
                            var done = await Subscribe(attempt > 0 ? BluetoothCacheMode.Uncached : BluetoothCacheMode.Cached);
                            if (_closed || !Remote.Connected || connection != _connection) return;
                            _done = done;
                        }
                        if (_closed || !Remote.Connected || connection != _connection) return;
                        if (!_done) continue;
                        if (!_owner.Helper.Ready) { if (_command is not null) Voice.Hello(); }
                        else if (_answered != _connection || !_owner._traced.ContainsValue(this)) Greet();
                        _owner.Note("set up");
                        ReadBattery();
                        return;
                    }
                    catch (Exception e) when (Expected(e) || e is ObjectDisposedException) { _done = false; Debug.WriteLine(e); _owner.Note($"setting up failed: {e.GetType().Name}"); }
                }
            }
            finally
            {
                _setting = false;
                if (connection != _connection && Remote.Connected) SetUp(); // It slept and came back meanwhile, and has forgotten the greeting.
            }
        }

        private readonly DispatcherTimer _care = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) };
        private const int MostGreetings = 12;
        private int _failures;
        private long _nextCare;

        /// <summary>Notices when something went wrong on the way, such as a greeting nobody answered, and starts over. Otherwise the buttons or the microphone would stay dead until the next sleep.</summary>
        private void Care()
        {
            if (_closed || _setting || _greeting || Voice.Waiting) return;
            var connected = _device.ConnectionStatus == BluetoothConnectionStatus.Connected;
            if (connected != Remote.Connected) { ConnectionChanged(connected); return; } // Windows forgot to say so.
            var followed = !_owner.Helper.Ready || _command is null || _noKeys || _owner._traced.ContainsValue(this);
            // The helper knows the remote by its address, so working buttons say nothing about the microphone. Only an answer does.
            var answers = _command is null || Voice.Version > 0;
            if (!connected || _done && followed && answers) { _failures = 0; return; }
            if (_done && followed && _failures >= MostGreetings) return; // Every greeting keeps it awake, and it doesn't seem to have one.
            if (Environment.TickCount64 < _nextCare) return;
            _failures++;
            _nextCare = Environment.TickCount64 + (_failures > 6 ? 30000 : 0); // It may be a remote that cannot do this.
            _owner.Note($"starting over, {(followed ? "microphone" : "buttons")}");
            if (_failures % 2 == 0) _done = false; // The greeting may go to something that is not there any more.
            SetUp();
        }

        /// <summary>A button of it arrived. Its microphone is as awake as that, so this is the time to look after it.</summary>
        public void Heard(RemoteButton b)
        {
            if (_failures >= MostGreetings) (_failures, _nextCare) = (MostGreetings - 1, 0); // It has rested, and gets another try.
            if (b == RemoteButton.Voice && Held != b) Await();
        }

        private const int SoundWithinMs = 1500;
        /// <summary>The microphone button is down: sound has to begin soon, or the way to the microphone is broken.</summary>
        private async void Await()
        {
            var (before, connection) = (_begun, _connection);
            await Task.Delay(SoundWithinMs);
            if (_closed || before != _begun || Voice.Waiting || Remote.HasVoice == false) return;
            _owner.Note($"the microphone button came, but no sound: version {Voice.Version}, {(_done ? "set up" : "not set up")}{(_setting ? ", setting up" : "")}{(_greeting ? ", greeting" : "")}");
            // While it is still being set up, as after waking, that is let finish.
            if (!_setting && !_greeting && connection == _connection)
            {
                (_done, _sending) = (false, Task.CompletedTask);
                Voice.Lost();
                SetUp();
            }
            _owner.VoiceSilent?.Invoke();
        }
        private int _begun; // How often sound began.

        /// <summary>When presses came and by which way, for the log.</summary>
        public PressLog Presses { get; } = new();
        /// <summary>How often the helper said that it follows this remote.</summary>
        public int Founds { get; set; }
        private int _answers; // How often the microphone said what it can do.
        private const int ProbeMs = 2500, AnswerMs = 2000;
        /// <summary>
        /// A moment after a connection without a press, greets once more. A remote was silent for a while on 2026-12-26 after it had come back within the same second, and nothing told
        /// whether the remote, Windows or the helper was deaf. The answer also shows the helper again which connection is this remote's. A microphone that doesn't answer is set up anew.
        /// </summary>
        private async void Probe()
        {
            var connection = _connection;
            await Task.Delay(ProbeMs);
            bool Same() => !_closed && connection == _connection && Remote.Connected;
            for (var i = 0; i < 20 && Same() && (_setting || _greeting); i++) await Task.Delay(500);
            if (!Same() || _setting || _greeting || _command is null || Voice.Waiting || Presses.Any) return;
            var (founds, answers, helper) = (Founds, _answers, _owner.Helper.Ready && _keys.First > 0);
            if (_owner._greeted is { } other && other != this && other._greeting) return; // One at a time.
            _greeting = true;
            try
            {
                if (helper) { _owner._greeted = this; await _owner.Helper.Expect(_keys.First, _keys.Last, Label).WaitAsync(Patience); }
                if (Voice.Waiting) return;
                Voice.Hello();
                for (var i = 0; i < AnswerMs / 100 && Same() && (_answers == answers || helper && Founds == founds); i++) await Task.Delay(100);
                if (!Same() || Voice.Waiting) return;
                var (heard, followed) = (_answers != answers, !helper || Founds != founds);
                _owner.Note($"no press yet, asked again: the microphone {(heard ? "answered" : "DID NOT ANSWER")}{(!helper ? "" : followed ? ", the helper heard it" : ", the helper HEARD NOTHING")}");
                if (!heard) { Voice.Lost(); _done = false; } // The next look after it subscribes anew. A deaf helper is only noted: more greetings would not help it, and they keep the remote awake.
            }
            catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
            finally { _greeting = false; }
        }

        private bool _greeting, _noKeys;
        private int _connection; // Counts how often it came back.
        private int _answered = -1; // The connection on which it answered the last greeting.
        /// <summary>
        /// Says hello to the microphone while the helper watches. The answer shows it which connection is this remote's, and no other device answers like that.
        /// </summary>
        public async void Greet()
        {
            if (_greeting || _closed || !Remote.Connected || _command is null) return;
            _greeting = true;
            try
            {
                var connection = _connection;
                for (var attempt = 0; attempt < 3 && !_closed && Remote.Connected && _command is not null; attempt++)
                {
                    if (connection != _connection) (connection, attempt) = (_connection, 0);
                    if (_owner._greeted is { } other && other != this && other._greeting) { await Task.Delay(1500); continue; } // One at a time.
                    if (!Voice.Waiting)
                    {
                        if (_keys.First > 0) { _owner._greeted = this; await _owner.Helper.Expect(_keys.First, _keys.Last, Label).WaitAsync(Patience); }
                        Voice.Hello();
                        if (_keys.First == 0) { _noKeys = _looked; return; }
                    }
                    // Usually answers within a tenth of a second.
                    for (var i = 0; i < 10 && connection == _connection; i++)
                    {
                        await Task.Delay(i < 5 ? 60 : 240);
                        if (connection == _connection && _owner._traced.ContainsValue(this) && Voice.Version > 0) { _answered = connection; return; }
                        if (!_owner.Helper.Ready) return;
                    }
                }
            }
            catch (Exception e) when (Expected(e) || e is ObjectDisposedException) { Debug.WriteLine(e); }
            finally { _greeting = false; }
        }

        private (int First, int Last) _keys;
        private bool _looked; // Windows answered where the buttons are, even if only that it doesn't know.
        /// <summary>
        /// Windows keeps the buttons' service to itself, but says where it begins. It ends where the next one begins.
        /// Only for the time before anything else of the remote is in use: Windows gives out the same services again, so closing these here closes the microphone's too.
        /// Not on the thread of the picture, which it held up for a fifth of a second.
        /// </summary>
        private async Task FindKeys()
        {
            if (_looked) return;
            try
            {
                _keys = await Task.Run(async () =>
                {
                    var all = (await Soon(() => _device.GetGattServicesAsync(BluetoothCacheMode.Cached))).Services;
                    try { return RemoteButtons.Place(all.Select(s => (s.Uuid, (int)s.AttributeHandle))); }
                    finally { foreach (var s in all) s.Dispose(); }
                });
                _looked = true;
                _owner.Note(_keys.First == 0 ? "Windows does not say where the buttons are" : $"buttons are at {_keys.First:X4} to {_keys.Last:X4}");
            }
            catch (Exception e) when (Expected(e) || e is ObjectDisposedException) { Debug.WriteLine(e); _owner.Note($"looking for the buttons failed: {e.GetType().Name}"); } // The microphone works without.
        }

        /// <summary>False when the remote did not answer in full, so that this has to be done again.</summary>
        private async Task<bool> Subscribe(BluetoothCacheMode mode)
        {
            await Drop().WaitAsync(Patience); // To the end: what is closed later would close what is opened now.
            if (_closed) return false;
            await FindKeys();
            if (_closed) return false;
            var voice = await Soon(() => _device.GetGattServicesForUuidAsync(VoiceService, mode));
            _services.AddRange(voice.Services);
            if (voice.Services.Count > 0)
            {
                var parts = (await Soon(() => voice.Services[0].GetCharacteristicsAsync(mode))).Characteristics;
                GattCharacteristic? Part(Guid id) => parts.FirstOrDefault(c => c.Uuid == id);
                if (Part(VoiceCommand) is { } command && Part(VoiceSound) is { } sound && Part(VoiceControl) is { } control
                    && await Listen(control, b => { if (b is [0x0B, ..]) _answers++; _owner.Note("microphone: " + Convert.ToHexString(b)); Voice.OnControl(b, Environment.TickCount64); if (Voice.Waiting) _clock.Start(); }))
                {
                    _command = command;
                    if (_owner.Helper.Ready) Greet(); // The buttons need no more than this, and each of the steps below takes the remote a while.
                    if (await Listen(sound, b => { _owner._sounds++; Voice.OnSound(b, Environment.TickCount64); })) Remote.HasVoice = true; else _command = null;
                }
            }
            else if (voice.Status == GattCommunicationStatus.Success && mode == BluetoothCacheMode.Uncached && Remote.HasVoice != true) Remote.HasVoice = false;

            var keys = await Soon(() => _device.GetGattServicesForUuidAsync(KeyService, mode));
            foreach (var service in keys.Services)
            {
                _services.Add(service);
                foreach (var c in (await Soon(() => service.GetCharacteristicsAsync(mode))).Characteristics)
                    if (c.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify))
                        await Listen(c, b => { _owner.Note("key service: " + Convert.ToHexString(b)); if (RemoteButtons.TryReadTvKey(b, out var button)) _owner.Report(this, button, false, by: "the key service"); });
            }

            var power = await Soon(() => _device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, mode));
            foreach (var service in power.Services)
            {
                _services.Add(service);
                if ((await Soon(() => service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, mode))).Characteristics.FirstOrDefault() is not { } level) continue;
                _battery = level;
                if (level.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)) await Listen(level, SetBattery);
            }
            _owner.Changed?.Invoke();
            return _command is not null || Remote.HasVoice == false;
        }

        private async Task<bool> Listen(GattCharacteristic c, Action<byte[]> got)
        {
            _listening.Add(c);
            return await Soon(() =>
            {
                c.ValueChanged += (sender, e) =>
                {
                    var bytes = e.CharacteristicValue.ToArray();
                    _owner.Do(() => { if (!_closed && _listening.Contains(c)) got(bytes); });
                };
                return c.WriteClientCharacteristicConfigurationDescriptorAsync(c.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)
                    ? GattClientCharacteristicConfigurationDescriptorValue.Notify : GattClientCharacteristicConfigurationDescriptorValue.Indicate);
            }) == GattCommunicationStatus.Success;
        }

        private async void ReadBattery()
        {
            if (_battery is not { } battery) return;
            try
            {
                var r = await Soon(() => battery.ReadValueAsync(BluetoothCacheMode.Uncached));
                if (!_closed && r.Status == GattCommunicationStatus.Success) SetBattery(r.Value.ToArray());
            }
            catch (Exception e) when (Expected(e) || e is ObjectDisposedException) { Debug.WriteLine(e); }
        }

        private void SetBattery(byte[] b)
        {
            if (b.Length == 0 || b[0] > 100 || Remote.Battery == b[0]) return;
            Remote.Battery = b[0];
            _owner.Changed?.Invoke();
        }

        /// <summary>One after the other, in order.</summary>
        private void Send(byte[] command)
        {
            if (_command is not { } to) return;
            _sending = Next(_sending);
            async Task Next(Task before) // None of it needs the thread of the picture, which waits for the last command when VibeCast closes.
            {
                await before.ConfigureAwait(false);
                try { await Soon(() => to.WriteValueAsync(command.AsBuffer(), GattWriteOption.WriteWithoutResponse)).ConfigureAwait(false); }
                catch (Exception e) when (Expected(e) || e is ObjectDisposedException)
                {
                    Debug.WriteLine(e);
                    _owner.Do(() =>
                    {
                        _owner.Note($"a command to the microphone failed: {e.GetType().Name}");
                        if (e is ObjectDisposedException && to == _command) _done = false; // Closed for good, so the next look after it subscribes anew.
                    });
                }
            }
        }

        private Task _dropping = Task.CompletedTask;
        /// <summary>Lets go of the remote's services. Ends when Windows has closed them, which took it 12 seconds on a remote that kept dropping its connection.</summary>
        private Task Drop(Task? first = null)
        {
            _listening.Clear();
            (_command, _battery) = (null, null);
            GattDeviceService[] old = [.. _services];
            _services.Clear();
            var before = _dropping;
            return old.Length == 0 ? before : _dropping = Task.Run(async () =>
            {
                await before;
                if (first is not null) await Task.WhenAny(first, Task.Delay(500));
                foreach (var s in old) LetGo(s);
            });
        }

        private static void LetGo(IDisposable? what)
        {
            try { what?.Dispose(); }
            catch (Exception e) when (Expected(e)) { Debug.WriteLine(e); }
        }

        /// <summary>Ends when Windows has closed everything.</summary>
        public Task Close()
        {
            Voice.Cancel();
            _owner.Report(this, null, WindowsDelivers);
            _closed = true;
            _clock.Stop();
            _care.Stop();
            var (dropped, session) = (Drop(_sending), _session); // The microphone is told to close before its service goes.
            return Task.Run(async () =>
            {
                await dropped;
                _device.ConnectionStatusChanged -= OnConnection;
                LetGo(session);
                LetGo(_device);
            });
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct RawDevice { public ushort Page, Usage; public uint Flags; public nint Window; }
    [StructLayout(LayoutKind.Sequential)] private struct RawHeader { public uint Type, Size; public nint Device, Extra; }
    [DllImport("user32", SetLastError = true)] private static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);
    [DllImport("user32")] private static extern unsafe int GetRawInputData(nint input, uint what, byte* data, ref uint size, uint header);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint GetRawInputDeviceInfoW(nint device, uint what, [Out] char[]? data, ref uint size);
    [DllImport("user32")] private static extern uint GetRawInputDeviceInfoW(nint device, uint what, [Out] byte[]? data, ref uint size);
    [DllImport("hid")] private static extern unsafe uint HidP_GetUsages(int kind, ushort page, ushort collection, ushort* usages, ref uint count, byte[] layout, byte* report, uint length);
}
