using System.Numerics;

namespace VibeCast;

/// <summary>Two titles at a time, and which one appeals more. Everything unlike the answers falls away behind them, until a handful is left.</summary>
internal sealed class DuelWay(DiscoverScreen page) : WallWay(page)
{
    public override string Id => "duel";
    public override string Name => "This or that";
    public override string About => "Pick one of two, eight times. What is left at the end is for tonight.";
    public override string Mark => "M3 4h7.4v16H3zm1.7 1.7v12.6h4V5.7zM13.6 4H21v16h-7.4z";
    public override Mood Mood => new(Rgb(0x1A0816), Rgb(0xE0386A), Rgb(0x3A6AE8));
    private const int Rounds = 8, Pool = 900;
    protected override int Rows => 2;
    protected override float Away => 5.2f;
    protected override Vector3 Middle => new(0, 0.42f, 0);
    private readonly Random _chance = new();
    private int[] _pool = [];
    private readonly Dictionary<int, float> _score = [];
    private readonly HashSet<int> _asked = [];
    private (int Left, int Right) _pair;
    private int _round, _side;
    private bool _over;

    private void Begin()
    {
        (_round, _side, _over) = (0, 0, false);
        _asked.Clear();
        _score.Clear();
        _pool = Atlas.Titles.Where(t => t.Fame > 0.84f && t.Year >= 1960 && !Page.Taste.Knows(t.Index)).OrderBy(_ => _chance.Next()).Take(Pool).Select(t => t.Index).ToArray();
        foreach (var i in _pool) _score[i] = Page.Taste.Likely(i) * 0.6f;
        Cloud(1.2f);
        Next();
    }

    /// <summary>All that are still possible float behind the two.</summary>
    private void Cloud(float lasts)
    {
        var to = new Dictionary<int, Pose>();
        for (var k = 0; k < _pool.Length; k++)
        {
            var a = k * 2.39996f;
            var r = MathF.Sqrt((k + 6f) / _pool.Length) * 17;
            to[_pool[k]] = new(new(MathF.Cos(a) * r * 1.35f, MathF.Sin(a) * r * 0.8f + 0.5f, -13 - (k * 31 % 17) * 0.8f), 1.5f, MathF.Sin(k) * 0.4f, 0, MathF.Cos(k * 1.3f) * 0.12f);
        }
        Page.Do(s => { s.Arrange(to, lasts, i => i % 37 * 0.012f); s.Light(_ => 0); s.Look(new(new(0, 0.1f, 5.2f), new(0, 0.05f, 0), 0, Clear: 34), 0.8f); });
    }

    public override void Show() { Begin(); Page.Do(s => { s.Select(-1); s.Look(new(new(0, -0.35f, 6.6f), new(0, -0.5f, 0), 0, Clear: 34), 0.9f); }); }
    public override void Enter() { if (_over) { base.Enter(); return; } Side(_side); }

    /// <summary>What a title is like, to compare it with others.</summary>
    private float Alike(int a, int b)
    {
        var (x, y) = (Atlas.Titles[a], Atlas.Titles[b]);
        var both = BitOperations.PopCount(x.Genres & y.Genres);
        var any = Math.Max(1, BitOperations.PopCount(x.Genres | y.Genres));
        return 1.5f * both / any + 0.5f * (1 - Math.Abs(x.Light - y.Light)) + 0.5f * (1 - Math.Abs(x.Tense - y.Tense)) + (x.Series == y.Series ? 0.35f : 0) + 0.5f * (1 - Math.Min(1, Math.Abs(x.Year - y.Year) / 35f))
            + (x.Like.Contains(b) || y.Like.Contains(a) ? 1.2f : 0);
    }

    private void Next()
    {
        // Of the best that are left, two as different as possible, so that the answer says a lot.
        var left = _pool.Where(i => !_asked.Contains(i)).OrderByDescending(i => _score[i]).Take(Math.Max(14, Pool >> _round)).ToList();
        var one = left[_chance.Next(Math.Min(left.Count, 40))];
        var two = left.Where(i => i != one).OrderBy(i => Alike(one, i) - _chance.NextSingle() * 0.5f - Atlas.Titles[i].Fame * 0.3f).First();
        _pair = _chance.Next(2) == 0 ? (one, two) : (two, one);
        _asked.Add(one); _asked.Add(two);
        Page.Do(s =>
        {
            s.Send(_pair.Left, new(new(-1.0f, 0.30f, 0), 2.05f, 0.18f), 0.75f, 0.08f);
            s.Send(_pair.Right, new(new(1.0f, 0.30f, 0), 2.05f, -0.18f), 0.75f, 0.14f);
        });
        Shade();
    }

    private void Shade()
    {
        var keep = Math.Max(10, (int)(Pool * MathF.Pow(0.56f, _round)));
        var stays = _pool.OrderByDescending(i => _score[i]).Take(keep).ToHashSet();
        Page.Do(s => s.Darken(i => i == _pair.Left || i == _pair.Right ? 0 : stays.Contains(i) ? 0.12f : 0.93f));
    }

    private void Side(int side)
    {
        _side = side;
        var title = side < 0 ? _pair.Left : side > 0 ? _pair.Right : -1;
        Page.Do(s => { s.Select(title); s.Look(new(new(side * 0.12f, 0.1f, 5.2f), new(side * 0.06f, 0.02f, 0), 0, Clear: 34), 0.4f); });
        Page.Tell(title, side == 0 ? "Which one appeals to you more?" : null);
        Page.Progress(_round, Rounds);
        Page.Hint();
    }

    private void Choose(int side)
    {
        var (yes, no) = side < 0 ? (_pair.Left, _pair.Right) : (_pair.Right, _pair.Left);
        foreach (var i in _pool) _score[i] += side == 0 ? -0.35f * (Alike(i, yes) + Alike(i, no)) : Alike(i, yes) - 0.75f * Alike(i, no);
        if (side != 0) _score[yes] += 2.5f;
        else (_score[yes], _score[no]) = (_score[yes] - 3, _score[no] - 3);
        _score[no] -= 2;
        // They fly back to the others: the one that was chosen up, the other one down.
        Page.Do(s =>
        {
            s.Send(yes, new(new(side * 3f, 9, -16), 1.5f), 0.8f);
            s.Send(no, new(new(-side * 3f, -10, -16), 1.5f, roll: 0.8f), 0.8f);
        });
        if (side != 0 || _round > 0) _round++;
        if (_round >= Rounds) { End(); return; }
        Next();
        Side(0);
    }

    private void End()
    {
        _over = true;
        Titles = _pool.OrderByDescending(i => _score[i] + Atlas.Titles[i].Fame * 0.4f).Take(12).ToList();
        Index = 4;
        Build(1.2f);
        Page.Progress(0, 0);
        base.Enter();
        Page.Hint();
    }

    public override bool OnNav(Nav key)
    {
        if (_over)
        {
            if (key is Nav.PlayPause) { Page.Say("Starting again"); Begin(); Side(0); return true; }
            return base.OnNav(key);
        }
        switch (key)
        {
            case Nav.Left or Nav.Right:
                Side(key == Nav.Left ? -1 : 1);
                return true;
            case Nav.Select: if (_side != 0) Choose(_side); return true;
            case Nav.Down: Choose(0); return true;
            case Nav.Up: Side(0); return true;
            case Nav.PlayPause when _side != 0: Page.Open(_side < 0 ? _pair.Left : _pair.Right); return true;
        }
        return false;
    }

    public override void Click(int title)
    {
        if (_over) { base.Click(title); return; }
        if (title == _pair.Left) Side(-1); else if (title == _pair.Right) Side(1);
    }
    public override bool Zoom(int by) => true;
    public override void Leave() { base.Leave(); Page.Progress(0, 0); }
    public override IEnumerable<(string, string)> Hints => _over ? [("OK", "Details"), ("Play", "Start again")] : _side == 0 ? [("←  →", "Choose"), ("↓", "Neither")] : [("OK", "This one"), ("↓", "Neither"), ("Play", "Details")];
    public override string? Why(int title) => null;
}
