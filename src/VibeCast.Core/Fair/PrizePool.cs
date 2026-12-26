namespace VibeCast.Core;

/// <summary>How special something is that can be won. In the same order as <see cref="PrizeOdds"/> has them.</summary>
public enum Rarity { Common, Uncommon, Rare, Epic, Legendary }

/// <summary>What makes something rare. Somebody chooses it.</summary>
public enum PrizeRule { Best, Awards, Taste, Famous, Hidden, Newest }
/// <summary>How often the rare ones come.</summary>
public enum PrizeLuck { Low, Normal, High }

/// <summary>What can be chosen about rarity, in words.</summary>
public static class PrizeRules
{
    public static readonly (PrizeRule Rule, string Name, string About)[] All =
    [
        (PrizeRule.Best, "Best for you", "Awards, how well it fits what you watch, and how well known it is"),
        (PrizeRule.Awards, "Most awards", "The more awards, the rarer"),
        (PrizeRule.Taste, "Your taste", "The closer to what you watch, the rarer"),
        (PrizeRule.Famous, "Most famous", "The better known, the rarer"),
        (PrizeRule.Hidden, "Hidden gems", "The fewer people know it, the rarer"),
        (PrizeRule.Newest, "Newest", "The newer, the rarer"),
    ];
    public static readonly (PrizeLuck Luck, string Name)[] Lucks = [(PrizeLuck.Low, "Hard to get"), (PrizeLuck.Normal, "Normal"), (PrizeLuck.High, "Lucky")];

    /// <summary>What was saved, or the usual when it is nothing that is known here.</summary>
    public static PrizeRule Rule(string? saved) => Enum.TryParse<PrizeRule>(saved, out var r) && Enum.IsDefined(r) ? r : PrizeRule.Best;
    public static PrizeLuck Luck(string? saved) => Enum.TryParse<PrizeLuck>(saved, out var l) && Enum.IsDefined(l) ? l : PrizeLuck.Normal;

    /// <summary>Such as "1 in 7 packs".</summary>
    public static string Odds(PrizeLuck luck, Rarity rarity) => PrizeOdds.Chance(luck, rarity) switch
    {
        >= 0.995f => "In every pack",
        >= 0.6f and var c => $"In {MathF.Round(c * 100):0}% of packs",
        <= 0 => "Not in packs",
        var c => $"In 1 of {MathF.Round(1 / c):0} packs",
    };
}

/// <summary>Chooses the titles of the map that fit a <see cref="PrizeWish"/>, and says how rare each is. All of it is worked out on this PC.</summary>
public sealed class PrizePool(Atlas atlas, Taste taste)
{
    private readonly Lazy<Moods> _moods = new(() => new(atlas, taste));

    /// <param name="shuffle">Every number gives another mix.</param>
    /// <param name="only">The titles there are to choose from, or null for all: what is in the library, or on the services somebody has chosen.</param>
    public List<int> Fill(PrizeWish wish, int count, int shuffle, IReadOnlySet<int>? only = null)
    {
        if (wish.Kind is PrizeKind.Video or PrizeKind.Game) return [];
        ulong any = 0, none = 0;
        foreach (var g in wish.Genres) if (atlas.Genre(g) is >= 0 and var i) any |= 1ul << i;
        foreach (var g in wish.Without) if (atlas.Genre(g) is >= 0 and var i) none |= 1ul << i;
        // "Scary comedies" and "funny westerns": those with both come first.
        var both = wish.Genres.Count > 1 && !(wish.Genres.Contains("Family") && wish.Genres.Contains("Animation")) ? any : 0;
        bool Fits(AtlasTitle t, bool all) => (any == 0 || (all ? (t.Genres & any) == any : (t.Genres & any) != 0)) && (t.Genres & none) == 0
            && (wish.FromYear is not { } from || t.Year >= from || t.Series && t.End >= from && wish.ToYear is null) && (wish.ToYear is not { } to || t.Year <= to)
            && (wish.MostMinutes is not { } most || t.Minutes > 0 && t.Minutes <= most) && (only is null ? !wish.Mine : only.Contains(t.Index))
            && (wish.Person < 0 || t.Cast.Contains(wish.Person) || t.Makers.Contains(wish.Person)) && (!wish.New || !taste.Knows(t.Index));

        if (wish.Like >= 0)
        {
            // What is like it, and what is like that.
            var near = atlas.Titles[wish.Like].Like;
            var further = near.SelectMany(n => atlas.Titles[n].Like.Take(6));
            var kind = wish.Kind;
            return Mix([.. near.Concat(further).Distinct().Where(i => i != wish.Like && Fits(atlas.Titles[i], false) && (kind != PrizeKind.Film || !atlas.Titles[i].Series) && (kind != PrizeKind.Series || atlas.Titles[i].Series))], count, shuffle);
        }

        var mood = new MoodWish().With(MoodSlider.Light, wish.Light).With(MoodSlider.Tense, wish.Tense).With(MoodSlider.Think, wish.Think).With(MoodSlider.Hidden, wish.Hidden)
            .With(MoodSlider.Series, wish.Kind switch { PrizeKind.Film => -1, PrizeKind.Series => 1, _ => 0 });
        if (wish.New) mood = mood.With(SeenWhen.New);
        // Whoever asks for one person, or for their own library, gets all there is, also what few know.
        if (wish.Mine || wish.Person >= 0)
            return Mix([.. atlas.Titles.Where(t => Fits(t, false) && (wish.Kind != PrizeKind.Film || !t.Series) && (wish.Kind != PrizeKind.Series || t.Series)).OrderByDescending(t => t.Fame + taste.Likely(t.Index)).Select(t => t.Index)], count, shuffle);
        var seed = shuffle + 1;
        var found = both != 0 ? _moods.Value.Find(mood, count, seed, null, t => Fits(t, true)) : [];
        if (found.Count < count) found.AddRange(_moods.Value.Find(mood, count - found.Count, seed, found.ToHashSet(), t => Fits(t, false)));
        return found;
    }

    /// <summary>The first ones are likelier, but each turn takes others.</summary>
    private static List<int> Mix(List<int> all, int count, int shuffle)
    {
        var chance = new Random(shuffle * 7919 + 17);
        return [.. all.Select((t, i) => (t, At: i * 0.5 + chance.NextDouble() * count)).OrderBy(x => x.At).Take(count).Select(x => x.t)];
    }

    /// <summary>From 0 to some 1: how good a win it is, by what somebody has chosen to count.</summary>
    public float Worth(int title, PrizeRule rule = PrizeRule.Best)
    {
        var t = atlas.Titles[title];
        var (awards, likely) = (Math.Min(t.Awards, 14) / 14f, taste.Likely(title));
        return rule switch
        {
            PrizeRule.Awards => t.Awards / 60f + t.Fame * 0.005f,
            PrizeRule.Taste => likely + t.Fame * 0.05f,
            PrizeRule.Famous => t.Fame,
            PrizeRule.Hidden => 1 - t.Fame + awards * 0.35f,
            PrizeRule.Newest => (Latest(t) - 1900) / 130f + t.Fame * 0.001f,
            _ => awards * 0.42f + t.Fame * 0.26f + likely * 0.32f + (title * 7919 % 101) / 101f * 0.08f,
        };
    }
    private static int Latest(AtlasTitle t) => t.Year;

    /// <summary>What speaks for it, in a few words, by the same measure as <see cref="Worth"/>.</summary>
    public string Why(int title, PrizeRule rule = PrizeRule.Best)
    {
        var t = atlas.Titles[title];
        var awards = t.Awards switch { 0 => "no major awards", 1 => "1 award", var n => $"{n} awards" };
        var fame = t.Fame switch { > 0.8f => "known by nearly everyone", > 0.55f => "well known", > 0.3f => "not widely known", _ => "known by few" };
        var likely = taste.Likely(title);
        var fits = !taste.Any ? "nothing watched yet to compare with" : likely switch { > 0.6f => "close to what you watch", > 0.3f => "a bit like what you watch", _ => "unlike what you watch" };
        var words = rule switch
        {
            PrizeRule.Awards => awards,
            PrizeRule.Taste => fits,
            PrizeRule.Famous => fame,
            PrizeRule.Hidden => t.Awards > 0 ? $"{fame}, {awards}" : fame,
            PrizeRule.Newest => $"from {t.Year}",
            _ => string.Join(", ", new[] { t.Awards > 0 ? awards : null, fame, taste.Any && likely > 0.3f ? fits : null }.OfType<string>()),
        };
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    public Dictionary<int, Rarity> Rate(IReadOnlyList<int> titles) => titles.Zip(PrizeOdds.Rate(titles.Select(t => Worth(t)).ToList())).ToDictionary(p => p.First, p => p.Second);
}

/// <summary>What is how rare, and what comes out of a pack.</summary>
public static class PrizeOdds
{
    /// <summary>The part of a selection that has at least this rarity.</summary>
    private static readonly (Rarity Rarity, float Part)[] Parts = [(Rarity.Legendary, 0.05f), (Rarity.Epic, 0.16f), (Rarity.Rare, 0.36f), (Rarity.Uncommon, 0.65f)];

    /// <summary>The best of a selection are its rarest. There is always one legendary, however few there are.</summary>
    public static Rarity[] Rate(IReadOnlyList<float> worth)
    {
        var result = new Rarity[worth.Count];
        var order = Enumerable.Range(0, worth.Count).OrderByDescending(i => worth[i]).ToArray();
        for (var k = 0; k < order.Length; k++)
        {
            var at = k / (float)order.Length;
            result[order[k]] = k == 0 ? Rarity.Legendary : At(at);
        }
        return result;
    }

    /// <summary>What is so far down in a selection, from 0 for the best to 1.</summary>
    internal static Rarity At(float at) => Parts.FirstOrDefault(p => at < p.Part) is { Part: > 0 } p ? p.Rarity : Rarity.Common;

    /// <summary>What a place in a pack can hold, from common to legendary. The last card is the one everybody waits for.</summary>
    internal static float[][] Slots(PrizeLuck luck) => luck switch
    {
        PrizeLuck.Low => [[1, 0, 0, 0, 0], [0.85f, 0.15f, 0, 0, 0], [0.3f, 0.65f, 0.05f, 0, 0], [0, 0.65f, 0.30f, 0.05f, 0], [0, 0, 0.80f, 0.16f, 0.04f]],
        PrizeLuck.High => [[0.6f, 0.4f, 0, 0, 0], [0.3f, 0.6f, 0.1f, 0, 0], [0, 0.55f, 0.35f, 0.10f, 0], [0, 0, 0.55f, 0.33f, 0.12f], [0, 0, 0.25f, 0.45f, 0.30f]],
        _ => [[1, 0, 0, 0, 0], [0.7f, 0.3f, 0, 0, 0], [0, 0.85f, 0.15f, 0, 0], [0, 0.35f, 0.5f, 0.12f, 0.03f], [0, 0, 0.62f, 0.27f, 0.11f]],
    };
    /// <summary>How likely it is that a pack has at least one card of this rarity, from 0 to 1.</summary>
    public static float Chance(PrizeLuck luck, Rarity rarity) => 1 - Slots(luck).Aggregate(1f, (none, slot) => none * (1 - slot[(int)rarity]));
    public const int PackSize = 5;

    /// <summary>The cards of one pack, the best one last. Each is another title, as long as there are enough.</summary>
    /// <param name="rarity">Of everything that can be in it.</param>
    /// <param name="taken">What came out before, which only comes again when there is nothing else.</param>
    /// <returns>Places in that list.</returns>
    public static List<int> Open(IReadOnlyList<Rarity> rarity, Random chance, IReadOnlySet<int>? taken = null, PrizeLuck luck = PrizeLuck.Normal)
    {
        List<int> pack = [];
        foreach (var slot in Slots(luck).Take(Math.Min(PackSize, rarity.Count)))
        {
            var roll = chance.NextSingle();
            var want = 0;
            while (want < 4 && (roll -= slot[want]) >= 0) want++;
            // The nearest rarity that is still there. Something better before something worse.
            var free = Enumerable.Range(0, rarity.Count).Where(i => !pack.Contains(i)).ToList();
            var fresh = free.Where(i => taken?.Contains(i) != true).ToList();
            var from = fresh.Count > 0 ? fresh : free;
            var near = from.Min(i => Math.Abs((int)rarity[i] - want) * 2 - ((int)rarity[i] > want ? 1 : 0));
            var fits = from.Where(i => Math.Abs((int)rarity[i] - want) * 2 - ((int)rarity[i] > want ? 1 : 0) == near).ToList();
            pack.Add(fits[chance.Next(fits.Count)]);
        }
        return [.. pack.OrderBy(i => rarity[i])];
    }

    /// <summary>Some of a selection for a game with so many places, with a bit of every rarity in it.</summary>
    /// <returns>Places in that list, the commonest first.</returns>
    public static List<int> Some(IReadOnlyList<Rarity> rarity, int count, Random chance, IReadOnlySet<int>? taken = null, PrizeLuck luck = PrizeLuck.Normal)
    {
        var groups = Enumerable.Range(0, 5).Select(r => new Queue<int>(Enumerable.Range(0, rarity.Count).Where(i => (int)rarity[i] == r).OrderBy(i => (taken?.Contains(i) == true ? 1 : 0) + chance.NextDouble()))).ToArray();
        int[] turn = luck switch
        {
            PrizeLuck.Low => [0, 1, 0, 2, 0, 1, 0, 1, 3, 0, 1, 2, 0, 1, 0, 4],
            PrizeLuck.High => [2, 1, 3, 4, 0, 2, 1, 3, 0, 2, 1, 4, 0, 3, 1, 2],
            _ => [0, 1, 2, 0, 3, 1, 0, 2, 4, 1, 0, 2, 1, 0, 3, 1],
        };
        List<int> some = [];
        for (var k = 0; some.Count < Math.Min(count, rarity.Count); k++) if (groups[turn[k % turn.Length]].TryDequeue(out var i)) some.Add(i);
        return [.. some.OrderBy(i => rarity[i])];
    }
}

/// <summary>What one can play for, and how its ticket and its card pack look.</summary>
/// <param name="Id">Stays the same.</param>
/// <param name="One">Its two colours.</param>
/// <param name="Pattern">Which drawing is on the foil, see fair.hlsl.</param>
public sealed partial record PackKind(string Id, string Name, string About, uint One, uint Two, int Pattern, PrizeWish Wish)
{
    /// <summary>The sources that it was made for, see <see cref="PrizeSources"/>. Prizes come only from there. Empty for those that go with whatever is chosen.</summary>
    public IReadOnlyList<string> From { get; init; } = [];

    /// <summary>In front of the others: a bit of everything.</summary>
    public static PackKind Mix { get; } = new("mix", "Mix for you", "A bit of everything, picked for your taste", 0x7A1FD0, 0xFFB23D, 0, new("Mix for you") { Id = "mix" });
    /// <summary>The empty one that asks what should be in it.</summary>
    public static PackKind Make { get; } = new("make", "Make your own", "Say or type anything you'd like to win", 0x2A2A48, 0xFFFFFF, 7, new("Make your own"));

    private static readonly (uint, uint)[] Colours = [(0xE8408F, 0xFFB23D), (0x1B66E0, 0x7CF5D6), (0x7A2BE0, 0xFF7AC6), (0xE05A1B, 0xFFE45C), (0x0E8A6A, 0xB6FF7A), (0xC21E3A, 0x7FB8FF)];
    /// <summary>One that somebody wished for. The same words always look the same, and for other sources they are another ticket.</summary>
    public static PackKind Of(PrizeWish wish, string name = "", IReadOnlyList<string>? from = null)
    {
        var n = wish.Asked.Aggregate(17u, (h, c) => h * 31 + char.ToLowerInvariant(c)) % 997;
        var (one, two) = Colours[n % (uint)Colours.Length];
        return new(from is { Count: > 0 } ? $"~{string.Join('+', from)}~{wish.Asked}" : "~" + wish.Asked, name.Length > 0 ? name : wish.Name, $"You asked for “{wish.Asked}”", one, two, wish.Kind == PrizeKind.Game ? 6 : (int)(n / 7 % 6), wish) { From = from ?? [] };
    }
    /// <summary>The words and the sources in the id of such a one.</summary>
    public static (string Asked, List<string> From) Asks(string id) => Named().Match(id) is { Success: true } m ? (m.Groups[2].Value, [.. m.Groups[1].Value.Split('+')]) : (id[1..], []);
    [System.Text.RegularExpressions.GeneratedRegex(@"^~([a-z0-9._-]+(?:\+[a-z0-9._-]+)*)~(.*)$", System.Text.RegularExpressions.RegexOptions.Singleline)] private static partial System.Text.RegularExpressions.Regex Named();

    public static IReadOnlyList<PackKind> All { get; } =
    [
        new("feature", "Main feature", "Films for the whole evening", 0xC21E3A, 0xFFB347, 0, new("Main feature") { Kind = PrizeKind.Film }),
        new("binge", "Binge", "Series to get lost in", 0x3A2BD8, 0x35D6FF, 1, new("Binge") { Kind = PrizeKind.Series }),
        new("chills", "Chills", "Horror and thrillers", 0x2A0B12, 0xE0243A, 2, new("Chills") { Words = "horror short film", Genres = ["Horror", "Thriller"], Tense = 0.7f, Kind = PrizeKind.Any }),
        new("laughs", "Big laughs", "Comedies, silly to sharp", 0xFF8A00, 0xFFE14D, 3, new("Big laughs") { Words = "funniest comedy sketches", Genres = ["Comedy"], Light = 0.6f }),
        new("worlds", "Other worlds", "Science fiction and fantasy", 0x0B3F8C, 0x8CF2E0, 4, new("Other worlds") { Words = "sci-fi short film", Genres = ["Science fiction", "Fantasy"] }),
        new("cozy", "Cozy night", "Warm, kind and easy", 0xB8533A, 0xFFD9A0, 5, new("Cozy night") { Words = "cozy relaxing vlog", Light = 0.9f, Tense = -0.7f }),
        new("anime", "Anime", "Series and films from Japan", 0xE0338A, 0x7FE3FF, 1, new("Anime") { Words = "anime openings best", Genres = ["Anime"] }),
        new("family", "Family", "For everyone on the couch", 0x1FA35B, 0xC8F560, 3, new("Family") { Words = "funny animals for the whole family", Genres = ["Family", "Animation"], Without = ["Horror", "Anime"], Light = 0.6f }),
        new("gems", "Hidden gems", "What few people have seen", 0x136B5C, 0xE8C35A, 4, new("Hidden gems") { Words = "award winning short film", Hidden = 0.8f }),
        new("rewind", "Rewind", "The seventies to the nineties", 0x6A2C91, 0xFF7EB6, 5, new("Rewind") { Words = "best tv commercials of the 80s and 90s", FromYear = 1970, ToYear = 1999 }),
        new("mind", "Mind benders", "They stay with you for days", 0x20232E, 0x9FB4FF, 0, new("Mind benders") { Words = "mind blowing science explained", Think = 0.9f }),
        new("clips", "Clip show", "Videos you'd never have looked for", 0xD8232A, 0xFFF0E0, 2, new("Clip show") { Kind = PrizeKind.Video }),
        new("games", "Game night", "Games from your own library", 0x14307A, 0x59E0FF, 6, new("Game night") { Kind = PrizeKind.Game }),
        new("pixels", "Pixel classics", "Games from before 1996", 0x6B1FB0, 0xFFD23C, 6, new("Pixel classics") { Kind = PrizeKind.Game, ToYear = 1995 }),
        new("polygons", "Polygon era", "Games from 1996 to 2006", 0x0E7A4F, 0xC6FF6B, 6, new("Polygon era") { Kind = PrizeKind.Game, FromYear = 1996, ToYear = 2006 }),
        new("unplayed", "Never played", "Games you own and have never started", 0xB02A1C, 0xFFC27A, 6, new("Never played") { Kind = PrizeKind.Game, New = true }),
        new("snack", "Quick bites", "Over in less than 95 minutes", 0xD13B6A, 0xFFC06B, 2, new("Quick bites") { MostMinutes = 95, Kind = PrizeKind.Film }),
    ];
}
