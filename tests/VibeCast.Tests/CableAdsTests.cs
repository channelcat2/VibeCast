using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CableAdsTests
{
    private static readonly CableAdWish Nick = new("Nickelodeon", 1990, 1999, CableCrowd.Kids, false), Nbc = new("NBC", 1990, 1999, CableCrowd.Everybody, false), Films = new("HBO", 1990, 1999, CableCrowd.Late, true);

    [Theory]
    [InlineData("Nickelodeon Commercial Breaks (September 28, 1995)", true)]
    [InlineData("6/25/1995 Nick Commercials", true)]
    [InlineData("RAD 90s Toy Commercials!! (Vol. 1)", true)]
    [InlineData("90's Kids Commercials", true)]
    [InlineData("Nickelodeon Commercials from 2007", false)]        // Another time.
    [InlineData("Nickelodeon commercials", false)]                  // Nobody knows from when.
    [InlineData("1995 late night commercials", false)]              // For others.
    [InlineData("90s beer commercials for kids at heart", false)]
    [InlineData("Reacting to 90s Nickelodeon commercials", false)]
    [InlineData("Rugrats full episode 1995", false)]
    public void Kids_of_the_90s_get_theirs(string title, bool good) => Assert.Equal(good, CableAds.Fits(Nick, title, 1200));

    [Theory]
    [InlineData("April 2, 1992 - NBC KRON4 - Primetime Commercials", true)]
    [InlineData("80s & 90s Commercials Compilation", true)]
    [InlineData("1980s TV Commercials Compilation", false)]
    [InlineData("100 McDonald's Commercials Compilation (1980-1999)", false)]
    public void Everybody_else_too(string title, bool good) => Assert.Equal(good, CableAds.Fits(Nbc, title, 1200));

    [Fact]
    public void Film_channels_show_trailers()
    {
        Assert.True(CableAds.Fits(Films, "90s Action Movie Trailers Part 1", 1200));
        Assert.False(CableAds.Fits(Films, "90s commercials", 1200));
        Assert.All(CableAds.Words(Films, 5), w => Assert.Contains("trailers", w));
    }

    [Fact]
    public void A_wish_goes_by_the_channel_or_by_the_programme()
    {
        var now = new DateTime(2026, 12, 26);
        var channel = new CableChannel("films/all", 101, "Movies", CableGroup.Films, []);
        Assert.Equal((1980, 1989), (CableAds.WishOf(channel, new() { Year = 1984 }, now).From, CableAds.WishOf(channel, new() { Year = 1984 }, now).To));
        Assert.Equal((2020, 2026), (CableAds.WishOf(channel, null, now).From, CableAds.WishOf(channel, null, now).To));
        Assert.Equal(1990, CableAds.WishOf(channel with { Era = (1990, 1999) }, new() { Year = 1951 }, now).From);
        for (var turn = 0; turn < 30; turn++) Assert.Matches("^Nickelodeon commercials 199[0-9]$", CableAds.Words(Nick, turn)[0]);
    }

    [Fact]
    public async Task Each_break_gets_a_piece_that_is_long_enough()
    {
        var asked = new List<string>();
        var ads = new CableAds(w =>
        {
            asked.Add(w.Words);
            return Task.FromResult<List<WebPlace>>([.. Enumerable.Range(0, 7).Select(i => new WebPlace("youtube", $"video{i}-----"[..11], $"Nickelodeon commercials 199{i}", "", "", 0, 160 + i * 300, 0))]);
        });
        var t = new DateTime(2026, 12, 26, 20, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 40; i++)
        {
            var spot = (await ads.Pick(Nick, t, t.AddSeconds(170)))!;
            Assert.InRange(spot.From, 0, 160 + 6 * 300 - 170);
            Assert.NotEqual("video0-----", spot.Video);
            Assert.Equal(170_000, spot.End - spot.Start);
            Assert.Equal(spot, CableSpot.Parse(spot.ToString()));
        }
        Assert.Single(asked);
        for (var i = 1; i < 7; i++) { ads.Bad($"video{i}-----"[..11]); ads.Good(); }
        Assert.Null(await ads.Pick(Nick, t, t.AddSeconds(170)));
        Assert.Null(await new CableAds(_ => throw new HttpRequestException()).Pick(Nick, t, t.AddSeconds(60)));
    }

    [Fact]
    public async Task YouTube_is_hardly_asked_and_left_alone_after_a_refusal()
    {
        var file = Path.Combine(Path.GetTempPath(), $"cable-ads-{Guid.NewGuid():N}.json");
        var now = new DateTime(2026, 12, 26, 20, 0, 0, DateTimeKind.Utc);
        var (asked, refuse) = (0, false);
        CableAds Fresh() => new(w =>
        {
            asked++;
            if (refuse) throw new HttpRequestException("", null, System.Net.HttpStatusCode.TooManyRequests);
            return Task.FromResult<List<WebPlace>>([.. Enumerable.Range(0, 7).Select(i => new WebPlace("youtube", $"video{i}{asked:00000}", $"{w.Words} 1995", "", "", 0, 900, 0))]);
        }, file, () => now);
        Task<CableSpot?> Pick(CableAds ads, string says) => ads.Pick(Nick with { Says = says }, now, now.AddSeconds(100));
        try
        {
            Assert.NotNull(await Pick(Fresh(), "Nickelodeon"));
            now = now.AddDays(30);
            Assert.NotNull(await Pick(Fresh(), "Nickelodeon")); // Also after a restart.
            Assert.Equal(1, asked);
            // Whoever flips through the channels asks once, not for each.
            var ads = Fresh();
            for (var i = 0; i < 20; i++) await Pick(ads, $"Channel{i}");
            Assert.Equal(2, asked);
            for (var i = 0; i < 40; i++) { now = now.AddMinutes(5); await Pick(ads, $"Other{i}"); }
            Assert.Equal(1 + CableAds.MostInADay, asked);
            now = now.AddDays(2);
            (refuse, asked) = (true, 0);
            await Pick(ads, "One");
            for (var i = 0; i < 20; i++) { now = now.AddHours(1); Assert.Null(await Pick(i % 2 == 0 ? ads : Fresh(), "Two")); }
            Assert.Equal(1, asked);
            // Three that do not play say the same.
            (now, refuse) = (now.AddDays(1), false);
            ads = Fresh();
            Assert.NotNull(await Pick(ads, "Nickelodeon"));
            for (var i = 0; i < 3; i++) ads.Bad($"none{i}------"[..11]);
            Assert.Null(await Pick(ads, "Nickelodeon"));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void A_party_only_passes_on_what_is_a_break()
    {
        var good = "WBul25B4yF4@120@1798315200000@1798315370000";
        Assert.Equal(good, new Browsing("cable") { Break = good }.Clean("a", 1)!.Break);
        foreach (var bad in new[] { "", "x", "https://example.com", "WBul25B4yF4@120@1798315370000@1798315200000", "WBul25B4yF4@120@1798315200000@1898315370000", good + "@1", good + "\n" })
            Assert.Null(new Browsing("cable") { Break = bad }.Clean("a", 1)!.Break);
    }
}
