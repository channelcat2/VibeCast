namespace VibeCast.Core;

/// <summary>
/// Where what can be won comes from: everything, all video, all games, or some services and apps by their ids. It is a list of words, so that it can be
/// kept in the settings, and an app that is no longer there does no harm.
/// </summary>
public static class PrizeSources
{
    public const string Everything = "everything", Video = "video", Games = "games", Plex = "plex", YouTube = "youtube";
    public static readonly string[] Groups = [Everything, Video, Games];

    /// <summary>The services whose titles can be looked up, by the ids of their apps, with the short names that the catalogue has for them.</summary>
    public static readonly IReadOnlyDictionary<string, string> Services = new Dictionary<string, string>
    {
        ["netflix"] = "nfx", ["disney"] = "dnp", ["hulu"] = "hlu", ["max"] = "mxx", ["prime"] = "amp", ["appletv"] = "atp", ["crunchyroll"] = "cru",
    };

    /// <summary>What was saved, without what isn't there. Nothing at all is all video.</summary>
    public static List<string> Of(IEnumerable<string>? saved, IReadOnlyCollection<string> there)
    {
        var all = (saved ?? []).Distinct().Where(s => Groups.Contains(s) ? s != Games || HasGames(there) : there.Contains(s)).ToList();
        return all.Count == 0 ? [Video] : all.FirstOrDefault(Groups.Contains) is { } group ? [group] : all;
    }

    /// <summary>Somebody pressed one. A group stands alone, and the first service after a group begins a choice of one's own.</summary>
    public static List<string> Toggle(IReadOnlyList<string> now, string id)
    {
        if (Groups.Contains(id)) return [id];
        if (now.Any(Groups.Contains)) return [id];
        List<string> all = now.Contains(id) ? [.. now.Where(n => n != id)] : [.. now, id];
        return all.Count == 0 ? [Video] : all;
    }

    /// <summary>Whether this one gives something, by itself or in a group.</summary>
    public static bool Has(IReadOnlyList<string> now, string id) => now.Contains(id) || now.Contains(Everything) || (IsGame(id) ? now.Contains(Games) : now.Contains(Video));
    /// <summary>Films and series, wherever they are.</summary>
    public static bool Anywhere(IReadOnlyList<string> now) => now.Contains(Everything) || now.Contains(Video);
    /// <summary>The kinds of things there can be.</summary>
    public static bool Gives(IReadOnlyList<string> now, PrizeKind kind) => kind switch
    {
        PrizeKind.Game => now.Contains(Everything) || now.Contains(Games) || now.Any(IsGame),
        PrizeKind.Video => Has(now, YouTube),
        PrizeKind.Any => true,
        _ => Anywhere(now) || now.Any(n => n == Plex || Services.ContainsKey(n)),
    };
    /// <summary>Everything that is no service with films or videos is an app with games.</summary>
    public static bool IsGame(string id) => !Groups.Contains(id) && id is not (Plex or YouTube) && !Services.ContainsKey(id);
    /// <summary>Whether a ticket for these belongs to what is chosen now, so that all it gives may come.</summary>
    public static bool Covers(IReadOnlyList<string> now, IReadOnlyList<string> ticket) => ticket.All(t => Groups.Contains(t) ? now.Contains(Everything) || now.Contains(t) : Has(now, t));

    /// <summary>The sources of a new ticket, as narrow as what was found for it: one with only videos belongs to YouTube, also when it was made while everything was chosen.</summary>
    /// <param name="from">What was chosen.</param>
    /// <param name="mine">Only what is in their own library was wanted.</param>
    /// <param name="titles">Films or series are in it.</param>
    /// <param name="games">The apps of the games in it.</param>
    public static List<string> Of(IReadOnlyList<string> from, bool mine, bool titles, bool videos, IEnumerable<string> games)
    {
        var apps = games.Distinct().ToList();
        List<string> all = !titles ? [] : mine ? [Plex] : Anywhere(from) || !Gives(from, PrizeKind.Film) ? [Video] : [.. from.Where(f => f == Plex || Services.ContainsKey(f))];
        if (videos && !all.Contains(Video)) all.Add(YouTube);
        if (apps.Count == 0) return all.Count == 0 ? [.. from] : all;
        if (all.Contains(Video)) return [Everything];
        if (apps.Count == 1 || !from.Any(Groups.Contains)) return [.. all, .. apps];
        return all.Count == 0 ? [Games] : [Everything];
    }

    private static bool HasGames(IReadOnlyCollection<string> there) => there.Any(IsGame);

    /// <summary>Such as "Netflix and YouTube", or "4 sources".</summary>
    public static string Says(IReadOnlyList<string> now, Func<string, string> name) => now switch
    {
        [Everything] => "Everything", [Video] => "All video", [Games] => "All games",
        [var a] => name(a), [var a, var b] => $"{name(a)} and {name(b)}", _ => $"{now.Count} sources",
    };

    private static readonly Dictionary<string, string> Codes = new()
    {
        ["Comedy"] = "cmy", ["Horror"] = "hrr", ["Thriller"] = "trl", ["Mystery"] = "trl", ["Science fiction"] = "scf", ["Fantasy"] = "fnt", ["Romance"] = "rma", ["Crime"] = "crm", ["Documentary"] = "doc", ["Animation"] = "ani",
        ["Anime"] = "ani", ["Family"] = "fml", ["War"] = "war", ["History"] = "hst", ["Western"] = "wsn", ["Music"] = "msc", ["Sport"] = "spt", ["Action"] = "act", ["Adventure"] = "act", ["Drama"] = "drm", ["Reality"] = "rly",
    };
    /// <summary>The genres of a wish as the catalogue calls them. Empty when it doesn't know one of them, so that nothing is missed.</summary>
    public static IReadOnlyList<string> Genres(PrizeWish wish) => wish.Genres.All(Codes.ContainsKey) ? [.. wish.Genres.Select(g => Codes[g]).Distinct()] : [];
}
