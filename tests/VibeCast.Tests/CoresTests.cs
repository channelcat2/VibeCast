using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class CoresTests
{
    [Theory]
    [InlineData(8, 8, 0, 7)]
    [InlineData(8, 8, 0.13, 6)]  // One of eight is in use.
    [InlineData(8, 8, 0.5, 3)]
    [InlineData(8, 8, 1, 2)]
    [InlineData(16, 32, 0, 8)]
    [InlineData(16, 32, 0.8, 8)]
    [InlineData(4, 8, 0, 4)]
    [InlineData(4, 8, 0.5, 4)]
    [InlineData(1, 1, 0, 1)]
    public void WhatIsInUseIsLeftOut(int cores, int places, double busy, int threads) => Assert.Equal(threads, Cores.Share(cores, places, busy, 8));

    [Fact]
    public void ItKnowsThisPc()
    {
        Assert.InRange(Cores.Count, 1, Environment.ProcessorCount);
        var c = new Cores();
        Assert.InRange(c.Free(8), 1, 8);
        c.Look();
        Thread.Sleep(60);
        Assert.InRange(c.Free(8), 1, 8);
    }
}
