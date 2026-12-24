using VibeCast.Core;

namespace VibeCast;

/// <summary>What the video store has: the sections, and the titles as Plex knows them.</summary>
internal sealed record StoreLibrary(IReadOnlyList<StoreSection> Sections, IReadOnlyDictionary<string, PlexItem> Items)
{
    private const int Page = 400;
    private static (string Of, long At, Task<StoreLibrary> Is)? _last;

    /// <summary>All films and series of a server. The same ones stay for a while, so that the store is open at once the next time.</summary>
    /// <param name="who">Whose library it is.</param>
    public static Task<StoreLibrary> Get(PlexServer server, string who)
    {
        if (_last is { } l && l.Of == who && !l.Is.IsFaulted && !l.Is.IsCanceled && Environment.TickCount64 - l.At < 15 * 60_000) return l.Is;
        var made = Task.Run(() => Load(server));
        _last = (who, Environment.TickCount64, made);
        return made;
    }

    /// <summary>Something was watched, so what stands under Continue watching may be another.</summary>
    public static void Forget() => _last = null;

    private static async Task<StoreLibrary> Load(PlexServer server)
    {
        // Videos of one's own don't stand in a store, and least of all in one that a party walks through. Single ones in other libraries are left out by StoreStock.
        var libraries = (await server.GetLibrariesAsync().ConfigureAwait(false)).Where(KnownTitles.Has).ToList();
        var home = Quiet(server.GetHomeAsync());
        var picks = Quiet(server.GetRecommendedAsync(60, (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays));
        var all = await Task.WhenAll(libraries.Select(async l =>
        {
            var (first, total) = await server.GetLibraryPageAsync(l, 0, Page).ConfigureAwait(false);
            var titles = new List<PlexItem>(first);
            // A few at a time: it is somebody's server at home.
            for (var at = Page; at < total; at += 3 * Page)
                foreach (var more in await Task.WhenAll(Enumerable.Range(0, 3).Select(i => at + i * Page).Where(s => s < total).Select(s => server.GetLibraryPageAsync(l, s, Page))).ConfigureAwait(false)) titles.AddRange(more.Items);
            return (l.Type, Titles: titles);
        })).ConfigureAwait(false);
        List<PlexItem> Of(string type) => [.. all.Where(l => l.Type == type).SelectMany(l => l.Titles)];
        var going = (await home.ConfigureAwait(false))?.Where(h => h.IsResume).SelectMany(h => h.Metadata ?? []).ToList() ?? [];
        var recommended = await picks.ConfigureAwait(false) ?? [];
        var (films, series) = (Of("movie"), Of("show"));
        var items = new Dictionary<string, PlexItem>();
        foreach (var i in films.Concat(series).Concat(recommended).Concat(going).Where(KnownTitles.Is)) items[i.RatingKey] = i;
        return new(StoreStock.Sort(films, series, recommended, going), items);
    }

    /// <summary>The store also opens without this.</summary>
    private static async Task<T?> Quiet<T>(Task<T> of) where T : class
    {
        try { return await of.ConfigureAwait(false); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return null; }
    }
}
