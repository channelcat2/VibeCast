using System.Numerics;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Finds what can be won: titles of the map of Discover, what is in the library, and videos. An assistant can name titles too.</summary>
internal sealed class FairPrizes(MainWindow window, Finds finds, Taste taste)
{
    /// <summary>So many are in a selection.</summary>
    public const int Many = 40;
    private readonly PrizePool _pool = new(finds.Atlas, taste);
    private readonly Lazy<AtlasSearch> _names = new(() => new(finds.Atlas));
    private readonly Posters _posters = new(finds, window.Online);
    private readonly Dictionary<int, FairPicture> _pictures = [];
    private Task<HashSet<int>>? _mine;
    private PlexServer? _mineOf;

    public PrizeWish Read(string said) => PrizeWish.Read(said, finds.Atlas, n => _names.Value.Find(n, 1) is [var i, ..] ? i : -1);
    /// <summary>Whether somebody can answer who knows more than the map.</summary>
    public bool HasHelp => window.Plugins.Running.Any(r => r.Helper?.CanSuggest?.Invoke() == true);

    /// <summary>The apps and services there are to choose from, with their names.</summary>
    public List<(string Id, string Name)> There()
    {
        List<(string, string)> all = [];
        if (window.HasPlex) all.Add((PrizeSources.Plex, "Plex"));
        all.AddRange(WebApp.All.Where(a => (a.Id == PrizeSources.YouTube || PrizeSources.Services.ContainsKey(a.Id)) && !window.Settings.HiddenApps.Contains(a.Id)).Select(a => (a.Id, a.Name)));
        all.AddRange(Games().Select(g => (g.App, g.Name)).Distinct());
        return all;
    }
    public List<string> Sources => PrizeSources.Of(window.Settings.FairFrom, [.. There().Select(t => t.Id)]);
    private PrizeRule Rule => PrizeRules.Rule(window.Settings.FairRule);
    private PrizeLuck Luck => PrizeRules.Luck(window.Settings.FairLuck);

    /// <summary>The packs that the chosen sources can fill.</summary>
    public List<PackKind> Kinds()
    {
        var from = Sources;
        var games = PrizeSources.Gives(from, PrizeKind.Game) ? Mine(from) : [];
        return [.. PackKind.All.Where(k => k.Wish.Kind switch
        {
            PrizeKind.Game => games.Count(g => Fits(k.Wish, g)) >= PrizeOdds.PackSize,
            PrizeKind.Video => PrizeSources.Gives(from, PrizeKind.Video),
            _ => PrizeSources.Gives(from, PrizeKind.Film),
        })];
    }

    /// <param name="help">Lets the assistant name titles as well. That takes some seconds.</param>
    /// <returns>No prizes when nothing was found, with the reason. With prizes the reason says what is not quite as asked for.</returns>
    public async Task<(List<Prize> Prizes, bool Helped, string? Wrong)> FillAsync(PrizeWish wish, int shuffle, bool help, CancellationToken ct)
    {
        var (from, rule, there) = (Sources, Rule, There());
        string Name(string id) => there.FirstOrDefault(t => t.Id == id).Name ?? id;
        // Whoever asks for a game or a video gets one, whatever else they have chosen.
        if (wish.Kind == PrizeKind.Game && !PrizeSources.Gives(from, PrizeKind.Game)) from = [PrizeSources.Games];
        if (wish.Kind == PrizeKind.Video && !PrizeSources.Gives(from, PrizeKind.Video)) from = [PrizeSources.YouTube];
        if (wish.Kind is PrizeKind.Film or PrizeKind.Series || wish.Mine) if (!PrizeSources.Gives(from, PrizeKind.Film)) from = [PrizeSources.Video];
        var titled = wish.Kind is not (PrizeKind.Video or PrizeKind.Game) && PrizeSources.Gives(from, PrizeKind.Film);
        var named = new List<(int Title, string Why)>();
        List<Pick> videos = [];
        List<PlayPrize> games = [];
        string? wrong = null;
        var helped = help && titled ? Help(wish, ct) : Task.FromResult<List<(int Title, string Why)>>([]);

        // Where the titles have to be, unless they may be anywhere.
        Dictionary<int, string>? on = null;
        if (titled && (wish.Mine || !PrizeSources.Anywhere(from)))
        {
            (on, var lost) = await On(wish, wish.Mine ? [PrizeSources.Plex] : [.. from.Where(f => f == PrizeSources.Plex || PrizeSources.Services.ContainsKey(f))], ct);
            if (lost.Count > 0) wrong = $"What is on {string.Join(" and ", lost.Select(Name))} can't be looked up right now.";
            else if (wish.Mine && on.Count == 0) wrong = "Nothing was found in your Plex library.";
        }

        // Words that say nothing to the map may still be a name, or something that videos are about.
        var vague = !wish.Clear && wish.Words.Length > 0 && wish.Kind == PrizeKind.Any;
        if (vague && titled) named.AddRange(_names.Value.Find(wish.Words, 8).Where(t => on is null || on.ContainsKey(t)).Select(t => (t, "")));
        try
        {
            var words = wish.Words.Length > 0 && (wish.Kind == PrizeKind.Video || vague) ? wish.Words : wish.Asked.Length > 0 ? wish.Asked : Clip(shuffle);
            if (wish.Kind == PrizeKind.Video) videos.AddRange(await window.Guide.Videos(new VideoWish(words) { Most = Many }, ct));
            else if (wish.Kind == PrizeKind.Any && !wish.Mine && PrizeSources.Has(from, PrizeSources.YouTube))
            {
                var only = !titled && !PrizeSources.Gives(from, PrizeKind.Game);
                if (vague || only || from.Contains(PrizeSources.YouTube)) videos.AddRange(await window.Guide.Videos(new VideoWish(words) { Most = only ? Many : vague ? Many / 2 : Many / 4 }, ct));
                else if (wish.Id == Mix && !Pretends) videos.AddRange(await window.Guide.Videos(new VideoWish("short film") { Order = VideoOrder.MostSeen, Since = VideoAge.Month, Most = 5 }, ct));
            }
        }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { if (!titled) wrong = "YouTube can't be reached right now. Try again in a few minutes."; }
        ct.ThrowIfCancellationRequested();

        if (wish.Kind == PrizeKind.Game || wish.Kind == PrizeKind.Any && !wish.Mine && PrizeSources.Gives(from, PrizeKind.Game))
        {
            var chance = new Random(shuffle);
            var all = Mine(from);
            var fits = all.Where(g => Fits(wish, g)).OrderBy(_ => chance.Next()).ToList();
            var only = wish.Kind == PrizeKind.Game || !titled && videos.Count == 0;
            // In a mix there is something of everything. Whoever chose only games gets games, also for words that fit none.
            if (only && fits.Count == 0 && wish.Kind == PrizeKind.Any) fits = [.. all.OrderBy(_ => chance.Next())];
            games = [.. fits.Take(only ? Many : wish.Asked.Length > 0 ? Many / 3 : Many / 4)];
            if (only && games.Count == 0) wrong = all.Count == 0 ? "No games were found. Add some in Retro games first." : "None of your games fit that. Try fewer or other words.";
        }

        List<int> titles = [];
        if (titled && wish.Clear) titles = await Task.Run(() => _pool.Fill(wish, Math.Max(8, Many - videos.Count - games.Count), shuffle, on?.Keys.ToHashSet()), ct);
        var extra = (await helped).Where(e => on is null || on.ContainsKey(e.Title)).ToList();
        ct.ThrowIfCancellationRequested();
        // What the assistant named comes first, and the map fills the rest.
        named = [.. extra, .. named];
        titles = [.. named.Select(n => n.Title).Concat(titles).Distinct().Take(Math.Max(8, Many - videos.Count - games.Count))];
        if (titled && titles.Count + videos.Count + games.Count is < PrizeOdds.PackSize and var few && on is { Count: > 0 })
        {
            // Better the nearest there is than half a pack, and it is said.
            wrong ??= few == 0 ? "Nothing there fits that exactly, so these are what comes closest." : $"Only {few} fit exactly. The others come closest.";
            titles = [.. titles.Concat(await Task.Run(() => _pool.Fill(new(wish.Name) { Kind = wish.Kind, Light = wish.Light, Tense = wish.Tense, Hidden = wish.Hidden, Think = wish.Think }, 16, shuffle, on.Keys.ToHashSet()), ct)).Distinct()];
        }
        var why = named.GroupBy(n => n.Title).ToDictionary(g => g.Key, g => g.First().Why);

        // Films, videos and games can't be measured with one another, so each is ranked among its own kind, and all have the same chance.
        var luck = new Random(shuffle);
        var worth = Ranks(titles.Select(t => _pool.Worth(t, rule) + (extra.Any(e => e.Title == t) ? 0.06f : 0))).Concat(Ranks(videos.Select((v, i) => -(float)i))).Concat(Ranks(games.Select(g => Worth(g, rule, luck)))).Select(w => w + luck.NextSingle() * 0.01f).ToList();
        var rare = PrizeOdds.Rate(worth);
        var made = titles.Select((t, i) => OfTitle(t, rare[i], why.GetValueOrDefault(t, ""), _pool.Why(t, rule), on?.GetValueOrDefault(t) ?? "", on?.GetValueOrDefault(t) is { } a ? Name(a) : ""))
            .Concat(videos.Select((v, i) => OfVideo(v, rare[titles.Count + i], i == 0 ? "First in the search results" : $"Number {i + 1} in the search results")))
            .Concat(games.Select((g, i) => OfGame(g, rare[titles.Count + videos.Count + i], Why(g, rule)))).ToList();
        return (made, extra.Count > 0, made.Count > 0 ? wrong : wrong ?? "Nothing fits that. Try fewer or other words.");
    }

    /// <summary>From 1 for the best to 0, whatever they were measured in.</summary>
    private static IEnumerable<float> Ranks(IEnumerable<float> worth)
    {
        var all = worth.ToList();
        var order = all.Select((w, i) => (w, i)).OrderByDescending(x => x.w).Select((x, at) => (x.i, at)).ToDictionary(x => x.i, x => x.at);
        return all.Select((_, i) => 1 - order[i] / (float)Math.Max(1, all.Count));
    }

    /// <summary>Videos of these kinds, when nobody says which. Others each time.</summary>
    private static readonly string[] Clips = ["award winning short film", "amazing nature 4k", "unbelievable talent", "how it's made", "space documentary", "street food", "rube goldberg machine", "deep sea creatures", "best live performance", "animated short film", "restoration", "travel 4k"];
    private static string Clip(int shuffle) => Clips[(shuffle & int.MaxValue) % Clips.Length];

    // ---- What is on the services ----

    /// <summary>The titles of the map that are on these, each with the first of them that has it, and those that can't be asked.</summary>
    private async Task<(Dictionary<int, string> On, List<string> Lost)> On(PrizeWish wish, List<string> from, CancellationToken ct)
    {
        var genres = wish.Like >= 0 || wish.Person >= 0 ? [] : PrizeSources.Genres(wish);
        var all = await Task.WhenAll(from.Select(async id =>
        {
            if (id == PrizeSources.Plex) return (id, Found: (IEnumerable<int>?)await Mine(ct));
            try
            {
                // The most watched of those that fit. Three hundred leave enough to choose from.
                var pages = await Task.WhenAll(Enumerable.Range(0, 3).Select(p => window.Catalog.OnAsync(PrizeSources.Services[id], genres, wish.FromYear, wish.ToYear, wish.Kind switch { PrizeKind.Film => "MOVIE", PrizeKind.Series => "SHOW", _ => null }, p, ct)));
                return (id, pages.SelectMany(p => p).Select(t => t.TmdbId is { } n && finds.Atlas.OfTmdb(t.Type == "show", n) is >= 0 and var i ? i : finds.Atlas.OfName(t.Title, t.Year, t.Type == "show")).Where(i => i >= 0));
            }
            catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { VlcEngine.Log($"fair: {id} can't be looked up, {e.GetType().Name}"); return (id, (IEnumerable<int>?)null); }
        }));
        Dictionary<int, string> on = [];
        foreach (var (id, found) in all) foreach (var t in found ?? []) on.TryAdd(t, id);
        return (on, [.. all.Where(a => a.Found is null).Select(a => a.id)]);
    }

    // ---- Games ----

    /// <param name="App">The app it is in, by its id.</param>
    private sealed record PlayPrize(string App, string Name, AppGame Game, Pick Pick);
    private List<PlayPrize>? _games;
    private long _gamesAt;
    private List<PlayPrize> Games()
    {
        if (_games is not null && Environment.TickCount64 - _gamesAt < 5000) return _games;
        _gamesAt = Environment.TickCount64;
        _games = [.. window.Guide.Playable().Select(g => new PlayPrize(g.App.Id, g.App.Look.Name, g.Game, g.Pick))];
#if DEBUG
        if (_games.Count == 0 && Pretends) _games = [.. MadeUpGames.All.Select((g, i) => new PlayPrize("retro", "Retro games", new($"made{i}", g.Name, () => null!) { Detail = g.On, Year = g.Year, Genre = g.Genre, Played = i % 3 == 0 ? DateTime.UtcNow.AddDays(-i * 9) : null }, new($"made{i}", PickKind.Game, g.Name) { Detail = g.On, Year = g.Year }))];
#endif
        return _games;
    }
    private List<PlayPrize> Mine(IReadOnlyList<string> from) => [.. Games().Where(g => PrizeSources.Has(from, g.App))];
    private static bool Fits(PrizeWish wish, PlayPrize g) =>
        (wish.FromYear is not { } a || g.Game.Year >= a) && (wish.ToYear is not { } b || g.Game.Year <= b) && (!wish.New || g.Game.Played is null)
        && (wish.Kind == PrizeKind.Game ? wish.Words.Length == 0 || GameWords.Fits(wish.Words, g.Game.Title, $"{g.Game.Detail} {g.Game.Genre}", g.Game.About) > 0
            : wish.Id == Mix || wish.Asked.Length == 0 && wish.Genres.Count == 0 && wish.Light == 0 && wish.Tense == 0 && wish.Think == 0 && wish.Hidden == 0);
    /// <summary>Nobody rates games here. So those that wait to be played are the best, or what the rule can know of them.</summary>
    private static float Worth(PlayPrize g, PrizeRule rule, Random chance) => rule switch
    {
        PrizeRule.Newest => (g.Game.Year ?? 0) + chance.NextSingle(),
        PrizeRule.Taste => g.Game.Played is { } p ? 1 / (1 + (float)Math.Max(0, (DateTime.UtcNow - p).TotalDays)) : -chance.NextSingle(),
        PrizeRule.Hidden => (g.Game.Played is null ? 2 : 0) + chance.NextSingle(),
        PrizeRule.Best => (g.Game.Played is null ? 0.35f : 0) + chance.NextSingle(),
        _ => chance.NextSingle(),
    };
    private static string Why(PlayPrize g, PrizeRule rule) => rule switch
    {
        PrizeRule.Newest => g.Game.Year is { } y ? $"From {y}" : "Its year isn't known",
        PrizeRule.Taste => g.Game.Played is { } p ? $"Played {Days(p)}" : "Never played",
        PrizeRule.Hidden or PrizeRule.Best => g.Game.Played is { } q ? $"Luck of the draw, played {Days(q)}" : "Never played, and luck of the draw",
        _ => "Luck of the draw, as games have no ratings here",
    };
    private static string Days(DateTime when) => (DateTime.UtcNow - when).TotalDays switch { < 1 => "today", < 2 => "yesterday", < 60 and var d => $"{d:0} days ago", < 730 and var d => $"{d / 30:0} months ago", var d => $"{d / 365:0} years ago" };

    /// <summary>The id of the usual selection.</summary>
    public const string Mix = "mix";
    private static bool Pretends =>
#if DEBUG
        MadeUp.On;
#else
        false;
#endif

    private async Task<List<(int Title, string Why)>> Help(PrizeWish wish, CancellationToken ct)
    {
        if (window.Plugins.Running.Select(r => r.Helper).LastOrDefault(h => h?.CanSuggest?.Invoke() == true)?.Suggest is not { } ask) return [];
        try
        {
            var words = wish.Asked.Length > 0 ? wish.Asked : wish.Name;
            var all = await ask(new(words, 24) { Series = wish.Kind switch { PrizeKind.Series => true, PrizeKind.Film => false, _ => null } }, ct).WaitAsync(TimeSpan.FromSeconds(40), ct);
            // Only what is really there. Its words are shown as they are, but kept short.
            return [.. (all ?? []).Select(s => (Title: Named(s), Why: s.Why.Length > 90 ? s.Why[..88].TrimEnd() + "…" : s.Why)).Where(s => s.Title >= 0).DistinctBy(s => s.Title)];
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is TimeoutException or InvalidOperationException) { VlcEngine.Log($"fair: the assistant named nothing, {e.GetType().Name}"); return []; }
    }
    private int Named(Suggestion s)
    {
        var a = finds.Atlas;
        if (a.OfName(s.Title, s.Year, s.Series) is >= 0 and var exact) return exact;
        // It may be a year off.
        if (s.Year is { } y) foreach (var by in new[] { -1, 1 }) if (a.OfName(s.Title, y + by, s.Series) is >= 0 and var near) return near;
        return -1;
    }

    /// <summary>The titles of the map that are in the library of the person. Home movies are never among them.</summary>
    private Task<HashSet<int>> Mine(CancellationToken ct)
    {
        if (window.Server is not { } server) return Task.FromResult<HashSet<int>>([]);
        if (_mine is null || _mineOf != server || _mine.IsFaulted) (_mine, _mineOf) = (Read(server), server);
        return _mine.WaitAsync(ct);
        async Task<HashSet<int>> Read(PlexServer from)
        {
            HashSet<int> all = [];
            try
            {
                foreach (var type in new[] { "movie", "show" })
                    foreach (var i in await from.GetOwnedAsync(type, null))
                        if ((finds.Atlas.OfPlex(PlexOnline.IdOf(i.GuidUri)) is var a and >= 0 ? a : i.TmdbId is { } id ? finds.Atlas.OfTmdb(type == "show", id) : finds.Atlas.OfName(i.Title, i.Year, type == "show")) is >= 0 and var title) all.Add(title);
            }
            catch (Exception e) when (Errors.IsNetwork(e)) { _mine = null; }
            return all;
        }
    }

    public Prize OfTitle(int title, Rarity rarity, string why = "", string reason = "", string app = "", string name = "")
    {
        var f = finds[title];
        var genres = f.Atlas is { } a ? Enumerable.Range(0, finds.Atlas.Genres.Length).Where(g => (a.Genres >> g & 1) != 0).OrderByDescending(g => g == a.Main).Take(2).Select(g => finds.Atlas.Genres[g]) : [];
        var line = new[] { !f.Series && f.Atlas is { Minutes: > 0 } m ? Ui.Duration(m.Minutes * 60000L) : "" }.Concat(genres).Where(s => s.Length > 0).ToList();
        if (!_pictures.TryGetValue(title, out var picture))
            _pictures[title] = picture = new(async ct => await _posters.LoadAsync(title, true, ct) is { } p ? FairArt.Poster(p) : await _posters.LoadAsync(title, false, ct) is { } small ? FairArt.Poster(small) : null);
        return new()
        {
            Key = $"title:{title}", Name = f.Found?.Title ?? f.Name, Title = title, Rarity = rarity, Colour = f.Colour, Why = why, Reason = reason, App = app, Code = f.PlexId.Length > 0 ? f.PlexId : "", Picture = picture, Poster = ct => _posters.LoadAsync(title, true, ct),
            Detail = string.Join("   ·   ", new[] { f.Series ? "Series" : "Film", f.Year > 0 ? f.Year.ToString() : "" }.Concat(line).Append(name.Length > 0 ? app == PrizeSources.Plex ? "In your Plex" : $"On {name}" : "").Where(s => s.Length > 0)),
            Kind = f.Series ? CraneKindOf.Series : CraneKindOf.Film, Year = f.Year > 0 ? f.Year : null, Story = f.Found?.Overview ?? "", Line = string.Join(" · ", line),
        };
    }

    /// <summary>The one that another VibeCast means, or null when this one doesn't know it.</summary>
    public Prize? OfCode(string code, Rarity rarity) => code.Length > 0 && finds.Atlas.OfPlex(code) is >= 0 and var i ? OfTitle(i, rarity) : null;

    private static Prize OfGame(PlayPrize g, Rarity rarity, string reason)
    {
        var r = new Random(g.Game.Title.Sum(c => c));
        Vector3 colour = new(0.10f + r.NextSingle() * 0.3f, 0.20f + r.NextSingle() * 0.4f, 0.35f + r.NextSingle() * 0.5f);
        async Task<BitmapSource?> Load(CancellationToken ct) => g.Game.Picture is null ? null : await g.Game.Picture(480, ct);
        return new()
        {
            Key = $"game:{g.App}:{g.Game.Id}", Name = g.Game.Title, Video = g.Pick, Rarity = rarity, Colour = colour, Reason = reason, App = g.App, Poster = Load, Box = async ct => await Load(ct) is { } box ? FairArt.Jpeg(box) : null,
            Kind = CraneKindOf.Game, Year = g.Game.Year, Story = g.Game.About, Line = g.Game.Detail,
            Detail = string.Join("   ·   ", new[] { "Game", g.Game.Detail, g.Game.Year?.ToString() ?? "", g.Game.Genre }.Where(s => s.Length > 0)),
            Picture = new(async ct => await FairArt.Game(await Load(ct), g.Game.Title, g.Game.Detail, colour, ct)),
        };
    }

    private static Prize OfVideo(Pick v, Rarity rarity, string reason)
    {
        var r = new Random(v.Title.Sum(c => c));
        Vector3 colour = new(0.35f + r.NextSingle() * 0.5f, 0.15f + r.NextSingle() * 0.35f, 0.25f + r.NextSingle() * 0.5f);
        async Task<BitmapSource?> Load(CancellationToken ct) => v.Picture is null ? null : await v.Picture(480, ct);
        return new() { Key = $"video:{v.Id}", Name = v.Title, Video = v, Rarity = rarity, Colour = colour, Kind = CraneKindOf.Video, Year = v.Year, Story = v.About, Line = v.Detail, Reason = reason, App = PrizeSources.YouTube, Detail = string.Join("   ·   ", new[] { "Video", v.Detail }.Where(s => s.Length > 0)), Poster = Load, Picture = new(async ct => await FairArt.Video(await Load(ct), v.Title, v.Detail, colour, ct)) };
    }
}
