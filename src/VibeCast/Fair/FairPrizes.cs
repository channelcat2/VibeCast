using System.Numerics;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Whether the assistant took part: it wasn't asked, there is none, it didn't answer, or it did.</summary>
internal enum Helped { Not, Nobody, Failed, Yes, TakenBack }

/// <summary>What is in a ticket.</summary>
/// <param name="Name">What the assistant calls it, or empty.</param>
/// <param name="Wrong">With prizes, what is not quite as asked for. Without any, why there are none.</param>
/// <param name="Said">Why the assistant had nothing, if it said so.</param>
internal sealed record Filled(List<Prize> All, Helped How, string Name, string? Wrong, string? Said = null)
{
    /// <summary>The assistant judged them: the parts of the wish, or one for all of it. Null when numbers alone say what is rare.</summary>
    public IReadOnlyList<PrizeGroup>? Story { get; init; }
    /// <summary>Keeps the shares of those parts from pack to pack. Null when there is only one.</summary>
    public PackDealer? Dealer { get; init; }
    /// <summary>The cards of one pack, the best one last.</summary>
    public List<Prize> Open(IReadOnlySet<int> taken, PrizeLuck luck) => [.. (Dealer is { } d ? d.Open(Rarities, Random.Shared, taken, luck) : PrizeOdds.Open(Rarities, Random.Shared, taken, luck)).Select(i => All[i])];
    /// <summary>What a game with so many places has in it.</summary>
    public List<Prize> Some(int places, IReadOnlySet<int> taken, PrizeLuck luck) => [.. (Dealer is { } d ? d.Some(Rarities, places, Random.Shared, taken, luck) : PrizeOdds.Some(Rarities, places, Random.Shared, taken, luck)).Select(i => All[i])];
    private List<Rarity> Rarities => [.. All.Select(p => p.Rarity)];
}

/// <summary>The assistant understood that they don't want it any more.</summary>
internal sealed class WishTakenBack : Exception; // No cancelled request, which would count as a network that failed.

/// <summary>Finds what can be won: titles of the map of Discover, what is in the library, videos and games. An assistant can choose too.</summary>
internal sealed class FairPrizes(MainWindow window, Finds finds, Taste taste)
{
    /// <summary>So many are in a selection.</summary>
    public const int Many = 40;
    private readonly PrizePool _pool = new(finds.Atlas, taste);
    private readonly Lazy<AtlasSearch> _names = new(() => new(finds.Atlas));
    private readonly Posters _posters = new(finds, window.Online);
    private readonly Dictionary<(int Title, string App, bool Middle), FairPicture> _pictures = [];
    private Task<HashSet<int>>? _mine;
    private PlexServer? _mineOf;

    public PrizeWish Read(string said) => PrizeWish.Read(SpokenChange.Last(said), finds.Atlas, n => _names.Value.Find(n, 1) is [var i, ..] ? i : -1) with { Asked = said.Trim() };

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
    public PrizeRule Rule => PrizeRules.Rule(window.Settings.FairRule);
    public PrizeLuck Luck => PrizeRules.Luck(window.Settings.FairLuck);

    /// <summary>A ticket of somebody's own belongs to what is chosen, and its sources are still there.</summary>
    public bool Shows(PackKind own)
    {
        var there = There().Select(t => t.Id).ToHashSet();
        return own.From.All(f => PrizeSources.Groups.Contains(f) || there.Contains(f)) && PrizeSources.Covers(Sources, own.From);
    }
    /// <summary>Where a new ticket belongs, by what was found for it.</summary>
    public static List<string> Belongs(PackKind kind, List<Prize> all) => PrizeSources.Of(kind.From, kind.Wish.Mine, all.Any(p => p.Title >= 0), all.Any(p => p.Title < 0 && p.Video is not { Kind: PickKind.Game }),
        all.Where(p => p.Title < 0 && p.Video is { Kind: PickKind.Game }).Select(p => p.App));
    /// <summary>The signs of the apps of a ticket, for its picture.</summary>
    public List<FairMark> Marks(PackKind own) => [.. own.From.Where(f => !PrizeSources.Groups.Contains(f)).Take(4).Select(f => MarkOf(f)).OfType<FairMark>()];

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

    /// <summary>For somebody's own words there is always something to play for, if there is anything at all, and it is said what it is.</summary>
    /// <param name="help">Asks the assistant what the wish means, and lets it choose. That takes some seconds.</param>
    /// <param name="only">The sources of a ticket that has its own. Otherwise it goes with those that are chosen.</param>
    public async Task<Filled> FillAsync(PrizeWish wish, int shuffle, bool help, IReadOnlyList<string> only, CancellationToken ct)
    {
        var first = await FitsAsync(wish, shuffle, help, only, ct);
        if (first.All.Count > 0) return first;
        (Filled Of, string Says)? best = null;
        if (wish.Asked.Length > 0)
            foreach (var (looser, says) in wish.Looser())
            {
                var found = await FitsAsync(looser, shuffle, false, only, ct);
                if (found.All.Count > (best?.Of.All.Count ?? 0)) best = (found, says);
                if (found.All.Count >= PrizeOdds.PackSize) break;
            }
        VlcEngine.Log($"fair: nothing fit a wish for {wish.Kind}, and {best?.Of.All.Count ?? 0} others came in its place");
        if (best is { } b) return b.Of with { How = first.How, Said = first.Said, Wrong = $"{first.Wrong} {b.Says}" };
        return first with { Wrong = first.Wrong switch { Nothing or NoGame => $"{first.Wrong} Try fewer or other words.", NotThere => $"{first.Wrong} Choose more under Prizes from, or try other words.", _ => first.Wrong } };
    }
    private const string Nothing = "Nothing was found that fits that.", NoGame = "None of your games fit that.", NotThere = "Nothing where your prizes come from fits that.";

    /// <returns>No prizes when nothing fits, with the reason.</returns>
    private async Task<Filled> FitsAsync(PrizeWish wish, int shuffle, bool help, IReadOnlyList<string> its, CancellationToken ct)
    {
        var (rule, there) = (Rule, There());
        var from = PrizeSources.Of(its.Count > 0 ? its : window.Settings.FairFrom, [.. there.Select(t => t.Id)]);
        string Of(string id) => there.FirstOrDefault(t => t.Id == id).Name ?? id;
        // Whoever asks for a game or a video gets one, whatever else they have chosen.
        if (wish.Kind == PrizeKind.Game && !PrizeSources.Gives(from, PrizeKind.Game)) from = [PrizeSources.Games];
        if (wish.Kind == PrizeKind.Video && !PrizeSources.Gives(from, PrizeKind.Video)) from = [PrizeSources.YouTube];
        if ((wish.Kind is PrizeKind.Film or PrizeKind.Series || wish.Mine) && !PrizeSources.Gives(from, PrizeKind.Film)) from = [PrizeSources.Video];
        var asked = wish.Asked.Length > 0;
        // In one's own words anything can be meant, so what was read from them only leads when nobody understands them better.
        var titled = (asked && wish.Kind == PrizeKind.Video || wish.Kind is not (PrizeKind.Video or PrizeKind.Game)) && PrizeSources.Gives(from, PrizeKind.Film);
        var filmed = !wish.Mine && wish.Kind is PrizeKind.Any or PrizeKind.Video && PrizeSources.Has(from, PrizeSources.YouTube);
        var chance = new Random(shuffle);
        var mine = wish.Kind is PrizeKind.Game or PrizeKind.Any && !wish.Mine && PrizeSources.Gives(from, PrizeKind.Game) ? Mine(from).OrderBy(_ => chance.Next()).ToList() : [];

        var (plan, how, said) = help ? await Understand(wish, titled, filmed, mine, ct) : (null, Helped.Not, null);
        ct.ThrowIfCancellationRequested();
        var planned = plan is not null && (plan.Titles.Count > 0 || plan.Searches.Count > 0 || plan.Games.Count > 0);
        if (planned) (titled, filmed) = (titled && (plan!.Titles.Count > 0 || !asked), filmed && (plan!.Searches.Count > 0 || !asked));
        else if (wish.Kind == PrizeKind.Video) titled = false;
        string? wrong = null;
        // The parts of the wish, when it has some.
        List<PrizeGroup> groups = planned && asked ? [.. plan!.Groups.Take(4).Select(g => new PrizeGroup(g.Name, (float)Math.Clamp(g.Share, 0.01, 1), (Rarity)Math.Clamp(g.From, 0, 4), (Rarity)Math.Clamp(g.To, 0, 4)))] : [];
        var parted = groups.Count > 1;

        // Where the titles have to be, unless they may be anywhere.
        Dictionary<int, string>? on = null;
        var named = planned ? [.. plan!.Titles.Select(t => (Title: Named(t), Why: Short(t.Why))).Where(t => t.Title >= 0).DistinctBy(t => t.Title)] : new List<(int Title, string Why)>();
        if (titled && (wish.Mine || !PrizeSources.Anywhere(from)))
        {
            List<string> places = wish.Mine ? [PrizeSources.Plex] : [.. from.Where(f => f == PrizeSources.Plex || PrizeSources.Services.ContainsKey(f))];
            (on, var lost) = await On(wish, places, shuffle, [.. named.Select(n => n.Title)], ct);
            if (lost.Count > 0) wrong = $"What is on {string.Join(" and ", lost.Select(Of))} can't be looked up right now.";
            else if (wish.Mine && on.Count == 0) wrong = "Nothing was found in your Plex library.";
            named = [.. named.Where(n => on.ContainsKey(n.Title))];
        }

        // They may be anywhere, but what is in the own library is worth saying. Nobody waits long for that.
        var plex = titled && on is null && there.Any(t => t.Id == PrizeSources.Plex) ? Mine(ct) : null;
        string At(int title) => on?.GetValueOrDefault(title) ?? (plex is { IsCompletedSuccessfully: true } p && p.Result.Contains(title) ? PrizeSources.Plex : "");

        // Words that say nothing to the map may still be a name, or something that videos are about.
        var vague = !planned && !wish.Clear && wish.Words.Length > 0 && wish.Kind == PrizeKind.Any;
        if (vague && titled) named.AddRange(_names.Value.Find(wish.Words, 8).Where(t => on is null || on.ContainsKey(t)).Select(t => (t, "")));

        List<PlayPrize> games = [];
        if (planned && asked) games = [.. plan!.Games.Where(i => i >= 0 && i < mine.Count).Distinct().Select(i => mine[i]).Take(Many)];
        else if (mine.Count > 0)
        {
            var fits = mine.Where(g => Fits(wish, g)).ToList();
            var only = wish.Kind == PrizeKind.Game || !titled && !filmed;
            // Whoever chose only games gets games, also for words that fit none.
            if (only && fits.Count == 0 && wish.Kind == PrizeKind.Any) fits = mine;
            games = [.. fits.Take(only ? Many : Many / 4)];
        }
        if (wish.Kind == PrizeKind.Game && games.Count == 0) wrong = mine.Count == 0 ? "No games were found. Add some in Retro games first." : NoGame;

        List<Pick> videos = [];
        List<Judged>? judged = null;
        if (filmed)
        {
            var only = !titled && games.Count == 0;
            var most = only ? Many : vague || planned && asked ? Many / 2 : Many / 4;
            var searches = planned && plan!.Searches.Count > 0 ? plan.Searches.Take(6).ToList() : [new VideoWish(wish.Words.Length > 0 && (wish.Kind == PrizeKind.Video || vague || !asked) ? wish.Words : asked ? wish.Asked : Clip(shuffle))];
            try
            {
                (videos, var few, judged) = await Videos(searches, asked ? wish.Asked : "", most, help && planned, groups, ct);
                if (few is { } n && only) wrong = n == 0 ? "Nothing on YouTube is quite that, so these are what comes closest." : $"Only {n} videos are quite that. The others come closest.";
            }
            catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { VlcEngine.Log($"fair: YouTube can't be searched, {e.GetType().Name}"); if (only) wrong = "YouTube can't be reached right now."; }
            ct.ThrowIfCancellationRequested();
        }

        var room = Math.Max(8, Many - videos.Count - games.Count);
        List<int> titles = [.. named.Select(n => n.Title)];
        // What the assistant chose for somebody's own words stays by itself. The map only fills up what is missing.
        if (titled && wish.Clear && !parted && (!(planned && asked) || titles.Count < Enough))
            titles = [.. titles.Concat(await Task.Run(() => _pool.Fill(wish, planned && asked ? Enough : room, shuffle, on?.Keys.ToHashSet()), ct)).Distinct()];
        titles = [.. titles.Take(room)];
        if (titled && titles.Count + videos.Count + games.Count is < PrizeOdds.PackSize and var short_ && on is { Count: > 0 })
        {
            // Better the nearest there is than half a pack, and it is said.
            titles = [.. titles.Concat(await Task.Run(() => _pool.Fill(new(wish.Name) { Kind = wish.Kind == PrizeKind.Video ? PrizeKind.Any : wish.Kind, Light = wish.Light, Tense = wish.Tense, Hidden = wish.Hidden, Think = wish.Think }, 16, shuffle, on.Keys.ToHashSet()), ct)).Distinct()];
            if (titles.Count > 0) wrong ??= short_ == 0 ? "Nothing there fits that exactly, so these are what comes closest." : $"Only {short_} fit exactly. The others come closest.";
        }
        var why = named.GroupBy(n => n.Title).ToDictionary(g => g.Key, g => g.First().Why);

        // Somebody who understands the wish says what is a thrill to win, unless they couldn't look at the videos.
        var story = planned && asked && (videos.Count == 0 || judged is not null);
        // Films, videos and games can't be measured with one another, so each is ranked among its own kind, and all have the same chance.
        var luck = new Random(shuffle);
        var worth = Ranks(titles.Select(t => _pool.Worth(t, rule) + (why.GetValueOrDefault(t, "").Length > 0 ? 0.06f : 0))).Concat(Ranks(videos.Select((v, i) => -(float)i))).Concat(Ranks(games.Select(g => Worth(g, rule, luck)))).Select(w => w + luck.NextSingle() * 0.01f).ToList();
        var rare = PrizeOdds.Rate(worth);
        if (plex is { IsCompleted: false }) await Task.WhenAny(plex, Task.Delay(1500, ct));
        ct.ThrowIfCancellationRequested();
        var best = planned && asked ? "the Assistant's choice" : "the search results";
        var made = titles.Select((t, i) => OfTitle(t, rare[i], why.GetValueOrDefault(t, ""), _pool.Why(t, rule), At(t), At(t) is { Length: > 0 } a ? Of(a) : ""))
            .Concat(videos.Select((v, i) => OfVideo(v, rare[titles.Count + i], i == 0 ? $"First in {best}" : $"Number {i + 1} in {best}")))
            .Concat(games.Select((g, i) => OfGame(g, rare[titles.Count + videos.Count + i], Why(g, rule)))).ToList();
        PackDealer? dealer = null;
        if (story && made.Count > 0)
        {
            if (groups.Count == 0) groups = [new(wish.Name, 1)];
            // What only fills up belongs to the part that there is most of.
            var most = groups.IndexOf(groups.MaxBy(g => g.Share)!);
            var part = plan!.Titles.Select(t => (Title: Named(t), t.Group)).Where(t => t.Title >= 0).DistinctBy(t => t.Title).ToDictionary(t => t.Title, t => t.Group);
            int In(int group) => group >= 0 && group < groups.Count ? group : most;
            for (var i = 0; i < made.Count; i++)
            {
                var at = i - titles.Count;
                if (at < 0) made[i].Group = In(part.GetValueOrDefault(titles[i], most));
                else if (at < videos.Count) (made[i].Group, made[i].Note) = at < judged!.Count ? (In(judged[at].Group), Short(judged[at].Why)) : (most, "");
                else made[i].Group = In(plan.GameGroups.ElementAtOrDefault(plan.Games.ToList().IndexOf(mine.IndexOf(games[at - videos.Count]))));
                made[i].Place = i;
            }
            Tell(made, groups);
            if (groups.Where((_, g) => made.All(p => p.Group != g)).ToList() is { Count: > 0 } none) wrong ??= $"Nothing was found for {string.Join(" and ", none.Select(g => $"“{g.Name}”"))}.";
            if (parted) dealer = new([.. made.Select(p => p.Group)], PrizeStory.Shares(groups, made.Select(p => p.Group)), new(shuffle));
            VlcEngine.Log($"fair: rated by the wish, {string.Join(" and ", made.GroupBy(p => p.Group).OrderBy(g => g.Key).Select(g => $"{g.Count()} from {g.Min(p => p.Rarity)} to {g.Max(p => p.Rarity)}"))}");
        }
        return new(made, how, planned && asked ? plan!.Name : "", made.Count > 0 ? wrong : wrong ?? (on is null ? Nothing : NotThere), said) { Story = story && made.Count > 0 ? groups : null, Dealer = dealer };
    }
    private const int Enough = 12;

    /// <summary>Rarity by the parts of a wish and the order the assistant gave. A rule that somebody chose themselves goes before that order, where it can be measured.</summary>
    private void Tell(List<Prize> all, IReadOnlyList<PrizeGroup> groups)
    {
        var (rule, luck) = (Rule, new Random(all.Count));
        var games = all.Any(p => p.Video is { Kind: PickKind.Game }) ? Games().DistinctBy(g => $"game:{g.App}:{g.Game.Id}").ToDictionary(g => $"game:{g.App}:{g.Game.Id}") : [];
        var thrill = new Dictionary<Prize, float>();
        foreach (var kind in all.GroupBy(p => (p.Group, Kind: p.Title >= 0 ? 0 : p.Video is { Kind: PickKind.Game } ? 1 : 2)))
        {
            var some = kind.ToList();
            foreach (var (p, t) in some.Zip(Ranks(some.Select(p => rule == PrizeRule.Best || kind.Key.Kind == 2 ? -p.Place : kind.Key.Kind == 0 ? _pool.Worth(p.Title, rule) : games.TryGetValue(p.Key, out var g) ? Worth(g, rule, luck) : -p.Place)))) thrill[p] = t;
        }
        foreach (var (p, r) in all.Zip(PrizeStory.Rate(groups, [.. all.Select(p => (p.Group, thrill[p] + luck.NextSingle() * 0.01f))]))) p.Rarity = r;
        foreach (var p in all)
            p.Reason = p.Title >= 0 ? _pool.Why(p.Title, rule) : p.Video is { Kind: PickKind.Game } ? games.TryGetValue(p.Key, out var g) ? Why(g, rule) : p.Reason : p.Note.Length > 0 ? p.Note : groups.Count > 1 ? groups[p.Group].Name : p.Rarity == Rarity.Legendary ? "The Assistant's top pick" : "";
    }

    /// <summary>Another rule was chosen: the same prizes, but others of them are rare.</summary>
    public void Rate(Filled of)
    {
        var all = of.All;
        if (of.Story is { } groups) { Tell(all, groups); return; }
        var (rule, luck) = (Rule, new Random(all.Count));
        var games = all.Any(p => p.Video is { Kind: PickKind.Game }) ? Games().ToDictionary(g => $"game:{g.App}:{g.Game.Id}") : [];
        List<(Prize Of, float Worth)> worth = [];
        foreach (var kind in all.GroupBy(p => p.Title >= 0 ? 0 : p.Video is { Kind: PickKind.Game } ? 1 : 2))
        {
            var some = kind.ToList();
            worth.AddRange(some.Zip(Ranks(some.Select((p, i) => kind.Key == 0 ? _pool.Worth(p.Title, rule) : kind.Key == 1 && games.TryGetValue(p.Key, out var g) ? Worth(g, rule, luck) : -(float)i))));
            foreach (var p in some) if (kind.Key == 0) p.Reason = _pool.Why(p.Title, rule); else if (games.TryGetValue(p.Key, out var g)) p.Reason = Why(g, rule);
        }
        foreach (var (p, r) in worth.Select(w => w.Of).Zip(PrizeOdds.Rate([.. worth.Select(w => w.Worth + luck.NextSingle() * 0.01f)]))) p.Rarity = r;
    }

    /// <summary>One of each rarity, from common to legendary, to show what the rule does. It asks nobody.</summary>
    public List<Prize> Examples()
    {
        var rule = Rule;
        // With enough that few people know, or that rule would show nothing.
        List<int> some = [.. _pool.Fill(new("Examples"), 40, 3).Union(_pool.Fill(new("Examples") { Hidden = 1 }, 40, 3))];
        var rare = PrizeOdds.Rate([.. some.Select(t => _pool.Worth(t, rule))]);
        return [.. Enum.GetValues<Rarity>().Select(r => some.Zip(rare).Where(x => x.Second == r).OrderByDescending(x => _pool.Worth(x.First, rule)).Select(x => (int?)x.First).FirstOrDefault() is { } t ? OfTitle(t, r, reason: _pool.Why(t, rule)) : null).OfType<Prize>()];
    }

    /// <summary>What these searches find, the best of each first, and without what isn't meant.</summary>
    /// <returns>How many are really meant, when they are too few for a pack and others had to come along. And what the assistant said about the first ones, if it could.</returns>
    private async Task<(List<Pick> Videos, int? Few, List<Judged>? Judged)> Videos(List<VideoWish> searches, string words, int most, bool check, IReadOnlyList<PrizeGroup> groups, CancellationToken ct)
    {
        var found = await Task.WhenAll(searches.Select(s => window.Guide.Videos(s with { Most = searches.Count == 1 ? Many : 20 }, ct)));
        List<Pick> all = [];
        for (var i = 0; i < found.Max(f => f.Count); i++) foreach (var f in found) if (i < f.Count && all.All(a => a.Id != f[i].Id)) all.Add(f[i]);
        if (!check || words.Length == 0 || all.Count == 0) return ([.. all.Take(most)], null, null);
        all = [.. all.Take(80)];
        try
        {
            if (Helper()?.Judge is { } judge)
            {
                static string Start(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is var t && t.Length > 120 ? t[..120] : t;
                var wish = new JudgeWish(words, [.. all.Select(v => string.Join(" · ", new[] { v.Title, v.Minutes > 0 ? $"{v.Minutes} min" : "", v.Detail, Start(v.About) }.Where(s => s.Length > 0)))]) { Groups = [.. groups.Select(g => new WishGroup(g.Name, g.Share) { From = (int)g.From, To = (int)g.To })] };
                if (await judge(wish, ct).WaitAsync(TimeSpan.FromSeconds(40), ct) is not { } said) return ([.. all.Take(most)], null, null);
                // Each part keeps some, however many were found of the others.
                List<Judged> fit = [.. said.Where(j => j.Place >= 0 && j.Place < all.Count).DistinctBy(j => j.Place).GroupBy(j => j.Group).SelectMany(g => g.Take(groups.Count > 1 && g.Key >= 0 && g.Key < groups.Count ? Math.Max(8, (int)(most * groups[g.Key].Share)) : most))];
                VlcEngine.Log($"fair: {said.Count} of {all.Count} videos are what was meant, {fit.Count} stay");
                List<Pick> meant = [.. fit.Select(j => all[j.Place])];
                return meant.Count >= PrizeOdds.PackSize ? (meant, null, fit) : ([.. meant.Concat(all.Except(meant)).Take(PrizeOdds.PackSize * 2)], meant.Count, fit);
            }
            if (Helper()?.Check is not { } ask) return ([.. all.Take(most)], null, null);
            if (await ask(new(words, [.. all.Select(v => $"{v.Title} · {v.Detail}")]), ct).WaitAsync(TimeSpan.FromSeconds(30), ct) is not { } fits) return ([.. all.Take(most)], null, null);
            List<Pick> good = [.. fits.Where(i => i >= 0 && i < all.Count).Distinct().Select(i => all[i])];
            VlcEngine.Log($"fair: {good.Count} of {all.Count} videos are what was meant");
            return good.Count >= PrizeOdds.PackSize ? ([.. good.Take(most)], null, null) : ([.. good.Concat(all.Except(good)).Take(PrizeOdds.PackSize * 2)], good.Count, null);
        }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested || e is TimeoutException or InvalidOperationException) { return ([.. all.Take(most)], null, null); }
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
    /// <param name="named">Titles that somebody named. Each is looked up by itself.</param>
    private async Task<(Dictionary<int, string> On, List<string> Lost)> On(PrizeWish wish, List<string> from, int shuffle, List<int> named, CancellationToken ct)
    {
        var genres = wish.Like >= 0 || wish.Person >= 0 ? [] : PrizeSources.Genres(wish);
        int Known(CatalogTitle t) => t.TmdbId is { } n && finds.Atlas.OfTmdb(t.Type == "show", n) is >= 0 and var i ? i : finds.Atlas.OfName(t.Title, t.Year, t.Type == "show");
        var all = await Task.WhenAll(from.Select(async id =>
        {
            if (id == PrizeSources.Plex) return (Id: id, Found: (IEnumerable<int>?)await Mine(ct));
            try
            {
                // One page of what fits, another each time.
                Task<List<CatalogTitle>> Page(int p) => window.Catalog.OnAsync(PrizeSources.Services[id], genres, wish.FromYear, wish.ToYear, wish.Kind switch { PrizeKind.Film => "MOVIE", PrizeKind.Series => "SHOW", _ => null }, p, ct);
                var at = (shuffle & int.MaxValue) % 4;
                var page = await Page(at);
                if (page.Count < 20 && at > 0) page = [.. page, .. await Page(0)];
                return (Id: id, Found: page.Select(Known).Where(i => i >= 0));
            }
            catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { VlcEngine.Log($"fair: {id} can't be looked up, {e.GetType().Name}"); return (Id: id, Found: (IEnumerable<int>?)null); }
        }));
        Dictionary<int, string> on = [];
        foreach (var (id, found) in all) foreach (var t in found ?? []) on.TryAdd(t, id);
        if (from.Any(PrizeSources.Services.ContainsKey))
        {
            using var few = new SemaphoreSlim(4);
            var single = await Task.WhenAll(named.Where(t => !on.ContainsKey(t)).Take(Many).Select(async title =>
            {
                await few.WaitAsync(ct);
                try
                {
                    var it = (await window.Catalog.SearchAsync(finds.Atlas.Titles[title].Name, ct)).FirstOrDefault(t => Known(t) == title);
                    return (title, App: it?.Offers.Where(o => o.Kind is "subscription" or "free" or "ads").Select(o => OfferLink.AppOf(o.Service)).FirstOrDefault(a => a is not null && from.Contains(a)));
                }
                catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { return (title, null); }
                finally { few.Release(); }
            }));
            foreach (var (title, app) in single) if (app is not null) on.TryAdd(title, app);
        }
        return (on, [.. all.Where(a => a.Found is null).Select(a => a.Id)]);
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
        if (_games.Count == 0 && Pretends) _games = [.. MadeUpGames.All.Select((g, i) => new PlayPrize("retro", "Retro games", new($"made{i}", g.Name, () => null!) { Detail = g.On, Year = g.Year, Genre = g.Genre, Players = i % 5 == 0 ? null : 1 + i % 4, Credit = "Wikipedia, CC BY-SA 4.0", About = i % 7 == 3 ? "" : $"{g.Name} is a {g.Year} {g.Genre.ToLowerInvariant()} game that nobody has made. The player looks for a way through {6 + i % 5} strange towns, talks to everybody who lives there, and finds out who has turned off all the lamps. Each town has its own weather, and the way back is never the same.", Rating = async ct => { await Task.Delay(300, ct); return i % 3 == 0 ? null : $"{6 + i % 4}/10 in a made-up magazine  ·  On Wikipedia in {i % 30 + 2} languages"; }, Played = i % 3 == 0 ? DateTime.UtcNow.AddDays(-i * 9) : null }, new($"made{i}", PickKind.Game, g.Name) { Detail = g.On, Year = g.Year }))];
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

    private const string Mix = PrizeWish.Mix;
    private static bool Pretends =>
#if DEBUG
        MadeUp.On;
#else
        false;
#endif

    /// <summary>The one that can choose now.</summary>
    private Assistant? Helper() => window.Plugins.Running.Select(r => r.Helper).LastOrDefault(h => h?.CanSuggest?.Invoke() == true);
    public bool HasHelper => Helper() is not null;
    /// <summary>For whoever has answers read aloud.</summary>
    public void Aloud(string sentence)
    {
        try { Helper()?.Read?.Invoke(sentence); }
        catch (Exception e) when (window.Plugins.Blame(e)) { }
    }

    private async Task<(WishPlan? Plan, Helped How, string? Said)> Understand(PrizeWish wish, bool titles, bool videos, List<PlayPrize> games, CancellationToken ct)
    {
        if (Helper() is not { } helper) return (null, Helped.Nobody, null);
        var words = wish.Asked.Length > 0 ? wish.Asked : wish.Name;
        bool? series = wish.Kind switch { PrizeKind.Series => true, PrizeKind.Film => false, _ => null };
        try
        {
            WishPlan? plan;
            if (helper.Plan is { } ask) plan = await ask(new(words, 30) { Titles = titles, Series = series, Videos = videos, Games = [.. games.Take(400).Select(g => $"{g.Game.Title} · {g.Game.Detail}")] }, ct).WaitAsync(TimeSpan.FromSeconds(45), ct);
            else if (titles && helper.Suggest is { } name) plan = new() { Titles = await name(new(words, 24) { Series = series }, ct).WaitAsync(TimeSpan.FromSeconds(40), ct) ?? [] };
            else return (null, Helped.Nobody, null);
            if (plan?.TakenBack == true) throw new WishTakenBack();
            var any = plan is not null && plan.Titles.Count + plan.Searches.Count + plan.Games.Count > 0;
            VlcEngine.Log($"fair: the assistant {(any ? $"named {plan!.Titles.Count} titles, {plan.Searches.Count} searches and {plan.Games.Count} games" : "had nothing")}");
            return any ? (plan, Helped.Yes, null) : (null, Helped.Failed, plan?.Wrong);
        }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested || e is TimeoutException or InvalidOperationException) { VlcEngine.Log($"fair: the assistant named nothing, {e.GetType().Name}"); return (null, Helped.Failed, null); }
    }
    private static string Short(string why) => why.Length > 90 ? why[..88].TrimEnd() + "…" : why;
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
        var mark = MarkOf(app);
        FairPicture Picture(bool middle)
        {
            if (_pictures.TryGetValue((title, app, middle), out var there)) return there;
            return _pictures[(title, app, middle)] = new(async ct => (await _posters.LoadAsync(title, true, ct) ?? await _posters.LoadAsync(title, false, ct)) is { } p ? await FairArt.Poster(p, mark, middle, ct) : null);
        }
        return new()
        {
            Key = $"title:{title}", Name = f.Found?.Title ?? f.Name, Title = title, Rarity = rarity, Colour = f.Colour, Why = why, Reason = reason, App = app, Code = f.PlexId.Length > 0 ? f.PlexId : "", Picture = Picture(false), Middle = Picture(true), Mark = mark, Poster = ct => _posters.LoadAsync(title, true, ct),
            Detail = string.Join("   ·   ", new[] { f.Series ? "Series" : "Film", f.Year > 0 ? f.Year.ToString() : "" }.Concat(line).Append(name.Length > 0 ? app == PrizeSources.Plex ? "In your Plex" : $"On {name}" : "").Where(s => s.Length > 0)),
            Kind = f.Series ? CraneKindOf.Series : CraneKindOf.Film, Year = f.Year > 0 ? f.Year : null, Story = f.Found?.Overview ?? "", Line = string.Join(" · ", line),
        };
    }

    /// <summary>The one that another VibeCast means, or null when this one doesn't know it.</summary>
    public Prize? OfCode(string code, Rarity rarity) => code.Length > 0 && finds.Atlas.OfPlex(code) is >= 0 and var i ? OfTitle(i, rarity) : null;

    /// <summary>The sign of an app, or of the console of a game.</summary>
    private FairMark? MarkOf(string app, string console = "") => FairMark.Of(app, window.Plugins.Apps.FirstOrDefault(a => a.Id == app)?.Look, console);

    private Prize OfGame(PlayPrize g, Rarity rarity, string reason)
    {
        var mark = MarkOf(g.App, g.Game.Detail);
        var r = new Random(g.Game.Title.Sum(c => c));
        Vector3 colour = new(0.10f + r.NextSingle() * 0.3f, 0.20f + r.NextSingle() * 0.4f, 0.35f + r.NextSingle() * 0.5f);
        async Task<BitmapSource?> Load(CancellationToken ct) => g.Game.Picture is null ? null : await g.Game.Picture(480, ct);
        FairPicture Picture(bool middle) => new(async ct => await FairArt.Game(await Load(ct), g.Game.Title, g.Game.Detail, colour, mark, middle, ct));
        return new()
        {
            Key = $"game:{g.App}:{g.Game.Id}", Name = g.Game.Title, Video = g.Pick, Start = window.Guide.Starts(g.Pick), Rarity = rarity, Colour = colour, Reason = reason, App = g.App, Poster = Load, Box = async ct => await Load(ct) is { } box ? FairArt.Jpeg(box) : null,
            Kind = CraneKindOf.Game, Year = g.Game.Year, Story = GameBlurb.Of(g.Game.About), Credit = g.Game.Credit, Rating = g.Game.Rating, Line = g.Game.Detail,
            Detail = string.Join("   ·   ", new[] { "Game", g.Game.Detail, g.Game.Year?.ToString() ?? "", g.Game.Genre, g.Game.Players switch { null => "", 1 => "1 player", 2 => "1–2 players", var n => $"1–{n} players" } }.Where(s => s.Length > 0)),
            Mark = mark, Picture = Picture(false), Middle = Picture(true),
        };
    }

    private Prize OfVideo(Pick v, Rarity rarity, string reason)
    {
        var r = new Random(v.Title.Sum(c => c));
        Vector3 colour = new(0.35f + r.NextSingle() * 0.5f, 0.15f + r.NextSingle() * 0.35f, 0.25f + r.NextSingle() * 0.5f);
        var mark = MarkOf(PrizeSources.YouTube);
        async Task<BitmapSource?> Load(CancellationToken ct) => v.Picture is null ? null : await v.Picture(480, ct);
        FairPicture Picture(bool middle) => new(async ct => await FairArt.Video(await Load(ct), v.Title, v.Detail, colour, mark, middle, ct));
        return new() { Key = $"video:{v.Id}", Name = v.Title, Video = v, Start = window.Guide.Starts(v), Rarity = rarity, Colour = colour, Kind = CraneKindOf.Video, Year = v.Year, Story = v.About, Line = v.Detail, Reason = reason, App = PrizeSources.YouTube, Detail = string.Join("   ·   ", new[] { "Video", v.Detail }.Where(s => s.Length > 0)), Poster = Load, Mark = mark, Picture = Picture(false), Middle = Picture(true) };
    }
}
