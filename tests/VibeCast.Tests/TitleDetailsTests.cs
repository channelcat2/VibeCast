using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class TitleDetailsTests
{
    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement;

    [Fact]
    public void ReadsScoresCriticsAndPeople()
    {
        var d = TitleDetails.Parse(Json("""
            {"Rating":[{"image":"imdb://image.rating","type":"audience","value":6.2},{"image":"rottentomatoes://image.rating.rotten","type":"critic","value":3.7},
              {"image":"rottentomatoes://image.rating.upright","type":"audience","value":6.5},{"image":"themoviedb://image.rating","type":"audience","value":6.2},
              {"image":"imdb://image.rating","type":"audience","value":6.0},{"image":"other://x","type":"audience","value":9}],
             "Review":[{"image":"rottentomatoes://image.review.rotten","source":"Some Paper","tag":"A. Critic","text":"It's so solemn, you almost feel cheap eating popcorn."},
              {"image":"rottentomatoes://image.review.fresh","source":"Other","tag":"B","text":"short"}],
             "Director":[{"tag":"David Lynch"}],"Role":[{"tag":"Kyle MacLachlan"},{"tag":"Sean Young"}],
             "Guid":[{"id":"imdb://tt0087182"},{"id":"tmdb://841"}],
             "CommonSenseMedia":[{"oneLiner":"Sci-fi war epic.","AgeRating":[{"age":14}]}]}
            """));
        Assert.Equal(["IMDb", "Rotten Tomatoes", "Audience", "TMDB"], d.Scores.Select(s => s.Source));
        Assert.Equal("37%", d.Scores[1].Value);
        Assert.Equal("65%", d.Scores[2].Value);
        var r = Assert.Single(d.Reviews); // Too short to say anything is left out.
        Assert.Equal((false, "A. Critic", "Some Paper"), (r.Fresh!.Value, r.Author, r.Source));
        Assert.Equal(["David Lynch"], d.Directors);
        Assert.Equal(2, d.Cast.Count);
        Assert.Equal(("tt0087182", 841, 14), (d.Imdb, d.Tmdb!.Value, d.AgeFrom!.Value));
        Assert.Equal("Sci-fi war epic.", d.ForParents);
    }

    [Fact]
    public void EmptyWhenThereIsNothing()
    {
        var d = TitleDetails.Parse(Json("{}"));
        Assert.Empty(d.Scores);
        Assert.Empty(d.Reviews);
        Assert.Null(d.Tmdb);
    }

    [Fact]
    public void FindsTheSameTitleInPlexsCatalog()
    {
        var root = Json("""
            {"MediaContainer":{"SearchResults":[{"SearchResult":[
              {"Metadata":{"type":"movie","title":"Dune","year":2021,"guid":"plex://movie/aaa"}},
              {"Metadata":{"type":"movie","title":"Dune","year":1984,"guid":"plex://movie/bbb"}},
              {"Metadata":{"type":"show","title":"Dune","year":2000,"guid":"plex://show/ccc"}}]}]}}
            """);
        Assert.Equal("bbb", PlexOnline.Match(root, "Dune", 1985, false));
        Assert.Equal("ccc", PlexOnline.Match(root, "Dune", null, true));
        Assert.Null(PlexOnline.Match(root, "Dune", 1990, false));
        Assert.Null(PlexOnline.Match(Json("{}"), "Dune", null, false));
    }

    [Fact]
    public void FindsTheSameTitleOnJustWatch()
    {
        var found = new List<CatalogTitle>
        {
            new() { Id = "1", Type = "movie", Title = "Dune", Year = 2021, TmdbId = 438631 },
            new() { Id = "2", Type = "movie", Title = "Dune", Year = 1984, TmdbId = 841 },
            new() { Id = "3", Type = "show", Title = "Dune: Prophecy", Year = 2024 },
        };
        Assert.Equal("2", Catalog.Same(found, "movie", "Dune", 2021, 841)!.Id); // Its number counts first.
        Assert.Equal("1", Catalog.Same(found, "movie", "Dune", 2022, null)!.Id);
        Assert.Equal("3", Catalog.Same(found, "tv", "Dune Prophecy", null, null)!.Id);
        Assert.Null(Catalog.Same(found, "movie", "Dune", 1999, null));
    }

    [Fact]
    public void PicksTheTrailerInEnglish()
    {
        var c = Json("""
            {"clips":[{"externalId":"YdhPAyApRQ4","provider":"YOUTUBE","name":"Duna: Parte Dos | Tráiler Oficial 2 | Subtitulado"},
              {"externalId":"behind-scen","provider":"YOUTUBE","name":"Behind the scenes"},
              {"externalId":"U2Qp5pL3ovA","provider":"YOUTUBE","name":"Dune: Part Two | Official Trailer 3"},
              {"externalId":"bad id","provider":"YOUTUBE","name":"Trailer"},{"externalId":"x","provider":"VIMEO","name":"Trailer"}]}
            """);
        Assert.Equal("U2Qp5pL3ovA", Catalog.Trailer(c)!.Value.Id);
        Assert.Null(Catalog.Trailer(Json("{}")));
    }

    [Fact]
    public void PicksThreadsThatNameTheTitle()
    {
        var root = Json("""
            {"data":[{"title":"Official Discussion - Dune: Part Two [SPOILERS]","score":1925,"num_comments":400,"created_utc":1709262086},
              {"title":"Dune: Part Two trailer","score":50,"num_comments":2,"created_utc":1690000000},
              {"title":"Dune part two was ok","score":3,"num_comments":1,"created_utc":1709262086},
              {"title":"Something else entirely","score":9000,"num_comments":9,"created_utc":1709262086},
              {"title":"Dune Part Two, back in 2010","score":900,"num_comments":9,"created_utc":1262304000}]}
            """);
        var threads = TitleTalk.Pick(root, "Dune: Part Two", "2024", "movies");
        Assert.Equal(["Official Discussion - Dune: Part Two [SPOILERS]", "Dune: Part Two trailer"], threads.Select(t => t.Title));
        Assert.Equal("r/movies", threads[0].Place);
        Assert.Empty(TitleTalk.Pick(Json("""{"data":null,"error":"Timeout"}"""), "Dune", null, "movies"));
    }
}
