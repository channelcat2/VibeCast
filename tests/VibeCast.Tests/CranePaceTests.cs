using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CranePaceTests
{
    private const double Beat = 1 / 120.0;

    /// <summary>A card that saves power: it speeds up when it has much to do, and slows down when it has little. Gives how many pictures were late in the last quarter.</summary>
    /// <param name="full">What the finest picture takes at full speed, as a share of the time there is.</param>
    private static double Run(CranePace pace, double full, double seconds, double slowest = 0.38, bool calm = true, bool saves = true)
    {
        var (clock, now, late, all) = (saves ? slowest : 1.0, 0.0, 0, 0);
        while (now < seconds)
        {
            var cost = pace.Size * pace.Size * (0.5 + pace.Layers / 28.0);
            var took = full * cost / clock;
            var beats = Math.Max(1, (int)Math.Ceiling(took));
            if (saves) clock = Math.Clamp(clock + (took / beats > 0.75 || beats > 1 ? 1.5 : took < 0.5 ? -0.5 : 0) * beats * Beat, slowest, 1);
            pace.Shown(beats * Beat, beats > 1, took, calm);
            now += beats * Beat;
            if (now > seconds * 0.75) { all++; if (beats > 1) late++; }
        }
        return (double)late / all;
    }

    [Fact]
    public void A_card_that_saves_power_still_draws_everything()
    {
        var pace = new CranePace();
        var late = Run(pace, 0.7, 60);
        Assert.Equal(0, pace.Level);
        Assert.True(late < 0.02, $"{late:P1} late");
    }

    [Fact]
    public void It_comes_back_up_from_the_smallest_size()
    {
        var pace = new CranePace(CranePace.Levels.Length - 1);
        Run(pace, 0.7, 60);
        Assert.Equal(0, pace.Level);
    }

    [Theory]
    [InlineData(1.3), InlineData(2.5), InlineData(6)]
    public void A_weak_card_gets_what_it_can_draw_in_time(double full)
    {
        var pace = new CranePace();
        var late = Run(pace, full, 200, saves: false);
        Assert.True(pace.Level > 0);
        Assert.True(late < 0.03, $"{late:P1} late at {pace.Level}");
    }

    [Fact]
    public void It_does_not_draw_less_when_something_else_makes_it_late()
    {
        var pace = new CranePace();
        for (var i = 0; i < 3000; i++) Assert.False(pace.Shown(Beat * 2, true, 0.3, true));
    }

    [Fact]
    public void Nothing_more_is_tried_while_somebody_steers()
    {
        var pace = new CranePace(3);
        Run(pace, 0.3, 30, calm: false);
        Assert.Equal(3, pace.Level);
    }
}
