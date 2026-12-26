namespace VibeCast.Core;

/// <summary>How special something is that can be won. In the same order as <see cref="PrizeOdds"/> has them.</summary>
public enum Rarity { Common, Uncommon, Rare, Epic, Legendary }

/// <summary>Chooses the titles of the map that fit a <see cref="PrizeWish"/>, and says how rare each is. All of it is worked out on this PC.</summary>
public sealed class PrizePool(Atlas atlas, Taste taste)
{
    private readonly Lazy<Moods> _moods = new(() => new(atlas, taste));

    /// <param name="shuffle">Every number gives another mix.</param>
    /// <param name="mine">What is in the library, for wishes that ask for it.</param>
    public List<int> Fill(PrizeWish wish, int count, int shuffle, IReadOnlySet<int>? mine = null)
    {
        ulong any = 0, none = 0;
        foreach (var g in wish.Genres) if (atlas.Genre(g) is >= 0 and var i) any |= 1ul << i;
        foreach (var g in wish.Without) if (atlas.Genre(g) is >= 0 and var i) none |= 1ul << i;
        // "Scary comedies" and "funny westerns": those with both come first.
        var both = wish.Genres.Count > 1 && !(wish.Genres.Contains("Family") && wish.Genres.Contains("Animation")) ? any : 0;
        bool Fits(AtlasTitle t, bool all) => (any == 0 || (all ? (t.Genres & any) == any : (t.Genres & any) != 0)) && (t.Genres & none) == 0
            && (wish.FromYear is not { } from || t.Year >= from || t.Series && t.End >= from && wish.ToYear is null) && (wish.ToYear is not { } to || t.Year <= to)
            && (wish.MostMinutes is not { } most || t.Minutes > 0 && t.Minutes <= most) && (!wish.Mine || mine?.Contains(t.Index) == true)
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

    /// <summary>From 0 to some 1: how good a win it is. Awards, how well it fits what was watched, and how well known it is.</summary>
    public float Worth(int title)
    {
        var t = atlas.Titles[title];
        return Math.Min(t.Awards, 14) / 14f * 0.42f + t.Fame * 0.26f + taste.Likely(title) * 0.32f + (title * 7919 % 101) / 101f * 0.08f;
    }

    public Dictionary<int, Rarity> Rate(IReadOnlyList<int> titles) => titles.Zip(PrizeOdds.Rate(titles.Select(Worth).ToList())).ToDictionary(p => p.First, p => p.Second);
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
            result[order[k]] = k == 0 ? Rarity.Legendary : Parts.FirstOrDefault(p => at < p.Part) is { Part: > 0 } p ? p.Rarity : Rarity.Common;
        }
        return result;
    }

    /// <summary>What a place in a pack can hold, from common to legendary. The last card is the one everybody waits for.</summary>
    private static readonly float[][] Slots =
    [
        [1, 0, 0, 0, 0], [0.7f, 0.3f, 0, 0, 0], [0, 0.85f, 0.15f, 0, 0], [0, 0.35f, 0.5f, 0.12f, 0.03f], [0, 0, 0.62f, 0.27f, 0.11f],
    ];
    public const int PackSize = 5;

    /// <summary>The cards of one pack, the best one last. Each is another title, as long as there are enough.</summary>
    /// <param name="rarity">Of everything that can be in it.</param>
    /// <param name="taken">What came out before, which only comes again when there is nothing else.</param>
    /// <returns>Places in that list.</returns>
    public static List<int> Open(IReadOnlyList<Rarity> rarity, Random chance, IReadOnlySet<int>? taken = null)
    {
        List<int> pack = [];
        foreach (var slot in Slots.Take(Math.Min(PackSize, rarity.Count)))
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
    public static List<int> Some(IReadOnlyList<Rarity> rarity, int count, Random chance, IReadOnlySet<int>? taken = null)
    {
        var groups = Enumerable.Range(0, 5).Select(r => new Queue<int>(Enumerable.Range(0, rarity.Count).Where(i => (int)rarity[i] == r).OrderBy(i => (taken?.Contains(i) == true ? 1 : 0) + chance.NextDouble()))).ToArray();
        int[] turn = [0, 1, 2, 0, 3, 1, 0, 2, 4, 1, 0, 2, 1, 0, 3, 1];
        List<int> some = [];
        for (var k = 0; some.Count < Math.Min(count, rarity.Count); k++) if (groups[turn[k % turn.Length]].TryDequeue(out var i)) some.Add(i);
        return [.. some.OrderBy(i => rarity[i])];
    }
}

/// <summary>A kind of card pack: what is in it, and how it looks.</summary>
/// <param name="Id">Stays the same.</param>
/// <param name="One">Its two colours.</param>
/// <param name="Pattern">Which drawing is on the foil, see fair.hlsl.</param>
public sealed record PackKind(string Id, string Name, string About, uint One, uint Two, int Pattern, PrizeWish Wish)
{
    public static IReadOnlyList<PackKind> All { get; } =
    [
        new("feature", "Main feature", "Films for the whole evening", 0xC21E3A, 0xFFB347, 0, new("Main feature") { Kind = PrizeKind.Film }),
        new("binge", "Binge", "Series to get lost in", 0x3A2BD8, 0x35D6FF, 1, new("Binge") { Kind = PrizeKind.Series }),
        new("chills", "Chills", "Horror and thrillers", 0x2A0B12, 0xE0243A, 2, new("Chills") { Genres = ["Horror", "Thriller"], Tense = 0.7f, Kind = PrizeKind.Any }),
        new("laughs", "Big laughs", "Comedies, silly to sharp", 0xFF8A00, 0xFFE14D, 3, new("Big laughs") { Genres = ["Comedy"], Light = 0.6f }),
        new("worlds", "Other worlds", "Science fiction and fantasy", 0x0B3F8C, 0x8CF2E0, 4, new("Other worlds") { Genres = ["Science fiction", "Fantasy"] }),
        new("cozy", "Cozy night", "Warm, kind and easy", 0xB8533A, 0xFFD9A0, 5, new("Cozy night") { Light = 0.9f, Tense = -0.7f }),
        new("anime", "Anime", "Series and films from Japan", 0xE0338A, 0x7FE3FF, 1, new("Anime") { Genres = ["Anime"] }),
        new("family", "Family", "For everyone on the couch", 0x1FA35B, 0xC8F560, 3, new("Family") { Genres = ["Family", "Animation"], Without = ["Horror", "Anime"], Light = 0.6f }),
        new("gems", "Hidden gems", "What few people have seen", 0x136B5C, 0xE8C35A, 4, new("Hidden gems") { Hidden = 0.8f }),
        new("rewind", "Rewind", "The seventies to the nineties", 0x6A2C91, 0xFF7EB6, 5, new("Rewind") { FromYear = 1970, ToYear = 1999 }),
        new("mind", "Mind benders", "They stay with you for days", 0x20232E, 0x9FB4FF, 0, new("Mind benders") { Think = 0.9f }),
        new("snack", "Quick bites", "Over in less than 95 minutes", 0xD13B6A, 0xFFC06B, 2, new("Quick bites") { MostMinutes = 95, Kind = PrizeKind.Film }),
    ];
}
