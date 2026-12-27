using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What the page of a title says about the copies that are in Plex, and about better ones.</summary>
public class OwnCopiesTests
{
    private static PlexMedia Media(string lines, int channels = 2, string? trc = null, bool vision = false, bool atmos = false) => new()
    {
        VideoResolution = lines, Width = lines == "4k" ? 3840 : 1280, AudioChannels = channels,
        Part = [new() { Key = "/x.mkv", Stream = [new() { StreamType = 1, ColorTrc = trc, DoviPresent = vision, DoviProfile = vision ? 8 : null }, new() { StreamType = 2, Channels = channels, ExtendedDisplayTitle = atmos ? "English (EAC3 Atmos 5.1)" : "English" }] }],
    };
    private static PlexItem Film(params PlexMedia[] media) => new() { RatingKey = "1", Type = "movie", Media = [.. media] };
    private static PlexItem Episode(int season, int number, PlexMedia media) => new() { RatingKey = $"{season * 100 + number}", Type = "episode", ParentIndex = season, Index = number, Media = [media] };
    private static OwnCopies? Series(params PlexItem[] all) { var asked = OwnCopies.ToAsk(all); return OwnCopies.OfSeries(all, asked); }

    [Fact]
    public void AFilmSaysItsBestCopyAndTheOthers()
    {
        Assert.Equal(new("Your copy is in 1080p with 5.1 sound.", false), OwnCopies.OfFilm(Film(Media("1080", 6))));
        Assert.Equal(new("Your copy is in 4K with Dolby Vision and Dolby Atmos. There is also one in 1080p.", true), OwnCopies.OfFilm(Film(Media("1080"), Media("4k", 6, "smpte2084", true, true))));
        Assert.Equal(new("Your copy is in 4K with HDR10 and 7.1 sound.", true), OwnCopies.OfFilm(Film(Media("4k", 8, "smpte2084"))));
        Assert.Equal(new("Your copy is in 480p with stereo sound.", false), OwnCopies.OfFilm(Film(Media("sd"))));
        Assert.Null(OwnCopies.OfFilm(new() { Type = "movie" }));
    }

    [Fact]
    public void ASeriesWithSeasonsOfDifferentQualitySaysEach()
    {
        var own = Series([.. Enumerable.Range(1, 10).Select(e => Episode(1, e, Media("480"))), Episode(1, 11, Media("720")), Episode(0, 1, Media("480")),
            .. Enumerable.Range(1, 12).Select(e => Episode(2, e, Media("4k", 6, "smpte2084", true, true)))]);
        Assert.Equal(new("Season 1 is in 480p and 720p. Season 2 is in 4K with Dolby Vision and Dolby Atmos.", false), own);
    }

    [Fact]
    public void ASeasonHasItsQualityInAFewWords()
    {
        List<PlexItem> old = [.. Enumerable.Range(1, 3).Select(e => Episode(1, e, Media(e < 3 ? "480" : "720")))], fine = [.. Enumerable.Range(1, 3).Select(e => Episode(2, e, Media("4k", 6, "smpte2084", true, true)))];
        var asked = OwnCopies.ToAsk([.. old, .. fine]);
        Assert.Equal(["480p and 720p"], OwnCopies.OfSeason(old, asked));
        Assert.Equal(["4K", "Dolby Vision", "Dolby Atmos"], OwnCopies.OfSeason(fine, asked));
        Assert.Equal(["4K"], OwnCopies.OfSeason(fine, [])); // As long as the server was not asked about it.
        Assert.Empty(OwnCopies.OfSeason([new() { Type = "episode" }], []));
    }

    [Fact]
    public void TheButtonSaysWhatThereIsToGet()
    {
        Assert.Equal("Downloads and quality", OwnCopies.Button(null, null));
        Assert.Equal("Downloads and quality", OwnCopies.Button([new("upgrade", "Upgrade to 1080p")], null));
        Assert.Equal("Upgrade to 4K", OwnCopies.Button([new("tv-4k", "Upgrade to 4K"), new("upgrade", "Upgrade to 1080p")], null));
        Assert.Equal("Looking for a copy", OwnCopies.Button([new("tv-4k", "Upgrade to 4K")], new() { Stage = "searching" }));
        Assert.Equal("Downloading", OwnCopies.Button([], new() { Stage = "downloading", Percent = 0.4 }));
    }

    [Fact]
    public void WithoutA4KCopyTheNextBestIsOffered()
    {
        DownloadOption lesser = new("instead", "Upgrade to 1080p instead"), keep = new("keep", "No, keep looking");
        DownloadProgress stalled = new() { Stage = "stalled" };
        Assert.Equal("Upgrade to 1080p instead", OwnCopies.Button([lesser, keep], stalled));
        Assert.Contains("No 4K copy was found", OwnCopies.Hint(new("", false), [lesser], stalled, "Reelhound"));
        Assert.Contains("No 4K Remux copy", OwnCopies.Hint(null, [new("instead", "Upgrade to 4K instead")], stalled, "Reelhound"));
        Assert.True(OwnCopies.Asks([lesser, keep]));
        Assert.False(OwnCopies.Asks([lesser])); // Answered already.
        Assert.False(OwnCopies.Asks([new("movie-4k", "Upgrade to 4K")]));
        Assert.False(OwnCopies.Asks(null));
    }

    [Fact]
    public void SeasonsOfTheSameQualityAreSaidOnce()
    {
        Assert.Equal(new("Your copies are in 4K with stereo sound.", true), Series([.. Enumerable.Range(1, 5).Select(s => Episode(s, 1, Media("4k")))]));
        Assert.Equal(new("Seasons 1 to 3 are in 1080p with stereo sound. Season 4 is in 720p.", false), Series([.. Enumerable.Range(1, 4).Select(s => Episode(s, 1, Media(s < 4 ? "1080" : "720")))]));
        Assert.Equal(new("Your copies: 3 in 1080p and 4 in 720p.", false), Series([.. Enumerable.Range(1, 7).Select(s => Episode(s, 1, Media(s % 2 == 0 ? "1080" : "720")))]));
        Assert.Null(Series(new PlexItem { ParentIndex = 1, Type = "episode" }));
    }

    [Fact]
    public void ThePageAlwaysSaysWhereItStandsWith4K()
    {
        OwnCopies hd = new("", false), best = new("", true);
        string Hint(OwnCopies? own, string? stage, params string[] labels) => OwnCopies.Hint(own, [.. labels.Select(l => new DownloadOption(l, l))], stage is null ? null : new() { Stage = stage }, "Reelhound");
        Assert.Contains("replaces the current one", Hint(hd, null, "Upgrade to 4K", "Upgrade to 1080p"));
        Assert.Equal("Reelhound doesn't offer this in 4K.", Hint(hd, null));
        Assert.Equal("Reelhound doesn't offer this in 4K.", Hint(hd, null, "Upgrade to 1080p"));
        Assert.Contains("Already in 4K", Hint(best, null));
        Assert.Contains("keeps looking", Hint(hd, "stalled"));
        Assert.Equal("", Hint(hd, "downloading"));
        Assert.Contains("No better version", Hint(null, null));
    }
}
