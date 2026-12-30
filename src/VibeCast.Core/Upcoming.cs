using System.Globalization;
using System.Net;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>An episode that is not out yet, as Plex's catalog online has it.</summary>
/// <param name="Day">When it comes out, such as "2027-01-09", as the country it is made in counts.</param>
public sealed record UpcomingEpisode(string Id, int Season, string SeasonTitle, int Number, string Title, string Day, string? Summary, string? Thumb);

/// <summary>
/// The episodes of a series that have a day on which they come out. Plex's catalog online is asked only about a series whose page is opened, and what it says is kept
/// on this PC for half a day. When it can't be asked, or wants to be left alone, there simply are none.
/// </summary>
public sealed class Upcoming(PlexOnline online, string file, TimeProvider? time = null)
{
    /// <summary>What an episode that is not out yet is among the types of Plex. It is no "episode", so nothing plays, counts or marks it.</summary>
    public const string Type = "upcoming";
    private const int Most = 400;
    private static readonly TimeSpan Fresh = TimeSpan.FromHours(12), Pause = TimeSpan.FromMinutes(30);
    private sealed record Kept(DateTimeOffset Until, List<UpcomingEpisode> Episodes);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly SemaphoreSlim _turn = new(1);
    private readonly Lock _lock = new();
    private Dictionary<string, Kept>? _kept;
    private DateTimeOffset _rest;

    /// <summary>Why the catalog could not be asked the last time.</summary>
    public string? Problem { get; private set; }
    /// <summary>The day it is here.</summary>
    public DateOnly Today => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    /// <summary>What is known of a series without asking anybody, also when that is a little old.</summary>
    /// <param name="guid">Its name in Plex, such as "plex://show/5d77…". One that Plex could not match has no days.</param>
    public IReadOnlyList<UpcomingEpisode> AtHand(string? guid)
    {
        if (PlexOnline.IdOf(guid) is not { } id) return [];
        lock (_lock) return Book().TryGetValue(id, out var k) ? k.Episodes : [];
    }

    /// <summary>The same, asked for when it is not known or old.</summary>
    public async Task<IReadOnlyList<UpcomingEpisode>> OfAsync(string? guid)
    {
        if (PlexOnline.IdOf(guid) is not { } id || Known(id)) return AtHand(guid);
        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Known(id) || _time.GetUtcNow() < _rest) return AtHand(guid);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            Keep(id, await online.UpcomingAsync(id, Today.AddDays(-1), limit.Token).ConfigureAwait(false));
            Problem = null;
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) { Keep(id, []); } // It doesn't have this one.
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            // Not asked again for any series until then.
            (_rest, Problem) = (_time.GetUtcNow() + Pause, e is HttpRequestException { StatusCode: { } code } ? $"it answered {(int)code}" : e.GetType().Name);
        }
        finally { _turn.Release(); }
        return AtHand(guid);
    }

    // ---- Among the episodes of the library ----

    /// <summary>The episodes of the library in their order, specials last, with those that are still to come in their places. One that is in the library already is never among them.</summary>
    /// <param name="show">Lends them its artwork.</param>
    public static List<PlexItem> Weave(IReadOnlyList<PlexItem> library, PlexItem? show, IEnumerable<UpcomingEpisode> coming, DateOnly today)
    {
        var there = library.Select(e => PlexOnline.IdOf(e.GuidUri)).OfType<string>().ToHashSet();
        var places = library.Select(e => (e.ParentIndex ?? 0, e.Index)).ToHashSet();
        // Libraries may count in another way than the catalog does.
        var named = library.Where(e => e.OriginallyAvailableAt is { Length: > 0 }).Select(e => (e.OriginallyAvailableAt, Catalog.Plain(e.Title))).ToHashSet();
        var titles = library.Where(e => e.ParentTitle is { Length: > 0 }).GroupBy(e => e.ParentIndex ?? 0).ToDictionary(g => g.Key, g => g.First().ParentTitle);
        var ghosts = from c in coming
            let day = DayOf(c.Day)
            where day >= today && !there.Contains(c.Id) && !named.Contains((c.Day, Catalog.Plain(c.Title))) && places.Add((c.Season, c.Number))
            select new PlexItem
            {
                Type = Type, RatingKey = "upcoming:" + c.Id, Title = c.Title.Length > 0 ? c.Title : $"Episode {c.Number}", Index = c.Number, ParentIndex = c.Season, Comes = day, Summary = c.Summary,
                ParentTitle = titles.GetValueOrDefault(c.Season) ?? c.SeasonTitle, GrandparentTitle = show?.Title, GrandparentRatingKey = show?.RatingKey,
                Thumb = PlexOnline.Picture(c.Thumb, 640, 360), Art = show?.Art,
            };
        return [.. library.Concat(ghosts).OrderBy(e => e.ParentIndex is 0 or null ? int.MaxValue : e.ParentIndex).ThenBy(e => e.Index ?? 0)];
    }

    public static DateOnly? DayOf(string? day) => DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>A day that is still to come in few words, such as "Tomorrow", "Friday" and "Sat, Jan 9".</summary>
    public static string Short(DateOnly day, DateOnly today) => (day.DayNumber - today.DayNumber) switch
    {
        <= 0 => "Today", 1 => "Tomorrow", < 7 => day.ToString("dddd", CultureInfo.CurrentCulture),
        > 300 => day.ToString("MMM d, yyyy", CultureInfo.CurrentCulture), _ => day.ToString("ddd, MMM d", CultureInfo.CurrentCulture),
    };

    /// <summary>The same as a sentence, such as "Comes out on Saturday, January 9".</summary>
    public static string Words(DateOnly day, DateOnly today) => (day.DayNumber - today.DayNumber) switch
    {
        <= 0 => "Comes out today", 1 => "Comes out tomorrow", < 7 => "Comes out on " + day.ToString("dddd", CultureInfo.CurrentCulture),
        > 300 => "Comes out on " + day.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture), _ => "Comes out on " + day.ToString("dddd, MMMM d", CultureInfo.CurrentCulture),
    };

    // ---- What is kept ----

    private bool Known(string id) { lock (_lock) return Book().TryGetValue(id, out var k) && k.Until > _time.GetUtcNow(); }

    private Dictionary<string, Kept> Book()
    {
        if (_kept is not null) return _kept;
        try { _kept = JsonSerializer.Deserialize<Dictionary<string, Kept>>(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } // It is asked for again.
        _kept ??= [];
        foreach (var bad in _kept.Where(k => k.Value?.Episodes is not { } all || all.Any(e => e is not { Id: not null, Title: not null })).Select(k => k.Key).ToList()) _kept.Remove(bad);
        return _kept;
    }

    private void Keep(string id, List<UpcomingEpisode> episodes)
    {
        lock (_lock)
        {
            var book = Book();
            book[id] = new(_time.GetUtcNow() + Fresh, episodes);
            if (book.Count > Most) foreach (var old in book.OrderBy(k => k.Value.Until).Take(Most / 10).Select(k => k.Key).ToList()) book.Remove(old);
            try
            {
                File.WriteAllText(file + ".new", JsonSerializer.Serialize(book));
                File.Move(file + ".new", file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // The next one brings another try.
        }
    }
}
