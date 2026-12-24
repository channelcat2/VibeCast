using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class NoteStayTests
{
    [Fact]
    public void A_pointer_that_lies_there_does_not_hold_it()
    {
        var stay = new NoteStay();
        stay.Begin((2881, 171));
        Assert.False(stay.More(true, (2881, 171)));
    }

    [Fact]
    public void A_mouse_that_moves_over_it_gets_more_time_until_it_rests()
    {
        var stay = new NoteStay();
        stay.Begin((10, 10));
        Assert.True(stay.More(true, (2881, 171)));
        Assert.False(stay.More(true, (2881, 171)));
    }

    [Fact]
    public void A_mouse_elsewhere_or_hidden_does_not_hold_it()
    {
        var stay = new NoteStay();
        stay.Begin((10, 10));
        Assert.False(stay.More(false, (20, 20)));
    }

    [Fact]
    public void It_goes_in_the_end_also_when_the_mouse_never_rests()
    {
        var stay = new NoteStay();
        stay.Begin((0, 0));
        var times = 0;
        while (stay.More(true, (++times, 0))) Assert.True(times < 100);
        Assert.Equal(NoteStay.Most + 1, times);
        stay.Begin((0, 0)); // The next one has all of its time again.
        Assert.True(stay.More(true, (1, 0)));
    }
}
