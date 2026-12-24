using System.Numerics;
using VibeCast.Core;

namespace VibeCast;

/// <summary>All films and series on one map, those alike beside each other. OK goes nearer in two steps, and Back goes away again.</summary>
internal sealed class MapWay(DiscoverScreen page) : Way(page)
{
    public override string Id => "map";
    public override string Name => "Map";
    public override string About => "16,000 films and series on one map. The more two have in common, the closer together they are.";
    public override string Mark => "M9 3.6L3 5.8v14.6l6-2.2 6 2.2 6-2.2V3.6l-6 2.2zM8.4 5.6v10.9l-3.8 1.4V7zM10 5.7l4.2 1.5v11L10 16.7zM15.8 7.4l3.6-1.3v11l-3.6 1.3z";
    public override Mood Mood => new(Rgb(0x0A0A2A), Rgb(0x3A4CE0), Rgb(0xC03A9A));

    private static readonly float[] Away = [5.6f, 15.5f, 0];
    private int _at = -1, _step = 2;
    private bool _inside;
    private AtlasRegion? _region;

    private Vector3 Place(int i) => Place(Atlas.Titles[i].Column, Atlas.Titles[i].Row);
    private Vector3 Place(float column, float row) => new((column - Atlas.Columns / 2f) * StepX, (Atlas.Rows / 2f - row) * StepY, 0);

    private Sight Sight()
    {
        if (_step == 2)
        {
            // All of the map, from top to bottom or from side to side.
            var high = Atlas.Rows * StepY / Space.Lens;
            var wide = Atlas.Columns * StepX / Space.Lens / Page.Aspect;
            var far = Math.Max(high, wide) * (_inside ? 0.86f : 1.0f);
            var focus = _inside && _at >= 0 ? Place(_at) * 0.16f : new(0, -8, 0);
            return new(new(focus.X, focus.Y - far * 0.10f, far), new(focus.X, focus.Y, 0), 0.0009f, Clear: 900);
        }
        var p = Place(_at);
        var away = Away[_step];
        return new(new(p.X, p.Y - away * 0.09f, away), new(p.X, p.Y - away * 0.055f, 0), _step == 0 ? 0.02f : 0.006f, Clear: away * 9);
    }

    public override void Show()
    {
        (_inside, _step) = (false, 2);
        var to = new Dictionary<int, Pose>(Atlas.Titles.Length);
        foreach (var t in Atlas.Titles) to[t.Index] = new(Place(t.Index));
        Page.Do(s =>
        {
            s.Arrange(to, 1.5f, i => i < Atlas.Titles.Length ? Place(i).Length() * 0.007f + (i * 7919 % 97) * 0.002f : 0);
            s.Darken(i => i < Atlas.Titles.Length ? 0.30f - 0.30f * Atlas.Titles[i].Fame : 0);
            s.Light(i => Page.Taste.Knows(i) ? 1 : 0);
            s.Select(-1);
            s.Look(Sight(), 1.1f);
        });
    }

    public override void Enter()
    {
        _inside = true;
        if (_at < 0) _at = Page.Taste.Watched.FirstOrDefault(-1);
        if (_at < 0) _at = Atlas.Titles.Where(t => t.Fame > 0.99f).OrderBy(t => Place(t.Index).LengthSquared()).First().Index;
        _region = Nearest(_at);
        Go(0.8f);
    }

    public override void Leave() => _inside = false;

    private AtlasRegion Nearest(int title) => Atlas.Regions.Where(r => r.Large).MinBy(r => Far(Atlas.Titles[title], r.X, r.Y))!;
    private static float Far(AtlasTitle t, float x, float y) => MathF.Pow((t.Column - x) * StepX, 2) + MathF.Pow((t.Row - y) * StepY, 2);
    private AtlasTitle Best(float x, float y, float reach) => Atlas.Titles.MaxBy(t => (t.Fame + (Page.Taste.Knows(t.Index) ? 0.02f : 0)) * 1.6f - Far(t, x, y) / (reach * reach))!;

    private void Go(float pace)
    {
        Page.Do(s => { s.Select(_at); s.Look(Sight(), pace); });
        Page.Tell(_step == 2 ? -1 : _at, _step == 2 ? _region?.Name : null);
        Page.Hint();
    }

    public override bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Left or Nav.Right or Nav.Up or Nav.Down: Move(key); return true;
            case Nav.Select when _step == 0: Page.Open(_at); return true;
            case Nav.Select or Nav.PageUp: return Zoom(1) || key == Nav.PageUp;
            case Nav.PageDown: Zoom(-1); return true;
            case Nav.Back when _step < 2: return Zoom(-1);
            case Nav.PlayPause: Page.More(_at); return true;
        }
        return false;
    }

    public override bool Zoom(int by)
    {
        var step = Math.Clamp(_step - by, 0, 2);
        if (step == _step) return false;
        _step = step;
        if (step == 2) _region = Nearest(_at);
        Go(step == 2 ? 0.75f : 0.6f);
        return true;
    }

    private void Move(Nav key)
    {
        var (x, y) = key switch { Nav.Left => (-1, 0), Nav.Right => (1, 0), Nav.Up => (0, -1), _ => (0, 1) };
        var t = Atlas.Titles[_at];
        if (_step == 2)
        {
            // From one part of the map to the next one in that direction.
            var from = _region ?? Nearest(_at);
            var next = Atlas.Regions.Where(r => r.Large && r != from).Select(r => (r, Dx: (r.X - from.X) * StepX, Dy: (r.Y - from.Y) * StepY))
                .Select(r => (r.r, Along: r.Dx * x + r.Dy * y, Beside: Math.Abs(r.Dx * y) + Math.Abs(r.Dy * x))).Where(r => r.Along > 1 && r.Along > r.Beside * 0.45f)
                .OrderBy(r => r.Along + r.Beside * 1.3f).FirstOrDefault().r;
            if (next is null) return;
            _region = next;
            _at = Best(next.X, next.Y, 9).Index;
            Go(0.5f);
            return;
        }
        if (_step == 1)
        {
            // A few posters at a time, to one that people know.
            var next = Atlas.Titles.Where(o => o != t).Select(o => (o, Along: (o.Column - t.Column) * StepX * x + (o.Row - t.Row) * StepY * y, Beside: Math.Abs((o.Column - t.Column) * StepX * y) + Math.Abs((o.Row - t.Row) * StepY * x)))
                .Where(o => o.Along is > 1.6f and < 7 && o.Beside < o.Along * 0.8f).OrderByDescending(o => o.o.Fame * 3.2f - Math.Abs(o.Along - 3) * 0.28f - o.Beside * 0.45f).FirstOrDefault().o;
            if (next is null) return;
            _at = next.Index;
            Go(0.36f);
            return;
        }
        // To the next poster, over gaps, and to the row beside when there is nothing straight ahead.
        for (var side = 0; side < 12; side++)
            foreach (var off in side == 0 ? new[] { 0 } : [side, -side])
                for (var k = 1; k < 7 + side * 2; k++)
                    if (Atlas.At(t.Column + x * k + y * off, t.Row + y * k + x * off) is var i and >= 0 && (side == 0 || k >= side)) { _at = i; Go(0.26f); return; }
    }

    public override void Click(int title)
    {
        if (title >= Atlas.Titles.Length) return;
        _at = title;
        if (_step > 0) { Zoom(1); return; }
        Go(0.4f);
    }

    public override IEnumerable<SpaceWord> Words
    {
        get
        {
            if (_step == 0) yield break;
            foreach (var r in Atlas.Regions)
                if (_step == 2 ? r.Large : true) yield return new(r.Name, Place(r.X, r.Y), _step == 2 ? (r == _region && _inside ? 34 : 23) : r.Large ? 38 : 25, _step == 2 && _inside && r != _region ? 0.72 : 1);
        }
    }

    public override string? Why(int title) => Page.Taste.Because(title) is var w and >= 0 ? $"Like {Finds[w].Name}" : null;
    public override IEnumerable<(string, string)> Hints => _step switch { 2 => [("OK", "Go closer")], 1 => [("OK", "Go closer"), ("Back", "Whole map")], _ => [("OK", "Details"), ("Play", "More like this"), ("Back", "Zoom out")] };
}
