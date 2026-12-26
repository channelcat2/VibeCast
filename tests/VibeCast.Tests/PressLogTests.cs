using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PressLogTests
{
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
