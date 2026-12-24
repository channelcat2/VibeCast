using System.Numerics;

namespace VibeCast;

/// <summary>A flight through time: each year is a wall of its best known titles, and the next year waits behind it.</summary>
internal sealed class YearsWay(DiscoverScreen page) : WallWay(page)
{
    public override string Id => "years";
    public override string Name => "Through the years";
    public override string About => "Fly through film and television history, one year after another.";
    public override string Mark => "M12 2a10 10 0 1 0 10 10h-2a8 8 0 1 1-2.6-5.9L15 8.5h6.5V2l-2.7 2.7A10 10 0 0 0 12 2zM11 7v5.6l4.4 2.6.9-1.5-3.6-2.2V7z";
    public override Mood Mood => new(Rgb(0x1C0E08), Rgb(0xD0702A), Rgb(0x8A2A5A));
    private const float Deep = 9.5f;
    private const int Many = 21;
    private readonly SortedDictionary<int, List<int>> _years = [];
    private int _year;
    private bool _ruler;

    private void Fill()
    {
        if (_years.Count > 0) return;
        foreach (var g in Atlas.Titles.Where(t => t.Year <= DateTime.Today.Year).GroupBy(t => t.Year))
        {
            var best = g.OrderByDescending(t => t.Fame + Page.Taste.Likely(t.Index) * 0.05f).Take(Many).Select(t => t.Index).ToList();
            if (best.Count < 4) continue;
            // The best known in the middle, the others around them.
            var order = Enumerable.Range(0, best.Count).OrderBy(i => { var c = (best.Count + 2) / 3; return Math.Abs(i / 3 - (c - 1) / 2f) + Math.Abs(i % 3 - 1) * 0.6f; }).ToArray();
            var wall = new int[best.Count];
            for (var k = 0; k < best.Count; k++) wall[order[k]] = best[k];
            _years[g.Key] = [.. wall];
        }
        _year = _years.Keys.LastOrDefault(y => y % 10 == 9 && y == 1999, _years.Keys.Last());
    }

    private float Z(int year) => -(year - 1960) * Deep;
    protected override Vector3 Middle => new(0, 0.35f, 0);

    public override void Show()
    {
        Fill();
        Titles = _years[_year];
        Index = Best();
        var to = new Dictionary<int, Pose>();
        foreach (var (year, titles) in _years)
        {
            var columns = (titles.Count + 2) / 3;
            for (var i = 0; i < titles.Count; i++)
                to[titles[i]] = new(new((i / 3 - (columns - 1) / 2f) * StepX, 0.35f + (1 - i % 3) * StepY, Z(year)));
        }
        Page.Do(s =>
        {
            s.Arrange(to, 1.1f, i => to.TryGetValue(i, out var p) ? Math.Clamp(Math.Abs(p.At.Z - Z(_year)) * 0.012f, 0, 0.8f) : 0);
            s.Darken(_ => 0);
            s.Light(i => Page.Taste.Knows(i) ? 0.35f : 0);
            s.Select(-1);
            s.Look(See(false), 0.9f);
        });
        base.Leave();
    }

    private int Best() => Titles.Select((t, i) => (t, i)).OrderByDescending(x => Finds[x.t].Atlas!.Fame).First().i;

    private Sight See(bool inside)
    {
        var x = inside && Titles.Count > 0 ? (Index / 3 - (Columns - 1) / 2f) * StepX * 0.35f : 0;
        return inside ? new(new(x, 0.35f, Z(_year) + 6.6f), new(x, 0.02f, Z(_year)), 0.012f, -1.38f, 30) : new(new(2.6f, 1.1f, Z(_year) + 8.6f), new(0, -0.5f, Z(_year)), 0, -1.38f, 40);
    }
    protected override Sight Sight(bool inside) => See(inside);

    public override void Enter() { base.Enter(); Say(); }

    private void Go(int by)
    {
        var all = _years.Keys.ToList();
        var next = all[Math.Clamp(all.IndexOf(_year) + by, 0, all.Count - 1)];
        if (next == _year) return;
        _year = next;
        Titles = _years[next];
        Index = Best();
        Focus(Index, 0.42f);
        Say();
    }

    protected override void Focus(int index, float pace = 0.3f)
    {
        base.Focus(index, pace);
        if (_ruler) { Page.Do(s => s.Select(-1)); Page.Tell(-1); }
    }

    private void Say() { Page.Big(_year.ToString(), _ruler); Page.Hint(); }

    protected override bool Edge(Nav key)
    {
        switch (key)
        {
            case Nav.Left or Nav.Right: Go(key == Nav.Left ? -1 : 1); return true;
            case Nav.Up when !_ruler: _ruler = true; Focus(Index); Say(); return true;
        }
        return true;
    }

    public override bool OnNav(Nav key)
    {
        if (_ruler)
            switch (key)
            {
                case Nav.Left or Nav.Right: Go(key == Nav.Left ? -1 : 1); return true;
                case Nav.Up: return true;
                case Nav.Down or Nav.Select or Nav.Back: _ruler = false; Focus(Index); Say(); return true;
            }
        if (key is Nav.PageUp or Nav.PageDown) { Go(key == Nav.PageUp ? 1 : -1); return true; }
        return base.OnNav(key);
    }

    public override bool Zoom(int by) { Go(by); return true; }
    public override void Leave() { base.Leave(); _ruler = false; Page.Big(null, false); }
    public override IEnumerable<(string, string)> Hints => _ruler ? [("←  →", "Year"), ("OK", "Choose a title")] : [("OK", "Details"), ("↑", "Change year")];
    public override string? Why(int title) => Finds[title].Atlas is { Awards: > 2 } t ? $"{t.Awards} awards" : null;
}
