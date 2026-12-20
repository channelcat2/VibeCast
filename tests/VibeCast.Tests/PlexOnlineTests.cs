using System.Net;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PlexOnlineTests
{
    /// <summary>Plex's catalog online, as far as Discover asks it.</summary>
    private sealed class Catalog : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        private static string Item(string type, string id, string title, string released, string extra = "") =>
            $$"""{"type":"{{type}}","ratingKey":"{{id}}","guid":"plex://{{type}}/{{id}}","title":"{{title}}","year":{{released[..4]}},"originallyAvailableAt":"{{released}}","thumb":"https://metadata-static.plex.tv/p/{{id}}.jpg" """
            + extra + "}";

        private static string List(params string[] items) => $$"""{"MediaContainer":{"size":{{items.Length}},"Metadata":[""" + string.Join(",", items) + "]}}";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.PathAndQuery;
            lock (Asked) Asked.Add($"{request.Method} {path} {request.Headers.GetValues("X-Plex-Token").Single()}");
            var today = DateTime.Today;
            string Day(int days) => today.AddDays(days).ToString("yyyy-MM-dd");
            var json = path switch
            {
                "/hubs/sections/home/trending-plex" => List(Item("movie", "a1", "Trending Film", "2012-02-09"), """{"type":"clip","ratingKey":"t1","title":"A trailer"}"""),
                "/hubs/sections/home/coming-soon" => List(Item("movie", "c2", "Later", Day(20)), Item("movie", "c1", "Sooner", Day(3))),
                "/hubs/sections/home/top_watchlisted" => List("""{"type":"placeholder"}""", Item("show", "w1", "Watched Show", "2020-01-01")),
                "/library/categories/drama/recently-released" => List(Item("movie", "n1", "Older Film", Day(-9)), Item("show", "s1", "New Show", Day(-1)), Item("movie", "f1", "Not Out", Day(5))),
                "/library/categories/comedy/recently-released" => List(Item("movie", "n2", "Newer Film", Day(-2)), Item("show", "s1", "New Show", Day(-1))),
                "/library/metadata/seed1/similarTitles" => List(Item("movie", "r1", "Like One", "2001-01-01"), Item("movie", "r2", "Like Both", "2002-01-01")),
                "/library/metadata/seed2/similarTitles" => List(Item("movie", "r2", "Like Both", "2002-01-01"), Item("movie", "seed1", "The Seed Itself", "2000-01-01")),
                "/library/metadata/a1?includeGuids=1" => List(Item("movie", "a1", "Trending Film", "2012-02-09",
                    ""","duration":4988992,"tagline":"Be water","Guid":[{"id":"imdb://tt1"},{"id":"tmdb://84383"}],"Genre":[{"tag":"Documentary","id":"5d9c"}]""")),
                "/library/metadata/a1/userState" => """{"MediaContainer":{"UserState":{"ratingKey":"a1","watchlistedAt":1797803865}}}""",
                _ when request.Method == HttpMethod.Put => "{}",
                _ when path.StartsWith("/library/categories/") => List(),
                _ => null,
            };
            return Task.FromResult(json is null ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private static (PlexOnline Online, Catalog Catalog) Make()
    {
        var c = new Catalog();
        return (new PlexOnline(new HttpClient(c), "test", () => "account-token", "https://catalog.test"), c);
    }

    [Fact]
    public async Task MakesTheRowsOfDiscover()
    {
        var (online, catalog) = Make();
        var rows = await online.RowsAsync();
        Assert.Equal(["Trending", "New films", "New series", "Coming soon", "Most watchlisted this week"], rows.Select(r => r.Title));
        Assert.Equal(["Trending Film"], rows[0].Items.Select(t => t.Title)); // No trailers.
        Assert.Equal(["Newer Film", "Older Film"], rows[1].Items.Select(t => t.Title)); // Newest first, nothing that is not out yet.
        Assert.Equal(["New Show"], rows[2].Items.Select(t => t.Title)); // Once, although it is of two kinds.
        Assert.Equal(["Sooner", "Later"], rows[3].Items.Select(t => t.Title));
        Assert.Equal(["Watched Show"], rows[4].Items.Select(t => t.Title)); // Without the empty places.
        Assert.Equal("tv", rows[4].Items[0].Type);
        Assert.StartsWith("https://images.plex.tv/photo?width=300&height=450", rows[0].Items[0].ToItem().Thumb);
        var day = DateTime.Today.AddDays(3); // Coming soon shows the day instead of the year.
        Assert.Equal(day.ToString(day.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture), rows[3].Items[0].Note);
        Assert.All(catalog.Asked, a => Assert.EndsWith(" account-token", a));

        var asked = catalog.Asked.Count;
        await online.RowsAsync();
        Assert.Equal(asked, catalog.Asked.Count); // Kept for a while.
    }

    [Fact]
    public async Task RecommendsTitlesLikeTheWatchedOnesInTurn()
    {
        var (online, _) = Make();
        var watched = new[] { new PlexItem { GuidUri = "plex://movie/seed1" }, new PlexItem { GuidUri = "plex://show/seed2" }, new PlexItem { GuidUri = "local://42" } };
        var found = await online.RecommendAsync(watched);
        Assert.Equal(["Like One", "Like Both"], found.Select(t => t.Title)); // Once each, and never what was watched.
    }

    [Fact]
    public async Task KnowsATitleByItsTmdbNumberAndTheWatchlist()
    {
        var (online, catalog) = Make();
        var t = await online.TitleAsync("a1");
        Assert.NotNull(t);
        Assert.Equal((84383, "a1", 83, "Be water"), (t.Id, t.PlexId, t.Minutes, t.Tagline));
        Assert.Equal(["Documentary"], t.Genres);
        Assert.True(await online.OnWatchlistAsync("a1"));
        await online.SetWatchlistAsync("a1", false);
        Assert.Contains("PUT /actions/removeFromWatchlist?ratingKey=a1 account-token", catalog.Asked);
    }

    [Theory]
    [InlineData("plex://movie/5d7768d37a53e9001e6da007", "5d7768d37a53e9001e6da007")]
    [InlineData("plex://show/abc", "abc")]
    [InlineData("com.plexapp.agents.imdb://tt1?lang=en", null)]
    [InlineData("plex://movie/../x", null)]
    [InlineData(null, null)]
    public void ReadsPlexNames(string? guid, string? id) => Assert.Equal(id, PlexOnline.IdOf(guid));

    [Fact]
    public void ResizesOnlyPicturesOfTheWeb()
    {
        Assert.Null(PlexOnline.Picture("/library/metadata/1/thumb", 300, 450));
        Assert.Equal("https://images.plex.tv/photo?width=300&height=450&minSize=1&upscale=1&url=https%3A%2F%2Fa.test%2Fp.jpg", PlexOnline.Picture("https://a.test/p.jpg", 300, 450));
    }
}
