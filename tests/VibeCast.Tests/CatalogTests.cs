using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CatalogTests
{
    private const string Answer = """
        {"data":{"popularTitles":{"edges":[
          {"node":{"id":"tm305113","objectType":"MOVIE","content":{"title":"Dune","originalReleaseYear":2021,"shortDescription":"Paul Atreides travels to Arrakis.","runtime":155,
            "posterUrl":"/poster/249473713/{profile}/dune-2021.{format}","backdrops":[{"backdropUrl":"/backdrop/176313583/{profile}/dune-2021.{format}"}],
            "scoring":{"imdbScore":8},"externalIds":{"tmdbId":"438631"},"genres":[{"translation":"Drama"},{"translation":"Science-Fiction"}]},
            "offers":[
              {"monetizationType":"FLATRATE","presentationType":"_4K","retailPrice":null,"retailPriceValue":null,"standardWebURL":"http://www.netflix.com/title/81091393","package":{"clearName":"Netflix","technicalName":"netflix"}},
              {"monetizationType":"RENT","presentationType":"SD","retailPrice":"$3.99","retailPriceValue":3.99,"standardWebURL":"https://tv.apple.com/movie/dune","package":{"clearName":"Apple TV","technicalName":"itunes"}},
              {"monetizationType":"RENT","presentationType":"_4K","retailPrice":"$5.99","retailPriceValue":5.99,"standardWebURL":"https://tv.apple.com/movie/dune","package":{"clearName":"Apple TV","technicalName":"itunes"}},
              {"monetizationType":"BUY","presentationType":"_4K","retailPrice":"$14.99","retailPriceValue":14.99,"standardWebURL":"https://tv.apple.com/movie/dune","package":{"clearName":"Apple TV","technicalName":"itunes"}},
              {"monetizationType":"ADS","presentationType":"HD","retailPrice":null,"retailPriceValue":null,"standardWebURL":"https://tubitv.com/movies/1","package":{"clearName":"Tubi","technicalName":"tubitv"}},
              {"monetizationType":"CINEMA","presentationType":"HD","standardWebURL":"https://example.com/","package":{"clearName":"Cinema","technicalName":"cinema"}},
              {"monetizationType":"BUY","presentationType":"HD","retailPrice":"$9.99","retailPriceValue":9.99,"standardWebURL":"javascript:alert(1)","package":{"clearName":"Bad","technicalName":"bad"}}
            ]}},
          {"node":{"id":"ts1234","objectType":"SHOW","totalSeasonCount":2,"content":{"title":"Dune: Prophecy","originalReleaseYear":2024,"shortDescription":"The Sisterhood.",
            "posterUrl":"https://evil.example/x.jpg","backdrops":[],"scoring":{"imdbScore":null},"externalIds":{"tmdbId":null},"genres":[]},"offers":[]}},
          {"node":{"id":"bad id!","objectType":"MOVIE","content":{"title":"Nope"},"offers":[]}},
          {"node":{"id":"tp1","objectType":"PERSON","content":{"title":"Somebody"},"offers":[]}}
        ]}}}
        """;

    private static List<CatalogTitle> Parsed() => Catalog.Parse(JsonDocument.Parse(Answer).RootElement);

    [Fact]
    public void ReadsFilmsAndSeriesOnly()
    {
        var all = Parsed();
        Assert.Equal(["Dune", "Dune: Prophecy"], all.Select(t => t.Title));
        var dune = all[0];
        Assert.Equal(("movie", 2021, 155, 8.0, 438631), (dune.Type, dune.Year, dune.Minutes, dune.Imdb, dune.TmdbId));
        Assert.Equal("https://images.justwatch.com/poster/249473713/s592/dune-2021.jpg", dune.Poster);
        Assert.Equal("https://images.justwatch.com/backdrop/176313583/s1920/dune-2021.jpg", dune.Backdrop);
        Assert.Equal(["Drama", "Science-Fiction"], dune.Genres);
        var show = all[1];
        Assert.Equal(("show", 2, null, null), (show.Type, show.Seasons, show.Imdb, show.Poster)); // A picture elsewhere is left out.
    }

    [Fact]
    public void KeepsOnlyOffersThatCanBeOpened()
    {
        var offers = Parsed()[0].Offers;
        Assert.DoesNotContain(offers, o => o.ServiceId is "bad" or "cinema");
        Assert.Equal("https://www.netflix.com/title/81091393", offers.First(o => o.ServiceId == "netflix").Url);
    }

    [Fact]
    public void ListsIncludedFirstThenPrices()
    {
        var p = Parsed()[0].Platforms;
        Assert.Equal(["Netflix", "Tubi", "Apple TV"], p.Select(x => x.Service));
        Assert.Equal("Included with subscription · 4K", p[0].Detail);
        Assert.Equal("Free with ads · HD", p[1].Detail);
        Assert.Equal("Rent $3.99 · Buy $14.99 · 4K", p[2].Detail);
        Assert.Equal([false, false, true], p.Select(x => x.Costs));
    }

    [Fact]
    public void NoteSaysWhereOrFromWhat()
    {
        Assert.Equal("2021 · Netflix", Parsed()[0].Note);
        var bought = new CatalogTitle { Year = 2020, Offers = [new("Apple TV", "itunes", "buy", "HD", "$9.99", 9.99, "https://tv.apple.com/x"), new("Google", "play", "rent", "HD", "$2.99", 2.99, "https://play.google.com/x")] };
        Assert.Equal("2020 · From $2.99", bought.Note);
    }

    [Fact]
    public void BecomesATileThatIsNotOfPlex()
    {
        var item = Parsed()[0].ToItem();
        Assert.Equal(("jw:tm305113", "movie", "Dune"), (item.RatingKey, item.Type, item.Title));
        Assert.NotNull(item.Catalog);
        Assert.Equal("IMDb 8.0", item.Ratings.Single().Replace(',', '.'));
    }

    [Fact]
    public void FindsItsTitleInPlex()
    {
        var dune = Parsed()[0];
        PlexItem byId = new() { RatingKey = "1", Type = "movie", Title = "Dune (2021)", Guids = [new PlexGuid { Id = "tmdb://438631" }] };
        PlexItem byName = new() { RatingKey = "2", Type = "movie", Title = "DUNE", Year = 2021 };
        PlexItem old = new() { RatingKey = "3", Type = "movie", Title = "Dune", Year = 1984 };
        PlexItem other = new() { RatingKey = "4", Type = "movie", Title = "Dune", Guids = [new PlexGuid { Id = "tmdb://841" }] };
        Assert.Equal("1", Catalog.InPlex(dune, [old, byName, byId])?.RatingKey);
        Assert.Equal("2", Catalog.InPlex(dune, [old, byName])?.RatingKey);
        Assert.Null(Catalog.InPlex(dune, [old, other]));
    }

    [Fact]
    public void AFileWithAWrongYearIsStillTheFilm()
    {
        CatalogTitle film = new() { Type = "movie", Title = "1408", Year = 2007 };
        PlexItem copy = new() { RatingKey = "1", Type = "movie", Title = "1408", Year = 2019, GuidUri = "local://959" };
        static bool Known(string type, string name, int year) => Atlas.Shipped.OfName(name, year, type == "show") >= 0;
        Assert.Null(Catalog.InPlex(film, [copy]));
        Assert.Equal("1", Catalog.Misdated(film, [copy], Known)?.RatingKey);
        // Plex knows this one, so its year is right.
        Assert.Null(Catalog.Misdated(film, [new() { RatingKey = "2", Type = "movie", Title = "1408", Year = 2019, GuidUri = "plex://movie/5d77" }], Known));
        // A film of that name came out in the year of the file, so it is not the later one.
        Assert.Null(Catalog.Misdated(new() { Type = "movie", Title = "Dune", Year = 2021 }, [new() { RatingKey = "3", Type = "movie", Title = "Dune", Year = 1984, GuidUri = "local://3" }], Known));
    }

    [Fact]
    public void DropsUnrelatedTitlesAfterTheBest()
    {
        var titles = Enumerable.Range(0, 6).Select(i => new CatalogTitle { Title = i == 5 ? "Fear and Loathing" : i == 4 ? "Dune Drifter" : "Something " + i }).ToList();
        Assert.Equal(5, Catalog.Relevant("dune", titles).Count);
    }

    [Fact]
    public void ReadsYouTubeVideos()
    {
        const string yt = """
            {"contents":{"twoColumnSearchResultsRenderer":{"primaryContents":{"sectionListRenderer":{"contents":[{"itemSectionRenderer":{"contents":[
              {"videoRenderer":{"videoId":"n9xhJrPXop4","title":{"runs":[{"text":"Dune Official Trailer"}]},"ownerText":{"runs":[{"text":"Warner Bros."}]},
                "lengthText":{"simpleText":"3:05"},"shortViewCountText":{"simpleText":"50M views"},"publishedTimeText":{"simpleText":"4 years ago"}}},
              {"movieRenderer":{"videoId":"abcdefghijk"}},
              {"videoRenderer":{"videoId":"livelivelive","title":{"runs":[{"text":"Live"}]}}},
              {"videoRenderer":{"videoId":"bad/id/here","title":{"runs":[{"text":"Bad"}]},"lengthText":{"simpleText":"1:00"}}},
              {"videoRenderer":{"videoId":"Way9Dexny3w","title":{"runs":[{"text":"Part Two"}]},"lengthText":{"simpleText":"1:02:03"}}}
            ]}}]}}}}}
            """;
        var v = VideoSearch.Parse(JsonDocument.Parse(yt).RootElement);
        Assert.Equal(["n9xhJrPXop4", "Way9Dexny3w"], v.Select(p => p.Id));
        Assert.Equal(("youtube", "Dune Official Trailer", "Warner Bros. · 50M views · 4 years ago", 185.0), (v[0].App, v[0].Title, v[0].Detail, v[0].Length));
        Assert.Equal(3723, v[1].Length);
        Assert.Equal("https://www.youtube.com/watch?v=n9xhJrPXop4", v[0].Url);
    }

    [Fact]
    public void ReadsWhatIsLiveAndWhatVideosSayOfThemselves()
    {
        const string yt = """
            {"contents":[
              {"videoRenderer":{"videoId":"n9xhJrPXop4","title":{"runs":[{"text":"A talk"}]},"lengthText":{"simpleText":"3:05"},"detailedMetadataSnippets":[{"snippetText":{"runs":[{"text":"About "},{"text":"bread"}]}}]}},
              {"videoRenderer":{"videoId":"livelivelive","title":{"runs":[{"text":"Bad id"}]}}},
              {"videoRenderer":{"videoId":"livelivelv1","title":{"runs":[{"text":"Rockets"}]},"shortViewCountText":{"runs":[{"text":"2K"},{"text":" watching"}]}}},
              {"videoRenderer":{"videoId":"laterlater1","title":{"runs":[{"text":"Tomorrow"}]},"upcomingEventData":{}}}
            ]}
            """;
        var root = JsonDocument.Parse(yt).RootElement;
        Assert.Equal("About bread", Assert.Single(VideoSearch.Parse(root)).About);
        var live = Assert.Single(VideoSearch.Parse(root, live: true));
        Assert.Equal(("Rockets", "2K watching", 0.0), (live.Title, live.Detail, live.Length));
    }

    /// <summary>As YouTube's own page writes the choices of its filters.</summary>
    [Fact]
    public void AsksYouTubeForAPartOfItsVideos()
    {
        Assert.Equal("EgIQAQ==", VideoSearch.Filter(new("x")));
        Assert.Equal("CAISAhAB", VideoSearch.Filter(new("x") { Order = VideoOrder.Newest }));
        Assert.Equal("CAMSBhABGAJwAQ==", VideoSearch.Filter(new("x") { Order = VideoOrder.MostSeen, Length = VideoLength.Long, Sharp = true }));
        Assert.Equal("EgQIAxAB", VideoSearch.Filter(new("x") { Since = VideoAge.Week }));
        Assert.Equal("EgQQAUAB", VideoSearch.Filter(new("x") { Live = true, Length = VideoLength.Long }));
        Assert.Equal([21, 0.5, null], new[] { "Somebody · 3K views · 3 weeks ago", "Streamed 12 hours ago", "Nobody" }.Select(VideoSearch.Days));
    }
}
