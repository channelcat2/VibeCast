using System.IO.Compression;
using System.Security.Cryptography;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class PluginTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "vibecast-plugins-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private static PluginEntry Entry(string id, params PluginRelease[] versions) => new(id, id, "", $"https://github.com/someone/{id}") { Versions = [.. versions] };
    private static PluginRelease Release(string id, string version, int api = 1, params (string Id, string Least)[] requires) =>
        new(version, api, $"https://github.com/someone/{id}/releases/download/v{version}/{id}.zip", new string('a', 64), 10) { Requires = requires.ToDictionary(r => r.Id, r => r.Least) };
    private static PluginManifest Manifest(string id, string version = "1.0.0", int api = 1, params (string Id, string Least)[] requires) =>
        new() { Id = id, Name = id, Version = version, Api = api, Assembly = id + ".dll", Requires = requires.ToDictionary(r => r.Id, r => r.Least) };

    private static (MemoryStream File, PluginRelease Release) Package(string id, string version, Action<ZipArchive>? more = null, string? manifest = null)
    {
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
        {
            Write(zip, "plugin.json", manifest ?? $$"""{ "id": "{{id}}", "name": "{{id}}", "version": "{{version}}", "api": 1, "assembly": "a.dll" }""");
            Write(zip, "a.dll", "code of " + version);
            more?.Invoke(zip);
        }
        return (file, new(version, 1, "", Convert.ToHexString(SHA256.HashData(file.ToArray())), file.Length));
    }
    private static void Write(ZipArchive zip, string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }

    [Theory]
    [InlineData("""{ "id": "a-b", "name": "A", "version": "1.2.3", "api": 1, "assembly": "A.dll" }""", true)]
    [InlineData("""{ "id": "../a", "name": "A", "version": "1.2.3", "api": 1, "assembly": "A.dll" }""", false)]
    [InlineData("""{ "id": "ab", "name": "A", "version": "1.2", "api": 1, "assembly": "A.dll" }""", false)]
    [InlineData("""{ "id": "ab", "name": "A", "version": "1.2.3", "api": 1, "assembly": "..\\A.dll" }""", false)]
    [InlineData("""{ "id": "ab", "name": "A", "version": "1.2.3", "api": 1, "assembly": "A.dll", "requires": { "x y": "1.0.0" } }""", false)]
    [InlineData("nonsense", false)]
    public void ReadsOnlyProperManifests(string json, bool good) => Assert.Equal(good, PluginManifest.Read(json) is not null);

    [Fact]
    public void TheListOnlyLeadsToReleasesOfThePluginsOwnRepository()
    {
        var hash = new string('0', 64);
        string Version(string url, string sha) => $$"""{ "version": "1.0.0", "api": 1, "url": "{{url}}", "sha256": "{{sha}}", "size": 5 }""";
        var json = $$"""
            { "plugins": [
              { "id": "good", "name": "Good", "description": "", "repo": "https://github.com/a/good", "versions": [ {{Version("https://github.com/a/good/releases/download/v1/x.zip", hash)}} ] },
              { "id": "elsewhere", "name": "B", "description": "", "repo": "https://github.com/a/b", "versions": [ {{Version("https://evil.example/x.zip", hash)}} ] },
              { "id": "climbs", "name": "C", "description": "", "repo": "https://github.com/a/c", "versions": [ {{Version("https://github.com/a/c/releases/download/../../../x.zip", hash)}} ] },
              { "id": "unpinned", "name": "D", "description": "", "repo": "https://github.com/a/d", "versions": [ {{Version("https://github.com/a/d/releases/download/v1/x.zip", "")}} ] },
              { "id": "nohub", "name": "E", "description": "", "repo": "https://example.com/a/e", "versions": [] }
            ] }
            """;
        Assert.Equal(["good"], PluginRegistry.Read(json).Plugins.Select(p => p.Id));
        Assert.Contains(PluginRegistry.Read(json, true).Plugins, p => p.Id == "elsewhere");
    }

    [Fact]
    public void FetchesWhatAPluginNeedsFirst()
    {
        var list = new PluginRegistry([Entry("retro", Release("retro", "1.0.0", 1, ("filters", "1.1.0"))), Entry("filters", Release("filters", "1.0.0"), Release("filters", "1.2.0"), Release("filters", "2.0.0", 9))]);
        var (fetch, problem) = Plugins.Plan(list, new Dictionary<string, string>(), "retro", 1, 1);
        Assert.Null(problem);
        Assert.Equal(["filters 1.2.0", "retro 1.0.0"], fetch.Select(f => $"{f.Plugin.Id} {f.Release.Version}"));
        // One that is new enough stays as it is, and one that is too old comes along.
        Assert.Equal(["retro"], Plugins.Plan(list, new Dictionary<string, string> { ["filters"] = "1.1.0" }, "retro", 1, 1).Fetch.Select(f => f.Plugin.Id));
        Assert.Equal(["filters", "retro"], Plugins.Plan(list, new Dictionary<string, string> { ["filters"] = "1.0.0" }, "retro", 1, 1).Fetch.Select(f => f.Plugin.Id));
    }

    [Fact]
    public void SaysWhyAPluginCannotBeHad()
    {
        var list = new PluginRegistry([Entry("aa", Release("aa", "1.0.0", 1, ("bb", "1.0.0"))), Entry("bb", Release("bb", "1.0.0", 1, ("aa", "1.0.0"))), Entry("new", Release("new", "1.0.0", 2)),
            Entry("lost", Release("lost", "1.0.0", 1, ("nowhere", "1.0.0"))), Entry("greedy", Release("greedy", "1.0.0", 1, ("bb", "2.0.0")))]);
        string? Why(string id) => Plugins.Plan(list, new Dictionary<string, string>(), id, 1, 1).Problem;
        Assert.Contains("require each other", Why("aa"));
        Assert.Contains("newer version of VibeCast", Why("new"));
        Assert.Contains("nowhere", Why("lost"));
        Assert.Contains("only 1.0.0", Why("greedy"));
    }

    [Fact]
    public void StartsEachAfterTheOnesItNeeds()
    {
        var (order, problems) = Plugins.Order([Manifest("aa", requires: ("zz", "1.0.0")), Manifest("zz"), Manifest("old", api: 0), Manifest("alone", requires: ("gone", "1.0.0")), Manifest("chain", requires: ("alone", "1.0.0")),
            Manifest("me", requires: ("you", "1.0.0")), Manifest("you", requires: ("me", "1.0.0")), Manifest("picky", requires: ("zz", "1.5.0"))], 1, 1);
        Assert.Equal(["zz", "aa"], order.Select(m => m.Id));
        Assert.Equal(["alone", "chain", "me", "old", "picky", "you"], problems.Keys.Order());
    }

    [Fact]
    public void KnowsWhatStopsWithoutIt() =>
        Assert.Equal(["bb", "cc"], Plugins.Dependents([Manifest("aa"), Manifest("bb", requires: ("aa", "1.0.0")), Manifest("cc", requires: ("bb", "1.0.0")), Manifest("dd")], "aa").Order());

    [Fact]
    public void AddsUpdatesAndRemoves()
    {
        var store = new PluginStore(_folder);
        var (file, release) = Package("thing", "1.0.0");
        store.Install(file, Entry("thing"), release, false);
        Assert.Equal("1.0.0", new PluginStore(_folder).Manifest("thing")?.Version);
        Assert.True(store.States.Plugins["thing"].Enabled);

        store.States.Plugins["thing"].Enabled = false;
        (file, release) = Package("thing", "1.1.0");
        store.Install(file, Entry("thing"), release, false);
        Assert.False(store.States.Plugins["thing"].Enabled); // An update turns nothing on.
        Assert.True(Directory.Exists(store.FolderOf("thing", "1.0.0"))); // It may still be running.
        store.Clean();
        Assert.False(Directory.Exists(store.FolderOf("thing", "1.0.0")));
        Assert.Equal("1.1.0", store.Manifest("thing")?.Version);

        store.Remove("thing");
        Assert.Null(new PluginStore(_folder).Manifest("thing"));
        Assert.False(Directory.Exists(Path.Combine(_folder, "thing")));
    }

    [Fact]
    public void WhatNeedsANewerVibeCastWaitsForIt()
    {
        var store = new PluginStore(_folder);
        var (file, release) = Package("thing", "1.0.0");
        store.Install(file, Entry("thing"), release, false);
        store.States.Plugins["thing"].Enabled = false;
        (file, release) = Package("thing", "2.0.0", manifest: """{ "id": "thing", "name": "T", "version": "2.0.0", "api": 7, "assembly": "a.dll", "requires": { "other": "1.0.0" } }""");
        release = release with { Api = 7, Requires = new() { ["other"] = "1.0.0" } };
        store.Place(file, Entry("thing"), release);
        (file, release) = Package("other", "1.0.0");
        store.Place(file, Entry("other"), release);
        store.Await([("other", "1.0.0", true, null), ("thing", "2.0.0", false, null)]);

        store = new PluginStore(_folder);
        store.TakeOver(1, 6); // Still the old VibeCast: nothing of it is used, and nothing is lost.
        store.Clean();
        Assert.Equal(["thing"], store.States.Plugins.Keys);
        Assert.Equal("1.0.0", store.Manifest("thing")?.Version);

        store = new PluginStore(_folder);
        store.TakeOver(1, 7);
        store.Clean();
        Assert.Equal("2.0.0", store.Manifest("thing")?.Version);
        Assert.False(store.States.Plugins["thing"].Enabled);
        Assert.True(store.States.Plugins["other"] is { Enabled: true, Dependency: true });
        Assert.Empty(new PluginStore(_folder).States.Coming);
        Assert.False(Directory.Exists(store.FolderOf("thing", "1.0.0")));
    }

    [Fact]
    public void NothingTakesOverWhenAPartOfItIsMissing()
    {
        var store = new PluginStore(_folder);
        var (file, release) = Package("thing", "1.0.0");
        store.Install(file, Entry("thing"), release, false);
        (file, release) = Package("thing", "1.1.0");
        store.Place(file, Entry("thing"), release);
        store.Await([("thing", "1.1.0", false, null), ("gone", "1.0.0", true, null)]);
        store.TakeOver(1, 1);
        Assert.Equal("1.0.0", store.Manifest("thing")?.Version);
        Assert.Empty(store.States.Coming);
    }

    [Fact]
    public void ComesBackWhileItsOldFilesAreInUse()
    {
        var store = new PluginStore(_folder);
        var (file, release) = Package("thing", "1.0.0");
        store.Install(file, Entry("thing"), release, false);
        using (File.Open(Path.Combine(store.FolderOf("thing", "1.0.0"), "a.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            store.Remove("thing");
            store.Install(file, Entry("thing"), release, false);
            Assert.Equal("1.0.0", store.Manifest("thing")?.Version);
        }
        store.Clean();
        Assert.Single(Directory.GetDirectories(Path.Combine(_folder, "thing")));
    }

    [Fact]
    public void RefusesAnythingButTheFileOfTheList()
    {
        var store = new PluginStore(_folder);
        var (file, release) = Package("thing", "1.0.0");
        Assert.Throws<InvalidDataException>(() => store.Install(file, Entry("thing"), release with { Sha256 = new string('0', 64) }, false));
        Assert.Throws<InvalidDataException>(() => store.Install(file, Entry("thing"), release with { Size = release.Size + 1 }, false));
        Assert.Throws<InvalidDataException>(() => store.Install(file, Entry("other"), release, false)); // The files say they are another plugin.
        var (climbs, climbing) = Package("thing", "1.0.0", z => Write(z, "../../outside.txt", "x"));
        Assert.Throws<InvalidDataException>(() => store.Install(climbs, Entry("thing"), climbing, false));
        var (needs, needing) = Package("thing", "1.0.0", manifest: """{ "id": "thing", "name": "T", "version": "1.0.0", "api": 1, "assembly": "a.dll", "requires": { "xx": "1.0.0" } }""");
        Assert.Throws<InvalidDataException>(() => store.Install(needs, Entry("thing"), needing, false));
        Assert.Null(store.Manifest("thing"));
        Assert.Empty(Directory.Exists(Path.Combine(_folder, "thing")) ? Directory.GetDirectories(Path.Combine(_folder, "thing")) : []);
        Assert.False(File.Exists(Path.Combine(_folder, "outside.txt")));
    }

    /// <summary>A version with two large files: the whole package, the small one, and the large files packed.</summary>
    private static (MemoryStream Whole, MemoryStream Small, Dictionary<string, MemoryStream> Packed, PluginRelease Release) Parted(string version, string one, string two)
    {
        var (whole, release) = Package("thing", version, z => { Write(z, "core/one.dll", one); Write(z, "two.dll", two); Write(z, "text.txt", "small"); });
        var (small, less) = Package("thing", version, z => Write(z, "text.txt", "small"));
        var packed = new Dictionary<string, MemoryStream>();
        PluginPart Part(string path, string text)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(text);
            var to = packed[path] = new MemoryStream();
            using (var gz = new GZipStream(to, CompressionMode.Compress, true)) gz.Write(bytes);
            return new(path, "", Convert.ToHexString(SHA256.HashData(bytes)), bytes.Length, to.Length);
        }
        return (whole, small, packed, release with { Small = new("", less.Sha256, less.Size, [Part("core/one.dll", one), Part("two.dll", two)]) });
    }

    private static Dictionary<PluginPart, Stream> Missing(PluginRelease r, Dictionary<PluginPart, string> here, Dictionary<string, MemoryStream> packed) =>
        r.Small!.Parts.Where(p => !here.ContainsKey(p)).ToDictionary(p => p, p => (Stream)packed[p.Path]);

    private static Dictionary<string, string> Files(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllText);

    [Theory]
    [InlineData("nothing", 1)]
    [InlineData("damaged", 2)] // Of the same size, so that only the checksum tells.
    [InlineData("cut", 2)]
    [InlineData("gone", 2)]
    public void AnUpdateOnlyNeedsTheLargeFilesThatChanged(string what, int fetched)
    {
        var store = new PluginStore(_folder);
        var (old, _, _, first) = Parted("1.0.0", "first emulator", "second emulator");
        store.Install(old, Entry("thing"), first, false);
        var one = Path.Combine(store.FolderOf("thing", "1.0.0"), "core", "one.dll");
        if (what == "damaged") File.WriteAllText(one, "first emulatoR");
        if (what == "cut") File.WriteAllText(one, "first");
        if (what == "gone") File.Delete(one);

        var (whole, small, packed, release) = Parted("1.1.0", "first emulator", "second emulator, newer");
        var here = store.Have("thing", release.Small!)!;
        var missing = Missing(release, here, packed);
        Assert.Equal(fetched, missing.Count);
        store.Place(small, Entry("thing"), release, here, missing);
        Assert.Equal("1.0.0", store.Manifest("thing")?.Version); // Nothing changes before it is put to use.
        store.Enter("thing", "1.1.0", false);
        Assert.Equal("1.1.0", store.Manifest("thing")?.Version);

        // Not one file more, less or different than with the whole package.
        var other = new PluginStore(Path.Combine(_folder, "other"));
        other.Install(whole, Entry("thing"), release, false);
        Assert.Equal(Files(other.FolderOf("thing", "1.1.0")), Files(store.FolderOf("thing", "1.1.0")));
    }

    [Fact]
    public void WithoutAnOlderVersionThereIsNothingToKeep()
    {
        var store = new PluginStore(_folder);
        Assert.Null(store.Have("thing", Parted("1.0.0", "a", "b").Release.Small!));
        Directory.CreateDirectory(Path.Combine(_folder, "thing", "~half"));
        Assert.Null(store.Have("thing", Parted("1.0.0", "a", "b").Release.Small!));
    }

    [Fact]
    public void ALargeFileThatIsNotTheRightOneLeavesNothingBehind()
    {
        var store = new PluginStore(_folder);
        var (old, _, _, first) = Parted("1.0.0", "first emulator", "second emulator");
        store.Install(old, Entry("thing"), first, false);
        var (_, small, packed, release) = Parted("1.1.0", "first emulator", "second emulator, newer");
        var here = store.Have("thing", release.Small!)!;
        var part = release.Small!.Parts[1];
        void Refused(Dictionary<PluginPart, string> here, Stream? sent, PluginRelease release)
        {
            Assert.ThrowsAny<IOException>(() => { try { store.Place(small, Entry("thing"), release, here, sent is null ? new Dictionary<PluginPart, Stream>() : new Dictionary<PluginPart, Stream> { [part] = sent }); } catch (InvalidDataException e) { throw new IOException("", e); } });
            Assert.Equal(["1.0.0"], Directory.GetDirectories(Path.Combine(_folder, "thing")).Select(Path.GetFileName));
            Assert.Equal("1.0.0", store.Manifest("thing")?.Version);
        }
        Refused(here, null, release);                                                      // It was not fetched.
        Refused(here, new MemoryStream(packed["two.dll"].ToArray()[..^12]), release);      // The download broke off.
        Refused(here, packed["core/one.dll"], release);                                    // Another file.
        Refused(here, new MemoryStream([1, 2, 3]), release);                               // Not packed at all.
        Refused(here, packed["two.dll"], release with { Small = release.Small with { Sha256 = new string('0', 64) } });
        var out_ = part with { Path = "../../outside.dll" };
        Assert.Throws<InvalidDataException>(() => store.Place(small, Entry("thing"), release with { Small = release.Small with { Parts = [out_] } }, here, new Dictionary<PluginPart, Stream> { [out_] = packed["two.dll"] }));
        Assert.False(File.Exists(Path.Combine(_folder, "outside.dll")));
        File.WriteAllText(here[release.Small.Parts[0]], "damaged since then");
        Refused(here, packed["two.dll"], release);
    }

    [Fact]
    public void AMistakeInTheSmallPackageLeavesTheWholeOne()
    {
        string List(string url, string hash) => $$"""
            { "plugins": [ { "id": "thing", "name": "T", "description": "", "repo": "https://github.com/someone/thing", "versions": [ { "version": "1.0.0", "api": 1, "url": "https://github.com/someone/thing/releases/download/v1/a.zip",
              "sha256": "{{new string('a', 64)}}", "size": 9, "small": { "url": "https://github.com/someone/thing/releases/download/v1/b.zip", "sha256": "{{new string('b', 64)}}", "size": 3,
              "parts": [ { "path": "core/one.dll", "url": "{{url}}", "sha256": "{{hash}}", "size": 5, "packed": 4 } ] } } ] } ] }
            """;
        const string good = "https://github.com/someone/thing/releases/download/v0/one.gz";
        PluginRelease Read(string url, string hash) => PluginRegistry.Read(List(url, hash)).Plugins.Single().Versions.Single();
        Assert.Equal("core/one.dll", Read(good, new string('c', 64)).Small!.Parts.Single().Path);
        Assert.Null(Read("https://example.com/one.gz", new string('c', 64)).Small);
        Assert.Null(Read("https://github.com/someone/thing/releases/download/../../../../other/x.gz", new string('c', 64)).Small);
        Assert.Null(Read(good, "short").Small);
    }

    [Fact]
    public void ADamagedStateIsANewStart()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "plugins.json"), "{ nonsense");
        Assert.Empty(new PluginStore(_folder).States.Plugins);
        File.WriteAllText(Path.Combine(_folder, "plugins.json"), """{ "plugins": { "../x": { "version": "1.0.0", "enabled": true }, "good": { "version": "1.0.0", "enabled": true } } }""");
        Assert.Equal(["good"], new PluginStore(_folder).States.Plugins.Keys);
    }

    [Fact]
    public void WhatAPluginHasToSetIsKnownWhileItIsOffAndGoesWithIt()
    {
        var store = new PluginStore(_folder);
        KeptSetting[] settings = [new("Games", "M4 4H20", "Folder"), new("Sound", "M4 4H20", "Room sounds")];
        store.Keep("thing", settings); // It is not here, so there is nothing to remember.
        Assert.Empty(store.Kept("thing"));
        Directory.CreateDirectory(store.FolderOf("thing", "1.0.0"));
        store.States.Plugins["thing"] = new() { Version = "1.0.0", Enabled = true };
        store.Save();
        store.Keep("thing", settings);
        store = new PluginStore(_folder);
        store.Clean();
        Assert.Equal(settings, store.Kept("thing"));
        File.WriteAllText(Path.Combine(_folder, "thing", "settings.json"), "[null, { nonsense");
        Assert.Empty(store.Kept("thing"));
        store.Keep("thing", settings);
        store.Remove("thing");
        Assert.Empty(store.Kept("thing"));
    }

    [Fact]
    public void TheListInThisRepositoryIsInOrder()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "VibeCast.slnx"))) folder = Path.GetDirectoryName(folder)!;
        var json = File.ReadAllText(Path.Combine(folder, "plugins", "registry.json"));
        var list = PluginRegistry.Read(json);
        Assert.Equal(System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("plugins").GetArrayLength(), list.Plugins.Count);
        foreach (var p in list.Plugins) Assert.Null(Plugins.Plan(list, new Dictionary<string, string>(), p.Id, 1, 99).Problem);
    }

    [Fact]
    public void Someone_who_skipped_versions_of_a_plugin_sees_all_they_missed()
    {
        PluginRelease Of(string version, params string[] changes) => new(version, 1, "", "", 1) { Changes = [.. changes] };
        var plugin = new PluginEntry("retro", "Retro games", "", "") { Versions = [Of("1.9.0", "Nine"), Of("1.50.0", "Fifty", "More"), Of("1.49.1"), Of("1.42.0", "Has"), Of("1.51.0", "Later")] };
        var missed = plugin.Notes("1.42.0", "1.50.0");
        Assert.Equal(["1.50.0"], missed.Select(v => v.Number!.ToString())); // One without notes is left out.
        Assert.Equal(["Fifty", "More"], missed[0].Items);
        Assert.Equal(["1.50.0", "1.42.0"], plugin.Notes("1.9.0", "1.50.0").Select(v => v.Number!.ToString())); // By number, not as text.
        Assert.Equal(4, plugin.Notes(null, null).Count);
        Assert.Empty(plugin.Notes("1.51.0", null));
    }
}
