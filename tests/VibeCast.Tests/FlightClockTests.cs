using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class FlightClockTests
{
    private static readonly DateTime Noon = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private const double Each = 1 / 60.0;

    [Theory, InlineData(2), InlineData(20), InlineData(170)]
    public void Everything_goes_on_from_where_it_was_after_a_menu(double held)
    {
        var (clock, now) = (new FlightClock(), Noon);
        Assert.False(clock.Go(Each, now)); // The first one is no leap.
        for (var i = 0; i < 60; i++) { now = now.AddSeconds(Each); clock.Go(Each, now); }
        var was = clock.At(now);
        now = now.AddSeconds(held);
        Assert.Equal(was, clock.At(now)); // An answer that comes meanwhile moves nothing either.
        // Never faster than an aircraft may be flown, and in the end it is there.
        for (var t = 0.0; t < 3000; t += Each)
        {
            now = now.AddSeconds(Each);
            Assert.False(clock.Go(Each, now));
            var at = clock.At(now);
            Assert.InRange((at - was).TotalSeconds / Each, 0.99, 1.101);
            was = at;
        }
        Assert.InRange((now - was).TotalSeconds, -0.1, 0.1);
    }

    [Fact]
    public void After_a_long_time_it_is_simply_now()
    {
        var clock = new FlightClock();
        clock.Go(Each, Noon);
        var later = Noon.AddHours(1);
        Assert.Equal(later, clock.At(later));
        Assert.True(clock.Go(Each, later));
        Assert.Equal(later, clock.At(later));
        Assert.False(clock.Go(Each, later.AddSeconds(Each)));
    }
}
