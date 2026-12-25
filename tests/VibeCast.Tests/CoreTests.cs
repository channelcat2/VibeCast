using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CoreTests
{
    private static readonly HttpClient Http = PlexAccount.CreateHttpClient();
    private static PlexServer Server(FakePlex f) => new(Http, "test", f.Url, "tok");

    [Fact]
    public async Task Sign_in_returns_the_token_once_the_code_is_claimed()
    {
        using var f = new FakePlex();
        var account = new PlexAccount(Http, "test", f.Url);
        var pin = await account.CreatePinAsync();
        Assert.Equal("AB12", pin.Code);
        Assert.Equal("account-token", await account.WaitForTokenAsync(pin, TimeSpan.FromMilliseconds(5)));
    }

    [Fact]
    public async Task Sign_in_gives_up_when_the_code_expires()
    {
        using var f = new FakePlex { PinPollsBeforeToken = int.MaxValue };
        var account = new PlexAccount(Http, "test", f.Url);
        Assert.Null(await account.WaitForTokenAsync(new PlexPin { Id = 42, ExpiresIn = 0 }, TimeSpan.FromMilliseconds(5)));
    }

    [Fact]
    public async Task Another_person_of_the_home_gets_a_sign_in_of_their_own()
    {
        using var f = new FakePlex();
        var account = new PlexAccount(Http, "test", f.Url);
        var people = await account.GetHomeUsersAsync("main");
        Assert.Equal(["Alex", "Sam", "Robin"], people.Select(p => p.Name));
        Assert.Equal("Alex", (await account.GetUserAsync("main")).Name);
        var sam = await account.SwitchUserAsync("main", people[1], null);
        Assert.Equal("Sam", (await account.GetUserAsync(sam!)).Name);
        Assert.True(people[2].Protected);
        Assert.Null(await account.SwitchUserAsync("main", people[2], "0000"));
        Assert.NotNull(await account.SwitchUserAsync("main", people[2], "1234"));
    }

    private static PlexConnection Conn(string uri, bool local = false, bool relay = false, string address = "", int port = 0) =>
        new() { Uri = uri, Local = local, Relay = relay, Address = address, Port = port };

    [Fact]
    public void Local_addresses_come_first_and_the_relay_last()
    {
        var r = new PlexResource
        {
            Connections =
            [
                Conn("https://relay", relay: true), Conn("https://remote"), Conn("http://remote-plain"),
                Conn("https://lan.plex.direct:32400", local: true, address: "10.0.0.2", port: 32400),
            ],
        };
        Assert.Equal(["https://lan.plex.direct:32400", "http://10.0.0.2:32400", "https://remote", "https://relay"], PlexAccount.RankConnections(r));
    }

    [Fact]
    public async Task Only_the_right_server_is_accepted()
    {
        using var wrong = new FakePlex { MachineId = "someone-else" };
        using var right = new FakePlex();
        var r = new PlexResource
        {
            ClientIdentifier = "machine-1",
            Connections = [Conn("http://127.0.0.1:1", true), Conn(wrong.Url, true), Conn(right.Url, true)],
        };
        Assert.Equal(right.Url, await new PlexAccount(Http, "test").FindConnectionAsync(r, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task No_working_address_gives_null()
    {
        var r = new PlexResource { ClientIdentifier = "x", Connections = [Conn("http://127.0.0.1:1", true)] };
        Assert.Null(await new PlexAccount(Http, "test").FindConnectionAsync(r, TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public async Task Browsing_shows_films_and_tv_only()
    {
        using var f = new FakePlex();
        var s = Server(f);
        var libraries = await s.GetLibrariesAsync();
        Assert.Equal(["Films", "TV Shows"], libraries.Select(l => l.Title));
        Assert.DoesNotContain(await s.GetHomeAsync(), h => h.Title == "Playlists");
        Assert.Equal(["Movies", "Shows"], (await s.SearchAsync("blade & runner?")).Select(h => h.Title));
        Assert.Contains(f.Requests, r => r.Contains("query=blade%20%26%20runner%3F"));
        Assert.Empty(await s.SearchAsync("nothing"));
        var (items, total) = await s.GetLibraryPageAsync(libraries[0], 2400, 120);
        Assert.Equal((100, 2500), (items.Count, total));
        Assert.Equal([1000, 1500], (await s.GetFirstCharactersAsync(libraries[0])).Select(l => l.Size));
        Assert.Equal(30, (await s.GetEpisodesAsync("5000")).Count);
    }

    [Fact]
    public async Task A_library_can_be_ordered_and_narrowed_down()
    {
        using var f = new FakePlex();
        var s = Server(f);
        var libraries = await s.GetLibrariesAsync();
        var (films, shows) = (libraries[0], libraries[1]);
        Assert.Equal(1250, (await s.GetLibraryPageAsync(films, 0, 10, new LibraryView(Unwatched: true))).Total);
        Assert.Contains(f.Requests, r => r.Contains("unwatched=1"));
        await s.GetLibraryPageAsync(shows, 0, 10, new LibraryView("addedAt:desc", true, "72"));
        var asked = f.Requests.Last(r => r.Contains("/library/sections/2/all"));
        Assert.Contains("unwatchedLeaves=1", asked); // A series counts by its episodes.
        Assert.Contains("genre=72", asked);
        Assert.Contains("addedAt", asked);
        Assert.Equal(["Adventure", "Drama", "Mystery"], (await s.GetGenresAsync(films)).Select(g => g.Title));
        Assert.All(LibraryView.Sorts, x => Assert.Equal(x.Name, new LibraryView(x.Key).SortName));
    }

    [Fact]
    public async Task A_title_has_its_lettering_chapters_people_and_trailers()
    {
        using var f = new FakePlex();
        var s = Server(f);
        var film = (await s.GetItemAsync("3"))!;
        Assert.Contains("clearLogo", film.Logo);
        Assert.Equal(["Low tide", "Chapter 2"], film.Chapter!.Take(2).Select(c => c.Name));
        Assert.Equal(["Trailer", "Behind the scenes"], film.Clips.Select(c => c.DisplaySubtitle));
        Assert.True(MediaChoice.Best(film)!.Part.HasPictures);
        Assert.Equal("/library/parts/2/indexes/sd/15000", PlexServer.PicturePath(MediaChoice.Best(film)!.Part, 15000));
        Assert.Equal("501", film.Role![0].Id);
        Assert.NotEmpty(await s.GetByPersonAsync("501", "actor"));
        Assert.Contains(f.Requests, r => r.Contains("actor=501"));
        Assert.Equal(5, (await s.GetOwnedAsync("movie", "somebody")).Count);
        Assert.Contains(f.Requests, r => r.Contains("/library/sections/1/all") && r.Contains("actor=501") && r.Contains("includeGuids=1"));
        Assert.Empty(await s.GetOwnedAsync("movie", "Somebody Else")); // Nearly the same name is another person.
        await s.ForgetProgressAsync(film);
        Assert.Contains(f.Requests, r => r.Contains("/actions/removeFromContinueWatching") && r.Contains("ratingKey=3"));
    }

    [Fact]
    public void Time_left_is_only_told_of_what_was_started()
    {
        Assert.Equal(0, new PlexItem { Duration = 5000 }.Remaining);
        Assert.Equal(3000, new PlexItem { Duration = 5000, ViewOffset = 2000 }.Remaining);
    }

    private static PlexItem Film(string key, double? rating, string genre, int views = 0) =>
        new() { RatingKey = key, Type = "movie", AudienceRating = rating, ViewCount = views, Genre = [new PlexTag { Tag = genre }] };

    [Fact]
    public void Recommendations_are_unseen_well_rated_and_to_taste()
    {
        var pool = new[] { Film("seen", 9.9, "Drama", 1), Film("poor", 2, "Drama"), Film("liked", 8, "Drama"), Film("other", 8, "Western"), Film("unrated", null, "Western") };
        var watched = new[] { Film("w1", 5, "Drama", 1), Film("w2", 5, "Drama", 2), Film("never", 5, "Western") };
        for (var day = 0; day < 50; day++)
        {
            var got = Recommender.Pick(pool, watched, 3, day).Select(i => i.RatingKey).ToList();
            Assert.Equal(["liked", "other", "unrated"], got);
        }
    }

    [Fact]
    public async Task Recommendations_come_with_a_description_and_change_daily()
    {
        using var f = new FakePlex();
        var first = await Server(f).GetRecommendedAsync(10, 1);
        Assert.Equal(10, first.Count);
        Assert.All(first, i => Assert.True(i.ViewCount == 0 && i.Summary!.Length > 0 && i.Ratings.Count > 0));
        Assert.Equal(first.Select(i => i.RatingKey), (await Server(f).GetRecommendedAsync(10, 1)).Select(i => i.RatingKey));
        Assert.NotEqual(first.Select(i => i.RatingKey), (await Server(f).GetRecommendedAsync(10, 2)).Select(i => i.RatingKey));
    }

    [Fact]
    public void Ratings_say_who_gave_them()
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(["Critics 93%", "Audience 88%"], new PlexItem
            {
                Rating = 9.3, RatingImage = "rottentomatoes://image.rating.ripe", AudienceRating = 8.8, AudienceRatingImage = "rottentomatoes://image.rating.upright",
            }.Ratings);
            Assert.Equal(["IMDb 7.9"], new PlexItem { AudienceRating = 7.9, AudienceRatingImage = "imdb://image.rating" }.Ratings);
            Assert.Equal(["6.0 / 10"], new PlexItem { Rating = 6 }.Ratings);
            Assert.False(RatingIcon.Knows(new PlexItem { Rating = 6 }.Scores.Single())); // It is written out, and not taken for one of IMDb.
            Assert.Equal(new Score("Rotten Tomatoes", "31%"), new PlexItem { Rating = 3.1, RatingImage = "rottentomatoes://image.rating.rotten" }.Scores.Single());
            Assert.Empty(new PlexItem { Rating = 0 }.Ratings);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public async Task The_best_version_is_chosen_and_described()
    {
        using var f = new FakePlex();
        var media = MediaChoice.Best((await Server(f).GetItemAsync("3"))!)!;
        Assert.Equal("2", media.Part.Id);
        Assert.Equal(HdrKind.DolbyVision, media.Hdr);
        Assert.Equal(["4K", "Dolby Vision", "Dolby Atmos"], media.Badges());
        Assert.Equal(2, media.Audio.Count);
        Assert.Single(media.EmbeddedSubtitles);
        Assert.Single(media.ExternalSubtitles);
    }

    [Fact]
    public async Task The_chosen_subtitle_file_comes_right_after_the_subtitles_in_the_film()
    {
        using var f = new FakePlex();
        var media = MediaChoice.Best((await Server(f).GetItemAsync("7"))!)!;
        Assert.Equal(["13", "23", "14", "20", "21", "22", "24", "25", "26"], media.SubtitlesInVlc().Select(s => s.Id));
        foreach (var s in media.Subtitles) s.Selected = false;
        Assert.Equal(media.Subtitles, media.SubtitlesInVlc());
    }

    [Theory]
    [InlineData(true, 5, null, HdrKind.DolbyVisionOnly)]
    [InlineData(true, 8, "smpte2084", HdrKind.DolbyVision)]
    [InlineData(false, null, "smpte2084", HdrKind.Hdr10)]
    [InlineData(false, null, "arib-std-b67", HdrKind.Hlg)]
    [InlineData(false, null, "bt709", HdrKind.Sdr)]
    public void Hdr_kind(bool dovi, int? profile, string? trc, HdrKind expected)
    {
        var part = new PlexPart { Key = "k", Stream = [new PlexStream { StreamType = 1, DoviPresent = dovi, DoviProfile = profile, ColorTrc = trc }] };
        Assert.Equal(expected, new MediaChoice { Media = new PlexMedia(), Part = part }.Hdr);
    }

    [Theory]
    [InlineData(23.976, 60, 120)]   // 24p judders at 60 Hz
    [InlineData(23.976, 119, null)] // 119.88 is exactly five refreshes a frame
    [InlineData(23.976, 120, null)] // A switch would only turn the screen black
    [InlineData(29.97, 120, null)]
    [InlineData(59.94, 120, null)]
    [InlineData(24, 119, null)]
    [InlineData(59.94, 60, 119)]    // Here it would drop a frame every 17 seconds
    [InlineData(25, 120, 100)]
    [InlineData(25, 60, 100)]
    [InlineData(59.94, 59, null)]
    [InlineData(0, 60, null)]
    public void Refresh_rate(double fps, int now, int? expected)
    {
        int[] rates = expected == 120 ? [23, 24, 50, 59, 60, 119, 120] : [50, 59, 60, 100, 119];
        Assert.Equal(expected == 120 ? 119 : expected, RefreshRate.Pick(fps, now, rates));
    }

    [Fact]
    public void Tokens_never_reach_the_artwork_cache_key() =>
        Assert.DoesNotContain("Token", PlexServer.ImagePath("/library/metadata/1/thumb/2", 100, 150));

    [Fact]
    public async Task Progress_is_reported()
    {
        using var f = new FakePlex();
        var s = Server(f);
        await s.ReportTimelineAsync(new PlexItem { RatingKey = "3", Key = "/library/metadata/3" }, "playing", 1234, 60000);
        Assert.Contains(f.Requests, r => r.Contains("/:/timeline?ratingKey=3") && r.Contains("state=playing&time=1234&duration=60000"));
    }

    [Fact]
    public async Task Details_carry_the_cast_and_the_intro()
    {
        using var f = new FakePlex();
        var film = await Server(f).GetItemAsync("3");
        Assert.Equal("Ines Moreau", film!.Director![0].Tag);
        Assert.Equal("Edith", film.Role![0].Role);
        var episode = await Server(f).GetItemAsync("6102");
        Assert.Equal(("intro", 4000L, 20000L), (episode!.Marker![0].Type, episode.Marker[0].StartTimeOffset, episode.Marker[0].EndTimeOffset));
    }

    [Fact]
    public async Task Related_titles_leave_out_the_title_itself()
    {
        using var f = new FakePlex();
        var items = await Server(f).GetRelatedAsync("17");
        Assert.Equal(18, items.Count);
        Assert.DoesNotContain(items, i => i.RatingKey == "17");
    }

    [Theory]
    [InlineData(1, "German (SRT)", "English (SRT)")]
    [InlineData(1, "English Forced (SRT)", "English (SRT)")]
    [InlineData(0, "English (SRT)", "English Commentary (SRT)")]
    [InlineData(0, "German (SRT)", "French Forced (SRT)")]
    public void Subtitles_turned_on_without_a_choice(int expected, params string[] labels) =>
        Assert.Equal(expected, MediaChoice.PreferredSubtitle(labels, "English"));

    [Fact]
    public void No_subtitles_to_turn_on() => Assert.Equal(-1, MediaChoice.PreferredSubtitle([], "English"));
}
