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
}

/// <summary>
/// The connection to a VibeCast server, while there is one. It is kept open, comes back by itself, and follows a server that got a new address.
/// Everything that is only there with a server asks here. All of it happens on the window's thread.
/// </summary>
public sealed class ServerLink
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
    public string Title => State?.Title ?? _settings.Link?.Title ?? "";
    /// <summary>Why it left the server by itself, until somebody joins one again.</summary>
    public string? Lost { get; private set; }
    /// <summary>For asking the server something. Null without one.</summary>
    public ServerClient? Client => _client;

    /// <summary>The people, the connection or the server itself changed.</summary>
    public event Action? Changed;
    /// <summary>A message arrived that is not about the people.</summary>
    public event Action<Live>? Heard;

    /// <param name="hints">Addresses at home, whose networks are looked over too.</param>
    public ServerLink(Settings settings, Func<Task<List<string>>> hints) => (_settings, _hints) = (settings, hints);

    /// <summary>Only this address is looked at, for checks that must not find the server of whoever uses the PC.</summary>
    private static string? Only => Environment.GetEnvironmentVariable("VIBECAST_LINK");

    /// <summary>Goes to the server from last time, if there is one.</summary>
    public void Start()
    {
        if (_settings.Link is not { } link) return;
        if (Settings.Unprotect(link.ProtectedToken) is not { } token) { Forget("The sign-in to the server can't be read on this PC any more. Connect again."); return; }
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
        var addresses = Only is { } only ? [only] : await HomeNetwork.Scan(ServerClient.Port, await _hints(), ct);
        if (Only is null) addresses.Add($"127.0.0.1:{ServerClient.Port}"); // On this very PC.
        var all = await Task.WhenAll(addresses.Select(a => Try(a, ct)));
        return [.. all.OfType<(ServerClient Client, ServerHello Hello)>().GroupBy(f => f.Hello.Id).Select(g => g.First())];
    }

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
        await Leave();
        Lost = null;
        _settings.Link = new() { Address = client.Address, Pin = client.Pin!, ProtectedToken = Settings.Protect(token), Title = title };
        _settings.Save();
        Take(await client.State(ct));
        Use(client);
    }

    /// <summary>Leaves the server, which forgets this VibeCast if it can be told.</summary>
    public async Task Leave()
    {
        if (_settings.Link is null) return;
        if (_client is { } c)
            try { using var wait = new CancellationTokenSource(4000); await c.Leave(wait.Token); }
            catch (Exception e) when (IsNetwork(e)) { }
        Forget(null);
    }

    private void Forget(string? why)
    {
        _running?.Cancel();
        (_settings.Link, _client, _live, State, Online, Lost) = (null, null, null, null, false, why);
        _settings.Save();
        Changed?.Invoke();
    }

    /// <summary>What the server answered to a change is how things are now.</summary>
    public void Take(ServerState state)
    {
        State = state;
        if (_settings.Link is { } l && l.Title != state.Title) { l.Title = state.Title; _settings.Save(); }
        Changed?.Invoke();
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
                        Take(state);
                    }
                    else Heard?.Invoke(message);
                }
            }
            catch (ServerRefused e) when (e.Status == HttpStatusCode.Unauthorized) { if (!ct.IsCancellationRequested) Forget("This VibeCast was removed from the server."); return; }
            catch (Exception e) when (IsNetwork(e)) { }
            if (ct.IsCancellationRequested) return;
            _live = null;
            if (Online) { Online = false; Changed?.Invoke(); }
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 1 << Math.Min(tries, 5))), ct); }
            catch (OperationCanceledException) { return; }
            // It may have another address by now. Only the same certificate is the same server.
            if (tries is 3 or 20 && Only is null && await Moved(client, ct) is { } there && !ct.IsCancellationRequested)
            {
                _settings.Link!.Address = there;
                _settings.Save();
                client = _client = new ServerClient(there, client.Pin, Settings.Unprotect(_settings.Link.ProtectedToken));
            }
        }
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
    public async void Say(Live message)
    {
        if (_live is not { } live) return;
        try { await live.Send(message); }
        catch (Exception e) when (IsNetwork(e)) { }
    }

    /// <summary>Asks the server and says what was wrong, or null when it was done.</summary>
    public async Task<string?> Ask(Func<ServerClient, Task<ServerState>> what)
    {
        if (_client is not { } c) return "This VibeCast is not connected to a server.";
        try { Take(await what(c)); return null; }
        catch (ServerRefused e) { return e.Message; }
        catch (Exception e) when (IsNetwork(e)) { return "The server does not answer. Check that it is on."; }
    }

    public static bool IsNetwork(Exception e) => Errors.IsNetwork(e) || e is ServerRefused or WebSocketException or ObjectDisposedException or InvalidOperationException;

#if DEBUG
    internal string Describe() => $"link joined={Joined} online={Online} me={Me?.Name ?? "nobody"} people={string.Join(",", State?.People.Select(p => p.Name + (p.Online ? "+" : "-")) ?? [])} lost={Lost}";
#endif
}
