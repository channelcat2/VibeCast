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

    /// <param name="help">Lets the assistant name titles as well. That takes some seconds.</param>
    /// <returns>Null for the prizes when nothing was found, with the reason.</returns>
    public async Task<(List<Prize> Prizes, bool Helped, string? Wrong)> FillAsync(PrizeWish wish, int shuffle, bool help, CancellationToken ct)
    {
        List<(int Title, string Why)> named = [];
        List<Pick> videos = [];
        string? wrong = null;
        var helped = help ? Help(wish, ct) : Task.FromResult<List<(int Title, string Why)>>([]);
        try
        {
            if (wish.Kind == PrizeKind.Video) videos.AddRange(await window.Guide.Videos(new VideoWish(wish.Words) { Most = Many }, ct));
            else if (!wish.Clear && wish.Words.Length > 0)
            {
                // Words that say nothing to the map may still be a name, or something that videos are about.
                named.AddRange(_names.Value.Find(wish.Words, 8).Select(t => (t, "")));
                videos.AddRange(await window.Guide.Videos(new VideoWish(wish.Words) { Most = Many / 2 }, ct));
            }
            else if (wish.Id == Mix && !Pretends) videos.AddRange(await window.Guide.Videos(new VideoWish("short film") { Order = VideoOrder.MostSeen, Since = VideoAge.Month, Most = 5 }, ct));
        }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { if (wish.Kind == PrizeKind.Video) wrong = "YouTube can't be reached right now. Try again in a few minutes."; }
        ct.ThrowIfCancellationRequested();

        List<int> titles = [];
        if (wish.Kind != PrizeKind.Video && wish.Clear)
        {
            var mine = wish.Mine ? await Mine(ct) : null;
            if (wish.Mine && mine!.Count == 0) wrong = "Nothing in your Plex library was found. Connect to Plex, or choose something else.";
            titles = await Task.Run(() => _pool.Fill(wish, Many - videos.Count, shuffle, mine), ct);
        }
        var extra = await helped;
        ct.ThrowIfCancellationRequested();
        // What the assistant named comes first, and the map fills the rest.
        named = [.. extra, .. named];
        titles = [.. named.Select(n => n.Title).Concat(titles).Distinct().Take(Math.Max(0, Many - videos.Count))];
        var why = named.GroupBy(n => n.Title).ToDictionary(g => g.Key, g => g.First().Why);

        var chance = new Random(shuffle);
        var worth = titles.Select(t => _pool.Worth(t) + (extra.Any(e => e.Title == t) ? 0.06f : 0)).Concat(videos.Select((v, i) => videos.Count > titles.Count ? 1 - i / (float)videos.Count * 0.7f + chance.NextSingle() * 0.3f : 0.12f + chance.NextSingle() * 0.3f)).ToList();
        var rare = PrizeOdds.Rate(worth);
        var all = titles.Select((t, i) => OfTitle(t, rare[i], why.GetValueOrDefault(t, ""))).Concat(videos.Select((v, i) => OfVideo(v, rare[titles.Count + i]))).ToList();
        return (all, extra.Count > 0, all.Count > 0 ? null : wrong ?? "Nothing fits that. Try fewer or other words.");
    }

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

    public Prize OfTitle(int title, Rarity rarity, string why = "")
    {
        var f = finds[title];
        var genres = f.Atlas is { } a ? Enumerable.Range(0, finds.Atlas.Genres.Length).Where(g => (a.Genres >> g & 1) != 0).OrderByDescending(g => g == a.Main).Take(2).Select(g => finds.Atlas.Genres[g]) : [];
        var line = new[] { !f.Series && f.Atlas is { Minutes: > 0 } m ? Ui.Duration(m.Minutes * 60000L) : "" }.Concat(genres).Where(s => s.Length > 0).ToList();
        if (!_pictures.TryGetValue(title, out var picture))
            _pictures[title] = picture = new(async ct => await _posters.LoadAsync(title, true, ct) is { } p ? FairArt.Poster(p) : await _posters.LoadAsync(title, false, ct) is { } small ? FairArt.Poster(small) : null);
        return new()
        {
            Key = $"title:{title}", Name = f.Found?.Title ?? f.Name, Title = title, Rarity = rarity, Colour = f.Colour, Why = why, Picture = picture, Poster = ct => _posters.LoadAsync(title, true, ct),
            Detail = string.Join("   ·   ", new[] { f.Series ? "Series" : "Film", f.Year > 0 ? f.Year.ToString() : "" }.Concat(line).Where(s => s.Length > 0)),
            Kind = f.Series ? CraneKindOf.Series : CraneKindOf.Film, Year = f.Year > 0 ? f.Year : null, Story = f.Found?.Overview ?? "", Line = string.Join(" · ", line),
        };
    }

    private static Prize OfVideo(Pick v, Rarity rarity)
    {
        var r = new Random(v.Title.Sum(c => c));
        Vector3 colour = new(0.35f + r.NextSingle() * 0.5f, 0.15f + r.NextSingle() * 0.35f, 0.25f + r.NextSingle() * 0.5f);
        async Task<BitmapSource?> Load(CancellationToken ct) => v.Picture is null ? null : await v.Picture(480, ct);
        return new() { Key = $"video:{v.Id}", Name = v.Title, Video = v, Rarity = rarity, Colour = colour, Kind = CraneKindOf.Video, Year = v.Year, Story = v.About, Line = v.Detail, Detail = string.Join("   ·   ", new[] { "Video", v.Detail }.Where(s => s.Length > 0)), Poster = Load, Picture = new(async ct => await FairArt.Video(await Load(ct), v.Title, v.Detail, colour, ct)) };
    }
}
