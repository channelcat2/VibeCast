using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The audio receivers that were added, and the volume of the one in use. How to talk to each kind is in <see cref="ReceiverKind"/>, and the
/// connection in <see cref="ReceiverLink"/>. They are asked for their volume again and again over a connection that this PC opened: Windows' firewall lets answers in.
/// </summary>
public sealed class Receivers
{
    private const int PollMs = 1500, TellsPollMs = 4000, QuietPollMs = 10000, Misses = 3, ThrottleMs = 90, MuteThrottleMs = 300, FirstMs = 1000;

    private readonly Settings _settings;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _poll = new(DispatcherPriority.Background);
    private ReceiverLink? _link;
    private int _missed, _lost;
    private long _turned, _muted, _backAt;
    private bool _finding;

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
    /// <summary>The volume buttons are for the receiver and not for VibeCast's own volume: the sound goes to it, see <see cref="OwnVolume"/>.</summary>
    public bool TakesVolume => Current is not null && SoundIsHere();
    public Func<bool> SoundIsHere { get; set; } = () => true;

    /// <summary>Connects to the one in use, or lets go when there is none.</summary>
    public void Start()
    {
        Stop();
        if (Current is { } r && System.Net.IPAddress.TryParse(r.Address, out _) && ReceiverKind.Of(r.Kind) is { } kind)
        {
            Volume = new(kind);
            ReceiverLink? link = null;
            try { _link = link = ReceiverLink.Open(r, kind, m => _ui.BeginInvoke(() => { if (_link is not null && _link == link) OnHeard(m); })); }
            catch (SocketException) { Blocked = true; }
            Poll();
        }
        Changed?.Invoke();
    }

    public void Stop()
    {
        _poll.Stop();
        _link?.Dispose();
        _link = null;
        (Volume, Answers, Blocked, _missed, _lost) = (new(), false, false, 0, 0);
    }

    private string? _asks;
    private int _signals;

    /// <summary>
    /// Writes down what the receiver says comes in. After the TV or the receiver was switched on, a receiver can stay silent although Windows sends the sound,
    /// and only it can tell that. Emotiva's alone are asked, a moment later, because they need some seconds for a new signal.
    /// </summary>
    public async void NoteSignal(string when, int afterMs = 3000)
    {
        var turn = ++_signals;
        await Task.Delay(afterMs);
        if (turn != _signals || _link is not { } link || Volume.Kind is not EmotivaKind) return;
        _asks = when;
        link.Ask([Emotiva.AskSignal]);
        await Task.Delay(1500);
        if (_asks == when && turn == _signals) { _asks = null; InputLog.Note($"The receiver, {when}: no answer"); }
    }

    private void OnHeard(string message)
    {
        if (_asks is { } when && Volume.Kind is EmotivaKind && Emotiva.ReadSignal(message) is { } signal)
        {
            _asks = null;
            InputLog.Note($"The receiver, {when}: {signal}");
        }
        var (level, muted, on) = (Volume.Level, Volume.Muted, Volume.On);
        var lists = Volume.Kind.Inputs.Count;
        if (Volume.Kind.Read(message) is not { } state) { if (Volume.Kind.Inputs.Count != lists) Changed?.Invoke(); return; }
        var back = !Answers;
        (Answers, _missed, _lost) = (true, 0, 0);
        if (back) _backAt = Environment.TickCount64;
        if (!Volume.Read(state, Environment.TickCount64)) { if (back) Changed?.Invoke(); return; }
        Changed?.Invoke();
        // Turned at the receiver itself, or with its own remote. What it says one by one after connecting is no change.
        if (Environment.TickCount64 - _backAt > FirstMs && level is not null && (level, muted, on) != (Volume.Level, Volume.Muted, Volume.On)) Show?.Invoke();
    }

    private void Poll()
    {
        _poll.Stop();
        if (_link is null)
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
            if (_missed > Misses && ++_lost % 6 == 2 && Volume.Kind is EmotivaKind) Seek(true);
            _link.Ask(Volume.Kind.Ask);
        }
        _poll.Interval = TimeSpan.FromMilliseconds(_missed > Misses ? QuietPollMs : Volume.Kind.Tells && Answers ? TellsPollMs : PollMs);
        _poll.Start();
    }

    // ---- The volume ----

    private bool InDecibels => Volume.Kind.InDecibels;
    /// <summary>How far one press goes, and how high VibeCast may turn it, in the scale of the receiver.</summary>
    private double Step => InDecibels ? _settings.VolumeStep : Math.Max(Volume.Kind.Unit, Math.Round(Volume.Highest * _settings.VolumeStepPercent / 100.0));
    public double Limit => InDecibels ? _settings.VolumeLimit : _settings.VolumeLimitPercent > 100 ? double.MaxValue : Math.Floor(Volume.Highest * _settings.VolumeLimitPercent / 100.0);

    /// <summary>One press of a volume button. Keyboards repeat faster than anybody wants to get louder, so some are dropped.</summary>
    public void Turn(int way)
    {
        var now = Environment.TickCount64;
        if (now - _turned < ThrottleMs || _link is { Busy: true }) return;
        _turned = now;
        if (Answers) Act(Volume.Turn(way, Step, Limit, now));
        else _link?.Ask(Volume.Kind.Ask);
        Show?.Invoke();
    }

    public void ToggleMute()
    {
        var now = Environment.TickCount64;
        if (now - _muted < MuteThrottleMs) return;
        _muted = now;
        if (Answers) Act(Volume.ToggleMute(now));
        else _link?.Ask(Volume.Kind.Ask);
        Show?.Invoke();
    }

    /// <summary>Whether it can be switched on and off from here.</summary>
    public bool HasPower => Volume.Kind.Power(true) is not null;
    public void SetPower(bool on) { if (Volume.Kind.Power(on) is { } m) Act([m], 1500); }
    public void SetInput(string id) => Act([Volume.Kind.Input(id)]);
    public void SetSound(string id) => Act([Volume.Kind.Sound(id)]);

    private void Act(List<string> messages, int askAfter = ReceiverVolume.SettleMs + 60)
    {
        _link?.Send(messages);
        // Soon after the last press it says where it really is.
        _poll.Stop();
        _poll.Interval = TimeSpan.FromMilliseconds(askAfter);
        _poll.Start();
        Changed?.Invoke();
    }

    /// <summary>The volume in words, or why there is none.</summary>
    public string Status => Blocked ? "Port in use" : !Answers ? _missed > Misses ? "Not responding" : "Connecting…" : Volume.On == false ? "Off" : Volume.Muted ? "Muted" : Volume.Level is not null ? Volume.Words : "Connected";

    /// <summary>How far the volume is on its way to where VibeCast stops, from 0 to 1.</summary>
    public double Share
    {
        get
        {
            if (Volume.Level is not { } at) return 0;
            const double quietest = -80, loudest = 11;
            return InDecibels ? Math.Clamp((at - quietest) / (Math.Clamp(Limit, quietest + 1, loudest) - quietest), 0, 1) : Math.Clamp(at / Math.Max(1, Math.Min(Limit, Volume.Highest)), 0, 1);
        }
    }

    /// <summary>Goes to this share of the way at once, as the slider of a phone wants it. Never above where VibeCast stops.</summary>
    public void SetShare(double share)
    {
        if (!Answers || Volume.Level is not { } at || _link is { Busy: true }) return;
        const double quietest = -80, loudest = 11;
        share = Math.Clamp(share, 0, 1);
        var to = InDecibels ? quietest + share * (Math.Clamp(Limit, quietest + 1, loudest) - quietest) : share * Math.Max(1, Math.Min(Limit, Volume.Highest));
        if (Math.Abs(to - at) >= Math.Max(0.1, Volume.Kind.Unit)) Act(Volume.Turn(Math.Sign(to - at), Math.Abs(to - at), Limit, Environment.TickCount64));
        Show?.Invoke();
    }

    // ---- Finding, adding and removing ----

    /// <summary>Asks everything on the network, or one address, who is there. Passes on each one as soon as it answers.</summary>
    public static Task<ReceiverSearch.Result> Find(Action<ReceiverInfo> found, string? address = null, bool onlyEmotiva = false, CancellationToken ct = default)
    {
        var ui = Dispatcher.CurrentDispatcher;
        return ReceiverSearch.Find(r => ui.BeginInvoke(() => found(r)), address is not null ? [System.Net.IPAddress.Parse(address)] : Pretend, onlyEmotiva: onlyEmotiva, ct: ct);
    }

    /// <summary>A check only asks receivers that are pretended on this PC, and never those of the person whose network it is.</summary>
#if DEBUG
    private static List<System.Net.IPAddress>? Pretend => Dev.Size is null ? null : [.. (Environment.GetEnvironmentVariable("VIBECAST_RECEIVERS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(System.Net.IPAddress.Parse).Where(System.Net.IPAddress.IsLoopback)];
#else
    private static List<System.Net.IPAddress>? Pretend => null;
#endif

    /// <summary>It may have been given another address. The same one under a new address takes the old one's place. While somebody has the page open, or with Emotiva's own ping for an Emotiva that is in use.</summary>
    public async void Seek(bool onlyEmotiva = false)
    {
        if (_finding || Answers || Current is not { } lost) return;
        _finding = true;
        var all = (await Find(_ => { }, onlyEmotiva: onlyEmotiva)).Found;
        _finding = false;
        var same = all.Where(r => r.Model == lost.Model && r.Name == lost.Name && r.Kind == lost.Kind).ToList();
        if (same.Count != 1 || Answers || Current != lost || same[0] == lost || All.Any(r => r != lost && r.Address == same[0].Address)) return;
        _settings.Receivers[_settings.Receivers.IndexOf(lost)] = same[0];
        Use(same[0]);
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
/// then shows nothing of its own. Only held while VibeCast is in front. Without a receiver they turn the volume of VibeCast alone.
/// </summary>
public sealed class VolumeKeys(Receivers receivers, OwnVolume own, Func<bool> ignore)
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
        if (!receivers.TakesVolume) own.Press(to);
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
