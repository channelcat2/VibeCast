using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What is new, coming and talked about, and what won awards: a tower of rings around whoever looks, one for each list.</summary>
internal sealed class NewWay(DiscoverScreen page) : Way(page)
{
    public override string Id => "new";
    public override string Name => "New and popular";
    public override string About => "What just came out, what everybody watches, what is coming soon, and classics.";
    public override string Mark => "M12 1.8l2.7 6.6 7.1.5-5.5 4.6 1.8 6.9L12 16.6l-6.1 3.8 1.8-6.9L2.2 8.9l7.1-.5z";
    public override Mood Mood => new(Rgb(0x061824), Rgb(0x1AA0C8), Rgb(0xE0A030));

    private const float High = 1.42f, Step = High * 1.02f * Wide + 0.10f, Floor = High + 0.86f, Radius = 7.5f;
    private List<(string Title, List<int> Titles)> _rings = [];
    private int[] _at = [];
    private int _ring;
    private bool _inside;

    private void Fill()
    {
        var rings = new List<(string, List<int>)>();
        if (Page.Taste.Any) rings.Add(("Recommended for you", Page.Taste.Best(40)));
        foreach (var r in Page.Rows) rings.Add((r.Title, r.Items.Where(i => !i.IsLink).Select(Finds.Take).Where(i => i >= 0).Distinct().Take(40).ToList()));
        rings.Add(("Award winners", Atlas.Titles.Where(t => t.Awards > 0).OrderByDescending(t => t.Awards * 0.14f + t.Fame * 2 + Page.Taste.Likely(t.Index)).Take(40).Select(t => t.Index).ToList()));
        rings.Add(("Classics", Atlas.Titles.Where(t => t.Year < 1980).OrderByDescending(t => t.Fame + t.Awards * 0.01f).Take(40).Select(t => t.Index).ToList()));
        rings.Add(("Hidden gems", Atlas.Titles.Where(t => t.Fame is > 0.45f and < 0.75f && t.Awards > 0).OrderByDescending(t => t.Awards * 0.12f + Page.Taste.Likely(t.Index)).Take(40).Select(t => t.Index).ToList()));
        // A title can only be in one place, so it stays in the first list.
        var seen = new HashSet<int>();
        _rings = rings.Select(r => (r.Item1, r.Item2.Where(seen.Add).ToList())).Where(r => r.Item2.Count >= 3).ToList();
        _at = new int[_rings.Count];
        _ring = Math.Min(_ring, _rings.Count - 1);
    }

    /// <summary>On a ring around the middle, so those at the sides come round.</summary>
    private Pose Place(int ring, int index)
    {
        // The end joins the beginning, so the first one has neighbours on both sides.
        var many = _rings[ring].Titles.Count;
        var off = ((index - _at[ring]) % many + many + many / 2) % many - many / 2;
        var turn = off * Step / Radius;
        var solid = Math.Clamp(3.4f - Math.Abs(turn) * 1.55f, 0, 1);
        var y = (_ring - ring) * Floor;
        return new(new(MathF.Sin(turn) * Radius, y, (1 - MathF.Cos(turn)) * Radius * 0.62f), High, -turn * 0.8f, solid: solid);
    }

    /// <param name="wave">They fly in one after the other. Otherwise the rings turn, and go on turning smoothly while an arrow is held down.</param>
    private void Arrange(float lasts, bool wave)
    {
        var to = new Dictionary<int, Pose>();
        for (var r = 0; r < _rings.Count; r++)
            for (var i = 0; i < _rings[r].Titles.Count; i++)
                if (Place(r, i) is { Solid: > 0 } p) to[_rings[r].Titles[i]] = p;
        Page.Do(s => { s.Arrange(to, lasts, wave ? i => to.TryGetValue(i, out var p) ? Math.Abs(p.At.X) * 0.05f + Math.Abs(p.At.Y) * 0.03f : 0 : null, !wave); s.Darken(i => 0); s.Light(_ => 0); });
    }

    private Sight Sight => _inside ? new(new(0, 0.25f, 6.1f), new(0, -0.18f, 0), 0, Clear: 24) : new(new(0, 0.2f, 8.6f), new(0, -0.7f, 0), 0, Clear: 30);

    public override void Show() { _inside = false; Fill(); Arrange(1.0f, true); Page.Do(s => { s.Select(-1); s.Look(Sight, 0.9f); }); }
    public override void Enter() { _inside = true; Go(false); }
    public override void Leave() => _inside = false;

    private void Go(bool moved, float lasts = 0.5f)
    {
        if (_rings.Count == 0) { Page.Tell(-1, "Plex's lists can't be reached right now."); return; }
        if (moved) Arrange(lasts, false);
        var title = _rings[_ring].Titles[_at[_ring]];
        Page.Do(s => { s.Select(title); s.Look(Sight, 0.5f); });
        Page.Tell(title);
    }

    public override bool OnNav(Nav key)
    {
        if (_rings.Count == 0) return false;
        var many = _rings[_ring].Titles.Count;
        switch (key)
        {
            case Nav.Left or Nav.Right: _at[_ring] = (_at[_ring] + (key == Nav.Left ? -1 : 1) + many) % many; Go(true); return true;
            case Nav.PageUp or Nav.PageDown: _at[_ring] = (_at[_ring] + (key == Nav.PageUp ? -6 : 6) + many * 6) % many; Go(true, 0.6f); return true;
            case Nav.Up or Nav.Down: _ring = Math.Clamp(_ring + (key == Nav.Up ? -1 : 1), 0, _rings.Count - 1); Go(true, 0.55f); return true;
            case Nav.Select: Page.Open(_rings[_ring].Titles[_at[_ring]]); return true;
            case Nav.PlayPause: Page.More(_rings[_ring].Titles[_at[_ring]]); return true;
        }
        return false;
    }

    public override void Click(int title)
    {
        for (var r = 0; r < _rings.Count; r++)
            if (_rings[r].Titles.IndexOf(title) is var i and >= 0) { (_ring, _at[r]) = (r, i); Go(true, 0.6f); return; }
    }
    public override bool Zoom(int by) => OnNav(by > 0 ? Nav.Up : Nav.Down);

    public override IEnumerable<SpaceWord> Words
    {
        get
        {
            for (var r = 0; r < _rings.Count; r++)
                if (Math.Abs(r - _ring) <= 1) yield return new(_rings[r].Title, new(0, (_ring - r) * Floor + High / 2 + (r == _ring && _inside ? 0.44f : 0.24f), 0), r == _ring ? 32 : 24, r == _ring ? 1 : 0.55);
        }
    }
    public override string? Why(int title) => _rings.Count > 0 && _rings[_ring].Title == "Recommended for you" && Page.Taste.Because(title) is var w and >= 0 ? $"Because you watched {Finds[w].Name}" : null;
    public override IEnumerable<(string, string)> Hints => [("OK", "Details"), ("Play", "More like this")];

    /// <summary>Plex's lists arrived.</summary>
    public void Renew() { var inside = _inside; Show(); if (inside) Enter(); }
}
