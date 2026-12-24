using Xunit;

namespace VibeCast.Tests;

public class LeanTests
{
    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    [Fact]
    public void APcWithMoreMemoryKeepsMore()
    {
        var (small, middle, large) = (new Pc(8_000, 0.5), new Pc(16_300, 0.6), new Pc(97_000, 0.3));
        Assert.True(small.Tight && !middle.Tight && !middle.Roomy && large.Roomy);
        Assert.True(small.Pictures < middle.Pictures && middle.Pictures < large.Pictures);
        Assert.True(small.Worth < middle.Worth && middle.Worth < large.Worth);
        // However much it has: what counts then is that Windows runs out of it.
        Assert.True(new Pc(16_300, 0.87).Tight);
        Assert.True(new Pc(97_000, 0.87).Tight);
        Assert.False(new Pc(97_000, 0.7).Roomy);
    }

    [Fact]
    public void AppsLeftLongAgoAreClosedAndTheLastOnesStay()
    {
        (string, TimeSpan)[] open = [("netflix", M(50)), ("youtube", M(1)), ("twitch", M(10)), ("max", M(30))];
        Assert.Equal(["twitch", "max", "netflix"], new Pc(8_000, 0.5).Old(open));
        Assert.Equal(["max", "netflix"], new Pc(16_300, 0.6).Old(open));
        Assert.Empty(new Pc(97_000, 0.3).Old(open));
        // The last one also goes in the end.
        Assert.Equal(["youtube"], new Pc(8_000, 0.5).Old([("youtube", M(21))]));
        Assert.Empty(new Pc(8_000, 0.5).Old([("youtube", M(19))]));
        Assert.Empty(new Pc(8_000, 0.5).Old([]));
    }

    [Fact]
    public async Task PicturesThatNobodyAsksForAreFoldedAndStayTheSame()
    {
        var made = 0;
        byte[][] all = [new byte[200_000], [.. Enumerable.Range(0, 100_000).Select(i => (byte)(i / 500))], []];
        all[0][7] = 3;
        var folded = new Folded(() => { made++; return [.. all.Select(b => b.ToArray())]; }, 30);
        var first = folded.Value;
        Assert.Same(first, folded.Value);
        for (var i = 0; i < 1200 && folded.Bytes > 20_000; i++) await Task.Delay(50);
        Assert.InRange(folded.Bytes, 1, 20_000);
        Assert.Equal(all, folded.Value);
        Assert.Equal(1, made);
        // And once more, from what was folded before.
        for (var i = 0; i < 1200 && folded.Bytes > 20_000; i++) await Task.Delay(50);
        Assert.InRange(folded.Bytes, 1, 20_000);
        Assert.Equal(all, folded.Value);
    }
}
