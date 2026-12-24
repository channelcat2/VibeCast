using System.Numerics;

namespace VibeCast;

/// <summary>One title by chance, out of a whirl of many. What was watched makes some likelier than others.</summary>
internal sealed class SurpriseWay(DiscoverScreen page) : Way(page)
{
    public override string Id => "surprise";
    public override string Name => "Surprise me";
    public override string About => "Let chance decide. One press, one title.";
    public override string Mark => "M5.4 3h13.2A2.4 2.4 0 0 1 21 5.4v13.2a2.4 2.4 0 0 1-2.4 2.4H5.4A2.4 2.4 0 0 1 3 18.6V5.4A2.4 2.4 0 0 1 5.4 3zM8 6.4a1.6 1.6 0 1 0 0 3.2 1.6 1.6 0 0 0 0-3.2zM16 6.4a1.6 1.6 0 1 0 0 3.2 1.6 1.6 0 0 0 0-3.2zM12 10.4a1.6 1.6 0 1 0 0 3.2 1.6 1.6 0 0 0 0-3.2zM8 14.4a1.6 1.6 0 1 0 0 3.2 1.6 1.6 0 0 0 0-3.2zM16 14.4a1.6 1.6 0 1 0 0 3.2 1.6 1.6 0 0 0 0-3.2z";
    public override Mood Mood => new(Rgb(0x140A2A), Rgb(0x8A3AF0), Rgb(0xF0506A));

    private const int Many = 420;
    private readonly Random _chance = new();
    private readonly List<int> _was = [];
    private int[] _all = [];
    private int _one = -1, _turn;
    private bool _inside;

    private Pose Orbit(int k, float turn)
    {
        // Three belts that cross each other.
        var belt = k % 3;
        var a = k * MathF.Tau / (Many / 3f) / 3 + turn * (belt == 1 ? -1 : 1);
        var r = 5.2f + belt * 1.5f + (k * 37 % 11) * 0.07f;
        var p = new Vector3(MathF.Cos(a) * r, MathF.Sin(k * 1.7f) * 0.5f, MathF.Sin(a) * r);
        p = Vector3.Transform(p, Matrix4x4.CreateRotationZ((belt - 1) * 0.55f) * Matrix4x4.CreateRotationX(0.32f));
        return new(p + new Vector3(0, 0.3f, -6f), 0.95f, MathF.PI / 2 - a);
    }

    private void Whirl(float lasts, float turn, int without)
    {
        var to = new Dictionary<int, Pose>(Many);
        for (var k = 0; k < _all.Length; k++) if (_all[k] != without) to[_all[k]] = Orbit(k, turn);
        if (without >= 0) to[without] = new(new(0, 0.40f, 0), 2.25f);
        Page.Do(s => { s.Arrange(to, lasts, i => i == without ? lasts * 0.35f : i % 23 * 0.008f); s.Darken(i => without >= 0 && i != without ? 0.55f : 0); s.Light(_ => 0); });
    }

    private Sight Sight => new(new(0, _inside ? 0.1f : -0.3f, _inside ? 6 : 8), new(0, _inside ? 0 : -0.55f, 0), 0, Clear: 26);

    public override void Show()
    {
        _inside = false;
        _all = Atlas.Titles.Where(t => t.Fame > 0.8f).OrderBy(_ => _chance.Next()).Take(Many).Select(t => t.Index).ToArray();
        Whirl(1.2f, 0, -1);
        Page.Do(s => { s.Select(-1); s.Look(Sight, 0.9f); });
    }

    public override void Enter() { _inside = true; Again(); }
    public override void Leave() { _inside = false; _turn++; }

    private int Draw()
    {
        // Mostly something that fits, now and then something else altogether.
        var fits = Page.Taste.Any && _chance.Next(4) > 0;
        var all = Atlas.Titles.Where(t => t.Fame > (fits ? 0.4f : 0.72f) && t.Year <= DateTime.Today.Year && !Page.Taste.Knows(t.Index) && !_was.Contains(t.Index) && (!fits || Page.Taste.Likely(t.Index) > 0.25f)).ToList();
        return all.Count == 0 ? _all[0] : all[_chance.Next(all.Count)].Index;
    }

    private async void Again()
    {
        var turn = ++_turn;
        var next = Draw();
        _was.Add(next);
        if (Array.IndexOf(_all, next) < 0) _all[_chance.Next(_all.Length)] = next;
        Page.Do(s => { s.Select(-1); s.Look(Sight, 0.6f); });
        Page.Tell(-1);
        Whirl(1.15f, 1.9f + _turn, -1);
        await Task.Delay(780);
        if (turn != _turn) return;
        _one = next;
        Whirl(0.9f, 2.3f + _turn, next);
        await Task.Delay(560);
        if (turn != _turn) return;
        Page.Do(s => s.Select(next));
        Page.Tell(next);
        Page.Hint();
    }

    public override bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Select when _one >= 0 && Space.Selected == _one: Page.Open(_one); return true;
            case Nav.Right or Nav.Down or Nav.Next or Nav.PlayPause: Again(); return true;
            case Nav.Up: if (_one >= 0) Page.More(_one); return true;
            case Nav.Left when _was.Count > 1:
                _turn++;
                _was.RemoveAt(_was.Count - 1);
                _one = _was[^1];
                Whirl(0.9f, 2.3f + _turn, _one);
                Page.Do(s => s.Select(_one));
                Page.Tell(_one);
                return true;
            case Nav.Left or Nav.Select: return true;
        }
        return false;
    }
    public override bool Zoom(int by) => true;
    public override string? Why(int title) => Page.Taste.Because(title) is var w and >= 0 ? $"Because you watched {Finds[w].Name}" : null;
    public override IEnumerable<(string, string)> Hints => [("OK", "Details"), ("→", "Another one"), ("↑", "More like this")];
}
