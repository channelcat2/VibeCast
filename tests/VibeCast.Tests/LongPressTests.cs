using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class LongPressTests
{
    private int _short;
    private readonly LongPress _press = new();
    private void Down(Func<bool>? isDown = null) => _press.Down(1000, 550, () => _short++, isDown);
    /// <summary>Looks every 15 ms, and says when it became a long press.</summary>
    private long? LongAt(long until)
    {
        for (var t = 1000L; t <= until; t += 15) if (_press.Look(t) is not null) return t - 1000;
        return null;
    }

    [Fact]
    public void A_short_press_counts_as_it_is_let_go()
    {
        Down();
        Assert.Null(LongAt(1300));
        Assert.Equal(0, _short);
        _press.Up();
        Assert.Equal(1, _short);
        Assert.False(_press.Waits);
        Assert.Null(LongAt(3000));
    }

    [Fact]
    public void A_long_press_counts_once_and_is_no_short_one_too()
    {
        Down();
        Assert.InRange(LongAt(3000) ?? 0, 550, 570);
        Assert.Null(LongAt(5000));
        _press.Up();
        Assert.Equal(0, _short);
    }

    [Fact]
    public void A_button_that_is_asked_for_is_short_once_it_is_up()
    {
        var down = true;
        Down(() => down);
        Assert.Null(LongAt(1200));
        down = false;
        Assert.Null(_press.Look(1215));
        Assert.Equal(1, _short);
    }

    [Fact]
    public void A_busy_moment_makes_no_long_press()
    {
        Down();
        Assert.Null(_press.Look(3000)); // The word that it was let go is still on its way.
        _press.Up();
        Assert.Equal(1, _short);
    }
}
