using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The server this VibeCast was let in to: where it is, the certificate it is known by, and the token for it, encrypted for this Windows user.</summary>
public sealed class LinkInfo
{
    public string Address { get; set; } = "";
    public string Pin { get; set; } = "";
    public string ProtectedToken { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Where it answers other houses. Address is where it answered last.</summary>
    public string? Outside { get; set; }
    /// <summary>Where it answered inside its own home.</summary>
    public string? Home { get; set; }
}

/// <summary>
/// The connection to a VibeCast server, while there is one. It is kept open, comes back by itself, and follows a server that got a new address.
/// Everything that is only there with a server asks here. All of it happens on the window's thread.
/// </summary>
public sealed class ServerLink : IServer
{
    private readonly Settings _settings;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Func<Task<List<string>>> _hints;
    private CancellationTokenSource? _running;
    private ServerClient? _client;
    private LiveSocket? _live;

    /// <summary>This VibeCast belongs to a server, whether or not that answers now.</summary>
    public bool Joined => _settings.Link is not null;
    public bool Online { get; private set; }
    public ServerState? State { get; private set; }
    public Person? Me => State?.People.FirstOrDefault(p => p.Id == State.Me);
    /// <summary>What whoever uses this VibeCast may do on the server. From an older server everything that is no matter of levels.</summary>
    public Rights May => State is not { } s ? new(false, false, false, false, false, false) : s.May ?? new(true, true, true, true, false, true);
    public bool Can(string permission) => State is not { May: { All: { } all } may } || all.Contains(permission) || may.Known?.Contains(permission) != true && Permissions.Own.All(p => p.Id != permission);
    public string Title => State?.Title ?? _settings.Link?.Title ?? "";
    /// <summary>Why it left the server by itself, until somebody joins one again.</summary>
    public string? Lost { get; private set; }
    /// <summary>Its certificate, so it stays the same wherever the server moves.</summary>
    public string? Id => _settings.Link?.Pin[..16];
    public IReadOnlyList<Person> People => State?.People ?? [];
    public Party? Party => Online ? State?.Party : null;
    /// <summary>For asking the server something. Null without one.</summary>
    public ServerClient? Client => _client;

    /// <summary>The people, the connection or the server itself changed.</summary>
    public event Action? Changed;
    /// <summary>A message arrived that is not about the people.</summary>
    public event Action<Live>? Heard;

    // ---- What people look at ----

    private readonly Dictionary<string, Browsing> _looks = [];
    /// <summary>What the page of a plugin says is in focus there. Only counts while that app is open.</summary>
    internal Browsing? Said { get; private set; }
    internal event Action? SaidChanged;
    public void Browses(Browsing? now) { if (now == Said) return; Said = now; SaidChanged?.Invoke(); }
    public Browsing? BrowsingOf(string person) => Online ? _looks.GetValueOrDefault(person) : null;
    public event Action<string>? BrowsingChanged;

    private void Look(string who, Browsing? now)
    {
        if (now == _looks.GetValueOrDefault(who)) return;
        if (now is null) _looks.Remove(who); else _looks[who] = now;
        BrowsingChanged?.Invoke(who);
    }

    private void Looks(Party? party)
    {
        foreach (var gone in _looks.Keys.Where(k => party?.Looks?.Any(l => l.Who == k) != true).ToList()) Look(gone, null);
        foreach (var l in party?.Looks ?? []) Look(l.Who, l);
    }

    /// <param name="hints">Addresses at home, whose networks are looked over too.</param>
    public ServerLink(Settings settings, Func<Task<List<string>>> hints) => (_settings, _hints) = (settings, hints);

    /// <summary>Only this address is looked at, for checks that must not find the server of whoever uses the PC.</summary>
    private static string? Only => Environment.GetEnvironmentVariable("VIBECAST_LINK");

    /// <summary>Goes to the server from last time, if there is one.</summary>
    public void Start()
    {
        if (_settings.Link is not { } link) return;
        if (Settings.Unprotect(link.ProtectedToken) is not { } token) { Forget("The sign-in to the server can no longer be read on this PC. Connect again."); return; }
        Use(new ServerClient(link.Address, link.Pin, token));
    }

    private void Use(ServerClient client)
    {
        _running?.Cancel();
        _client = client;
        _running = new CancellationTokenSource();
        _ = Run(client, _running.Token);
    }

    public void Stop() => _running?.Cancel();

    // ---- Joining and leaving ----

    /// <summary>Every server on the home network, each with a way to talk to it.</summary>
    public async Task<List<(ServerClient Client, ServerHello Hello)>> Find(CancellationToken ct)
    {
        List<string> addresses = [];
        if (Only is { } only) addresses.Add(only);
        else
        {
            var hints = await _hints();
            addresses.AddRange(await HomeNetwork.Scan(ServerClient.Port, hints, ct));
            addresses.Add($"127.0.0.1:{ServerClient.Port}"); // On this very PC.
            // It often runs beside the Plex server, whose address outside is known.
            addresses.AddRange(hints.Where(h => IPAddress.TryParse(h, out var ip) && !HomeNetwork.IsHome(ip)).Select(h => $"{h}:{ServerClient.Port}"));
        }
        var all = await Task.WhenAll(addresses.Select(a => Try(a, ct)));
        return [.. all.OfType<(ServerClient Client, ServerHello Hello)>().GroupBy(f => f.Hello.Id).Select(g => g.First())];
    }

    /// <summary>The one on this very PC.</summary>
    public static Task<(ServerClient Client, ServerHello Hello)?> Here(CancellationToken ct) => Try(Only ?? $"{ServerHere.Address}:{ServerClient.Port}", ct);

    public static async Task<(ServerClient Client, ServerHello Hello)?> Try(string address, CancellationToken ct)
    {
        var c = new ServerClient(address);
        try { return (c, await c.Hello(ct)); }
        catch (Exception e) when (IsNetwork(e)) { c.Dispose(); return null; }
    }

    /// <summary>The server let this VibeCast in, so it is the one from now on.</summary>
    public async Task Join(ServerClient client, string? code, string title, CancellationToken ct)
    {
        var token = await client.Join(Environment.MachineName, code, ct);
        await Leave(true);
        Lost = null;
        _settings.Link = new() { Address = client.Address, Pin = client.Pin!, ProtectedToken = Settings.Protect(token), Title = title };
        _settings.Save();
        Take(await client.State(ct), true); // An invitation for somebody's own VibeCast says who it is.
        await Settled;
        Use(client);
    }

    /// <summary>Leaves the server, which forgets this VibeCast if it can be told. Says why the server minds, or null when it is done.</summary>
    public async Task<string?> Leave(bool anyway = false)
    {
        if (_settings.Link is null) return null;
        if (_client is { } c)
            try { using var wait = new CancellationTokenSource(4000); await c.Leave(wait.Token); }
            catch (ServerRefused e) when (!anyway && e.Status == HttpStatusCode.Conflict) { return e.Message; }
            catch (Exception e) when (IsNetwork(e)) { }
        Forget(null);
        return null;
    }

    private void Forget(string? why)
    {
        _running?.Cancel();
        (_settings.Link, _client, _live, State, _told, Online, Lost) = (null, null, null, null, null, false, why);
        _settings.Save();
        Changed?.Invoke();
    }

    // ---- Who of this VibeCast's profiles is who there ----

    private ServerState? _told;
    private bool _settling;
    /// <summary>Done when the server knows who watches here, or could not be told.</summary>
    internal Task Settled { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Somebody else watches, or they changed their name. Until the server knows it nobody is here for it, so that nothing of one person,
    /// such as saves, ever goes to another one.
    /// </summary>
    internal void Rebind() { if (_told is { } told) Take(told); }

    /// <param name="chosen">Whoever is there was just chosen or added by hand.</param>
    private ServerState Belongs(ServerState state, bool chosen)
    {
        if (_settings.Now is not { } now || Id is not { } server) return state;
        var step = _settling ? PersonStep.None : Persons.Next(now, _settings.Viewers, state, server, chosen);
        if (step == PersonStep.Bind)
        {
            foreach (var v in _settings.Viewers.Where(v => v != now && v.PersonOn == server && v.Person == state.Me)) (v.Person, v.PersonOn) = (null, null);
            (now.Person, now.PersonOn, step) = (state.Me, server, PersonStep.None);
            _settings.Save();
        }
        var theirs = now.PersonOn == server && now.Person == state.Me;
        if (theirs && state.People.Find(p => p.Id == state.Me) is { } me)
        {
            var look = Avatar.LookOf(me.Avatar, me.Face);
            if ((me.Name, look, me.Colour) != (now.Name, Avatar.LookOf(now.Avatar, me.Face), now.Colour))
            {
                // Changed on another VibeCast of theirs, unless it was changed here.
                if (now.Edited) { if (!_settling) Settled = Settle(PersonStep.None, now); }
                else { (now.Name, now.Avatar, now.Colour) = (me.Name, look, me.Colour); _settings.Save(); }
            }
            else now.Edited = false;
        }
        if (step != PersonStep.None) Settled = Settle(step, now);
        return theirs || state.Me is null ? state : state with { Me = null, Party = null, Calls = null };
    }

    private async Task Settle(PersonStep step, Viewer now)
    {
        if (_client is not { } c) return;
        _settling = true;
        ServerState? after = null;
        try
        {
            after = step switch
            {
                PersonStep.Use => await c.Use(now.Person),
                PersonStep.Nobody => await c.Use(null),
                PersonStep.Add => await c.Add(now.Profile()),
                _ => await c.Change(now.Person!, now.Profile()),
            };
            if (step == PersonStep.Add && after.Me is { } me) (now.Person, now.PersonOn) = (me, Id);
            now.Edited = false;
        }
        catch (ServerRefused) when (step == PersonStep.None) { now.Edited = false; } // Such as a name it does not take.
        catch (Exception e) when (IsNetwork(e)) { } // Tried again with the next thing the server says.
        _settling = false;
        if (c != _client || _settings.Link is null) return;
        _settings.Save();
        if (after is not null) Take(after);
        else if (_settings.Now != now) Rebind();
    }

    /// <summary>What the server answered to a change is how things are now.</summary>
    public void Take(ServerState state) => Take(state, false);

    private void Take(ServerState state, bool chosen)
    {
        if (_told is { } last && ServerState.IsOld(state.Clock, last.Clock))
        {
#if DEBUG
            Dev.Note($"an old state, by {last.Clock - state.Clock} ms");
#endif
            return;
        }
        _told = state;
        State = state = Belongs(state, chosen);
        if (_settings.Link is { } l && (l.Title, l.Outside) != (state.Title, state.Outside)) { (l.Title, l.Outside) = (state.Title, state.Outside); _settings.Save(); }
        Changed?.Invoke();
        Looks(state.Party);
    }

    // ---- The open connection ----

    private async Task Run(ServerClient client, CancellationToken ct)
    {
        for (var tries = 0; !ct.IsCancellationRequested; tries++)
        {
            try
            {
                using var live = new LiveSocket(await client.Open(ct));
                _live = live;
                while (await live.Receive(ct) is { } message)
                {
                    if (ct.IsCancellationRequested) return;
                    if (message.State is { } state)
                    {
                        (tries, Online) = (0, true);
                        Answered(client.Address);
                        Take(state);
                    }
                    else if (message.Kind == Browsing.Kind) { if (message.Data is { } data && Browsed.Read(data) is { } b) Look(b.Who, b.Now); }
                    else Heard?.Invoke(message);
                }
            }
            catch (ServerRefused e) when (e.Status == HttpStatusCode.Unauthorized) { if (!ct.IsCancellationRequested) Forget("This VibeCast was removed from the server."); return; }
            catch (Exception e) when (IsNetwork(e)) { }
            if (ct.IsCancellationRequested) return;
            _live = null;
            if (Online) { Online = false; Changed?.Invoke(); }
            try { await Task.Delay(TimeSpan.FromSeconds(tries < 2 ? 1 : Math.Min(30, 1 << Math.Min(tries, 5))), ct); }
            catch (OperationCanceledException) { return; }
            // At home and away it answers at different ones.
            if (_settings.Link is { } link && new[] { link.Home, link.Outside, link.Address }.OfType<string>().Distinct().ToList() is { Count: > 1 } all)
                client = _client = new ServerClient(all[(all.IndexOf(client.Address) + 1) % all.Count], client.Pin, Settings.Unprotect(link.ProtectedToken));
            // It may have another address by now. Only the same certificate is the same server.
            if (tries is 4 or 20 && Only is null && await Moved(client, ct) is { } there && !ct.IsCancellationRequested)
            {
                _settings.Link!.Address = there;
                _settings.Save();
                client = _client = new ServerClient(there, client.Pin, Settings.Unprotect(_settings.Link.ProtectedToken));
            }
        }
    }

    private void Answered(string address)
    {
        if (_settings.Link is not { } l || l.Address == address && l.Home is not null) return;
        l.Address = address;
        if (IPAddress.TryParse(address.Split(':')[0], out var ip) && HomeNetwork.IsHome(ip)) l.Home = address;
        _settings.Save();
    }

    private async Task<string?> Moved(ServerClient lost, CancellationToken ct)
    {
        try
        {
            foreach (var (client, _) in await Find(ct))
                using (client) if (client.Pin == lost.Pin && client.Address != lost.Address) return client.Address;
        }
        catch (Exception e) when (IsNetwork(e) || e is System.Net.NetworkInformation.NetworkInformationException) { }
        return null;
    }

    /// <summary>Sends without waiting. Nothing is kept for later while the server is away.</summary>
    public async void Say(Live message) => await Send(message);

    /// <summary>The same, and whether it has gone out.</summary>
    internal async Task<bool> Send(Live message)
    {
        if (_live is not { } live) return false;
        try { await live.Send(message); return true; }
        catch (Exception e) when (IsNetwork(e)) { return false; }
    }

    /// <summary>Asks the server and says what was wrong, or null when it was done.</summary>
    /// <param name="chosen">It says who watches here.</param>
    public async Task<string?> Ask(Func<ServerClient, Task<ServerState>> what, bool chosen = false)
    {
        if (_client is not { } c) return "This VibeCast is not connected to a server.";
        if (chosen) { await Settled; _settling = true; } // What it pushes meanwhile is about the same change.
        try { var after = await what(c); if (chosen) _settling = false; Take(after, chosen); return null; }
        catch (ServerRefused e) { return e.Message; }
        catch (Exception e) when (IsNetwork(e)) { return "The server isn't responding. Check that it's on."; }
        finally { if (chosen) _settling = false; }
    }

    private ServerClient Now => _client ?? throw new HttpRequestException("There is no server");
    Task<T> IServer.Ask<T>(HttpMethod how, string path, object? body, CancellationToken ct) => Now.Send<T>(how, path, body, ct);
    Task<Stream> IServer.Read(string path, long from, long? count, CancellationToken ct) => Now.Read(path, from, count, ct);
    Task IServer.Write(string path, Stream from, CancellationToken ct) => Now.Write(path, from, ct);
    Task<WebSocket> IServer.Open(string path, CancellationToken ct) => Now.Open(path, ct);

    public static bool IsNetwork(Exception e) => Errors.IsNetwork(e) || e is ServerRefused or WebSocketException or ObjectDisposedException or InvalidOperationException;

#if DEBUG
    /// <summary>For looking at pages without a server: takes a message as if one had sent it.</summary>
    internal void Pretend(Live message)
    {
        Online = true;
        if (message.State is { } s) Take(s);
        else if (message.Kind == Browsing.Kind && message.Data is { } data && Browsed.Read(data) is { } b) Look(b.Who, b.Now);
        else Heard?.Invoke(message);
    }
    internal string Describe() => $"link closed={State?.Closed ?? "no"} login={string.Join(",", State?.Login?.Mine.Select(m => m.Service) ?? [])} joined={Joined} online={Online} me={Me?.Name ?? "nobody"} level={Me?.Level} may={May} people={string.Join(",", State?.People.Select(p => p.Name + (p.Online ? "+" : "-") + p.Level) ?? [])} lost={Lost}";
#endif
}
