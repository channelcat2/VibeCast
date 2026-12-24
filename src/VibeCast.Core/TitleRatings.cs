using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>A film or series as a streaming app describes it, to find the same one in Plex's catalog. 0 is what the app does not say.</summary>
/// <param name="Year">Of a film, when it came out. Of a series, the newest one, as Netflix has it.</param>
/// <param name="Minutes">How long the film is, or an episode of the series.</param>
public sealed record RatedTitle(string Title, bool Series, int Year, int Minutes, int Seasons);

/// <summary>One title that Plex's catalog found for some words.</summary>
public sealed record TitleFound(string Id, string Title, bool Series, int Year, int Minutes, int Seasons);

/// <summary>
/// The ratings of films and series in the streaming apps: IMDb, Rotten Tomatoes and TMDB, as Plex's catalog has them for whoever is signed in to Plex.
/// They are kept on this PC for a while, without the names of the titles. When it is not certain which title is meant, there are none.
/// </summary>
public sealed partial class TitleRatings(PlexOnline online, string file, TimeProvider? time = null)
{
    private const int Most = 5000;
    private sealed record Kept(DateTimeOffset Until, List<Score> Scores);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _turns = new(3);
    private readonly Lock _lock = new();
    private Dictionary<string, Kept>? _kept;
    private DateTimeOffset _rest;
    private bool _saving;

    /// <summary>What a title is rated. Empty when nobody has rated it or it can't be told apart from another, null when that can't be known at the moment.</summary>
    /// <param name="ct">Somebody has moved on. What was already asked for is finished and kept.</param>
    public Task<IReadOnlyList<Score>?> OfAsync(RatedTitle asked, CancellationToken ct = default) => Of(Key(asked), asked.Year, async limit =>
        Pick(asked, await online.SearchAsync(asked.Title, asked.Series, limit).ConfigureAwait(false)) is { } id ? await online.DetailsAsync(id, limit).ConfigureAwait(false) : null, ct);

    /// <summary>The same for a title whose number in Plex's catalog is known.</summary>
    public Task<IReadOnlyList<Score>?> OfAsync(string plexId, int year, CancellationToken ct = default) => Of(Hash("plex|" + plexId), year, limit => online.DetailsAsync(plexId, limit), ct);
    /// <summary>What is known of that title without asking anybody.</summary>
    public IReadOnlyList<Score>? AtHand(string plexId) => Known(Hash("plex|" + plexId));

    private async Task<IReadOnlyList<Score>?> Of(string key, int year, Func<CancellationToken, Task<TitleDetails?>> ask, CancellationToken ct)
    {
        if (Known(key) is { } known) return known;
        await _turns.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Known(key) is { } meanwhile) return meanwhile;
            lock (_lock) if (_time.GetUtcNow() < _rest) return null;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var scores = (await ask(limit.Token).ConfigureAwait(false))?.Scores ?? [];
            // What is new changes quickly, and may get its first ratings any day.
            var now = _time.GetUtcNow();
            Keep(key, new(now.AddDays(scores.Count == 0 ? 3 : year >= now.Year ? 2 : 14), scores));
            return scores;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            // No internet, or Plex wants a pause. Nobody waits for this, so there is time.
            lock (_lock) _rest = _time.GetUtcNow().AddMinutes(1);
            return null;
        }
        finally { _turns.Release(); }
    }

    // ---- Which title is meant ----

    /// <summary>The one of these that surely is the title, or null. A wrong rating is worse than none.</summary>
    public static string? Pick(RatedTitle asked, IEnumerable<TitleFound> found)
    {
        var name = Name(asked.Title);
        if (name.Length == 0 || asked.Year <= 0) return null;
        var same = found.Where(f => f.Series == asked.Series && f.Year > 0 && Name(f.Title) == name).DistinctBy(f => f.Id).ToList();
        return asked.Series ? Series(asked, same) : Film(asked, same);
    }

    private static string? Film(RatedTitle asked, List<TitleFound> same)
    {
        bool Near(TitleFound f, double share, int least) => Math.Abs(f.Minutes - asked.Minutes) <= Math.Max(least, asked.Minutes * share);
        bool Known(TitleFound f) => f.Minutes > 0 && asked.Minutes > 0;
        // The very year, unless it is far too long or short, such as a short film of the same name.
        var exact = same.Where(f => f.Year == asked.Year && (!Known(f) || Near(f, .25, 15))).ToList();
        if (exact.Count == 1) return exact[0].Id;
        // Years differ by one between countries. Then, and among several, it has to be as long too.
        var close = (exact.Count > 1 ? exact : same.Where(f => Math.Abs(f.Year - asked.Year) == 1)).Where(f => Known(f) && Near(f, .04, 4)).ToList();
        return close.Count == 1 ? close[0].Id : null;
    }

    private static string? Series(RatedTitle asked, List<TitleFound> same)
    {
        // The catalog says when a series began. The newest year has to fit to that and to how many seasons there are.
        var fits = same.Where(f => f.Year <= asked.Year + 1
            && asked.Year - f.Year <= (f.Seasons == 1 ? 1 : f.Seasons > 0 ? f.Seasons * 3 : 30)
            && (asked.Seasons == 0 || f.Seasons == 0 || asked.Seasons <= f.Seasons + 1)).ToList();
        if (same.Count == 1) return fits.Count == 1 ? fits[0].Id : null;
        // Several have this name, such as a series and its remake. Only one that agrees in everything will do.
        var sure = fits.Where(f => asked.Seasons > 0 && f.Seasons == asked.Seasons && asked.Minutes > 0 && f.Minutes > 0
            && Math.Max(f.Minutes, asked.Minutes) <= Math.Min(f.Minutes, asked.Minutes) * 1.6).ToList();
        return sure.Count == 1 ? sure[0].Id : null;
    }

    /// <summary>The catalog tells some titles apart by a country or year after the name, such as "House of Cards (US)".</summary>
    private static string Name(string title) => Catalog.Plain(After().Replace(title, "").Replace("&", " and "));

    [GeneratedRegex(@"\s*\((?:[A-Z]{2,3}|\d{4})\)\s*$")]
    private static partial Regex After();

    // ---- What is kept ----

    private static string Key(RatedTitle t) =>
        Hash(string.Create(CultureInfo.InvariantCulture, $"{Name(t.Title)}|{t.Series}|{t.Year}|{t.Minutes}|{t.Seasons}"));
    private static string Hash(string what) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(what)))[..24];

    private List<Score>? Known(string key)
    {
        lock (_lock) return Book().TryGetValue(key, out var k) && k.Until > _time.GetUtcNow() ? k.Scores : null;
    }

    private Dictionary<string, Kept> Book()
    {
        if (_kept is not null) return _kept;
        try { _kept = JsonSerializer.Deserialize<Dictionary<string, Kept>>(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } // They are asked for again.
        _kept ??= [];
        foreach (var bad in _kept.Where(k => k.Value?.Scores is null).Select(k => k.Key).ToList()) _kept.Remove(bad);
        return _kept;
    }

    private void Keep(string key, Kept what)
    {
        lock (_lock)
        {
            var book = Book();
            book[key] = what;
            if (book.Count > Most) foreach (var old in book.OrderBy(k => k.Value.Until).Take(Most / 10).Select(k => k.Key).ToList()) book.Remove(old);
            if (_saving) return;
            _saving = true;
        }
        _ = Later();
        async Task Later() { await Task.Delay(2000).ConfigureAwait(false); Save(); }
    }

    /// <summary>Writes them down. Happens by itself shortly after new ones came.</summary>
    public void Save()
    {
        lock (_lock)
        {
            _saving = false;
            try
            {
                File.WriteAllText(file + ".new", JsonSerializer.Serialize(Book()));
                File.Move(file + ".new", file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // The next ones bring another try.
        }
    }
}
