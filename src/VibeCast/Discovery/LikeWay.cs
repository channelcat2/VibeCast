using System.Numerics;

namespace VibeCast;

/// <summary>From one title to those most like it, each with what they have in common. Every step makes a new circle, and Back goes the same way back.</summary>
internal sealed class LikeWay(DiscoverScreen page) : Way(page)
{
    public override string Id => "like";
    public override string Name => "More like this";
    public override string About => Page.Taste.Any ? "Start with something you watched, and follow what it has in common with others." : "Start with a title you like, and follow what it has in common with others.";
    public override string Mark => "M12 8.6a3.4 3.4 0 1 0 0 6.8 3.4 3.4 0 0 0 0-6.8zM4.5 2.6a2.4 2.4 0 1 0 1.7 4.1l2.4 2 1-1.2-2.4-2A2.4 2.4 0 0 0 4.5 2.6zM19.5 2.6a2.4 2.4 0 0 0-2.6 2.9l-2.5 2 1 1.2 2.5-2a2.4 2.4 0 1 0 1.6-4.1zM8.6 15.3l-2.4 2a2.4 2.4 0 1 0 1 1.2l2.4-2zM15.4 15.3l-1 1.2 2.5 2a2.4 2.4 0 1 0 .9-1.2z";
    public override Mood Mood => new(Rgb(0x061A14), Rgb(0x1EB07A), Rgb(0x3A62D8));

    /// <summary>Around the one in the middle, on the right and on the left of it.</summary>
    private static readonly Vector3[] Around = [new(1.75f, 0.86f, 0), new(1.75f, -0.62f, 0), new(-1.75f, 0.86f, 0), new(-1.75f, -0.62f, 0), new(3.0f, 0.86f, -0.35f), new(3.0f, -0.62f, -0.35f), new(-3.0f, 0.86f, -0.35f), new(-3.0f, -0.62f, -0.35f)];
    private const float Lift = 0.32f;
    private readonly Stack<int> _path = new();
    private int[] _ring = [];
    private int _middle = -1, _focus = -1;
    private bool _inside;

    public void From(int title) { _path.Clear(); _middle = title; }

    private void Pick()
    {
        var watched = Page.Taste.Watched;
        _middle = watched.Count > 0 ? watched[new Random().Next(Math.Min(12, watched.Count))] : Atlas.Titles.Where(t => t.Fame > 0.985f).OrderBy(_ => Guid.NewGuid()).First().Index;
    }

    private void Arrange(float lasts)
    {
        var known = _path.ToHashSet();
        // No more than three for the same reason, so that there is somewhere to go.
        var why = new Dictionary<string, int>();
        var middle = Atlas.Titles[_middle];
        _ring = middle.Like.Where(i => i != _middle && !known.Contains(i)).Concat(middle.Like.SelectMany(i => Atlas.Titles[i].Like.Take(6)).Where(i => i != _middle && !known.Contains(i))).Distinct()
            .Where(i => { var c = Atlas.Common(middle, Atlas.Titles[i]) ?? ""; why[c] = why.GetValueOrDefault(c) + 1; return why[c] <= (c == "" ? 4 : 3); }).Take(Around.Length).ToArray();
        var to = new Dictionary<int, Pose> { [_middle] = new(new(0, 0.12f + Lift, 0.3f), 2.0f) };
        for (var k = 0; k < _ring.Length; k++) to[_ring[k]] = new(Around[k] + new Vector3(0, Lift, 0), 1.3f, -Around[k].X * 0.07f);
        // What is like those lies further back.
        var far = 0;
        foreach (var i in _ring)
            foreach (var j in Atlas.Titles[i].Like.Take(7))
                if (!to.ContainsKey(j))
                {
                    var a = far * 2.39996f;
                    var r = 4.6f + far % 5 * 1.1f;
                    to[j] = new(new(MathF.Cos(a) * r * 1.45f, MathF.Sin(a) * r * 0.75f + 0.2f, -7 - far % 4 * 1.6f), 1.25f, MathF.Cos(a) * -0.3f);
                    far++;
                }
        Page.Do(s =>
        {
            s.Arrange(to, lasts, i => i == _middle ? 0 : 0.10f + Array.IndexOf(_ring, i) * 0.035f);
            s.Darken(i => i == _middle || _ring.Contains(i) ? 0 : 0.62f);
            s.Light(i => i == _middle ? 0.55f : 0);
        });
    }

    private Sight Sight => _inside ? new(new(0, 0.1f, 6.7f), new(0, -0.05f, 0), 0, Clear: 26) : new(new(0, -0.4f, 8.6f), new(0, -0.62f, 0), 0, Clear: 30);

    public override void Show()
    {
        _inside = false;
        if (_middle < 0) Pick();
        Arrange(1.1f);
        Page.Do(s => { s.Select(-1); s.Look(Sight, 0.9f); });
    }
    public override void Enter() { _inside = true; if (_ring.Length == 0) Arrange(1); Focus(-1); }
    public override void Leave() { _inside = false; _path.Clear(); }

    private void Focus(int k)
    {
        _focus = k;
        var title = k < 0 ? _middle : _ring[k];
        Page.Do(s => { s.Select(title); s.Look(Sight, 0.6f); });
        Page.Tell(title);
        Page.Hint();
    }

    private void Follow(int title)
    {
        _path.Push(_middle);
        _middle = title;
        Arrange(0.95f);
        Focus(-1);
    }

    public override bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Left or Nav.Right or Nav.Up or Nav.Down:
                var at = _focus < 0 ? new(0, 0.12f, 0) : Around[_focus];
                var (x, y) = key switch { Nav.Left => (-1, 0), Nav.Right => (1, 0), Nav.Up => (0, 1), _ => (0, -1) };
                var next = Enumerable.Range(-1, _ring.Length + 1).Where(k => k != _focus).Select(k => (k, D: (k < 0 ? new Vector3(0, 0.12f, 0) : Around[k]) - at)).Select(o => (o.k, Along: o.D.X * x + o.D.Y * y, Beside: Math.Abs(o.D.X * y) + Math.Abs(o.D.Y * x)))
                    .Where(o => o.Along > 0.3f && (x != 0 || o.Beside < 0.5f)).OrderBy(o => o.Along + o.Beside * 0.6f).ToList();
                if (next.Count > 0) Focus(next[0].k);
                return true;
            case Nav.Select when _focus < 0: Page.Open(_middle); return true;
            case Nav.Select: Follow(_ring[_focus]); return true;
            case Nav.PlayPause when _focus >= 0: Page.Open(_ring[_focus]); return true;
            case Nav.PlayPause: Pick(); _path.Clear(); Arrange(1); Focus(-1); return true;
            case Nav.Back when _path.Count > 0: _middle = _path.Pop(); Arrange(0.9f); Focus(-1); return true;
        }
        return false;
    }

    public override void Click(int title)
    {
        if (title == _middle) Focus(-1);
        else if (Array.IndexOf(_ring, title) is var k and >= 0) Focus(k);
        else if (title < Atlas.Titles.Length) Follow(title);
    }

    public override IEnumerable<SpaceWord> Words
    {
        get
        {
            if (!_inside) yield break;
            for (var k = 0; k < _ring.Length; k++)
                if (Atlas.Common(Atlas.Titles[_middle], Atlas.Titles[_ring[k]]) is { } c && k != _focus) yield return new(c, default, 17, 0.8, _ring[k]);
        }
    }
    public override string? Why(int title) => title == _middle ? null : Atlas.Common(Atlas.Titles[_middle], Atlas.Titles[title]);
    public override IEnumerable<(string, string)> Hints => _focus < 0 ? [("OK", "Details"), ("Play", "Another title")] : [("OK", "Follow"), ("Play", "Details")];
}
