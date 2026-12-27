using Xunit;
using VibeCast.Core;

namespace VibeCast.Tests;

public class FilmLightTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.5081, 100)] // The studio's white of a film without HDR.
    [InlineData(0.5807, 203)]
    [InlineData(1, 10000)]
    public void Pq_to_nits(double pq, double nits) => Assert.Equal(nits, FilmLight.Nits(pq), nits * 0.005 + 1e-6);

    [Fact]
    public void Greys_come_back_as_they_were()
    {
        Assert.Equal(0, FilmLight.Plain(0));
        Assert.Equal(255, FilmLight.Plain(520)); // 100 nits.
        Assert.Equal(255, FilmLight.Plain(1023));
        for (var i = 1; i < 1024; i++) Assert.True(FilmLight.Plain(i) >= FilmLight.Plain(i - 1));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("bt709", true)]
    [InlineData("smpte170m", true)]
    [InlineData("bt470bg", false)]
    [InlineData("smpte240m", false)]
    [InlineData("smpte2084", false)]
    public void Only_curves_that_VLC_can_turn_into_hdr(string? curve, bool knows) => Assert.Equal(knows, FilmLight.Knows(curve));
}
