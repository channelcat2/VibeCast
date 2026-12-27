using Xunit;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Tests;

/// <summary>What the themes of the home page learn about the weather and the flights around. Nobody is asked here.</summary>
public class OutsideTests
{
    private static readonly RoughPlace London = RoughPlace.Of("London, United Kingdom", 51.50853, -0.12574);
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;
    private static WeatherNow Now(string values) => WeatherNow.Read(Json("{\"current\":{\"interval\":900," + values + "}}"));

    [Fact]
    public void Only_a_rough_place_leaves_the_pc()
    {
        Assert.Contains("latitude=51.5&longitude=-0.1&", OpenMeteo.WeatherAddress(London));
        Assert.EndsWith("/v2/point/51.5/-0.1/40", Flights.Address(London, 40));
        Assert.EndsWith("/v2/point/51.5/-0.1/40", Flights.Address(new("Exact", 51.50853, -0.12574), 40)); // Not even when somebody forgot to round.
    }

    [Fact]
    public void Weather_becomes_what_a_picture_needs()
    {
        var fine = Now("\"temperature_2m\":-0.3,\"weather_code\":0,\"cloud_cover\":5,\"visibility\":24000,\"wind_speed_10m\":6,\"wind_gusts_10m\":12");
        Assert.Equal(("Clear", "0°", "31°"), (fine.Words, fine.Degrees(true), fine.Degrees(false)));
        Assert.Equal((0.05, 0, 0, 0, 0), (fine.Clouds, fine.Rain, fine.Snow, fine.Fog, fine.Thunder));

        var wet = Now("\"weather_code\":63,\"cloud_cover\":60,\"rain\":1.1");
        Assert.True(wet is { Rain: > 0.6, Clouds: > 0.8, Snow: 0, Fog: 0 }); // Rain never falls out of a blue sky.
        var white = Now("\"weather_code\":75,\"cloud_cover\":100,\"snowfall\":0.7,\"snow_depth\":0.12");
        Assert.True(white is { Snow: > 0.9, Lying: 1, Rain: 0 });
        Assert.True(Now("\"weather_code\":45,\"cloud_cover\":100,\"visibility\":200").Fog > 0.7);
        Assert.True(Now("\"weather_code\":99,\"cloud_cover\":100") is { Thunder: 1, Rain: > 0.9 });
        Assert.True(Now("\"weather_code\":3,\"visibility\":null,\"cloud_cover\":null") is { Clouds: 0, Fog: 0 }); // What is not known does no harm.
    }

    [Fact]
    public void Clouds_below_a_plane_are_told_from_those_above_it()
    {
        var high = Now("\"weather_code\":3,\"cloud_cover\":100,\"cloud_cover_low\":0,\"cloud_cover_mid\":0,\"cloud_cover_high\":100");
        Assert.Equal((0, 1, 1), (high.Low, high.High, high.Clouds));
        Assert.True(Now("\"weather_code\":3,\"cloud_cover\":100,\"cloud_cover_low\":20,\"cloud_cover_mid\":100,\"cloud_cover_high\":0") is { Low: > 0.8, High: 0 });
        Assert.True(Now("\"weather_code\":63,\"cloud_cover\":60,\"cloud_cover_low\":10,\"cloud_cover_mid\":10,\"cloud_cover_high\":0").Low > 0.8); // Rain needs a cloud.
        Assert.Equal(0.6, Now("\"weather_code\":3,\"cloud_cover\":60").Low); // An answer without them.
    }

    [Fact]
    public void The_clocks_of_a_place_are_known()
    {
        Assert.Equal(TimeSpan.FromHours(-8), WeatherNow.Read(Json("""{"utc_offset_seconds":-28800,"current":{"weather_code":0}}""")).Clocks);
        Assert.Null(Now("\"weather_code\":0").Clocks);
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
    public void Wind_blows_across_the_picture_as_it_does_outside()
    {
        var west = WeatherNow.Friendly with { From = 270, Wind = 1 };
        Assert.Equal(-1, west.Across(false), 3); // Looking south, the west is at the right.
        Assert.Equal(1, west.Across(true), 3);
        Assert.Equal(0, (west with { From = 180 }).Across(false), 3);
    }

    [Fact]
    public void Places_are_told_apart()
    {
        var answer = Json("""
            {"results":[{"name":"Lisbon","latitude":38.72509,"longitude":-9.1498,"country":"Portugal","country_code":"PT","admin1":"Lisbon District"},
            {"name":"Lisbon","latitude":40.772,"longitude":-80.76813,"country":"United States","country_code":"US","admin1":"Ohio"}]}
            """);
        Assert.Equal([new("Lisbon, Lisbon District, Portugal", 38.7, -9.1), new("Lisbon, Ohio, United States", 40.8, -80.8)], OpenMeteo.Places(answer));
        Assert.Equal("Lisbon, Ohio, United States", Assert.Single(OpenMeteo.Places(answer, "ohio")).Name);
        Assert.Empty(OpenMeteo.Places(Json("""{"generationtime_ms":0.5}""")));
    }

    [Theory]
    [InlineData("vegas", "Las Vegas")]
    [InlineData("Vegas.", "Las Vegas")]
    [InlineData("L.A.", "Los Angeles")]
    [InlineData("Las Vegas", null)]
    [InlineData("Lisbon", null)]
    public void Short_names_mean_the_city_that_people_mean(string typed, string? city) => Assert.Equal(city, OpenMeteo.Meant(typed));

    [Fact]
    public void Planes_in_the_air_are_read_and_fly_on()
    {
        var all = Flights.Read(Json("""
            {"ac":[{"hex":"a","flight":"BAW117  ","t":"B77W","alt_baro":30000,"gs":480,"track":270,"baro_rate":600,"category":"A5","lat":51.5,"lon":-0.1,"seen_pos":0},
            {"hex":"b","alt_baro":"ground","gs":3,"lat":51.4,"lon":-0.4},{"hex":"c","alt_baro":100,"gs":10,"lat":51.4,"lon":-0.4,"category":"C2"},
            {"hex":"d","t":"EC35","alt_baro":900,"gs":90,"category":"A7","lat":51.5,"lon":0,"dbFlags":1},{"hex":"e","alt_baro":900,"gs":90}]}
            """));
        Assert.Equal(["a", "d"], all.Select(p => p.Hex));
        var p = all[0];
        Assert.Equal(("BAW117", "British Airways", "Boeing 777", PlaneKind.Large, false), (p.Callsign, p.Airline, p.TypeName, p.Kind, p.Military));
        Assert.Equal((PlaneKind.Helicopter, true, (string?)null), (all[1].Kind, all[1].Military, all[1].Airline));
        var (east, north) = p.From(London, 60);
        Assert.Equal(-14.8, east, 1); // Eight nautical miles in a minute.
        Assert.Equal(0, north, 1);
        Assert.Equal(30600, p.Height(60));
        Assert.Empty(Flights.Read(Json("{}")));
    }

    [Fact]
    public void Services_are_left_alone_when_they_are_down_or_nearly_used_up()
    {
        Assert.Equal([2, 4, 8, 16, 32, 60, 60], Enumerable.Range(1, 7).Select(n => OpenMeteo.Wait(n, 0.5).TotalMinutes));
        Assert.Equal(60, OpenMeteo.Wait(1000, 0.5).TotalMinutes);
        Assert.Equal([60, 60, 120, 300, 900], new int?[] { null, 499, 199, 79, 3 }.Select(n => Flights.Pause(n).TotalSeconds));
        // The 500 of a day last for more than ten hours of looking at it without a break.
        var (left, seconds) = (500, 0.0);
        while (left > 0) seconds += Flights.Pause(--left).TotalSeconds;
        Assert.InRange(seconds / 3600, 10, 24);
    }

    [Fact]
    public void A_route_is_only_shown_when_the_plane_can_be_on_it()
    {
        var route = Flights.ReadRoute(Json("""
            {"_airports":[{"name":"London Heathrow Airport","icao":"EGLL","iata":"LHR","location":"London","lat":51.47,"lon":-0.46},
            {"name":"John F Kennedy International Airport","icao":"KJFK","iata":"JFK","location":"New York","lat":40.64,"lon":-73.78}]}
            """))!;
        Assert.Equal(("LHR", "New York"), (route.From.Code, route.To.City));
        Plane At(double lat, double lon, double track) => new("a", "BAW117", null, PlaneKind.Large, lat, lon, 35000, 480, track, 0, 0, false);
        Assert.True(Flights.Fits(route, At(52.5, -10, 280)));
        Assert.True(Flights.Fits(route, At(51.5, -0.1, 90))); // It has only just taken off.
        Assert.False(Flights.Fits(route, At(52.5, -10, 100))); // The way back.
        Assert.False(Flights.Fits(route, At(41, 12, 280)));
        Assert.False(Flights.Fits(new(route.From, new("LTN", "London", 51.87, -0.37)), At(51.5, -0.1, 90)));
        Assert.Null(Flights.ReadRoute(Json("""{"_airports":[{},{},{}]}""")));
    }

    [Fact]
    public void PlanesOverTheDateLineAreNear()
    {
        var fiji = new RoughPlace("Suva", -18, 179.5);
        Plane At(double latitude, double longitude) => new("c80001", "FJI910", "A332", PlaneKind.Large, latitude, longitude, 35000, 0, 90, 0, 0, false);
        var (east, north) = At(-18, -179.5).From(fiji, 0);
        Assert.InRange(east, 100, 112);
        Assert.Equal(0, north, 6);
        Assert.True(At(-18, -179.5).Around(fiji, 80));
        Assert.False(At(-18, 160).Around(fiji, 80)); // Another part of the world.
        Assert.False(At(40, 179.5).Around(fiji, 80));
    }
}
