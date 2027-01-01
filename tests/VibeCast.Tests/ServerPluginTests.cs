using System.Net;
using System.Net.Http;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What a server offers its own people, and that it can never take the place of anything else.</summary>
public sealed class ServerPluginListTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "vibecast-served-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private static string List(string id, string url, string more = "") => $$"""{ "plugins": [ { "id": "{{id}}", "name": "Mine", {{more}} "versions": [ { "version": "1.0.0", "api": 1, "url": "{{url}}", "sha256": "{{new string('0', 64)}}", "size": 5 } ] } ] }""";
    private static PluginRegistry Public(params string[] ids) => new([.. ids.Select(i => new PluginEntry(i, i, "", $"https://github.com/a/{i}") { Versions = [new("1.0.0", 1, "x", "", 1)] })]);
    private static PluginRegistry Served(string server, params string[] ids) => new([.. ids.Select(i => new PluginEntry(i, i, "", "") { Server = server, Versions = [new("9.0.0", 1, "x", "", 1)] })]);
    private static Dictionary<string, string?> Here(params (string Id, string? From)[] all) => all.ToDictionary(a => a.Id, a => a.From);

    [Theory]
    [InlineData("mine/mine-1.0.0.zip", true)]
    [InlineData("other/mine-1.0.0.zip", false)]
    [InlineData("mine/../other/x.zip", false)]
    [InlineData("mine/.hidden", false)]
    [InlineData("https://evil.example/x.zip", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("mine\\\\x.zip", false)]
    [InlineData("mine/", false)]
    public void OnlyFilesInThePluginsOwnFolder(string url, bool good) => Assert.Equal(good ? 1 : 0, PluginRegistry.ReadServer(List("mine", url), "s1").Plugins.Count);

    [Fact]
    public void AListCannotSayWhereItIsFrom()
    {
        Assert.Equal("s1", PluginRegistry.ReadServer(List("mine", "mine/a.zip", "\"server\": \"s2\","), "s1").Plugins.Single().Server);
        var hub = List("mine", "https://github.com/a/mine/releases/download/v1/a.zip", "\"server\": \"s2\", \"repo\": \"https://github.com/a/mine\",");
        Assert.Null(PluginRegistry.Read(hub).Plugins.Single().Server);
    }

    [Fact]
    public void AServerNeverTakesOverWhatCameFromElsewhere()
    {
        string? From(PluginRegistry r, string id) => r.Plugins.SingleOrDefault(p => p.Id == id) is { } p ? p.Server ?? "public" : null;
        // Not here yet: the public list goes first, and what only the server has is offered.
        var list = Public("retro").With(Served("s1", "retro", "mine"), Here());
        Assert.Equal("public", From(list, "retro"));
        Assert.Equal("s1", From(list, "mine"));
        // Here from the public list, also when that has it no more.
        Assert.Equal("public", From(Public("retro").With(Served("s1", "retro"), Here(("retro", null))), "retro"));
        Assert.Null(From(Public().With(Served("s1", "retro"), Here(("retro", null))), "retro"));
        // Here from a server: only that one updates it.
        Assert.Equal("s1", From(Public("mine").With(Served("s1", "mine"), Here(("mine", "s1"))), "mine"));
        Assert.Null(From(Public("mine").With(Served("s2", "mine"), Here(("mine", "s1"))), "mine"));
    }

    [Fact]
    public void RemembersWhereAPluginCameFrom()
    {
        var store = new PluginStore(_folder);
        store.Enter("mine", "1.0.0", false, "s1");
        store.Await([("mine", "2.0.0", false, "s1")]);
        var again = new PluginStore(_folder).States;
        Assert.Equal("s1", again.Plugins["mine"].Server);
        Assert.Equal("s1", again.Coming["mine"].Server);
        store.Enter("mine", "1.0.1", false);
        Assert.Null(new PluginStore(_folder).States.Plugins["mine"].Server);
    }
}

public sealed class ServerPluginTests : ServerTestsShared
{
    private static string List(string id, string url, string more = "") => $$"""{ "plugins": [ { "id": "{{id}}", "name": "Mine", {{more}} "versions": [ { "version": "1.0.0", "api": 1, "url": "{{url}}", "sha256": "{{new string('0', 64)}}", "size": 5 } ] } ] }""";

    /// <summary>Writes another list. Two within the same moment have the same time, which the server goes by.</summary>
    private static async Task Until(string folder, string list, Func<Task<bool>> seen)
    {
        var file = Path.Combine(folder, ServerFiles.Registry);
        var before = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : default;
        await File.WriteAllTextAsync(file, list);
        File.SetLastWriteTimeUtc(file, before.AddSeconds(5) is var later && later > DateTime.UtcNow ? later : DateTime.UtcNow);
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        while (!await seen()) await Task.Delay(100, stop.Token);
    }

    [Fact]
    public async Task OnlyItsPeopleGetWhatTheServerOffers()
    {
        using var owner = new ServerClient(_server.Address);
        await owner.Join("PC", await _server.Setup());
        await owner.Add(new("Ann", "bear", 1));
        async Task<string> Text(ServerClient c, string path, long from = 0, long? count = null) { using var r = new StreamReader(await c.Read(path, from, count)); return await r.ReadToEndAsync(); }

        Assert.Empty(PluginRegistry.ReadServer(await Text(owner, ServerFiles.List), "s").Plugins);

        var folder = Directory.CreateDirectory(Path.Combine(_server.Data, ServerFiles.Folder)).FullName;
        Directory.CreateDirectory(Path.Combine(folder, "mine", "games"));
        await File.WriteAllTextAsync(Path.Combine(folder, "mine", "games", "piece"), "0123456789");
        await File.WriteAllTextAsync(Path.Combine(folder, ServerFiles.Registry), "{\"plugins\":[]} ");
        Assert.Equal("{\"plugins\":[]} ", await Text(owner, ServerFiles.List));
        // What is not in the list, or not yet, is for nobody, and the list itself is no such file.
        foreach (var path in new[] { "mine/games/piece", "MINE/games/piece", ServerFiles.Registry }) Assert.Equal(HttpStatusCode.NotFound, await Refused(owner.Read(ServerFiles.File(path))));
        await Until(folder, List("mine", "mine/a.zip"), async () => await Text(owner, ServerFiles.List) is var l && l.Contains("mine"));

        var (guest, _) = await Come(owner, "Bo", Level.Guest);
        using (guest)
        {
            Assert.Equal("0123456789", await Text(guest, ServerFiles.File("mine/games/piece")));
            Assert.Equal("345", await Text(guest, ServerFiles.File("mine/games/piece"), 3, 3));
            // Nothing outside the folder, however it is written, and nothing that isn't there.
            foreach (var path in new[] { "../server.json", "mine/../../server.json", "mine\\..\\..\\server.json", Path.Combine(_server.Data, "server.json"), "mine", "mine/none" })
                Assert.Equal(HttpStatusCode.NotFound, await Refused(guest.Read(ServerFiles.File(path))));
        }

        using var stranger = new ServerClient(_server.Address, owner.Pin, "nobody");
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(stranger.Read(ServerFiles.List)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(stranger.Read(ServerFiles.File("mine/games/piece"))));
    }

    [Fact]
    public async Task ARestrictedOneIsOnlyForWhomTheOwnerChose()
    {
        using var owner = new ServerClient(_server.Address);
        await owner.Join("PC", await _server.Setup());
        await owner.Add(new("Ann", "bear", 1));
        var (abe, _) = await Come(owner, "Abe", Level.Admin);
        var (mia, miaId) = await Come(owner, "Mia", Level.Member);
        var (gus, gusId) = await Come(owner, "Gus", Level.Guest);
        using var three = new Together(abe, mia, gus);
        async Task<string> Text(ServerClient c, string path) { using var r = new StreamReader(await c.Read(path)); return await r.ReadToEndAsync(); }
        async Task Gets(ServerClient c) { Assert.Contains("mine", await Text(c, ServerFiles.List)); Assert.Equal("0123", await Text(c, ServerFiles.File("mine/a.zip"))); }
        async Task Not(ServerClient c)
        {
            Assert.DoesNotContain("mine", await Text(c, ServerFiles.List));
            foreach (var path in new[] { "mine/a.zip", "MINE/a.zip" }) Assert.Equal(HttpStatusCode.Forbidden, await Refused(c.Read(ServerFiles.File(path))));
        }

        var folder = Directory.CreateDirectory(Path.Combine(_server.Data, ServerFiles.Folder, "mine")).Parent!.FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "mine", "a.zip"), "0123");
        await Until(folder, List("mine", "mine/a.zip", "\"restricted\": true,"), async () => (await Text(owner, ServerFiles.List)).Contains("mine"));

        // Off for everybody at first, and only the owner changes that.
        await Gets(owner);
        await Not(mia);
        await Not(gus);
        var family = (await owner.AddGroup("Family")).Groups!.Single(g => g.Name == "Family").Id;
        foreach (var group in new[] { family, Permissions.Members }) Assert.Equal(HttpStatusCode.Forbidden, await Refused(abe.Allow(group, "plugin.mine", true)));
        await owner.Allow(family, "plugin.mine", true);
        await Not(mia);
        await owner.SetGroups(miaId, [family]);
        await Gets(mia);
        // A guest gets nothing restricted, whatever the groups say.
        await owner.SetGroups(gusId, [family]);
        await owner.Allow(Permissions.Guests, "plugin.mine", true);
        await Not(gus);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(abe.Allow(family, "plugin.mine", false)));
        // Nor does an admin change it by resetting the group, which is how the rest of it goes back.
        await abe.Allow(family, Permissions.Invite, true);
        Assert.DoesNotContain(Permissions.Invite, (await abe.ResetGroup(family)).Groups!.Single(g => g.Id == family).May);
        await Gets(mia);
        await owner.ResetGroup(family);
        await Not(mia);

        // What the plugin itself adds to the groups opens nothing, as any admin can change that.
        await owner.AddPermissions("mine", new("Mine", [new("something", "Do something", "")]));
        await abe.Allow(family, "mine.something", true);
        await Not(mia);

        // Anything but a clear no closes it.
        await Until(folder, List("mine", "mine/a.zip", "\"restricted\": \"no\", \"note\": 1,"), async () => (await Text(owner, ServerFiles.List)).Contains("note"));
        await Not(mia);
        await Until(folder, List("mine", "mine/a.zip", "\"restricted\": false,"), async () => (await Text(mia, ServerFiles.List)).Contains("mine"));
        await Gets(gus);
    }

    private sealed class Together(params IDisposable[] all) : IDisposable { public void Dispose() { foreach (var a in all) a.Dispose(); } }
}

/// <summary>Who may have a restricted plugin because of what the owner shares of it.</summary>
public sealed class ServerSharedPluginTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("vibecast-shared").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private (global::VibeCast.Server.Store Store, global::VibeCast.Server.Connections Shared, Func<string, bool[]> May, Func<Level, string, string> Come) Server()
    {
        File.WriteAllText(Path.Combine(_folder, ServerFiles.Registry), """{ "plugins": [ { "id": "abc", "name": "A", "restricted": true }, { "id": "abcd", "name": "B", "restricted": true } ] }""");
        var (store, offers) = (new global::VibeCast.Server.Store(_folder), new global::VibeCast.Server.Offers(_folder));
        var shared = new global::VibeCast.Server.Connections(_folder, store, _ => true);
        // abc.use is what a plugin adds to the groups by itself.
        store.Offered = () => offers.Permissions.Concat(shared.Offered).Append(new("abc.use", "Use it", "", false, false));
        string Come(Level level, string name) { var d = store.Of(store.Admit("PC", level)!)!.Id; store.Add(d, new Profile(name, "fox", 0)); return d; }
        Come(Level.Member, "Ann");
        return (store, shared, d => [offers.May(store, shared, d, "abc"), offers.May(store, shared, d, "abcd")], Come);
    }

    [Theory]
    [InlineData("connect.abc.use", true, false)]
    [InlineData("connect.abcd.use", false, true)]
    [InlineData("plugin.abc", true, false)]
    [InlineData("plugin.abcd", false, true)]
    [InlineData("abc.use", false, false)]
    public void OnlyThePluginItselfIsOpened(string permission, bool abc, bool abcd)
    {
        var (store, shared, may, come) = Server();
        foreach (var kind in new[] { "abc.use", "abcd.use" }) Assert.Null(shared.Share(kind, new AccessShare(true, "Queue", "", "")));
        var (mia, gus) = (come(Level.Member, "Mia"), come(Level.Guest, "Gus"));
        Assert.Equal([false, false], may(mia));
        Assert.Null(store.Allow(Permissions.Members, permission, true, true));
        Assert.Null(store.Allow(Permissions.Guests, permission, true, true));
        Assert.Equal([abc, abcd], may(mia));
        Assert.Equal([false, false], may(gus));
        // Somebody let in as a member who hasn't said who they are.
        Assert.Equal([false, false], may(store.Of(store.Admit("PC", Level.Member)!)!.Id));
    }

    [Fact]
    public void WhatIsNoLongerSharedClosesItAgain()
    {
        var (store, shared, may, come) = Server();
        var share = new AccessShare(true, "Queue", "", "");
        var (mia, bo) = (come(Level.Member, "Mia"), come(Level.Member, "Bo"));
        shared.Share("abc.use", share);
        store.Allow(Permissions.Members, "connect.abc.use", true, true);
        Assert.Equal([true, false], may(mia));
        // The group still has the permission each time.
        shared.Share("abc.use", share with { On = false });
        Assert.Equal([false, false], may(mia));
        shared.Share("abc.use", share);
        shared.Let(store.User(mia)!.Id, "abc.use", false);
        Assert.Equal([false, false], may(mia));
        Assert.Equal([true, false], may(bo));
    }
}
