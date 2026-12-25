using System.Diagnostics;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class AsideTests
{
    [Fact]
    public async Task What_blocks_does_not_hold_up_its_caller_and_is_given_up()
    {
        using var open = new ManualResetEventSlim();
        var clock = Stopwatch.StartNew();
        var task = Aside.Run(() => { open.Wait(TimeSpan.FromSeconds(20)); return Task.FromResult(1); }, TimeSpan.FromMilliseconds(200));
        Assert.True(clock.ElapsedMilliseconds < 5000);
        await Assert.ThrowsAsync<TimeoutException>(() => task);
        Assert.True(clock.ElapsedMilliseconds < 10000);
        open.Set();
    }

    [Fact]
    public async Task The_answer_and_what_goes_wrong_come_through()
    {
        Assert.Equal(7, await Aside.Run(() => Task.FromResult(7), TimeSpan.FromSeconds(20)));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => Aside.Run<int>(() => throw new ObjectDisposedException("x"), TimeSpan.FromSeconds(20)));
    }
}
