using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Anime in Discover: what is new, what suits whoever watches because of what they watched anywhere, and what fans say and recommend. The title in focus fills
/// the upper half, see <see cref="AnimeStage"/>, and rows of slanted covers go by below it.
/// </summary>
internal sealed class AnimeScreen : Screen
{
    private readonly MainWindow _window;
    private readonly Task<List<SeenTitle>> _seen;
    private readonly AnimeStage _stage = new();
    private readonly AnimeRows _rows;
    private readonly TextBlock _loading = Ui.Label("Loading…", 26, Ui.Dim), _credit = Ui.Label("Ratings, reviews and recommendations from AniList", 15, Ui.Dim);
    private readonly CancellationTokenSource _gone = new();
    private AnimeLists? _lists;
    private AnimeTaste? _taste;
    private int _turn, _wheel;

    /// <param name="seen">What was watched in Plex and the streaming apps.</param>
    public AnimeScreen(MainWindow window, Task<List<SeenTitle>> seen)
    {
        (_window, _seen) = (window, seen);
        Background = _stage.Colours.Deep;
        _rows = new(_stage.Colours) { Margin = new Thickness(0, 642, 0, 0) };
        (_loading.HorizontalAlignment, _loading.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        (_credit.HorizontalAlignment, _credit.VerticalAlignment, _credit.Margin, _credit.IsHitTestVisible) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 654, 76, 0), false);
        _stage.Opacity = 0;
        foreach (var e in new UIElement[] { _stage, _rows, _credit, _loading }) Children.Add(e);
        Load();
    }

    private async void Load()
    {
        try
        {
            var source = _window.Anime;
            if (await Task.Run(source.AtHand) is { } known) await Fill(known);
            var lists = await Task.Run(() => source.GetAsync(some => Dispatcher.BeginInvoke(() => _ = Fill(some)), _gone.Token));
            if (_gone.IsCancellationRequested) return;
            if (lists is null) { if (_lists is null) (_credit.Visibility, _loading.Text) = (Visibility.Collapsed, "AniList can't be reached right now. Try again in a few minutes."); return; }
            if (lists != _lists) await Fill(lists);
            // The history of a Plex server can take longer than the lists.
            var had = _taste;
            await _seen;
            if (!_gone.IsCancellationRequested && had == _taste && !_withSeen) await Fill(lists);
        }
        catch (OperationCanceledException) { }
    }
    private bool _withSeen;

    private async Task Fill(AnimeLists lists)
    {
        var turn = ++_turn;
        var seen = _seen.IsCompletedSuccessfully ? _seen.Result : [];
        var with = _seen.IsCompleted;
        var (taste, rows) = await Task.Run(() => { var t = new AnimeTaste(lists, seen); return (t, t.Rows(DateTimeOffset.Now)); });
        if (turn != _turn || _gone.IsCancellationRequested || rows.Count == 0) return;
        (_lists, _taste, _withSeen) = (lists, taste, with);
        var now = DateTimeOffset.Now;
        _rows.Set(rows.Select(r => (r.Id, (string?)r.Title, AnimeCard.High, -14.0, (IReadOnlyList<GlideItem>)[.. r.Titles.Select(t =>
        {
            var card = new AnimeCard(t, r.Id == "seasons" ? "New season" : t.NextShort(now) ?? (t.Status == "NOT_YET_RELEASED" ? t.Starts is { } d ? d.ToString("MMM d") : "Soon" : null), r.Id == "seasons", taste.SeenOf(t) is not null && r.Id != "seasons", Open);
            card.Chosen += _ => _stage.Show(t, r.Why?.GetValueOrDefault(t.Id));
            return (GlideItem)card;
        })])));
        Ui.Animate(_loading, OpacityProperty, 0, 200);
        if (_stage.Opacity == 0) Ui.Animate(_stage, OpacityProperty, 1, 500);
    }

    private AnimeTitle? Now => (_rows.Current as AnimeCard)?.Title;
    private void Open(AnimeTitle t) { if (_lists is { } l && _taste is { } taste) _window.Open(new AnimeTitleScreen(_window, l, taste, t)); }

    public override bool OnNav(Nav key)
    {
        _stage.Awake();
        if (key == Nav.PlayPause && Now is { } t) { Open(t); return true; }
        return _rows.OnNav(key);
    }

    public override void SetActive(bool active) => _rows.Active = active;
    public override void Close() { _gone.Cancel(); _rows.Close(); _stage.Close(); }
    internal override FrameworkElement? Pressed => _rows.Current;

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (!Pointer.Hidden) _stage.Awake(); }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled = true;
        _stage.Awake();
        if (Math.Abs(_wheel += e.Delta) < 120) return;
        _rows.Wheel(_wheel);
        _wheel = 0;
    }

    /// <summary>The lines about the title in focus, and about all of the page.</summary>
    public IEnumerable<MenuItem> Items()
    {
        if (Now is { } t) yield return new("Details", () => Open(t)) { Icon = MenuIcons.About, Value = () => TitleMenus.Short(t.Name), Help = "Where to watch it, its trailer and what fans of it also like." };
        if (!_window.Together.MayPoll || _rows.Row is not { } row) yield break;
        // The one in focus and those after it, which are the ones to be seen.
        var few = row.Items.OfType<AnimeCard>().Skip(row.Index).Take(4).Select(c => c.Title).ToList();
        if (few.Count > 1) yield return new("Let the party vote", () => _window.Together.PollOn("What should we watch?", few.Select(f => f.Series))) { Icon = PartyLook.Poll, Help = $"Asks everyone to choose between {string.Join(", ", few.Select(f => f.Series))}." };
    }

    internal Browsing Looks() => new(DiscoverScreen.AppId) { Name = "Discover", Title = Now?.Name ?? "Anime", Detail = "Anime", Picture = Now?.Cover };
    internal string Describe() => $"anime: {_rows.Count} rows, at {_rows.Id} {_rows.Row?.Index}/{_rows.Row?.Items.Count}, watched {_taste?.Watched.Count}, titles {_lists?.Titles.Count}, stage {_stage.Describe()}";
}
