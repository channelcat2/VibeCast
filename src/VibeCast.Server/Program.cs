using System.Net.Security;
using System.Security.Cryptography;
using VibeCast.Core;
using VibeCast.Server;

// VIBECAST_SERVER_DATA is where everything is kept, VIBECAST_SERVER_PORT the port, and VIBECAST_SERVER_NAME what people see.
// VIBECAST_SERVER_GAMES is the folder with the games, "games" beside the rest without it.
// VIBECAST_SERVER_UPDATE is the folder new versions are put in, and VIBECAST_SERVER_RELEASES where to look for them instead of GitHub, see Updater. Only the home network is answered.
// VIBECAST_SERVER_ANYWHERE=1 lifts that from the first start on, for a server that people in other houses reach. Later the owner decides it in VibeCast.
// VIBECAST_SERVER_ADDRESS is its name on the internet, if it has one.
// VIBECAST_SERVER_LOCAL=1 answers this computer alone, as Debug builds do without it: else Windows asks about the firewall for each copy. 0 answers others.
string? Env(string name) => Environment.GetEnvironmentVariable("VIBECAST_SERVER_" + name) is { Length: > 0 } v ? v : null;
int Stop(string why) { Console.WriteLine($"The VibeCast server can't start. {why}"); return 1; }
if (OperatingSystem.IsWindows() && Setup.Asked(args) is { } asked) return asked;
var service = OperatingSystem.IsWindows() && args is ["service"];
if (service && OperatingSystem.IsWindows()) Setup.Settle();
// "invite" in the program for Windows means the service there.
var data = Path.GetFullPath(Env("DATA") ?? (OperatingSystem.IsWindows() && args is ["invite", ..] ? Setup.Kept : null) ?? "data");
if (!int.TryParse(Env("PORT") ?? ServerClient.Port.ToString(), out var port) || port is < 1 or > 65535) return Stop($"VIBECAST_SERVER_PORT has to be a number from 1 to 65535, and not \"{Env("PORT")}\".");
try
{
    Directory.CreateDirectory(data);
    using var probe = new FileStream(Path.Combine(data, ".probe"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Stop($"It has to be able to write into its data folder, {data}. {e.Message}"); }
var named = ServerText.Clean(Env("NAME"), 40) ?? "VibeCast server";
#if DEBUG
var local = Env("LOCAL") != "0";
#else
var local = Env("LOCAL") == "1";
#endif

if (args is ["invite", ..]) return await Desk.Invite(data, port, args.ElementAtOrDefault(1) ?? "member");
// Else it watches the folder it was started in, with all below, for settings that it has none of. A file renamed there ended the program.
var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, Args = ["--hostBuilder:reloadConfigOnChange=false"] });
builder.Logging.SetMinimumLevel(LogLevel.Warning);
// Why it couldn't start is said below, in fewer words.
builder.Logging.AddFilter((of, level) => level >= LogLevel.Warning && !(level >= LogLevel.Error && of is "Microsoft.AspNetCore.Server.Kestrel" or "Microsoft.Extensions.Hosting.Internal.Host"));
if (service && OperatingSystem.IsWindows()) Setup.Host(builder.Services);
var certificate = Certificate.Load(data);
WebName? web = null;
builder.WebHost.UseKestrelHttpsConfiguration().ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = 1 << 20;
    k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
    (k.Limits.MaxConcurrentConnections, k.Limits.MaxConcurrentUpgradedConnections) = (500, 200);
    // Phones that come by the name get the certificate they trust, and everybody else the one that VibeCasts know.
    var own = SslStreamCertificateContext.Create(certificate, null, offline: true);
    void Https(Microsoft.AspNetCore.Server.Kestrel.Core.ListenOptions l) => l.UseHttps(new Microsoft.AspNetCore.Server.Kestrel.Https.TlsHandshakeCallbackOptions
    {
        OnConnection = c => ValueTask.FromResult(new SslServerAuthenticationOptions { ServerCertificateContext = web?.For(c.ClientHelloInfo.ServerName) ?? own }),
    });
    if (local) k.ListenLocalhost(port, Https); else k.ListenAnyIP(port, Https);
});
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);
var app = builder.Build();

var store = new Store(data);
var anywhere = store.Remote ?? Env("ANYWHERE") == "1";
string Title() => store.Options.Title ?? named;
Hub? hub = null;
var outside = new Outside(Env("ADDRESS"), port, () => hub?.Tell());
// The port as the internet sees it.
int Outer() => outside.Text?.Split(':') is [_, var p] && int.TryParse(p, out var n) ? n : port;
web = new WebName(data, () => outside.Now, (host, print, stop) => WebName.Meets(host, Outer(), print, stop));
var door = new Door(store, Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA256)), data, () => anywhere, outside.Look);
var reach = new Reach(outside.Look, () => outside.Text, Outer, (host, at, stop) => WebName.Meets(host, at, certificate.Thumbprint, stop));
var parties = new Parties(data) { Blocks = store.Blocks };
var tips = new Tips(data);
var logins = new LoginDesk(store.Id, Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA256)));
var relay = new Relay(parties.Plays);
var screens = new Relay(parties.Sees, parties.Shows);
var connections = new Connections(data, store, d => hub?.Here(d) == true);
hub = new Hub(store, parties, tips, Title, () => anywhere ? outside.Text : null, connections);
var games = new Games(Env("GAMES") ?? Path.Combine(data, "games"), data, () => hub.All(new Live("games")));
var saves = new Saves(data);
var shares = new NamedStore(data);
var pictures = new Pictures(data);
var console = "";

app.UseWebSockets(new() { KeepAliveInterval = TimeSpan.FromSeconds(15), KeepAliveTimeout = TimeSpan.FromSeconds(15) });
app.Use(async (c, next) =>
{
    if (!anywhere && (c.Connection.RemoteIpAddress is not { } from || !HomeNetwork.IsHome(from))) { c.Abort(); return; }
    // What anybody may send is small. It is read before the addresses below look at it, so the limit is set here.
    if ((c.Request.Path.Value == "/v1/join" || c.Request.Path.StartsWithSegments(PhonePass.Path)) && c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = PhonePage.MostBody;
    if (HttpMethods.IsGet(c.Request.Method) && c.Request.Path.Value == "/") { await next(); return; }
    // Phones have codes of their own, which are good for nothing else here.
    if (c.Request.Path.Value is "/v1/hello" or "/v1/join" || c.Request.Path.StartsWithSegments(PhonePass.Path)) { await next(); return; }
    var token = c.Request.Headers.Authorization.ToString() is ['B', 'e', 'a', 'r', 'e', 'r', ' ', .. var t] ? t : null;
    if (token is not null && c.Request.Path.Value == "/v1/invite" && console.Length > 0 && Desk.Is(c, token, console)) { await next(); return; }
    if (token is null || store.Of(token) is not { } device)
    {
        c.Response.StatusCode = 401;
        await c.Response.WriteAsJsonAsync(new Refusal("This VibeCast is not connected to the server."));
        return;
    }
    c.Items["device"] = device.Id;
    // An address counts in capitals too, so it is looked at without them.
    // Groups and signing in: whoever can't use the server gets no further than what leads out of that. What plugins cover is checked here too, for all below it.
    var path = c.Request.Path;
    var why = Always(c) ? null : store.Closed(device.Id) ?? (path.Value?.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries) is ["v1", var area, ..] && store.Lacks(device.Id, area) is { } lacks ? $"Your group doesn't have the permission \"{lacks}\" on this server." : null);
    if (why is not null)
    {
        c.Response.StatusCode = 403;
        c.Response.Headers.Connection = "close"; // What is still on its way is not read.
        await c.Response.WriteAsJsonAsync(new Refusal(why));
        return;
    }
    await next();
});

static bool Always(HttpContext c) => c.Request.Path.Value is "/v1/state" or "/v1/live" or "/v1/use" or "/v1/people" or "/v1/device" || c.Request.Path.StartsWithSegments("/v1/login");
const string NoWord = "They aren't taking messages from you right now.";
const string nobody = "Choose a profile first in Settings > VibeCast > Server.";
static string Me(HttpContext c) => (string)c.Items["device"]!;
static IResult No(int status, string why) => Results.Json(new Refusal(why), statusCode: status);
// Whoever lost a permission just now loses what they were doing with it.
void Check_()
{
    var devices = store.Devices;
    bool May(string person, Func<string, bool> may) => devices.Where(d => d.Person == person).ToList() is not { Count: > 0 } theirs || theirs.Exists(d => may(d.Id));
    door.Check(p => store.Can(p, Permissions.Invite));
    parties.Check(p => May(p, d => store.Closed(d) is null), p => store.PartyGuests && May(p, d => store.Has(d, Permissions.PartyGuests)));
}
IResult Done(HttpContext c) { Check_(); relay.Check(); screens.Check(); hub.Tell(); return Results.Json(hub.State(Me(c))); }
static Profile? Check(Profile who) =>
    ServerText.Clean(who.Name, ServerText.NameLength) is { } name && who.Face is { Length: > 0 and <= 20 } && who.Face.All(char.IsAsciiLetterLower) && who.Colour is >= 0 and < 32 && Profile.Fits(who.Avatar) ? who with { Name = name } : null;

app.MapGet("/v1/hello", () => new ServerHello(ServerClient.Name, ServerClient.Api, store.Id, Title(), true) { Open = anywhere, Setup = !store.Owned, Now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
app.MapGet("/", (HttpContext c) => FrontPage.Show(c, store.Owned));
app.MapPost("/v1/join", async (HttpContext c, JoinAsk ask) => await door.Join(ask, c.Connection.RemoteIpAddress ?? System.Net.IPAddress.None) is var (answer, why) && answer is not null ? Results.Json(answer) : No(403, why!));
app.MapGet("/v1/state", (HttpContext c) => hub.State(Me(c)));
app.MapPost("/v1/invite", async (HttpContext c) =>
{
    var ask = c.Request.HasJsonContentType() ? await c.Request.ReadFromJsonAsync<InviteAsk>(c.RequestAborted) : null;
    ask ??= new(Level.Member);
    if (store.Owner is not { } owner)
        // Only at the computer of the server.
        return !c.Items.ContainsKey("device") && await door.First(true) is { } setup ? Results.Json(new Invite(setup, 0) { Level = Level.Owner }) : No(409, "Nobody owns this server yet. The owner has to connect first.");
    var (by, whose, groups) = (default(string), default(string), store.Custom(ask.Groups));
    // Whoever is at the computer of the server may do as its owner does, and lets the owner back in.
    if (!c.Items.ContainsKey("device"))
    {
        if (ask.Mine) whose = owner.Id;
        else if (!Levels.Given.Contains(ask.Level)) return No(400, "That role can't be assigned.");
    }
    else
    {
        if (store.User(Me(c)) is not { } me) return No(403, nobody);
        by = me.Id;
        if (ask.Mine) whose = me.Id;
        else if (!store.May(Me(c)).Invite) return No(403, "Only admins can invite people to this server.");
        else if (!Levels.Given.Contains(ask.Level) || ask.Level > Max(Levels.Most(me.Level), Level.Guest)) return No(403, me.Level < Level.Member ? "You can only invite guests." : "Only the server owner can appoint admins.");
        else if (groups.Count > 0 && me.Level < Level.Admin) return No(403, "Only admins can choose groups.");
    }
    return await door.Invite(by, ask.Level, whose, groups) is { } made ? Results.Json(made) : No(409, "There are too many pending invitations. Cancel some first.");
});
static Level Max(Level a, Level b) => a > b ? a : b;
app.MapGet("/v1/invites", (HttpContext c) => store.User(Me(c)) is { } me ? Results.Json(door.Seen(me)) : No(403, nobody));
app.MapDelete("/v1/invites/{id}", (HttpContext c, string id) =>
{
    if (store.User(Me(c)) is not { } me) return No(403, nobody);
    door.TakeBack(id, me);
    return Results.Json(door.Seen(me));
});
app.MapPut("/v1/use", (HttpContext c, UseAsk ask) => store.Use(Me(c), ask.Person) ? Done(c)
    : No(403, "This device can't use that profile. Its owner can connect it in Settings > VibeCast > Server > Invite people > Your other device."));
app.MapPost("/v1/people", (HttpContext c, Profile who) =>
{
    if (Check(who) is not { } good) return No(400, "That name can't be used.");
    if (!store.May(Me(c)).AddPerson) return No(403, "A guest's device can only have one profile.");
    if (store.Add(Me(c), good) is null) return No(409, "The server is full.");
    if (store.Owned) _ = door.First(); // The setup code has done its work.
    return Done(c);
});
app.MapPut("/v1/people/{id}", (HttpContext c, string id, Profile who) =>
{
    if (store.Device(Me(c))?.Person != id) return No(403, "You can only change your own profile.");
    return Check(who) is not { } good ? No(400, "That name can't be used.") : store.Change(id, good) ? Done(c) : No(404, "That person is no longer on the server.");
});
// What is in the way of managing somebody, or null. Admins manage those below them, so nobody ever takes the server from its owner.
IResult? Below(HttpContext c, string id) =>
    store.User(Me(c)) is not { Level: >= Level.Admin } me ? No(403, "Only admins can manage people on the server.")
    : store.People.Find(p => p.Id == id) is not { } them ? No(404, "That person is no longer on the server.")
    : Levels.Over(me.Level, them.Level) ? null : No(403, them.Owner ? "The server owner can't be changed." : "Only the server owner can manage admins.");
app.MapPut("/v1/people/{id}/level", (HttpContext c, string id, LevelAsk ask) =>
{
    if (Below(c, id) is { } not) return not;
    if (!Levels.Given.Contains(ask.Level) || ask.Level > Levels.Most(store.User(Me(c))!.Level)) return No(403, "Only the server owner can appoint admins.");
    store.SetLevel(id, ask.Level);
    door.Forget(id);
    return Done(c);
});
app.MapDelete("/v1/people/{id}", (HttpContext c, string id) =>
{
    if (Below(c, id) is { } not) return not;
    door.Forget(id);
    foreach (var gone in store.Remove(id)) hub.Drop(gone);
    parties.Forget(id);
    tips.Forget(id);
    parties.Look(hub.Online, Known, DateTime.UtcNow);
    return Done(c);
});
// Without a VibeCast of the owner, nobody could make admins any more.
const string last = "You own this server, and this is your only device on it. Connect another one first with Invite people > Your other device.";
bool Last(string device) => store.Owner is { } o && store.Devices.Where(d => d.Mine.Contains(o.Id)).ToList() is [var only] && only.Id == device;
app.MapDelete("/v1/device", (HttpContext c) =>
{
    if (Last(Me(c))) return No(409, last);
    var state = hub.State(Me(c));
    store.Forget(Me(c));
    hub.Drop(Me(c));
    return Results.Json(state);
});
app.MapDelete("/v1/devices/{id}", (HttpContext c, string id) =>
{
    if (store.User(Me(c)) is not { } me) return No(403, nobody);
    if (store.Device(id) is not { } device) return Done(c);
    // One's own, and those that only people below use.
    var theirs = store.People.Where(p => device.Mine.Contains(p.Id)).ToList();
    if (!theirs.All(p => p.Id == me.Id || Levels.Over(me.Level, p.Level)) || theirs.Count == 0 && me.Level < Level.Admin) return No(403, "Someone else also uses that device.");
    if (Last(id)) return No(409, last);
    store.Forget(id);
    hub.Drop(id);
    return Done(c);
});
// Whoever looks as if they weren't there does so here too.
bool Here(string? by, string device) => hub.Here(device) && (store.User(device) is not { } user || user.Id == by || store.Sees(by, user.Id) || parties.Hosts is var all && by is not null && all.TryGetValue(by, out var a) && all.TryGetValue(user.Id, out var b) && a == b);
ServerAdmin Admin(HttpContext c) => new(new(Title(), store.Options.MembersInvite, store.Options.MembersAddGames),
    [.. store.Devices.Select(d => new ServerDevice(d.Id, d.Name, d.Mine, Here(store.User(Me(c))?.Id, d.Id)))], Updater.Now.ToString(3), games.Index.Files.Count, games.Index.Files.Sum(f => f.Size)) { MayWebName = anywhere, WebName = web.State, Remote = anywhere, Groups = store.Groups().Groups, Permissions = store.Groups().Permissions,
        PartyGuests = store.PartyGuests, LoginRequired = store.LoginRequired, Logins = [.. Logins.All.Where(s => s.App.Length > 0).Select(s => s.Id)], LoginsOff = store.LoginsOff };
app.MapGet("/v1/admin", (HttpContext c) => store.May(Me(c)).Manage ? Results.Json(Admin(c)) : No(403, "Only admins can see this."));
app.MapPut("/v1/web-name", async (HttpContext c, WebNameAsk ask) =>
{
    if (!store.May(Me(c)).Manage) return No(403, "Only admins can change the server settings.");
    if (!anywhere) return No(409, "This needs a server that can be reached from the internet.");
    return await web.Set(ask.Name, ask.Token, c.RequestAborted) is { } wrong ? No(400, wrong) : Results.Json(Admin(c));
});

// ---- Groups and permissions ----

IResult Admins(HttpContext c, Func<(int Status, string Why)?> what)
{
    if (!store.May(Me(c)).Manage) return No(403, "Only admins can change the server settings.");
    if (what() is { } wrong) return No(wrong.Status, wrong.Why);
    Done(c);
    return Results.Json(Admin(c));
}
app.MapPost("/v1/groups", (HttpContext c, GroupAsk ask) => Admins(c, () => store.Name(null, ask.Name)));
app.MapPut("/v1/groups/{id}", (HttpContext c, string id, GroupAsk ask) => Admins(c, () => store.Name(id, ask.Name)));
app.MapDelete("/v1/groups/{id}", (HttpContext c, string id) => Admins(c, () => store.Delete(id)));
app.MapPut("/v1/groups/{id}/permissions", (HttpContext c, string id, PermissionAsk ask) => Admins(c, () => store.Allow(id, ask.Id, ask.On, store.User(Me(c)) is { Owner: true })));
app.MapDelete("/v1/groups/{id}/permissions", (HttpContext c, string id) => Admins(c, () => store.Reset(id, store.User(Me(c)) is { Owner: true })));
app.MapPut("/v1/people/{id}/groups", (HttpContext c, string id, GroupsAsk ask) =>
{
    if (Below(c, id) is { } not) return not;
    store.Put(id, ask.Groups);
    return Done(c);
});
app.MapPut("/v1/party-guests", (HttpContext c, SwitchAsk ask) => Admins(c, () => { store.PartyGuests = ask.On; return null; }));
// With the VibeCast of an admin who has the plugin.
app.MapPut("/v1/permissions/{plugin}", (HttpContext c, string plugin, PluginPermissions said) => Admins(c, () => store.Add(plugin, said)));

// ---- Signing in with an account ----

app.MapPut("/v1/login-rules", (HttpContext c, LoginRules rules) => Admins(c, () => store.Set(Me(c), rules)));
app.MapPost("/v1/login", (HttpContext c, LoginAsk ask) =>
{
    if (Logins.Of(ask.Service) is not { } service || !store.Logins.Contains(service.Id)) return No(404, "This server doesn't offer signing in with that service.");
    var address = ask.Phone && anywhere && web.Link(WebName.Inside(c.Request.Host.Host), Outer()) is { } link ? link["https://".Length..] : null;
    return logins.Begin(Me(c), service, ask.Phone, address) is { } start ? Results.Json(start) : No(429, "Too many people are signing in right now. Try again in a moment.");
});
app.MapGet("/v1/login/{id}", (HttpContext c, string id) => logins.Waits(Me(c), id) is { } numbers ? Results.Json(new LoginWait(numbers)) : No(410, "This took too long. Start again."));
app.MapPost("/v1/login/{id}", async (HttpContext c, string id, LoginProof proof) =>
{
    if (proof.Proof is { } p && await logins.Prove(Me(c), id, p, c.RequestAborted) is { } wrong) return No(wrong.Status, wrong.Why);
    if (logins.Take(Me(c), id, proof.Number, out var who) is { } no) return No(no.Status, no.Why);
    return store.SignedIn(Me(c), who.Service, who.Key, who.Phone) is { } not ? No(not.Status, not.Why) : Done(c);
});
app.MapDelete("/v1/login/{service}", (HttpContext c, string service) => store.SignOut(Me(c), service) is { } not ? No(not.Status, not.Why) : Done(c));

CancellationTokenSource? remote = null;
// What a server that answers other houses keeps up to date. One that doesn't asks nobody on the internet for its address.
void Remote(bool on)
{
    remote?.Cancel();
    anywhere = on;
    if (!on) { hub.DropAll(); return; }
    remote = CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime.ApplicationStopping);
    _ = outside.Run(remote.Token);
    _ = web.Run(remote.Token);
    hub.Tell();
}
var changing = new Lock();
app.MapPut("/v1/remote", (HttpContext c, RemoteAsk ask) =>
{
    if (store.User(Me(c)) is not { Owner: true }) return No(403, "Only the server owner can change remote access.");
    // Where it comes from doesn't tell, see WebName.Inside.
    if (!ask.On && !(WebName.Inside(c.Request.Host.Host) && c.Connection.RemoteIpAddress is { } from && HomeNetwork.IsHome(from))) return No(409, "This device is connected from outside the server's home, so it would be disconnected. Turn remote access off on a device at home.");
    lock (changing)
        if (ask.On != anywhere)
        {
            store.Remote = ask.On;
            var after = Results.Json(Admin(c) with { MayWebName = ask.On, Remote = ask.On });
            reach.Forget();
            Remote(ask.On);
            return after;
        }
    return Results.Json(Admin(c));
});
app.MapGet("/v1/remote", async (HttpContext c) =>
{
    if (!store.May(Me(c)).Manage) return No(403, "Only admins can see this.");
    if (!anywhere) return No(409, "Remote access is off.");
    // As this VibeCast knows it. One on the same computer doesn't, and in a container the server doesn't either.
    var home = !WebName.Inside(c.Request.Host.Host) ? null : !System.Net.IPAddress.IsLoopback(System.Net.IPAddress.Parse(c.Request.Host.Host)) ? c.Request.Host.Host
        : Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") == "true" ? null : HomeNetwork.Mine()?.ToString();
    return Results.Json(local ? new ServerReach(ServerReach.Unknown, outside.Text, home, Outer()) : await reach.Look(home, c.RequestAborted));
});
app.MapDelete("/v1/web-name", (HttpContext c) =>
{
    if (!store.May(Me(c)).Manage) return No(403, "Only admins can change the server settings.");
    web.Clear();
    return Results.Json(Admin(c));
});
app.MapPut("/v1/admin", (HttpContext c, ServerOptions options) =>
{
    if (!store.May(Me(c)).Manage) return No(403, "Only admins can change the server settings.");
    if (ServerText.Clean(options.Title, 40) is not { } title) return No(400, "That name can't be used.");
    store.Set(options with { Title = title });
    return Done(c);
});
// What the owner put into the folder for plugins, see ServerFiles. It can only be read from here.
var offered = Path.Combine(data, ServerFiles.Folder);
var plugins = new Offers(offered);
store.Offered = () => plugins.Permissions.Concat(connections.Offered);
app.MapGet("/" + ServerFiles.List, (HttpContext c) => Results.Text(plugins.List(id => plugins.May(store, connections, Me(c), id)), "application/json"));
app.MapGet("/" + ServerFiles.List + "/file", (HttpContext c, string path) => !ServerFiles.IsPath(path) || Path.Combine(offered, path) is var file && !File.Exists(file) ? No(404, "This file is no longer on the server.")
    : plugins.Of(path.Split('/')[0]) is not { } plugin ? No(404, "This file is no longer on the server.") // Only what is in the list is offered.
    : !plugins.May(store, connections, Me(c), plugin) ? No(403, "Your group can't use this plugin.")
    : Results.File(Path.Combine(offered, path), "application/octet-stream", enableRangeProcessing: true));
app.MapGet("/v1/games", (string? have) => have == games.Index.Rev ? Results.Json(new SharedIndex(games.Index.Rev, [])) : Results.Json(games.Index));
app.MapGet("/v1/games/file", (string path) => games.Find(path) is { } file ? Results.File(file, "application/octet-stream", enableRangeProcessing: true) : No(404, "This game is no longer on the server."));
// Games belong to everybody, so only admins change what is there.
const string admins = "Only admins can change the games on this server.";
app.MapPut("/v1/games/file", async (HttpContext c, string path, long time, long? size, long? at, bool? replace) =>
{
    if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = null;
    var may = store.May(Me(c));
    if (!may.AddGames) return No(403, "You don't have permission to add games to this server.");
    if (replace == true && !may.Manage) return No(403, admins);
    return (size is { } whole ? await games.Take(path, time, whole, at ?? 0, replace == true, c.Request.Body, c.RequestAborted)
        : await games.Take(path, time, c.Request.ContentLength ?? 0, c.Request.Body, c.RequestAborted)) is { } not ? No(not.Status, not.Why) : Results.Json(new { });
});
// Takes what comes and forgets it, for telling how long copying will take.
app.MapPut("/v1/games/speed", async Task<IResult> (HttpContext c) =>
{
    if (!store.May(Me(c)).AddGames) return No(403, "You don't have permission to add games to this server.");
    if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = 64 << 20;
    await c.Request.Body.CopyToAsync(Stream.Null, c.RequestAborted);
    return Results.Json(new { });
});
app.MapGet("/v1/games/part", (string path, long time, long size) => games.Arrived(path, time, size) is { } part ? Results.Json(part) : No(400, "That file name can't be used."));
app.MapGet("/v1/games/room", (HttpContext c) =>
{
    var may = store.May(Me(c));
    return new SharedRoom(games.Free, games.Index.Files.Sum(f => f.Size), may.Manage ? games.Removed().Sum(r => r.Size) : 0, may.AddGames, may.Manage);
});
async Task<IResult> Manage(HttpContext c, Func<Task<(int Status, string Why)?>> what) =>
    !store.May(Me(c)).Manage ? No(403, admins) : await what() is { } not ? No(not.Status, not.Why) : Results.Json(new { });
app.MapPost("/v1/games/move", (HttpContext c, MoveAsk ask) => Manage(c, () => games.Move(ask.Files)));
app.MapPost("/v1/games/remove", (HttpContext c, RemoveAsk ask) => Manage(c, () => games.Remove(ask.Files)));
app.MapGet("/v1/games/removed", (HttpContext c) => store.May(Me(c)).Manage ? Results.Json(games.Removed()) : No(403, admins));
app.MapPost("/v1/games/removed/{id}", (HttpContext c, string id) => Manage(c, () => games.BringBack(id)));
app.MapDelete("/v1/games/removed", async Task<IResult> (HttpContext c) => await Manage(c, games.Empty));
app.MapPost("/v1/games/look", async () => { await games.Look(); return Results.Json(new { }); });

// The pictures and manuals of games. Whoever may add games may add these, and all may see them.
app.MapGet("/v1/art", (HttpContext c, string? have) => pictures.Index with { Add = store.May(Me(c)).AddGames } is var all && have == all.Rev ? all with { Keys = [] } : all);
app.MapGet("/v1/art/{key}", (string key) => pictures.Find(key) is { } file ? Results.File(file, "application/octet-stream") : No(404, "This picture isn't on the server."));
app.MapPut("/v1/art/{key}", async (HttpContext c, string key) =>
{
    if (!store.May(Me(c)).AddGames) return No(403, "You don't have permission to add games to this server.");
    if (c.Request.ContentLength is not (> 0 and <= Pictures.Largest and var size)) return No(413, "The picture is too large.");
    if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = Pictures.Largest;
    var not = await pictures.Keep(key, size, c.Request.Body, c.RequestAborted);
    // An answer in the middle of a picture would look like a broken connection, so what is not needed is read too.
    await c.Request.Body.CopyToAsync(Stream.Null, c.RequestAborted);
    return not is { } wrong ? No(wrong.Status, wrong.Why) : Results.Json(new { });
});

// "all" is for everybody, and "mine" for whoever uses this VibeCast. Null for somebody who has not said who they are.
// Guests always play on with their own, also where their VibeCast asks for those of everybody.
string? Whose(HttpContext c, string set) => set == SaveSets.All && store.May(Me(c)).ShareSaves ? SaveSets.All : set is SaveSets.All or SaveSets.Mine && store.Device(Me(c))?.Person is { } person ? "of-" + person : null;
void Saved(HttpContext c, string set, string game)
{
    var told = new Live(SaveSets.Told) { Text = $"{set}/{game}" };
    if (Whose(c, set) == SaveSets.All) hub.All(told); else hub.To(store.Device(Me(c))?.Person, told);
}
app.MapGet("/v1/saves/{set}/{game}", (HttpContext c, string set, string game) => Whose(c, set) is not { } whose ? No(403, nobody) : saves.List(whose, game) is { } all ? Results.Json(all) : No(400, "There is no such game."));
app.MapGet("/v1/saves/{set}/{game}/{name}", (HttpContext c, string set, string game, string name, string rev) =>
    Whose(c, set) is not { } whose ? No(403, nobody) : saves.Find(whose, game, name, rev) is { } file ? Results.File(file, "application/octet-stream", enableRangeProcessing: true) : No(404, "This save no longer exists."));
app.MapPut("/v1/saves/{set}/{game}/{name}", async (HttpContext c, string set, string game, string name, string rev, long time, string? had, string? note) =>
{
    if (Whose(c, set) is not { } whose) return No(403, nobody);
    if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = null;
    var by = store.People.FirstOrDefault(p => p.Id == store.Device(Me(c))?.Person)?.Name ?? "Someone";
    if (await saves.Keep(whose, game, new(name, rev, c.Request.ContentLength ?? 0, Math.Min(time, DateTime.UtcNow.Ticks), by, note), had ?? "", c.Request.Body, c.RequestAborted) is { } wrong) return No(wrong.Status, wrong.Why);
    Saved(c, set, game);
    return Results.Json(new { });
});
app.MapDelete("/v1/saves/{set}/{game}/{name}", async (HttpContext c, string set, string game, string name, string had) =>
{
    if (Whose(c, set) is not { } whose) return No(403, nobody);
    if (await saves.Remove(whose, game, name, had) is { } wrong) return No(wrong.Status, wrong.Why);
    Saved(c, set, game);
    return Results.Json(new { });
});

// Saves that people share by name. Guests have only their own.
const string members = "Only members can use shared saves.";
Store.PersonRow? Sharer(HttpContext c) => store.May(Me(c)).ShareSaves ? store.User(Me(c)) : null;
void Named(string game) => hub.All(new Live(NamedSaves.Told) { Text = game });
async Task<IResult> Change(HttpContext c, string game, Func<Store.PersonRow, Task<(int Status, string Why)?>> what)
{
    if (Sharer(c) is not { } me) return No(403, members);
    if (await what(me) is { } wrong) return No(wrong.Status, wrong.Why);
    Named(game);
    return Results.Json(new { });
}
app.MapGet("/v1/shared-saves/{game}", async (HttpContext c, string game) => Sharer(c) is not { } me ? No(403, members)
    : await shares.List(game, me, store.People, d => Here(me.Id, d)) is { } all ? Results.Json(all) : No(400, "There is no such game."));
app.MapGet("/v1/shared-saves/{game}/{id}", (HttpContext c, string game, string id, string rev) => Sharer(c) is null ? No(403, members)
    : shares.Find(game, id, rev) is { } file ? Results.File(file, "application/octet-stream") : No(410, "This save was deleted from the server."));
app.MapGet("/v1/shared-saves/{game}/{id}/picture", (HttpContext c, string game, string id, string rev) => Sharer(c) is null ? No(403, members)
    : shares.Picture(game, id, rev) is { } picture ? Results.Bytes(picture, "image/png") : No(410, "This save has no picture."));
app.MapPut("/v1/shared-saves/{game}/{id}", async (HttpContext c, string game, string id, string rev, long time, string? had, string? name, long? seconds, bool? state, int? disc, string? core, string? with) =>
{
    if (Sharer(c) is not { } me) return No(403, members);
    if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = NamedSaves.Most;
    // Whoever held a controller too. Only those who are known here.
    List<Store.PersonRow> all = [me, .. (with ?? "").Split(',').Distinct().Take(8).Select(w => store.People.Find(p => p.Id == w)).OfType<Store.PersonRow>().Where(p => p.Id != me.Id)];
    var play = new NamedPlay(rev, Math.Clamp(time, 0, DateTime.UtcNow.Ticks), Math.Clamp(seconds ?? 0, 0, 10_000_000), [.. all.Select(p => p.Id)], [.. all.Select(p => p.Name)], c.Request.ContentLength ?? 0) { State = state == true, Disc = Math.Clamp(disc ?? 0, 0, 20), Core = core is { Length: > 0 } ? core : null };
    if (await shares.Put(game, id, name, play, had ?? "", me, c.Request.Body, c.RequestAborted) is { } wrong)
    {
        // An answer in the middle of an upload would look like a broken connection.
        if (wrong.Status != 413) await c.Request.Body.CopyToAsync(Stream.Null, c.RequestAborted); else c.Response.Headers.Connection = "close";
        return No(wrong.Status, wrong.Why);
    }
    Named(game);
    return Results.Json(new { });
});
app.MapPut("/v1/shared-saves/{game}/{id}/name", (HttpContext c, string game, string id, NameAsk ask) => Change(c, game, me => shares.Rename(game, id, ask.Name, me)));
app.MapPost("/v1/shared-saves/{game}/{id}/restore", (HttpContext c, string game, string id, RevAsk ask) => Change(c, game, me => shares.Restore(game, id, ask.Rev, me)));
app.MapDelete("/v1/shared-saves/{game}/{id}", (HttpContext c, string game, string id) => Change(c, game, me => shares.Delete(game, id, me)));
app.MapPost("/v1/shared-saves/{game}/{id}/playing", (HttpContext c, string game, string id, PlayingAsk ask) =>
{
    if (Sharer(c) is not { } me) return No(403, members);
    if (shares.Plays(Me(c), me.Id, game, id, ask.On)) Named(game);
    return Results.Json(new { });
});

bool Known(string person) => store.People.Any(p => p.Id == person);
app.MapPost("/v1/party", (HttpContext c, PartyAsk ask) =>
{
    if (store.Device(Me(c))?.Person is not { } me) return No(403, nobody);
    if (ask.Do == PartyDo.Wish)
    {
        var (host, not) = parties.Wish(me, ask.Id, h => store.Way(me, ask.Id!, h));
        if (host is null) return No(not!.Value.Status, not.Value.Why);
        hub.To(host, new Live(JoinWish.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new JoinWish(me), ServerClient.Json) });
        return Results.Json(hub.State(Me(c)));
    }
    return parties.Do(me, ask, Known, store.May(Me(c)).Host, to => store.MayInvite(me, to), (to, host) => store.Way(me, to, host)) is { } wrong ? No(wrong.Status, wrong.Why) : Done(c);
});

// ---- Friends, and what people decide about others ----

// Each of these brings up a note on somebody's screen, so nobody may send them without end.
var patience = new System.Collections.Concurrent.ConcurrentDictionary<string, Patience>();
bool Patient(string person) => patience.GetOrAdd(person, _ => new(12, 5000)).Take(Environment.TickCount64);
const string TooQuick = "That was too quick. Try again in a moment.";
IResult As(HttpContext c, Func<string, (int Status, string Why)?> what) => store.User(Me(c)) is not { } me ? No(403, nobody) : what(me.Id) is { } wrong ? No(wrong.Status, wrong.Why) : Done(c);
app.MapPut("/v1/social", (HttpContext c, SocialPrefs prefs) => As(c, me => { store.Set(me, prefs); hub.Rethink(me); return null; }));
app.MapPut("/v1/friends/{id}", (HttpContext c, string id) => As(c, me => Patient(me) ? store.Befriend(me, id) : (429, TooQuick)));
app.MapDelete("/v1/friends/{id}", (HttpContext c, string id) => As(c, me => { store.Unfriend(me, id); return null; }));
app.MapPut("/v1/blocks/{id}", (HttpContext c, string id) => As(c, me =>
{
    if (store.Block(me, id, true) is { } wrong) return wrong;
    parties.Part(me, id);
    tips.Part(me, id);
    return null;
}));
app.MapDelete("/v1/blocks/{id}", (HttpContext c, string id) => As(c, me => store.Block(me, id, false)));
app.MapGet("/v1/recommendations", (HttpContext c) => store.User(Me(c)) is { } me ? Results.Json(tips.For(me.Id)) : No(403, nobody));
app.MapDelete("/v1/recommendations/{id}", (HttpContext c, string id) =>
{
    if (store.User(Me(c)) is not { } me) return No(403, nobody);
    tips.Drop(me.Id, id);
    hub.To(me.Id, new Live(Recommendation.Kind) { Text = id }); // Gone from their other screens too.
    hub.Tell();
    return Results.Json(tips.For(me.Id));
});
app.MapPost("/v1/recommendations", (HttpContext c, RecommendAsk ask) =>
{
    if (store.User(Me(c)) is not { } me) return No(403, nobody);
    if (ask.To is not { Count: > 0 and <= RecommendAsk.Most } || Parties.Good(ask.Item, me.Id) is not { } item || !PartyPlaces.IsTitle(item.App, item.Key)) return No(400, "That can't be recommended.");
    List<string> to = [.. ask.To.Distinct().Where(t => t != me.Id && store.Reaches(me.Id, t))];
    if (to.Count == 0) return No(403, NoWord);
    if (!Patient(me.Id)) return No(429, TooQuick);
    // It comes unasked, so its picture is never one of somebody's choice: loading that would tell them where the others are.
    item = item with { Picture = item.App == "youtube" ? PhoneFind.Picture(item.Key) : null };
    foreach (var t in to)
        hub.To(t, new Live(Recommendation.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(tips.Add(me.Id, t, item, ServerText.Clean(ask.Note, Recommendation.NoteLength)), ServerClient.Json) });
    hub.Tell();
    return Results.Json(to);
});
// ---- What the owner shares ----

// Each step of it can start something on the owner's VibeCast, so nobody may ask without end.
app.MapPut("/v1/connect/plex", (HttpContext c, PlexAsk ask) => As(c, me => !Patient(me) ? (429, TooQuick) : Connects.Account(ask.Account) is not { } account ? (400, "That Plex username can't be used.") : connections.Ask(Me(c), Connects.Plex, account)));
app.MapPut("/v1/connect/{kind}", (HttpContext c, string kind, AccessAsk ask) => As(c, me => !Patient(me) ? (429, TooQuick) : !Connects.OfPlugin(kind) || !Seals.IsKey(ask.Key) ? (400, "That can't be asked for.") : connections.Ask(Me(c), kind, null, ask.Key)));
app.MapDelete("/v1/connect/{kind}", (HttpContext c, string kind) => As(c, _ => { connections.GiveUp(Me(c), kind); return null; }));
app.MapPost("/v1/connect/{kind}/pass", (HttpContext c, string kind) => Taken(connections.Take(Me(c), kind)) is { } pass ? Results.Json(pass) : No(404, "There is nothing for this VibeCast. Ask again."));
SealedPass? Taken(SealedPass? pass) { if (pass is not null) hub.Tell(); return pass; } // Whoever looks at it sees that it is there now.
IResult Owners(HttpContext c, Func<IResult> what) => store.User(Me(c)) is { Owner: true } ? what() : No(403, "Only the server owner can see and change this.");
IResult Shares(HttpContext c, Func<(int Status, string Why)?> what) => Owners(c, () =>
{
    if (what() is { } wrong) return No(wrong.Status, wrong.Why);
    hub.Tell();
    return Results.Json(connections.Admin());
});
app.MapGet("/v1/connect", (HttpContext c) => Owners(c, () => Results.Json(connections.Admin())));
app.MapPut("/v1/connect/offer/plex", (HttpContext c, PlexOffer offer) => Shares(c, () => connections.Share(offer)));
app.MapPut("/v1/connect/offer/{kind}", (HttpContext c, string kind, AccessShare share) => Shares(c, () => connections.Share(kind, share)));
app.MapPut("/v1/connect/people/{id}/{kind}", (HttpContext c, string id, string kind, SwitchAsk ask) => Shares(c, () => connections.Let(id, kind, ask.On)));
app.MapPost("/v1/connect/work", (HttpContext c, WorkAsk ask) => Owners(c, () => Results.Json(connections.Work(Me(c), ask))));
app.MapPut("/v1/connect/work/{id}", (HttpContext c, string id, ConnectDone how) => Owners(c, () =>
{
    var wanted = connections.Worked(Me(c), id, how);
    if (how.Is != ConnectDone.Making) hub.Tell();
    return Results.Json(new SwitchAsk(wanted));
}));

// ---- What a party has of its host ----

app.MapPut("/v1/party/shelf", async Task<IResult> (HttpContext c) =>
{
    if (store.Device(Me(c))?.Person is not { } me) return No(403, nobody);
    if (c.Request.ContentLength is not (> 0 and <= Parties.MostShelf and var length))
    {
        c.Response.Headers.Connection = "close"; // What is still on its way is not read.
        return No(413, "That is too much for a list of games.");
    }
    var games = new byte[length];
    await c.Request.Body.ReadExactlyAsync(games, c.RequestAborted);
    if (!parties.Put(me, games)) return No(403, "Only the host of the party can do that.");
    hub.Tell();
    return Results.Json(new { });
});
app.MapGet("/v1/party/shelf", (HttpContext c) => store.Device(Me(c))?.Person is { } me && parties.Shelf(me) is { } games ? Results.Bytes(games) : No(404, "The host of the party shows no games."));

// The video store of the host. Their VibeCast is asked for what is not here yet.
app.MapGet("/v1/party/store", (Delegate)((HttpContext c) => FromStore(c, StoreShare.Stock)));
app.MapGet("/v1/party/store/{poster}", (HttpContext c, string poster) => StoreShare.Read(poster) is null ? Task.FromResult(No(404, "There is no such poster.")) : FromStore(c, poster));
app.MapPut("/v1/party/store", (Delegate)((HttpContext c) => IntoStore(c, StoreShare.Stock, StoreShare.Most)));
app.MapPut("/v1/party/store/{poster}", (HttpContext c, string poster) => StoreShare.Read(poster) is null ? Task.FromResult(No(400, "There is no such poster.")) : IntoStore(c, poster, StoreShare.MostPoster));
async Task<IResult> FromStore(HttpContext c, string name)
{
    if (store.Device(Me(c))?.Person is not { } me || parties.ShopOf(me) is not { } of) return No(403, "You're not in a party.");
    // Shorter than a VibeCast waits for an answer.
    var got = await of.Shop.Get(name, () => hub.To(of.Host, new Live(StoreShare.Kind) { Text = name }), TimeSpan.FromSeconds(15), c.RequestAborted);
    return got is { Length: > 0 } ? Results.Bytes(got) : No(got is null ? 504 : 404, got is null ? "The host didn't answer." : "The host doesn't have it.");
}
async Task<IResult> IntoStore(HttpContext c, string name, int most)
{
    if (store.Device(Me(c))?.Person is not { } me) return No(403, nobody);
    if (parties.ShopOf(me) is not { } of || of.Host != me) return No(403, "Only the host of the party can do that.");
    if (c.Request.ContentLength is not (>= 0 and var length) || length > most)
    {
        c.Response.Headers.Connection = "close"; // What is still on its way is not read.
        return No(413, "That is too much for the video store.");
    }
    var what = new byte[length];
    await c.Request.Body.ReadExactlyAsync(what, c.RequestAborted);
    of.Shop.Put(name, what);
    return Results.Json(new { });
}

app.MapGet("/v1/messages", (HttpContext c, string? with) => store.Device(Me(c))?.Person is not { } me ? No(403, nobody) : Results.Json(parties.Read(me, with).Where(m => with is not null || !store.Blocks(me, m.From))));
app.MapPost("/v1/messages", (HttpContext c, MessageAsk ask) =>
{
    if (store.Device(Me(c))?.Person is not { } me) return No(403, nobody);
    if (ask.To is null && parties.Muted(me)) return No(403, Parties.MutedYou);
    if (ask.To is { } one && Known(one) && one != me && !store.Reaches(me, one)) return No(403, NoWord);
    if (parties.Say(me, ask, Known) is not { } said) return No(400, "That message can't be sent.");
    var told = new Live("message") { Data = System.Text.Json.JsonSerializer.SerializeToElement(said.Message, ServerClient.Json) };
    foreach (var person in said.For) if (!store.Blocks(person, me)) hub.To(person, told);
    if (ask.To is null) parties.ToPhones(me, new { kind = "message", message = said.Message });
    return Results.Json(said.Message);
});
app.MapPost("/v1/party/phone", (HttpContext c, PhoneAsk ask) =>
{
    if (store.Device(Me(c))?.Person is not { } me) return No(403, nobody);
    if (parties.Code(me, ask.Guest, store.May(Me(c)).Host, store.PartyGuests && store.Has(Me(c), Permissions.PartyGuests)) is not { Code: { } code } made) return No(403, ask.Guest ? "You don't have permission to bring guests to a party on this server." : "Guests can join parties but can't start one.");
    if (made.New) hub.Tell();
    return Results.Json(new PhonePass(code, anywhere ? web.Link(WebName.Inside(c.Request.Host.Host), Outer()) : null));
});
PhonePage.Map(app, parties, hub, store, logins);
// A game that the party has on: "show" from whoever runs it, "watch" from the others.
app.Map("/v1/game", async (HttpContext c, string? show, string? watch) =>
{
    var key = show ?? watch ?? "";
    // The others hear of a game before its host has begun to show it, so they wait here for that.
    if (show is null && store.Device(Me(c))?.Person is { } early)
        for (var n = 0; n < 100 && !relay.Has(key) && parties.Plays(early, key); n++) await Task.Delay(50, c.RequestAborted);
    if (!c.WebSockets.IsWebSocketRequest || store.Device(Me(c))?.Person is not { } me || !parties.Plays(me, key) || (show is not null ? relay.Has(key) || !parties.Runs(me, key) : !relay.Has(key)))
    {
        c.Response.StatusCode = 409;
        return;
    }
    using var socket = await c.WebSockets.AcceptWebSocketAsync();
    if (show is null) { await relay.Look(key, me, socket, app.Lifetime.ApplicationStopping); return; }
    await relay.Give(key, me, socket, app.Lifetime.ApplicationStopping);
    // A line that broke can come back.
    _ = Task.Run(async () => { await Task.Delay(10_000); if (!relay.Has(key) && parties.Over(key)) hub.Tell(); });
});
// The screen of the host of a locked party, by the id of the party: "show" from the host, "watch" from the others.
app.Map("/v1/screen", async (HttpContext c, string? show, string? watch) =>
{
    var party = show ?? watch ?? "";
    if (show is null && store.Device(Me(c))?.Person is { } early)
        for (var n = 0; n < 100 && !screens.Has(party) && parties.Sees(early, party); n++) await Task.Delay(50, c.RequestAborted);
    if (!c.WebSockets.IsWebSocketRequest || store.Device(Me(c))?.Person is not { } me || (show is not null ? screens.Has(party) || !parties.Shows(me, party) : !screens.Has(party) || !parties.Sees(me, party)))
    {
        c.Response.StatusCode = 409;
        return;
    }
    using var socket = await c.WebSockets.AcceptWebSocketAsync();
    await (show is null ? screens.Look(party, me, socket, app.Lifetime.ApplicationStopping) : screens.Give(party, me, socket, app.Lifetime.ApplicationStopping));
});
app.Map("/v1/live", async (HttpContext c) =>
{
    if (!c.WebSockets.IsWebSocketRequest) { c.Response.StatusCode = 400; return; }
    using var socket = await c.WebSockets.AcceptWebSocketAsync();
    await hub.Serve(Me(c), socket, app.Lifetime.ApplicationStopping);
});

try { await app.StartAsync(); }
catch (IOException e) when (e.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException) { return Stop($"Port {port} is in use: address already in use by another program, such as a second VibeCast server."); }
console = Desk.Key(data); // Now, so that a second one, which stops here for want of the port, leaves the key of the first alone.
if (!anywhere) await door.First(true);
Console.WriteLine($"{Title()} {Updater.Now.ToString(3)} is ready on port {port}.");
if (anywhere) Remote(true);
string? shown = null;
async Task First(bool again = false)
{
    if (store.Owned || await door.First(again) is not { } code || code == shown) return;
    shown = code;
    Console.WriteLine($"""

        Nobody owns this server yet. To become its owner, open Settings > VibeCast > Server > Connect to a server in VibeCast, and enter this setup code:

            {Door.Show(code)}

        It is also in {Path.Combine(data, Door.SetupFile)}
        """);
}
await First(true);
_ = games.Run(app.Lifetime.ApplicationStopping);
_ = Task.Run(async () =>
{
    using var every = new PeriodicTimer(TimeSpan.FromSeconds(10));
    try
    {
        while (await every.WaitForNextTickAsync(app.Lifetime.ApplicationStopping))
        {
            if (parties.Look(hub.Online, Known, DateTime.UtcNow)) { relay.Check(); screens.Check(); hub.Tell(); }
            parties.Save();
            if (connections.Due()) hub.Tell();
            await First(); // Another one, when the last was tried too often.
        }
    }
    catch (OperationCanceledException) { }
});
_ = Task.Run(async () =>
{
    using var every = new PeriodicTimer(TimeSpan.FromSeconds(1));
    try { while (await every.WaitForNextTickAsync(app.Lifetime.ApplicationStopping)) if (parties.Weigh()) hub.Tell(); }
    catch (OperationCanceledException) { }
});
// Games from before the server started again, whose host doesn't show them any more.
if (parties.Games is { Count: > 0 } before)
    _ = Task.Run(async () => { await Task.Delay(45_000); foreach (var key in before) if (!relay.Has(key) && parties.Over(key)) hub.Tell(); });
// Windows starts a service again that ended with an error, which is how the new version takes over there.
void Again() { if (service && OperatingSystem.IsWindows()) Setup.Again(app.Services); app.Lifetime.StopApplication(); }
if (Env("UPDATE") is { } folder) _ = new Updater(folder, Env("RELEASES") ?? Updater.Releases, () => hub.Quiet, Again) { Program = service ? Environment.ProcessPath : null }.Run(app.Lifetime.ApplicationStopping);
await app.WaitForShutdownAsync();
parties.Save();
return 0;
