using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The audio receivers that were added, and the volume of the one in use. It is asked for its volume again and again over one connection that
/// this PC opened, rather than told to report changes: Windows' firewall lets answers in, and drops reports.
/// </summary>
public sealed class Receivers
{
    private const int PollMs = 1500, QuietPollMs = 10000, Misses = 3, ThrottleMs = 90, MuteThrottleMs = 300;

    private readonly Settings _settings;
    private readonly DispatcherTimer _poll = new(DispatcherPriority.Background);
    private Socket? _socket;
    private IPAddress? _address;
    private int _missed, _lost;
    private long _turned, _muted;
    private bool _known, _finding;

    /// <summary>The volume of the one in use.</summary>
    public ReceiverVolume Volume { get; private set; } = new();
    /// <summary>It answered a moment ago.</summary>
    public bool Answers { get; private set; }
    /// <summary>Another program on this PC has the port a receiver answers to.</summary>
    public bool Blocked { get; private set; }
    /// <summary>Something about a receiver is different.</summary>
    public event Action? Changed;
    /// <summary>The volume should be on the screen: a button was pressed, or somebody changed it elsewhere.</summary>
    public event Action? Show;
    /// <summary>Nobody sees VibeCast, so there is no need to ask.</summary>
    public Func<bool> Resting { get; set; } = () => false;

    public Receivers(Settings settings)
    {
        _settings = settings;
        _poll.Tick += (_, _) => Poll();
    }

    public IReadOnlyList<ReceiverInfo> All => _settings.Receivers;
    public ReceiverInfo? Current => All.FirstOrDefault(r => r.Address == _settings.Receiver) ?? All.FirstOrDefault();
    /// <summary>The volume buttons are for the receiver and not for Windows.</summary>
    public bool TakesVolume => _settings.ReceiverVolume && Current is not null;

    /// <summary>Connects to the one in use, or lets go when there is none.</summary>
    public void Start()
    {
        Stop();
        if (Current is { } r && IPAddress.TryParse(r.Address, out _address))
        {
            try { _socket = Open(r.Port); }
            catch (SocketException) { Blocked = true; }
            if (_socket is { } s) Listen(s);
            Poll();
        }
        Changed?.Invoke();
    }

    public void Stop()
    {
        _poll.Stop();
        _socket?.Dispose();
        _socket = null;
        (Volume, Answers, Blocked, _known, _missed, _lost) = (new(), false, false, false, 0, 0);
    }

    private static Socket Open(int port)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        try
        {
            s.IOControl(unchecked((int)0x9800000C), [0], null); // A receiver that is gone must not break the socket.
            s.Bind(new IPEndPoint(IPAddress.Any, port));
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    private async void Listen(Socket s)
    {
        var buffer = new byte[4096];
        while (_socket == s)
        {
            try
            {
                var got = await s.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
                if (_socket != s) return;
                if (((IPEndPoint)got.RemoteEndPoint).Address.Equals(_address) && Emotiva.ReadState(Encoding.UTF8.GetString(buffer, 0, got.ReceivedBytes)) is { } state) OnState(state);
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { if (_socket != s) return; await Task.Delay(500); }
        }
    }

    private void OnState(ReceiverState state)
    {
        var back = !Answers;
        (Answers, _missed, _lost) = (true, 0, 0);
        if (!Volume.Read(state, Environment.TickCount64)) { if (back) Changed?.Invoke(); return; }
        Changed?.Invoke();
        if (_known && !back) Show?.Invoke(); // Turned at the receiver itself, or with its own remote.
        _known = true;
    }

    private void Poll()
    {
        _poll.Stop();
        if (_socket is null)
        {
            if (!Blocked) return;
            if (_lost++ > 0) { Start(); return; } // The other program may be closed by now.
            _poll.Interval = TimeSpan.FromMilliseconds(QuietPollMs);
            _poll.Start();
            return;
        }
        if (!Resting())
        {
            if (++_missed > Misses && Answers) { Answers = false; Changed?.Invoke(); }
            else if (_missed == Misses + 1) Changed?.Invoke(); // It never answered.
            if (_missed > Misses && ++_lost % 6 == 2) Seek();
            Send(Emotiva.Ask);
        }
        _poll.Interval = TimeSpan.FromMilliseconds(_missed <= Misses ? PollMs : QuietPollMs);
        _poll.Start();
    }

    private void Send(string message)
    {
        if (_socket is null || _address is null || Current is not { } r) return;
        try { _socket.SendTo(Encoding.UTF8.GetBytes(message), new IPEndPoint(_address, r.Port)); }
        catch (SocketException) { } // No network. It shows as not answering.
    }

    // ---- The volume ----

    /// <summary>One press of a volume button. Keyboards repeat faster than anybody wants to get louder, so some are dropped.</summary>
    public void Turn(int way)
    {
        var now = Environment.TickCount64;
        if (now - _turned < ThrottleMs) return;
        _turned = now;
        if (Answers) Act(Volume.Turn(way, _settings.VolumeStep, _settings.VolumeLimit, now));
        else Send(Emotiva.Ask);
        Show?.Invoke();
    }

    public void ToggleMute()
    {
        var now = Environment.TickCount64;
        if (now - _muted < MuteThrottleMs) return;
        _muted = now;
        if (Answers) Act(Volume.ToggleMute(now));
        else Send(Emotiva.Ask);
        Show?.Invoke();
    }

    private void Act(List<string> messages)
    {
        foreach (var m in messages) Send(m);
        // Soon after the last press it says where it really is.
        _poll.Stop();
        _poll.Interval = TimeSpan.FromMilliseconds(ReceiverVolume.SettleMs + 60);
        _poll.Start();
        Changed?.Invoke();
    }

    /// <summary>The volume in words, or why there is none.</summary>
    public string Status => Blocked ? "Port in use" : !Answers ? _missed > Misses ? "Not responding" : "Connecting…" : Volume.On == false ? "Off" : Volume.Muted ? "Muted" : Volume.Db is { } db ? Words(db) : "Connected";
    public static string Words(double db) => $"{(db < 0 ? "−" : db > 0 ? "+" : "")}{Math.Abs(db):0.0} dB";

    // ---- Finding, adding and removing ----

    /// <summary>Asks everything on the network, or one address, who is there. Passes on each one as soon as it answers, and gives back what went wrong.</summary>
    public static async Task<string?> Find(Action<ReceiverInfo> found, string? address = null, CancellationToken ct = default)
    {
        Socket s;
        try { s = Open(Emotiva.AnswerPort); }
        catch (SocketException) { return "Another program on this PC is using the receiver connection. Close it and try again."; }
        using (s)
        {
            var seen = new HashSet<string>();
            var ping = Encoding.UTF8.GetBytes(Emotiva.Ping);
            var buffer = new byte[4096];
            var sent = false;
            for (var round = 0; round < 3 && !ct.IsCancellationRequested; round++)
            {
                foreach (var to in address is null ? Everywhere() : [IPAddress.Parse(address)])
                    try { s.SendTo(ping, new IPEndPoint(to, Emotiva.PingPort)); sent = true; }
                    catch (SocketException) { } // A network that is not connected.
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                wait.CancelAfter(1200);
                try
                {
                    while (true)
                    {
                        var got = await s.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), wait.Token);
                        var from = ((IPEndPoint)got.RemoteEndPoint).Address.ToString();
                        if (Emotiva.ReadFound(Encoding.UTF8.GetString(buffer, 0, got.ReceivedBytes), from) is not { } r || !seen.Add(from)) continue;
                        found(r);
                        if (address is not null) return null;
                    }
                }
                catch (OperationCanceledException) { }
                catch (SocketException) { }
            }
            return sent ? null : "This PC is not connected to a network.";
        }
    }

    /// <summary>The address that reaches everybody, on each network of this PC.</summary>
    private static List<IPAddress> Everywhere()
    {
        var all = new List<IPAddress> { IPAddress.Broadcast };
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
            foreach (var u in n.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.PrefixLength is > 0 and < 31))
            {
                var (a, m) = (u.Address.GetAddressBytes(), u.IPv4Mask.GetAddressBytes());
                all.Add(new IPAddress(a.Select((b, i) => (byte)(b | ~m[i])).ToArray()));
            }
        return all;
    }

    /// <summary>It may have been given another address. The same one under a new address takes the old one's place.</summary>
    private async void Seek()
    {
        if (_finding || Current is not { } lost) return;
        _finding = true;
        ReceiverInfo? there = null;
        await Find(r => { if (r.Model == lost.Model && r.Name == lost.Name) there ??= r; });
        _finding = false;
        if (there is null || Answers || Current != lost || All.Any(r => r.Address == there.Address)) return;
        _settings.Receivers[_settings.Receivers.IndexOf(lost)] = there;
        Use(there);
    }

    public void Add(ReceiverInfo r)
    {
        _settings.Receivers.RemoveAll(o => o.Address == r.Address);
        _settings.Receivers.Add(r);
        Use(r);
    }

    public void Use(ReceiverInfo r)
    {
        _settings.Receiver = r.Address;
        _settings.Save();
        Start();
    }

    public void Remove(ReceiverInfo r)
    {
        _settings.Receivers.Remove(r);
        _settings.Save();
        Start();
    }
}

/// <summary>
/// The volume keys of keyboards, and of remotes that Windows sees as one. They work wherever the focus is, also inside a website, and Windows
/// then shows nothing of its own. Only held while VibeCast is in front. Without a receiver they turn the volume of the PC, as they always do.
/// </summary>
public sealed class VolumeKeys(Receivers receivers, PcVolume pc, Func<bool> ignore)
{
    private static readonly (int Id, uint Key)[] Keys = [(0x5601, 0xAF), (0x5602, 0xAE), (0x5603, 0xAD)];
    private nint _window;
    private bool _held;

    public void Hold(nint window, bool on)
    {
        on &= window != 0;
        if (on == _held) return;
        _held = on;
        if (on) _window = window;
        foreach (var (id, key) in Keys)
            if (on) RegisterHotKey(_window, id, 0, key);
            else UnregisterHotKey(_window, id);
    }

    /// <summary>True when the message was one of these keys.</summary>
    public bool OnMessage(int msg, nint w, nint l)
    {
        int? way = msg switch
        {
            0x312 => (int)w switch { 0x5601 => 1, 0x5602 => -1, 0x5603 => 0, _ => null },
            0x319 => ((int)(l >> 16) & 0xFFF) switch { 10 => 1, 9 => -1, 8 => 0, _ => null }, // From a device that sends no key.
            _ => null,
        };
        if (way is not { } to || !_held && !receivers.TakesVolume && !Pretend) return false;
        if (ignore()) return true;
        if (!receivers.TakesVolume) pc.Press(to);
        else if (to == 0) receivers.ToggleMute();
        else receivers.Turn(to);
        return true;
    }

#if DEBUG
    private static bool Pretend => Dev.Size is not null; // A check never holds the keys.
#else
    private const bool Pretend = false;
#endif

    [DllImport("user32")] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(nint window, int id);
}
