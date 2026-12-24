namespace VibeCast.Core;

/// <summary>A film or series that was watched, wherever that was.</summary>
/// <param name="Names">All names it is known by.</param>
/// <param name="App">Where: "plex" or the service.</param>
/// <param name="When">Null when only the order is known.</param>
/// <param name="Doubtful">Another film or series that is no anime has this name too, so without a year it can't be told which it was.</param>
public sealed record SeenTitle(string[] Names, int? Year, bool Series, string App, DateTime? When, bool Doubtful = false);

/// <summary>A row of titles, and why each is in it.</summary>
public sealed record AnimeRow(string Id, string Title, List<AnimeTitle> Titles, IReadOnlyDictionary<int, string>? Why = null);

/// <summary>
/// Which anime suit somebody because of what they watched. All of it is worked out on this PC from the lists that everybody gets, see <see cref="AniList"/>.
/// </summary>
public sealed class AnimeTaste
{
    /// <summary>So many of the latest count.</summary>
    private const int Counts = 60;
    private readonly AnimeLists _lists;
    private readonly Dictionary<int, SeenTitle> _seen = [];
    private readonly Dictionary<string, SeenTitle> _series = [];
    private readonly List<AnimeTitle> _latest = [];
    private readonly Dictionary<string, double> _likes = [];
    private readonly Dictionary<int, (double Fits, int Because)> _fits = [];

    public bool Any => _latest.Count > 0;
    /// <summary>What was watched, the latest first, one title for each series.</summary>
    public IReadOnlyList<AnimeTitle> Watched => _latest;

    /// <param name="seen">The latest first.</param>
    public AnimeTaste(AnimeLists lists, IEnumerable<SeenTitle> seen)
    {
        _lists = lists;
        var byName = new Dictionary<string, List<AnimeTitle>>(StringComparer.Ordinal);
        foreach (var t in lists.Titles.Values)
            foreach (var n in t.Names.Append(t.Series).Select(AnimeTitle.Plain).Where(n => n.Length > 1).Distinct())
                if (byName.TryGetValue(n, out var same)) same.Add(t); else byName[n] = [t];

        foreach (var s in seen)
        {
            var found = s.Names.Select(AnimeTitle.Plain).Distinct().SelectMany(n => byName.GetValueOrDefault(n) ?? []).Distinct().Where(t => t.Film != s.Series).ToList();
            if (found.Count == 0 || s.Doubtful && s.Year is null) continue;
            // The first season carries the year of the series. A name alone could belong to something else from another time.
            if (s.Year is { } year && !found.Any(t => t.Year is null || Math.Abs(t.Year.Value - year) <= 1 || t.Later && t.Year >= year)) continue;
            var first = found.OrderBy(t => t.Later).ThenBy(t => t.Year ?? 9999).ThenByDescending(t => t.Fans).First();
            if (!first.Film) _series.TryAdd(Key(first), s);
            if (!_seen.TryAdd(first.Id, s) || _latest.Any(l => l.Series == first.Series && l.Film == first.Film)) continue;
            _latest.Add(first);
        }
        Weigh();
    }

    private static string Key(AnimeTitle t) => AnimeTitle.Plain(t.Series);

    private void Weigh()
    {
        for (var k = 0; k < Math.Min(Counts, _latest.Count); k++)
        {
            var (t, weight) = (_latest[k], Math.Pow(0.96, k));
            foreach (var g in t.Genres) _likes[g] = _likes.GetValueOrDefault(g) + weight;
            foreach (var g in t.Tags.Take(6)) _likes[g] = _likes.GetValueOrDefault(g) + weight * 0.7;
            var most = t.Likes.Length > 0 ? t.Likes.Max(l => l.Votes) : 1;
            foreach (var (id, votes) in t.Likes)
            {
                if (!_lists.Titles.TryGetValue(id, out var to)) continue;
                var fits = weight * Math.Sqrt(votes / (double)most) * (0.4 + to.Score / 120.0);
                // The one that speaks most for it is named as the reason.
                var before = _fits.GetValueOrDefault(id);
                _fits[id] = (before.Fits + fits, before.Fits == 0 || fits > before.Fits ? t.Id : before.Because);
            }
        }
    }

    /// <summary>When and where this very title was watched, or its series.</summary>
    public SeenTitle? SeenOf(AnimeTitle t) => _seen.GetValueOrDefault(t.Id) ?? (t.Film ? null : _series.GetValueOrDefault(Key(t)));
    public bool Knows(AnimeTitle t) => SeenOf(t) is not null || t.Later && After(t).Any(_seen.ContainsKey);

    /// <summary>A season that goes on from something that was watched.</summary>
    public AnimeTitle? Continues(AnimeTitle t)
    {
        if (!t.Later || _seen.ContainsKey(t.Id)) return null;
        return _latest.FirstOrDefault(l => l.Id != t.Id && !l.Film && (After(t).Contains(l.Id) || Key(l) == Key(t) || t.After.Length > 0 && Key(l) is { Length: >= 8 } name && Key(t).StartsWith(name, StringComparison.Ordinal)));
    }

    /// <summary>All that comes before it, as far as the lists know.</summary>
    private HashSet<int> After(AnimeTitle t)
    {
        var (all, next) = (new HashSet<int>(), new Queue<int>(t.After));
        while (next.TryDequeue(out var id) && all.Count < 30)
            if (id != t.Id && all.Add(id) && _lists.Titles.TryGetValue(id, out var before)) foreach (var b in before.After) next.Enqueue(b);
        return all;
    }

    /// <summary>From 0 to 1, how much its genres and subjects are those of what was watched.</summary>
    public double Kinship(AnimeTitle t)
    {
        if (_likes.Count == 0) return 0;
        var all = t.Genres.Concat(t.Tags.Take(6)).ToList();
        return all.Count == 0 ? 0 : Math.Min(1, all.Sum(g => _likes.GetValueOrDefault(g)) / Math.Sqrt(all.Count) / (_likes.Values.Max() * 1.6));
    }

    /// <summary>What it shares with what was watched, such as "Fantasy and Swordplay".</summary>
    public string? Shares(AnimeTitle t)
    {
        var best = t.Tags.Take(6).Concat(t.Genres).Where(_likes.ContainsKey).OrderByDescending(g => _likes[g]).Take(2).ToList();
        return best.Count == 0 ? null : string.Join(" and ", best);
    }

    public string? Why(AnimeTitle t) =>
        Continues(t) is { } before ? $"Goes on from {before.Name}, which you watched"
        : _fits.TryGetValue(t.Id, out var f) && f.Because > 0 ? $"Because you watched {_lists.Titles[f.Because].Name}"
        : Kinship(t) > 0.45 && Shares(t) is { } shares ? $"You watch a lot of {shares}" : null;

    /// <summary>What suits best and is new to them. Never more than a few for the same reason, and one of each series.</summary>
    public List<AnimeTitle> Best(int count)
    {
        var (all, reasons, series) = (new List<AnimeTitle>(), new Dictionary<int, int>(), new HashSet<string>());
        foreach (var (id, fits) in _fits.OrderByDescending(f => f.Value.Fits * (0.8 + 0.4 * Kinship(_lists.Titles[f.Key]))))
        {
            var t = _lists.Titles[id];
            if (t.Racy || Knows(t) || t.Later || !t.Main || t.Score is > 0 and < 60 || reasons.GetValueOrDefault(fits.Because) >= 4 || !series.Add(Key(t))) continue;
            reasons[fits.Because] = reasons.GetValueOrDefault(fits.Because) + 1;
            all.Add(t);
            if (all.Count == count) break;
        }
        return all;
    }

    /// <summary>All rows of the page, the most personal first. Rows with only a few titles are left out, except for new seasons.</summary>
    public List<AnimeRow> Rows(DateTimeOffset now)
    {
        var rows = new List<AnimeRow>();
        void Add(string id, string title, IEnumerable<AnimeTitle> titles, int least = 4, Func<AnimeTitle, string?>? why = null)
        {
            var list = titles.Where(t => t.Cover is not null && (id == "seasons" || !t.Racy)).DistinctBy(t => t.Id).Take(24).ToList();
            if (list.Count < least) return;
            var reasons = new Dictionary<int, string>();
            foreach (var t in list) if ((why?.Invoke(t) ?? Why(t)) is { } w) reasons[t.Id] = w;
            rows.Add(new(id, title, list, reasons));
        }
        var time = now.ToUnixTimeSeconds();
        var airing = _lists.Of(AnimeList.Airing).Concat(_lists.Of(AnimeList.Season)).Where(t => t.Main && t.Status == "RELEASING").DistinctBy(t => t.Id).ToList();
        var coming = _lists.Of(AnimeList.Coming).Where(t => t.Main && t.Status == "NOT_YET_RELEASED").ToList();

        Add("seasons", "New seasons of what you watched", airing.Concat(coming).Where(t => Continues(t) is not null), 1);
        Add("you", "For you", Best(24));
        Add("week", "New episodes this week", airing.Where(t => t.Next is { } n && n.At > time && n.At < time + 7 * 86400).OrderBy(t => DateTimeOffset.FromUnixTimeSeconds(t.Next!.Value.At).LocalDateTime.Date).ThenByDescending(t => t.Fans));
        Add("trending", "Everyone's watching", _lists.Of(AnimeList.Trending).Where(t => t.Main && t.Status != "NOT_YET_RELEASED"));
        foreach (var w in _latest.Where(w => w.Likes.Length >= 4).Take(2))
            Add($"fans{w.Id}", $"Fans of {w.Name} also like", w.Likes.Where(l => _lists.Titles.ContainsKey(l.Id)).Select(l => _lists.Titles[l.Id]).Where(t => !Knows(t) && !t.Later), 3,
                t => w.Likes.First(l => l.Id == t.Id).Votes is var n ? $"{n:N0} fans of {w.Name} recommend it" : null);
        Add("season", $"New this {AniList.NameOf(AniList.SeasonOf(now.LocalDateTime).Season)}", _lists.Of(AnimeList.Season).Where(t => t.Main && !t.Later).OrderByDescending(t => Any ? Kinship(t) + t.Fans / 200_000.0 : t.Fans));
        Add("talk", "What fans say", _lists.Titles.Values.Where(t => t.Main && !t.Later && !Knows(t) && t.Best.Any()).OrderByDescending(t => t.Best.First().Agree * 0.5 + Kinship(t) + t.Score / 100.0));
        Add("best", "Fans' favorites", _lists.Of(AnimeList.Best).Where(t => t.Main && !t.Later && !Knows(t)));
        Add("coming", "Coming soon", coming.OrderByDescending(t => (Any ? Kinship(t) * 40_000 : 0) + t.Fans));
        Add("films", "Movie night", _lists.Titles.Values.Where(t => t.Film && t.Score >= 75 && !Knows(t)).OrderByDescending(t => t.Score / 100.0 + Kinship(t) * 0.4));
        return rows;
    }
}
