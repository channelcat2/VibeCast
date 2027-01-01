using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>
/// Talks to a VibeCast server. The connection is encrypted, and only goes to the certificate that was seen when this VibeCast was let in,
/// which is the only place the token is sent to.
/// </summary>
public sealed class ServerClient : IDisposable
{
    public const int Port = 30053, Api = 1;
    public const string Name = "vibecast-server";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private readonly HttpClient _http;
    private readonly Lock _trust = new();
    private string? _token;

    /// <summary>Such as 192.168.1.20:30053.</summary>
    public string Address { get; }
    /// <summary>The SHA-256 of its certificate. Taken from the first answer when it was not known yet.</summary>
    public string? Pin { get; private set; }

    /// <summary>Tests set more, because everything of theirs runs on one PC at the same time.</summary>
    public static TimeSpan ConnectsWithin { get; set; } = TimeSpan.FromSeconds(4);

    public ServerClient(string address, string? pin = null, string? token = null)
    {
        (Address, Pin, _token) = (address, pin, token);
        _http = new HttpClient(new SocketsHttpHandler
        {
            ConnectTimeout = ConnectsWithin, PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            SslOptions = { RemoteCertificateValidationCallback = (_, c, _, _) => Trust(c) },
        }) { BaseAddress = new Uri($"https://{address}/"), Timeout = Timeout.InfiniteTimeSpan };
    }

    private bool Trust(X509Certificate? certificate)
    {
        if (certificate is null) return false;
        var seen = Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA256));
        lock (_trust) return (Pin ??= seen) == seen;
    }

    private HttpRequestMessage Ask(HttpMethod how, string path, HttpContent? body)
    {
        var r = new HttpRequestMessage(how, path) { Content = body };
        if (_token is not null) r.Headers.Authorization = new("Bearer", _token);
        return r;
    }

    /// <summary>Asks for something. What the server refuses comes as a <see cref="ServerRefused"/> with its reason.</summary>
    public async Task<T> Send<T>(HttpMethod how, string path, object? body = null, CancellationToken ct = default, int seconds = 20)
    {
        using var ask = Ask(how, path, body is null ? null : JsonContent.Create(body, body.GetType(), options: Json));
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var res = await _http.SendAsync(ask, wait.Token).ConfigureAwait(false);
        await Check(res, wait.Token).ConfigureAwait(false);
        return await res.Content.ReadFromJsonAsync<T>(Json, wait.Token).ConfigureAwait(false) ?? throw new HttpRequestException("Empty answer");
    }

    /// <summary>A file, or a part of it, as it arrives.</summary>
    /// <param name="count">How many bytes, or null for all that follow.</param>
    public async Task<Stream> Read(string path, long from = 0, long? count = null, CancellationToken ct = default)
    {
        using var ask = Ask(HttpMethod.Get, path, null);
        if (from > 0 || count is not null) ask.Headers.Range = new(from, count is { } n ? from + n - 1 : null);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(20));
        var res = await _http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, wait.Token).ConfigureAwait(false);
        try
        {
            await Check(res, wait.Token).ConfigureAwait(false);
            if (from > 0 && res.StatusCode != HttpStatusCode.PartialContent) throw new HttpRequestException("The server couldn't resume the upload");
            return await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        }
        catch { res.Dispose(); throw; }
    }

    /// <summary>Sends a file, from where the stream stands. Its length has to be known.</summary>
    public async Task Write(string path, Stream from, CancellationToken ct = default)
    {
        using var ask = Ask(HttpMethod.Put, path, new StreamContent(from, 1 << 17) { Headers = { ContentLength = from.Length - from.Position } });
        using var res = await _http.SendAsync(ask, ct).ConfigureAwait(false);
        await Check(res, ct).ConfigureAwait(false);
    }

    private static async Task Check(HttpResponseMessage res, CancellationToken ct)
    {
        if (res.IsSuccessStatusCode) return;
        string? why = null;
        try { why = (await res.Content.ReadFromJsonAsync<Refusal>(Json, ct).ConfigureAwait(false))?.Error; }
        catch (Exception e) when (e is JsonException or NotSupportedException or HttpRequestException) { }
        throw new ServerRefused(res.StatusCode, why ?? $"The server answered {(int)res.StatusCode}.");
    }

    /// <summary>Checks that a VibeCast server is there.</summary>
    public async Task<ServerHello> Hello(CancellationToken ct = default) =>
        await Send<ServerHello>(HttpMethod.Get, "v1/hello", null, ct).ConfigureAwait(false) is { Name: Name } h ? h : throw new HttpRequestException("That isn't a VibeCast server");

    /// <summary>Asks to be let in, with the code that another VibeCast or the server itself shows. Without one only an older server lets in the very first. Gives the token to keep.</summary>
    public async Task<string> Join(string device, string? code, CancellationToken ct = default)
    {
        if (Pin is null) await Hello(ct).ConfigureAwait(false);
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var key = code is null ? null : await Task.Run(() => ServerCode.Key(code, Pin!, nonce), ct).ConfigureAwait(false);
        var answer = await Send<JoinAnswer>(HttpMethod.Post, "v1/join", new JoinAsk(device, nonce, key is null ? null : ServerCode.Proof(key, false)), ct).ConfigureAwait(false);
        if (key is not null && !ServerCode.Same(answer.Proof, ServerCode.Proof(key, true))) throw new ServerRefused(HttpStatusCode.Forbidden, "This is not the server that gave the code.");
        return _token = answer.Token;
    }

    public Task<ServerState> State(CancellationToken ct = default) => Send<ServerState>(HttpMethod.Get, "v1/state", null, ct);
    public Task<Invite> Invite(CancellationToken ct = default) => Send<Invite>(HttpMethod.Post, "v1/invite", null, ct);
    public Task<Invite> Invite(InviteAsk ask, CancellationToken ct = default) => Send<Invite>(HttpMethod.Post, "v1/invite", ask, ct);
    /// <summary>The invitations nobody has used yet.</summary>
    public Task<List<Invite>> Invites(CancellationToken ct = default) => Send<List<Invite>>(HttpMethod.Get, "v1/invites", null, ct);
    public Task<List<Invite>> TakeBack(string invite, CancellationToken ct = default) => Send<List<Invite>>(HttpMethod.Delete, $"v1/invites/{Uri.EscapeDataString(invite)}", null, ct);
    /// <summary>What admins see.</summary>
    public Task<ServerAdmin> Admin(CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Get, "v1/admin", null, ct);
    /// <summary>Gives the server its name for phones, or takes it away with null.</summary>
    public Task<ServerAdmin> WebName(WebNameAsk? ask, CancellationToken ct = default) => Send<ServerAdmin>(ask is null ? HttpMethod.Delete : HttpMethod.Put, "v1/web-name", ask, ct);
    /// <summary>Only the owner decides whether other houses reach it.</summary>
    public Task<ServerAdmin> Remote(bool on, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Put, "v1/remote", new RemoteAsk(on), ct);
    /// <summary>Looks whether they really do. Takes some seconds.</summary>
    public Task<ServerReach> Reach(CancellationToken ct = default) => Send<ServerReach>(HttpMethod.Get, "v1/remote", null, ct, 45);
    public Task<ServerState> Set(ServerOptions options, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, "v1/admin", options, ct);
    public Task<ServerState> SetLevel(string person, Level level, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, $"v1/people/{Uri.EscapeDataString(person)}/level", new LevelAsk(level), ct);
    /// <summary>Lets another VibeCast in no more.</summary>
    public Task<ServerState> Disconnect(string device, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Delete, $"v1/devices/{Uri.EscapeDataString(device)}", null, ct);
    public Task<ServerState> Party(PartyAsk ask, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Post, "v1/party", ask, ct);
    /// <summary>The code with which a phone joins the party. Without a party, one starts.</summary>
    public Task<PhonePass> Phone(bool guest, CancellationToken ct = default) => Send<PhonePass>(HttpMethod.Post, "v1/party/phone", new PhoneAsk(guest), ct);
    public Task<Message> Say(MessageAsk ask, CancellationToken ct = default) => Send<Message>(HttpMethod.Post, "v1/messages", ask, ct);
    /// <summary>What was written with somebody, or in the party with null.</summary>
    public Task<List<Message>> Messages(string? with, CancellationToken ct = default) => Send<List<Message>>(HttpMethod.Get, "v1/messages" + (with is null ? "" : "?with=" + Uri.EscapeDataString(with)), null, ct);
    // ---- Friends, and what somebody decides about others ----

    public Task<ServerState> SetSocial(SocialPrefs prefs, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, "v1/social", prefs, ct);
    /// <summary>Asks somebody to be friends, or says yes when they have asked.</summary>
    public Task<ServerState> Befriend(string person, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, $"v1/friends/{Uri.EscapeDataString(person)}", null, ct);
    /// <summary>They are no friends any more. It is also a no to somebody who asked, and takes back what was asked.</summary>
    public Task<ServerState> Unfriend(string person, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Delete, $"v1/friends/{Uri.EscapeDataString(person)}", null, ct);
    public Task<ServerState> Block(string person, bool on, CancellationToken ct = default) => Send<ServerState>(on ? HttpMethod.Put : HttpMethod.Delete, $"v1/blocks/{Uri.EscapeDataString(person)}", null, ct);
    /// <summary>Gives the recommendations that wait, the newest first.</summary>
    public Task<List<Recommendation>> Recommended(CancellationToken ct = default) => Send<List<Recommendation>>(HttpMethod.Get, "v1/recommendations", null, ct);
    /// <summary>Gives the people it has reached.</summary>
    public Task<List<string>> Recommend(RecommendAsk ask, CancellationToken ct = default) => Send<List<string>>(HttpMethod.Post, "v1/recommendations", ask, ct);
    public Task<List<Recommendation>> Dismiss(string recommendation, CancellationToken ct = default) => Send<List<Recommendation>>(HttpMethod.Delete, $"v1/recommendations/{Uri.EscapeDataString(recommendation)}", null, ct);

    // ---- Groups, permissions and signing in ----

    public Task<ServerAdmin> AddGroup(string name, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Post, "v1/groups", new GroupAsk(name), ct);
    public Task<ServerAdmin> RenameGroup(string group, string name, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Put, $"v1/groups/{Uri.EscapeDataString(group)}", new GroupAsk(name), ct);
    public Task<ServerAdmin> DeleteGroup(string group, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Delete, $"v1/groups/{Uri.EscapeDataString(group)}", null, ct);
    public Task<ServerAdmin> Allow(string group, string permission, bool on, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Put, $"v1/groups/{Uri.EscapeDataString(group)}/permissions", new PermissionAsk(permission, on), ct);
    /// <summary>What a group may do is as at first again.</summary>
    public Task<ServerAdmin> ResetGroup(string group, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Delete, $"v1/groups/{Uri.EscapeDataString(group)}/permissions", null, ct);
    public Task<ServerState> SetGroups(string person, List<string> groups, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, $"v1/people/{Uri.EscapeDataString(person)}/groups", new GroupsAsk(groups), ct);
    public Task<ServerAdmin> PartyGuests(bool on, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Put, "v1/party-guests", new SwitchAsk(on), ct);
    public Task<ServerAdmin> AddPermissions(string plugin, PluginPermissions all, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Put, $"v1/permissions/{Uri.EscapeDataString(plugin)}", all, ct);
    public Task<ServerAdmin> SetLogin(LoginRules rules, CancellationToken ct = default) => Send<ServerAdmin>(HttpMethod.Put, "v1/login-rules", rules, ct);
    /// <summary>Begins to sign in. The page to open is made from this with <see cref="Logins"/>.</summary>
    public Task<LoginStart> BeginLogin(string service, bool phone, CancellationToken ct = default) => Send<LoginStart>(HttpMethod.Post, "v1/login", new LoginAsk(service, phone), ct);
    /// <summary>Brings what the service gave in the browser, or the number that was chosen for a phone.</summary>
    public Task<ServerState> FinishLogin(string id, string? proof, int? number = null, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Post, $"v1/login/{Uri.EscapeDataString(id)}", new LoginProof(proof, number), ct, 45);
    /// <summary>Whether a phone has signed in already.</summary>
    public Task<LoginWait> WaitLogin(string id, CancellationToken ct = default) => Send<LoginWait>(HttpMethod.Get, $"v1/login/{Uri.EscapeDataString(id)}", null, ct);
    public Task<ServerState> SignOut(string service, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Delete, $"v1/login/{Uri.EscapeDataString(service)}", null, ct);

    // ---- What the owner shares, see Connects ----

    /// <summary>Asks for a share of the owner's Plex. They see this name.</summary>
    public Task<ServerState> AskPlex(string account, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, "v1/connect/plex", new PlexAsk(account), ct);
    /// <summary>Asks for what a plugin of the owner offers. The credential comes closed with this key.</summary>
    public Task<ServerState> AskAccess(string kind, string key, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, $"v1/connect/{Uri.EscapeDataString(kind)}", new AccessAsk(key), ct);
    /// <summary>They don't want it any more.</summary>
    public Task<ServerState> GiveUp(string kind, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Delete, $"v1/connect/{Uri.EscapeDataString(kind)}", null, ct);
    /// <summary>Only once, and only for this VibeCast.</summary>
    public Task<SealedPass> TakePass(string kind, CancellationToken ct = default) => Send<SealedPass>(HttpMethod.Post, $"v1/connect/{Uri.EscapeDataString(kind)}/pass", null, ct);
    public Task<ConnectAdmin> Connected(CancellationToken ct = default) => Send<ConnectAdmin>(HttpMethod.Get, "v1/connect", null, ct);
    public Task<ConnectAdmin> SharePlex(PlexOffer offer, CancellationToken ct = default) => Send<ConnectAdmin>(HttpMethod.Put, "v1/connect/offer/plex", offer, ct);
    public Task<ConnectAdmin> ShareAccess(string kind, AccessShare share, CancellationToken ct = default) => Send<ConnectAdmin>(HttpMethod.Put, $"v1/connect/offer/{Uri.EscapeDataString(kind)}", share, ct);
    /// <summary>Takes it from one person, whatever their groups say, or lets them have it again.</summary>
    public Task<ConnectAdmin> LetHave(string person, string kind, bool on, CancellationToken ct = default) => Send<ConnectAdmin>(HttpMethod.Put, $"v1/connect/people/{Uri.EscapeDataString(person)}/{Uri.EscapeDataString(kind)}", new SwitchAsk(on), ct);
    public Task<List<ConnectJob>> Work(WorkAsk ask, CancellationToken ct = default) => Send<List<ConnectJob>>(HttpMethod.Post, "v1/connect/work", ask, ct);
    /// <summary>Gives whether it is still wanted.</summary>
    public Task<SwitchAsk> Worked(string job, ConnectDone how, CancellationToken ct = default) => Send<SwitchAsk>(HttpMethod.Put, $"v1/connect/work/{Uri.EscapeDataString(job)}", how, ct);

    /// <summary>Says which person uses this VibeCast.</summary>
    public Task<ServerState> Use(string? person, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, "v1/use", new UseAsk(person), ct);
    /// <summary>Adds a person, who then uses this VibeCast.</summary>
    public Task<ServerState> Add(Profile who, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Post, "v1/people", who, ct);
    public Task<ServerState> Change(string person, Profile who, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Put, $"v1/people/{Uri.EscapeDataString(person)}", who, ct);
    public Task<ServerState> Remove(string person, CancellationToken ct = default) => Send<ServerState>(HttpMethod.Delete, $"v1/people/{Uri.EscapeDataString(person)}", null, ct);
    /// <summary>The server forgets this VibeCast.</summary>
    public Task<ServerState> Leave(CancellationToken ct = default) => Send<ServerState>(HttpMethod.Delete, "v1/device", null, ct);

    /// <summary>Opens the connection that everything arrives on as it happens.</summary>
    public Task<WebSocket> Open(CancellationToken ct = default) => Open("v1/live", ct);
    public async Task<WebSocket> Open(string path, CancellationToken ct = default)
    {
        var s = new ClientWebSocket();
        try
        {
            s.Options.RemoteCertificateValidationCallback = (_, c, _, _) => Trust(c);
            s.Options.SetRequestHeader("Authorization", "Bearer " + _token);
            s.Options.KeepAliveInterval = s.Options.KeepAliveTimeout = TimeSpan.FromSeconds(15);
            s.Options.CollectHttpResponseDetails = true;
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(8000);
            await s.ConnectAsync(new Uri($"wss://{Address}/{path}"), wait.Token).ConfigureAwait(false);
            return s;
        }
        catch (WebSocketException) when (s.HttpStatusCode == HttpStatusCode.Unauthorized) { s.Dispose(); throw new ServerRefused(HttpStatusCode.Unauthorized, "This VibeCast was removed from the server."); }
        catch { s.Dispose(); throw; }
    }

    public void Dispose() => _http.Dispose();
}

public sealed class ServerRefused(HttpStatusCode status, string why) : Exception(why)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>Whole messages over a connection, on both sides. Only one is sent at a time.</summary>
public sealed class LiveSocket(WebSocket socket) : IDisposable
{
    private const int Most = 1 << 20;
    private readonly SemaphoreSlim _sending = new(1);

    public async Task Send(Live message, CancellationToken ct = default)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, ServerClient.Json);
        await _sending.WaitAsync(ct).ConfigureAwait(false);
        try { if (socket.State == WebSocketState.Open) await socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct).ConfigureAwait(false); }
        finally { _sending.Release(); }
    }

    /// <summary>The next message, or null when the other side has closed.</summary>
    public async Task<Live?> Receive(CancellationToken ct = default)
    {
        var (buffer, all) = (new byte[8192], new MemoryStream());
        while (true)
        {
            var got = await socket.ReceiveAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close) return null;
            all.Write(buffer, 0, got.Count);
            if (all.Length > Most) throw new IOException("The message is too long");
            if (got.EndOfMessage) return JsonSerializer.Deserialize<Live>(all.GetBuffer().AsSpan(0, (int)all.Length), ServerClient.Json);
        }
    }

    public async Task Close()
    {
        try { using var wait = new CancellationTokenSource(1000); await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, wait.Token).ConfigureAwait(false); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
    }

    public void Dispose() => socket.Dispose();
}
