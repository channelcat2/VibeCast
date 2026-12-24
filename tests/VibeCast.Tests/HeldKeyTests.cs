using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class HeldKeyTests
{
    [Fact]
    public void A_button_let_go_in_between_counts_as_two_presses()
    {
        var k = new HeldKey();
        Assert.True(k.Press(0, 1000));
        k.Release(0);
        Assert.True(k.Press(0, 1100));
        Assert.False(k.IsHeld(1100));
    }

    [Fact]
    public void Repeats_of_one_button_are_a_hold_until_it_is_let_go()
    {
        var k = new HeldKey();
        Assert.True(k.Press(1, 1000));
        Assert.False(k.Repeats);
        Assert.False(k.Press(1, 1300));
        Assert.True(k.Repeats);
        Assert.False(k.IsHeld(1300));
        Assert.False(k.Press(1, 1600));
        Assert.True(k.IsHeld(1700));
        k.Release(1);
        Assert.False(k.IsHeld(1700));
    }

    [Fact]
    public void A_hold_ends_by_itself_when_the_TV_never_says_so()
    {
        var k = new HeldKey();
        foreach (var t in new[] { 1000, 1300, 1600 }) k.Press(1, t);
        Assert.False(k.IsHeld(2200));
        Assert.True(k.Press(1, 2200));
    }

    [Fact]
    public void Another_button_is_always_a_new_press()
    {
        var k = new HeldKey();
        foreach (var t in new[] { 1000, 1300, 1600 }) k.Press(1, t);
        Assert.True(k.Press(2, 1650));
        Assert.False(k.IsHeld(1650));
        k.Release(1);
        Assert.False(k.Press(2, 1700));
    }
}
