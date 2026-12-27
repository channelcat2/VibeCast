exec(open('artifacts/w1.py',encoding='utf-8').read().split("C='src")[0])
sub('tests/VibeCast.Tests/PlaneTests.cs',[('Assert.Equal(12, made.Count);','Assert.Equal(21, made.Count);')])
p='tests/VibeCast.Tests/OutsideTests.cs'
sub(p,[('''    [Fact]
    public void Wind_blows_across''','''    [Fact]
    public void Clouds_below_a_plane_are_told_from_those_above_it()
    {
        var high = Now("\\"weather_code\\":3,\\"cloud_cover\\":100,\\"cloud_cover_low\\":0,\\"cloud_cover_mid\\":0,\\"cloud_cover_high\\":100");
        Assert.Equal((0, 1, 1), (high.Low, high.High, high.Clouds));
        Assert.True(Now("\\"weather_code\\":3,\\"cloud_cover\\":100,\\"cloud_cover_low\\":20,\\"cloud_cover_mid\\":100,\\"cloud_cover_high\\":0") is { Low: > 0.8, High: 0 });
        Assert.True(Now("\\"weather_code\\":63,\\"cloud_cover\\":60,\\"cloud_cover_low\\":10,\\"cloud_cover_mid\\":10,\\"cloud_cover_high\\":0").Low > 0.8); // Rain needs a cloud.
        Assert.Equal(0.6, Now("\\"weather_code\\":3,\\"cloud_cover\\":60").Low); // An answer without them.
    }

    [Fact]
    public void The_clocks_of_a_place_are_known()
    {
        Assert.Equal(TimeSpan.FromHours(-8), WeatherNow.Read(Json("""{"utc_offset_seconds":-28800,"current":{"weather_code":0}}""")).Clocks);
        Assert.Null(Now("\\"weather_code\\":0").Clocks);
    }

    [Theory]
    [InlineData("Pacific Standard Time", "US", "Los Angeles", "America/Los_Angeles")]
    [InlineData("W. Europe Standard Time", "DE", "Berlin", "Europe/Berlin")]
    [InlineData("W. Europe Standard Time", "NL", "Amsterdam", "Europe/Amsterdam")]
    public void A_time_zone_tells_a_city(string zone, string country, string city, string name) =>
        Assert.Equal((city, name), HomeZone.City(TimeZoneInfo.FindSystemTimeZoneById(zone), country));

    [Fact]
    public void A_time_zone_without_a_city_tells_none() => Assert.Null(HomeZone.City(TimeZoneInfo.Utc, "US"));

    [Fact]
    public void The_city_of_a_time_zone_is_the_one_in_it()
    {
        var answer = Json("""
            {"results":[{"name":"Berlin","latitude":44.46,"longitude":-71.18,"timezone":"America/New_York"},{"name":"Berlin","latitude":52.52437,"longitude":13.41053,"timezone":"Europe/Berlin"}]}
            """);
        Assert.Equal(new("Berlin", 52.5, 13.4), OpenMeteo.Within(answer, "Europe/Berlin"));
        Assert.Null(OpenMeteo.Within(answer, "Asia/Tokyo"));
    }

    [Fact]
    public void Wind_blows_across''')])
sub('tests/VibeCast.Tests/AlmanacTests.cs',[('''    [Theory]
    [InlineData("2026-06-21T12:02Z", 61.9)]''','''    /// <summary>Known to be so: the moon was before the sun, and across from it.</summary>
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
    [InlineData("2026-06-21T12:02Z", 61.9)]''')])
