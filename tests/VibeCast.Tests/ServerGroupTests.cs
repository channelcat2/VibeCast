using System.Net;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Groups and what they may do. What counts is what the server refuses, not what VibeCast shows.</summary>
public class ServerGroupTests : ServerTestsShared
{
    private async Task<ServerClient> Owner()
    {
        var c = new ServerClient(_server.Address);
        await c.Join("One", await _server.Setup());
        await c.Add(new("Ann", "fox", 0));
        return c;
    }
    private static async Task No(Task asked) => Assert.Equal(HttpStatusCode.Forbidden, await Refused(asked));
    private static Task Games(ServerClient c) => c.Send<SharedIndex>(HttpMethod.Get, "v1/games");

    [Fact]
    public async Task Groups_add_to_what_the_role_gives()
    {
        using var owner = await Owner();
        var (mia, miaId) = await Come(owner, "Mia", Level.Member);
        var (gus, gusId) = await Come(owner, "Gus", Level.Guest);
        var (abe, abeId) = await Come(owner, "Abe", Level.Admin);
        using var _ = mia; using var __ = gus; using var ___ = abe;

        // As it was before there were groups.
        var admin = await owner.Admin();
        Assert.Equal([Permissions.Guests, Permissions.Members], admin.Groups!.Select(g => g.Id));
        List<string> people = [Permissions.Messages, Permissions.Friends, Permissions.Activity];
        Assert.Equal([Permissions.Use, .. people], admin.Groups![0].May);
        Assert.Equal([Permissions.Use, Permissions.Party, Permissions.PartyGuests, .. people, Permissions.AddGames, Permissions.ShareSaves], admin.Groups[1].May);
        Assert.True(admin.PartyGuests);

        // Only admins see or change them.
        await No(mia.AddGroup("Mine"));
        await No(mia.Allow(Permissions.Members, Permissions.Invite, true));
        await No(mia.SetGroups(miaId, []));
        await No(mia.PartyGuests(false));
        await No(mia.AddPermissions("retro", new("Retro games", [])));
        await No(mia.SetLogin(new(false)));
        Assert.All((await mia.State()).People, p => Assert.True(p.Groups is null && p.Logins is null));

        admin = await abe.AddGroup(" Family\n ");
        var family = admin.Groups![2];
        Assert.Equal(("Family", 0, false), (family.Name, family.May.Count, family.Fixed));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(owner.AddGroup("family")));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.AddGroup(" ")));
        await No(owner.DeleteGroup(Permissions.Members));
        await No(owner.RenameGroup(Permissions.Guests, "X"));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(owner.Allow(family.Id, "no.such", true)));

        // A guest in a group that may.
        await No(gus.Party(new(PartyDo.Invite, miaId)));
        await abe.Allow(family.Id, Permissions.Party, true);
        await abe.Allow(family.Id, Permissions.Invite, true);
        Assert.Equal([family.Id], (await abe.SetGroups(gusId, [family.Id, Permissions.Members, "nothing"])).People.Single(p => p.Id == gusId).Groups);
        Assert.True((await gus.State()).May!.Host);
        await gus.Party(new(PartyDo.Invite, miaId));
        // Never more than their own role can give, and no groups.
        await gus.Invite(new InviteAsk(Level.Guest));
        await No(gus.Invite(new InviteAsk(Level.Member)));
        await No(gus.Invite(new InviteAsk(Level.Guest) { Groups = [family.Id] }));
        await No(gus.Admin());
        // Admins are managed by the owner alone.
        await No(abe.SetGroups(abeId, []));

        // What somebody gave out while they could counts no more, except for their own other device.
        Assert.NotEmpty((await gus.Send<List<Invite>>(HttpMethod.Get, "v1/invites")));
        await gus.Invite(new InviteAsk(Level.None, true));
        await abe.Allow(family.Id, Permissions.Invite, false);
        Assert.Equal([gusId], (await gus.Send<List<Invite>>(HttpMethod.Get, "v1/invites")).Select(i => i.For));

        // It can come with the invitation, and is gone with the group.
        using var new_ = new ServerClient(_server.Address);
        await new_.Join("New", (await abe.Invite(new InviteAsk(Level.Guest) { Groups = [family.Id] })).Code);
        Assert.True((await new_.Add(new("Nia", "owl", 1))).May!.Host);
        await abe.DeleteGroup(family.Id);
        Assert.False((await new_.State()).May!.Host);
        Assert.All((await owner.State()).People, p => Assert.Empty(p.Groups!));

        // The two switches from before are the same as the permissions of the members.
        Assert.True((await owner.Set(new("Home", true, false))).May!.Invite);
        Assert.Contains(Permissions.Invite, (await owner.Admin()).Groups![1].May);
        await owner.ResetGroup(Permissions.Members);
        Assert.Equal((false, true), (await owner.Admin()).Options is var o ? (o.MembersInvite, o.MembersAddGames) : default);
    }

    [Fact]
    public async Task A_group_that_may_not_use_the_server_gets_nothing_from_it()
    {
        using var owner = await Owner();
        var (gus, gusId) = await Come(owner, "Gus", Level.Guest);
        using var _ = gus;
        await gus.Say(new((await owner.State()).Me!, "Hi"));
        await owner.Party(new(PartyDo.Invite, gusId));
        await gus.Party(new(PartyDo.Join, (await gus.State()).Calls!.Single().Party));
        using var wait = new CancellationTokenSource(60_000);
        using var live = new LiveSocket(await gus.Open(wait.Token));

        await owner.Allow(Permissions.Guests, Permissions.Use, false);
        while (await live.Receive(wait.Token) is { } m) if (m.State?.Closed is not null) break; // It hears so at once.
        var state = await gus.State();
        Assert.Contains("group", state.Closed);
        Assert.Equal([gusId], state.People.Select(p => p.Id));
        Assert.Null(state.Party);
        Assert.Single((await owner.State()).Party!.Members);
        await No(Games(gus));
        await No(gus.Messages(null));
        await No(gus.Party(new(PartyDo.Invite, state.Me)));
        await No(gus.Read(ServerFiles.List));
        await No(gus.Say(new(state.Me, "x")));
        // Somebody who steps back from their profile gets no further.
        await gus.Use(null);
        await No(Games(gus));
        await gus.Use(gusId);

        await owner.Allow(Permissions.Guests, Permissions.Use, true);
        Assert.Null((await gus.State()).Closed);
        await Games(gus);
        // The owner and admins are never closed out.
        await owner.Allow(Permissions.Members, Permissions.Use, false);
        await Games(owner);
    }

    [Fact]
    public async Task Plugins_add_permissions_that_the_server_keeps()
    {
        using var owner = await Owner();
        var (mia, miaId) = await Come(owner, "Mia", Level.Member);
        using var _ = mia;
        await Games(mia);

        PluginPermissions Of(params PluginPermission[] all) => new("Retro games", [.. all]);
        // Not everything can be covered, and none can pass for the server's own.
        foreach (var bad in new[] { Of(new PluginPermission("library", "Library", "") { Covers = ["state"] }), Of(new PluginPermission("../x", "X", "")), Of(new PluginPermission("a", " ", "")), Of(new("a", "A", ""), new("a", "B", "")) })
            Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.AddPermissions("retro", bad)));
        foreach (var bad in new[] { "server", "party", "games", "Retro", "a.b" }) Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.AddPermissions(bad, Of())));

        var library = Of(new PluginPermission("library", "Use the retro library", "Play the games on this server.") { Covers = ["games"] });
        var admin = await owner.AddPermissions("retro", library);
        Assert.Equal("Retro games", admin.Permissions!.Single(p => p.Id == "retro.library").Of);
        Assert.All(admin.Groups!, g => Assert.Contains("retro.library", g.May)); // Nothing changes until an admin wants it.
        await Games(mia);

        await owner.Allow(Permissions.Members, "retro.library", false);
        await No(Games(mia));
        await No(mia.Send<SharedIndex>(HttpMethod.Get, "V1/Games"));
        await No(mia.Read("v1/games/file?path=One.sfc"));
        await No(mia.Write("v1/games/file?path=One.sfc&time=0", new MemoryStream(new byte[100])));
        Assert.DoesNotContain("retro.library", (await mia.State()).May!.All!);
        await Games(owner);
        // A newer version of the plugin keeps what was decided, and so does a restart.
        await owner.AddPermissions("retro", Of(library.All[0] with { Name = "Retro library" }, new("more", "More", "", false, false)));
        await _server.Stop();
        await _server.Start();
        await No(Games(mia));
        var players = (await owner.AddGroup("Players")).Groups![2].Id;
        await owner.Allow(players, "retro.library", true);
        await owner.SetGroups(miaId, [players]);
        await Games(mia);

        // Plugins of the server itself have one each.
        var folder = Directory.CreateDirectory(Path.Combine(_server.Data, ServerFiles.Folder, "mine")).Parent!.FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "mine", "piece"), "0123");
        await File.WriteAllTextAsync(Path.Combine(folder, ServerFiles.Registry), """{ "schema": 1, "plugins": [ { "id": "mine", "name": "My games", "versions": [] }, { "id": "other", "name": "Other", "versions": [] } ] }""");
        async Task<string> Text(ServerClient c, string path) { using var r = new StreamReader(await c.Read(path)); return await r.ReadToEndAsync(); }
        Assert.Contains("mine", await Text(mia, ServerFiles.List));
        Assert.Equal("0123", await Text(mia, ServerFiles.File("mine/piece")));
        Assert.Contains((await owner.Admin()).Permissions!, p => p is { Id: "plugin.mine", Name: "Use My games" });
        await owner.Allow(Permissions.Members, "plugin.mine", false);
        var list = await Text(mia, ServerFiles.List);
        Assert.Contains("other", list);
        Assert.DoesNotContain("mine", list);
        await No(mia.Read(ServerFiles.File("mine/piece")));
        await No(mia.Read(ServerFiles.File("MINE/piece"))); // Windows finds it like that too.
        Assert.Equal("0123", await Text(owner, ServerFiles.File("mine/piece")));
    }

    [Fact]
    public void Nobody_pushes_out_the_devices_of_others()
    {
        var data = Directory.CreateTempSubdirectory("vibecast-devices").FullName;
        try
        {
            var store = new global::VibeCast.Server.Store(data);
            string Come(Level level, string? person = null) => store.Of(store.Admit("PC", level, person)!)!.Id;
            store.Add(Come(Level.Member), new Profile("Ann", "fox", 0));
            var mia = Come(Level.Member);
            store.Add(mia, new Profile("Mia", "cat", 1));
            var gus = store.Add(Come(Level.Guest), new Profile("Gus", "owl", 2))!;
            for (var i = 0; i < global::VibeCast.Server.Store.MostDevices + 5; i++) Come(Level.None, gus.Id);
            Assert.Equal(global::VibeCast.Server.Store.MostDevices, store.Devices.Count);
            Assert.NotNull(store.Device(mia));
        }
        finally { Directory.Delete(data, true); }
    }

    [Fact]
    public async Task Parties_have_guests_only_where_that_is_allowed()
    {
        using var owner = await Owner();
        var (mia, _) = await Come(owner, "Mia", Level.Member);
        using var __ = mia;
        using var http = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true }) { BaseAddress = new($"https://{_server.Address}") };
        async Task<HttpStatusCode> Come_(string code) => (await http.PostAsync("/phone/api/join", new StringContent(JsonSerializer.Serialize(new { code, name = "Pat" }), System.Text.Encoding.UTF8, "application/json"))).StatusCode;

        var code = (await mia.Phone(true)).Code;
        Assert.Equal(HttpStatusCode.OK, await Come_(code));
        Assert.Single((await mia.State()).Party!.Phones!);
        await owner.PartyGuests(false);
        Assert.Empty((await mia.State()).Party!.Phones!); // They are out at once, and the code is over.
        Assert.Equal(HttpStatusCode.Forbidden, await Come_(code));
        await No(mia.Phone(true));
        await No(owner.Phone(true));
        await mia.Phone(false); // Their own phone is no guest.

        await owner.PartyGuests(true);
        await owner.Allow(Permissions.Members, Permissions.PartyGuests, false);
        await No(mia.Phone(true));
        await owner.Phone(true);
    }
}

/// <summary>The data of a server from before there were groups. Nobody may notice the update.</summary>
public sealed class ServerUpgradeTests : ServerTestsShared
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task An_older_servers_people_can_do_what_they_could(bool invite, bool games)
    {
        await _server.Stop();
        var file = Path.Combine(_server.Data, "server.json");
        File.Delete(Path.Combine(_server.Data, "setup-code.txt"));
        string Token(string of) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(of)));
        // As 0.1.319 writes it. The third device is from an invitation nobody has made a profile with.
        await File.WriteAllTextAsync(file, $$"""
            {"Id":"0011223344556677","People":[
              {"Id":"a1","Name":"Ann","Face":"fox","Colour":3,"Owner":true,"Level":4,"Avatar":"fox:hat"},
              {"Id":"b2","Name":"Ben","Face":"bear","Colour":1,"Owner":false,"Level":2,"Avatar":null},
              {"Id":"c3","Name":"Cy","Face":"cat","Colour":2,"Owner":false,"Level":1,"Avatar":null}],
             "Devices":[
              {"Id":"d1","Name":"PC","Token":"{{Token("ta")}}","Person":"a1","Mine":["a1"],"Level":2},
              {"Id":"d2","Name":"TV","Token":"{{Token("tb")}}","Person":"b2","Mine":["b2"],"Level":2},
              {"Id":"d3","Name":"Den","Token":"{{Token("tc")}}","Person":"c3","Mine":["c3"],"Level":1},
              {"Id":"d4","Name":"New","Token":"{{Token("td")}}","Person":null,"Mine":[],"Level":2}],
             "Title":"Home","MembersInvite":{{(invite ? "true" : "false")}},"Remote":null,"MembersAddGames":{{(games ? "true" : "false")}}}
            """);
        await _server.Start();
        using var hello = new ServerClient(_server.Address);
        await hello.Hello();
        ServerClient As(string token) => new(_server.Address, hello.Pin, token);
        using var ann = As("ta"); using var ben = As("tb"); using var cy = As("tc"); using var den = As("td");

        var (a, b, c) = (await ann.State(), await ben.State(), await cy.State());
        Assert.All(new[] { a, b, c }, s => Assert.Null(s.Closed));
        Assert.Equal(["Ann", "Ben", "Cy"], b.People.Select(p => p.Name));
        Assert.Equal("fox:hat", a.People[0].Avatar);
        Assert.Equal(new Rights(true, true, true, true, true, true), a.May! with { All = null, Known = null });
        Assert.Equal(new Rights(invite, games, true, true, false, true), b.May! with { All = null, Known = null });
        Assert.Equal(new Rights(false, false, false, false, false, false), c.May! with { All = null, Known = null });
        Assert.False(b.Login!.Required || b.Login.Needed);
        foreach (var who in new[] { ann, ben, cy, den }) await who.Send<SharedIndex>(HttpMethod.Get, "v1/games");
        await ben.Phone(true);
        Assert.Equal(Level.Member, (await den.Add(new("Dee", "owl", 1))) is var s ? s.People.Single(p => p.Id == s.Me).Level : default);

        // And an older server still reads it, should somebody go back.
        var kept = JsonDocument.Parse(await File.ReadAllBytesAsync(file)).RootElement;
        Assert.Equal((invite, games, 4), (kept.GetProperty("MembersInvite").GetBoolean(), kept.GetProperty("MembersAddGames").GetBoolean(), kept.GetProperty("People").GetArrayLength()));
    }
}
