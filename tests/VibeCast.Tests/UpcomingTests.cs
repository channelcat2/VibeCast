using System.Globalization;
using System.Net;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class UpcomingTests
{
    private static readonly DateOnly Today = new(2026, 12, 30);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        public TimeSpan Ahead;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("test", Ahead, "test", "test");
    }

    /// <summary>Plex's catalog online with one series of four seasons.</summary>
    private sealed class Catalog : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        public HttpStatusCode Says = HttpStatusCode.OK;
        public int Long; // So many episodes has the last season, one a day until ten days from now.

        private static string Episode(string id, int number, string? day) =>
            $$"""{"type":"episode","ratingKey":"{{id}}","guid":"plex://episode/{{id}}","title":"Title {{number}}",{{(day is null ? "" : $"\"originallyAvailableAt\":\"{day}\",")}}"index":{{number}} }""";
        private static string List(IEnumerable<string> items, int? total = null) => $$"""{"MediaContainer":{"totalSize":{{total ?? items.Count()}},"Metadata":[""" + string.Join(",", items) + "]}}";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            Asked.Add(path);
            var start = path.Contains("Start=") ? int.Parse(path.Split("Start=")[1].Split('&')[0]) : 0;
            var json = path.Split('?')[0] switch
            {
                "/library/metadata/show1/children" => List([.. Enumerable.Range(0, 5).Select(s => $$"""{"type":"season","ratingKey":"s{{s}}","guid":"plex://season/s{{s}}","title":"Season {{s}}","index":{{s}}}""")]),
                "/library/metadata/s4/children" when Long > 0 => List(Enumerable.Range(1, Long).Skip(start).Take(100).Select(i => Episode($"d{i}", i, Today.AddDays(i - Long + 10).ToString("yyyy-MM-dd"))), Long),
                "/library/metadata/s4/children" => List([Episode("e41", 1, "2027-03-01"), Episode("e42", 2, null), Episode("e43", 3, "2027")]),
                "/library/metadata/s3/children" => List([Episode("e31", 1, "2026-12-20"), Episode("e32", 2, "2026-12-30"), Episode("e33", 3, "2027-01-06")]),
                _ => null,
            };
            var says = Says != HttpStatusCode.OK ? Says : json is null ? HttpStatusCode.NotFound : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(says) { Content = new StringContent(json ?? "{}", Encoding.UTF8, "application/json") });
        }
    }

    private static async Task With(Func<Func<Upcoming>, Catalog, Clock, Task> what)
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-upcoming");
        try
        {
            var (catalog, clock) = (new Catalog(), new Clock());
            await what(() => new Upcoming(new PlexOnline(new HttpClient(catalog), "test", () => "account-token", "https://catalog.test"), Path.Combine(folder.FullName, "upcoming.json"), clock), catalog, clock);
        }
        finally { folder.Delete(true); }
    }

    private static UpcomingEpisode Coming(int season, int number, string day, string id = "", string title = "") => new(id.Length > 0 ? id : $"c{season}x{number}", season, $"Season {season}", number, title, day, null, null);
    private static PlexItem Own(int season, int number, string? id = null, string title = "", string? day = null) => new()
    {
        Type = "episode", RatingKey = $"{season * 100 + number}", ParentIndex = season, Index = number, Title = title, OriginallyAvailableAt = day, GuidUri = id is null ? null : $"plex://episode/{id}",
    };
    private static string Places(IEnumerable<PlexItem> all) => string.Join(" ", all.Select(e => $"{e.ParentIndex}x{e.Index}{(e.Comes is null ? "" : "?")}"));

    [Fact]
    public Task Only_the_last_two_seasons_are_asked_for_and_only_days_to_come_are_kept() => With(async (make, catalog, _) =>
    {
        var found = await make().OfAsync("plex://show/show1");
        Assert.Equal(["4x1 2027-03-01", "3x2 2026-12-30", "3x3 2027-01-06"], found.Select(e => $"{e.Season}x{e.Number} {e.Day}")); // None without a whole date.
        Assert.Equal(["show1", "s4", "s3"], catalog.Asked.Select(a => a.Split('/')[3]));
    });

    [Fact]
    public Task Of_a_very_long_season_the_end_is_read() => With(async (make, catalog, _) =>
    {
        catalog.Long = 260;
        var found = await make().OfAsync("plex://show/show1");
        Assert.Equal(12, found.Count(e => e.Season == 4)); // Yesterday's as well, for whoever changes to a time zone behind.
        Assert.Equal(4, catalog.Asked.Count);
    });

    [Fact]
    public Task The_answer_is_kept_also_after_a_restart_and_asked_for_again_later() => With(async (make, catalog, clock) =>
    {
        await make().OfAsync("plex://show/show1");
        var again = make();
        Assert.Equal(3, again.AtHand("plex://show/show1").Count);
        await again.OfAsync("plex://show/show1");
        Assert.Equal(3, catalog.Asked.Count);
        clock.Now += TimeSpan.FromHours(13);
        await again.OfAsync("plex://show/show1");
        Assert.Equal(6, catalog.Asked.Count);
    });

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public Task After_the_first_refusal_nothing_is_asked_for_a_while(HttpStatusCode says) => With(async (make, catalog, clock) =>
    {
        var upcoming = make();
        await upcoming.OfAsync("plex://show/show1");
        clock.Now += TimeSpan.FromHours(13);
        catalog.Asked.Clear();
        catalog.Says = says;
        Assert.Equal(3, (await upcoming.OfAsync("plex://show/show1")).Count); // What was known stays.
        Assert.Contains($"{(int)says}", upcoming.Problem);
        await upcoming.OfAsync("plex://show/show1");
        await upcoming.OfAsync("plex://show/another");
        Assert.Single(catalog.Asked);
        (catalog.Says, clock.Now) = (HttpStatusCode.OK, clock.Now + TimeSpan.FromMinutes(31));
        await upcoming.OfAsync("plex://show/show1");
        Assert.Null(upcoming.Problem);
        Assert.Equal(4, catalog.Asked.Count);
    });

    [Fact]
    public Task A_series_that_Plex_has_not_matched_or_does_not_know_has_none() => With(async (make, catalog, _) =>
    {
        var upcoming = make();
        foreach (var guid in new[] { null, "local://5", "com.plexapp.agents.thetvdb://81189?lang=en" }) Assert.Empty(await upcoming.OfAsync(guid));
        Assert.Empty(catalog.Asked);
        for (var i = 0; i < 2; i++) Assert.Empty(await upcoming.OfAsync("plex://show/unknown"));
        Assert.Single(catalog.Asked);
        Assert.Null(upcoming.Problem);
    });

    [Theory]
    [InlineData(-9, "2026-12-30")]
    [InlineData(13, "2026-12-31")]
    public Task Today_is_the_day_where_the_viewer_is(int ahead, string day) => With((make, _, clock) =>
    {
        clock.Ahead = TimeSpan.FromHours(ahead);
        Assert.Equal(day, make().Today.ToString("yyyy-MM-dd"));
        return Task.CompletedTask;
    });

    [Fact]
    public void They_stand_in_their_places_and_specials_stay_last() => Assert.Equal("1x1 1x2? 1x3 1x4? 2x1? 0x1",
        Places(Upcoming.Weave([Own(0, 1), Own(1, 1), Own(1, 3)], null, [Coming(2, 1, "2027-02-01"), Coming(1, 4, "2027-01-06"), Coming(1, 2, "2026-12-30")], Today)));

    [Fact]
    public void What_is_in_the_library_is_never_among_them()
    {
        PlexItem[] library = [Own(1, 1), Own(1, 9, "same"), Own(4, 7, title: "The Long Night", day: "2027-01-08")];
        UpcomingEpisode[] coming =
        [
            Coming(1, 1, "2027-01-05"), // The same place.
            Coming(1, 2, "2027-01-06", "same"), // Counted in another way.
            Coming(1, 3, "2027-01-08", title: "The long night"), // An old library, without Plex's names.
            Coming(1, 4, "2027-01-09"), Coming(1, 4, "2027-01-10", "twice"),
        ];
        Assert.Equal("1x1 1x4? 1x9 4x7", Places(Upcoming.Weave(library, null, coming, Today)));
    }

    [Fact]
    public void One_whose_day_has_passed_is_gone_and_one_of_today_is_there() =>
        Assert.Equal("1x2? 1x3?", Places(Upcoming.Weave([], null, [Coming(1, 1, "2026-12-29"), Coming(1, 2, "2026-12-30"), Coming(1, 3, "2026-12-31")], Today)));

    [Fact]
    public void Nothing_can_play_one()
    {
        var one = Assert.Single(Upcoming.Weave([], new() { RatingKey = "5", Title = "Show", Art = "/art" }, [Coming(1, 2, "2027-01-09")], Today));
        Assert.False(one.IsPlayable);
        Assert.False(one.IsWatched);
        Assert.NotEqual("episode", one.Type);
        Assert.Null(one.GuidUri); // A party could not find it either.
        Assert.Null(MediaChoice.Best(one));
        Assert.Equal(("Episode 2", "Season 1", "/art"), (one.Title, one.ParentTitle, one.Art));
    }

    [Theory]
    [InlineData("2026-12-30", "Today", "Comes out today")]
    [InlineData("2026-12-31", "Tomorrow", "Comes out tomorrow")]
    [InlineData("2027-01-04", "Monday", "Comes out on Monday")]
    [InlineData("2027-01-06", "Wed, Jan 6", "Comes out on Wednesday, January 6")] // The same weekday as today.
    [InlineData("2027-12-01", "Dec 1, 2027", "Comes out on December 1, 2027")]
    public void Days_in_words(string day, string brief, string words)
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try { Assert.Equal((brief, words), (Upcoming.Short(Upcoming.DayOf(day)!.Value, Today), Upcoming.Words(Upcoming.DayOf(day)!.Value, Today))); }
        finally { CultureInfo.CurrentCulture = was; }
    }
}
