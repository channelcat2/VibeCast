using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>A film or series as a streaming app describes it, to find the same one in Plex's catalog. 0 is what the app does not say.</summary>
/// <param name="Year">Of a film, when it came out. Of a series, the newest one, as Netflix has it.</param>
/// <param name="Minutes">How long the film is, or an episode of the series.</param>
/// <param name="Episodes">Of a series with one season. The apps do not say it for longer ones.</param>
public sealed record RatedTitle(string Title, bool Series, int Year, int Minutes, int Seasons, int Episodes = 0);

/// <summary>One title that Plex's catalog found for some words.</summary>
public sealed record TitleFound(string Id, string Title, bool Series, int Year, int Minutes, int Seasons, int Episodes = 0);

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
    private readonly Dictionary<string, DateTimeOffset> _later = []; // Titles that could not be asked for.
    private DateTimeOffset _rest;
    private int _failed; // How often in a row.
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
            lock (_lock) if (_time.GetUtcNow() < _rest || _later.TryGetValue(key, out var at) && _time.GetUtcNow() < at) return null;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var scores = (await ask(limit.Token).ConfigureAwait(false))?.Scores ?? [];
            // What is new changes quickly, and may get its first ratings any day.
            var now = _time.GetUtcNow();
            lock (_lock) { _failed = 0; _later.Remove(key); }
            Keep(key, new(now.AddDays(scores.Count == 0 ? 3 : year >= now.Year ? 2 : 14), scores));
            return scores;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            // No internet, or Plex wants a pause. Nobody waits for this, so there is time. A single title that Plex has trouble with holds up no other.
            var own = e is JsonException or HttpRequestException { StatusCode: { } and not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests) };
            lock (_lock)
            {
                if (own) _later[key] = _time.GetUtcNow().AddMinutes(10);
                if (++_failed > 2 || !own) (_rest, _failed) = (_time.GetUtcNow().AddMinutes(1), 0);
            }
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
        var kind = found.Where(f => f.Series == asked.Series && f.Year > 0).DistinctBy(f => f.Id).ToList();
        var same = kind.Where(f => Name(f.Title) == name).ToList();
        if (same.Count > 0) return asked.Series ? Series(asked, same) : Film(asked, same);
        // "Dr. Seuss' The Grinch" is "The Grinch" elsewhere. What is left of a name says less, so the year and the length have to be right as well.
        var bare = Bare(asked.Title);
        var close = kind.Where(f => (Bare(f.Title) is var other && (other == name || bare == Name(f.Title))) && f.Year == asked.Year && Long(f, asked, .04, 4)).ToList();
        if (close.Count > 0) return close.Count == 1 && (!asked.Series || asked.Seasons > 0 && close[0].Seasons == asked.Seasons) ? close[0].Id : null;
        return Longer(asked, kind);
    }

    /// <summary>
    /// "Rogue Heroes" is "SAS: Rogue Heroes" elsewhere: one of the two names has more words before it, or after it. That says less than the same name,
    /// so only one may come into question, and everything else that is known has to agree.
    /// </summary>
    private static string? Longer(RatedTitle asked, List<TitleFound> kind)
    {
        var name = Name(asked.Title);
        var after = kind.Where(f => After(f.Title) == name || After(asked.Title) == Name(f.Title)).ToList();
        var before = kind.Where(f => Before(f.Title) == name || Before(asked.Title) == Name(f.Title)).ToList();
        if (!asked.Series) return after.Concat(before).DistinctBy(f => f.Id).Where(f => f.Year == asked.Year && Long(f, asked, .04, 4)).ToList() is [var film] ? film.Id : null;
        // A series and its offshoots differ in what comes after the name, so there it takes the number of episodes too.
        var sure = before.Where(f => Fits(f, asked) && AsMany(f, asked) && f.Seasons == asked.Seasons && !Unlike(f, asked));
        // Without a length, a single word is too little to go by.
        var words = (After(asked.Title).Length > 0 ? asked.Title[Lead().Match(asked.Title).Length..] : asked.Title).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var likely = after.Where(f => Fits(f, asked) && asked.Seasons > 0 && f.Seasons - asked.Seasons is 0 or 1 && !Unlike(f, asked) && (words > 1 || Alike(f, asked)));
        return sure.Concat(likely).DistinctBy(f => f.Id).ToList() is [var series] ? series.Id : null;
    }

    /// <summary>What stands after the first part of a name, such as "Rogue Heroes" of "SAS: Rogue Heroes" and "SAS Rogue Heroes". Empty without one, and for a film about another.</summary>
    private static string After(string title) => Lead().Match(title) is { Success: true } m && !About().IsMatch(m.Value) ? Name(title[m.Length..]) : "";
    /// <summary>The name without what stands after a colon or dash.</summary>
    private static string Before(string title) => Lead().Match(title) is { Success: true } m && Colon().IsMatch(m.Value) && !About().IsMatch(title[m.Length..]) ? Name(Colon().Replace(m.Value, "")) : "";

    /// <summary>Up to a colon or dash, or a short word in capitals before others that are not.</summary>
    [GeneratedRegex(@"^(?:[^:\u2013\u2014]+?(?::|\s[-\u2013\u2014])\s+(?=\S)|[A-Z]{2,4}\s+(?=\S*[a-z]))")]
    private static partial Regex Lead();
    [GeneratedRegex(@"\s*[:\u2013\u2014-]\s*$")]
    private static partial Regex Colon();
    [GeneratedRegex(@"\b(?:making|behind|inside|untold|recap|special|trailer|aftershow|after\s?party|webisodes|shorts)\b", RegexOptions.IgnoreCase)]
    private static partial Regex About();

    /// <summary>Both say how long they are, and agree.</summary>
    private static bool Long(TitleFound f, RatedTitle asked, double share, int least) =>
        f.Minutes > 0 && asked.Minutes > 0 && Math.Abs(f.Minutes - asked.Minutes) <= Math.Max(least, asked.Minutes * share);

    private static string? Film(RatedTitle asked, List<TitleFound> same)
    {
        // The very year, unless it is far too long or short, such as a short film of the same name.
        var exact = same.Where(f => f.Year == asked.Year && (f.Minutes <= 0 || asked.Minutes <= 0 || Long(f, asked, .25, 15))).ToList();
        if (exact.Count == 1) return exact[0].Id;
        // Years differ by one between countries. Then, and among several, it has to be as long too.
        var close = (exact.Count > 1 ? exact : same.Where(f => Math.Abs(f.Year - asked.Year) == 1)).Where(f => Long(f, asked, .04, 4)).ToList();
        return close.Count == 1 ? close[0].Id : null;
    }

    /// <summary>Catalogs count an episode's length with or without the adverts.</summary>
    private static bool Alike(TitleFound f, RatedTitle asked) => f.Minutes > 0 && asked.Minutes > 0 && Math.Max(f.Minutes, asked.Minutes) <= Math.Min(f.Minutes, asked.Minutes) * 1.6;
    private static bool Unlike(TitleFound f, RatedTitle asked) => f.Minutes > 0 && asked.Minutes > 0 && !Alike(f, asked);
    private static bool AsMany(TitleFound f, RatedTitle asked) => asked.Episodes > 1 && f.Episodes == asked.Episodes;
    /// <summary>The catalog says when a series began. The newest year has to fit to that and to how many seasons there are.</summary>
    private static bool Fits(TitleFound f, RatedTitle asked) => f.Year <= asked.Year + 1
        && asked.Year - f.Year <= (f.Seasons == 1 ? AsMany(f, asked) ? 2 : 1 : f.Seasons > 0 ? f.Seasons * 3 : 30)
        && (asked.Seasons == 0 || f.Seasons == 0 || asked.Seasons <= f.Seasons + 1)
        // In its first year a season may still be coming out. Later it has about as many episodes, or it is another series.
        && (f.Year == asked.Year || f.Seasons != 1 || asked.Episodes == 0 || f.Episodes == 0 || Math.Abs(f.Episodes - asked.Episodes) <= Math.Max(2, asked.Episodes / 4));

    /// <summary>A single season with enough episodes, and in the right years, for the several that are asked for.</summary>
    private static bool OneLong(TitleFound f, RatedTitle asked) => f.Seasons == 1 && asked.Seasons > 1 && f.Episodes >= asked.Seasons * 10
        && f.Year <= asked.Year && asked.Year - f.Year <= asked.Seasons * 3 && !Unlike(f, asked);

    private static string? Series(RatedTitle asked, List<TitleFound> same)
    {
        // "Hunter X Hunter (2011)" says itself when it began, however the seasons are counted.
        if (Suffix().Match(asked.Title).Groups["year"] is { Success: true } began && same.Where(f => f.Year == int.Parse(began.ValueSpan, CultureInfo.InvariantCulture)).ToList() is { Count: > 0 } then)
            return then.Count == 1 && !Unlike(then[0], asked) ? then[0].Id : null;
        var fits = same.Where(f => Fits(f, asked)).ToList();
        // Anime often is one long season there, and several here.
        if (same.Count == 1) return fits.Count == 1 || OneLong(same[0], asked) ? same[0].Id : null;
        // Both may say which country's it is, such as "(U.S.)" and "(US)".
        var land = Country(asked.Title);
        if (land.Length > 0 && fits.Where(f => Country(f.Title) == land && !Unlike(f, asked)).ToList() is [var there]) return there.Id;
        // The years rule all others of that name out, such as an old "Lupin" with a single season. Netflix often does not say how long an episode is.
        // Then none of the others may be a long season there that is several here.
        if (land.Length == 0 && fits is [var only] && !Unlike(only, asked) && !same.Any(f => f != only && OneLong(f, asked)) && (asked.Seasons > 1 ? only.Seasons - asked.Seasons is >= -1 and <= 2
            : asked.Seasons == 1 && (only.Year == asked.Year || Alike(only, asked) || AsMany(only, asked)))) return only.Id;
        // Several have this name, such as a series and its remake. The number of episodes tells them apart best.
        var counted = fits.Where(f => AsMany(f, asked) && f.Seasons == asked.Seasons && !Unlike(f, asked)).ToList();
        if (counted.Count > 0) return counted.Count == 1 ? counted[0].Id : null;
        // Otherwise only one that agrees in everything will do.
        var sure = fits.Where(f => asked.Seasons > 0 && f.Seasons == asked.Seasons && Alike(f, asked)).ToList();
        if (sure.Count > 0) return sure.Count == 1 ? sure[0].Id : null;
        // The catalog counts seasons that are only announced.
        var alike = fits.Where(f => !Unlike(f, asked)).ToList();
        return alike.Count == 1 && Alike(alike[0], asked) && asked.Seasons > 0 && alike[0].Seasons - asked.Seasons is 1 or 2 ? alike[0].Id : null;
    }

    /// <summary>The name without whoever stands before it, such as "Tyler Perry's". Empty when nobody does.</summary>
    private static string Bare(string title) => Whose().Match(title) is { Success: true } m ? Name(title[m.Length..]) : "";

    [GeneratedRegex(@"^(?:[^\s:]+\s+){0,3}[^\s:]+(?:['\u2019]s|s['\u2019])\s+(?=\S)")]
    private static partial Regex Whose();

    /// <summary>The catalog tells some titles apart by a country or year after the name, such as "House of Cards (US)".</summary>
    private static string Name(string title) => Catalog.Plain(Suffix().Replace(title, "").Replace("&", " and "));

    /// <summary>The country after the name, such as "US" for "(US)" and "(U.S.)". Empty without one.</summary>
    private static string Country(string title) => Suffix().Match(title).Groups["land"].Value.Replace(".", "");

    [GeneratedRegex(@"\s*\((?:(?<land>[A-Z]{2,3}|(?:[A-Z]\.){2,3})|(?<year>\d{4}))\)\s*$")]
    private static partial Regex Suffix();

    // ---- What is kept ----

    /// <summary>The number at the beginning goes up when titles are picked in another way, or what was found to have none stays so for days.</summary>
    private static string Key(RatedTitle t) =>
        Hash(string.Create(CultureInfo.InvariantCulture, $"3|{Name(t.Title)}|{t.Series}|{t.Year}|{t.Minutes}|{t.Seasons}|{t.Episodes}"));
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
