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
}
