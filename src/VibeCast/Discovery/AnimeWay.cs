using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The way into the anime pages. Here it only shows a slanted wall of well known ones, and OK opens <see cref="AnimeScreen"/>.</summary>
internal sealed class AnimeWay(DiscoverScreen page) : Way(page)
{
    public override string Id => "anime";
    public override string Name => "Anime";
    public override string About => "New episodes and seasons, picks from what you watched, and what fans love.";
    public override string Mark => "M12 2l2.2 5.6L20 5.5l-2.1 5.8L23 14l-5.4 1.6.9 5.9-4.9-3.4L12 23l-1.6-4.9-4.9 3.4.9-5.9L1 14l5.1-2.7L4 5.5l5.8 2.1z";
    public override Mood Mood => new(Rgb(0x1E0820), Rgb(0xFF3D81), Rgb(0xFFC23D));

    private const int Rows = 4;
    private List<int>? _all;

    public override void Show()
    {
        var genre = Atlas.Genre("Anime");
        // Those that fit what was watched in the middle, then the best known.
        _all = Atlas.Titles.Where(t => genre >= 0 && (t.Genres >> genre & 1) != 0).OrderByDescending(t => t.Fame + Page.Taste.Likely(t.Index)).Take(72).Select(t => t.Index).ToList();
        var to = new Dictionary<int, Pose>();
        for (var i = 0; i < _all.Count; i++)
        {
            var (column, row) = (i / Rows, i % Rows);
            var x = (column + 1) / 2 * (column % 2 == 0 ? 1 : -1);
            to[_all[i]] = new(new(x * 0.82f + (1.5f - row) * 0.30f, (1.5f - row) * 1.16f + 0.72f, 0), roll: -0.13f);
        }
        Page.Do(s =>
        {
            s.Arrange(to, 1.0f, i => to.TryGetValue(i, out var p) ? Math.Min(0.6f, p.At.Length() * 0.06f) : 0);
            s.Darken(_ => 0);
            s.Light(_ => 0);
            s.Select(-1);
            s.Look(new(new(0, -0.3f, 7.4f), new(0, -0.55f, 0), 0.02f, Clear: 40), 0.9f);
        });
    }

    public override void Enter() { }
    public override bool OnNav(Nav key) => false;
    public override IEnumerable<(string Keys, string Does)> Hints => [];
}
