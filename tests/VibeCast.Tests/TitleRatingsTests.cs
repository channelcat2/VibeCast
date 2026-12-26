using System.Net;
using System.Text;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class TitleRatingsTests
{
    private static TitleFound Film(string id, string title, int year, int minutes = 0) => new(id, title, false, year, minutes, 0);
    private static TitleFound Show(string id, string title, int year, int seasons, int minutes = 0) => new(id, title, true, year, minutes, seasons);
    private static string? Pick(RatedTitle asked, params TitleFound[] found) => TitleRatings.Pick(asked, found);

    [Fact]
    public void AFilmIsFoundByNameYearAndLength()
    {
        TitleFound[] killers = [Film("a", "The Killer", 1989, 111), Film("b", "The Killer", 2023, 118), Film("c", "The Killer", 2024, 126), Film("d", "Killer", 2023, 118)];
        Assert.Equal("b", Pick(new("The Killer", false, 2023, 119, 0), killers));
        Assert.Equal("b", Pick(new("The Killer", false, 2023, 0, 0), killers));
        Assert.Equal("a", Pick(new("The Killer", false, 1990, 111, 0), killers)); // A year apart, but as long.
        Assert.Null(Pick(new("The Killer", false, 1990, 0, 0), killers));
        Assert.Null(Pick(new("The Killer", false, 1990, 95, 0), killers));
        Assert.Null(Pick(new("The Killer", false, 0, 118, 0), killers));
        Assert.Null(Pick(new("The Killer", true, 2023, 118, 1), killers));
        Assert.Null(Pick(new("Dune", false, 2020, 155, 0), Film("short", "Dune", 2020, 4))); // Somebody's short film.
        Assert.Equal("x", Pick(new("Twins", false, 2020, 90, 0), Film("x", "Twins", 2020, 91), Film("y", "Twins", 2020, 104)));
        Assert.Null(Pick(new("Twins", false, 2020, 90, 0), Film("x", "Twins", 2020, 91), Film("y", "Twins", 2020, 92)));
        Assert.Equal("z", Pick(new("Fast & Slow: Again!", false, 2020, 0, 0), Film("z", "Fast and Slow - Again", 2020)));
        Assert.Null(Pick(new("!!!", false, 2020, 0, 0), Film("z", "???", 2020)));
    }

    [Fact]
    public void TheNumberOfEpisodesTellsSeriesOfOneNameApart()
    {
        TitleFound[] daybreak = [new("zombies", "Daybreak (2019)", true, 2019, 46, 1, 10), new("other", "Daybreak", true, 2019, 60, 1, 20), new("old", "Daybreak", true, 2012, 10, 1, 5)];
        Assert.Equal("zombies", Pick(new("Daybreak", true, 2019, 45, 1, 10), daybreak));
        Assert.Equal("zombies", Pick(new("Daybreak", true, 2019, 0, 1, 10), daybreak));
        Assert.Null(Pick(new("Daybreak", true, 2019, 45, 1), daybreak));
        Assert.Null(Pick(new("Daybreak", true, 2019, 45, 1, 14), daybreak));
        Assert.Null(Pick(new("Daybreak", true, 2019, 45, 1, 10), [.. daybreak, new("twin", "Daybreak", true, 2020, 44, 1, 10)]));
        Assert.Equal("a", Pick(new("Uncle from Another World", true, 2022, 25, 1, 13), new TitleFound("a", "Uncle from Another World", true, 2022, 24, 1, 13)));
        // Three seasons that the catalog has as a single long one.
        Assert.Equal("a", Pick(new("Sample", true, 2024, 25, 3), new TitleFound("a", "Sample", true, 2016, 25, 1, 78)));
        Assert.Null(Pick(new("Sample", true, 2024, 25, 3), new TitleFound("a", "Sample", true, 2016, 25, 1, 12)));
        Assert.Null(Pick(new("Sample", true, 2024, 60, 3), new TitleFound("a", "Sample", true, 2016, 25, 1, 78)));
    }

    [Fact]
    public void ANameMayBeginWithWhoseItIs()
    {
        TitleFound[] grinch = [Film("new", "The Grinch", 2018, 85), Film("old", "How the Grinch Stole Christmas", 2000, 105), Film("short", "The Grinch", 2018, 12)];
        Assert.Equal("new", Pick(new("Dr. Seuss' The Grinch", false, 2018, 86, 0), grinch));
        Assert.Equal("new", Pick(new("Dr. Seuss\u2019 The Grinch", false, 2018, 86, 0), grinch));
        Assert.Null(Pick(new("Dr. Seuss' The Grinch", false, 2018, 0, 0), grinch));
        Assert.Null(Pick(new("Dr. Seuss' The Grinch", false, 2017, 86, 0), grinch));
        Assert.Equal("a", Pick(new("Sample", false, 2022, 117, 0), Film("a", "Somebody's Sample", 2022, 117)));
        Assert.Null(Pick(new("Schindler's List", false, 1993, 195, 0), Film("a", "List", 1993, 90)));
    }

    /// <summary>Netflix often does not say how long an episode is.</summary>
    [Fact]
    public void YearsAndSeasonsTellSeriesOfOneNameApartWithoutALength()
    {
        TitleFound[] lupin = [new("fr", "Lupin", true, 2021, 45, 3, 25), Show("3rd", "Lupin the 3rd", 1971, 6, 25), new("ph", "Lupin (2007)", true, 2007, 45, 1, 95), Show("tv", "Arsène Lupin", 1971, 2, 55)];
        Assert.Equal("fr", Pick(new("Lupin", true, 2023, 0, 3), lupin));
        Assert.Equal("fr", Pick(new("Lupin", true, 2026, 0, 4), lupin)); // A part that the catalog does not have yet.
        Assert.Equal("ph", Pick(new("Lupin", true, 2007, 0, 1, 95), lupin));
        Assert.Null(Pick(new("Lupin", true, 2015, 0, 1), lupin));
        Assert.Null(Pick(new("Lupin", true, 2023, 90, 3), lupin));
        // Two that fit.
        Assert.Null(Pick(new("Kingdom", true, 2020, 0, 2), Show("a", "Kingdom", 2019, 2, 45), Show("b", "Kingdom (2014)", 2014, 3, 43)));
        // The other may be three seasons in one.
        Assert.Null(Pick(new("Sample", true, 2024, 0, 3), Show("a", "Sample", 2021, 3, 45), new("b", "Sample", true, 2018, 25, 1, 60)));
        TitleFound[] shameless = [Show("us", "Shameless (US)", 2011, 11, 60), Show("uk", "Shameless", 2004, 11, 90)];
        Assert.Equal("us", Pick(new("Shameless (U.S.)", true, 2020, 0, 11), shameless));
        Assert.Null(Pick(new("Shameless (U.S.)", true, 2020, 0, 11), shameless[1], Show("x", "Shameless", 2017, 1, 45)));
        Assert.Null(Pick(new("Pluto", true, 2023, 0, 1, 8), new TitleFound("th", "Pluto", true, 2024, 45, 1, 12)));
    }

    [Fact]
    public void ANameMayHaveMoreWordsElsewhere()
    {
        foreach (var name in new[] { "SAS: Rogue Heroes", "SAS Rogue Heroes", "SAS - Rogue Heroes" })
        {
            Assert.Equal("a", Pick(new("Rogue Heroes", true, 2025, 0, 2), Show("a", name, 2022, 2, 59), Show("b", "Heroes", 2006, 4, 43)));
            Assert.Equal("a", Pick(new(name, true, 2025, 58, 2), Show("a", "Rogue Heroes", 2022, 2, 59)));
        }
        Assert.Equal("a", Pick(new("Rogue Heroes", true, 2025, 0, 2), Show("a", "SAS: Rogue Heroes", 2022, 3, 59))); // One more has been announced.
        var heroes = Show("a", "SAS: Rogue Heroes", 2022, 2, 59);
        Assert.Null(Pick(new("Rogue Heroes", true, 2025, 0, 2), heroes, Show("b", "Marvel: Rogue Heroes", 2023, 2, 24)));
        Assert.Null(Pick(new("Rogue Heroes", true, 2025, 0, 2), heroes, Show("b", "Rogue Heroes", 1980, 1, 30))); // The very name is there, and does not fit.
        Assert.Null(Pick(new("Rogue Heroes", true, 2025, 20, 2), heroes));
        Assert.Null(Pick(new("Rogue Heroes", true, 2025, 0, 5), heroes));
        Assert.Null(Pick(new("Rogue Heroes", true, 2022, 0, 1), Show("a", "The Making of: Rogue Heroes", 2022, 1)));
        Assert.Null(Pick(new("Kingdom", true, 2022, 0, 6), Show("a", "Animal Kingdom", 2016, 6, 50)));
        Assert.Null(Pick(new("Pluto", true, 2015, 0, 1), Show("a", "Destination: Pluto", 2015, 1, 8))); // One word without a length.
        // An offshoot is not the series itself.
        Assert.Null(Pick(new("Sample: Germany", true, 2023, 50, 1), Show("a", "Sample", 2023, 1, 50)));
        Assert.Equal("a", Pick(new("Trollhunters", true, 2016, 24, 1, 26), new TitleFound("a", "Trollhunters: Tales of Arcadia", true, 2016, 24, 1, 26)));
        Assert.Equal("a", Pick(new("Sample", false, 2022, 117, 0), Film("a", "Sample: The Whole Story", 2022, 116), Film("b", "Sample: Behind the Scenes", 2022, 117)));
        Assert.Null(Pick(new("Sample", false, 2022, 0, 0), Film("a", "Sample: The Whole Story", 2022, 116)));
    }

    [Fact]
    public async Task OneBadTitleHoldsUpNoOther()
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-ratings");
        try
        {
            var plex = new Plex { Status = HttpStatusCode.InternalServerError };
            var ratings = new TitleRatings(new PlexOnline(new HttpClient(plex), "test", () => "account-token", "https://catalog.test"), Path.Combine(folder.FullName, "ratings.json"), new Clock());
            Assert.Null(await ratings.OfAsync(new("Bad", false, 2020, 90, 0)));
            plex.Status = HttpStatusCode.OK;
            Assert.Null(await ratings.OfAsync(new("Bad", false, 2020, 90, 0))); // Not at once again.
            Assert.Single(plex.Asked);
            Assert.Equal(2, (await ratings.OfAsync(new("Dune", false, 2021, 156, 0)))!.Count);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("imdb", "8.4"), InlineData("critics", "93%"), InlineData("audience", "88%"), InlineData("tmdb", "8.1")]
    [InlineData("all", "8.4"), InlineData("somebody new", "8.4"), InlineData(null, "8.4")] // Settings of other versions.
    public void OnlyTheChosenSourceIsShown(string? id, string value)
    {
        Score[] all = [new("TVDB", "7.0"), new("TMDB", "8.1"), new("Audience", "88%"), new("Rotten Tomatoes", "93%"), new("IMDb", "8.4")];
        Assert.Equal(value, RatingSource.One(all, id)?.Value);
        Assert.Null(RatingSource.One(all.Where(s => s.Value != value), id)); // And never another number in its place.
    }

    [Fact]
    public void ASeriesHasToFitItsNewestYearAndSeasons()
    {
        TitleFound[] pieces = [Show("anime", "One Piece", 1999, 23, 24), Show("live", "ONE PIECE (2023)", 2023, 3, 60), Show("other", "The One Piece", 2027, 1, 24)];
        Assert.Equal("live", Pick(new("ONE PIECE", true, 2026, 62, 3), pieces));
        Assert.Null(Pick(new("ONE PIECE", true, 2026, 24, 3), pieces)); // Three seasons of the animated one.
        Assert.Null(Pick(new("ONE PIECE", true, 2026, 0, 3), pieces));
        Assert.Equal("live", Pick(new("ONE PIECE", true, 2023, 60, 1, 8), pieces)); // Its later seasons are listed already.
        Assert.Equal("us", Pick(new("The Office (U.S.)", true, 2012, 22, 9), Show("us", "The Office (US)", 2005, 9, 22), Show("uk", "The Office", 2001, 2, 30)));
        Assert.Equal("new", Pick(new("Hunter X Hunter (2011)", true, 2014, 23, 6), Show("new", "Hunter x Hunter", 2011, 3, 24), Show("old", "Hunter x Hunter", 1999, 3, 24)));
        Assert.Equal("us", Pick(new("House of Cards", true, 2018, 52, 6), Show("us", "House of Cards (US)", 2013, 6, 50), Show("uk", "House of Cards", 1990, 3, 55)));
        Assert.Equal("a", Pick(new("Sample", true, 2022, 0, 4), Show("a", "Sample", 2016, 4)));
        Assert.Null(Pick(new("Sample", true, 2024, 0, 1), Show("a", "Sample", 1985, 1))); // A new series with an old name.
        Assert.Null(Pick(new("Sample", true, 2024, 0, 6), Show("a", "Sample", 2022, 2)));
        Assert.Null(Pick(new("Sample", true, 2020, 0, 1), Show("a", "Sample", 2023, 1)));
    }

    private sealed class Plex : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            lock (Asked) Asked.Add(path);
            var json = path.StartsWith("/library/search")
                ? """{"MediaContainer":{"SearchResults":[{"SearchResult":[{"Metadata":{"type":"movie","title":"Dune","year":2021,"duration":9324000,"guid":"plex://movie/aaa"}},{"Metadata":{"type":"clip"}}]}]}}"""
                : """{"MediaContainer":{"Metadata":[{"Rating":[{"image":"imdb://image.rating","type":"audience","value":8},{"image":"rottentomatoes://image.rating.ripe","type":"critic","value":8.3}]}]}}""";
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task RatingsAreKeptAndAskedForAgainLater()
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-ratings");
        try
        {
            var (plex, clock, file) = (new Plex(), new Clock(), Path.Combine(folder.FullName, "ratings.json"));
            TitleRatings Make() => new(new PlexOnline(new HttpClient(plex), "test", () => "account-token", "https://catalog.test"), file, clock);
            var (ratings, dune) = (Make(), new RatedTitle("Dune", false, 2021, 156, 0));

            plex.Status = HttpStatusCode.TooManyRequests;
            Assert.Null(await ratings.OfAsync(dune));
            Assert.Null(await ratings.OfAsync(dune));
            Assert.Single(plex.Asked); // It is left alone for a while.
            plex.Status = HttpStatusCode.OK;
            clock.Now += TimeSpan.FromMinutes(2);

            var scores = await ratings.OfAsync(dune);
            Assert.Equal(["IMDb", "Rotten Tomatoes"], scores!.Select(s => s.Source));
            Assert.Equal("83%", scores![1].Value);
            Assert.Equal(3, plex.Asked.Count);
            Assert.Empty((await ratings.OfAsync(new("Dune", false, 1984, 137, 0)))!);
            Assert.Equal(4, plex.Asked.Count);

            // The next start knows them, and the file names no title.
            ratings.Save();
            Assert.DoesNotContain("dune", await File.ReadAllTextAsync(file), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(2, (await Make().OfAsync(dune))!.Count);
            Assert.Equal(4, plex.Asked.Count);

            // A title whose number is known needs no search.
            Assert.Null(ratings.AtHand("5d776d1847dd6e001f6f002f"));
            Assert.Equal(2, (await ratings.OfAsync("5d776d1847dd6e001f6f002f", 2021))!.Count);
            Assert.Equal(2, ratings.AtHand("5d776d1847dd6e001f6f002f")!.Count);
            var asked = plex.Asked.Count;
            await ratings.OfAsync("5d776d1847dd6e001f6f002f", 2021);
            Assert.Equal(asked, plex.Asked.Count);

            clock.Now += TimeSpan.FromDays(15);
            await Make().OfAsync(dune);
            Assert.True(plex.Asked.Count > asked);

            await File.WriteAllTextAsync(file, "{\"x\":null, damaged");
            Assert.Equal(2, (await Make().OfAsync(dune))!.Count);
        }
        finally { folder.Delete(true); }
    }
}

/// <summary>Which picture stands for whom.</summary>
public class RatingIconTests
{
    [Theory]
    [InlineData("IMDb", "8.4", "star")]
    [InlineData("Rotten Tomatoes", "60%", "fresh")]
    [InlineData("Rotten Tomatoes", "59%", "rotten")]
    [InlineData("Audience", "100%", "popcorn")]
    [InlineData("Audience", "7%", "spilled")]
    [InlineData("TMDB", "7.8", "clapper")]
    public void TheVerdictPicksThePicture(string source, string value, string icon) => Assert.Equal(icon, RatingIcon.Of(new(source, value)).Id);
}

/// <summary>How Netflix shows them. In a class and an Edge of its own, so that it runs beside the others.</summary>
public class NetflixRatingsTests(HeadlessEdge edge) : NetflixScreenTestsShared(edge), IClassFixture<HeadlessEdge>
{
    private const string Facts = """
        const real = window.fetch;
        window.fetch = async (what, o) => {
            const r = await real(what, o);
            if (typeof o?.body !== 'string' || JSON.parse(o.body).operationName !== 'MiniModalQuery') return r;
            const a = await r.json();
            for (const v of a.data.unifiedEntities) Object.assign(v, { latestYear: 2020 + v.videoId % 10, runtimeSec: 6000 }, v.videoId === 50 ? { numSeasonsLabel: '2 Seasons' } : {});
            return new Response(JSON.stringify(a));
        };
        """ + Inside;
    private const string Inside = "window.inside = s => [...document.querySelectorAll('*')].find(e => e.shadowRoot?.querySelector('.stage'))?.shadowRoot.querySelector(s);";

    [Fact]
    public async Task RatingsAreShownWhenTheyAreWanted()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, "window.__vibecastRatings = 'imdb';" + Facts);
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the screen with its rows");
        await page.Wait("""localStorage.told?.includes('"rate"') && localStorage.told.includes('Sample Series')""");
        var told = await page.Evaluate("localStorage.told");
        Assert.Contains("""{\"id\":\"1\",\"title\":\"Sample One\",\"series\":false,\"year\":2021,\"minutes\":100,\"seasons\":0,\"episodes\":0}""", told);
        Assert.Contains("""{\"id\":\"50\",\"title\":\"Sample Series\",\"series\":true,\"year\":2020,\"minutes\":0,\"seasons\":2,\"episodes\":0}""", told);

        // The place for it is there before it is known, so nothing moves when it comes.
        const string Places = "['.title', '.about'].map(s => inside('.card.on ' + s)).map(e => [e.offsetLeft, e.offsetTop, e.clientWidth, e.offsetHeight]).join()"; // Where they lie, however far the page has glided in.
        var before = await page.Evaluate(Places);
        await page.Evaluate("__vibecastTv.rated('1', [['IMDb', '8.4', 'star', 'imdb'], ['Critics', '93%', 'fresh', 'critics'], ['Audience', '58%', 'spilled', 'audience'], ['TMDB', '8.1', 'clapper', 'tmdb']]); __vibecastTv.rated('2', []); __vibecastTv.rated('50', [['TMDB', '7.5', 'clapper', 'tmdb']])");
        await page.Wait("inside('.card.on .rated')?.textContent === '8.4'");
        Assert.Equal(before, await page.Evaluate(Places));
        Assert.Equal("\"IMDb 8.4\"", await page.Evaluate("[...inside('.card.on .rated').children].map(e => e.getAttribute('aria-label')).join()"));
        Assert.Equal("true", await page.Evaluate("[...inside('.card.on .rated').querySelectorAll('svg')].every(s => s.getBBox().width > 15 && s.children.length)"));
        // Beside the name and not over the picture. Whoever has none from IMDb shows nothing, and not the number of somebody else.
        Assert.Equal("true", await page.Evaluate("(() => { const c = inside('.card.on'), [t, r] = ['.title', '.rated'].map(s => c.querySelector(s).getBoundingClientRect()); return Math.abs(t.top + t.height / 2 - r.top - r.height / 2) < 5 && r.right <= t.right + 1; })()"));
        Assert.Equal("true", await page.Evaluate("!inside('.pic .rates') && !inside('.marks .rates')"));
        Assert.Equal("1", await page.Evaluate("inside('.rows').querySelectorAll('.rated').length"));

        // Turned off and on again in the settings, while the page is open.
        await page.Evaluate("window.__vibecastRatings = null; __vibecastTv.ratings()");
        await page.Wait("getComputedStyle(inside('.card.on .rated')).display === 'none'");
        await page.Evaluate("window.__vibecastRatings = 'imdb'; __vibecastTv.ratings()");
        await page.Wait("getComputedStyle(inside('.card.on .rated')).display !== 'none'");

        // Another source is there at once.
        await page.Evaluate("window.__vibecastRatings = 'audience'; __vibecastTv.ratings()");
        await page.Wait("inside('.card.on .rated')?.textContent === '58%'");
        await page.Evaluate("window.__vibecastRatings = 'tmdb'; __vibecastTv.ratings()");
        await page.Wait("inside('.rows').querySelectorAll('.rated').length === 2");

        // Only the selected title shows its own. It goes along with the selection, and leaves with it.
        const string Seen = "[...inside('.rows').querySelectorAll('.rated')].filter(e => getComputedStyle(e).visibility === 'visible' && +getComputedStyle(e).opacity > .99).map(e => e.textContent + !!e.closest('.card.on')).join()";
        await page.Wait($"{Seen} === '8.1true'");
        await page.Evaluate("__vibecastTv.rated('2', [['TMDB', '6.6', 'clapper', 'tmdb']])");
        await page.Wait("inside('.rows').querySelectorAll('.rated').length === 3");
        Assert.Equal("\"8.1true\"", await page.Evaluate(Seen));
        var spot = JsonDocument.Parse(await page.Evaluate("(r => [r.left + r.width / 2, r.top + 30].map(Math.round))([...inside('.rows').querySelectorAll('.card')].find(c => c.querySelector('.rated')?.textContent === '6.6').querySelector('.pic').getBoundingClientRect())")).RootElement;
        foreach (var by in new[] { 0, 12, 24 }) await page.Move(spot[0].GetInt32() + by, spot[1].GetInt32() + by);
        await page.Wait($"{Seen} === '6.6true'");
        Assert.Empty(page.Errors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatWasWatchedHasNone(bool begun)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        const string Again = "let site; Object.defineProperty(window, 'netflix', { get: () => site, set(v) { site = v; v.reactContext.models.graphql.data['Page:1']['sections({\"first\":8})'].edges[1].node.displayString = 'Watch It Again'; } });";
        await using var page = await OpenNetflixFilm("/browse", end.Token, "window.__vibecastRatings = 'imdb';" + Inside + (begun ? Begun : Again));
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the screen with its rows");
        await page.Evaluate("['1', '2', '50'].forEach(i => __vibecastTv.rated(i, [['IMDb', '8.4', 'star', 'imdb']]))");
        await page.Wait("!!inside('.card.on .rated')"); // The first row has them.
        Assert.Equal("[true,0,0]", await page.Evaluate("(r => [r.querySelectorAll('.card').length > 0, r.querySelectorAll('.rated').length, r.querySelectorAll('.rateable').length])(inside('.rows').querySelectorAll('.row')[1])"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task ThePageOfATitleSaysMore()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, "window.__vibecastRatings = 'imdb';" + Facts
            + "sessionStorage.setItem('vibecast-tv', JSON.stringify({ trail: [], now: { screen: 'series', arg: { id: '50', title: 'Sample Series' } } }));");
        await page.Until(d => IsOpen(d, "series"), "the series");
        await page.Wait("localStorage.told?.includes('\"rate\"')");
        await page.Evaluate("__vibecastTv.rated('50', [['IMDb', '8.4', 'star', 'imdb'], ['Critics', '93%', 'fresh', 'critics'], ['Audience', '58%', 'spilled', 'audience'], ['TMDB', '8.1', 'clapper', 'tmdb']])");
        await page.Wait("inside('.plate .facts .rates')?.textContent === '8.493%58%8.1'");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task WhatHadNoAnswerIsAskedForAgain()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        const string Quicker = "const wait = window.setTimeout; window.setTimeout = (f, ms, ...more) => wait(f, ms >= 20000 && more.length ? 200 : ms, ...more);";
        await using var page = await OpenNetflixFilm("/browse", end.Token, "window.__vibecastRatings = 'imdb';" + Quicker + Facts);
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the screen with its rows");
        await page.Wait("(localStorage.told || '').split('\"rate\"').length > 2"); // Nobody has moved.
        await page.Evaluate("Array.from({ length: 99 }, (_, i) => __vibecastTv.rated(String(i), []))");
        await Task.Delay(500, end.Token);
        var asked = await page.Evaluate("(localStorage.told || '').split('\"rate\"').length");
        await Task.Delay(700, end.Token);
        Assert.Equal(asked, await page.Evaluate("(localStorage.told || '').split('\"rate\"').length"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task NothingIsAskedWithoutThem()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token, Facts);
        await page.Until(d => IsOpen(d, "home") && Filled(d) >= 2, "the screen with its rows");
        await Task.Delay(800, end.Token); // Longer than it waits before it asks.
        Assert.Equal("false", await page.Evaluate("(localStorage.told || '').includes('\"rate\"')"));
        Assert.Empty(page.Errors);
    }
}
