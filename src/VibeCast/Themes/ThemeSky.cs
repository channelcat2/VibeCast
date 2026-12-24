using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Turns the time of the day into where sun and moon stand in the picture of a theme.</summary>
internal static class ThemeSky
{
    /// <summary>
    /// The sun as it stands now at this place. Without a place it is one in the middle of the time zone, at the latitude of New York or of Melbourne:
    /// nobody has to say where they live to have a sunset at about the right time.
    /// </summary>
    public static ThemeMoment At(DateTimeOffset now, RoughPlace? place, bool south)
    {
        var zone = TimeZoneInfo.Local.GetUtcOffset(now) - (TimeZoneInfo.Local.IsDaylightSavingTime(now) ? TimeSpan.FromHours(1) : TimeSpan.Zero);
        var (latitude, longitude) = place is null ? (south ? -38 : 40, zone.TotalHours * 15) : (place.Latitude, place.Longitude);
        south = latitude < 0;
        var (height, direction) = Almanac.Sun(now, latitude, longitude);
        // Left is where it rises, and right where it goes down.
        var across = south ? -Math.Sin(direction * Math.PI / 180) : Math.Sin((direction - 180) * Math.PI / 180);
        return Moment((float)now.LocalDateTime.TimeOfDay.TotalHours, (float)Almanac.Season(now.LocalDateTime, south), (float)Almanac.MoonPhase(now), (float)height, (float)across);
    }

    /// <summary>
    /// Sun and moon where they truly stand over this place, for a picture where x goes to the east and z to the north, as in Airplanes. The other themes
    /// look at the sun all day, whatever its direction is.
    /// </summary>
    public static void True(ref ThemeMoment m, DateTimeOffset now, double latitude, double longitude)
    {
        static Vector3 To((double Height, double Direction) s)
        {
            var (h, d) = (s.Height * Math.PI / 180, s.Direction * Math.PI / 180);
            return new((float)(Math.Sin(d) * Math.Cos(h)), (float)Math.Sin(h), (float)(Math.Cos(d) * Math.Cos(h)));
        }
        var sun = Almanac.Sun(now, latitude, longitude);
        m.Sun = new(To(sun), (float)sun.Height);
        m.Moon = new(To(Almanac.Moon(now, latitude, longitude)), (float)Almanac.MoonPhase(now));
        m.Time.Z = (float)Almanac.Season(now.UtcDateTime.AddHours(longitude / 15), latitude < 0);
    }

    /// <param name="height">Of the sun, in degrees. Null takes what is usual at this hour.</param>
    /// <param name="across">Where it is from left, -1, to right.</param>
    public static ThemeMoment Moment(float hour, float season, float phase, float? height = null, float? across = null)
    {
        var a = (hour - 12.3f) / 12 * MathF.PI;
        var tilt = 23.4f * MathF.Sin(season / 4 * MathF.Tau) * MathF.PI / 180;
        var lat = 40f * MathF.PI / 180;
        var h = height ?? MathF.Asin(MathF.Sin(lat) * MathF.Sin(tilt) + MathF.Cos(lat) * MathF.Cos(tilt) * MathF.Cos(a)) * 180 / MathF.PI;
        var x = across ?? MathF.Sin(a);
        // The moon crosses the sky while the sun is away.
        var night = ((hour + 12) % 24 - 6) / 12; // 0 at six in the evening, 1 at six in the morning.
        var (mx, my) = (Math.Clamp(night * 2 - 1, -1.2f, 1.2f), MathF.Sin(Math.Clamp(night, -0.2f, 1.2f) * MathF.PI));
        return new()
        {
            Time = new(0, hour, season, 0),
            Sun = new(Vector3.Normalize(new(x * 0.62f, MathF.Sin(h * MathF.PI / 180) * 0.55f, 1)), h),
            Moon = new(Vector3.Normalize(new(mx * 0.62f, 0.05f + my * 0.36f, 1)), phase),
        };
    }
}
