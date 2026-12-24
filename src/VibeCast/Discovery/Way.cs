using System.Numerics;
using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// One way to find something in Discover. All of them share the same posters: a way says where each one belongs, what the arrows do, and what is said beside
/// it. The page calls <see cref="Show"/> while somebody only considers this way, and <see cref="Enter"/> once it is chosen.
/// </summary>
internal abstract class Way(DiscoverScreen page)
{
    protected const float Wide = 2f / 3, StepX = 0.75f, StepY = 1.12f;
    protected DiscoverScreen Page { get; } = page;
    protected Space Space => Page.Space;
    protected Finds Finds => Page.Finds;
    protected Atlas Atlas => Page.Finds.Atlas;

    public abstract string Id { get; }
    public abstract string Name { get; }
    /// <summary>What it is, in one sentence.</summary>
    public abstract string About { get; }
    /// <summary>A mark of 24 by 24.</summary>
    public abstract string Mark { get; }
    public abstract Mood Mood { get; }

    /// <summary>The posters take their places, seen from a little further away.</summary>
    public abstract void Show();
    /// <summary>Somebody goes in. The posters are in their places already.</summary>
    public abstract void Enter();
    public virtual void Leave() { }
    public abstract bool OnNav(Nav key);
    /// <summary>A poster was clicked that is not the one in focus.</summary>
    public virtual void Click(int title) { }
    /// <summary>The wheel, the triggers of a controller, or Page up and Page down. 1 is nearer.</summary>
    public virtual bool Zoom(int by) => false;
    /// <summary>Its own controls, over the posters.</summary>
    public virtual FrameworkElement? Controls => null;
    /// <summary>Where they go on the page.</summary>
    public virtual Thickness Room => new(52, 0, 0, 90);
    /// <summary>Text, buttons and spoken words, for a way with a box to type in. True when it had a use for it.</summary>
    public virtual bool OnText(string text) => false;
    public virtual bool OnPad(PadButton b) => false;
    public virtual void OnEscape() { }
    public virtual bool Writing => false;
    public virtual SpokenBox? Box => null;
    /// <summary>What the arrows and OK do now.</summary>
    public abstract IEnumerable<(string Keys, string Does)> Hints { get; }
    /// <summary>A line about why the title in focus is here.</summary>
    public virtual string? Why(int title) => null;
    /// <summary>A word in the space, such as the name of a part of the map.</summary>
    public virtual IEnumerable<SpaceWord> Words => [];

    protected static Vector3 Rgb(uint c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);
}

/// <summary>A word that belongs to a place in the space, or that stands under a poster wherever that goes.</summary>
internal readonly record struct SpaceWord(string Text, Vector3 At, double Size, double Shows = 1, int Under = -1);

/// <summary>A wall of posters that bends around whoever looks, with a focus that goes from one to the next.</summary>
internal abstract class WallWay(DiscoverScreen page) : Way(page)
{
    protected List<int> Titles { get; set; } = [];
    protected virtual int Rows => 3;
    protected virtual float Away => 6.4f;
    /// <summary>Where the middle of the wall is, so that there is room for controls beside it.</summary>
    protected virtual Vector3 Middle => new(0, 0.35f, 0);
    protected int Index { get; set; }
    protected bool Inside { get; private set; }
    protected int Columns => Math.Max(1, (Titles.Count + Rows - 1) / Rows);

    protected virtual Vector3 Place(int i) => Middle + new Vector3((i / Rows - (Columns - 1) / 2f) * StepX, ((Rows - 1) / 2f - i % Rows) * StepY, 0);

    protected void Build(float lasts = 1.0f)
    {
        var to = new Dictionary<int, Pose>();
        for (var i = 0; i < Titles.Count; i++) to[Titles[i]] = new(Place(i));
        var middle = Titles.Count > 0 ? Place(Math.Clamp(Index, 0, Titles.Count - 1)) : Middle;
        Page.Do(s =>
        {
            s.Arrange(to, lasts, i => to.TryGetValue(i, out var p) ? Math.Min(0.7f, (p.At - middle).Length() * 0.05f) : 0);
            s.Darken(_ => 0);
            s.Light(i => Page.Taste.Knows(i) ? 0.28f : 0);
        });
    }

    protected virtual Sight Sight(bool inside)
    {
        var x = Titles.Count > 0 ? Place(Math.Clamp(Index, 0, Titles.Count - 1)).X : 0;
        var half = Math.Max(0, (Columns - 1) / 2f * StepX - 2.2f);
        x = Math.Clamp(x, Middle.X - half, Middle.X + half) - Middle.X;
        var away = inside ? Away : Away * 1.35f;
        var y = inside ? 0f : -0.55f;
        return new(new(x, y + 0.1f, away), new(x, y, 0), 0.022f, Middle.Y - Rows / 2f * StepY - 0.02f, 40);
    }

    public override void Show() { Inside = false; Build(); Page.Do(s => { s.Select(-1); s.Look(Sight(false), 0.9f); }); }
    public override void Enter() { Inside = true; Focus(Math.Clamp(Index, 0, Math.Max(0, Titles.Count - 1)), 0.6f); }
    public override void Leave() => Inside = false;

    protected virtual void Focus(int index, float pace = 0.3f)
    {
        if (Titles.Count == 0) { Page.Tell(-1); return; }
        Index = Math.Clamp(index, 0, Titles.Count - 1);
        Page.Do(s => { s.Select(Titles[Index]); s.Look(Sight(true), pace); });
        Page.Tell(Titles[Index]);
    }

    public override bool OnNav(Nav key)
    {
        var (column, row) = (Index / Rows, Index % Rows);
        switch (key)
        {
            case Nav.Left when column > 0: Focus(Index - Rows); return true;
            case Nav.Right when column < Columns - 1: Focus(Math.Min(Index + Rows, Titles.Count - 1)); return true;
            case Nav.Up when row > 0: Focus(Index - 1); return true;
            case Nav.Down when row < Rows - 1 && Index < Titles.Count - 1: Focus(Index + 1); return true;
            case Nav.Left or Nav.Right or Nav.Up or Nav.Down: return Edge(key);
            case Nav.PageUp or Nav.PageDown: Focus(Index + (key == Nav.PageUp ? -1 : 1) * Rows * 6, 0.45f); return true;
            case Nav.Select when Titles.Count > 0: Page.Open(Titles[Index]); return true;
        }
        return false;
    }

    /// <summary>An arrow over the edge of the wall.</summary>
    protected virtual bool Edge(Nav key) => true;
    public override void Click(int title) { if (Titles.IndexOf(title) is var i and >= 0) Focus(i); }
    public override bool Zoom(int by) { Focus(Index + by * Rows * -1); return true; }
    public override IEnumerable<(string, string)> Hints => [("OK", "Details")];
}
