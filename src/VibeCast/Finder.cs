using System.Text.Json;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What there is to watch and play, from everywhere at once, for plugins: see <see cref="IGuide"/>. Whatever it gives out it has found itself, and
/// it opens nothing else. It asks the same sources as the search and Discover do.
/// </summary>
internal sealed class Finder(MainWindow window) : IGuide
{
    /// <summary>So many are remembered. The oldest go first. Games don't count, for all of them are listed again and again, and a large library would push out everything else.</summary>
    private const int Most = 3000;
    private static readonly TimeSpan LibraryFresh = TimeSpan.FromMinutes(15);

    private sealed record Known(Pick Pick, Func<Task<string?>> Open, Func<Task<string?>>? Play, Func<Task<PartyItem?>>? Item, Func<Task<(string Type, int Id)?>>? Tmdb, PlexItem? Plex = null, WebPlace? Web = null);
    private readonly Remembered<Known> _known = new(Most);
    private Task<Finds>? _finds;
    private Finds? _postersOf;
    private Posters? _posters;
    private (PlexServer Of, DateTime Read, Task<List<PlexItem>> All)? _library;

    private IShell Shell => window;

    // ---- What it finds ----

    /// <summary>For so long somebody who asked waits for one place, before what the others found is shown without it.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    public async Task<IReadOnlyList<Pick>> Find(string words, PickKind? kind, int most, CancellationToken ct = default)
    {
        words = words.Trim();
        if (words.Length == 0 || most <= 0) return [];
        bool Wants(params PickKind[] any) => kind is not { } k || any.Contains(k);
        var titles = Wants(PickKind.Film, PickKind.Series, PickKind.Episode);
        var plex = titles && window.Server is { } server ? Try(async () => (await server.SearchAsync(words, ct)).SelectMany(h => h.Metadata!).DistinctBy(i => i.RatingKey).ToList()) : null;
        var catalog = Wants(PickKind.Film, PickKind.Series) ? Try(() => window.Catalog.SearchAsync(words, ct)) : null;
        var videos = Wants(PickKind.Video) ? Try(() => VideoSearch.SearchAsync(words, ct)) : null;
        var library = titles && window.Server is not null ? Everything(ct) : null; // Read once and kept, so it is there for the next question.
        var asked = new Task?[] { plex, catalog, videos }.OfType<Task>().ToList();
        await Task.WhenAll(asked);
        ct.ThrowIfCancellationRequested();

        var (mine, others) = (plex?.Result ?? [], catalog?.Result ?? []);
        // Plex's search can be slow or miss a title that is there. What has exactly this name is never left out for that.
        if (library is not null && !mine.Any(i => i.Type is "movie" or "show" && Catalog.Plain(i.Title) == Catalog.Plain(words)))
        {
            if (!library.IsCompleted) await Task.WhenAny(library, Task.Delay(1200, ct));
            if (library.IsCompletedSuccessfully && library.Result.Where(i => Catalog.Plain(i.Title) == Catalog.Plain(words) || others.Any(t => Same(t, i))).Where(i => mine.All(m => m.RatingKey != i.RatingKey)).ToList() is { Count: > 0 } missed)
            {
                VlcEngine.Log($"finder: Plex's search {(plex?.Result is null ? "did not answer" : "left out")} {missed.Count} that the library has");
                mine = [.. missed, .. mine];
            }
        }
        if (asked.Count > 0 && plex?.Result is null && catalog?.Result is null && videos?.Result is null && mine.Count == 0) throw new System.Net.Http.HttpRequestException("Nothing answered.");
        var watch = new List<Pick>();
        var owned = mine.Where(i => i.Type is "movie" or "show").ToList();
        // What the catalogue knows about a title of Plex goes with it.
        var paired = new HashSet<string>();
        foreach (var i in owned)
        {
            var also = others.FirstOrDefault(t => Catalog.InPlex(t, [i]) is not null);
            if (also is null && others.FirstOrDefault(t => Misdated(t, [i]) is not null) is { } meant)
            {
                VlcEngine.Log($"finder: a copy that Plex could not match has the year {i.Year}, and is taken for the one of {meant.Year}");
                paired.Add(meant.Id);
                watch.Add(OfPlex(i, meant) with { Year = meant.Year });
            }
            // A year that only its file has, and in which nothing of that name came out, is not told as if it were right.
            else watch.Add(also is null && i is { Unmatched: true, Year: { } year } && !CameOut(i.Type, i.Title, year) ? OfPlex(i, null) with { Year = null } : OfPlex(i, also));
        }
        foreach (var t in others.Where(t => !paired.Contains(t.Id) && Catalog.InPlex(t, owned) is null)) watch.Add(OfCatalog(t));
        watch.AddRange(mine.Where(i => i.Type == "episode").Select(i => OfPlex(i, null)));
        if (kind is { } only) watch.RemoveAll(p => p.Kind != only);
        var clips = (videos?.Result ?? []).Select(OfWeb).ToList();
        var games = Wants(PickKind.Game) ? Games(words, most) : [];
        if (kind is not null) return [.. watch.Concat(clips).Concat(games).Take(most)];
        // Of each something, for nobody has said what it should be.
        var part = Math.Max(2, most / 3);
        return [.. watch.Take(Math.Max(part, most - Math.Min(part, clips.Count) - Math.Min(part, games.Count))), .. games.Take(part), .. clips.Take(part)];

        static bool Same(CatalogTitle t, PlexItem i) => Catalog.InPlex(t, [i]) is not null || Misdated(t, [i]) is not null;

        // One of them that is slow doesn't hold up what the others found.
        async Task<List<T>?> Try<T>(Func<Task<List<T>>> ask)
        {
            try { return await ask().WaitAsync(Patience, ct); }
            catch (Exception e) when (!ct.IsCancellationRequested && (Errors.IsNetwork(e) || e is InvalidOperationException or TimeoutException)) { return null; }
        }
    }

    private static PlexItem? Misdated(CatalogTitle t, IEnumerable<PlexItem> plex) => Catalog.Misdated(t, plex, CameOut);
    private static bool CameOut(string type, string name, int year) => Atlas.Shipped.OfName(name, year, type == "show") >= 0;

    public async Task<IReadOnlyList<Pick>> Videos(VideoWish wish, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(wish.Words) || wish.Most <= 0 ? [] : [.. (await VideoSearch.SearchAsync(wish, ct).WaitAsync(Patience, ct)).Take(wish.Most).Select(OfWeb)];

    public async Task<Pick?> Episode(Pick series, int season, int episode, CancellationToken ct = default) =>
        window.Server is { } server && _known.TryGetValue(series.Id, out var k) && k.Plex is { Type: "show" } show
            ? (await server.GetEpisodesAsync(show.RatingKey, ct)).FirstOrDefault(e => e.ParentIndex == season && e.Index == episode) is { } one ? OfPlex(one, null) : null : null;

    public IReadOnlyList<string> Genres => Atlas.Shipped.Genres;

    public async Task<IReadOnlyList<Pick>> Suggest(PickWish wish, CancellationToken ct = default)
    {
        var finds = await (_finds ??= Task.Run(() => new Finds(Atlas.Shipped)));
        var atlas = finds.Atlas;
        var seen = await Watched(ct);
        var library = await Library(ct);
        var taste = new Taste(atlas);
        taste.Take(seen.Select(s => (s.Title, s.When)));
        var mine = new Dictionary<int, PlexItem>();
        foreach (var i in library) if (AtlasOf(atlas, i) is >= 0 and var at) mine.TryAdd(at, i);

        var genre = wish.Genre is { } g ? Array.FindIndex(atlas.Genres, n => string.Equals(n, g, StringComparison.OrdinalIgnoreCase)) : -1;
        var mood = new MoodWish().With(MoodSlider.Light, (float)wish.Light).With(MoodSlider.Tense, (float)wish.Tense).With(MoodSlider.Think, (float)wish.Think).With(MoodSlider.Hidden, (float)wish.Hidden)
            .With(MoodSlider.Series, wish.Kind switch { PickKind.Film => -1, PickKind.Series => 1, _ => 0 });
        if (wish.New) mood = mood.With(SeenWhen.New);
        bool Fits(AtlasTitle t) => (wish.Genre is null || genre >= 0 && (t.Genres >> genre & 1) != 0) && (wish.MostMinutes is not { } m || t.Minutes > 0 && t.Minutes <= m)
            && (wish.FromYear is not { } from || t.Year >= from) && (wish.ToYear is not { } to || t.Year <= to) && (!wish.Mine || mine.ContainsKey(t.Index));
        var found = await Task.Run(() => new Moods(atlas, taste).Find(mood, Math.Clamp(wish.Most, 1, 40), 0, null, Fits), ct);
        ct.ThrowIfCancellationRequested();
        return [.. found.Select(i => mine.TryGetValue(i, out var item) ? OfPlex(item, null, atlas.Titles[i]) : OfAtlas(finds, i, taste.Days(i)))];
    }

    public Task<IReadOnlyList<Pick>> Seen(int most, CancellationToken ct = default) => Seen(new SeenWish { Most = most }, ct);

    public async Task<IReadOnlyList<Pick>> Seen(SeenWish wish, CancellationToken ct = default)
    {
        // Only what fits becomes a pick, because the oldest picks are forgotten when there are many.
        bool Fits(string title, string where, PickKind kind, DateTime? when) => (wish.Words is not { Length: > 0 } w || title.Contains(w, StringComparison.CurrentCultureIgnoreCase))
            && (wish.Where is not { Length: > 0 } at || where.Contains(at, StringComparison.OrdinalIgnoreCase)) && (wish.Kind is not { } k || k == kind)
            && (wish.Since is null && wish.Until is null || when is { } t && DaysSince(t) is var days && days <= (wish.Since ?? int.MaxValue) && days >= (wish.Until ?? 0));
        var all = new List<(DateTime When, Func<Pick> Pick)>();
        var whole = wish is { Words: null, Where: null, Kind: null, Since: null, Until: null };
        if (window.Server is { } server && Fits(wish.Words ?? "", "Plex", wish.Kind ?? PickKind.Film, DateTime.Now.AddDays(-(wish.Until ?? 0))))
            try
            {
                all.AddRange((await server.GetLatelyWatchedAsync(whole ? wish.Most : 1000, ct)).Select(i => (Item: i, When: Local(i.LastViewedAt)))
                    .Where(i => Fits(i.Item.Title, "Plex", i.Item.Type == "show" ? PickKind.Series : PickKind.Film, i.When)).Select(i => (i.When, (Func<Pick>)(() => OfPlex(i.Item, null)))));
            }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
        // The history of the apps knows names. What it means is found once somebody opens it.
        all.AddRange(window.Seen.Titles.Where(h => Fits(h.Title, NameOf(h), h.Series ? PickKind.Series : PickKind.Film, h.Estimated ? null : Local(h.When)))
            .Select(h => (h.Estimated ? DateTime.MinValue : Local(h.When), (Func<Pick>)(() => OfHistory(h)))));
        all.AddRange(AllGames().Where(g => g.Game.Played is { } p && Fits(g.Game.Title, g.App.Look.Name, PickKind.Game, p.ToLocalTime())).Select(g => (g.Game.Played!.Value.ToLocalTime(), (Func<Pick>)(() => OfGame(g.App, g.Game)))));
        return [.. all.OrderByDescending(a => a.When).Take(Math.Clamp(wish.Most, 1, 500)).Select(a => a.Pick()).DistinctBy(p => p.Id)];
    }
    private Posters PostersOf(Finds finds)
    {
        if (_posters is null || _postersOf != finds) (_postersOf, _posters) = (finds, new Posters(finds, window.Online));
        return _posters;
    }
    /// <summary>The poster of the catalogue, when that knows the title. Looked for only once the picture is wanted.</summary>
    private Func<int, CancellationToken, Task<System.Windows.Media.Imaging.BitmapSource?>> PosterOf(WatchedTitle h) => async (w, ct) =>
        await Task.Run(() => Atlas.Shipped.OfName(h.Title, h.Year, h.Series), ct) is >= 0 and var at ? await PostersOf(await (_finds ??= Task.Run(() => new Finds(Atlas.Shipped)))).LoadAsync(at, w > 200, ct) : null;
    private static string NameOf(WatchedTitle h) => WebApp.All.FirstOrDefault(a => a.Id == h.App)?.Name ?? "";

    public async Task<IReadOnlyList<Pick>> Started(int most, CancellationToken ct = default)
    {
        List<PlexItem> plex = [];
        if (window.Server is { } server)
            try { plex = (await server.GetHomeAsync(ct)).FirstOrDefault(h => h.IsResume)?.Metadata ?? []; }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
        return [.. WebShelf.Merge(plex, window.Shelf.Places).Take(most).Select(i => i.Web is { } web ? OfWeb(web) : OfPlex(i, null))];
    }

    public async Task<ScreenNow> Now()
    {
            var (at, length) = (TimeSpan.Zero, TimeSpan.Zero);
            if (window.Playback is { Active: true, Item: { } film } play)
            {
                (at, length) = (TimeSpan.FromMilliseconds(play.Time.At), TimeSpan.FromMilliseconds(play.Time.Length));
                return new(window.Tv.Said is null ? "Plex" : CableScreen.Card.Name, NameOf(film), film.Summary, true, at, length);
            }
            if (window.Web.App is { } app)
            {
                var on = await window.Web.FilmHere();
                if (on is not null) (at, length) = (TimeSpan.FromMilliseconds(Math.Max(0, on.Player.At)), TimeSpan.FromMilliseconds(Math.Max(0, on.Length)));
                return new(app.Name, on?.Title, null, on is not null, at, length);
            }
            var name = window.AtHome ? "Home" : window.Page is SearchScreen ? "Search" : window.AppOfPlugin?.Look.Name ?? "Plex"; // The search looks everywhere.
            if (window.Page is TitleScreen { Shown: { } item }) return new(name, NameOf(item), item.Summary, false, at, length);
            if (window.Page is FoundScreen { Shown: ({ Length: > 0 } title, var text) }) return new(name, title, text, false, at, length);
            return new(name, Browses is { Title: { } focus } b && focus != name && focus != b.Detail ? focus : null, null, window.InGame, at, length);
    }

    /// <summary>What is in focus on a page of its own, such as a title of Discover or a program of a channel. An app of a plugin says it for those who follow along in a party.</summary>
    private Browsing? Browses => window.AtHome ? null : window.Page switch
    {
        DiscoverScreen p => p.Looks(), AnimeScreen p => p.Looks(), AnimeTitleScreen p => p.Looks(), CableScreen p => p.Looks(), _ => window.AppOfPlugin is null ? null : window.Link.Said,
    };

    public async Task<ScreenStory> Story(CancellationToken ct = default)
    {
        if (window.Playback is { Active: true, Item: { } film } play)
        {
            var (whole, lines) = await play.Said(ct);
            return Of(film) with { Whole = whole, Lines = [.. lines.Select(l => (l.At, l.Text))] };
        }
        if (window.Web.App is not null)
        {
            if (await window.Web.FilmHere() is not { } on) return ScreenStory.None;
            var (whole, lines) = await window.Web.Said();
            return new() { Detail = on.Detail, Whole = whole, Lines = [.. lines.Select(l => (l.At, l.Text))] };
        }
        return window.Page is TitleScreen { Shown: { } item } ? Of(item) : Browses is { Detail: { Length: > 0 } detail } ? new() { Detail = detail } : ScreenStory.None;

        static ScreenStory Of(PlexItem i) => new()
        {
            Series = i.Type == "episode" ? i.GrandparentTitle : null, Season = i.Type == "episode" ? i.ParentIndex : null, Episode = i.Type == "episode" ? i.Index : null, Year = i.Year,
            Cast = [.. (i.Role ?? []).Where(r => r.Tag.Length > 0).Take(20).Select(r => (r.Tag, r.Role ?? ""))],
        };
    }

    // ---- The player ----

    public async Task<PlayerInfo?> Player(CancellationToken ct = default)
    {
        if (window.Playback is { Active: true } play)
        {
            PlayerChoice? Of(string name, List<Playback.TrackChoice> all) => all.Count < 2 ? null : new(name, all.FirstOrDefault(c => c.Current)?.Label ?? "", [.. all.Select(c => c.Label)]);
            return new()
            {
                Moves = play.Started && !window.Together.Fixed, Best = "This is the original file, played untouched, and the best version of it in the library.", Facts = play.Facts(), Chapters = play.ChapterList,
                Choices = [.. new[] { Of("Subtitles", play.SubtitleChoices()), Of("Audio", play.AudioChoices()) }.OfType<PlayerChoice>()],
            };
        }
        if (window.Web.App is not { } app || await window.Web.FilmHere() is not { } film) return null;
        var o = await window.Web.Controls();
        var choices = new List<PlayerChoice>();
        foreach (var c in List(o, "choices"))
            if (Text(c, "name") is { Length: > 0 } name && !(name == "Speed" && window.Together.Party is not null)) // Everybody in a party watches at one speed.
                choices.Add(new(name, Text(c, "now"), [.. List(c, "options").Where(x => x.ValueKind == JsonValueKind.String).Select(x => Short(x.GetString()!))]));
        return new()
        {
            Moves = !film.Fixed && !window.Together.Fixed, Choices = choices, Best = choices.Any(c => c.Name == "Quality") ? "" : $"{app.Name} chooses the quality by itself, by the connection, the plan of the account and what the PC and the screen can do.",
            Facts = [.. List(o, "facts").Select(f => (Text(f, "name"), Text(f, "value"))).Where(f => f.Item2.Length > 0)],
            Chapters = [.. List(o, "chapters").Where(c => c.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Number && at.GetDouble() is >= 0 and < 360000).Select(c => (TimeSpan.FromSeconds(c.GetProperty("at").GetDouble()), Text(c, "title")))],
        };

        // It is as much a claim of the page as its title.
        static IEnumerable<JsonElement> List(JsonElement? of, string name) => of is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().Take(200).Where(x => x.ValueKind is JsonValueKind.Object or JsonValueKind.String) : [];
        static string Text(JsonElement of, string name) => of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var t) && t.ValueKind == JsonValueKind.String ? Short(t.GetString()!) : "";
        static string Short(string s) => s[..Math.Min(s.Length, 200)];
    }

    public async Task<(bool Whole, IReadOnlyList<(TimeSpan At, string Text)> Lines)> Script(CancellationToken ct = default)
    {
        var (whole, lines) = window.Playback.Active ? await window.Playback.Script(ct) : window.Web.App is null ? (false, []) : await window.Web.AllSaid();
        return (whole, [.. lines.Select(l => (l.At, l.Text))]);
    }

    private const string Hosts = "Only the host of the party can do that.";

    public async Task<string?> Seek(TimeSpan at, bool plays)
    {
        if (at < TimeSpan.Zero) at = TimeSpan.Zero;
        var to = (long)at.TotalMilliseconds;
        if (window.Together.Fixed) return Hosts;
        if (window.Playback is { Active: true } play)
        {
            if (!play.Started) return "It hasn't started yet.";
            if (play.Time.Length > 0 && to >= play.Time.Length) return "It isn't that long.";
            play.Put(!plays && play.Paused, to);
            return null;
        }
        if (await window.Web.FilmHere() is not { } film) return "Nothing is playing.";
        if (film.Fixed) return "This can't be moved. It may be live.";
        if (film.Length > 0 && to >= film.Length) return "It isn't that long.";
        window.Web.Put(!plays && film.Player.Paused, to);
        // A page can refuse without a word, such as during an ad.
        for (var i = 0; i < 12; i++)
        {
            await Task.Delay(250);
            if (await window.Web.FilmHere() is { } now && Math.Abs(now.Player.At - to) < 15_000) return null;
        }
        return "The player didn't go there. An ad may be on.";
    }

    public async Task<string?> Choose(string name, string option)
    {
        if (window.Playback is { Active: true } play)
        {
            var all = name switch { "Subtitles" => play.SubtitleChoices(), "Audio" => play.AudioChoices(), _ => [] };
            if (all.FirstOrDefault(c => c.Label == option) is not { } one) return "There is no such choice now.";
            one.Pick();
            return null;
        }
        if (name == "Speed" && window.Together.Party is not null) return "Everybody in a party watches at one speed.";
        return window.Web.App is not null && await window.Web.FilmHere() is not null && await window.Web.Choose(name, option) ? null : "There is no such choice now.";
    }

    public Task<IPopups?> Popups(string name) => window.Popups.Begin(name);
    public Task<IReadOnlyList<FilmFrame>> Frames(IReadOnlyList<TimeSpan> at, bool sharp, CancellationToken ct = default) => window.Playback.Frames(at, sharp, ct);
    public bool HasFrames => window.Playback.HasFrames;

    private static string NameOf(PlexItem i) => i.Type == "episode" ? $"{i.GrandparentTitle}: {i.Title} (season {i.ParentIndex}, episode {i.Index})" : i.Title;

    // ---- What it does ----

    public bool HasQueue => window.Together.MayAdd;
    public Task<string?> Open(Pick pick) => _known.TryGetValue(pick.Id, out var k) ? k.Open() : Gone;
    public Task<string?> Play(Pick pick) => _known.TryGetValue(pick.Id, out var k) ? (k.Play ?? k.Open)() : Gone;

    public Task<string?> Play(Pick pick, TimeSpan? at, Task? ready = null)
    {
        if (!_known.TryGetValue(pick.Id, out var k)) return Gone;
        if (at < TimeSpan.Zero) at = TimeSpan.Zero;
        if (k.Plex is { Type: "movie" or "episode" } i && at is { } from) return OnPage(() => window.Play(i, false, (long)from.TotalMilliseconds));
        if (k.Web is { } w) return Do(() => window.Watch(at is { } t ? w with { At = t.TotalSeconds } : w, ready));
        return Play(pick);
    }

    public async Task<Pick> Mine(Pick pick, CancellationToken ct = default)
    {
        if (window.Server is not { } server || !_known.TryGetValue(pick.Id, out var k) || k.Plex is not null || k.Web is not null || pick.Kind is not (PickKind.Film or PickKind.Series)) return pick;
        try
        {
            var number = k.Tmdb is null ? null : await k.Tmdb();
            var title = new CatalogTitle { Type = pick.Kind == PickKind.Series ? "show" : "movie", Title = pick.Title, Year = pick.Year, TmdbId = number?.Id };
            // Whichever knows it first.
            List<Task<IEnumerable<PlexItem>>> asked = [Whole(), Sought()];
            while (asked.Count > 0)
            {
                var one = await Task.WhenAny(asked).WaitAsync(TimeSpan.FromSeconds(4), ct);
                asked.Remove(one);
                if (one.IsCompletedSuccessfully && (Catalog.InPlex(title, one.Result) ?? Misdated(title, one.Result)) is { } same) return OfPlex(same, null) with { Year = pick.Year ?? same.Year };
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested && (Errors.IsNetwork(e) || e is TimeoutException or InvalidOperationException)) { }
        return pick;

        async Task<IEnumerable<PlexItem>> Whole() => await Everything(ct);
        async Task<IEnumerable<PlexItem>> Sought() => (await server.SearchAsync(pick.Title, ct)).SelectMany(h => h.Metadata!);
    }

    /// <summary>The last film that was read ahead. Somebody who looks for a part of it asks more than once.</summary>
    private (string Id, Task<AheadScript?> Script)? _ahead;

    public async Task<AheadScript?> Ahead(Pick pick, CancellationToken ct = default)
    {
        if (window.Server is not { } server || !_known.TryGetValue(pick.Id, out var k) || k.Plex is not { Type: "movie" or "episode" } item) return null;
        if (_ahead is not { } a || a.Id != item.RatingKey || a.Script.IsFaulted || a.Script.IsCanceled) _ahead = a = (item.RatingKey, Read());
        return await a.Script.WaitAsync(ct);

        async Task<AheadScript?> Read()
        {
            if (await server.GetItemAsync(item.RatingKey) is not { } full || MediaChoice.Best(full) is not { } choice) return null;
            var (whole, lines) = await FilmScript.Best(choice.SubtitlesInVlc(), choice.CurrentSubtitle, full.Duration, FilmScript.Language, s => FilmScript.Read(server, choice.Part.Key, s, VlcEngine.Log, CancellationToken.None));
            if (lines.Count == 0) VlcEngine.Log($"no lines of the film to look in: {FilmScript.Why(choice.SubtitlesInVlc())}");
            return new(whole, [.. lines.Select(l => (l.At, l.Text))], full.Chapter is { Count: > 1 } all ? [.. all.Select(c => (TimeSpan.FromMilliseconds(c.StartTimeOffset), c.Name))] : [], TimeSpan.FromMilliseconds(full.Duration));
        }
    }
    private static Task<string?> Gone => Task.FromResult<string?>("It can't be found any more. Ask again.");
    public Task<string?> Search(string words) => window.Search(words, null);
    public Task<string?> Search(string words, string? app) => window.Search(words, app is null || app == "plex" || WebApp.All.Any(a => a.Id == app) ? app : null);

    public async Task<string?> Queue(Pick pick)
    {
        if (!_known.TryGetValue(pick.Id, out var k)) return await Gone;
        if (!HasQueue) return "You can't add to a queue right now.";
        if (k.Item is null || await k.Item() is not { } item) return "This can't be added to the queue.";
        window.Together.AddToQueue(item);
        return null;
    }

    private async Task<string?> OnPage(Action open)
    {
        if (await window.ToPages() is { } wrong) return wrong;
        open();
        return null;
    }

    private static Task<string?> Do(Action open) { open(); return Task.FromResult<string?>(null); }

    // ---- The library, and what comes into it ----

    public async Task<IReadOnlyList<Pick>> Owned(OwnedWish wish, CancellationToken ct = default)
    {
        if (window.Server is not { } server) return [];
        var all = await server.GetOwnedAsync(wish.Series ? "show" : "movie", wish.Person, ct).WaitAsync(TimeSpan.FromSeconds(15), ct);
        static int Lines(PlexItem i) => i.Media?.Max(m => Height(m)) ?? 0;
        return [.. from i in all
            where (wish.Genre is null || i.Genres.Contains(wish.Genre, StringComparer.OrdinalIgnoreCase)) && (wish.FromYear is not { } first || i.Year >= first) && (wish.ToYear is not { } last || i.Year <= last)
            group i by i.GuidUri is { Length: > 0 } same ? same : i.RatingKey into copies // A 4K copy is often in a library of its own.
            let best = copies.MaxBy(Lines)
            where !wish.Below4K || Lines(best) < 2160
            orderby best.Year ?? 0 descending, best.Title
            select Remember(best, best.Media?.MaxBy(Height))];

        Pick Remember(PlexItem i, PlexMedia? m) => OfPlex(i, null) with { Quality = m is null ? "" : Height(m) switch { >= 2160 => "4K", >= 1080 => "1080p", >= 720 => "720p", > 0 => "SD", _ => "" }, Bytes = m?.Part?.Sum(p => p.Size) ?? 0 };
    }

    private static int Height(PlexMedia m) => OwnCopies.Lines(m);

    private static Task<(string, int)?> Number(bool series, int? id) => Task.FromResult<(string, int)?>(id is > 0 and var n ? (series ? "tv" : "movie", n) : null);

    private async Task<(string Type, int Id)?> NumberOf(PlexItem i)
    {
        var id = i.TmdbId ?? (Atlas.Shipped.OfPlex(PlexOnline.IdOf(i.GuidUri)) is >= 0 and var a ? Atlas.Shipped.Titles[a].Tmdb : 0);
        if (id <= 0 && window.Server is { } server) id = (await server.GetItemAsync(i.RatingKey))?.TmdbId ?? 0;
        return await Number(i.Type == "show", id);
    }

    public string? Downloader => window.Downloads?.Name;
    private static string KeyOf(string type, int id) => $"{type}:{id}";

    /// <summary>The errors of the plugin say in its own words what is wrong, which is told as those of the network are.</summary>
    private static async Task<T> Ask<T>(IDownloadSource from, Func<Task<T>> ask)
    {
        try { return await ask(); }
        catch (Exception e) when (Errors.IsNetwork(e) && e is not OperationCanceledException) { throw new System.Net.Http.HttpRequestException(from.Why(e), e); }
    }

    public async Task<DownloadOffer?> Offers(Pick pick, CancellationToken ct = default)
    {
        if (window.Downloads is not { } from || !_known.TryGetValue(pick.Id, out var k) || k.Tmdb is null || await k.Tmdb() is not { } t) return null;
        var title = await Ask(from, () => from.TitleAsync(t.Type, t.Id, ct));
        return new(KeyOf(t.Type, t.Id), [.. (title.Options ?? []).Select(o => (o.Id, o.Label))], title.Progress is { } p ? OfDownload(p) with { Key = KeyOf(t.Type, t.Id) } : null);
    }

    public async Task<string?> Download(Pick pick, string option, CancellationToken ct = default)
    {
        if (window.Downloads is not { } from) return "Nothing that downloads is connected.";
        if (!_known.TryGetValue(pick.Id, out var k)) return await Gone;
        if (k.Tmdb is null || await k.Tmdb() is not { } t) return "This can't be downloaded.";
        try
        {
            var wrong = await from.ActAsync(t.Type, t.Id, option, ct);
            if (wrong is null) window.Lesser.Ordered(t.Type, t.Id, option);
            return wrong;
        }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { return from.Why(e); }
    }

    public async Task<IReadOnlyList<DownloadNow>> Downloading(CancellationToken ct = default)
    {
        if (window.Downloads is not { } from) return [];
        var list = await Ask(from, () => from.ProgressAsync(ct));
        return [.. list.Items.Concat(list.Recent ?? []).Select(OfDownload).DistinctBy(d => d.Key)];
    }

    private DownloadNow OfDownload(DownloadProgress p)
    {
        var (item, done) = (p.ToItem(), p.Stage == "available");
        var pick = Keep($"tmdb:{p.Type}:{p.Id}", id => new Pick(id, p.Type == "tv" ? PickKind.Series : PickKind.Film, p.Title)
        {
            Year = int.TryParse(p.Year, out var y) ? y : null, Picture = Web(FoundTitle.Picture(p.Poster, "w342")),
        }, () => OnPage(() => Shell.Open(new FoundScreen(Shell, p.Type, p.Id, null, item, false))), tmdb: () => Number(p.Type == "tv", p.Id));
        var line = p.Describe(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return new(KeyOf(p.Type, p.Id), pick, done ? 1 : p.Stage == "downloading" ? Math.Clamp(p.Percent ?? 0, 0, 1) : null, done ? "In your Plex" : p.Short, done) { Detail = done ? p.Quality ?? "" : line.StartsWith(p.Short, StringComparison.Ordinal) ? line[p.Short.Length..].Trim(' ', '·') : line };
    }

    // ---- What becomes a pick ----

    private Pick Keep(string key, Func<string, Pick> make, Func<Task<string?>> open, Func<Task<string?>>? play = null, Func<Task<PartyItem?>>? item = null, Func<Task<(string Type, int Id)?>>? tmdb = null, PlexItem? plex = null, WebPlace? web = null)
    {
        return _known.Keep(key, id => new(make(id) with { Plays = play is not null }, open, play, item, tmdb, plex, web), key.StartsWith("game:", StringComparison.Ordinal)).Pick;
    }

    /// <summary>What starts it, for somebody who shows it for a long time. It works also when it was forgotten here meanwhile.</summary>
    internal Func<Task<string?>>? Starts(Pick pick) => _known.TryGetValue(pick.Id, out var k) ? k.Play ?? k.Open : null;

    private static DateTime Local(long unix) => DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
    private static int? DaysSince(DateTime when) => Math.Max(0, (int)(DateTime.Now - when).TotalDays);
    private static Func<int, CancellationToken, Task<BitmapSource?>>? Web(string? url) => url is null ? null : (w, ct) => ImageLoader.Web.LoadAsync(url, w, ct);

    private Pick OfPlex(PlexItem i, CatalogTitle? also, AtlasTitle? atlas = null)
    {
        var (episode, images) = (i.Type == "episode", window.Images);
        var picture = episode ? i.Thumb ?? i.Art : i.Thumb;
        return Keep($"plex:{i.RatingKey}", id => new Pick(id, episode ? PickKind.Episode : i.Type == "show" ? PickKind.Series : PickKind.Film, episode ? i.GrandparentTitle ?? i.Title : i.Title)
        {
            Year = i.Year, Detail = episode ? $"S{i.ParentIndex} E{i.Index} · {i.Title}" : "", About = i.Summary ?? also?.Description ?? "", Mine = true, Where = "Your Plex", Wide = episode,
            Genres = i.Genres.Any() ? [.. i.Genres] : also?.Genres ?? (atlas is null ? [] : GenresOf(atlas)), Minutes = i.Duration > 0 ? (int)(i.Duration / 60000) : also?.Minutes ?? atlas?.Minutes ?? 0,
            Rating = i.AudienceRating ?? i.Rating ?? also?.Imdb, SeenDays = i.LastViewedAt > 0 ? DaysSince(Local(i.LastViewedAt)) : null,
            Progress = i.Duration > 0 && i.ViewOffset > 0 ? Math.Clamp(i.ViewOffset / (double)i.Duration, 0, 1) : null,
            Picture = picture is null || images is null ? null : (w, ct) => images.LoadAsync(PlexServer.ImagePath(picture, w, episode ? w * 9 / 16 : w * 3 / 2), w, ct),
        },
        () => OnPage(() => { if (episode) Shell.Play(i); else Details.Open(Shell, i); }),
        i.Type is "movie" or "episode" ? () => OnPage(() => Shell.Play(i)) : null, () => window.Together.Named(i), i.Type is "movie" or "show" ? () => NumberOf(i) : null, i);
    }

    private Pick OfCatalog(CatalogTitle t) => Keep($"catalog:{t.Id}", id => new Pick(id, t.Type == "show" ? PickKind.Series : PickKind.Film, t.Title)
    {
        Year = t.Year, About = t.Description, Genres = t.Genres, Minutes = t.Minutes, Rating = t.Imdb, Where = string.Join(", ", t.Platforms.Take(3).Select(p => p.Service)), Picture = Web(t.Poster),
    }, () => OnPage(() => Shell.Open(new FoundScreen(Shell, t.Type == "show" ? "tv" : "movie", t.TmdbId ?? 0, null, t.ToItem(), false, t))), tmdb: () => Number(t.Type == "show", t.TmdbId));

    private Pick OfWeb(WebPlace p) => Keep(p.Key, id => new Pick(id, p.App == "youtube" ? PickKind.Video : p.IsSeries ? PickKind.Series : PickKind.Film, p.Title)
    {
        Detail = p.Detail, About = p.About, Minutes = (int)Math.Round(p.Length / 60), Where = WebApp.All.FirstOrDefault(a => a.Id == p.App)?.Name ?? "", Wide = true, Picture = Web(p.Image),
        Progress = p is { At: > 0, Length: > 0 } ? Math.Clamp(p.At / p.Length, 0, 1) : null,
    }, () => Do(() => Shell.Watch(p)), () => Do(() => Shell.Watch(p)), () => Task.FromResult(Together.Of(p)), web: p);

    private Pick OfAtlas(Finds finds, int index, int? days)
    {
        var t = finds.Atlas.Titles[index];
        var posters = PostersOf(finds);
        return Keep($"atlas:{index}", id => new Pick(id, t.Series ? PickKind.Series : PickKind.Film, t.Name)
        {
            Year = t.Year > 0 ? t.Year : null, Genres = GenresOf(t), Minutes = t.Minutes, SeenDays = days, Picture = (w, ct) => posters.LoadAsync(index, w > 200, ct),
        }, () => OnPage(() => Shell.Open(new FoundScreen(Shell, t.Series ? "tv" : "movie", t.Tmdb, t.PlexId.Length > 0 ? t.PlexId : null, new FoundTitle { Type = t.Series ? "tv" : "movie", Id = t.Tmdb, PlexId = t.PlexId.Length > 0 ? t.PlexId : null, Title = t.Name, Year = t.Year > 0 ? t.Year.ToString() : "" }.ToItem(), false))), tmdb: () => Number(t.Series, t.Tmdb));
    }

    private Pick OfHistory(WatchedTitle h) => Keep($"seen:{h.App}:{h.Id}", id => new Pick(id, h.Series ? PickKind.Series : PickKind.Film, h.Title)
    {
        Year = h.Year, Where = NameOf(h), SeenDays = h.Estimated ? null : DaysSince(Local(h.When)), Detail = h.Last ?? "", Picture = PosterOf(h),
    }, async () =>
    {
        try
        {
            var found = await window.Catalog.SearchAsync(h.Title);
            if (Catalog.Same(found, h.Series ? "show" : "movie", h.Title, h.Year, null) is { } t) return await Open(OfCatalog(t));
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return "Can't look this up right now. Check the internet connection."; }
        return await Search(h.Title);
    });

    private Pick OfGame(PluginApp app, AppGame g) => Keep($"game:{app.Id}:{g.Id}", id => new Pick(id, PickKind.Game, g.Title)
    {
        Detail = g.Detail, About = g.About, Genres = g.Genre.Length > 0 ? [g.Genre] : [], Year = g.Year, Where = app.Look.Name, Mine = true, Wide = g.Wide, Picture = g.Picture, SeenDays = g.Played is { } p ? DaysSince(p.ToLocalTime()) : null,
    }, () => Do(() => window.OpenPlugin(app with { Open = g.Open })), () => Do(() => window.OpenPlugin(app with { Open = g.Open })));

    private static IReadOnlyList<string> GenresOf(AtlasTitle t) => [.. Atlas.Shipped.Genres.Where((_, i) => (t.Genres >> i & 1) != 0)];

    // ---- Where it looks ----

    private List<(PluginApp App, AppGame Game)> AllGames()
    {
        var all = new List<(PluginApp, AppGame)>();
        foreach (var app in window.Plugins.Apps)
        {
            if (app.Games is not { } games) continue;
            try { all.AddRange(games().Select(g => (app, g))); }
            catch (Exception e) when (window.Plugins.Blame(e)) { }
        }
        return all;
    }

    /// <summary>All games there are, each with the app it is in.</summary>
    internal IReadOnlyList<(PluginApp App, AppGame Game, Pick Pick)> Playable() => [.. AllGames().Select(g => (g.App, g.Game, OfGame(g.App, g.Game)))];

    private List<Pick> Games(string words, int most) =>
        [.. AllGames().Select(g => (g.App, g.Game, Fits: GameWords.Fits(words, g.Game.Title, $"{g.Game.Detail} {g.Game.Genre}", g.Game.About))).Where(g => g.Fits > 0).OrderByDescending(g => g.Fits).ThenBy(g => g.Game.Title).Take(most).Select(g => OfGame(g.App, g.Game))];

    private async Task<List<PlexItem>> Library(CancellationToken ct) => [.. (await Everything(ct)).Where(KnownTitles.Is)];
    /// <summary>With what Plex could not match, which only somebody who says its name is shown.</summary>
    private async Task<List<PlexItem>> Everything(CancellationToken ct)
    {
        if (window.Server is not { } server) return [];
        if (_library is not { } l || l.Of != server || DateTime.UtcNow - l.Read > LibraryFresh || l.All.IsFaulted || l.All.IsCanceled)
        {
            async Task<List<PlexItem>> Read() { var (films, shows) = await server.GetWholeLibraryAsync(CancellationToken.None, unmatched: true); return [.. films, .. shows]; }
            _library = l = (server, DateTime.UtcNow, Read());
        }
        // A large library may take longer the first time. It goes on being read, and is there for the next question.
        try { return await l.All.WaitAsync(Patience, ct); }
        catch (Exception e) when ((Errors.IsNetwork(e) || e is TimeoutException) && !ct.IsCancellationRequested) { return []; }
    }

    private static int AtlasOf(Atlas atlas, PlexItem i) =>
        atlas.OfPlex(PlexOnline.IdOf(i.GuidUri)) is var a and >= 0 ? a : i.TmdbId is { } id ? atlas.OfTmdb(i.Type == "show", id) : atlas.OfName(i.Title, i.Year, i.Type == "show");

    /// <summary>What was watched, as Discover knows it. It is only compared with here, and goes nowhere.</summary>
    private async Task<List<(int Title, DateTime? When)>> Watched(CancellationToken ct)
    {
        var atlas = Atlas.Shipped;
        var all = window.Seen.Titles.Select(h => (Title: atlas.OfName(h.Title, h.Year, h.Series), When: h.Estimated ? (DateTime?)null : Local(h.When))).ToList();
        all.AddRange((await Library(ct)).Where(i => i.LastViewedAt > 0).Select(i => (AtlasOf(atlas, i), (DateTime?)Local(i.LastViewedAt))));
        return [.. all.OrderByDescending(t => t.When ?? DateTime.MinValue)];
    }
}
