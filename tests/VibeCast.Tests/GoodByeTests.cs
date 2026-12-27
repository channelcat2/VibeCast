using Xunit;

namespace VibeCast.Tests;

/// <summary>VibeCast is opened again while the one before is off the screen but still saves.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class GoodByeTests
{
    private const int Long = 60_000;

    [Fact]
    public void NobodyWaitsForOneThatStays()
    {
        var name = Guid.NewGuid().ToString("N");
        using var single = new Mutex(false, "VibeCast.Tests." + name);
        Assert.False(GoodBye.WaitFor(single, Long, name));
        Assert.False(GoodBye.IsAwaited(name));
    }

    [Fact]
    public void TheNextOneGetsItWhenTheLastIsGone()
    {
        var name = Guid.NewGuid().ToString("N");
        using var held = new ManualResetEventSlim();
        using var saved = new ManualResetEventSlim();
        var last = new Thread(() => // Ends without giving the mutex back, as VibeCast does.
        {
            var mine = new Mutex(true, "VibeCast.Tests." + name);
            GoodBye.Begin(Long, () => { }, name);
            held.Set();
            saved.Wait(Long);
            GC.KeepAlive(mine);
        });
        last.Start();
        Assert.True(held.Wait(Long));
        var got = false;
        var next = new Thread(() =>
        {
            using var single = new Mutex(false, "VibeCast.Tests." + name);
            got = GoodBye.WaitFor(single, Long, name);
        });
        next.Start();
        Assert.True(SpinWait.SpinUntil(() => GoodBye.IsAwaited(name), Long)); // So the last one leaves an update to it.
        using (var third = new Mutex(false, "VibeCast.Tests." + name)) Assert.False(GoodBye.WaitFor(third, Long, name)); // One is enough.
        Assert.False(got);
        saved.Set();
        Assert.True(next.Join(Long));
        Assert.True(got);
        Assert.False(GoodBye.IsAwaited(name));
    }

    [Fact]
    public void OneThatHangsIsEnded()
    {
        using var ended = new ManualResetEventSlim();
        GoodBye.Begin(10, ended.Set, Guid.NewGuid().ToString("N"));
        Assert.True(ended.Wait(Long));
    }
}
