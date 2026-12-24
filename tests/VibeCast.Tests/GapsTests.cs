using Xunit;

namespace VibeCast.Tests;

public class GapsTests
{
    [Fact]
    public void The_longest_pause_and_when_it_was()
    {
        var gaps = new Gaps();
        foreach (var at in new[] { 8.0, 16, 24, 140, 148 }) gaps.Add(at);
        Assert.Equal("5 pictures, longest pause 116 ms after 24 ms", gaps.ToString());
    }

    [Fact]
    public void A_late_beginning_counts_too()
    {
        var gaps = new Gaps();
        gaps.Add(300);
        gaps.Add(308);
        Assert.Equal("2 pictures, longest pause 300 ms after 0 ms", gaps.ToString());
    }

    [Fact]
    public void A_page_that_is_still_waiting_at_the_end_counts_too()
    {
        var gaps = new Gaps();
        gaps.Add(10);
        gaps.Until(2010);
        Assert.Equal("1 pictures, longest pause 2000 ms after 10 ms", gaps.ToString());
    }
}
