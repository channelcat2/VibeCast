using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class KeyPlacesTests
{
    private static readonly double[] Letters = [.. Enumerable.Repeat(86.0, 10)], Last = [130, 112, 198, 148, 264];

    [Theory]
    [InlineData(0, 0)] // q over Shift
    [InlineData(1, 0)]
    [InlineData(3, 2)] // r over Space
    [InlineData(6, 3)] // u over Delete
    [InlineData(9, 4)] // p over Next
    public void Down_leads_to_the_key_that_lies_below(int from, int to) => Assert.Equal(to, KeyPlaces.At(Last, KeyPlaces.Middle(Letters, from)));

    [Fact]
    public void Up_again_leads_back_to_the_same_key() => Assert.All(Enumerable.Range(0, 10), i => Assert.Equal(i, KeyPlaces.At(Letters, KeyPlaces.Middle(Letters, i))));

    [Fact]
    public void A_row_that_ends_before_gives_its_last_key() => Assert.Equal(1, KeyPlaces.At([100, 100], 700));
}
