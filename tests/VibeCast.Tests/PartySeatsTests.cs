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
}
