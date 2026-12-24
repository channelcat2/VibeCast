using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What somebody likes, as far as this PC can tell from what was watched. Everything is worked out here and nothing about it leaves the PC.
/// </summary>
internal sealed class Taste(Atlas atlas)
{
    private readonly Dictionary<int, float> _known = [];
    private readonly float[] _likely = new float[atlas.Titles.Length];
    /// <summary>What was watched, the latest first.</summary>
    public IReadOnlyList<int> Watched { get; private set; } = [];
    public bool Any => Watched.Count > 0;
    public bool Knows(int title) => _known.ContainsKey(title);
    /// <summary>From 0 to 1, how well a title fits what was watched.</summary>
    public float Likely(int title) => title < _likely.Length ? _likely[title] : 0;

    /// <param name="titles">The latest first.</param>
    public void Take(IEnumerable<int> titles)
    {
        _known.Clear();
        Array.Clear(_likely);
        Watched = titles.Where(i => i >= 0 && i < atlas.Titles.Length).Distinct().ToList();
        for (var k = 0; k < Watched.Count; k++) _known[Watched[k]] = MathF.Pow(0.985f, k);
        foreach (var (i, weight) in _known)
        {
            var like = atlas.Titles[i].Like;
            for (var k = 0; k < like.Length; k++)
            {
                _likely[like[k]] += weight * (1 - k * 0.055f);
                // And what is like those, more faintly.
                foreach (var j in atlas.Titles[like[k]].Like.AsSpan(0, 5)) _likely[j] += weight * 0.12f;
            }
        }
        var most = _likely.Max();
        if (most > 0) for (var i = 0; i < _likely.Length; i++) _likely[i] = MathF.Sqrt(_likely[i] / most) * (0.75f + 0.25f * atlas.Titles[i].Fame);
    }

    /// <summary>What fits best and was not watched yet, never more than a few because of the same one.</summary>
    public List<int> Best(int count) => Enumerable.Range(0, _likely.Length).Where(i => _likely[i] > 0 && !Knows(i)).OrderByDescending(i => _likely[i]).Take(count).ToList();

    /// <summary>The watched title because of which this one fits, or -1.</summary>
    public int Because(int title)
    {
        foreach (var w in Watched) if (atlas.Titles[w].Like.Contains(title)) return w;
        return -1;
    }
}
