using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Signing in with an account, with a stand-in for the services.</summary>
public sealed class ServerLoginTests : IAsyncLifetime
{
    private readonly StandInLogins _logins = new();
    private readonly RunningServer _server, _other;
    public ServerLoginTests() => (_server, _other) = (new() { Logins = _logins.Address }, new() { Logins = _logins.Address });
    public Task InitializeAsync() => Task.WhenAll(_server.InitializeAsync(), _other.InitializeAsync());
    public async Task DisposeAsync() { await _server.DisposeAsync(); await _other.DisposeAsync(); _logins.Dispose(); }

    private static async Task<HttpStatusCode> Refused(Task asked) => (await Assert.ThrowsAsync<ServerRefused>(() => asked)).Status;
    private readonly HttpClient _browser = new(new HttpClientHandler { AllowAutoRedirect = false, ServerCertificateCustomValidationCallback = (_, _, _, _) => true });

    private static async Task<ServerClient> Owner(RunningServer server)
    {
        var c = new ServerClient(server.Address);
        await c.Join("One", await server.Setup());
        await c.Add(new("Ann", "fox", 0));
        return c;
    }
    private static async Task<(ServerClient Client, string Id)> Come(RunningServer server, ServerClient by, string name, Level level)
    {
        var c = new ServerClient(server.Address);
        await c.Join(name + "'s PC", (await by.Invite(new InviteAsk(level))).Code);
        return (c, (await c.Add(new(name, "bear", 1))).Me!);
    }

    /// <summary>What a browser gets back from the service, once somebody has signed in there.</summary>
    private async Task<string> Proof(string service, string bound, bool phone)
    {
        // As VibeCast makes it, with the ids and addresses of the stand-in.
        LoginService s = new(service, "", "app-" + service, $"{_logins.Address}/{service}/auth") { Issuer = service == Logins.Discord ? null : "x" };
        var to = Logins.Address(s, bound, "state", phone).Replace(Uri.EscapeDataString(Logins.Back(phone)), Uri.EscapeDataString(_logins.Address + "/login/" + (phone ? "phone/" : "")));
        using var r = await _browser.GetAsync(to);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var back = r.Headers.Location!.OriginalString.Split('?', '#')[1].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
        return back.GetValueOrDefault("id_token") ?? back["code"];
    }
    private async Task<ServerState> SignIn(ServerClient c, string service, string who)
    {
        var start = await c.BeginLogin(service, false);
        _logins.Who = who;
        return await c.FinishLogin(start.Id, await Proof(service, Logins.Bound(c.Pin!, start.Challenge, false), false));
    }
    /// <summary>What the page on a phone does, which gives the number that it shows.</summary>
    private async Task<int> Shows(string id, string proof)
    {
        using var r = await _browser.PostAsJsonAsync($"https://{_server.Address}/phone/api/login", new { id, proof });
        return (await r.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("number").GetInt32();
    }
    private async Task<HttpStatusCode> Phone(string id, string proof) => (await _browser.PostAsJsonAsync($"https://{_server.Address}/phone/api/login", new { id, proof })).StatusCode;

    [Fact]
    public async Task An_account_leads_back_to_its_profile()
    {
        using var ann = await Owner(_server);
        var (ben, benId) = await Come(_server, ann, "Ben", Level.Member);
        using var _ = ben;
        Assert.Equal(["google", "discord", "apple"], (await ben.State()).Login!.Offered);
        foreach (var service in new[] { Logins.Google, Logins.Discord, Logins.Apple }) await SignIn(ben, service, "77" + service);
        Assert.Equal(["google", "discord", "apple"], (await ben.State()).Login!.Mine.Select(m => m.Service));
        Assert.Equal(3, (await ann.State()).People.Single(p => p.Id == benId).Logins!.Count);

        // Nothing of the account itself is kept.
        var kept = await File.ReadAllTextAsync(Path.Combine(_server.Data, "server.json"));
        Assert.DoesNotContain("77google", kept);
        Assert.DoesNotContain("somebody", kept);

        // On another device, before and after there is a profile.
        using var tv = new ServerClient(_server.Address);
        await tv.Join("TV", (await ann.Invite(new InviteAsk(Level.Guest))).Code);
        Assert.Equal((benId, Level.Member), (await SignIn(tv, Logins.Discord, "77discord")) is var s ? (s.Me, s.People.Single(p => p.Id == s.Me).Level) : default);
        // One that nobody has yet goes to the profile that comes next.
        using var den = new ServerClient(_server.Address);
        await den.Join("Den", (await ann.Invite(new InviteAsk(Level.Member))).Code);
        Assert.Null((await SignIn(den, Logins.Google, "88")).Me);
        Assert.Equal(["google"], (await den.Add(new("Dee", "owl", 1))).Login!.Mine.Select(m => m.Service));

        Assert.Equal(["google", "apple"], (await ben.SignOut(Logins.Discord)).Login!.Mine.Select(m => m.Service));
    }

    [Fact]
    public async Task One_server_cant_use_what_was_signed_for_another()
    {
        using var ann = await Owner(_server);
        var (ben, _) = await Come(_server, ann, "Ben", Level.Member);
        await SignIn(ben, Logins.Google, "victim");
        await SignIn(ben, Logins.Discord, "victim");
        var (eve, eveId) = await Come(_server, ann, "Eve", Level.Guest);
        // Eve runs the other server. Ben signs in there, and she passes on what the first server asked her for.
        using var there = new ServerClient(_other.Address);
        await there.Hello();
        _logins.Who = "victim";
        foreach (var service in new[] { Logins.Google, Logins.Apple, Logins.Discord })
        {
            var start = await eve.BeginLogin(service, false);
            var proof = await Proof(service, Logins.Bound(there.Pin!, start.Challenge, false), false);
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(eve.FinishLogin(start.Id, proof)));
            // Nor one of an earlier try, nor one that was made for a phone.
            var again = await eve.BeginLogin(service, false);
            var old = await Proof(service, Logins.Bound(eve.Pin!, start.Challenge, false), false);
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(eve.FinishLogin(again.Id, old)));
            var phone = await Proof(service, Logins.Bound(eve.Pin!, again.Challenge, true), true);
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(eve.FinishLogin(again.Id, phone)));
            // A try belongs to one VibeCast.
            Assert.Equal(HttpStatusCode.Gone, await Refused(ben.FinishLogin(again.Id, "x")));
        }
        Assert.Equal(eveId, (await eve.State()).Me);
        Assert.Empty((await eve.State()).Login!.Mine);
        ben.Dispose(); eve.Dispose();
    }

    [Fact]
    public async Task A_phone_signs_in_for_the_screen()
    {
        using var ann = await Owner(_server);
        await SignIn(ann, Logins.Google, "ann");
        var (ben, benId) = await Come(_server, ann, "Ben", Level.Member);
        using var _ = ben;
        var start = await ben.BeginLogin(Logins.Google, true);
        Assert.Equal((HttpStatusCode)425, await Refused(ben.FinishLogin(start.Id, null)));
        Assert.Empty((await ben.WaitLogin(start.Id)).Numbers);
        _logins.Who = "ben";
        var proof = await Proof(Logins.Google, Logins.Bound(ben.Pin!, start.Challenge, true), true);
        Assert.Equal(HttpStatusCode.Forbidden, await Phone(start.Id, "a.b.c"));
        var number = await Shows(start.Id, proof);
        Assert.Equal(number, await Shows(start.Id, proof)); // It may not have heard the answer.
        var offered = (await ben.WaitLogin(start.Id)).Numbers;
        Assert.Equal((6, true), (offered.Distinct().Count(), offered.Contains(number)));
        Assert.Equal((HttpStatusCode)425, await Refused(ben.FinishLogin(start.Id, null))); // Nothing counts before somebody has chosen.
        Assert.Equal(HttpStatusCode.Gone, await Refused(ann.WaitLogin(start.Id)));
        Assert.Equal("google", (await ben.FinishLogin(start.Id, null, number)).Login!.Mine.Single().Service);
        Assert.Equal(HttpStatusCode.Gone, await Phone(start.Id, proof));

        // Somebody could be talked into scanning, so that never makes anybody an admin.
        start = await ben.BeginLogin(Logins.Google, true);
        _logins.Who = "ann";
        number = await Shows(start.Id, await Proof(Logins.Google, Logins.Bound(ben.Pin!, start.Challenge, true), true));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.FinishLogin(start.Id, null, number)));
        Assert.Equal(benId, (await ben.State()).Me);
        // A phone brings nothing for a try that is meant for a browser.
        var here = await ben.BeginLogin(Logins.Google, false);
        Assert.Equal(HttpStatusCode.Gone, await Phone(here.Id, await Proof(Logins.Google, Logins.Bound(ben.Pin!, here.Challenge, false), false)));
    }

    [Fact]
    public async Task Whoever_scans_the_code_of_somebody_else_gets_nowhere()
    {
        using var ann = await Owner(_server);
        var (ben, _) = await Come(_server, ann, "Ben", Level.Member);
        using var __ = ben;
        var start = await ben.BeginLogin(Logins.Google, true);
        async Task<string> Of(string who) { _logins.Who = who; return await Proof(Logins.Google, Logins.Bound(ben.Pin!, start.Challenge, true), true); }
        var number = await Shows(start.Id, await Of("eve"));
        Assert.Equal(HttpStatusCode.Conflict, await Phone(start.Id, await Of("ben"))); // Ben's phone hears that another one was first.
        var other = (await ben.WaitLogin(start.Id)).Numbers.First(n => n != number);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.FinishLogin(start.Id, null, other)));
        // One wrong number ends it, so nobody can go through them.
        Assert.Equal(HttpStatusCode.Gone, await Refused(ben.FinishLogin(start.Id, null, number)));
        Assert.Empty((await ben.State()).Login!.Mine);
        // None of them.
        start = await ben.BeginLogin(Logins.Google, true);
        await Shows(start.Id, await Of("eve"));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.FinishLogin(start.Id, null, 0)));
        Assert.Empty((await ben.State()).Login!.Mine);
    }

    [Fact]
    public async Task Whoever_scans_the_code_of_an_admin_first_does_not_become_them()
    {
        using var ann = await Owner(_server);
        var annId = (await ann.State()).Me;
        // Eve sees the code on Ann's screen and signs in with an account of her own.
        var start = await ann.BeginLogin(Logins.Google, true);
        _logins.Who = "eve";
        // Ann chooses the right number by chance.
        await ann.FinishLogin(start.Id, null, await Shows(start.Id, await Proof(Logins.Google, Logins.Bound(ann.Pin!, start.Challenge, true), true)));
        var (eve, eveId) = await Come(_server, ann, "Eve", Level.Guest);
        using var _ = eve;
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(SignIn(eve, Logins.Google, "eve")));
        Assert.Equal(eveId, (await eve.State()).Me);

        // The same before there is a profile, on a device that an admin gets.
        using var abe = new ServerClient(_server.Address);
        await abe.Join("Abe's PC", (await ann.Invite(new InviteAsk(Level.Admin))).Code);
        start = await abe.BeginLogin(Logins.Discord, true);
        await abe.FinishLogin(start.Id, null, await Shows(start.Id, await Proof(Logins.Discord, Logins.Bound(abe.Pin!, start.Challenge, true), true)));
        await abe.Add(new("Abe", "owl", 1));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(SignIn(eve, Logins.Discord, "eve")));

        // Once Ann has shown it in the browser of her own PC, it opens her profile elsewhere.
        Assert.Equal(annId, (await SignIn(ann, Logins.Google, "eve")).Me);
        Assert.Equal(annId, (await SignIn(eve, Logins.Google, "eve")).Me);
    }

    [Fact]
    public async Task Signing_in_can_be_required()
    {
        using var ann = await Owner(_server);
        var (abe, _) = await Come(_server, ann, "Abe", Level.Admin);
        var (ben, benId) = await Come(_server, ann, "Ben", Level.Member);
        using var __ = abe; using var ___ = ben;
        Assert.Equal(HttpStatusCode.Conflict, await Refused(abe.SetLogin(new(true)))); // Abe would lock themselves out.
        await SignIn(abe, Logins.Google, "abe");
        Assert.Equal(HttpStatusCode.Conflict, await Refused(abe.SetLogin(new(true, ["google", "discord", "apple"]))));
        Assert.True((await abe.SetLogin(new(true, ["apple"]))).LoginRequired);

        var state = await ben.State();
        Assert.True(state.Login is { Required: true, Needed: true } && state.Closed is not null);
        Assert.Equal(["google", "discord"], state.Login!.Offered);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Send<SharedIndex>(HttpMethod.Get, "v1/games")));
        await ben.Use(null);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Send<SharedIndex>(HttpMethod.Get, "v1/games")));
        await ben.Use(benId);
        Assert.Equal(HttpStatusCode.NotFound, await Refused(ben.BeginLogin(Logins.Apple, false)));
        Assert.Null((await ann.State()).Closed); // Never the owner.

        Assert.Null((await SignIn(ben, Logins.Discord, "ben")).Closed);
        await ben.Send<SharedIndex>(HttpMethod.Get, "v1/games");
        Assert.Equal(HttpStatusCode.Conflict, await Refused(ben.SignOut(Logins.Discord)));
        // Another profile on the same device has to sign in for itself.
        Assert.True((await ben.Add(new("Kid", "owl", 1))).Login!.Needed);
        await abe.SetLogin(new(false));
        Assert.Null((await ben.State()).Closed);
    }

    [Fact]
    public async Task Only_a_good_statement_counts()
    {
        var desk = new LoginDesk("server", "pin");
        LoginService google = new(Logins.Google, "Google", "app-google", "") { Issuer = "https://accounts.google.com", Keys = _logins.Address + "/google/keys" };
        Task<string?> Read(string s) => desk.Read(google, s, "nonce", DateTime.UtcNow, default);
        Assert.Equal("1", await Read(_logins.Statement("google", "1", "nonce")));
        Assert.Equal("1", await Read(_logins.Statement("google", "1", "nonce", iss: "accounts.google.com")));
        Assert.Null(await Read(_logins.Statement("google", "1", "other")));
        Assert.Null(await Read(_logins.Statement("google", "1", "nonce", aud: "app-else")));
        Assert.Null(await Read(_logins.Statement("google", "1", "nonce", iss: "https://evil.example")));
        Assert.Null(await Read(_logins.Statement("google", "1", "nonce", minutes: -10)));
        Assert.Null(await Read(_logins.Statement("google", "1", "nonce", alg: "none")));
        Assert.Null(await Read(_logins.Statement("google", "1", "nonce", alg: "HS256")));
        using var mine = RSA.Create(2048);
        Assert.Null(await Read(_logins.Statement("google", "1", "nonce", key: mine)));
        foreach (var junk in new[] { "", "a", "a.b.c", "..", "bnVsbA.bnVsbA.bnVsbA" }) Assert.Null(await Read(junk));
        Assert.Single(_logins.Asked, a => a == "/google/keys"); // They are asked for once.
        Assert.NotEqual(desk.KeyOf("google", "1"), new LoginDesk("another", "pin").KeyOf("google", "1"));
        Assert.NotEqual(desk.KeyOf("google", "1"), desk.KeyOf("apple", "1"));
    }

    [Fact]
    public void Addresses_say_only_what_they_must()
    {
        LoginService Of(string id, string? issuer) => new(id, id, "id-" + id, "https://service/auth") { Issuer = issuer };
        var bound = Logins.Bound("pin", "challenge", false);
        Assert.Equal(43, bound.Length); // What Discord takes at least.
        Assert.StartsWith("p.", Logins.Bound("pin", "challenge", true));
        var discord = Logins.Address(Of(Logins.Discord, null), bound, "s", false);
        Assert.DoesNotContain(bound, discord); // It is the proof, so it must not be there.
        Assert.Contains("scope=identify&", discord);
        var google = Logins.Address(Of(Logins.Google, "x"), bound, "s", false);
        Assert.Contains("scope=openid&", google);
        Assert.Contains("response_type=id_token&", google);
        Assert.DoesNotContain("scope", Logins.Address(Of(Logins.Apple, "x"), bound, "s", true));
        Assert.Contains("redirect_uri=" + Uri.EscapeDataString("https://channelcat2.github.io/VibeCast/login/phone/"), Logins.Address(Of(Logins.Apple, "x"), bound, "s", true));
    }
}
