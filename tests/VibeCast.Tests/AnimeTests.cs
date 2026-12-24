using System.Globalization;
using System.Net;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class AnimeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private static AnimeTitle Of(int id, string name, int year = 2020, int score = 80, string status = "FINISHED", int[]? after = null, (int, int)[]? likes = null, string[]? genres = null, bool film = false, (int, long)? next = null, AnimeVoice[]? voices = null, int fans = 1000) => new()
    {
        Id = id, Name = name, Names = [name], Year = year, Score = score, Status = status, After = after ?? [], Likes = likes ?? [], Genres = genres ?? [], Film = film, Next = next, Voices = voices ?? [], Cover = "https://s4.anilist.co/x.jpg", Fans = fans,
    };
    private static AnimeLists Lists(params (AnimeList List, AnimeTitle[] Titles)[] all)
    {
        var l = new AnimeLists();
        foreach (var (list, titles) in all) { l.Lists[list] = [.. titles.Select(t => t.Id)]; foreach (var t in titles) l.Titles[t.Id] = t; }
        return l;
    }
    private static SeenTitle Saw(string name, int? year = null, bool series = true, bool doubtful = false) => new([name], year, series, "plex", null, doubtful);

    [Theory]
    [InlineData("Shangri-La Frontier Season 3", "Shangri-La Frontier")]
    [InlineData("Attack on Titan: The Final Season Part 2", "Attack on Titan")]
    [InlineData("Mushoku Tensei: Jobless Reincarnation 2nd Season", "Mushoku Tensei: Jobless Reincarnation")]
    [InlineData("Overlord IV", "Overlord")]
    [InlineData("Haikyu!! 2nd Season", "Haikyu!!")]
    [InlineData("Kaiju No. 8 Season 2", "Kaiju No. 8")]
    [InlineData("Kaiju No. 8", "Kaiju No. 8")]
    [InlineData("Mob Psycho 100", "Mob Psycho 100")]
    [InlineData("86 EIGHTY-SIX", "86 EIGHTY-SIX")]
    [InlineData("Steins;Gate 0", "Steins;Gate 0")]
    [InlineData("Season's Greetings", "Season's Greetings")]
    public void Knows_the_name_of_the_series(string name, string series) => Assert.Equal(series, AnimeTitle.SeriesOf(name));

    [Theory]
    [InlineData("A warm story about friendship and food.", true)]
    [InlineData("Great until the main character dies.", false)]
    [InlineData("The ending ruined it for me completely.", false)]
    [InlineData("A failed attempt (Contains some spoilers)", false)]
    [InlineData("10/10", false)]
    [InlineData("Weekend fun for everyone who likes cooking.", true)]
    public void Leaves_out_what_gives_the_story_away(string said, bool safe) => Assert.Equal(safe, AnimeTitle.Safe(said));

    [Fact]
    public void Suggests_what_fans_of_it_like_and_nothing_already_watched()
    {
        var l = Lists((AnimeList.Popular, [Of(1, "Cook Quest", likes: [(2, 100), (3, 50), (4, 10), (5, 90)]), Of(2, "Bread Saga"), Of(3, "Old Friend"), Of(4, "Soup"), Of(5, "Bread Saga Season 2", after: [2]), Of(6, "Unrelated")]));
        var taste = new AnimeTaste(l, [Saw("COOK QUEST"), Saw("Old friend")]);
        Assert.Equal([1, 3], taste.Watched.Select(t => t.Id));
        Assert.Equal([2, 4], taste.Best(9).Select(t => t.Id));
        Assert.Equal("Because you watched Cook Quest", taste.Why(l.Titles[2]));
        Assert.Null(taste.Why(l.Titles[6]));
    }

    [Fact]
    public void A_name_that_others_have_too_counts_only_with_its_year()
    {
        var l = Lists((AnimeList.Popular, [Of(1, "Monster", 2004)]));
        Assert.False(new AnimeTaste(l, [Saw("Monster", doubtful: true)]).Any);
        Assert.False(new AnimeTaste(l, [Saw("Monster", 2022)]).Any);
        Assert.False(new AnimeTaste(l, [Saw("Monster", 2004, series: false)]).Any);
        Assert.True(new AnimeTaste(l, [Saw("Monster", 2004, doubtful: true)]).Any);
    }

    [Fact]
    public void A_new_season_of_something_watched_stands_out()
    {
        var l = Lists((AnimeList.Popular, [Of(1, "Cook Quest"), Of(2, "Cook Quest: Harvest Arc", 2023, after: [1])]),
            (AnimeList.Season, [Of(3, "Cook Quest: Winter Arc", 2026, status: "RELEASING", after: [2]), Of(4, "Something Else", 2026, status: "RELEASING")]), (AnimeList.Coming, [Of(5, "Cook Quest Season 4", 2027, status: "NOT_YET_RELEASED")]));
        var taste = new AnimeTaste(l, [Saw("Cook Quest", 2020)]);
        var row = taste.Rows(DateTimeOffset.UtcNow)[0];
        Assert.Equal(("seasons", 2), (row.Id, row.Titles.Count));
        Assert.Equal([3, 5], row.Titles.Select(t => t.Id));
        Assert.Equal("Goes on from Cook Quest, which you watched", row.Why![3]);
    }

    [Fact]
    public void Without_a_history_there_are_still_rows_and_no_made_up_reasons()
    {
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        long In(int days) => now.AddDays(days).ToUnixTimeSeconds();
        var l = Lists((AnimeList.Airing, [Of(1, "A", status: "RELEASING", next: (8, In(3))), Of(2, "B", status: "RELEASING", next: (2, In(1))), Of(3, "C", status: "RELEASING", next: (5, In(9))), Of(4, "D", status: "RELEASING", next: (5, In(2))), Of(5, "E", status: "RELEASING", next: (5, In(5)))]));
        var rows = new AnimeTaste(l, []).Rows(now);
        Assert.DoesNotContain(rows, r => r.Id is "seasons" or "you");
        Assert.Equal([2, 4, 1, 5], rows.Single(r => r.Id == "week").Titles.Select(t => t.Id));
        Assert.All(rows, r => Assert.Empty(r.Why!));
    }

    [Fact]
    public void Says_when_the_next_episode_is_on()
    {
        var local = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
        long At(double days) => new DateTimeOffset(local.AddDays(days)).ToUnixTimeSeconds();
        var c = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal("Episode 8 today at 18:00", Of(1, "A", next: (8, At(0.25))).NextUp(local, c));
        Assert.StartsWith("Episode 8 tomorrow", Of(1, "A", next: (8, At(1))).NextUp(local, c));
        Assert.Null(Of(1, "A", next: (8, At(-1))).NextUp(local, c));
        Assert.Equal("Ep 3 · Today", Of(1, "A", next: (3, At(0.1))).NextShort(local, c));
    }

    private const string Media = """
        {"id":7,"title":{"english":null,"romaji":"Ryouri"},"synonyms":["Cooking"],"format":"TV","status":"RELEASING","episodes":12,"seasonYear":2026,"startDate":{"year":2026,"month":2,"day":31},"averageScore":81,"popularity":5,
        "genres":["Comedy"],"tags":[{"name":"Food","rank":90},{"name":"Secret Prince","rank":95,"isMediaSpoiler":true},{"name":"Rare","rank":20}],"coverImage":{"extraLarge":"https://s4.anilist.co/a.jpg","color":"#ff8000"},"bannerImage":"https://evil.example/b.jpg",
        "trailer":{"id":"abcdefghijk","site":"youtube"},"nextAiringEpisode":{"episode":4,"airingAt":1798293600},
        "externalLinks":[{"site":"Crunchyroll","url":"https://www.crunchyroll.com/","type":"STREAMING"},{"site":"Netflix","url":"https://www.netflix.com/title/1","type":"STREAMING"},{"site":"Hulu","url":"https://www.hulu.com/series/x","type":"STREAMING","isDisabled":true},{"site":"YouTube","url":"https://www.youtube.com/@x","type":"STREAMING"},{"site":"Twitter","url":"https://x.com/a","type":"SOCIAL"}],
        "relations":{"edges":[{"relationType":"PREQUEL","node":{"id":6,"type":"ANIME"}},{"relationType":"PREQUEL","node":{"id":5,"type":"MANGA"}}]},"recommendations":{"nodes":[{"rating":9,"mediaRecommendation":{"id":3}},{"rating":-2,"mediaRecommendation":{"id":4}},{"rating":3,"mediaRecommendation":null}]},
        "reviews":{"nodes":[{"summary":"__Lovely__ food in every episode.","score":90,"rating":8,"ratingAmount":10,"user":{"name":"somebody"}},{"summary":"She dies in it.","score":90,"rating":8,"ratingAmount":10,"user":{"name":"b"}},{"summary":"Nice and calm story.","score":90,"rating":1,"ratingAmount":1,"user":null}]}}
        """;

    [Fact]
    public void Reads_a_title_and_leaves_out_what_leads_nowhere()
    {
        using var d = JsonDocument.Parse(Media);
        var t = AniList.Title(d.RootElement)!;
        Assert.Equal(("Ryouri", 81, null, (4, 1798293600L)), (t.Name, t.Score, t.Starts, t.Next!.Value));
        Assert.Equal(["Food"], t.Tags);
        Assert.Equal([new AnimePlace("Netflix", "https://www.netflix.com/title/1")], t.Places);
        Assert.Equal([(3, 9)], t.Likes);
        Assert.Equal([6], t.After);
        Assert.Null(t.Banner);
        Assert.Equal(0xff8000u, t.Colour);
        Assert.Equal(new AnimeVoice("Lovely food in every episode.", "somebody", 90, 10, 0.8), Assert.Single(t.Best));
        using var adult = JsonDocument.Parse(Media.Replace("\"id\":7,", "\"id\":7,\"isAdult\":true,"));
        Assert.Null(AniList.Title(adult.RootElement));
        using var odd = JsonDocument.Parse("""{"id":7,"title":3}""");
        Assert.Null(AniList.Title(odd.RootElement));
    }

    private sealed class Answers(Func<int, HttpResponseMessage> of) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { Asked.Add(await r.Content!.ReadAsStringAsync(ct)); return of(Asked.Count); }
    }
    private static HttpResponseMessage Good() => new(HttpStatusCode.OK) { Content = new StringContent("""{"data":{"a":{"media":[""" + Media + "]}}}") };

    [Fact]
    public async Task Asks_the_same_of_everybody_and_not_again_for_hours()
    {
        var (now, file) = (new DateTimeOffset(DateTime.UtcNow), Path.Combine(_folder, "anime.json"));
        var web = new Answers(_ => Good());
        var one = new AniList(new HttpClient(web), file, clock: () => now);
        Assert.Null(one.AtHand());
        Assert.Equal("Ryouri", Assert.Single((await one.GetAsync())!.Of(AnimeList.Best)).Name);
        var asked = web.Asked.Count;
        Assert.InRange(asked, 1, 10);
        await one.GetAsync();
        Assert.Single((await new AniList(new HttpClient(web), file, clock: () => now).GetAsync())!.Titles);
        Assert.Equal(asked, web.Asked.Count);
        now += TimeSpan.FromHours(7);
        await one.GetAsync();
        Assert.Equal(asked * 2, web.Asked.Count);
        Assert.Null(new AniList(new HttpClient(web), file, clock: () => now + TimeSpan.FromDays(9)).AtHand());
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Leaves_AniList_alone_for_as_long_as_it_says()
    {
        var now = new DateTimeOffset(DateTime.UtcNow);
        var web = new Answers(n => { if (n != 2) return Good(); var no = new HttpResponseMessage(HttpStatusCode.TooManyRequests); no.Headers.RetryAfter = new(TimeSpan.FromSeconds(30)); return no; });
        var one = new AniList(new HttpClient(web), Path.Combine(_folder, "anime.json"), clock: () => now);
        Assert.Single((await one.GetAsync())!.Titles); // What came before is shown.
        Assert.Equal(2, web.Asked.Count);
        Assert.Null(await one.GetAsync());
        Assert.Equal(2, web.Asked.Count);
        now += TimeSpan.FromSeconds(31);
        Assert.NotNull(await one.GetAsync());
        Assert.True(web.Asked.Count > 3);
    }

    [Theory]
    [InlineData(12, "FALL", 2026)]
    [InlineData(1, "WINTER", 2026)]
    [InlineData(4, "SPRING", 2026)]
    public void Seasons(int month, string season, int year) => Assert.Equal((season, year), AniList.SeasonOf(new DateTime(2026, month, 5)));

    [Fact]
    public void Racy_titles_are_only_offered_as_new_seasons_of_what_was_watched()
    {
        var l = Lists((AnimeList.Trending, [Of(1, "A"), Of(2, "B"), Of(3, "C"), Of(4, "D"), Of(5, "Ember Falls", genres: ["Ecchi"])]), (AnimeList.Season, [Of(6, "Ember Falls Season 2", 2026, status: "RELEASING", after: [5], genres: ["Ecchi"])]));
        Assert.DoesNotContain(new AnimeTaste(l, []).Rows(DateTimeOffset.UtcNow).SelectMany(r => r.Titles), t => t.Racy);
        Assert.Equal([6], new AnimeTaste(l, [Saw("Ember Falls")]).Rows(DateTimeOffset.UtcNow).Where(r => r.Titles.Any(t => t.Racy)).SelectMany(r => r.Titles).Select(t => t.Id));
    }
}
