using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class WebShelfTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}", "continue.json");
    public void Dispose() { if (Directory.Exists(Path.GetDirectoryName(_file))) Directory.Delete(Path.GetDirectoryName(_file)!, true); }

    private static void Take(WebShelf s, string app, string json, long now) { using var d = JsonDocument.Parse(json); s.Take(app, d.RootElement, now); }
    private static string Video(string id, int at, string more = "") =>
        $$"""{"vibecast":"place","id":"{{id}}","title":"T {{id}}","detail":"C","image":"https://i.ytimg.com/vi/x/hq720.jpg","at":{{at}},"length":600{{more}}}""";

    [Fact]
    public void Keeps_a_begun_video_until_it_is_finished()
    {
        var s = new WebShelf(_file);
        Take(s, "youtube", Video("aaaaaaaaaaa", 100), 1000);
        Take(s, "youtube", Video("bbbbbbbbbbb", 50), 2000);
        Take(s, "youtube", Video("aaaaaaaaaaa", 130), 3000);
        Assert.Equal(["aaaaaaaaaaa", "bbbbbbbbbbb"], new WebShelf(_file).Places.Select(p => p.Id));
        Assert.Equal("https://www.youtube.com/watch?v=aaaaaaaaaaa&t=130s", s.Places[0].Url);
        Take(s, "youtube", Video("aaaaaaaaaaa", 5, ",\"quiet\":true"), 4000);
        Assert.Equal(130, s.Places[0].At);
        Take(s, "youtube", Video("aaaaaaaaaaa", 599, ",\"done\":true"), 5000);
        Assert.Equal(["bbbbbbbbbbb"], s.Places.Select(p => p.Id));
    }

    [Theory]
    [InlineData("youtube", """{"vibecast":"place","id":"../../evil","title":"x","at":1,"length":2}""")]
    [InlineData("youtube", """{"vibecast":"place","id":"aaaaaaaaaaa","title":"","at":1,"length":2}""")]
    [InlineData("netflix", """{"vibecast":"place","id":"12&x=1","title":"x","at":1,"length":2}""")]
    [InlineData("twitch", """{"vibecast":"place","id":"aaaaaaaaaaa","title":"x","at":1,"length":2}""")]
    [InlineData("netflix", """{"vibecast":"places","list":[3,null,"x"]}""")]
    [InlineData("netflix", """{"vibecast":"places","list":7}""")]
    public void Refuses_what_is_not_a_title(string app, string json)
    {
        var s = new WebShelf(_file);
        Take(s, app, json, 1);
        Assert.Empty(s.Places);
    }

    [Theory]
    [InlineData("http://i.ytimg.com/a.jpg")]
    [InlineData("https://evil.example/a.jpg")]
    [InlineData("https://evilytimg.com/a.jpg")]
    [InlineData("file:///c:/a.jpg")]
    public void Takes_pictures_only_from_the_services(string url)
    {
        var s = new WebShelf(_file);
        Take(s, "youtube", $$"""{"vibecast":"place","id":"aaaaaaaaaaa","title":"x","image":"{{url}}","at":30,"length":60}""", 1);
        Assert.Null(Assert.Single(s.Places).Image);
    }

    [Fact]
    public void The_list_of_Netflix_replaces_the_last_one_and_keeps_its_order()
    {
        var s = new WebShelf(_file);
        const long now = 10_000_000;
        static string List(params string[] items) => $$"""{"vibecast":"places","list":[{{string.Join(",", items)}}]}""";
        static string One(int id, int at) => $$"""{"id":"{{id}}","title":"T","at":{{at}},"length":1000}""";
        Take(s, "youtube", Video("aaaaaaaaaaa", 100), now - 100);
        Take(s, "netflix", List(One(1, 100), One(2, 100), One(3, 100)), now);
        Assert.Equal(["1", "aaaaaaaaaaa", "2", "3"], s.Places.Select(p => p.Id));
        Take(s, "netflix", List(One(3, 500), One(1, 100)), now + 50);
        Assert.Equal(["3", "1", "aaaaaaaaaaa"], s.Places.Select(p => p.Id));
    }

    [Fact]
    public void Crunchyroll_has_one_episode_of_each_series()
    {
        var s = new WebShelf(_file);
        static string One(string id, string of, int at, string more = "") => $$"""{"vibecast":"place","id":"{{id}}","of":"{{of}}","title":"T","detail":"S1 · E1","image":"https://imgsrv.crunchyroll.com/a.png","at":{{at}},"length":1400,"series":true{{more}}}""";
        Take(s, "crunchyroll", One("GAAAAAAA1", "GSERIES01", 974), 1000);
        Take(s, "crunchyroll", One("GBBBBBBB1", "GSERIES02", 50), 2000);
        var first = new WebShelf(_file).Places[1];
        Assert.Equal(("https://www.crunchyroll.com/watch/GAAAAAAA1", 974, "https://imgsrv.crunchyroll.com/a.png", true), (first.Url, first.At, first.Image, first.IsSeries));
        Assert.Equal("GAAAAAAA1", PartyPlaces.Key("crunchyroll", first.Url));
        // The next episode takes the place of the one before it, and a finished series goes.
        Take(s, "crunchyroll", One("GAAAAAAA2", "GSERIES01", 0), 3000);
        Assert.Equal(["GAAAAAAA2", "GBBBBBBB1"], new WebShelf(_file).Places.Select(p => p.Id));
        Take(s, "crunchyroll", One("GAAAAAAA2", "GSERIES01", 1399, ",\"done\":true"), 4000);
        Assert.Equal(["GBBBBBBB1"], s.Places.Select(p => p.Id));
        Take(s, "crunchyroll", One("../evil", "GSERIES03", 5), 5000);
        Assert.Single(s.Places);
    }

    [Fact]
    public void The_row_goes_by_time_and_keeps_the_order_of_Plex()
    {
        PlexItem P(string key, long when) => new() { RatingKey = key, LastViewedAt = when };
        WebPlace W(string id, long when) => new("netflix", id, "T", "", null, 10, 100, when);
        var all = WebShelf.Merge([P("a", 500), P("next", 0), P("b", 300)], [W("1", 600), W("2", 400), W("3", 100)]);
        Assert.Equal(["netflix:1", "a", "next", "netflix:2", "b", "netflix:3"], all.Select(i => i.RatingKey));
        Assert.Equal(0.1, all[0].Progress, 3);
        Assert.Equal(["netflix:1"], WebShelf.Merge([], [W("1", 1)]).Select(i => i.RatingKey));
    }

    [Theory]
    [InlineData("S1 · E3 · Pilot", true)]
    [InlineData("E12", true)]
    [InlineData("", false)]
    public void A_title_of_Netflix_has_a_page_of_its_own(string detail, bool series)
    {
        var p = new WebPlace("netflix", "70143836", "Tom & Jerry #1", detail, "https://occ.nflxso.net/a.jpg?x=1&y=2", 10, 100, 1);
        Assert.Equal(series, p.IsSeries);
        Assert.Equal($"https://www.netflix.com/browse?vibecast={(series ? "series" : "film")}#id=70143836&title=Tom%20%26%20Jerry%20%231&image=https%3A%2F%2Focc.nflxso.net%2Fa.jpg%3Fx%3D1%26y%3D2", p.Page);
        Assert.Null((p with { App = "youtube" }).Page);
        // Netflix says so too, since it does not always name the episode.
        var s = new WebShelf(_file);
        Take(s, "netflix", $$"""{"vibecast":"place","id":"5","title":"T","at":30,"length":60,"series":{{(series ? "true" : "false")}}}""", 1);
        Assert.Equal(series, Assert.Single(new WebShelf(_file).Places).IsSeries);
    }
}
