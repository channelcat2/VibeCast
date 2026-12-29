using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// YouTube and YouTube Music on phones at home have VibeCast in their cast list while the setting is on. What they cast opens in the YouTube app here.
/// Nothing listens while it is off.
/// </summary>
internal sealed class Casting(MainWindow window) : ICastPlayer
{
    internal const string Icon = "M3 8V5H21V19H14M3 11.5A7.5 7.5 0 0 1 10.5 19M3 15A4 4 0 0 1 7 19M3 18.9V19";
    private static readonly Uri YouTube = new("https://www.youtube.com/api/lounge/");
    private static string Kept => Path.Combine(Settings.Folder, "casting.json");

    private readonly Dispatcher _ui = window.Dispatcher;
    private readonly SemaphoreSlim _one = new(1);
    private readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromSeconds(3) };
    private HttpClient? _http;
    private CastReceiver? _receiver;
    private DialServer? _dial;
    private bool _watches, _closed;

    /// <summary>Why phones can't find it although it is on.</summary>
    public string? Trouble { get; private set; }
    public bool Changing { get; private set; }

#if DEBUG
    /// <summary>VIBECAST_CAST=http://127.0.0.1:5000/api/lounge/,5001 is a stand-in for YouTube, and where phones ask. A check never listens on a real network.</summary>
    private static (Uri Api, int Port)? Pretend => Environment.GetEnvironmentVariable("VIBECAST_CAST")?.Split(',') is [var api, var port] && new Uri(api) is { IsLoopback: true } at ? (at, int.Parse(port)) : null;
    private static bool Alone => Dev.Size is not null;
#else
    private static (Uri Api, int Port)? Pretend => null;
    private static bool Alone => false;
#endif

    /// <summary>Begins when the setting is on.</summary>
    public async void Start() => await Again();

    /// <summary>Turned on by the person here. It stays off when the network or the firewall doesn't allow it, and says so.</summary>
    public async Task Toggle()
    {
        if (Changing) return;
        Changing = true;
        try
        {
            if (!window.Settings.Casting && !await MayTurnOn()) return;
            window.Settings.Casting = !window.Settings.Casting;
            window.Settings.Save();
            await Again();
        }
        finally { Changing = false; }
    }

    private async Task<bool> MayTurnOn()
    {
        if (Pretend is not null) return true;
        if (Alone) return false;
        if ((await Task.Run(CastGate.Places)).Count == 0)
        {
            Tell("Casting is off", "Windows treats this network as public. Set it to private in Windows Settings > Network & internet, then try again.");
            return false;
        }
        switch (await Task.Run(() => CastGate.Now()))
        {
            case CastGate.Firewall.Open: return true;
            case CastGate.Firewall.Blocked:
                Tell("Casting is off", "Windows Firewall blocks VibeCast. Allow it for private networks in Windows Security, then try again.");
                return false;
        }
        if (await CastGate.Open()) return true;
        Tell("Casting is off", "Phones can only find VibeCast if Windows Firewall allows it.");
        return false;
    }

    private void Tell(string title, string text) => window.Together.Note.Show(null, title, text, Icon, stays: TimeSpan.FromSeconds(9));

    /// <summary>Starts anew with the networks that are there now, or stops when the setting is off. A phone that is connected stays so.</summary>
    private async Task Again()
    {
        await _one.WaitAsync();
        try
        {
            if (_dial is { } old) { _dial = null; await old.DisposeAsync(); }
            Trouble = null;
            if (_closed || !window.Settings.Casting) { await End(); return; }
            if (Pretend is null && Alone) return;
            if (!_watches) { _watches = true; _later.Tick += async (_, _) => { _later.Stop(); await Again(); }; NetworkChange.NetworkAddressChanged += Moved; }
            var places = Pretend is null ? await Task.Run(CastGate.Places) : [new(System.Net.IPAddress.Loopback, 8)];
            // Without a rule Windows would ask by itself, in the middle of a film.
            if (places.Count == 0) Trouble = "Phones can't find it now, because Windows treats this network as public or it isn't connected.";
            else if (Pretend is null && await Task.Run(() => CastGate.Now()) != CastGate.Firewall.Open) Trouble = "Phones can't find it now, because Windows Firewall doesn't allow it. Turn this off and on again.";
            if (Trouble is not null || _closed) return;
            var screens = Read();
            if (_receiver is null)
            {
                _http = new(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 4 << 20 };
                _http.DefaultRequestHeaders.UserAgent.ParseAdd("VibeCast/1.0");
                window.Web.CastMoved += Look;
                _receiver = new(Pretend?.Api ?? YouTube, _http, this, screens, Keep, Log);
                _receiver.Start();
            }
            var receiver = _receiver;
            var dial = new DialServer($"VibeCast ({Environment.MachineName})", screens.Device, receiver.Launch, () => receiver.Running, Log);
            try { dial.Start(places, Pretend is null ? DialServer.Port : 0, Pretend?.Port ?? DialServer.SearchPort); _dial = dial; }
            catch (SocketException) { await dial.DisposeAsync(); Trouble = "Phones can't find it now, because another program uses the connection it needs."; }
        }
        finally { _one.Release(); }
    }

    private void Moved(object? sender, EventArgs e) => _ui.BeginInvoke(() => { _later.Stop(); if (!_closed && window.Settings.Casting) _later.Start(); });
    private void Look() => _receiver?.Look();
    private static void Log(string what) => WebLog.Say("YouTube", what);

    private async Task End()
    {
        if (_receiver is not { } receiver) return;
        _receiver = null;
        window.Web.CastMoved -= Look;
        await Task.WhenAny(receiver.DisposeAsync().AsTask(), Task.Delay(2000)); // YouTube may not answer.
        _http?.Dispose();
    }

    public async Task Close()
    {
        _closed = true;
        _later.Stop();
        if (_watches) NetworkChange.NetworkAddressChanged -= Moved;
        await Again();
    }

    private CastScreens Read()
    {
        try
        {
            var screens = CastScreens.Read(File.Exists(Kept) ? Settings.Unprotect(File.ReadAllText(Kept)) : null);
            Keep(screens); // Phones know this one again by it.
            return screens;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return CastScreens.Read(null); }
    }
    private static void Keep(CastScreens screens)
    {
        try { File.WriteAllText(Kept, Settings.Protect(screens.Write())); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log($"casting: can't be kept. {e.Message}"); }
    }

    /// <summary>For checks.</summary>
    public string Describe() => $"{_receiver?.Describe() ?? "casting: off"} found={_dial is not null} on={window.Settings.Casting}";

    // ---- What phones ask for. It comes from another thread. ----

    private async Task<T> Here<T>(Func<Task<T>> what) => await (await _ui.InvokeAsync(what)).ConfigureAwait(false);
    private Task Here(Action what) => _ui.InvokeAsync(what).Task;

    public Task<CastShown?> Shown(bool more) => Here(() => window.CastShown(more));
    public Task<bool> Play(string id, double at) => Here(() => window.CastPlay(id, at));
    public Task Pause(bool paused) => Here(() => window.CastPut(paused, null));
    public Task Seek(double at) => Here(() => window.CastPut(null, at));
    public Task Stop() => Here(async () => { await window.CastStop(); return true; });
    public Task<(int Level, bool Muted)> Volume() => Here(() => Task.FromResult(window.CastVolume));
    public Task SetVolume(int level, bool muted) => Here(() => window.CastVolume = (level, muted));
    public void Joined(string phone, bool music) => _ui.BeginInvoke(() => window.Together.Note.Show(null, phone.Length > 0 ? phone : "A phone", $"Connected from {(music ? "YouTube Music" : "YouTube")}.", PartyPhones.Icon));
}
