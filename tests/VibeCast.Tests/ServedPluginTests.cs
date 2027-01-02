using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Adding a plugin from a server on purpose, also in place of the one from the public list.</summary>
public sealed class ServedPluginTests : IDisposable
{
    private const string Id = "mine", Here = "s1";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "vibecast-servedplugins-" + Guid.NewGuid().ToString("N"));
    private string Saved => Path.Combine(_folder, "plugin-data", Id, "connection.json");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private static PluginRegistry Public(params string[] ids) => new([.. ids.Select(i => new PluginEntry(i, i, "", $"https://github.com/a/{i}") { Versions = [new("1.0.1", 1, "x", "", 1)] })]);

    /// <param name="inside">The id that the package says it has.</param>
    private static (PluginRegistry List, byte[] File) Served(string version, string server = Here, string inside = Id, int api = 1, int apiInside = 0, string? needs = null)
    {
        var file = new MemoryStream();
        var requires = needs is null ? "{}" : $$"""{ "{{needs}}": "1.0.0" }""";
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
            foreach (var (name, text) in new[] { ("plugin.json", $$"""{ "id": "{{inside}}", "name": "Mine", "version": "{{version}}", "api": {{(apiInside == 0 ? api : apiInside)}}, "assembly": "a.dll", "requires": {{requires}} }"""), ("a.dll", "code of " + version) })
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(text);
            }
        var release = new PluginRelease(version, api, $"{Id}/{Id}-{version}.zip", Convert.ToHexString(SHA256.HashData(file.ToArray())), file.Length);
        if (needs is not null) release.Requires = new() { [needs] = "1.0.0" };
        return (new([new(Id, "Mine", "", "") { Server = server, Versions = [release] }]), file.ToArray());
    }

    /// <summary>Has it in version 1.0.1, with something it saved beside the folder of the plugins, as VibeCast does.</summary>
    private PluginStore Installed(string? from = null, bool on = true)
    {
        var store = new PluginStore(Path.Combine(_folder, "plugins"));
        var (list, file) = Served("1.0.1");
        store.Install(new MemoryStream(file), list.Plugins[0] with { Server = from }, list.Plugins[0].Versions[0], false);
        store.States.Plugins[Id].Enabled = on;
        store.Save();
        Directory.CreateDirectory(Path.GetDirectoryName(Saved)!);
        File.WriteAllText(Saved, "what it saved");
        return store;
    }
    private PluginState? State() => new PluginStore(Path.Combine(_folder, "plugins")).States.Plugins.GetValueOrDefault(Id);
    private static Task<string?> Add(PluginStore store, (PluginRegistry List, byte[] File) served, PluginRegistry? listed, bool replace, string server = Here) =>
        ServedPlugins.Add(store, served.List, listed, Id, server, replace, 1, 1, (_, _) => Task.FromResult<Stream>(new MemoryStream(served.File)));
    private void AsBefore(PluginStore store)
    {
        foreach (var s in new[] { State(), store.States.Plugins[Id] }) Assert.Equal(new PluginState { Version = "1.0.1", Enabled = true }, s);
        Assert.Equal("code of 1.0.1", File.ReadAllText(Path.Combine(store.FolderOf(Id, "1.0.1"), "a.dll")));
        Assert.Equal("what it saved", File.ReadAllText(Saved));
        Assert.Equal(["1.0.1"], Directory.GetDirectories(Path.Combine(_folder, "plugins", Id)).Select(Path.GetFileName));
    }

    [Fact]
    public void AServerListOnlyLastsWhileTheSamePersonHasTheSameAccess()
    {
        var rights = new Rights(false, false, false, false, false, false) { All = [Permissions.Offered(Id)] };
        var member = new Person("mia", "Mia", "bear", 1) { Level = Level.Member };
        var state = new ServerState("Home", "PC", member.Id, [member]) { May = rights };
        var list = new ServerPluginList(Here, state);
        Assert.True(list.Matches(Here, state with { May = rights with { All = [Permissions.Invite, Permissions.Offered(Id)] } }));
        Assert.False(list.Matches("s2", state));
        Assert.False(list.Matches(Here, state with { Me = "gus" }));
        Assert.False(list.Matches(Here, state with { People = [member with { Level = Level.Guest }] }));
        var outside = state with { May = rights with { All = [] } };
        Assert.False(list.Matches(Here, outside));
        var shared = outside with { Connect = new([new("mine.music", "")], 0) };
        Assert.False(new ServerPluginList(Here, shared).Matches(Here, outside));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TakesThePlaceOfThePublicOneWhenAskedTo(bool on)
    {
        var store = Installed(on: on);
        // A public version that waits for a newer VibeCast must not bring the old way of updating back.
        store.Await([(Id, "1.5.0", false, null)]);
        Assert.Null(await Add(store, Served("1.1.0"), Public(), true));
        Assert.Equal(new PluginState { Version = "1.1.0", Enabled = on, Server = Here }, State());
        Assert.Empty(new PluginStore(Path.Combine(_folder, "plugins")).States.Coming);
        Assert.Equal("code of 1.1.0", File.ReadAllText(Path.Combine(store.FolderOf(Id, "1.1.0"), "a.dll")));
        Assert.Equal("what it saved", File.ReadAllText(Saved));
        // The old one still runs until the next start.
        Assert.True(Directory.Exists(store.FolderOf(Id, "1.0.1")));

        // From now on updates come from that server and from nowhere else.
        store = new PluginStore(Path.Combine(_folder, "plugins"));
        var from = store.States.Plugins.ToDictionary(p => p.Key, p => p.Value.Server);
        Assert.Equal(Here, Assert.Single(Public(Id).With(Served("1.2.0").List, from).Plugins).Server);
        Assert.Empty(Public(Id).With(Served("1.2.0", "s2").List, from).Plugins);
        Assert.Contains("another VibeCast server", await Add(store, Served("1.2.0", "s2"), Public(), true, "s2"));
        Assert.Null(await Add(store, Served("1.2.0"), Public(), false));
        Assert.Equal(new PluginState { Version = "1.2.0", Enabled = on, Server = Here }, State());
        Assert.Equal("what it saved", File.ReadAllText(Saved));
        Assert.Equal("code of 1.2.0", File.ReadAllText(Path.Combine(store.FolderOf(Id, "1.2.0"), "a.dll")));
    }

    [Fact]
    public async Task NeverWithoutBeingAskedTo()
    {
        var store = Installed();
        foreach (var listed in new[] { Public(), Public(Id), null }) Assert.Contains("already installed from VibeCast's public list", await Add(store, Served("1.1.0"), listed, false));
        AsBefore(store);
        Assert.True(ServedPlugins.IsPublic(store.States, Public(), Id));
    }

    [Fact]
    public async Task WhatGoesWrongChangesNothing()
    {
        var store = Installed();
        var good = Served("1.1.0");
        await Assert.ThrowsAsync<HttpRequestException>(() => ServedPlugins.Add(store, good.List, Public(), Id, Here, true, 1, 1, (_, _) => throw new HttpRequestException("gone")));
        AsBefore(store);
        // Broken off, other bytes of the same length, another plugin, and another contract than the list says.
        foreach (var wrong in new[] { (good.List, good.File[..^5]), (good.List, [.. good.File[..^1], (byte)(good.File[^1] ^ 1)]), Served("1.1.0", inside: "other"), Served("1.1.0", apiInside: 2) })
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => Add(store, wrong, Public(), true));
            AsBefore(store);
        }
        Assert.Contains("requires a newer version of VibeCast", await Add(store, Served("1.1.0", api: 2), Public(), true));
        Assert.Contains("needs a newer version on the server", await Add(store, Served("1.0.1"), Public(), true));
        Assert.Contains("needs a newer version on the server", await Add(store, Served("0.9.0"), Public(), true));
        Assert.Contains("doesn't have the plugin for you", await Add(store, (new([]), []), Public(), true));
        Assert.Contains("doesn't have the plugin for you", await Add(store, good, Public(), true, "s2")); // The list is of another server.
        AsBefore(store);
    }

    [Fact]
    public async Task WhatCannotBeSavedChangesNothing()
    {
        var store = Installed();
        using (new FileStream(Path.Combine(_folder, "plugins", "plugins.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var e = await Record.ExceptionAsync(() => Add(store, Served("1.1.0"), Public(), true));
            Assert.True(e is IOException or UnauthorizedAccessException, e?.ToString());
        }
        Assert.Equal((null, "1.0.1"), (store.States.Plugins[Id].Server, store.States.Plugins[Id].Version));
        Assert.Equal(("1.0.1", null), (State()!.Version, State()!.Server));
    }

    [Fact]
    public async Task ANewOneUnderThePublicNameOnlyWhenAskedTo()
    {
        var store = new PluginStore(Path.Combine(_folder, "plugins"));
        Assert.Contains("is in VibeCast's public list", await Add(store, Served("1.1.0"), Public(Id), false));
        Assert.Contains("Can't reach GitHub", await Add(store, Served("1.1.0"), null, false)); // Nobody knows then whether it is one.
        Assert.Empty(store.States.Plugins);
        Assert.Null(await Add(store, Served("1.1.0"), Public("other"), false));
        Assert.Equal(Here, State()!.Server);
    }

    [Fact]
    public async Task ItDoesNotReplaceWhatItNeeds()
    {
        var store = new PluginStore(Path.Combine(_folder, "plugins"));
        var served = Served("1.1.0", needs: "helper");
        var helper = new PluginEntry("helper", "Helper", "", "") { Server = Here, Versions = [new("1.0.0", 1, "helper/a.zip", "", 1)] };
        Assert.Contains("requires Helper", await Add(store, (new([.. served.List.Plugins, helper]), served.File), Public("helper"), true));
        Assert.Contains("isn't available", await Add(store, served, Public("helper"), true));
        Assert.Empty(store.States.Plugins);
    }

    [Fact]
    public async Task WhatItSavedStaysWhenItIsRemovedAndAddedFromAServer()
    {
        var store = Installed();
        store.Remove(Id);
        Assert.Null(State());
        Assert.False(Directory.Exists(Path.Combine(_folder, "plugins", Id)));
        Assert.Equal("what it saved", File.ReadAllText(Saved));
        Assert.Null(await Add(store, Served("1.0.1"), Public(), false));
        Assert.Equal(new PluginState { Version = "1.0.1", Enabled = true, Server = Here }, State());
        Assert.Equal("what it saved", File.ReadAllText(Saved));
    }
}
