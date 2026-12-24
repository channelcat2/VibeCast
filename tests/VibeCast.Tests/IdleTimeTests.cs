using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class IdleTimeTests
{
    private const long Half = 30 * 60_000;

    [Fact]
    public void It_is_due_after_the_time_without_a_press()
    {
        var t = new IdleTime(1000);
        Assert.False(t.Look(1000 + Half - 1, 0, false, Half));
        Assert.True(t.Look(1000 + Half, 0, false, Half));
    }

    [Fact]
    public void A_press_begins_it_anew()
    {
        var t = new IdleTime(0);
        Assert.False(t.Look(Half, 5000, false, Half));
        Assert.True(t.Look(Half + 5000, 5000, false, Half));
    }

    [Fact]
    public void A_film_counts_from_when_it_was_paused()
    {
        var t = new IdleTime(0);
        Assert.False(t.Look(3 * Half, 0, true, Half));
        Assert.False(t.Look(4 * Half - 1, 0, false, Half));
        Assert.True(t.Look(4 * Half, 0, false, Half));
    }

    [Fact]
    public void Sleep_of_the_PC_does_not_count()
    {
        var t = new IdleTime(0);
        t.Restart(20 * Half);
        Assert.False(t.Look(20 * Half + 1000, 0, false, Half));
    }

    [Fact]
    public void Off_is_never() => Assert.False(new IdleTime(0).Look(100 * Half, 0, false, 0));
}
