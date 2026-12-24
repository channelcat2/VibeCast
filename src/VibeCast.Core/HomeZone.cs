namespace VibeCast.Core;

/// <summary>A rough idea of where somebody is, out of the time zone that Windows is set to. No service is told anything but the name of its city.</summary>
public static class HomeZone
{
    /// <summary>The city that a time zone is named after, such as Los Angeles, and the zone as weather services call it. Null when it has none, as UTC.</summary>
    public static (string City, string Zone)? City(TimeZoneInfo zone, string country)
    {
        var id = zone.Id;
        if (!zone.HasIanaId && !TimeZoneInfo.TryConvertWindowsIdToIanaId(id, country, out id!) && !TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out id!)) return null;
        var parts = id.Split('/');
        return parts.Length < 2 || parts[0] == "Etc" ? null : (parts[^1].Replace('_', ' '), id);
    }
}
