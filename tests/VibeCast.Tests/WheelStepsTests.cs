using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class WheelStepsTests
{
    private readonly WheelSteps _wheel = new();

    [Fact]
    public void A_notch_is_a_step_either_way()
    {
        Assert.Equal(1, _wheel.Turn(120, 1000));
        Assert.Equal(-1, _wheel.Turn(-120, 1010));
        Assert.Equal(-3, _wheel.Turn(-360, 1020));
    }

    [Fact]
    public void Small_parts_add_up()
    {
        Assert.Equal([0, 0, 1, 0, 0, 1], Enumerable.Range(0, 6).Select(i => _wheel.Turn(40, 1000 + i * 10)));
    }

    [Fact]
    public void A_part_is_forgotten_after_a_pause_and_when_it_turns_back()
    {
        Assert.Equal(0, _wheel.Turn(100, 1000));
        Assert.Equal(0, _wheel.Turn(100, 2000));
        Assert.Equal(0, _wheel.Turn(-100, 2010));
        Assert.Equal(-1, _wheel.Turn(-20, 2020));
    }
}
