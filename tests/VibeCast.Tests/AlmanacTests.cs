using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class AlmanacTests
{
    private static readonly RoughPlace Greenwich = RoughPlace.Of("Greenwich", 51.5, 0), Tromso = RoughPlace.Of("Tromsø", 69.6, 18.9);
    private static double Height(DateTimeOffset at, RoughPlace p) => Almanac.Sun(at, p.Latitude, p.Longitude).Height;

    [Fact]
    public void ThePlaceIsOnlyRough() => Assert.Equal(new RoughPlace("Greenwich", 51.5, -0.1), RoughPlace.Of("Greenwich", 51.4778, -0.1234));

    /// <summary>Known to be so: the moon was before the sun, and across from it.</summary>
    [Fact]
    public void TheMoonStandsWhereItShould()
    {
        var eclipse = DateTimeOffset.Parse("2026-08-12T17:46Z");
        var (sun, moon) = (Almanac.Sun(eclipse, 65.2, -25.2), Almanac.Moon(eclipse, 65.2, -25.2));
        Assert.Equal(sun.Height, moon.Height, 2.0);
        Assert.Equal(sun.Direction, moon.Direction, 3.0);
        var dark = DateTimeOffset.Parse("2026-03-03T11:34Z"); // The moon in the shadow of the earth, seen from Hawaii.
        (sun, moon) = (Almanac.Sun(dark, 20.8, -156.3), Almanac.Moon(dark, 20.8, -156.3));
        Assert.Equal(-sun.Height, moon.Height, 2.5);
    }

    [Theory]
    [InlineData("2026-06-21T12:02Z", 61.9)] // Noon on the longest day: 90 - 51.5 + 23.4.
    [InlineData("2026-12-21T11:58Z", 15.1)]
    [InlineData("2026-03-20T12:07Z", 38.5)]
    public void TheSunStandsAsHighAsItShould(string when, double height) =>
        Assert.Equal(height, Height(DateTimeOffset.Parse(when), Greenwich), 0.5);

    [Fact]
    public void TheSunIsDownAtNightAndNeverSetsUpNorthInSummer()
    {
        Assert.True(Height(DateTimeOffset.Parse("2026-06-21T00:00Z"), Greenwich) < -10);
        for (var h = 0; h < 24; h++) Assert.True(Height(new(2026, 6, 21, h, 0, 0, TimeSpan.Zero), Tromso) > 0);
        for (var h = 0; h < 24; h++) Assert.True(Height(new(2026, 12, 21, h, 0, 0, TimeSpan.Zero), Tromso) < 0);
    }

    [Theory]
    [InlineData("2026-01-03T10:03Z", 0.5)] // Full.
    [InlineData("2026-08-12T17:37Z", 0)] // New, with the eclipse.
    [InlineData("2026-12-24T01:28Z", 0.5)]
    public void TheMoonIsAsFullAsItWas(string when, double phase)
    {
        var off = Math.Abs(Almanac.MoonPhase(DateTimeOffset.Parse(when)) - phase);
        Assert.True(Math.Min(off, 1 - off) < 0.03, $"{off}");
    }

    [Theory]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2030, 4, 21)]
    public void EasterIsFound(int y, int m, int d) => Assert.Equal(new DateTime(y, m, d), Almanac.Easter(y));

    [Theory]
    [InlineData(2026, 2, 17)]
    [InlineData(2027, 2, 6)]
    [InlineData(2030, 2, 3)]
    public void LunarNewYearIsFound(int y, int m, int d) => Assert.Equal(new DateTime(y, m, d), Almanac.LunarNewYear(y));

    [Theory]
    [InlineData("2026-12-25", true, Holiday.Christmas)]
    [InlineData("2026-12-31", true, Holiday.NewYear)]
    [InlineData("2027-01-01", false, Holiday.NewYear)]
    [InlineData("2026-10-31", true, Holiday.Halloween)]
    [InlineData("2026-11-26", true, Holiday.Thanksgiving)]
    [InlineData("2026-11-26", false, Holiday.None)]
    [InlineData("2026-07-04", true, Holiday.Independence)]
    [InlineData("2026-07-04", false, Holiday.None)]
    [InlineData("2026-02-14", true, Holiday.Valentines)]
    [InlineData("2026-03-17", true, Holiday.StPatricks)]
    [InlineData("2026-04-05", false, Holiday.Easter)]
    [InlineData("2026-08-20", true, Holiday.None)]
    public void HolidaysComeOnTheirDays(string day, bool us, Holiday holiday) => Assert.Equal(holiday, Almanac.Celebrated(DateTime.Parse(day), us));

    [Fact]
    public void SeasonsAreTheOtherWayRoundInTheSouth()
    {
        var july = new DateTime(2026, 7, 15);
        Assert.InRange(Almanac.Season(july, false), 1, 2);
        Assert.InRange(Almanac.Season(july, true), 3, 4);
    }
}
