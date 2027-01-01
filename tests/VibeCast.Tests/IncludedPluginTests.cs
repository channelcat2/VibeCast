using System.IO.Compression;
using System.Security.Cryptography;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The video filters come without asking, once. What somebody decides about them stays. Journeys "included filters" goes through it in the app.</summary>
public sealed class IncludedPluginTests : IDisposable
{
    private const string Id = "filters";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "vibecast-included-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private PluginStore Again() => new(_folder);

    private static void Add(PluginStore store, string id, string version = "1.0.0", bool dependency = false)
    {
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
            foreach (var (name, text) in new[] { ("plugin.json", $$"""{ "id": "{{id}}", "name": "{{id}}", "version": "{{version}}", "api": 1, "assembly": "a.dll" }"""), ("a.dll", version) })
                using (var to = new StreamWriter(zip.CreateEntry(name).Open())) to.Write(text);
        store.Install(file, new(id, id, "", "https://github.com/someone/" + id), new(version, 1, "", Convert.ToHexString(SHA256.HashData(file.ToArray())), file.Length), dependency);
    }

    [Fact]
    public void Somebody_new_lacks_it_until_it_is_here()
    {
        Assert.True(Again().Lacks(Id));
        Assert.False(Again().Lacks("steam")); // Everything else is only for those who ask.
        Add(Again(), Id);
        Assert.False(Again().Lacks(Id));
        Assert.True(Again().States.Plugins[Id].Enabled);
    }

    [Fact]
    public void Plugins_json_of_an_older_version_is_read_as_before()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "plugins.json"), """{ "plugins": { "steam": { "version": "1.0.0", "enabled": true } }, "removed": null }""");
        Assert.True(Again().Lacks(Id));
        Assert.Equal(["steam"], Again().States.Plugins.Keys);
    }

    [Fact]
    public void Removed_stays_removed_until_somebody_adds_it()
    {
        Add(Again(), Id);
        Again().Remove(Id);
        Assert.False(Again().Lacks(Id));
        Add(Again(), "steam"); // Something else is added, and VibeCast starts again and again.
        Again().Clean();
        Assert.False(Again().Lacks(Id));
        Add(Again(), Id);
        Assert.Empty(Again().States.Removed);
    }

    [Fact]
    public void Turned_off_stays_off_also_after_an_update()
    {
        Add(Again(), Id);
        var store = Again();
        store.States.Plugins[Id].Enabled = false;
        store.Save();
        Assert.False(Again().Lacks(Id));
        Add(Again(), Id, "1.1.0");
        Assert.True(Again().States.Plugins[Id] is { Enabled: false, Version: "1.1.0" });
    }

    [Fact]
    public void It_stays_when_the_plugin_goes_that_brought_it()
    {
        var store = Again();
        Add(store, Id, dependency: true);
        Add(store, "helper", dependency: true);
        Assert.False(store.GoesAlong(Id));
        Assert.True(store.GoesAlong("helper"));
        // Removed first, and then back only because another plugin needs it: it goes with that one again.
        store.Remove(Id);
        Add(store, Id, dependency: true);
        Assert.True(Again().GoesAlong(Id));
        Add(store, Id, "1.1.0"); // An update is nobody's wish to have it.
        Assert.True(Again().GoesAlong(Id));
        store.Remove(Id);
        Assert.False(Again().Lacks(Id));
    }

    [Fact]
    public void A_removal_by_an_older_version_is_remembered()
    {
        Again().NoteRemoved(Id);
        Assert.False(Again().Lacks(Id));
    }

    [Theory]
    [InlineData("2026-12-26 19:13:39 filters: 1.4.0 started in 11 ms", true)]
    [InlineData("2026-12-26 19:13:39 filters: 1.4.0 added", true)]
    [InlineData("2026-12-26 19:13:39 filters: not added: The download failed.", false)]
    [InlineData("2026-12-26 19:13:39 filters: 1.4.0: only the changes did not work, so all of it is fetched: no", false)]
    [InlineData("2026-12-26 19:13:39 retro: 1.98.3 started in 300 ms", false)]
    [InlineData("2026-12-26 19:13:39 retro: filters: 1.4.0 added", false)]
    public void The_log_tells_what_was_here(string line, bool here) => Assert.Equal(here, Plugins.WasHere(["something else", line], Id));
}
