using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using VibeCast.Core;
using Windows.Devices.Geolocation;
using Windows.Security.Authorization.AppCapabilityAccess;

namespace VibeCast;

/// <summary>
/// Finds out by itself roughly where this PC is, for the themes that show what is outside. Windows is asked when it lets VibeCast know, and otherwise it
/// is the city of the time zone. What it finds is rounded to some ten kilometres at once, and is kept nowhere: not in the settings, in no log, and no
/// party hears of it.
/// </summary>
internal static class Whereabouts
{
    private static readonly TimeSpan Lasts = TimeSpan.FromHours(2);
    private static bool _asking;
    private static DateTime _next;
    private static int _failed;

    public static RoughPlace? Place { get; private set; }
    /// <summary>It comes from Windows, and not only from the time zone.</summary>
    public static bool Exact { get; private set; }
    /// <summary>There was an answer, even if it was none.</summary>
    public static bool Tried { get; private set; }

    /// <summary>What Windows calls this place is not asked, so it has no name of a city.</summary>
    internal const string Here = "Your location";

    /// <summary>Looks when it is time to, on the thread of the window.</summary>
    /// <param name="ask">Somebody has just chosen this, so Windows may show its question about it. It never does so by itself.</param>
    public static async Task Look(bool ask = false)
    {
        if (_asking || !ask && DateTime.UtcNow < _next) return;
        _asking = true;
        try
        {
            var found = await FromWindows(ask);
            var exact = found is not null;
            found ??= await FromZone();
            // An answer of Windows stays when there is only the time zone the next time.
            if (found is not null && (exact || !Exact))
            {
                // Somebody at the edge of a rounded place does not jump to and fro.
                if (Place is null || exact != Exact || Math.Abs(found.Latitude - Place.Latitude) + Math.Abs(found.Longitude - Place.Longitude) > 0.21) Place = found;
                Exact = exact;
            }
            _next = DateTime.UtcNow + (Place is null ? OpenMeteo.Wait(++_failed, Random.Shared.NextDouble()) : Lasts);
            if (Place is not null) _failed = 0;
        }
        finally { (_asking, Tried) = (false, true); }
    }

    private static async Task<RoughPlace?> FromWindows(bool ask)
    {
#if DEBUG
        // Checks say where they are, as "51.5,-0.1", or are nowhere that Windows knows.
        if (Pretended is { Length: > 0 } said) return said.Split(',') is [var a, var b] ? RoughPlace.Of(Here, double.Parse(a, CultureInfo.InvariantCulture), double.Parse(b, CultureInfo.InvariantCulture)) : null;
#endif
        try
        {
            var may = AppCapability.Create("location").CheckAccess();
            if (may != AppCapabilityAccessStatus.Allowed && !(ask && may == AppCapabilityAccessStatus.UserPromptRequired)) return null;
            if (await Geolocator.RequestAccessAsync() != GeolocationAccessStatus.Allowed) return null;
            var at = await new Geolocator { DesiredAccuracyInMeters = 5000 }.GetGeopositionAsync(TimeSpan.FromHours(6), TimeSpan.FromSeconds(12));
            var p = at.Coordinate.Point.Position;
            // One that is off by more than this is no better than the time zone.
            return at.Coordinate.Accuracy > 100_000 ? null : RoughPlace.Of(Here, p.Latitude, p.Longitude);
        }
        catch (Exception) { return null; } // Its service may be off or missing, and says so in many ways.
    }

    private static async Task<RoughPlace?> FromZone()
    {
        if (HomeZone.City(TimeZoneInfo.Local, RegionInfo.CurrentRegion.TwoLetterISORegionName) is not var (city, zone)) return null;
        try { return await OpenMeteo.CityOf(city, zone); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException) { return null; }
    }

#if DEBUG
    internal static string? Pretended = Environment.GetEnvironmentVariable("VIBECAST_WHERE") ?? (Environment.GetEnvironmentVariable("VIBECAST_OUTSIDE") is { Length: > 0 } ? "none" : null);
#endif
}
