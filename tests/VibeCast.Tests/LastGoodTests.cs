using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The version that worked last is kept, and comes back when the new one doesn't open.</summary>
public sealed class LastGoodTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("vibecast-last").FullName;
    private readonly LastGood _last;
    public LastGoodTests()
    {
        _last = new(_root);
        Install("0.2.0", "old");
        Write("VibeCast.exe", "starter");
        foreach (var f in new[] { "settings.json", "settings.json.before", "casting.json", "plugins/plugins.json", "profiles/two/history.json" }) Write("data/" + f, "old");
        Write("data/Web/Cookies.json", "old");
    }
    public void Dispose() => Directory.Delete(_root, true);

    private string At(string name) => Path.Combine(_root, name);
    private string Data => At("data");
    private void Write(string name, string text) { Directory.CreateDirectory(Path.GetDirectoryName(At(name))!); File.WriteAllText(At(name), text); }
    private string Read(string name) => File.ReadAllText(At(name));

    /// <summary>As the updater does it: the whole folder goes, and another one takes its name.</summary>
    private void Install(string version, string text)
    {
        if (Directory.Exists(At("current"))) Directory.Delete(At("current"), true);
        Write("current/sq.version", $"<package><metadata><version>{version}</version></metadata></package>");
        Write("current/VibeCast.exe", "MZ" + text);
        Write("current/a/one.dll", "MZ one " + text);
        File.WriteAllLines(At("current/files.sha256"), new[] { "VibeCast.exe", "a/one.dll" }.Select(f => $"{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(At("current/" + f))))} {f}"));
        Write($"packages/VibeCastApp-{version}-full.nupkg", "package");
    }

    private void Update(string to = "0.3.0")
    {
        Assert.Null(_last.Keep(to, Data, "0,0,1920,1080,1"));
        Install(to, "new");
        foreach (var f in new[] { "settings.json", "casting.json", "plugins/plugins.json", "Web/Cookies.json" }) Write("data/" + f, "new");
    }

    [Fact]
    public void A_version_that_never_opened_gives_way_to_the_one_before_with_its_settings()
    {
        Update();
        Assert.Equal(("0.2.0", "0.3.0", 0), (_last.Unproven()!.From, _last.Unproven()!.To, _last.Unproven()!.Worked));
        Assert.Null(_last.GoBack());
        Assert.Equal("0.2.0", LastGood.VersionIn(_last.Current));
        Assert.Null(LastGood.Damage(_last.Current));
        Assert.Equal(("old", "old", "old"), (Read("data/settings.json"), Read("data/plugins/plugins.json"), Read("data/profiles/two/history.json")));
        // Nobody has to sign in again.
        Assert.Equal(("new", "new"), (Read("data/casting.json"), Read("data/Web/Cookies.json")));
        Assert.True(_last.Refuses("0.3.0") && !_last.Refuses("0.3.1") && !_last.Refuses("0.2.0"));
        Assert.False(File.Exists(At("packages/VibeCastApp-0.3.0-full.nupkg")));
        Assert.Equal("0.3.0\n0.2.0", Read("data/went-back.txt"));
        Assert.Null(_last.Kept());
    }

    [Fact]
    public void One_that_opened_once_gives_way_too_and_keeps_what_was_set_since()
    {
        Update();
        _last.Opened();
        Assert.Null(_last.GoBack());
        Assert.Equal(("0.2.0", "new"), (LastGood.VersionIn(_last.Current), Read("data/settings.json")));
    }

    [Fact]
    public void After_three_starts_the_old_one_is_not_needed()
    {
        Update();
        for (var i = 0; i < LastGood.Starts; i++) { _last.Tidy(); Assert.True(Directory.Exists(_last.App)); _last.Opened(); }
        _last.Tidy();
        Assert.False(Directory.Exists(_last.Folder));
        Assert.NotNull(_last.GoBack());
        Assert.Equal("0.3.0", LastGood.VersionIn(_last.Current));
    }

    [Fact]
    public void While_a_version_has_not_shown_that_it_works_the_one_before_it_stays()
    {
        Update();
        _last.Opened();
        Assert.Null(_last.Keep("0.4.0", Data, "0,0,0,0,0"));
        Install("0.4.0", "newer");
        Assert.Equal(("0.2.0", "0.4.0", 0), (_last.Unproven()!.From, _last.Unproven()!.To, _last.Unproven()!.Worked));
        Assert.Null(_last.GoBack());
        Assert.Equal(("0.2.0", "new"), (LastGood.VersionIn(_last.Current), Read("data/settings.json")));
    }

    [Theory, InlineData("current/a/one.dll"), InlineData("current/VibeCast.exe")]
    public void A_damaged_one_is_not_kept(string file)
    {
        Write(file, "\0\0\0\0");
        Assert.NotNull(_last.Keep("0.3.0", Data, "0,0,0,0,0"));
        Assert.False(Directory.Exists(_last.Folder));
    }

    [Fact]
    public void One_that_was_damaged_since_does_not_come_back()
    {
        Update();
        File.Delete(Path.Combine(_last.App, "a", "one.dll"));
        Assert.Contains("one.dll", _last.GoBack());
        Assert.Equal("0.3.0", LastGood.VersionIn(_last.Current));
    }

    [Fact]
    public void The_power_may_fail_while_it_is_being_kept()
    {
        Assert.Null(_last.Keep("0.3.0", Data, "0,0,0,0,0"));
        File.WriteAllText(Path.Combine(_last.Folder, "state.txt"), "0.2.0\n0.3.0"); // Half of it.
        Install("0.3.0", "new");
        Assert.Null(_last.Unproven());
        Assert.NotNull(_last.GoBack());
        Assert.Equal("0.3.0", LastGood.VersionIn(_last.Current));
        _last.Tidy();
        Assert.False(Directory.Exists(_last.Folder));
    }

    [Fact]
    public void An_update_that_did_not_go_in_leaves_nothing_behind()
    {
        Assert.Null(_last.Keep("0.3.0", Data, "0,0,0,0,0"));
        Assert.Null(_last.Unproven()); // The old one still runs.
        _last.Tidy();
        Assert.False(Directory.Exists(_last.Folder));
        Assert.Null(LastGood.Damage(_last.Current));
    }
}
