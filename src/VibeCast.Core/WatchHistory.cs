using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>A film or a whole series that was watched in a streaming app. <paramref name="When"/> is in Unix seconds.</summary>
/// <param name="Id">Its number in that service. Of a series, that of the series or of an episode, whichever the service told.</param>
/// <param name="Estimated">The service gave only an order and no time, so it only says that it was seen before.</param>
/// <param name="Last">Of a series, the episode that was watched last, as the service names it.</param>
public sealed record WatchedTitle(string App, string Id, string Title, int? Year, bool Series, long When, bool Estimated, string? Last = null);

/// <summary>How far the list of what was watched has been read in a service, for one of its profiles. Times are in Unix milliseconds.</summary>
/// <param name="Last">The latest entry that is known. All that is older is known too, except for what is still being read.</param>
/// <param name="Next">The part that comes next, while older ones are still missing. 0 when all is read.</param>
/// <param name="Until">What is older than this was known before.</param>
/// <param name="Rest">Until then nothing is asked for, after <paramref name="Fails"/> failures in a row.</param>
/// <param name="Tried">When it last asked for what is new. <paramref name="Asked"/> is when it asked for anything.</param>
/// <param name="Read">How many entries were read so far, of <paramref name="Total"/>, which is 0 when the service does not say.</param>
public sealed record ReadPlace(long Last = 0, int Next = 0, long Until = 0, int Fails = 0, long Rest = 0, long Tried = 0, long Asked = 0, int Read = 0, int Total = 0);

/// <summary>
/// What was watched in the streaming apps, for suggestions: one entry for each film or series, and those that were finished stay. It is kept on this PC, for
/// each profile by itself, and nothing in it is sent anywhere, unless the person allows the assistant plugin to. What was watched in Plex is not in it, for its server is asked for that.
/// </summary>
public sealed partial class WatchHistory
{
    /// <summary>For each service.</summary>
    public const int Most = 2000;
    /// <summary>How many a page may tell at once.</summary>
    private const int MostTold = 500;

    private readonly Lock _gate = new();
    private string _file;
    private List<WatchedTitle> _titles;

    /// <summary>The latest first.</summary>
    public IReadOnlyList<WatchedTitle> Titles { get { lock (_gate) return _titles; } }
    public event Action? Changed;

    public WatchHistory(string file) => (_titles, _places) = (Load(_file = file), LoadPlaces(file));

    // ---- How far it was read ----

    /// <summary>By service and profile there. It lies beside the history, because each is only right with the other.</summary>
    private Dictionary<string, ReadPlace> _places;
    private static string PlacesOf(string file) => Path.ChangeExtension(file, ".read.json");
    private static Dictionary<string, ReadPlace> LoadPlaces(string file)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, ReadPlace?>>(File.ReadAllText(PlacesOf(file)))?.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    private void SavePlaces() => Write(PlacesOf(_file), _places);

    private static void Write<T>(string file, T what)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(what));
            File.Move(file + ".tmp", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* It is kept until VibeCast closes. */ }
    }

    /// <summary>Of a service whose list is still being read, how far that is. Null when all is read, or nothing yet.</summary>
    public ReadPlace? Reading(string app)
    {
        lock (_gate) return _places.Where(p => p.Key.StartsWith(app + "|", StringComparison.Ordinal)).Select(p => p.Value).OrderByDescending(p => p.Asked).FirstOrDefault() is { Next: > 0 } on ? on : null;
    }

    /// <summary>The same in words for the person, such as "Reading your Netflix watch history: 1,250 of 4,970". Null when nothing is being read.</summary>
    /// <param name="name">What the service is called.</param>
    /// <param name="now">In Unix milliseconds.</param>
    public string? ReadingWords(string app, string name, long now)
    {
        if (Reading(app) is not { } p) return null;
        var us = System.Globalization.CultureInfo.InvariantCulture;
        var far = p.Total > p.Read ? string.Create(us, $"{p.Read:N0} of {p.Total:N0}") : string.Create(us, $"{p.Read:N0} so far");
        var words = $"Reading your {name} watch history: {far}";
        return p.Rest > now ? $"{words}. It continues after {DateTimeOffset.FromUnixTimeMilliseconds(p.Rest).LocalDateTime.ToString("MMMM d, h tt", us)}." : $"{words}. It continues while {name} is open.";
    }

    /// <summary>
    /// A service's page wants to know how far it is ("seenat"), or tells it ("seenkeep"). Gives the answer to the first. Until 0.1.264 the page itself kept that,
    /// and then it comes with the question as "old". It only counts when what was read then is here as well.
    /// </summary>
    /// <param name="now">In Unix milliseconds.</param>
    public ReadPlace? Place(string app, JsonElement message, long now)
    {
        if (!Has(app) || message.ValueKind != JsonValueKind.Object || Text(message, "whose") is not { } whose || !Identity().IsMatch(whose)) return null;
        var key = app + "|" + whose;
        lock (_gate)
        {
            if (Text(message, "vibecast") == "seenkeep")
            {
                if (!message.TryGetProperty("place", out var p) || p.ValueKind != JsonValueKind.Object) return null;
                _places[key] = new(Time(p, "last"), Count(p, "next"), Time(p, "until"), Count(p, "fails"), Time(p, "rest"), Time(p, "tried"), Time(p, "asked"), Count(p, "read"), Count(p, "total"));
                SavePlaces();
                return null;
            }
            if (_places.TryGetValue(key, out var known)) return known;
            var place = new ReadPlace();
            if (message.TryGetProperty("old", out var old) && old.ValueKind == JsonValueKind.Object)
            {
                place = place with { Fails = Count(old, "fails"), Rest = Time(old, "rest") };
                // The oldest way read all of it at once, after which a service may have had enough. It gets two days of quiet.
                if (app == "netflix" && old.TryGetProperty("whole", out _)) place = place with { Rest = now + 2 * 86400000L };
                if (_titles.Any(t => t.App == app))
                {
                    place = place with { Last = Time(old, "last"), Tried = Time(old, "tried") };
                    if (old.TryGetProperty("back", out var back) && back.ValueKind == JsonValueKind.Object) place = place with { Next = Count(back, "next"), Until = Time(back, "until") };
                }
            }
            _places[key] = place;
            SavePlaces();
            return place;
        }
    }

    private static long Time(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d is > 0 and < 1e14 ? (long)d : 0;
    private static int Count(JsonElement e, string name) => (int)Math.Min(1_000_000, Time(e, name));

    // ---- What was watched ----

    /// <summary>Somebody else watches, whose history is in this file.</summary>
    public void Open(string file)
    {
        lock (_gate)
        {
            if (file == _file) return;
            (_titles, _places) = (Load(_file = file), LoadPlaces(file));
        }
        Changed?.Invoke();
    }

    private static List<WatchedTitle> Load(string file)
    {
        try { return Order(JsonSerializer.Deserialize<List<WatchedTitle?>>(File.ReadAllText(file))?.OfType<WatchedTitle>().Where(Valid) ?? []); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; /* Nothing kept yet. */ }
    }

    public void Add(WatchedTitle title) => Add([title]);

    /// <summary>Adds what is new. Of what is known already the latest time stays, and a real one is better than an estimated one.</summary>
    public void Add(IEnumerable<WatchedTitle> titles)
    {
        lock (_gate)
        {
            var all = _titles.ToList();
            var changed = false;
            foreach (var t in titles.Where(Valid))
            {
                var i = all.FindIndex(o => Same(o, t));
                if (i < 0) { all.Add(t); changed = true; continue; }
                var o = all[i];
                var newer = o.Estimated == t.Estimated ? t.When > o.When && !t.Estimated : o.Estimated;
                var now = (newer ? t : o) with { Year = t.Year ?? o.Year, Series = o.Series || t.Series, Last = newer ? t.Last : o.Last ?? (t.When == o.When ? t.Last : null) };
                if (now == o) continue;
                all[i] = now;
                changed = true;
            }
            if (!changed) return;
            Set(all);
        }
        Changed?.Invoke();
    }

    /// <summary>Drops everything of one service, after signing out of it.</summary>
    public void Forget(string app)
    {
        lock (_gate)
        {
            // It is read again after the next sign-in. A service that wanted its rest still gets it.
            foreach (var (key, p) in _places.Where(p => p.Key.StartsWith(app + "|", StringComparison.Ordinal)).ToList()) _places[key] = new(Fails: p.Fails, Rest: p.Rest);
            SavePlaces();
            if (_titles.All(t => t.App != app)) return;
            Set(_titles.Where(t => t.App != app));
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Takes in a message from a service's page: a "place" in a film, the "places" of what was begun, or "seen" with a list of what was watched. What it
    /// holds is checked, because any script on that page could have sent it.
    /// </summary>
    public void Take(string app, JsonElement message, long now)
    {
        if (!Has(app) || message.ValueKind != JsonValueKind.Object) return;
        switch (Text(message, "vibecast"))
        {
            // One that was only opened, and one that was found again without a time, says nothing yet.
            case "place" when Number(message, "at") >= 60 && !Flag(message, "quiet"): if (Read(app, message, now, now, false) is { } p) Add(p); break;
            case "places" or "seen" when message.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array:
                // Without a time each gets a day for its place in the list, which keeps the order.
                Add(list.EnumerateArray().Take(MostTold).Select((e, i) => Read(app, e, now, now - i * 86400L, true)).OfType<WatchedTitle>().ToList());
                break;
        }
    }

    /// <summary>Services with films and series. What is on YouTube, Twitch and Instagram says nothing about those.</summary>
    public static bool Has(string app) => app is "netflix" or "crunchyroll" or "disney" or "hulu" or "max" or "prime" or "appletv";

    private static bool Same(WatchedTitle a, WatchedTitle b) => a.App == b.App && (a.Id == b.Id || a.Series && b.Series && string.Equals(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));

    private static List<WatchedTitle> Order(IEnumerable<WatchedTitle> titles) => [.. titles.GroupBy(t => t.App).SelectMany(g => g.OrderByDescending(t => t.When).Take(Most)).OrderByDescending(t => t.When)];

    private void Set(IEnumerable<WatchedTitle> titles)
    {
        _titles = Order(titles);
        Write(_file, _titles);
    }

    private static WatchedTitle? Read(string app, JsonElement e, long now, long guess, bool estimated)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var when = (long)Number(e, "when");
        var known = when > 0 && when <= now;
        var year = (int)Math.Min(9999, Number(e, "year"));
        var t = new WatchedTitle(app, Text(e, "id") ?? "", Line(e, "title") ?? "",
            year is > 1880 and < 2200 ? year : null, Flag(e, "series"), known ? when : guess, !known && estimated, Flag(e, "series") ? Line(e, "last") : null);
        return Valid(t) ? t : null;
    }

    private static string? Line(JsonElement e, string name) => (Text(e, name) is { Length: > 200 } s ? s[..200] : Text(e, name))?.ReplaceLineEndings(" ").Trim() is { Length: > 0 } line ? line : null;

    private static bool Valid(WatchedTitle t) => t is { App: not null, Title.Length: > 0, Id: not null, When: > 0 } && Has(t.App) && Identity().IsMatch(t.Id);
    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static double Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d is >= 0 and < 1e11 ? d : 0;

    [GeneratedRegex(@"\A[A-Za-z0-9._:-]{1,120}\z")] private static partial Regex Identity();
}
