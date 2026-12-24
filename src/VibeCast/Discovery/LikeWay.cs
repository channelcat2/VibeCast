using System.Numerics;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>From one title to those most like it, each with what they have in common. Every step makes a new circle, and Back goes the same way back.</summary>
internal sealed class LikeWay : Way
{
    public LikeWay(DiscoverScreen page) : base(page) => _box = new(() => Open(), Look, () => Results(0));

    public override string Id => "like";
    public override string Name => "More like this";
    public override string About => Page.Taste.Any ? "Start with something you watched or any title you search for, and follow what it has in common with others." : "Search for a title you like, and follow what it has in common with others.";
    public override string Mark => "M12 8.6a3.4 3.4 0 1 0 0 6.8 3.4 3.4 0 0 0 0-6.8zM4.5 2.6a2.4 2.4 0 1 0 1.7 4.1l2.4 2 1-1.2-2.4-2A2.4 2.4 0 0 0 4.5 2.6zM19.5 2.6a2.4 2.4 0 0 0-2.6 2.9l-2.5 2 1 1.2 2.5-2a2.4 2.4 0 1 0 1.6-4.1zM8.6 15.3l-2.4 2a2.4 2.4 0 1 0 1 1.2l2.4-2zM15.4 15.3l-1 1.2 2.5 2a2.4 2.4 0 1 0 .9-1.2z";
    public override Mood Mood => new(Rgb(0x061A14), Rgb(0x1EB07A), Rgb(0x3A62D8));

    /// <summary>Around the one in the middle, on the right and on the left of it.</summary>
    private static readonly Vector3[] Around = [new(1.75f, 0.86f, 0), new(1.75f, -0.62f, 0), new(-1.75f, 0.86f, 0), new(-1.75f, -0.62f, 0), new(3.0f, 0.86f, -0.35f), new(3.0f, -0.62f, -0.35f), new(-3.0f, 0.86f, -0.35f), new(-3.0f, -0.62f, -0.35f)];
    private const float Lift = 0.32f;
    private readonly Stack<int> _path = new();
    private int[] _ring = [];
    private int _middle = -1, _focus = -1;
    private bool _inside;

    public void From(int title) { _path.Clear(); _middle = title; _step = Finding.Not; }

    private void Pick()
    {
        var watched = Page.Taste.Watched;
        _middle = watched.Count > 0 ? watched[new Random().Next(Math.Min(12, watched.Count))] : Atlas.Titles.Where(t => t.Fame > 0.985f).OrderBy(_ => Guid.NewGuid()).First().Index;
    }

    private void Arrange(float lasts)
    {
        _lined = false;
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
        To(Finding.Not);
        if (_middle < 0) Pick();
        Arrange(1.1f);
        Page.Do(s => { s.Select(-1); s.Look(Sight, 0.9f); });
    }
    public override void Enter() { _inside = true; if (_ring.Length == 0) Arrange(1); To(Finding.Not); Focus(-1); }
    public override void Leave() { _inside = false; _path.Clear(); To(Finding.Not); }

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

    // ---- Searching for a title to start with ----

    private enum Finding { Not, Button, Typing, Results }
    private const int Most = 20;
    private readonly LikeSearch _box;
    private static readonly Lazy<Task<AtlasSearch>> Search = new(() => Task.Run(() => new AtlasSearch(Atlas.Shipped)));
    private Finding _step;
    private List<int> _found = [];
    private int _at, _turn;

    public override FrameworkElement Controls => _box;
    public override Thickness Room => default;
    public override bool Writing => _step == Finding.Typing && _box.Pad.Real;
    public override void OnEscape() { if (_step == Finding.Typing) _box.Pad.OnEscape(); }

    private void To(Finding step)
    {
        _step = step;
        _box.Focused = step == Finding.Button;
        _box.Show(step == Finding.Typing, step is Finding.Not or Finding.Button);
        if (step is Finding.Not or Finding.Button) _box.Say("");
    }

    /// <summary>The keys come, and above them what fits. Until something is typed that is what was watched and what everybody knows.</summary>
    private void Open(string? text = null)
    {
        var fresh = _step is Finding.Not or Finding.Button;
        To(Finding.Typing);
        if (fresh) { _at = 0; _box.Pad.Set(text ?? ""); Look(); }
        _box.Pad.Active = true;
        Page.Do(s => { s.Select(-1); s.Look(Below, 0.6f); });
        Page.Tell(-1);
        Page.Hint();
    }

    private void Shut()
    {
        _turn++;
        To(Finding.Not);
        Arrange(0.9f);
        Focus(-1);
    }

    private async void Look()
    {
        if (_step is not (Finding.Typing or Finding.Results)) return;
        var turn = ++_turn;
        var words = _box.Pad.Text.Trim();
        List<int> found;
        if (words.Length == 0) found = [.. Page.Taste.Watched.Take(8).Concat(Atlas.Titles.OrderByDescending(t => t.Fame).Take(Most).Select(t => t.Index)).Distinct().Take(Most)];
        else
        {
            var search = await Search.Value;
            found = await Task.Run(() => search.Find(words, Most));
        }
        if (turn != _turn) return;
        _box.Say(found.Count == 0 ? $"No titles found for “{words}”" : "");
        if (found.SequenceEqual(_found) && Space.Of(found.FirstOrDefault()).Solid > 0 && _lined) return;
        _found = found;
        _at = 0;
        Line(0.5f);
    }
    private bool _lined;

    /// <summary>What was found stands in a line, with the one in focus in sight.</summary>
    private void Line(float lasts)
    {
        const float wide = 1.16f;
        _lined = true;
        var half = (_found.Count - 1) / 2f;
        var from = Math.Clamp(_at, Math.Min(half, 2.5f), Math.Max(half, _found.Count - 3.5f));
        var to = new Dictionary<int, Pose>();
        for (var k = 0; k < _found.Count; k++)
        {
            var x = (k - from) * wide;
            to[_found[k]] = new(new(x, 0.86f, -MathF.Abs(x) * 0.05f), 1.55f, -x * 0.045f, solid: Math.Clamp(5.2f - MathF.Abs(x), 0, 1));
        }
        Page.Do(s => { s.Arrange(to, lasts, null, true); s.Darken(_ => 0); s.Light(i => Page.Taste.Knows(i) ? 0.28f : 0); });
    }
    private static Sight Below => new(new(0, 0.1f, 6.7f), new(0, -0.05f, 0), 0, Clear: 26);

    private void Results(int at)
    {
        if (_found.Count == 0) return;
        To(Finding.Results);
        _at = Math.Clamp(at, 0, _found.Count - 1);
        Line(0.5f);
        Page.Do(s => s.Select(_found[_at]));
        Page.Tell(_found[_at]);
        Page.Hint();
    }

    private void Choose(int title)
    {
        _turn++;
        To(Finding.Not);
        if (title == _middle) { Arrange(0.95f); Focus(-1); return; }
        Follow(title);
    }

    /// <summary>A letter from a real keyboard begins a search, wherever one is. Only P is a button of its own until then.</summary>
    public override bool OnText(string text)
    {
        if (_step == Finding.Typing) return _box.Pad.OnText(text);
        if (text.Length == 0 || !char.IsLetterOrDigit(text[0]) || _step == Finding.Not && text is "p" or "P") return false;
        Open();
        return _box.Pad.OnText(text);
    }
    public override bool OnPad(PadButton b)
    {
        if (_step != Finding.Typing) return false;
        if (b != PadButton.RightShoulder) return _box.Pad.OnPad(b);
        Results(0);
        return true;
    }
    public override SpokenBox? Box => _step == Finding.Not ? null : new(SpokenField.Words, text =>
    {
        Open();
        _box.Pad.Box.Fill(text);
    });

    private bool Searching(Nav key)
    {
        switch (_step)
        {
            case Finding.Button:
                if (key == Nav.Select) Open();
                else if (key is Nav.Down or Nav.Back) { To(Finding.Not); Focus(-1); }
                return true;
            case Finding.Typing:
                if (_box.Pad.OnNav(key)) return true;
                if (key == Nav.Back) Shut();
                else if (key is Nav.Up or Nav.PageDown) { if (_found.Count > 0) Sounds.Play(Cue.Move); Results(_at); }
                return true;
            default:
                if (key is Nav.Left or Nav.Right) Results(_at + (key == Nav.Left ? -1 : 1));
                else if (key is Nav.PageUp or Nav.PageDown) Results(_at + (key == Nav.PageUp ? -5 : 5));
                else if (key == Nav.Select) Choose(_found[_at]);
                else if (key == Nav.PlayPause) Page.Open(_found[_at]);
                else if (key is Nav.Down or Nav.Back) Open();
                return true;
        }
    }

    public override bool OnNav(Nav key)
    {
        if (_step != Finding.Not) return Searching(key);
        switch (key)
        {
            case Nav.Left or Nav.Right or Nav.Up or Nav.Down:
                var at = _focus < 0 ? new(0, 0.12f, 0) : Around[_focus];
                var (x, y) = key switch { Nav.Left => (-1, 0), Nav.Right => (1, 0), Nav.Up => (0, 1), _ => (0, -1) };
                var next = Enumerable.Range(-1, _ring.Length + 1).Where(k => k != _focus).Select(k => (k, D: (k < 0 ? new Vector3(0, 0.12f, 0) : Around[k]) - at)).Select(o => (o.k, Along: o.D.X * x + o.D.Y * y, Beside: Math.Abs(o.D.X * y) + Math.Abs(o.D.Y * x)))
                    .Where(o => o.Along > 0.3f && (x != 0 || o.Beside < 0.5f)).OrderBy(o => o.Along + o.Beside * 0.6f).ToList();
                if (next.Count > 0) Focus(next[0].k);
                else if (key == Nav.Up) { To(Finding.Button); Page.Do(s => s.Select(-1)); Page.Tell(-1); Page.Hint(); }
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
        if (_step is Finding.Typing or Finding.Results) { if (_found.Contains(title)) Choose(title); return; }
        if (_step == Finding.Button) To(Finding.Not);
        if (title == _middle) Focus(-1);
        else if (Array.IndexOf(_ring, title) is var k and >= 0) Focus(k);
        else if (title < Atlas.Titles.Length) Follow(title);
    }

    public override IEnumerable<SpaceWord> Words
    {
        get
        {
            if (!_inside || _step is Finding.Typing or Finding.Results) yield break;
            for (var k = 0; k < _ring.Length; k++)
                if (Atlas.Common(Atlas.Titles[_middle], Atlas.Titles[_ring[k]]) is { } c && k != _focus) yield return new(c, default, 17, 0.8, _ring[k]);
        }
    }
    public override string? Why(int title) => title == _middle || _step == Finding.Results ? null : Atlas.Common(Atlas.Titles[_middle], Atlas.Titles[title]);
    public override IEnumerable<(string, string)> Hints => _step switch
    {
        Finding.Button => [("OK", "Search")],
        Finding.Typing => [],
        Finding.Results => [("OK", "More like this"), ("Play", "Details"), ("↓", "Search")],
        _ => _focus < 0 ? [("OK", "Details"), ("Play", "Another title"), ("↑", "Search")] : [("OK", "Follow"), ("Play", "Details")],
    };
}
