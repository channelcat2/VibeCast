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
    public void WhatMakesNoSenseIsLeftOut()
    {
        Assert.Empty(PartySeats.Read([double.NaN, 0, 1, 1, 0, 0, 0, -1, 1, 0, 0, 0, 1, double.PositiveInfinity, 0, 0, 0], 1920, 1080, 0, 1));
        Assert.Equal(PartySeats.Most, PartySeats.Read([.. Enumerable.Repeat(0.5, 5 * 500)], 1920, 1080, 0, 1).Count);
    }
}
