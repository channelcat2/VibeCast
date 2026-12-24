using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PartySeatsTests
{
    [Theory]
    [InlineData(1000, 1000, true, true, false)] // The click that opened it.
    [InlineData(1200, 1000, false, true, false)] // The mouse goes on moving while the app opens. No buttons come up.
    [InlineData(1200, 1000, true, true, true)] // In a film they do.
    [InlineData(1000, 1000, false, false, false)] // OK on a remote opened it.
    [InlineData(1200, 1000, false, false, true)] // Then somebody looks around in the app with it.
    public void OnlyWhatComesAfterAnAppOpenedCoversTheCharacters(long input, long since, bool film, bool mouse, bool covered)
    {
        Assert.Equal(covered, PartySeats.Covered(1300, input, since, film, mouse));
        Assert.False(PartySeats.Covered(input + 4000, input, since, film, mouse)); // The buttons have gone again.
    }

    [Fact]
    public void ButtonsOfAPageAreFoundOnThePageOfTheCharacters()
    {
        // A window of 3840 by 1080, where that page is the middle half.
        var one = Assert.Single(PartySeats.Read([0.25, 0.9, 0.025, 0.05, 0.025], 3840, 1080, 960, 1));
        Assert.Equal((0, 972, 96, 54, 27), (one.X, one.Y, one.Wide, one.High, one.Round));
        // The same at half the size.
        one = Assert.Single(PartySeats.Read([0.25, 0.9, 0.025, 0.05, 0.025], 1920, 540, 480, 0.5));
        Assert.Equal((0, 972, 96, 54, 27), (one.X, one.Y, one.Wide, one.High, one.Round));
    }

    [Fact]
    public void ALongNameTakesTheRoomOfShortOnesBesideIt()
    {
        Assert.Equal([60, 30], PartySeats.Names([60, 30], 82, 64)); // All as they are.
        Assert.Equal([30, 120, 30], PartySeats.Names([30, 120, 30], 82, 64));
        Assert.Equal([124, 26], PartySeats.Names([300, 26], 82, 64).Select(w => Math.Round(w))); // Never over the edge of the screen.
        Assert.Equal([79, 79, 79], PartySeats.Names([200, 200, 200], 82, 80)); // Nobody leaves any.
        Assert.Empty(PartySeats.Names([], 82, 64));
        var random = new Random(3);
        for (var n = 0; n < 500; n++)
        {
            var wants = Enumerable.Range(0, 8).Select(_ => 26 + random.NextDouble() * 200).ToArray();
            var all = PartySeats.Names(wants, 82, 64);
            for (var i = 0; i < 8; i++) Assert.InRange(all[i], Math.Min(wants[i], 79) - 0.01, wants[i] + 0.01);
            for (var i = 1; i < 8; i++) Assert.True((all[i - 1] + all[i]) / 2 <= 82 - 2.99);
        }
    }

    [Fact]
    public void WhatMakesNoSenseIsLeftOut()
    {
        Assert.Empty(PartySeats.Read([double.NaN, 0, 1, 1, 0, 0, 0, -1, 1, 0, 0, 0, 1, double.PositiveInfinity, 0, 0, 0], 1920, 1080, 0, 1));
        Assert.Equal(PartySeats.Most, PartySeats.Read([.. Enumerable.Repeat(0.5, 5 * 500)], 1920, 1080, 0, 1).Count);
    }
}
