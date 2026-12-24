using System.Globalization;

namespace VibeCast.Core;

/// <summary>The kinds of channels, in the order of the guide.</summary>
public enum CableGroup { Films, Decades, Series, Marathons }

/// <summary>One channel of the cable TV. Its titles are films, or the series whose episodes it shows.</summary>
/// <param name="Id">Stays the same when the library grows, such as "films/comedy" or "show/plex://show/5d9c…".</param>
public sealed record CableChannel(string Id, int Number, string Name, CableGroup Group, IReadOnlyList<PlexItem> Titles)
{
    public bool OfFilms => Group is CableGroup.Films or CableGroup.Decades;
}

/// <summary>Something on a channel. Between End and Next is a short break.</summary>
public sealed record Airing(PlexItem Item, DateTime Start, DateTime Next)
{
    public DateTime End => Start.AddMilliseconds(Item.Duration);
    public bool IsOn(DateTime now) => now >= Start && now < Next;
    /// <summary>How far in it is at that moment, in milliseconds. 0 before it begins.</summary>
    public long At(DateTime now) => Math.Clamp((long)(now - Start).TotalMilliseconds, 0, Item.Duration);
}

/// <summary>
/// The channels and what is on them, made from a library. Nothing of it is kept: the same library and the same day always give the same
/// programmes, on every PC and after every start. A day only uses what was in the library when it began, so nothing new moves what is on already.
/// </summary>
public static class Cable
{
    /// <summary>Films a channel needs at least in a small library, where a day of it may repeat itself, and in any other.</summary>
    public const int FewestFilms = 5, EnoughFilms = 12;
    private const int SmallLibrary = 150;
    private const int FewestShows = 2, ShowsAtOnce = 8, MostMarathons = 40, LongShow = 26, ShortShow = 8;
    private const int DayMinutes = 24 * 60;
    /// <summary>When a day begins, at night in America.</summary>
    private static readonly DateTime Zero = new(2020, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private sealed record Kind(int Number, string Id, string Name, params string[] Genres);

    // The numbers are fixed, so a channel keeps its own when another one comes or goes.
    private static readonly Kind[] Films =
    [
        new(102, "action", "Action", "action"), new(103, "comedy", "Comedy", "comedy"), new(104, "drama", "Drama", "drama"),
        new(105, "scifi", "Science fiction", "science fiction", "sci-fi"), new(106, "thriller", "Thriller", "thriller", "suspense"),
        new(107, "adventure", "Adventure", "adventure"), new(108, "family", "Family", "family", "children", "kids"), new(109, "animation", "Animation", "animation", "anime"),
        new(110, "horror", "Horror", "horror"), new(111, "crime", "Crime", "crime"), new(112, "romance", "Romance", "romance"), new(113, "fantasy", "Fantasy", "fantasy"),
        new(114, "mystery", "Mystery", "mystery"), new(115, "documentary", "Documentaries", "documentary"), new(116, "history", "History and war", "history", "war", "biography"),
        new(117, "western", "Westerns", "western"), new(118, "music", "Music", "music"),
    ];
    private static readonly Kind[] Shows =
    [
        new(202, "comedy", "Comedy series", "comedy"), new(203, "drama", "Drama series", "drama"), new(204, "crime", "Crime series", "crime", "mystery"),
        new(205, "scifi", "Sci-fi series", "science fiction", "sci-fi", "fantasy"), new(206, "action", "Action series", "action", "adventure"),
        new(207, "animation", "Animated series", "animation", "anime"), new(208, "kids", "Kids", "children", "kids", "family"),
        new(209, "documentary", "Documentary series", "documentary", "history", "travel", "food"), new(210, "reality", "Reality", "reality", "game show", "home and garden"),
        new(211, "thriller", "Suspense series", "thriller", "suspense", "horror"),
    ];

    /// <summary>The number of the day in which that moment is.</summary>
    public static int DayOf(DateTime utc) => (int)Math.Floor((utc - Zero).TotalDays);
    public static DateTime StartOf(int day) => Zero.AddDays(day);

    /// <summary>The channels of a day, by their numbers. Films and shows are whole libraries, without episodes.</summary>
    public static IReadOnlyList<CableChannel> Channels(IReadOnlyList<PlexItem> films, IReadOnlyList<PlexItem> shows, int day)
    {
        films = Known([.. films.Where(Fits)], day);
        shows = Known([.. shows.Where(s => s.LeafCount is > 0)], day);
        var made = new List<CableChannel>();
        if (films.Count > 0) made.Add(new("films/all", 101, "Movies", CableGroup.Films, films));
        var least = films.Count < SmallLibrary ? FewestFilms : EnoughFilms;
        foreach (var k in Films)
            if (Of(films, k) is var some && some.Count >= least) made.Add(new($"films/{k.Id}", k.Number, k.Name, CableGroup.Films, some));
        foreach (var decade in films.Where(f => f.Year is >= 1920).GroupBy(f => f.Year!.Value / 10 * 10).Where(g => g.Count() >= least).OrderBy(g => g.Key))
            made.Add(new($"films/{decade.Key}s", 150 + (decade.Key - 1920) / 10, decade.Key < 2000 ? $"The {decade.Key % 100}s" : $"The {decade.Key}s", CableGroup.Decades, [.. decade]));

        if (shows.Count >= FewestShows) made.Add(new("series/all", 201, "Series", CableGroup.Series, AtOnce("series/all", shows, day)));
        foreach (var k in Shows)
            if (Of(shows, k) is { Count: >= FewestShows } some) made.Add(new($"series/{k.Id}", k.Number, k.Name, CableGroup.Series, AtOnce($"series/{k.Id}", some, day)));

        var enough = shows.Count(s => s.LeafCount >= LongShow) >= 5 ? LongShow : ShortShow;
        var marathons = shows.Where(s => s.LeafCount >= enough).OrderByDescending(s => s.LeafCount).ThenBy(Id, StringComparer.Ordinal).Take(MostMarathons)
            .OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenBy(Id, StringComparer.Ordinal);
        made.AddRange(marathons.Select((s, i) => new CableChannel("show/" + Id(s), 301 + i, s.Title, CableGroup.Marathons, [s])));
        return made;
    }

    private static List<PlexItem> Of(IReadOnlyList<PlexItem> items, Kind kind) =>
        [.. items.Where(i => i.Genres.Any(g => kind.Genres.Any(k => g.Contains(k, StringComparison.OrdinalIgnoreCase))))];

    /// <summary>What was there before the day began. All of it when everything is new.</summary>
    private static List<PlexItem> Known(List<PlexItem> items, int day)
    {
        var before = new DateTimeOffset(StartOf(day)).ToUnixTimeSeconds();
        var known = items.Where(i => i.AddedAt < before).ToList();
        return known.Count > 0 ? known : items;
    }

    /// <summary>A channel shows a few series at a time, others each week.</summary>
    private static List<PlexItem> AtOnce(string channel, List<PlexItem> shows, int day) =>
        [.. shows.OrderBy(s => Hash($"{channel}|{day / 7}|{Id(s)}")).Take(ShowsAtOnce)];
    private static List<PlexItem> AtOnce(string channel, IReadOnlyList<PlexItem> shows, int day) => AtOnce(channel, shows.ToList(), day);

    /// <summary>What a channel has on that day, from its beginning to its end without a gap. Empty when there is nothing to show.</summary>
    /// <param name="episodes">The episodes of each of its series, in their order. Not needed for films.</param>
    public static IReadOnlyList<Airing> Day(CableChannel channel, int day, Func<PlexItem, IReadOnlyList<PlexItem>>? episodes = null)
    {
        var items = channel.OfFilms ? OfFilms(channel, day) : OfShows(channel, day, episodes ?? (_ => []));
        if (items.Count == 0) return [];
        // What is left of the day is shared out between the breaks, to the second.
        var spare = (DayMinutes - items.Sum(Minutes)) * 60;
        var (at, given) = (StartOf(day), 0);
        var list = new List<Airing>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var until = (int)((long)spare * (i + 1) / items.Count);
            var next = at.AddMinutes(Minutes(items[i])).AddSeconds(until - given);
            list.Add(new(items[i], at, next));
            (at, given) = (next, until);
        }
        return list;
    }

    private static List<PlexItem> OfFilms(CableChannel channel, int day)
    {
        var films = channel.Titles.Where(Fits).ToList();
        if (films.Count == 0) return [];
        // The films go round in an order that is new each time. A day goes on about where the one before stopped.
        var perDay = Math.Max(1, (int)(DayMinutes / films.Average(Minutes)));
        var at = (long)day * perDay;
        var (round, place) = ((int)(at / films.Count), (int)(at % films.Count));
        var order = Order(round);
        var (list, used, left) = (new List<PlexItem>(), new HashSet<PlexItem>(), DayMinutes);
        var longest = films.Max(Minutes);
        while (left > 0)
        {
            if (used.Count == films.Count) { used.Clear(); if (films.Count > 1) used.Add(list[^1]); } // A small library starts over.
            if (left < longest * 3)
            {
                // The last ones are chosen so that they fill the day.
                var rest = order.Where(f => !used.Contains(f)).ToList();
                var last = Fill(rest, left);
                if (last.Count == 0 && used.Count > 1)
                {
                    used.Clear();
                    used.Add(list[^1]);
                    last = Fill([.. order.Where(f => !used.Contains(f))], left);
                }
                if (last.Count == 0) break;
                foreach (var f in last)
                {
                    list.Add(f);
                    used.Add(f);
                    left -= Minutes(f);
                }
                continue;
            }
            if (place == order.Count) (order, place) = (Order(++round), 0);
            var film = order[place++];
            if (!used.Add(film)) continue;
            list.Add(film);
            left -= Minutes(film);
        }
        return list;

        List<PlexItem> Order(int turn) => [.. films.OrderBy(f => Hash($"{channel.Id}|{turn}|{Id(f)}"))];
    }

    /// <summary>Up to three films that leave the least of that time.</summary>
    private static List<PlexItem> Fill(List<PlexItem> films, int minutes)
    {
        var sorted = films.OrderBy(Minutes).ThenBy(Id, StringComparer.Ordinal).ToList();
        var (chosen, best) = (new List<PlexItem>(), 0);
        Pairs(null);
        foreach (var first in films.Take(40)) if (best < minutes) Pairs(first);
        return chosen;

        void Pairs(PlexItem? first)
        {
            var before = first is null ? 0 : Minutes(first);
            void Try(int sum, params PlexItem?[] some) { if (sum <= minutes && sum > best) (chosen, best) = ([.. some.OfType<PlexItem>()], sum); }
            if (first is null) foreach (var f in sorted) Try(Minutes(f), f);
            for (int a = 0, b = sorted.Count - 1; a < b;)
            {
                if (sorted[a] == first) { a++; continue; }
                if (sorted[b] == first) { b--; continue; }
                var sum = before + Minutes(sorted[a]) + Minutes(sorted[b]);
                Try(sum, first, sorted[a], sorted[b]);
                if (sum > minutes) b--; else a++;
            }
        }
    }

    private static List<PlexItem> OfShows(CableChannel channel, int day, Func<PlexItem, IReadOnlyList<PlexItem>> episodes)
    {
        var shows = channel.Titles.Select(s => Known([.. episodes(s).Where(e => Fits(e) && e.ParentIndex is null or > 0)], day)).Where(e => e.Count > 0).ToList();
        if (shows.Count == 0) return [];
        // Each series has its block, one after the other, over and over. Short episodes come in pairs.
        var blocks = shows.Select(e => shows.Count > 1 && e.Average(Minutes) <= 40 ? 2 : 1).ToArray();
        var round = shows.Select((e, i) => blocks[i] * e.Average(Minutes)).Sum();
        var next = new int[shows.Count];
        for (var i = 0; i < next.Length; i++)
        {
            var perDay = Math.Max(1, (int)(DayMinutes / round * blocks[i]));
            next[i] = (int)((long)day * perDay % shows[i].Count); // A day goes on about where the one before stopped.
        }
        var (list, left) = (new List<PlexItem>(), DayMinutes);
        for (var show = 0; ; show = (show + 1) % shows.Count)
            for (var i = 0; i < blocks[show]; i++)
            {
                var episode = shows[show][next[show]];
                if (Minutes(episode) > left) return list;
                next[show] = (next[show] + 1) % shows[show].Count;
                list.Add(episode);
                left -= Minutes(episode);
            }
    }

    /// <summary>A file that is damaged can say that it is 15 hours long, and would fill a channel for most of the day. Hardly any film is longer than this.</summary>
    private const int LongestMinutes = 5 * 60;
    private static bool Fits(PlexItem i) => i.Duration > 0 && Minutes(i) <= LongestMinutes;
    private static int Minutes(PlexItem i) => (int)((i.Duration + 59_999) / 60_000);
    private static string Id(PlexItem i) => i.GuidUri ?? i.RatingKey;

    /// <summary>The same on every PC and in every run, unlike that of .NET.</summary>
    private static ulong Hash(string text)
    {
        var h = 14695981039346656037UL;
        foreach (var c in text) h = (h ^ c) * 1099511628211UL;
        h = (h ^ (h >> 33)) * 0xff51afd7ed558ccdUL;
        return h ^ (h >> 33);
    }

    /// <summary>The time left of something, such as "42 min left".</summary>
    public static string Left(TimeSpan t) => t.TotalMinutes < 1 ? "Ending now" : t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min left"
        : string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours} h {t.Minutes} min left");
}

/// <summary>The cable TV of a Plex server: reads the library once, and works out what is on when asked.</summary>
public sealed class CableGuide(PlexServer server)
{
    private static readonly TimeSpan Fresh = TimeSpan.FromHours(6);
    private readonly Dictionary<string, Task<IReadOnlyList<PlexItem>>> _episodes = [];
    private readonly Dictionary<(string Channel, int Day), Task<IReadOnlyList<Airing>>> _days = [];
    private readonly SemaphoreSlim _asks = new(4);
    private Task<(List<PlexItem> Films, List<PlexItem> Shows)>? _library;
    private DateTime _read;
    private (int Day, IReadOnlyList<CableChannel> Channels)? _channels;

    /// <summary>The channels of now. Call it and <see cref="On"/> from one thread.</summary>
    public async Task<IReadOnlyList<CableChannel>> Channels(DateTime utc)
    {
        if (_library is null || _library.IsFaulted || _library.IsCanceled || DateTime.UtcNow - _read > Fresh)
        {
            (_library, _read, _channels) = (server.GetWholeLibraryAsync(), DateTime.UtcNow, null);
            _days.Clear();
            _episodes.Clear();
        }
        var (films, shows) = await _library;
        var day = Cable.DayOf(utc);
        if (_channels is not { } known || known.Day != day) _channels = known = (day, Cable.Channels(films, shows, day));
        return known.Channels;
    }

    /// <summary>What a channel shows on a day.</summary>
    public Task<IReadOnlyList<Airing>> Day(CableChannel channel, int day)
    {
        if (_days.TryGetValue((channel.Id, day), out var known) && !known.IsFaulted && !known.IsCanceled) return known;
        foreach (var old in _days.Keys.Where(k => k.Day < day - 1).ToList()) _days.Remove(old);
        return _days[(channel.Id, day)] = Make();

        async Task<IReadOnlyList<Airing>> Make()
        {
            if (channel.OfFilms) return await Task.Run(() => Cable.Day(channel, day));
            var lists = await Task.WhenAll(channel.Titles.Select(Episodes));
            var by = channel.Titles.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => lists[x.i]);
            return await Task.Run(() => Cable.Day(channel, day, s => by[s]));
        }
    }

    /// <summary>What is on at that moment, and null for a channel without anything.</summary>
    public async Task<Airing?> On(CableChannel channel, DateTime utc) => (await Day(channel, Cable.DayOf(utc))).FirstOrDefault(a => a.IsOn(utc));

    /// <summary>Everything on a channel in that time.</summary>
    public async Task<List<Airing>> Between(CableChannel channel, DateTime from, DateTime to)
    {
        var all = new List<Airing>();
        for (var day = Cable.DayOf(from); day <= Cable.DayOf(to); day++) all.AddRange(await Day(channel, day));
        return [.. all.Where(a => a.Next > from && a.Start < to)];
    }

    private Task<IReadOnlyList<PlexItem>> Episodes(PlexItem show)
    {
        if (_episodes.TryGetValue(show.RatingKey, out var known) && !known.IsFaulted && !known.IsCanceled) return known;
        return _episodes[show.RatingKey] = Read();

        async Task<IReadOnlyList<PlexItem>> Read()
        {
            await _asks.WaitAsync();
            try { return await server.GetEpisodesForCableAsync(show.RatingKey); }
            finally { _asks.Release(); }
        }
    }
}
