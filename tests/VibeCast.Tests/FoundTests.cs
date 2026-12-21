using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class FoundTests
{
    [Theory]
    [InlineData("/abc_DEF-1.jpg", "https://image.tmdb.org/t/p/w500/abc_DEF-1.jpg")]
    [InlineData("//evil.example/x.jpg", null)]
    [InlineData("/../x.jpg", null)]
    [InlineData("/x.jpg?y=1", null)]
    [InlineData("https://evil.example/x.jpg", null)]
    [InlineData(null, null)]
    public void PicturesOnlyComeFromTmdb(string? file, string? url) => Assert.Equal(url, FoundTitle.Picture(file, "w500"));

    [Fact]
    public void TitlesLookLikePlexOnesButAreNot()
    {
        var item = new FoundTitle { Type = "tv", Id = 1399, Title = "Quiet Town", Year = "2011", Poster = "/p.jpg", State = "requested" }.ToItem();
        Assert.Equal("show", item.Type);
        Assert.Equal("tmdb:tv:1399", item.RatingKey);
        Assert.Null(item.Web);
        Assert.NotNull(item.Found);
        Assert.Equal("Requested", item.DisplaySubtitle);
        Assert.StartsWith("https://image.tmdb.org/", item.Thumb);
        var downloading = new DownloadProgress { Type = "movie", Id = 1, Title = "A", Stage = "downloading", Percent = 0.5, Eta = 1000 + 7200, Quality = "Bluray-2160p" };
        Assert.Equal("Downloading 50%   ·   about 2 hours left   ·   Bluray-2160p", downloading.Describe(1000));
        Assert.Equal(0.5, downloading.ToItem().Progress);
    }

    [Fact]
    public async Task PlexTitlesCarryTheirTmdbNumber()
    {
        using var plex = new FakePlex(movies: 3);
        using var http = new HttpClient();
        var server = new PlexServer(http, "client", plex.Url, "token");
        Assert.Equal(1, (await server.GetItemAsync("1"))?.TmdbId);
        Assert.Equal(1399, (await server.GetItemAsync("5000"))?.TmdbId);
    }
}
