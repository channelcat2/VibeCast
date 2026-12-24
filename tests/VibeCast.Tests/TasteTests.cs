using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What Discover suggests because of what was watched.</summary>
public class TasteTests
{
    /// <summary>A home video called like a film must not count as that film.</summary>
    [Theory, InlineData("local://123", true), InlineData("com.plexapp.agents.none://abc?lang=xn", true), InlineData("tv.plex.agents.none://abc", true)]
    [InlineData("plex://movie/5d776cac594b2b001e6fa3c8", false), InlineData("com.plexapp.agents.imdb://tt0133093?lang=en", false), InlineData(null, false)]
    public void HomeVideosAreKnownByTheirId(string? guid, bool home) => Assert.Equal(home, new PlexItem { GuidUri = guid }.IsUnidentified);

    private static readonly Atlas Map = Atlas.Shipped;
    private static int Of(string name, int year, bool series = false) => Map.OfName(name, year, series);

    [Fact]
    public void Suggests_what_is_like_it_and_not_what_was_watched()
    {
        var taste = new Taste(Map);
        var (spirited, totoro) = (Of("Spirited Away", 2001), Of("My Neighbor Totoro", 1988));
        taste.Take([spirited, totoro, spirited, -1]);
        Assert.Equal([spirited, totoro], taste.Watched);
        var best = taste.Best(10);
        Assert.Equal(10, best.Count);
        Assert.DoesNotContain(spirited, best);
        Assert.DoesNotContain(totoro, best);
        Assert.Contains(best, i => Map.Common(Map.Titles[i], Map.Titles[spirited]) == "Also by Hayao Miyazaki");
        Assert.True(taste.Likely(best[0]) > taste.Likely(Of("Heat", 1995)));
        Assert.Contains(taste.Because(best[0]), new[] { spirited, totoro });
    }

    [Fact]
    public void Nothing_watched_suggests_nothing()
    {
        var taste = new Taste(Map);
        taste.Take([-1]);
        Assert.False(taste.Any);
        Assert.Empty(taste.Best(10));
        Assert.Equal(-1, taste.Because(0));
    }

    [Fact]
    public void Another_history_replaces_the_one_before()
    {
        var taste = new Taste(Map);
        taste.Take([Of("Spirited Away", 2001)]);
        taste.Take([Of("Heat", 1995)]);
        Assert.False(taste.Knows(Of("Spirited Away", 2001)));
        Assert.Contains(taste.Best(20), i => Map.Common(Map.Titles[i], Map.Titles[Of("Heat", 1995)]) == "Also by Michael Mann");
    }
}
