using Xunit;
using VibeCast.Core;

namespace VibeCast.Tests;

public class RestsTests
{
    [Fact]
    public void The_first_press_after_a_rest_is_measured_and_one_soon_after_it()
    {
        var rests = new Rests();
        Assert.Null(rests.Press(1000)); // Since the start.
        Assert.Null(rests.Press(1200));
        Assert.Equal(60_000, rests.Press(61_200));
        for (var t = 61_400; t < 61_200 + Rests.AgainMs; t += 200) Assert.Null(rests.Press(t)); // It still belongs to the first.
        Assert.Equal(300, rests.Press(63_900));
        Assert.Null(rests.Press(64_100));
        Assert.Null(rests.Press(64_100 + Rests.RestMs - 1));
    }

    [Fact]
    public void Another_rest_begins_anew()
    {
        var rests = new Rests();
        rests.Press(0);
        Assert.Equal(20_000, rests.Press(20_000));
        Assert.Equal(20_000, rests.Press(40_000)); // Nothing came in between to compare with.
        Assert.Equal(3000, rests.Press(43_000));
    }
}
