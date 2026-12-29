using System.Text.Json;

namespace VibeCast.Core;

/// <summary>Who this screen is to YouTube: an id that anybody gets who asks, and the secret that proves it is still the same screen.</summary>
public sealed record CastScreen(string Id, string Secret, DateTimeOffset Made)
{
    /// <summary>With an older secret, YouTube Music connects and then takes no notice of what the screen says.</summary>
    private static readonly TimeSpan Lasts = TimeSpan.FromDays(7);
    public bool Good(DateTimeOffset now) => Id.Length > 0 && Secret.Length > 0 && now >= Made && now - Made < Lasts;
}

/// <summary>What is kept about casting from one start to the next. YouTube and YouTube Music each see a screen of their own.</summary>
public sealed record CastScreens(string Device, CastScreen? Video = null, CastScreen? Music = null)
{
    public CastScreen? Of(bool music) => music ? Music : Video;
    public CastScreens With(bool music, CastScreen? screen) => music ? this with { Music = screen } : this with { Video = screen };

    public string Write() => JsonSerializer.Serialize(this);
    /// <summary>What was kept, or a new one when there is nothing that can be read.</summary>
    public static CastScreens Read(string? kept)
    {
        try { if (kept is { Length: > 0 } && JsonSerializer.Deserialize<CastScreens>(kept) is { } s && Guid.TryParse(s.Device, out _)) return s; }
        catch (JsonException) { }
        return new(Guid.NewGuid().ToString());
    }
}
