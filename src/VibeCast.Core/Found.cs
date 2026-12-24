using System.Text.Json.Serialization;

namespace VibeCast.Core;

/// <summary>A film or series that a plugin can download, by its TMDB number, or of Plex's catalog online. Type is "movie" or "tv".</summary>
public sealed class FoundTitle
{
    public string Type { get; set; } = "";
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Year { get; set; } = "";
    public string Overview { get; set; } = "";
    public string? Poster { get; set; }
    public string? Backdrop { get; set; }
    public double Rating { get; set; }
    public List<string> Genres { get; set; } = [];
    /// <summary>"available", "partial", "requested" or "none".</summary>
    public string State { get; set; } = "none";
    /// <summary>Its key in the Plex server that the downloads go to, when it is there.</summary>
    public string? PlexKey { get; set; }
    // Only in the details of one title.
    public string? Tagline { get; set; }
    public int Minutes { get; set; }
    public int Seasons { get; set; }
    public List<DownloadOption>? Options { get; set; }
    public DownloadProgress? Progress { get; set; }

    // Set for a title of Plex's own catalog online, which needs no plugin.
    /// <summary>Its number in Plex's catalog online, such as "5d7768d37a53e9001e6da007".</summary>
    [JsonIgnore] public string? PlexId { get; set; }
    /// <summary>Whole addresses of its pictures, instead of TMDB file names.</summary>
    [JsonIgnore] public string? PosterUrl { get; set; }
    [JsonIgnore] public string? BackdropUrl { get; set; }
    /// <summary>The title in its own lettering, on nothing.</summary>
    [JsonIgnore] public string? LogoUrl { get; set; }
    /// <summary>Who rated it, such as "rottentomatoes://image.rating.upright".</summary>
    [JsonIgnore] public string? RatingImage { get; set; }
    /// <summary>Its first day out, such as "2026-12-23".</summary>
    [JsonIgnore] public string? Released { get; set; }
    /// <summary>Not a title but the way to connect a plugin that downloads, in the rows of Discover.</summary>
    [JsonIgnore] public bool IsLink => Type == "link";

    /// <summary>The day it comes out, such as "Dec 23", while that is still to come.</summary>
    [JsonIgnore] public string? Coming => DateTime.TryParseExact(Released, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
        && d.Date > DateTime.Today ? d.ToString(d.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture) : null;

    /// <summary>The line under its name in a row.</summary>
    [JsonIgnore] public string Note => Progress is { } p ? p.Short : State switch
    {
        "available" => "In your Plex", "partial" => "Partly in your Plex", "requested" => "Requested", _ => Coming ?? Year,
    };

    /// <summary>Looks like a title of Plex, so the rows and pages can show it.</summary>
    public PlexItem ToItem() => new()
    {
        RatingKey = PlexId is not null ? $"plex:{PlexId}" : $"tmdb:{Type}:{Id}", Type = Type == "tv" ? "show" : "movie", Title = Title, Year = int.TryParse(Year, out var y) ? y : null,
        Summary = Overview, Thumb = PosterUrl ?? Picture(Poster, "w500"), Art = BackdropUrl ?? Picture(Backdrop, "w1280"), AudienceRating = Rating > 0 ? Rating : null,
        AudienceRatingImage = RatingImage ?? "themoviedb://image.rating", Genre = Genres.Select(g => new PlexTag { Tag = g }).ToList(), Found = this,
    };

    /// <summary>A picture of TMDB. Only the file is named, so it can never send VibeCast elsewhere.</summary>
    public static string? Picture(string? file, string size) =>
        file is { Length: > 1 and < 100 } && file[0] == '/' && file.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
            ? $"https://image.tmdb.org/t/p/{size}{file}" : null;
}

public sealed record DownloadOption(string Id, string Label);

/// <summary>Where a request stands. Percent is from 0 to 1, Eta in Unix seconds.</summary>
public sealed class DownloadProgress
{
    public string Type { get; set; } = "";
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Year { get; set; } = "";
    public string? Poster { get; set; }
    /// <summary>"pending", "searching", "stalled", "downloading", "importing" or "partial".</summary>
    public string Stage { get; set; } = "";
    public string? Queue { get; set; }
    public double? Percent { get; set; }
    public long? Eta { get; set; }
    public string? Quality { get; set; }

    [JsonIgnore] public string Short => Stage switch
    {
        "downloading" => Queue switch { "paused" => "Paused", "queued" => "Queued", _ => $"Downloading {Percent ?? 0:0%}" },
        "pending" => "Waiting for approval", "searching" => "Looking for a copy", "stalled" => "No copy found yet", "importing" => "Adding to Plex", "partial" => "Partly in your Plex",
        _ => Stage,
    };

    /// <summary>Everything about it in one line.</summary>
    public string Describe(long now)
    {
        var parts = new List<string> { Short };
        if (Stage == "downloading" && Queue is null or "downloading" && Eta is { } eta && eta > now) parts.Add("about " + Left(eta - now) + " left");
        if (!string.IsNullOrEmpty(Quality)) parts.Add(Quality);
        if (Queue == "problem") parts.Add("the download client reports a problem");
        return string.Join("   ·   ", parts);
    }

    private static string Left(long s) => s < 90 ? "a minute" : s < 5400 ? $"{(s + 30) / 60} minutes" : s < 172800 ? $"{(s + 1800) / 3600} hours" : $"{(s + 43200) / 86400} days";

    public PlexItem ToItem() => Stage == "available"
        ? new FoundTitle { Type = Type, Id = Id, Title = Title, Year = Year, Poster = Poster, State = "available" }.ToItem()
        : new FoundTitle { Type = Type, Id = Id, Title = Title, Year = Year, Poster = Poster, State = "requested", Progress = this }.ToItem();
}

public sealed record FoundRow(string Id, string Title, List<FoundTitle> Items);
public sealed record FoundHome(string? PlexServer, List<FoundRow> Rows);
public sealed record FoundList(List<FoundTitle> Items);
/// <summary>What is on its way, and what came into Plex in the last days.</summary>
public sealed record ProgressList(List<DownloadProgress> Items, List<DownloadProgress>? Recent = null);
/// <summary>A title that was watched, by its TMDB number, or by its name for another service.</summary>
public sealed record Seed(string? Type, int? Id, string? Title);
public sealed record SeedList(List<Seed> Seeds);
