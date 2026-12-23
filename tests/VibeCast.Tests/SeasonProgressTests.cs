using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SeasonProgressTests
{
    /// <summary>Of a season such as "xx5..": x is watched, a digit is so many minutes into it, X is watched and started again, and a dot is not started.</summary>
    private static SeasonProgress Of(string season, int first = 1) => SeasonProgress.Of(season.Select((c, i) => new PlexItem
    {
        Type = "episode", Index = first + i, Duration = 3_600_000, ViewCount = c is 'x' or 'X' ? 1 : 0, ViewOffset = c == 'X' ? 60_000 : char.IsDigit(c) ? (c - '0') * 60_000 : 0,
    }).ToList());

    [Theory]
    [InlineData("xxxx5.......", "Episode 5 of 12", "7 left after this")]
    [InlineData("xxxx........", "Episode 5 of 12", "7 left after this")]
    [InlineData("..........", "10 episodes", "Not started")]
    [InlineData("3.........", "Episode 1 of 10", "9 left after this")]
    [InlineData("xxxxx", "5 episodes", "All watched")]
    [InlineData("xXxxx", "Episode 2 of 5", "All watched")]
    [InlineData("xxxx.", "Episode 5 of 5", "Last one to watch")]
    [InlineData("xx.x4..", "Episode 5 of 7", "3 left after this")] // The one that was skipped is still to be watched.
    [InlineData("x", "1 episode", "All watched")]
    public void It_says_where_one_is_and_what_is_left(string season, string head, string rest)
    {
        var p = Of(season);
        Assert.Equal((head, rest), (p.Head, p.Rest));
    }

    [Fact]
    public void Numbers_that_go_on_from_the_season_before_do_not_exceed_the_total() => Assert.Equal("Episode 15  ·  3 of 12", Of("xx..........", 13).Head);

    [Fact]
    public void Of_several_started_episodes_it_is_the_last_one_watched()
    {
        var all = Enumerable.Range(1, 4).Select(i => new PlexItem { Index = i, Duration = 100, ViewOffset = i is 2 or 3 ? 50 : 0, LastViewedAt = i }).ToList();
        Assert.Equal(2, SeasonProgress.Of(all).Current);
    }
}
