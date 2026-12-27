using System.Globalization;
using System.Net;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>The weather at a place, in what a picture of it needs. All strengths go from 0 to 1.</summary>
/// <param name="Celsius">The temperature.</param>
/// <param name="Code">What it is in one word, as weather services number it (WMO 4677).</param>
/// <param name="From">Where the wind comes from, in degrees. North is 0 and east is 90.</param>
/// <param name="Lying">Snow on the ground.</param>
public sealed record WeatherNow(double Celsius, int Code, double Clouds, double Rain, double Snow, double Fog, double Thunder, double Wind, double From, double Lying)
{
    /// <summary>For whoever has not chosen a place: a friendly day.</summary>
    public static readonly WeatherNow Friendly = new(18, 2, 0.4, 0, 0, 0, 0, 0.25, 260, 0);

    /// <summary>The clouds that planes fly over, and those of ice above them. Where only all of them together are known, they are taken to be low.</summary>
    public double Low { get => _low ?? Clouds; init => _low = value; }
    public double High { get; init; } = 0.3;
    private readonly double? _low;
    /// <summary>How far the clocks there are ahead of universal time, when that is known.</summary>
    public TimeSpan? Clocks { get; init; }

    public string Words => Code switch
    {
        0 => "Clear", 1 => "Mostly clear", 2 => "Partly cloudy", 3 => "Cloudy", 45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle", 56 or 57 => "Freezing drizzle", 61 => "Light rain", 63 => "Rain", 65 => "Heavy rain", 66 or 67 => "Freezing rain",
        71 => "Light snow", 73 => "Snow", 75 => "Heavy snow", 77 => "Snow grains", 80 or 81 => "Showers", 82 => "Heavy showers", 85 or 86 => "Snow showers",
        95 => "Thunderstorm", 96 or 99 => "Thunderstorm with hail", _ => "",
    };

    public string Degrees(bool metric) => $"{Math.Round(metric ? Celsius : Celsius * 9 / 5 + 32) + 0.0:0}°"; // Adding zero takes the sign off -0.

    /// <summary>How the wind blows across a picture that looks to the south, or to the north where the sun stands there: from -1, to the left, to 1.</summary>
    public double Across(bool south)
    {
        var to = (From + 180 - (south ? 90 : 270)) * Math.PI / 180;
        return Wind * Math.Cos(to);
    }

    /// <summary>Out of an answer of Open-Meteo.</summary>
    public static WeatherNow Read(JsonElement answer)
    {
        var now = answer.GetProperty("current");
        double Of(string name) => now.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
        static double Part(double v) => Math.Clamp(v, 0, 1);
        var code = (int)Of("weather_code");
        // The amounts are those of the last interval, mostly a quarter of an hour.
        var hours = Of("interval") is > 0 and var s ? s / 3600 : 0.25;
        var rain = Math.Max(code switch { 51 or 56 => 0.15, 53 => 0.25, 55 or 57 => 0.35, 61 or 66 or 80 => 0.4, 63 or 81 => 0.65, 95 => 0.6, 65 or 67 or 82 or 96 or 99 => 0.95, _ => 0 },
            Part(Math.Sqrt((Of("rain") + Of("showers")) / hours / 10)));
        var snow = Math.Max(code switch { 71 or 77 => 0.35, 73 => 0.6, 75 => 0.95, 85 => 0.5, 86 => 0.85, _ => 0 }, Part(Math.Sqrt(Of("snowfall") / hours / 3)));
        var seen = now.TryGetProperty("visibility", out var far) && far.ValueKind == JsonValueKind.Number ? far.GetDouble() : 20000;
        var fog = code switch { 45 => 0.75, 48 => 0.85, _ => rain + snow > 0 ? 0 : Part((4000 - seen) / 4000) * 0.6 };
        var clouds = Part(Of("cloud_cover") / 100);
        if (rain + snow > 0) clouds = Math.Max(clouds, 0.82);
        double? low = now.TryGetProperty("cloud_cover_low", out var under) && under.ValueKind == JsonValueKind.Number ? 1 - (1 - Part(under.GetDouble() / 100)) * (1 - 0.8 * Part(Of("cloud_cover_mid") / 100)) : null;
        if (rain + snow > 0 && low < 0.82) low = 0.82;
        return new(Of("temperature_2m"), code, clouds, rain, snow, fog, code switch { 95 => 0.6, 96 => 0.8, 99 => 1, _ => 0 },
            Part((Of("wind_speed_10m") * 0.7 + Of("wind_gusts_10m") * 0.3) / 60), Of("wind_direction_10m"), Math.Max(Part(Of("snow_depth") / 0.06), snow > 0 ? 0.3 : 0))
        {
            Low = low ?? clouds, High = low is null ? 0.3 : Part(Of("cloud_cover_high") / 100),
            Clocks = answer.TryGetProperty("utc_offset_seconds", out var ahead) && ahead.ValueKind == JsonValueKind.Number ? TimeSpan.FromSeconds(ahead.GetDouble()) : null,
        };
    }
}

/// <summary>
/// Asks open-meteo.com, which is free for programs like this one and wants no account. It is told a place to a tenth of a degree, about ten kilometres,
/// and the words somebody looks for a city with. Nothing else.
/// </summary>
public static class OpenMeteo
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(8), UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(15), DefaultRequestHeaders = { { "User-Agent", "VibeCast/1.0" } },
    };
    /// <summary>How long to wait after so many failures in a row: two minutes at first, and in the end an hour. Not everybody comes back in the same moment.</summary>
    public static TimeSpan Wait(int failures, double chance) => TimeSpan.FromMinutes(Math.Min(60, 2 * Math.Pow(2, Math.Clamp(failures, 1, 10) - 1)) * (0.8 + 0.4 * chance));

    private static string Number(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    public static string WeatherAddress(RoughPlace at) => $"https://api.open-meteo.com/v1/forecast?latitude={Number(at.Latitude)}&longitude={Number(at.Longitude)}" +
        "&current=temperature_2m,rain,showers,snowfall,snow_depth,weather_code,cloud_cover,cloud_cover_low,cloud_cover_mid,cloud_cover_high,visibility,wind_speed_10m,wind_direction_10m,wind_gusts_10m&timezone=auto";

    public static async Task<WeatherNow> Weather(RoughPlace at, CancellationToken ct = default)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(WeatherAddress(at), ct).ConfigureAwait(false));
        return WeatherNow.Read(doc.RootElement);
    }

    /// <summary>Places of that name, the likeliest first.</summary>
    public static async Task<List<RoughPlace>> Find(string words, CancellationToken ct = default)
    {
        // "Portland, Oregon" is looked for as Portland, and Oregon chooses among them.
        var parts = words.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts[0].Length < 2) return [];
        async Task<List<RoughPlace>> Ask(string name)
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count={(parts.Length > 1 ? 50 : 6)}&language=en", ct).ConfigureAwait(false));
            return Places(doc.RootElement, parts.Length > 1 ? parts[1] : null);
        }
        var meant = Meant(parts[0]);
        // "Vegas, Cuba" is a place too, so what is typed counts first when a country or state is with it.
        if (parts.Length > 1 && await Ask(parts[0]).ConfigureAwait(false) is var all && (all.Count > 0 || meant is null)) return all;
        return await Ask(meant ?? parts[0]).ConfigureAwait(false);
    }

    /// <summary>The city that people call by a shorter name. The search only knows whole names, and "Vegas" would find villages in Peru and Cuba.</summary>
    public static string? Meant(string name) => name.Trim().TrimEnd('.').Replace(".", "").ToLowerInvariant() switch
    {
        "vegas" => "Las Vegas", "la" => "Los Angeles", "nyc" or "ny" => "New York", "sf" or "san fran" or "frisco" => "San Francisco", "philly" => "Philadelphia",
        "nola" => "New Orleans", "slc" => "Salt Lake City", "vancity" => "Vancouver", "rio" => "Rio de Janeiro", _ => null,
    };

    /// <summary>The city that a time zone is named after. There are many of the same name, so it is the one with that very zone.</summary>
    public static async Task<RoughPlace?> CityOf(string name, string zone, CancellationToken ct = default)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count=20&language=en", ct).ConfigureAwait(false));
        return Within(doc.RootElement, zone);
    }

    public static RoughPlace? Within(JsonElement answer, string zone)
    {
        if (!answer.TryGetProperty("results", out var all)) return null;
        foreach (var r in all.EnumerateArray())
            if (r.TryGetProperty("timezone", out var z) && z.GetString() == zone) return RoughPlace.Of(r.GetProperty("name").GetString()!, r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
        return null;
    }

    public static List<RoughPlace> Places(JsonElement answer, string? within = null)
    {
        if (!answer.TryGetProperty("results", out var all)) return [];
        var found = new List<RoughPlace>();
        foreach (var r in all.EnumerateArray())
        {
            string? Of(string name) => r.TryGetProperty(name, out var v) ? v.GetString() : null;
            if (Of("name") is not { } name) continue;
            string?[] around = [Of("admin1"), Of("country")];
            if (within is not null && !around.Append(Of("country_code")).Any(a => a?.StartsWith(within, StringComparison.OrdinalIgnoreCase) == true)) continue;
            var place = RoughPlace.Of(string.Join(", ", around.Where(a => a is not null && a != name).Prepend(name)), r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
            if (!found.Any(f => f.Name == place.Name)) found.Add(place);
        }
        return found[..Math.Min(found.Count, 6)];
    }
}
