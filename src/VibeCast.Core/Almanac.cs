using System.Globalization;

namespace VibeCast.Core;

/// <summary>The days that the Holidays theme dresses up for.</summary>
public enum Holiday { None, NewYear, LunarNewYear, Valentines, StPatricks, Easter, Independence, Halloween, Thanksgiving, Christmas }

/// <summary>Where on earth somebody is, no more exactly than about ten kilometres.</summary>
public sealed record RoughPlace(string Name, double Latitude, double Longitude)
{
    /// <summary>Rounded, so that nobody who is asked about it learns where exactly somebody lives.</summary>
    public static RoughPlace Of(string name, double latitude, double longitude) => new(name, Math.Round(latitude, 1), Math.Round(longitude, 1));
}

/// <summary>Sun, moon, seasons and holidays. All of it is worked out here, and nobody is asked.</summary>
public static class Almanac
{
    private const double Rad = Math.PI / 180;

    /// <summary>Days since noon of the first day of 2000, in universal time.</summary>
    private static double Days(DateTimeOffset at) => (at.UtcDateTime - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;

    /// <summary>How high the sun stands and in which direction, in degrees. North is 0 and east is 90. Right to about half a degree.</summary>
    public static (double Height, double Direction) Sun(DateTimeOffset at, double latitude, double longitude)
    {
        var d = Days(at);
        return Seen(d, SunAt(d), 0, latitude, longitude);
    }

    /// <summary>The same for the moon. Right to about a degree.</summary>
    public static (double Height, double Direction) Moon(DateTimeOffset at, double latitude, double longitude)
    {
        var d = Days(at);
        return Seen(d, SunAt(d) + MoonPhase(at) * 2 * Math.PI, 5.13 * Math.Sin((93.272 + 13.22935024 * d) * Rad) * Rad, latitude, longitude);
    }

    /// <summary>How far the sun has come on its way through the stars.</summary>
    private static double SunAt(double d)
    {
        var g = (357.529 + 0.98560028 * d) * Rad;
        return (280.459 + 0.98564736 * d + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g)) * Rad;
    }

    /// <summary>Where something stands that is so far along the way of the sun, and so far beside it.</summary>
    private static (double Height, double Direction) Seen(double d, double l, double beside, double latitude, double longitude)
    {
        var e = (23.439 - 0.00000036 * d) * Rad;
        var right = Math.Atan2(Math.Cos(e) * Math.Sin(l) - Math.Tan(beside) * Math.Sin(e), Math.Cos(l));
        var up = Math.Asin(Math.Sin(beside) * Math.Cos(e) + Math.Cos(beside) * Math.Sin(e) * Math.Sin(l));
        var turned = ((18.697374558 + 24.06570982441908 * d) * 15 + longitude) * Rad - right;
        var lat = latitude * Rad;
        var height = Math.Asin(Math.Sin(lat) * Math.Sin(up) + Math.Cos(lat) * Math.Cos(up) * Math.Cos(turned));
        var direction = Math.Atan2(-Math.Sin(turned), Math.Tan(up) * Math.Cos(lat) - Math.Sin(lat) * Math.Cos(turned));
        return (height / Rad, Wrap(direction / Rad, 360));
    }

    /// <summary>How far the moon is through its month: 0 is new, 0.25 the first quarter, 0.5 full.</summary>
    public static double MoonPhase(DateTimeOffset at)
    {
        // How far the moon is ahead of the sun, with the largest of what disturbs it.
        var d = Days(at);
        var ahead = 297.850 + 12.19074912 * d;
        var (m, s) = ((134.963 + 13.06499295 * d) * Rad, (357.529 + 0.98560028 * d) * Rad);
        var a = ahead * Rad;
        ahead += 6.289 * Math.Sin(m) + 1.274 * Math.Sin(2 * a - m) + 0.658 * Math.Sin(2 * a) - 2.10 * Math.Sin(s);
        return Wrap(ahead, 360) / 360;
    }

    /// <summary>From 0 to 4: 0 is the first day of spring, 1 of summer, 2 of autumn and 3 of winter.</summary>
    public static double Season(DateTime day, bool south = false) => Wrap((day.DayOfYear + day.TimeOfDay.TotalDays - 79) / 365.25 * 4 + (south ? 2 : 0), 4);

    /// <summary>What is celebrated around this day, or None.</summary>
    /// <param name="american">With the days that only the United States have.</param>
    public static Holiday Celebrated(DateTime day, bool american = true)
    {
        var d = day.Date;
        var y = d.Year;
        bool From(DateTime first, DateTime last) => d >= first && d <= last;
        if (From(new(y, 12, 1), new(y, 12, 26))) return Holiday.Christmas;
        if (d.Month == 12 && d.Day >= 27 || d.Month == 1 && d.Day <= 3) return Holiday.NewYear;
        if (From(new(y, 2, 10), new(y, 2, 14))) return Holiday.Valentines;
        if (LunarNewYear(y) is { } lunar && From(lunar.AddDays(-4), lunar.AddDays(10))) return Holiday.LunarNewYear;
        if (From(new(y, 2, 5), new(y, 2, 14))) return Holiday.Valentines;
        if (From(new(y, 3, 12), new(y, 3, 17))) return Holiday.StPatricks;
        var easter = Easter(y);
        if (From(easter.AddDays(-8), easter.AddDays(1))) return Holiday.Easter;
        if (american && From(new(y, 7, 1), new(y, 7, 5))) return Holiday.Independence;
        if (From(new(y, 10, 8), new(y, 11, 1))) return Holiday.Halloween;
        if (american && From(new(y, 11, 8), Thanksgiving(y).AddDays(2))) return Holiday.Thanksgiving;
        return Holiday.None;
    }

    /// <summary>The fourth Thursday of November.</summary>
    public static DateTime Thanksgiving(int year)
    {
        var first = new DateTime(year, 11, 1);
        return first.AddDays((DayOfWeek.Thursday - first.DayOfWeek + 7) % 7 + 21);
    }

    /// <summary>Easter Sunday of the western churches.</summary>
    public static DateTime Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451, n = h + l - 7 * m + 114;
        return new(year, n / 31, n % 31 + 1);
    }

    /// <summary>The first day of the year in the Chinese calendar, or null for years the calendar does not know.</summary>
    public static DateTime? LunarNewYear(int year)
    {
        var c = new ChineseLunisolarCalendar();
        try { return c.ToDateTime(year, 1, 1, 0, 0, 0, 0); } catch (ArgumentOutOfRangeException) { return null; }
    }

    private static double Wrap(double v, double by) => v - Math.Floor(v / by) * by;
}
