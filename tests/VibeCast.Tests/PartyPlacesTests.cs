using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class PartyPlacesTests
{
    [Theory]
    [InlineData("youtube", "https://www.youtube.com/watch?v=abcdefghi_-&t=30s", "abcdefghi_-")]
    [InlineData("youtube", "https://www.youtube.com/watch?list=x&v=abcdefghi_-", "abcdefghi_-")]
    [InlineData("youtube", "https://www.youtube.com/results?search_query=x", null)]
    [InlineData("netflix", "https://www.netflix.com/watch/80100172?trackId=1", "80100172")]
    [InlineData("netflix", "https://www.netflix.com/browse", null)]
    [InlineData("crunchyroll", "https://www.crunchyroll.com/de/watch/GRDQPM1ZY/a-title", "GRDQPM1ZY")]
    [InlineData("twitch", "https://www.twitch.tv/videos/123456", "videos/123456")]
    [InlineData("twitch", "https://www.twitch.tv/some_channel", "some_channel")]
    [InlineData("twitch", "https://www.twitch.tv/some_channel/clip/SomeWords-ab_12", "some_channel/clip/SomeWords-ab_12")]
    [InlineData("twitch", "https://www.twitch.tv/directory/all", null)]
    [InlineData("instagram", "https://www.instagram.com/reels/Dg4fEcSNxGg/", "Dg4fEcSNxGg")]
    [InlineData("instagram", "https://www.instagram.com/reel/Dg4fEcSNxGg/?igsh=abc", "Dg4fEcSNxGg")]
    [InlineData("instagram", "https://www.instagram.com/some.one/reel/Dg4f_c-NxGg", "Dg4f_c-NxGg")]
    [InlineData("instagram", "https://www.instagram.com/reels/", null)]
    [InlineData("instagram", "https://www.instagram.com/some.one/reels/", null)]
    [InlineData("instagram", "https://www.instagram.com/p/Dg4fEcSNxGg/", null)]
    [InlineData("instagram", "https://www.instagram.com/accounts/login/", null)]
    [InlineData("twitch", "https://www.twitch.tv/some_channel/clips", null)]
    [InlineData("disney", "https://www.disneyplus.com/en-gb/play/0a1b2c3d-1111-2222", "0a1b2c3d-1111-2222")]
    [InlineData("hulu", "https://www.hulu.com/watch/0a1b2c3d-1111-2222", "0a1b2c3d-1111-2222")]
    [InlineData("max", "https://play.hbomax.com/video/watch/0a1b2c3d-1111/9a1b2c3d-1111", "0a1b2c3d-1111/9a1b2c3d-1111")]
    [InlineData("prime", "https://www.primevideo.com/detail/A-Title/0ABCDEFGH123/ref=x", "0ABCDEFGH123")]
    [InlineData("appletv", "https://tv.apple.com/us/movie/a-title/umc.cmc.abc123", "us/movie/a-title/umc.cmc.abc123")]
    [InlineData("netflix", "https://evil.example/watch/80100172", null)]
    public void A_film_has_one_name(string app, string address, string? key)
    {
        Assert.Equal(key, PartyPlaces.Key(app, address));
        if (key is not null) Assert.Equal(key, PartyPlaces.Key(app, PartyPlaces.Address(app, key)));
    }

    [Theory]
    [InlineData("youtube", "abcdefghi_-&x=1")]
    [InlineData("youtube", "../redirect?q=evil")]
    [InlineData("twitch", "../settings")]
    [InlineData("instagram", "../accounts/logout")]
    [InlineData("twitch", "settings/profile")]
    [InlineData("max", "aaaaaaaa/../../..")]
    [InlineData("nothing", "x")]
    public void Nobody_is_sent_to_another_page(string app, string key) => Assert.Null(PartyPlaces.Address(app, key));

    [Fact]
    public void Plex_has_names_of_its_own()
    {
        Assert.True(PartyPlaces.IsPlex("plex://movie/5d776825880197001ec90a22"));
        Assert.False(PartyPlaces.IsPlex("plex://movie/5d77&x=1"));
        // One that Plex itself has no name for is found on the same server only.
        var home = new PlexItem { Type = "movie", RatingKey = "71", GuidUri = "local://71" };
        var key = PartyPlaces.PlexKey(home, "abc123");
        Assert.Equal(("server/abc123/71", true), (key, PartyPlaces.IsPlex(key)));
        Assert.Equal("71", PartyPlaces.OnServer(key!, "abc123"));
        Assert.Null(PartyPlaces.OnServer(key!, "other1"));
        Assert.Null(PartyPlaces.PlexKey(home, null));
        Assert.False(PartyPlaces.IsPlex("server/abc123/71?x=1"));
        Assert.Equal("plex://movie/5d776825880197001ec90a22", PartyPlaces.PlexKey(new PlexItem { Type = "movie", RatingKey = "71", GuidUri = "plex://movie/5d776825880197001ec90a22" }, "abc123"));
        Assert.False(PartyPlaces.IsPlex("local://123"));
    }
}
