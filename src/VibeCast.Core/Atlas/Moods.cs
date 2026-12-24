namespace VibeCast.Core;

/// <summary>What one can say about a mood. Each goes from -1 to 1, and in the middle it does not matter.</summary>
public enum MoodSlider
{
    /// <summary>From fun to thought-provoking.</summary>
    Think,
    /// <summary>From dark to light.</summary>
    Light,
    /// <summary>From calm to intense.</summary>
    Tense,
    /// <summary>From well known to hidden gems.</summary>
    Hidden,
    /// <summary>From classic to new.</summary>
    Age,
    /// <summary>From short to long.</summary>
    Length,
    /// <summary>From films to series.</summary>
    Series,
}

/// <summary>Whether somebody has seen it already, and when.</summary>
public enum SeenWhen { Any, New, Before, Recently, Long }

/// <summary>What somebody is in the mood for. It never changes: each step makes another one.</summary>
public sealed class MoodWish
{
    private readonly float[] _at = new float[Enum.GetValues<MoodSlider>().Length];
    public SeenWhen Seen { get; private init; }
    public float this[MoodSlider s] => _at[(int)s];
    public MoodWish() { }
    private MoodWish(float[] at) => _at = at;
    public MoodWish With(MoodSlider s, float value) { var at = (float[])_at.Clone(); at[(int)s] = Math.Clamp(value, -1, 1); return new(at) { Seen = Seen }; }
    public MoodWish With(SeenWhen seen) => new(_at) { Seen = seen };
    public bool Open => Seen == SeenWhen.Any && _at.All(v => v == 0);
}

/// <summary>Finds what fits a mood. All of it is worked out on this PC, from the map and from what was watched.</summary>
public sealed class Moods
{
    private readonly Atlas _atlas;
    private readonly Taste _taste;
    private readonly float[] _think;

    public Moods(Atlas atlas, Taste taste)
    {
        (_atlas, _taste) = (atlas, taste);
        var weights = atlas.Genres.Select(g => ByGenre.GetValueOrDefault(g)).ToArray();
        var deep = atlas.Subjects.Select(s => Deep.Any(d => s.Contains(d, StringComparison.OrdinalIgnoreCase))).ToArray();
        var alone = atlas.Titles.Select(t =>
        {
            var (sum, count) = (0f, 0);
            for (var g = 0; g < weights.Length; g++) if ((t.Genres >> g & 1) != 0) { sum += weights[g]; count++; }
            return (count > 0 ? sum / count : 0) + (t.About.Any(a => deep[a]) ? 0.35f : 0) + Math.Min(t.Awards, 12) * 0.012f;
        }).ToArray();
        // What a title is like tells more than its few genres do.
        _think = atlas.Titles.Select(t => Math.Clamp((alone[t.Index] * 0.6f + t.Like.Average(l => alone[l]) * 0.4f) * 1.5f, -1, 1)).ToArray();
    }

    private static readonly Dictionary<string, float> ByGenre = new()
    {
        ["Action"] = -0.6f, ["Adventure"] = -0.7f, ["Animation"] = -0.4f, ["Anime"] = -0.1f, ["Biography"] = 0.7f, ["Comedy"] = -0.9f, ["Crime"] = 0.1f, ["Documentary"] = 1, ["Drama"] = 0.6f, ["Family"] = -0.8f,
        ["Fantasy"] = -0.4f, ["History"] = 0.7f, ["Horror"] = -0.2f, ["Martial arts"] = -0.7f, ["Music"] = -0.5f, ["Mystery"] = 0.4f, ["Film noir"] = 0.4f, ["Reality"] = -0.6f, ["Science fiction"] = 0.1f, ["Superhero"] = -0.8f,
        ["Teen"] = -0.4f, ["War"] = 0.6f, ["Disaster"] = -0.4f, ["Heist"] = -0.5f, ["LGBTQ"] = 0.3f, ["Christmas"] = -0.8f, ["Dark comedy"] = 0.3f, ["Courtroom"] = 0.8f, ["Medical"] = 0.3f, ["Art house"] = 1,
    };

    /// <summary>What gives one something to think about, as parts of the names of subjects.</summary>
    private static readonly string[] Deep = ["Holocaust", "human nature", "human condition", "existential", "identity", "mourning", "loneliness", "solitude", "guilt", "morality", "racism", "politic", "poverty", "slavery", "colonial", "social", "death", "mortality",
        "psycholog", "mental health", "coming to terms", "faith", "free will", "memory", "amnesia", "AI", "cloning", "reality", "capital punishment", "class relations", "corruption", "justice", "fascism", "oppression", "existence", "dream", "philosoph", "suicide", "old age", "destiny", "nuclear", "Cold War"];

    /// <summary>From -1 to 1, from pure fun to what one thinks about for days.</summary>
    public float Think(int title) => _think[title];

    /// <summary>Until so many days ago it was seen recently. Everything before that has been a while.</summary>
    public const int RecentDays = 90;

    private bool Allowed(AtlasTitle t, MoodWish w)
    {
        if (w[MoodSlider.Series] != 0 && t.Series != w[MoodSlider.Series] > 0) return false;
        var knows = _taste.Knows(t.Index);
        // Whatever somebody saw may come again, also when few others know it.
        if (w.Seen is SeenWhen.Any or SeenWhen.New) return t.Fame > 0.35f && t.Year <= DateTime.Today.Year && !(knows && w.Seen == SeenWhen.New);
        if (!knows) return false;
        return w.Seen == SeenWhen.Before || _taste.Days(t.Index) is { } days && days < RecentDays == (w.Seen == SeenWhen.Recently);
    }

    private float Fits(AtlasTitle t, MoodWish w, int shuffle)
    {
        static float Near(float wants, float has) => wants == 0 ? 0 : -Math.Abs(wants - has) * (0.4f + Math.Abs(wants));
        var length = t.Series ? 0.4f : t.Minutes == 0 ? 0 : Math.Clamp((t.Minutes - 110) / 45f, -1, 1);
        var age = Math.Clamp((t.Year - 1990) / 34f, -1, 1);
        var hidden = w[MoodSlider.Hidden];
        // In the middle: what people know.
        var known = hidden == 0 ? t.Fame * 0.9f : hidden < 0 ? Near(hidden, 1 - t.Fame * 2) * 1.6f : -Math.Abs(t.Fame - (0.86f - hidden * 0.34f)) * 2.6f + t.Awards * 0.02f;
        var fits = Near(w[MoodSlider.Think], _think[t.Index]) * 1.3f + Near(w[MoodSlider.Light], t.Light) * 1.3f + Near(w[MoodSlider.Tense], t.Tense) * 1.3f + known + Near(w[MoodSlider.Age], age) * 1.2f + Near(w[MoodSlider.Length], length) * 0.9f
            + _taste.Likely(t.Index) * 0.5f - (w.Seen == SeenWhen.Any && _taste.Knows(t.Index) ? 0.6f : 0);
        // A little chance, so that no two are the same, and much of it for a fresh mix.
        return fits + (t.Index * 7919 % 101) * 0.0012f + (shuffle == 0 ? 0 : Chance(t.Index, shuffle) * 0.75f);
    }

    private static float Chance(int title, int shuffle)
    {
        var x = (uint)title * 2654435761u ^ (uint)shuffle * 1597334677u;
        x = (x ^ x >> 15) * 2246822519u;
        x = (x ^ x >> 13) * 3266489917u;
        return ((x ^ x >> 16) & 0xFFFF) / 65535f;
    }

    /// <summary>What fits best. The same wish and number give the same titles, and a larger count only adds to them.</summary>
    /// <param name="shuffle">0 is what fits best, and every other number is another mix of what fits.</param>
    /// <param name="only">What else a title has to be.</param>
    public List<int> Find(MoodWish wish, int count, int shuffle = 0, IReadOnlySet<int>? without = null, Predicate<AtlasTitle>? only = null)
    {
        // Not the same series of films again and again. What somebody saw is not so much that anything has to go.
        var names = new HashSet<string>();
        return _atlas.Titles.Where(t => without?.Contains(t.Index) != true && only?.Invoke(t) != false && Allowed(t, wish)).Select(t => (t, Fits: Fits(t, wish, shuffle))).OrderByDescending(x => x.Fits).Select(x => x.t)
            .Where(t => wish.Seen is not (SeenWhen.Any or SeenWhen.New) || names.Add(t.Name.Split(':')[0].TrimEnd(' ', '1', '2', '3', '4', '5', '6', '7', '8', '9', 'I', 'V'))).Take(count).Select(t => t.Index).ToList();
    }

    /// <summary>The next titles in an order in which all that were there before keep their places, so that only what is new moves.</summary>
    public static List<int> Settle(IReadOnlyList<int> before, IReadOnlyList<int> next)
    {
        var stays = next.ToHashSet();
        var all = new int[next.Count];
        Array.Fill(all, -1);
        for (var i = 0; i < Math.Min(before.Count, all.Length); i++) if (stays.Remove(before[i])) all[i] = before[i];
        var at = 0;
        foreach (var t in next)
        {
            if (!stays.Contains(t)) continue;
            while (all[at] >= 0) at++;
            all[at] = t;
        }
        return [.. all];
    }
}
