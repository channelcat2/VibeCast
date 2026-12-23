using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class VolumeTests
{
    private static List<double> Follow(Spring s, int hz, double seconds, Action<int>? each = null)
    {
        var all = new List<double>();
        for (var i = 0; i < hz * seconds; i++) { each?.Invoke(i); s.Step(1.0 / hz); all.Add(s.Value); }
        return all;
    }

    [Fact]
    public void ItArrivesWithoutSwingingOverAndThenRests()
    {
        var s = new Spring(26) { Goal = 1 };
        var way = Follow(s, 120, 0.6);
        Assert.True(s.Resting);
        Assert.Equal(1, s.Value);
        Assert.All(way.Zip(way.Skip(1)), p => Assert.True(p.Second >= p.First && p.Second <= 1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.42)]
    public void ItMovesTheSameAtAnyRateOfPictures(double damping)
    {
        var (slow, fast) = (new Spring(26, damping) { Goal = 1 }, new Spring(26, damping) { Goal = 1 });
        slow.Push(3); fast.Push(3);
        for (var i = 0; i < 6; i++) { slow.Step(1 / 30.0); for (var n = 0; n < 4; n++) fast.Step(1 / 120.0); Assert.Equal(slow.Value, fast.Value, 9); }
    }

    [Fact]
    public void QuickPressesMakeOneEvenMovement()
    {
        // A held button: one step each 90 ms. Once under way it never stands still between two presses.
        var s = new Spring(26);
        var way = Follow(s, 120, 1.5, i => { if (i % 11 == 0) s.Goal += 0.02; });
        var steps = way.Zip(way.Skip(1), (a, b) => b - a).Skip(40).ToList();
        Assert.True(steps.Min() > steps.Average() * 0.5, $"{steps.Min()} of {steps.Average()}");
        Assert.True(steps.Max() < steps.Average() * 1.6, $"{steps.Max()} of {steps.Average()}");
    }

    [Fact]
    public void APushAtTheEndComesBackToRest()
    {
        var s = new Spring(30, 0.42, 0.02);
        s.Push(260);
        Assert.InRange(Follow(s, 120, 0.8).Max(), 3, 8);
        Assert.True(s.Resting);
        Assert.Equal(0, s.Value);
    }
}
