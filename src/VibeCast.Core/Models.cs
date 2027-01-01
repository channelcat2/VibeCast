using System.Text.Json.Serialization;

namespace VibeCast.Core;

public sealed class PlexPin
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public int ExpiresIn { get; set; }
    public string? AuthToken { get; set; }
}

/// <summary>A person of a Plex Home. With the answer to a change of person comes their own sign-in.</summary>
public sealed class PlexUser
{
    public long Id { get; set; }
    public string Uuid { get; set; } = "";
    public string? Title { get; set; }
    public string? FriendlyName { get; set; }
    public string? Username { get; set; }
    public string? Thumb { get; set; }
    /// <summary>Asks for a PIN.</summary>
    public bool Protected { get; set; }
    public string? AuthToken { get; set; }
    [JsonIgnore] public string Name => new[] { FriendlyName, Title, Username }.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Plex account";
}

public sealed class PlexHome
{
    public List<PlexUser> Users { get; set; } = [];
}

public sealed class PlexResource
{
    public string Name { get; set; } = "";
    public string Provides { get; set; } = "";
    public string ClientIdentifier { get; set; } = "";
    public string? AccessToken { get; set; }
    public bool Owned { get; set; }
    public bool Presence { get; set; }
    public string? PublicAddress { get; set; }
    public List<PlexConnection> Connections { get; set; } = [];
    [JsonIgnore] public bool IsServer => Provides.Split(',').Contains("server");
}

public sealed class PlexConnection
{
    public string Protocol { get; set; } = "";
    public string Address { get; set; } = "";
    public int Port { get; set; }
    public string Uri { get; set; } = "";
    public bool Local { get; set; }
    public bool Relay { get; set; }
}

public sealed class PlexResponse
{
    [JsonPropertyName("MediaContainer")] public PlexContainer? MediaContainer { get; set; }
}

public sealed class PlexContainer
{
    public int Size { get; set; }
    public int? TotalSize { get; set; }
    public string? MachineIdentifier { get; set; }
    [JsonPropertyName("Directory")] public List<PlexDirectory>? Directory { get; set; }
    [JsonPropertyName("Metadata")] public List<PlexItem>? Metadata { get; set; }
    [JsonPropertyName("Hub")] public List<PlexHub>? Hub { get; set; }
}

public sealed class PlexDirectory
{
    public string Key { get; set; } = "";
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Where a library gets its descriptions from, such as "tv.plex.agents.movie". See <see cref="KnownTitles"/>.</summary>
    public string? Agent { get; set; }
    public int Size { get; set; }
    /// <summary>For a person that a search found: the name, and what lists their titles in that library, such as "actor=501".</summary>
    public string? Tag { get; set; }
    public string? Filter { get; set; }
    public string? LibrarySectionID { get; set; }
}

public sealed class PlexHub
{
    public string Title { get; set; } = "";
    public string HubIdentifier { get; set; } = "";
    [JsonPropertyName("Metadata")] public List<PlexItem>? Metadata { get; set; }
    /// <summary>People and genres, in the answer to a search.</summary>
    [JsonPropertyName("Directory")] public List<PlexDirectory>? Directory { get; set; }
    /// <summary>Holds films and episodes that were started but not finished.</summary>
    [JsonIgnore] public bool IsResume => HubIdentifier.Contains("continue") || HubIdentifier.Contains("inprogress");
}

public sealed class PlexItem
{
    public string RatingKey { get; set; } = "";
    public string Key { get; set; } = "";
    public string Type { get; set; } = "";
    /// <summary>What kind of short film a clip is, such as "trailer" or "behindTheScenes".</summary>
    public string? Subtype { get; set; }
    public string Title { get; set; } = "";
    public string? ParentTitle { get; set; }
    public string? GrandparentTitle { get; set; }
    public string? ParentRatingKey { get; set; }
    public string? GrandparentRatingKey { get; set; }
    public int? Index { get; set; }
    public int? ParentIndex { get; set; }
    public string? Summary { get; set; }
    public string? Tagline { get; set; }
    public int? Year { get; set; }
    public string? ContentRating { get; set; }
    /// <summary>Who made a film, or the network that first had a series.</summary>
    public string? Studio { get; set; }
    public double? Rating { get; set; }
    public double? AudienceRating { get; set; }
    public string? RatingImage { get; set; }
    public string? AudienceRatingImage { get; set; }
    public string? Thumb { get; set; }
    public string? ParentThumb { get; set; }
    public string? GrandparentThumb { get; set; }
    public string? Art { get; set; }
    public long Duration { get; set; }
    public long ViewOffset { get; set; }
    public int ViewCount { get; set; }
    /// <summary>In Unix seconds.</summary>
    public long LastViewedAt { get; set; }
    /// <summary>When it came into the library, in Unix seconds.</summary>
    public long AddedAt { get; set; }
    /// <summary>Set for a title of a streaming service, which only looks like one of Plex in a row.</summary>
    [JsonIgnore] public WebPlace? Web { get; set; }
    /// <summary>Set for a title of Discover, from a plugin that downloads or Plex's catalog online, which is not in Plex, or not as Plex sees it.</summary>
    [JsonIgnore] public FoundTitle? Found { get; set; }
    /// <summary>Set for a film or series of the catalogue of every service, which is not in Plex.</summary>
    [JsonIgnore] public CatalogTitle? Catalog { get; set; }
    /// <summary>Set for the way into an app of VibeCast that has its card in a row of the home page, such as Discover. It is that app's id.</summary>
    [JsonIgnore] public string? Door { get; set; }
    /// <summary>Set for an episode that is not out yet: the day it comes. See <see cref="Upcoming"/>.</summary>
    [JsonIgnore] public DateOnly? Comes { get; set; }
    /// <summary>Such as "tmdb://603". Only there when asked for with includeGuids.</summary>
    [JsonPropertyName("Guid")] public List<PlexGuid>? Guids { get; set; }
    /// <summary>Plex's own name for the title, such as "plex://movie/5d77…", which is the same on every server and on plex.tv.</summary>
    [JsonPropertyName("guid")] public string? GuidUri { get; set; }
    /// <summary>Plex doesn't know what this is, so its name and year are only what its file is called.</summary>
    [JsonIgnore] public bool Unmatched => GuidUri is { } g && (g.StartsWith("local://", StringComparison.Ordinal) || g.Contains("agents.none", StringComparison.Ordinal));
    /// <summary>The same of the series that an episode belongs to.</summary>
    public string? GrandparentGuid { get; set; }
    /// <summary>Such as "2026-12-23".</summary>
    public string? OriginallyAvailableAt { get; set; }
    [JsonIgnore] public int? TmdbId => Guids?.Select(g => g.Id).FirstOrDefault(g => g.StartsWith("tmdb://")) is { } t && int.TryParse(t[7..], out var n) ? n : null;
    public int? LeafCount { get; set; }
    public int? ViewedLeafCount { get; set; }
    [JsonPropertyName("Media")] public List<PlexMedia>? Media { get; set; }

    [JsonPropertyName("Genre")] public List<PlexTag>? Genre { get; set; }
    /// <summary>Where a film or series was made, first of all. Episodes don't have it.</summary>
    [JsonPropertyName("Country")] public List<PlexTag>? Country { get; set; }
    [JsonPropertyName("Director")] public List<PlexTag>? Director { get; set; }
    [JsonPropertyName("Role")] public List<PlexTag>? Role { get; set; }
    [JsonPropertyName("Marker")] public List<PlexMarker>? Marker { get; set; }
    /// <summary>Only there when asked for with includeChapters, as Extras is with includeExtras.</summary>
    [JsonPropertyName("Chapter")] public List<PlexChapter>? Chapter { get; set; }
    [JsonPropertyName("Extras")] public PlexContainer? Extras { get; set; }
    [JsonPropertyName("Image")] public List<PlexImage>? Image { get; set; }

    /// <summary>The title as its own lettering on nothing, or null when Plex has none.</summary>
    [JsonIgnore] public string? Logo => Image?.FirstOrDefault(i => i.Type == "clearLogo" && i.Url.Length > 0)?.Url;
    /// <summary>Its trailers and other short films that a player can open.</summary>
    [JsonIgnore] public IReadOnlyList<PlexItem> Clips => Extras?.Metadata?.Where(e => e.Type == "clip" && MediaChoice.Best(e) is not null).ToList() ?? [];

    [JsonIgnore] public IEnumerable<string> Genres => Genre?.Select(g => g.Tag) ?? [];
    /// <summary>Who rated it, and how. Empty when nobody has. One without a source has an empty name.</summary>
    [JsonIgnore] public IReadOnlyList<Score> Scores => new[] { Rated(Rating, RatingImage, "Rotten Tomatoes"), Rated(AudienceRating, AudienceRatingImage, "Audience") }
        .OfType<Score>().Distinct().ToList();
    /// <summary>The same in words, such as "IMDb 7.9" or "Critics 93%".</summary>
    [JsonIgnore] public IReadOnlyList<string> Ratings => Scores.Select(s => s.Words).ToList();

    private static Score? Rated(double? value, string? image, string tomatoes)
    {
        if (value is not > 0) return null;
        var number = value.Value.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);
        // The image names who gave the rating. Rotten Tomatoes counts in percent.
        return image?.Split(':')[0] switch
        {
            "rottentomatoes" => new(tomatoes, $"{value.Value * 10:0}%"),
            "imdb" => new("IMDb", number),
            "themoviedb" => new("TMDB", number),
            "thetvdb" => new("TVDB", number),
            _ => new("", number + " / 10"),
        };
    }

    /// <summary>What is left of a title that was started, in milliseconds. 0 for any other.</summary>
    [JsonIgnore] public long Remaining => ViewOffset > 0 && Duration > ViewOffset ? Duration - ViewOffset : 0;
    [JsonIgnore] public bool IsPlayable => Type is "movie" or "episode";
    [JsonIgnore] public bool IsWatched => LeafCount is > 0 ? ViewedLeafCount >= LeafCount : ViewCount > 0;
    [JsonIgnore] public double Progress => Found?.Progress?.Percent is { } done ? Math.Clamp(done, 0.01, 1) : Duration > 0 ? Math.Clamp((double)ViewOffset / Duration, 0, 1) : 0;
    [JsonIgnore] public string? PosterThumb => Type switch
    {
        "episode" => GrandparentThumb ?? ParentThumb ?? Thumb,
        "season" => Thumb ?? ParentThumb,
        _ => Thumb,
    };
    [JsonIgnore] public string DisplayTitle => Type is "episode" ? GrandparentTitle ?? Title
        : Type is "season" ? ParentTitle ?? Title : Title;
    [JsonIgnore] public string DisplaySubtitle => Type switch
    {
        _ when Found is { } f => f.Note,
        _ when Catalog is { } c => c.Note,
        "episode" or Upcoming.Type => $"S{ParentIndex} · E{Index} · {Title}",
        "season" => Title,
        "web" or "person" or "door" or "playlist" or "collection" => Tagline ?? "",
        "clip" => Subtype switch { "trailer" => "Trailer", "behindTheScenes" => "Behind the scenes", "deletedScene" => "Deleted scene", "interview" => "Interview", "featurette" => "Featurette", _ => "Extra" },
        "show" when LeafCount is > 0 => $"{LeafCount} episodes",
        _ => Year?.ToString() ?? "",
    };
}

public sealed class PlexGuid
{
    public string Id { get; set; } = "";
}

/// <summary>One of the pictures of a title, such as "clearLogo" or "background".</summary>
public sealed class PlexImage
{
    public string Type { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>A chapter of a file. Times are in milliseconds.</summary>
public sealed class PlexChapter
{
    public string? Tag { get; set; }
    public int Index { get; set; }
    public long StartTimeOffset { get; set; }
    public long EndTimeOffset { get; set; }
    [JsonIgnore] public string Name => string.IsNullOrWhiteSpace(Tag) ? $"Chapter {Index}" : Tag;
}

public sealed class PlexTag
{
    /// <summary>The server's number for a person or a genre.</summary>
    public string? Id { get; set; }
    public string? Thumb { get; set; }
    public string Tag { get; set; } = "";
    /// <summary>The character, for an actor.</summary>
    public string? Role { get; set; }
}

/// <summary>A stretch of a film that Plex recognised, such as "intro" or "credits". Times are in milliseconds.</summary>
public sealed class PlexMarker
{
    public string Type { get; set; } = "";
    public long StartTimeOffset { get; set; }
    public long EndTimeOffset { get; set; }
}

public sealed class PlexMedia
{
    public string? VideoResolution { get; set; }
    public int Height { get; set; }
    public int Width { get; set; }
    /// <summary>Width over height as it is meant to be seen, which for DVDs is not that of the pixels.</summary>
    public double AspectRatio { get; set; }
    public int Bitrate { get; set; }
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public int AudioChannels { get; set; }
    [JsonPropertyName("Part")] public List<PlexPart>? Part { get; set; }
}

public sealed class PlexPart
{
    public string Id { get; set; } = "";
    public string Key { get; set; } = "";
    public long Duration { get; set; }
    /// <summary>Of the file, in bytes.</summary>
    public long Size { get; set; }
    /// <summary>Such as "sd" when the server has made small pictures of every few seconds of it.</summary>
    public string? Indexes { get; set; }
    [JsonIgnore] public bool HasPictures => Indexes?.Split(',').Contains("sd") ?? false;
    [JsonPropertyName("Stream")] public List<PlexStream>? Stream { get; set; }
}

public sealed class PlexStream
{
    public string Id { get; set; } = "";
    public int StreamType { get; set; }
    public int? Index { get; set; }
    public string? Codec { get; set; }
    public string? Key { get; set; }
    public string? Title { get; set; }
    public string? DisplayTitle { get; set; }
    public string? ExtendedDisplayTitle { get; set; }
    /// <summary>By its own name, such as "English".</summary>
    public string? Language { get; set; }
    /// <summary>Such as "en" or "it-IT", and "eng" or "ita". See <see cref="SpokenLanguage"/>.</summary>
    public string? LanguageTag { get; set; }
    public string? LanguageCode { get; set; }
    /// <summary>The file marks it as its usual one.</summary>
    public bool Default { get; set; }
    /// <summary>For subtitles: only the parts in another language.</summary>
    public bool Forced { get; set; }
    public bool Selected { get; set; }
    public int Channels { get; set; }
    public double FrameRate { get; set; }
    public string? ColorTrc { get; set; }
    public int? BitDepth { get; set; }
    [JsonPropertyName("DOVIPresent")] public bool DoviPresent { get; set; }
    [JsonPropertyName("DOVIProfile")] public int? DoviProfile { get; set; }

    [JsonIgnore] public bool IsExternal => !string.IsNullOrEmpty(Key);
    [JsonIgnore] public string Label => ExtendedDisplayTitle ?? DisplayTitle ?? Title ?? Codec ?? "Unknown";
    /// <summary>Sound that a receiver can decode itself.</summary>
    [JsonIgnore] public bool IsBitstream => Codec is "ac3" or "eac3" or "truehd" or "mlp" || Codec?.StartsWith("dts", StringComparison.OrdinalIgnoreCase) == true || Codec?.StartsWith("dca", StringComparison.OrdinalIgnoreCase) == true;
}
