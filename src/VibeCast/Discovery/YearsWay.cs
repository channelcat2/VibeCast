using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A flight through time: each year, decade or era is a wall of its best known titles, and the next one waits behind it.</summary>
internal sealed class YearsWay : WallWay
{
    public override string Id => "years";
    public override string Name => "Through the years";
    public override string About => "Fly through film and television history by year, by decade or by era.";
    public override string Mark => "M12 2a10 10 0 1 0 10 10h-2a8 8 0 1 1-2.6-5.9L15 8.5h6.5V2l-2.7 2.7A10 10 0 0 0 12 2zM11 7v5.6l4.4 2.6.9-1.5-3.6-2.2V7z";
    public override Mood Mood => new(Rgb(0x1C0E08), Rgb(0xD0702A), Rgb(0x8A2A5A));
    private const float Deep = 9.5f;
    /// <summary>So much further to the right is the wall, for the words beside it.</summary>
    private const float Aside = 0.62f;

    private enum Kind { Years, Decades, Eras }
    /// <summary>Where the focus is: on a poster, on the name of the time, or on the choice above it.</summary>
    private enum Spot { Wall, Time, Kind }
    private readonly Dictionary<Kind, List<(Period Period, List<int> Wall)>> _all = [];
    private Kind _kind;
    private Spot _spot;
    private int _now;
    private List<(Period Period, List<int> Wall)> Times => _all[_kind];

    private readonly ChipRow _kinds = new() { HoverFocus = false };
    private readonly TextBlock _name = new() { FontFamily = Ui.Font, FontWeight = FontWeights.Bold, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
    private readonly TextBlock _span = Ui.Label("", 25, bold: true), _about = Ui.Label("", 21, Ui.Dim);
    private readonly Grid _side;

    public YearsWay(DiscoverScreen page) : base(page)
    {
        foreach (var k in Enum.GetValues<Kind>())
        {
            var chip = _kinds.Add(k.ToString(), () => { }, 20);
            (chip.Padding, chip.Margin) = (new(16, 7, 16, 9), new(0, 0, 8, 0));
        }
        _kinds.Clicked += () => Page.Dispatcher.BeginInvoke(() => { To(Spot.Wall); Turn((Kind)_kinds.Index); });
        (_about.TextWrapping, _span.Margin, _about.Margin, _name.Margin) = (TextWrapping.Wrap, new(2, 8, 0, 0), new(2, 8, 0, 0), new(0, 16, 0, 0));
        var words = new StackPanel { Width = 350, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(72, 40, 0, 0), Children = { _kinds, _name, _span, _about } };
        foreach (var t in new[] { _name, _span, _about }) t.IsHitTestVisible = false;
        // The posters that pass behind the words are dark there.
        var shade = new LinearGradientBrush(Color.FromArgb(242, 6, 4, 6), Color.FromArgb(0, 6, 4, 6), 0) { GradientStops = { new(Color.FromArgb(222, 6, 4, 6), 0.62) } };
        _side = new Grid { Children = { new Border { Width = 560, HorizontalAlignment = HorizontalAlignment.Left, Background = shade, IsHitTestVisible = false }, words } };
    }

    public override FrameworkElement Controls => _side;
    public override Thickness Room => default;

    private void Fill()
    {
        if (_all.Count > 0) return;
        float Worth(AtlasTitle t) => t.Fame + Page.Taste.Likely(t.Index) * 0.05f;
        List<(Period, List<int>)> Walls(List<(Period Period, List<AtlasTitle> Best)> times) => [.. times.Select(t =>
        {
            // The best known in the middle, the others around them.
            var best = t.Best;
            var columns = (best.Count + 2) / 3;
            var order = Enumerable.Range(0, best.Count).OrderBy(i => Math.Abs(i / 3 - (columns - 1) / 2f) + Math.Abs(i % 3 - 1) * 0.6f).ToArray();
            var wall = new int[best.Count];
            for (var k = 0; k < best.Count; k++) wall[order[k]] = best[k].Index;
            return (t.Period, wall.ToList());
        })];
        _all[Kind.Years] = Walls(Periods.Years(Atlas, 21, Worth));
        _all[Kind.Decades] = Walls(Periods.Decades(Atlas, 36, Worth));
        _all[Kind.Eras] = Walls(Periods.Eras(Atlas, 36, Worth));
        _now = Math.Max(0, Times.FindIndex(t => t.Period.From == 1999));
    }

    private static float Z(int time) => -time * Deep;

    /// <summary>All walls of this kind take their places.</summary>
    private void Place(float lasts)
    {
        Titles = Times[_now].Wall;
        Index = Best();
        var to = new Dictionary<int, Pose>();
        for (var k = 0; k < Times.Count; k++)
        {
            var wall = Times[k].Wall;
            var columns = (wall.Count + 2) / 3;
            for (var i = 0; i < wall.Count; i++) to[wall[i]] = new(new((i / 3 - (columns - 1) / 2f) * StepX, 0.35f + (1 - i % 3) * StepY, Z(k)));
        }
        Page.Do(s =>
        {
            s.Arrange(to, lasts, i => to.TryGetValue(i, out var p) ? Math.Clamp(Math.Abs(p.At.Z - Z(_now)) * 0.012f, 0, 0.8f) : 0);
            s.Darken(_ => 0);
            s.Light(i => Page.Taste.Knows(i) ? 0.35f : 0);
        });
    }

    public override void Show()
    {
        Fill();
        Place(1.1f);
        Page.Do(s => { s.Select(-1); s.Look(See(false), 0.9f); });
        base.Leave();
    }

    private int Best() => Titles.Select((t, i) => (t, i)).OrderByDescending(x => Finds[x.t].Atlas!.Fame).First().i;

    private Sight See(bool inside)
    {
        var z = Z(_now);
        if (!inside) return new(new(2.6f, 1.1f, z + 8.6f), new(0, -0.5f, z), 0, -1.38f, 40);
        // A wide wall passes by further.
        var x = (Titles.Count > 0 ? (Index / 3 - (Columns - 1) / 2f) * StepX * (Columns > 8 ? 0.62f : 0.35f) : 0) - Aside;
        return new(new(x, 0.35f, z + 7.0f), new(x, 0.02f, z), 0.012f, -1.38f, 30);
    }
    protected override Sight Sight(bool inside) => See(inside);

    public override void Enter() { _spot = Spot.Wall; base.Enter(); Say(); }

    private void Go(int by)
    {
        var next = Math.Clamp(_now + by, 0, Times.Count - 1);
        if (next == _now) return;
        _now = next;
        Titles = Times[next].Wall;
        Index = Best();
        Focus(Index, 0.42f);
        Say();
    }

    /// <summary>Years, decades or eras. One stays at about the same time.</summary>
    private void Turn(Kind to)
    {
        if (to == _kind) return;
        var was = Times[_now].Period;
        var year = _kind == Kind.Years ? was.From : (was.From + Math.Min(was.To, DateTime.Today.Year)) / 2;
        _kind = to;
        _now = Times.Select((t, i) => (i, Off: Math.Max(0, Math.Max(t.Period.From - year, year - t.Period.To)))).MinBy(t => t.Off).i;
        Place(0.9f);
        Focus(Index, 0.6f);
        Say();
    }

    protected override void Focus(int index, float pace = 0.3f)
    {
        base.Focus(index, pace);
        if (_spot != Spot.Wall) { Page.Do(s => s.Select(-1)); Page.Tell(-1); }
    }

    private void To(Spot spot) { _spot = spot; Focus(Index); Say(); }

    private void Say()
    {
        var p = Times[_now].Period;
        _name.Text = p.Name;
        (_name.FontSize, _name.LineHeight) = p.Name.Length <= 5 ? (84, 92) : (44, 50);
        _name.Foreground = _spot == Spot.Time ? Ui.Accent : Ui.Text;
        _span.Text = p.About is null ? "" : p.Span;
        _about.Text = p.About ?? "";
        _kinds.Focus((int)_kind);
        _kinds.Active = _spot == Spot.Kind;
        for (var i = 0; i < _kinds.Children.Count; i++) ((Chip)_kinds.Children[i]).Current = i == (int)_kind;
        Page.Hint();
    }

    protected override bool Edge(Nav key)
    {
        if (key is Nav.Left or Nav.Right) Go(key == Nav.Left ? -1 : 1);
        else if (key == Nav.Up) To(Spot.Time);
        return true;
    }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.PageUp or Nav.PageDown) { Go(key == Nav.PageUp ? 1 : -1); return true; }
        if (_spot == Spot.Wall) return base.OnNav(key);
        switch (key)
        {
            case Nav.Left or Nav.Right when _spot == Spot.Time: Go(key == Nav.Left ? -1 : 1); return true;
            case Nav.Left or Nav.Right: Turn((Kind)Math.Clamp((int)_kind + (key == Nav.Left ? -1 : 1), 0, 2)); return true;
            case Nav.Up: To(Spot.Kind); return true;
            case Nav.Down when _spot == Spot.Kind: To(Spot.Time); return true;
            case Nav.Down or Nav.Select or Nav.Back: To(Spot.Wall); return true;
        }
        return false;
    }

    public override void Click(int title)
    {
        _spot = Spot.Wall;
        // A click on a wall further back flies there.
        if (!Titles.Contains(title) && Times.FindIndex(t => t.Wall.Contains(title)) is var k and >= 0) { _now = k; Titles = Times[k].Wall; Index = Titles.IndexOf(title); Focus(Index, 0.5f); }
        else base.Click(title);
        Say();
    }

    public override bool Zoom(int by) { Go(by); return true; }
    public override void Leave() { base.Leave(); _spot = Spot.Wall; }
    public override IEnumerable<(string, string)> Hints => _spot switch
    {
        Spot.Kind => [("←  →", "Years, decades or eras"), ("OK", "Choose a title")],
        Spot.Time => [("←  →", _kind switch { Kind.Years => "Year", Kind.Decades => "Decade", _ => "Era" }), ("↑", "Years, decades or eras"), ("OK", "Choose a title")],
        _ => [("OK", "Details"), ("↑", _kind switch { Kind.Years => "Change year", Kind.Decades => "Change decade", _ => "Change era" })],
    };
    public override string? Why(int title) => Finds[title].Atlas is { Awards: > 2 } t ? $"{t.Awards} awards" : null;
}
