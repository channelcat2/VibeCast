using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class MotionTests
{
    [Fact]
    public void Only_what_comes_while_something_moves_counts()
    {
        var m = new Motion();
        foreach (var (at, moving) in new[] { (5.0, true), (15, true), (25, false), (41, false), (57, true), (67, true), (107, false), (123, false) }) m.Add(at, moving);
        Assert.Equal("in 70 ms of movement 4 pictures, 57 a second, longest pause 40 ms after 67 ms", m.ToString());
    }

    [Fact]
    public void A_page_that_stands_still_says_so()
    {
        var m = new Motion();
        for (var at = 0; at < 2000; at += 16) m.Add(at, false);
        Assert.Equal("nothing moved", m.ToString());
    }
}
