using System.Globalization;

namespace VibeCast.Core;

/// <summary>The kinds of channels, in the order of the guide.</summary>
public enum CableGroup { Films, Decades, Series, Marathons }

/// <summary>One channel of the cable TV. Its titles are films, or the series whose episodes it shows, or both.</summary>
/// <param name="Id">Stays the same when the library grows, such as "films/comedy" or "show/plex://show/5d9c…".</param>
public sealed record CableChannel(string Id, int Number, string Name, CableGroup Group, IReadOnlyList<PlexItem> Titles)
{
    public bool OfFilms => Titles.All(t => t.Type != "show");
    public CableCrowd Crowd { get; init; }
    /// <summary>Its color as 0xRRGGBB, or null for that of its provider.</summary>
    public uint? Color { get; init; }
    /// <summary>What it is called in the titles of recorded commercials.</summary>
    public string? Says { get; init; }
    /// <summary>The years its commercials are from. Null goes by the programme.</summary>
    public (int From, int To)? Era { get; init; }
    /// <summary>With commercials like real TV, programmes begin at these minutes.</summary>
    public int Grid { get; init; } = 30;
    /// <summary>After a film the next programme does not wait for the half hour, as on many cable channels.</summary>
    public bool Loose { get; init; }
    /// <summary>How many minutes after 6 its day begins.</summary>
    public int Shift { get; init; }
    /// <summary>Nothing interrupts a programme.</summary>
    public bool Whole { get; init; }
    /// <summary>One series from its first episode to its last, and nothing left out when a day ends.</summary>
    public bool InOrder { get; init; }
    /// <summary>What it has at which time of the day. Without any it always has all its titles.</summary>
    internal IReadOnlyList<CableBlock> Blocks { get; init; } = [];
}

/// <summary>A part of a channel's day, in minutes since the day began.</summary>
internal sealed record CableBlock(string Id, int From, CableDays Days, bool Weekly, IReadOnlyList<PlexItem> Titles);

/// <summary>A break inside a programme: after so much of it, and how long, in milliseconds.</summary>
public readonly record struct CableBreak(long At, long Length);

/// <summary>Something on a channel. From End to Next there is a break too.</summary>
public sealed record Airing(PlexItem Item, DateTime Start, DateTime Next)
{
    /// <summary>In their order. What comes after the programme is not one of them.</summary>
    public IReadOnlyList<CableBreak> Breaks { get; init; } = [];
    public DateTime End => Start.AddMilliseconds(Item.Duration + Breaks.Sum(b => b.Length));
    public bool IsOn(DateTime now) => now >= Start && now < Next;

    /// <summary>How far in it is at that moment, in milliseconds. 0 before it begins, and the same during a break.</summary>
    public long At(DateTime now)
    {
        var at = (long)(now - Start).TotalMilliseconds;
        foreach (var b in Breaks)
        {
            if (at <= b.At) break;
            at = Math.Max(b.At, at - b.Length);
        }
        return Math.Clamp(at, 0, Item.Duration);
    }

    /// <summary>When that place of it is on. For the place of a break, when the break is over.</summary>
    public DateTime When(long at) => Start.AddMilliseconds(at + Breaks.Where(b => b.At <= at).Sum(b => b.Length));

    /// <summary>When its picture is there: that moment itself, or when the break in which that is ends, or its beginning.</summary>
    public DateTime Resumes(DateTime now)
    {
        if (now < Start) return Start;
        foreach (var b in Breaks)
            if (When(b.At) is var over && now < over) return now >= over.AddMilliseconds(-b.Length) ? over : now;
        return now;
    }

    /// <summary>The same with its breaks at chapters, where a film has a natural place for one. A break only moves a little, so that nothing else does.</summary>
    public Airing Fitted(IReadOnlyList<long> chapters)
    {
        if (Breaks.Count == 0 || chapters.Count == 0) return this;
        var part = Item.Duration / (Breaks.Count + 1);
        var (moved, last) = (new List<CableBreak>(), 0L);
        foreach (var b in Breaks)
        {
            var near = chapters.Where(c => Math.Abs(c - b.At) < part * 0.45 && c > last + 60_000 && c < Item.Duration - 60_000).OrderBy(c => Math.Abs(c - b.At)).ThenBy(c => c).ToList();
            var at = near.Count > 0 ? near[0] : Math.Max(b.At, last + 60_000);
            moved.Add(b with { At = at });
            last = at;
        }
        return this with { Breaks = moved };
    }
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
    private const int FewestShows = 2, ShowsAtOnce = 7, MostMarathons = 40, LongShow = 26, ShortShow = 8;
    /// <summary>A day begins at 6 in the morning here. Kids' programmes in the morning and films in the evening need the clock of the place.</summary>
    private static readonly DateTime Zero = new(2020, 1, 1, 6, 0, 0, DateTimeKind.Unspecified);
    private const DayOfWeek FirstDay = DayOfWeek.Wednesday;
    /// <summary>So long, in days, the schedule of a channel stays as it is. Then other series take turns.</summary>
    private const int Season = 13 * 7;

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
    public static int DayOf(DateTime utc) => (int)Math.Floor((TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.Local) - Zero).TotalDays);
    public static DateTime StartOf(int day)
    {
        var local = Zero.AddDays(day);
        return TimeZoneInfo.ConvertTimeToUtc(TimeZoneInfo.Local.IsInvalidTime(local) ? local.AddHours(1) : local, TimeZoneInfo.Local);
    }
    /// <summary>The same for a channel, whose day may begin a little later than that of the others.</summary>
    public static int DayOf(CableChannel channel, DateTime utc) => DayOf(utc.AddMinutes(-channel.Shift));
    public static DateTime StartOf(CableChannel channel, int day) => StartOf(day).AddMinutes(channel.Shift);

    /// <summary>The channels of a day, by their numbers. Films and shows are whole libraries, without episodes.</summary>
    public static IReadOnlyList<CableChannel> Channels(IReadOnlyList<PlexItem> films, IReadOnlyList<PlexItem> shows, int day, string? provider = null)
    {
        films = Known([.. films.Where(Fits)], day);
        shows = Known([.. shows.Where(s => s.LeafCount is > 0)], day);
        var who = CableProvider.Of(provider);
        if (CableStations.Of(who.Id) is { Count: > 0 } stations) return [.. stations.Select(s => Of(s, films, shows, who)).OfType<CableChannel>().OrderBy(c => c.Number)];
        if (who.Id == "boxset")
            return [.. shows.OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenBy(Id, StringComparer.Ordinal).Select((s, i) => Whole(s, 1 + i))];
        var made = new List<CableChannel>();
        var only = who.Id == "cinema";
        if (films.Count > 0) made.Add(new("films/all", 101, "Movies", CableGroup.Films, films));
        var least = films.Count < SmallLibrary ? FewestFilms : EnoughFilms;
        foreach (var k in Films)
            if (Of(films, k) is var some && some.Count >= least) made.Add(new($"films/{k.Id}", k.Number, k.Name, CableGroup.Films, some));
        foreach (var decade in films.Where(f => f.Year is >= 1920).GroupBy(f => f.Year!.Value / 10 * 10).Where(g => g.Count() >= least).OrderBy(g => g.Key))
            made.Add(new($"films/{decade.Key}s", 150 + (decade.Key - 1920) / 10, decade.Key < 2000 ? $"The {decade.Key % 100}s" : $"The {decade.Key}s", CableGroup.Decades, [.. decade]));
        for (var i = 0; i < made.Count; i++) made[i] = Paced(made[i]) with { Whole = only, Era = Decade(made[i]), Crowd = CrowdOf(made[i].Id), Blocks = made[i].Id == "films/all" ? Around(made[i]) : [] };
        if (only) return made;

        if (shows.Count >= FewestShows) made.Add(Paced(new("series/all", 201, "Series", CableGroup.Series, AtOnce("series/all", shows, day))));
        foreach (var k in Shows)
            if (Of(shows, k) is { Count: >= FewestShows } some) made.Add(Paced(new($"series/{k.Id}", k.Number, k.Name, CableGroup.Series, AtOnce($"series/{k.Id}", some, day))) with { Crowd = CrowdOf($"series/{k.Id}") });

        var enough = shows.Count(s => s.LeafCount >= LongShow) >= 5 ? LongShow : ShortShow;
        var marathons = shows.Where(s => s.LeafCount >= enough).OrderByDescending(s => s.LeafCount).ThenBy(Id, StringComparer.Ordinal).Take(MostMarathons)
            .OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).ThenBy(Id, StringComparer.Ordinal);
        made.AddRange(marathons.Select((s, i) => Whole(s, 301 + i)));
        return made;
    }

    private static CableChannel Whole(PlexItem show, int number) =>
        new("show/" + Id(show), number, show.Title, CableGroup.Marathons, [show]) { InOrder = true, Grid = 5, Shift = 0, Crowd = show.ContentRating is "TV-Y" or "TV-Y7" or "TV-Y7-FV" or "TV-G" ? CableCrowd.Kids : show.ContentRating == "TV-MA" ? CableCrowd.Late : CableCrowd.Everybody };

    /// <summary>A beat of its own, so that not everything begins at the same moment on every channel.</summary>
    private static CableChannel Paced(CableChannel c) => c with { Grid = 5, Shift = (int)(Hash(c.Id + "|shift") % 12) * 5 };
    private static CableCrowd CrowdOf(string id) => id[(id.IndexOf('/') + 1)..] switch { "kids" or "family" or "animation" => CableCrowd.Kids, "horror" or "thriller" => CableCrowd.Late, _ => CableCrowd.Everybody };
    private static (int, int)? Decade(CableChannel c) => c.Group == CableGroup.Decades && c.Titles.Count > 0 ? (c.Titles[0].Year!.Value / 10 * 10, c.Titles[0].Year!.Value / 10 * 10 + 9) : null;

    /// <summary>The channel of all films has them as the day goes: for the family in the morning, the best in the evening, and frightening ones at night.</summary>
    private static List<CableBlock> Around(CableChannel c)
    {
        bool Of(PlexItem i, params string[] genres) => i.Genres.Any(g => genres.Any(w => g.Contains(w, StringComparison.OrdinalIgnoreCase)));
        List<CableBlock> all =
        [
            new("morning", 0, CableDays.All, false, [.. c.Titles.Where(i => i.ContentRating is not ("R" or "NC-17") && Of(i, "family", "animation", "adventure"))]), new("day", 6 * 60, CableDays.All, false, c.Titles),
            new("evening", 14 * 60, CableDays.All, false, Better(c.Titles)), new("night", 18 * 60, CableDays.All, false, [.. c.Titles.Where(i => Of(i, "horror", "thriller", "crime", "mystery"))]),
        ];
        return all.TrueForAll(b => b.Titles.Count >= 3 * FewestFilms || b.Titles == c.Titles) ? all : [];
    }

    /// <summary>The better half, by what people think of them.</summary>
    private static List<PlexItem> Better(IReadOnlyList<PlexItem> titles) =>
        [.. titles.OrderByDescending(t => t.AudienceRating ?? t.Rating ?? 0).ThenBy(Id, StringComparer.Ordinal).Take(Math.Max(Math.Min(FewestFilms, titles.Count), titles.Count / 2))];

    private static CableChannel? Of(CableStation s, IReadOnlyList<PlexItem> films, IReadOnlyList<PlexItem> shows, CableProvider who)
    {
        List<PlexItem> Some(Func<PlexItem, bool> pick) => [.. shows.Where(pick), .. films.Where(pick)];
        bool Enough(List<PlexItem> some) => some.Any(i => i.Type == "show" && i.LeafCount >= ShortShow) || some.Count(i => i.Type != "show") >= FewestFilms;
        var main = Some(s.Main);
        if (!Enough(main) || main.Count == 1) return null; // One series all day is what Box Set is for.
        // Of the lines that begin at one time the one for fewer days counts. See Now.
        var blocks = s.Lines.Select((l, i) => (Line: l, Titles: Some(l.Pick), Index: i)).Select(l => new CableBlock($"{l.Index}", Moved(l.Line.From), l.Line.Days, l.Line.Weekly,
            !Enough(l.Titles) ? main : l.Line.Best && l.Titles.All(t => t.Type != "show") ? Better(l.Titles) : l.Titles)).ToList();
        // Networks agree on 6 in the morning and 8 in the evening. The rest of the day each has at its own times.
        int Moved(double from) => (int)((from - 6) * 60) + (from is 6 or 20 || s.Crowd == CableCrowd.Kids ? 0 : (int)(Hash($"{who.Id}/{s.Id}|{from}") % 5 - 2) * 30);
        var all = blocks.SelectMany(b => b.Titles).Concat(main).Distinct().ToList();
        return new($"{who.Id}/{s.Id}", s.Number, s.Name, main.Any(i => i.Type == "show") ? CableGroup.Series : CableGroup.Films, all)
        {
            Crowd = s.Crowd, Color = s.Color, Says = s.Says, Era = who.Era, Grid = s.Grid, Shift = s.Shift, Whole = s.Whole, Loose = s.Number is not (2 or 4 or 5 or 7 or 202 or 204 or 205 or 207), Blocks = blocks.Count > 0 ? blocks : [new("all", 0, CableDays.All, false, main)],
        };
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

    // ---- A day ----

    /// <summary>What a channel has on that day. Empty when there is nothing to show.</summary>
    /// <param name="episodes">The episodes of each of its series, in their order. Not needed for films.</param>
    public static IReadOnlyList<Airing> Day(CableChannel channel, int day, Func<PlexItem, IReadOnlyList<PlexItem>>? episodes = null, CableBreaks breaks = CableBreaks.Off)
    {
        var known = new Dictionary<PlexItem, IReadOnlyList<PlexItem>>();
        IReadOnlyList<PlexItem> Of(PlexItem show) => known.TryGetValue(show, out var k) ? k : known[show] = Known([.. (episodes?.Invoke(show) ?? []).Where(e => Fits(e) && e.ParentIndex is null or > 0)], day);
        var (start, end) = (StartOf(channel, day), StartOf(channel, day + 1));
        if (channel.InOrder) return Through(channel, start, end, Of(channel.Titles[0]), breaks);

        // Which episode is next follows from how often its series was on since the season began. So nothing has to be remembered.
        var season = (int)Math.Floor((day + 2) / (double)Season);
        var first = season * Season - 2; // A Monday.
        var shown = new Dictionary<PlexItem, int>();
        if (!channel.OfFilms)
            foreach (var kind in Enumerable.Range(0, 7))
            {
                var times = Enumerable.Range(first, day - first).Count(d => (int)WeekDay(d) == kind);
                if (times == 0) continue;
                foreach (var g in Plan(channel, first + Enumerable.Range(0, 7).First(d => (int)WeekDay(first + d) == kind), season, 24 * 3600, Of, null, breaks).Where(i => i.Of is not null).GroupBy(i => i.Of!))
                    shown[g.Key] = shown.GetValueOrDefault(g.Key) + times * g.Count();
            }
        int Next(PlexItem show) => Begins(Of(show), Hash($"{channel.Id}|{season}|{Id(show)}")) + shown.GetValueOrDefault(show);

        var length = (int)(end - start).TotalSeconds;
        var items = Plan(channel, day, season, length, Of, Next, breaks).Select(i => (i.Item, Slot: Slot(channel, i.Item, breaks))).ToList();
        if (items.Count == 0) return [];
        // What is left of the day goes to the breaks. With commercials only to the last ones, so that the others begin when they should.
        var spare = length - items.Sum(i => i.Slot);
        var takes = breaks == CableBreaks.Off ? items.Count : Math.Min(items.Count, Math.Max(2, spare / 240));
        var list = new List<Airing>(items.Count);
        var at = start;
        for (var i = 0; i < items.Count; i++)
        {
            var n = i - (items.Count - takes);
            var more = n < 0 ? 0 : (int)((long)spare * (n + 1) / takes - (long)spare * n / takes);
            list.Add(Aired(channel, items[i].Item, at, items[i].Slot + more, breaks));
            at = list[^1].Next;
        }
        return list;
    }

    private static DayOfWeek WeekDay(int day) => (DayOfWeek)((((int)FirstDay + day) % 7 + 7) % 7);

    /// <summary>Somewhere in the series, at the beginning of one of its seasons.</summary>
    private static int Begins(IReadOnlyList<PlexItem> episodes, ulong hash)
    {
        if (episodes.Count == 0) return 0;
        var at = (int)(hash % (ulong)episodes.Count);
        while (at > 0 && episodes[at - 1].ParentIndex == episodes[at].ParentIndex) at--;
        return at;
    }

    /// <summary>One series over and over, as if it had never stopped.</summary>
    private static List<Airing> Through(CableChannel channel, DateTime start, DateTime end, IReadOnlyList<PlexItem> episodes, CableBreaks breaks)
    {
        if (episodes.Count == 0) return [];
        var slots = episodes.Select(e => (long)Slot(channel, e, breaks)).ToArray();
        var round = slots.Sum();
        // Each year begins anew, so that an episode that is added moves less. Not every channel is at the same place.
        var from = new DateTime(start.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(-(long)(Hash(channel.Id) % (ulong)round) / 300 * 300);
        var into = (long)(start - from).TotalSeconds;
        var (at, i) = (from.AddSeconds(into / round * round), 0);
        while (at.AddSeconds(slots[i]) <= start) { at = at.AddSeconds(slots[i]); i = (i + 1) % slots.Length; }
        var list = new List<Airing>();
        // Also what is on already when the day begins, and what goes on when it ends.
        for (; at < end; i = (i + 1) % slots.Length)
        {
            list.Add(Aired(channel, episodes[i], at, (int)slots[i], breaks));
            at = list[^1].Next;
        }
        return list;
    }

    /// <summary>How long a title takes on a channel, with everything between it and the next one, in seconds.</summary>
    private static int Slot(CableChannel channel, PlexItem item, CableBreaks breaks)
    {
        var length = (int)((item.Duration + 999) / 1000);
        static int Up(int seconds, int minutes) => (seconds + minutes * 60 - 1) / (minutes * 60) * (minutes * 60);
        if (breaks == CableBreaks.Off) return length + 12 + (int)(Hash(channel.Id + "|" + item.RatingKey) % 5) * 7;
        if (channel.Whole) return Up(length + 120, 5);
        return breaks == CableBreaks.Short ? Up(length + 60 + length / 14, 5) : Up(length + Math.Max(120, length / 8), channel.Loose && item.Type == "movie" ? Math.Min(channel.Grid, 5) : channel.Grid);
    }

    private static Airing Aired(CableChannel channel, PlexItem item, DateTime at, int slot, CableBreaks breaks)
    {
        var made = new Airing(item, at, at.AddSeconds(slot));
        if (breaks == CableBreaks.Off || channel.Whole) return made;
        var left = slot * 1000L - item.Duration;
        // The last one of them comes after the programme. Nobody wants to be interrupted every few minutes.
        var all = (int)Math.Clamp(Math.Round(left / (breaks == CableBreaks.Real ? 165_000.0 : 90_000.0)), 1, Math.Max(1, item.Duration / 420_000));
        var each = left / all / 1000 * 1000;
        return made with { Breaks = [.. Enumerable.Range(1, all - 1).Select(i => new CableBreak(item.Duration * i / all, each))] };
    }

    /// <summary>The series that a line has in this season on such a day.</summary>
    private static IEnumerable<PlexItem> Chosen(CableChannel channel, CableBlock block, int season, string kind) =>
        block.Titles.Where(t => t.Type == "show" && t.LeafCount is > 0).OrderBy(t => Hash($"{channel.Id}|{block.Id}|{season}|{kind}|{Id(t)}")).Take(block.Weekly ? 4 : ShowsAtOnce);

    /// <summary>The series whose episodes are needed for a day of a channel. A network may have hundreds, and only a few of them are on in a season.</summary>
    public static IReadOnlyList<PlexItem> Cast(CableChannel channel, int day)
    {
        if (channel.Blocks.Count == 0) return [.. channel.Titles.Where(t => t.Type == "show")];
        var season = (int)Math.Floor((day + 2) / (double)Season);
        return [.. channel.Blocks.SelectMany(b => (b.Weekly ? Enum.GetNames<DayOfWeek>() : [nameof(CableDays.Weekdays), nameof(CableDays.Saturday), nameof(CableDays.Sunday)]).SelectMany(k => Chosen(channel, b, season, k))).Distinct()];
    }

    /// <summary>What is on during a day, one after the other, without the times.</summary>
    /// <param name="next">Which episode of a series is next. Null to only count how often each is on: then all its episodes are as long as most are.</param>
    private static List<(PlexItem Item, PlexItem? Of)> Plan(CableChannel channel, int day, int season, int length, Func<PlexItem, IReadOnlyList<PlexItem>> episodes, Func<PlexItem, int>? next, CableBreaks breaks)
    {
        var week = WeekDay(day);
        var today = week switch { DayOfWeek.Saturday => CableDays.Saturday, DayOfWeek.Sunday => CableDays.Sunday, _ => CableDays.Weekdays };
        IReadOnlyList<CableBlock> all = channel.Blocks.Count > 0 ? channel.Blocks : [new("all", 0, CableDays.All, false, channel.Titles)];
        // A line for a certain day goes before the one of every day, until the next line of every day begins.
        var blocks = all.Where(b => b.Days.HasFlag(today)).GroupBy(b => b.From).Select(g => g.OrderBy(b => System.Numerics.BitOperations.PopCount((uint)b.Days)).First()).OrderBy(b => b.From).ToList();
        if (blocks.Count == 0) return [];
        var (list, used, taken, at) = (new List<(PlexItem Item, PlexItem? Of)>(), new HashSet<PlexItem>(), new Dictionary<PlexItem, int>(), 0);
        int Long(PlexItem i) => Slot(channel, i, breaks);
        PlexItem? Episode(PlexItem show, int ahead = 0)
        {
            var some = episodes(show);
            if (some.Count == 0) return null;
            return next is null ? some.OrderBy(e => e.Duration).ThenBy(e => e.RatingKey, StringComparer.Ordinal).ElementAt(some.Count / 2) : some[(next(show) + taken.GetValueOrDefault(show) + ahead) % some.Count];
        }
        void Add(PlexItem item, PlexItem? of)
        {
            list.Add((item, of));
            if (of is null) used.Add(item); else taken[of] = taken.GetValueOrDefault(of) + 1;
            at += Long(item);
        }

        for (var b = 0; b < blocks.Count; b++)
        {
            var (block, last) = (blocks[b], b == blocks.Count - 1);
            var until = last ? length : Math.Min(length, blocks[b + 1].From * 60);
            var kind = block.Weekly ? week.ToString() : today.ToString();
            var shows = Chosen(channel, block, season, kind).Where(t => episodes(t).Count > 0).ToList();
            var films = new Reel(block.Titles.Where(t => t.Type != "show" && Fits(t)).ToList(), $"{channel.Id}|{block.Id}", day, until - at, Long);
            if (shows.Count == 0 && films.Count == 0) continue;
            var turn = 0;
            while (at < until)
            {
                var left = until - at;
                films.Last = list.Count > 0 ? list[^1].Item : null;
                // Films and series take turns where a channel has both.
                var film = films.Count > 0 && (shows.Count == 0 || turn % (shows.Count + 1) == shows.Count) ? films.Next(used) : null;
                var show = film is null && shows.Count > 0 ? shows[turn % (shows.Count + (films.Count > 0 ? 1 : 0)) % shows.Count] : null;
                turn++;
                var item = film ?? (show is null ? null : Episode(show));
                if (item is null) break;
                if (Long(item) > left || last && left < 3 * Long(item) && film is not null)
                {
                    // Not much is left until the next line. What fits best goes there.
                    List<(PlexItem Item, PlexItem? Of)> some = [.. shows.Select(s => (Episode(s)!, (PlexItem?)s)), .. films.Rest(used).Select(f => (f, (PlexItem?)null))];
                    var fit = Fill([.. some.Select(s => s.Item).Distinct()], left, Long);
                    if (last && left - fit.Sum(Long) > 900 && films.Count > 0)
                    {
                        // Rather a film for the second time that day than a long wait.
                        some.AddRange(films.All.Where(f => f != films.Last).Select(f => (f, (PlexItem?)null)));
                        fit = Fill([.. some.Select(s => s.Item).Distinct()], left, Long);
                    }
                    if (fit.Count > 0) { foreach (var f in fit) Add(f, some.First(s => s.Item == f).Of); continue; }
                    if (last || left < 1200) break;
                }
                Add(item, show);
                // Short episodes come in pairs, except where a network has its evening.
                if (show is not null && shows.Count > 1 && !block.Weekly && item.Duration <= 40 * 60_000 && Hash($"{channel.Id}|{Id(show)}|pair") % 3 > 0 && Episode(show) is { } second && at + Long(second) <= until) Add(second, show);
            }
        }
        while (at > length && list.Count > 1) { at -= Long(list[^1].Item); list.RemoveAt(list.Count - 1); }
        return at <= length ? list : [];
    }

    /// <summary>The films of a part of the day. They go round in an order that is new each time, and a day goes on about where the one before stopped.</summary>
    private sealed class Reel
    {
        private readonly List<PlexItem> _films;
        private readonly string _name;
        private List<PlexItem> _order = [];
        private int _round, _place;

        public Reel(List<PlexItem> films, string name, int day, int seconds, Func<PlexItem, int> slot)
        {
            (_films, _name) = (films, name);
            if (films.Count == 0) return;
            var from = (long)day * Math.Max(1, (int)(seconds / films.Average(slot)));
            (_round, _place) = ((int)(from / films.Count), (int)(from % films.Count));
            _order = Order(_round);
        }

        public int Count => _films.Count;
        public IReadOnlyList<PlexItem> All => _films;
        /// <summary>What was on just now, which is not on again at once.</summary>
        public PlexItem? Last { get; set; }
        private List<PlexItem> Order(int round) => [.. _films.OrderBy(f => Hash($"{_name}|{round}|{Id(f)}"))];

        public PlexItem Next(HashSet<PlexItem> used)
        {
            Again(used);
            while (true)
            {
                if (_place >= _order.Count) (_order, _place) = (Order(++_round), 0);
                if (_order[_place++] is var film && !used.Contains(film)) return film;
            }
        }

        public IEnumerable<PlexItem> Rest(HashSet<PlexItem> used) { Again(used); return _order.Where(f => !used.Contains(f)); }

        /// <summary>A small library starts over.</summary>
        private void Again(HashSet<PlexItem> used)
        {
            if (_films.Count == 0 || !_films.TrueForAll(used.Contains)) return;
            used.ExceptWith(_films);
            if (_films.Count > 1 && Last is { } last) used.Add(last);
        }
    }

    /// <summary>Up to three titles that leave the least of that time.</summary>
    private static List<PlexItem> Fill(List<PlexItem> films, int seconds, Func<PlexItem, int> slot)
    {
        var sorted = films.OrderBy(slot).ThenBy(Id, StringComparer.Ordinal).ToList();
        var (chosen, best) = (new List<PlexItem>(), 0);
        Pairs(null);
        foreach (var first in films.Take(40)) if (best < seconds) Pairs(first);
        return chosen;

        void Pairs(PlexItem? first)
        {
            var before = first is null ? 0 : slot(first);
            void Try(int sum, params PlexItem?[] some) { if (sum <= seconds && sum > best) (chosen, best) = ([.. some.OfType<PlexItem>()], sum); }
            if (first is null) foreach (var f in sorted) Try(slot(f), f);
            for (int a = 0, b = sorted.Count - 1; a < b;)
            {
                if (sorted[a] == first) { a++; continue; }
                if (sorted[b] == first) { b--; continue; }
                var sum = before + slot(sorted[a]) + slot(sorted[b]);
                Try(sum, first, sorted[a], sorted[b]);
                if (sum > seconds) b--; else a++;
            }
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
public sealed class CableGuide(PlexServer server, string? provider = null, CableBreaks breaks = CableBreaks.Off)
{
    public CableProvider Provider { get; } = CableProvider.Of(provider);
    public CableBreaks Breaks { get; } = breaks;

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
        if (_channels is not { } known || known.Day != day) _channels = known = (day, Cable.Channels(films, shows, day, Provider.Id));
        return known.Channels;
    }

    /// <summary>The channels that another provider would have with the same library.</summary>
    public async Task<IReadOnlyList<CableChannel>> ChannelsOf(string provider, DateTime utc)
    {
        await Channels(utc);
        var (films, shows) = await _library!;
        return await Task.Run(() => Cable.Channels(films, shows, Cable.DayOf(utc), provider));
    }

    /// <summary>What a channel shows on a day.</summary>
    public Task<IReadOnlyList<Airing>> Day(CableChannel channel, int day)
    {
        if (_days.TryGetValue((channel.Id, day), out var known) && !known.IsFaulted && !known.IsCanceled) return known;
        foreach (var old in _days.Keys.Where(k => k.Day < day - 1).ToList()) _days.Remove(old);
        return _days[(channel.Id, day)] = Make();

        async Task<IReadOnlyList<Airing>> Make()
        {
            if (channel.OfFilms) return await Task.Run(() => Cable.Day(channel, day, null, Breaks));
            var shows = Cable.Cast(channel, day);
            var lists = await Task.WhenAll(shows.Select(Episodes));
            var by = shows.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => lists[x.i]);
            return await Task.Run(() => Cable.Day(channel, day, s => by.GetValueOrDefault(s) ?? [], Breaks));
        }
    }

    /// <summary>What is on at that moment, and null for a channel without anything.</summary>
    public async Task<Airing?> On(CableChannel channel, DateTime utc) => (await Day(channel, Cable.DayOf(channel, utc))).FirstOrDefault(a => a.IsOn(utc));

    /// <summary>Everything on a channel in that time.</summary>
    public async Task<List<Airing>> Between(CableChannel channel, DateTime from, DateTime to)
    {
        var all = new List<Airing>();
        for (var day = Cable.DayOf(channel, from); day <= Cable.DayOf(channel, to); day++) all.AddRange(await Day(channel, day));
        return [.. all.Where(a => a.Next > from && a.Start < to).DistinctBy(a => a.Start)]; // One may be on when a day ends and the next begins.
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
