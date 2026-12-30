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
    [InlineData(null, true, FilmLight.UsualNits)]
    [InlineData(null, false, FilmLight.Windows)] // Turned the old switch off, and keeps what that did.
    [InlineData(100, true, 100)]
    [InlineData(200, false, 200)] // Chose since, so the old switch no longer counts.
    [InlineData(280, true, 280)]
    [InlineData(0, true, FilmLight.Windows)]
    [InlineData(-5, true, FilmLight.UsualNits)]
    [InlineData(7, false, FilmLight.UsualNits)]
    public void How_bright_white_is(int? chosen, bool original, int nits) => Assert.Equal(nits, FilmLight.White(chosen, original));

    [Theory]
    [InlineData("bt709", 10, true)]
    [InlineData("bt709", null, true)]
    [InlineData(null, 8, true)]
    [InlineData(null, 10, false)] // May be HDR.
    [InlineData("unknown", 10, false)]
    [InlineData(null, null, false)]
    public void Only_what_is_surely_without_hdr_gets_brighter(string? curve, int? bits, bool sure) => Assert.Equal(sure, FilmLight.Sure(curve, bits));

    [Fact]
    public void The_usual_white_can_be_chosen() => Assert.Contains(FilmLight.UsualNits, FilmLight.Whites);

    [Theory]
    [InlineData(null, true)]
    [InlineData("bt709", true)]
    [InlineData("smpte170m", true)]
    [InlineData("bt470bg", false)]
    [InlineData("smpte240m", false)]
    [InlineData("smpte2084", false)]
    public void Only_curves_that_VLC_can_turn_into_hdr(string? curve, bool knows) => Assert.Equal(knows, FilmLight.Knows(curve));
}
