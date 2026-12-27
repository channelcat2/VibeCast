using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PressLogTests
{
    [Fact]
    public void Presses_that_waited_and_came_all_at_once_are_told_once()
    {
        var log = new PressLog();
        log.Connected(0);
        log.Came("the helper", 1000);
        Assert.Null(log.Came("the helper", 1150)); // A quick thumb.
        Assert.Null(log.Came("the helper", 1300));
        Assert.Null(log.Came("the helper", 13300));
        Assert.Null(log.Came("the helper", 13310));
        Assert.Equal("3 or more presses came at once, by way of the helper, after 12.0 s without", log.Came("the helper", 13320));
        Assert.Null(log.Came("the helper", 13330));
    }

    [Fact]
    public void A_remote_is_in_use_for_a_while_after_a_press_and_not_when_it_goes_to_sleep()
    {
        var log = new PressLog();
        log.Connected(0);
        Assert.False(log.InUse(1000));
        log.Came("the helper", 5000);
        Assert.True(log.InUse(13000)); // As on 2026-12-26: broken 8 s after a press.
        log.Connected(14000);
        Assert.True(log.InUse(15000)); // Broken again before the next press.
        Assert.False(log.InUse(5000 + 1800000)); // Asleep.
    }

    [Fact]
    public void Only_first_presses_and_those_after_a_rest_are_told()
    {
        var log = new PressLog();
        Assert.False(log.Any);
        Assert.Equal("the first press by way of the helper", log.Came("the helper", 500));
        log.Connected(1000);
        Assert.False(log.Any);
        Assert.Equal("the first press by way of the helper, 3.2 s after the connection", log.Came("the helper", 4200));
        Assert.True(log.Any);
        Assert.Null(log.Came("the helper", 5000));
        Assert.Equal("the first press by way of Windows, 5.0 s after the connection", log.Came("Windows", 6000));
        Assert.Null(log.Came("the helper", 124000));
        Assert.Equal("a press by way of the helper, after 120 s without", log.Came("the helper", 244000));
    }
}
