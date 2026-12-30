using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

public static class Details
{
    public static void Open(IShell shell, PlexItem item)
    {
        switch (item.Type)
        {
            case "movie": shell.Open(new MovieScreen(shell, item)); break;
            case "show": shell.Open(new ShowScreen(shell, item.RatingKey, item.Title, null, item)); break;
            case "season": shell.Open(new ShowScreen(shell, item.ParentRatingKey ?? item.RatingKey, item.ParentTitle ?? item.Title, item.Index)); break;
            case "episode" or "clip": shell.Play(item); break;
            case "person": shell.Open(new PersonScreen(shell, item)); break;
            case "playlist" or "collection": shell.Open(new PlexListScreen(shell, item)); break;
        }
    }
}

/// <summary>What the pages of films and series share: buttons over rows with the cast, trailers and similar titles.</summary>
public abstract class TitleScreen : BoardScreen
{
    protected const double RowsTop = 556, WordsTop = 48, ButtonsTop = 484;
    protected readonly ChipRow Buttons = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _buttonBox;
    protected List<PlexItem> Related = [];
    private bool _asked;

    protected TitleScreen(IShell shell, double top, double buttonsTop, bool words, double rowsTop = RowsTop) : base(shell, false, top, rowsTop, false, words, false)
    {
        Children.Add(_buttonBox = Line(Buttons, buttonsTop));
        Buttons.Clicked += () => FocusRow(Buttons);
        Board.Clicked += () => FocusRow(null);
    }

    private protected override void WheelOut() => OnNav(Nav.Up);

    /// <summary>A line of buttons that scrolls along when there are more than fit.</summary>
    protected static ScrollViewer Line(ChipRow row, double top) => new()
    {
        Content = row, Focusable = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(70, top, 70, 0),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    protected static void Glass(ChipRow row)
    {
        foreach (Chip c in row.Children) (c.Rest, c.CornerRadius) = (Showcase.Glassy, new CornerRadius(14));
    }

    protected override IEnumerable<UIElement> Moving => [_buttonBox, Board];

    /// <summary>Gives the focus to a line of buttons, or to the rows with null.</summary>
    protected virtual void FocusRow(ChipRow? row)
    {
        _at = row;
        Buttons.Active = row == Buttons;
        base.SetActive(row is null);
        Follow();
    }

    private ChipRow? _at;

    public override void SetActive(bool active)
    {
        if (active) FocusRow(_at);
        else Buttons.Active = Board.Active = false;
    }

    protected abstract PlexItem? Title { get; }
    internal PlexItem? Shown => Title;
    internal override PlexItem? Choice => Board.Active ? base.Choice : Title;

    /// <summary>The page of this film, or of the series this episode is from.</summary>
    internal abstract bool IsAbout(PlexItem item);

    /// <summary>Puts the focus on what was playing. Done when it can be seen.</summary>
    internal abstract Task Seek(PlexItem item);

    /// <summary>The people, the short films and the similar titles, as far as they are known.</summary>
    protected IEnumerable<BoardRow> Extras()
    {
        if (Title is not { } t) yield break;
        var people = (t.Director ?? []).Select(d => Person(d, "director", "Director")).Concat((t.Role ?? []).Take(24).Select(r => Person(r, "actor", r.Role ?? ""))).DistinctBy(p => p.RatingKey).ToList();
        if (people.Count > 0) yield return new("Cast and crew", TileShape.Person, people.Count, i => people[i]);
        if (Related.Count > 0) yield return new("More like this", TileShape.Poster, Related.Count, i => Related[i]);
        var clips = t.Clips;
        if (clips.Count > 0) yield return new("Trailers and extras", TileShape.Wide, clips.Count, i => clips[i]);

        static PlexItem Person(PlexTag p, string part, string what) => new() { RatingKey = $"{part}:{p.Id ?? p.Tag}", Type = "person", Title = p.Tag, Tagline = what, Thumb = p.Thumb };
    }

    protected void AddTrailer()
    {
        if (Title?.Clips.FirstOrDefault(c => c.Subtype == "trailer") is { } trailer) Buttons.Add("Trailer", () => Shell.Play(trailer), 22).Icon(MenuIcons.Film);
    }

    protected async void LoadRelated(bool again = false)
    {
        if (_asked && !again) return;
        _asked = true;
        if (Title is not { } t) { _asked = false; return; }
        try { Related = await Shell.Server.GetRelatedAsync(t.RatingKey); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; } // Only an extra.
        BuildRows();
    }

    protected abstract void BuildRows();
    protected abstract void BuildButtons();

    // ---- Better copies ----

    private FoundTitle? _better;

    /// <summary>The way to the page that says how good the copies are, and gets better ones. It says so itself when there is one in 4K to get.</summary>
    protected void AddQuality()
    {
        if (Shell.Plugins.Downloads is null || Title is not { TmdbId: not null } t) return;
        Buttons.Add(OwnCopies.Button(_better?.Options, _better?.Progress), () => Discover.OpenFor(Shell, t, (OwnCopies.Instead(_better?.Options) ?? OwnCopies.Upgrade(_better?.Options)) is not null), 22).Icon(MenuIcons.Update);
    }

    /// <summary>Asks the plugin that downloads what it can get for this title.</summary>
    protected async void LookForBetter()
    {
        if (Shell.Downloads is not { } d || Title is not { TmdbId: { } id } t) return;
        FoundTitle now;
        try { now = await d.TitleAsync(t.Type == "show" ? "tv" : "movie", id); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; } // The page behind the button says what is wrong.
        var before = OwnCopies.Button(_better?.Options, _better?.Progress);
        _better = now;
        if (before != OwnCopies.Button(now.Options, now.Progress)) BuildButtons(); // In the same place, so the focus stays where it is.
    }

    // From a button, a film comes out of the artwork behind the page. When it is closed it goes to where previews play, and the page comes down over it.
    public override (Rect Area, ImageSource? Image)? Picture => Board.Active ? base.Picture : Showcase.Art;
    internal override bool PictureBehind => !Board.Active;
    internal override FrameworkElement? Pressed => !Board.Active && _at is { } row && row.Index < row.Children.Count ? row.Children[row.Index] as FrameworkElement : null;
    internal override (Rect Area, Func<int, int, ImageSource?> Print)? Landing => !PictureBehind ? base.Landing : TitleMenus.InWindow(this, Corner) is { } r ? (r, PrintCorner) : null;
    protected Rect Corner => new(ActualWidth - 70 - 640, 84, 640, 360);

    private ImageSource? PrintCorner(int width, int height)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            var all = new Rect(0, 0, width, height);
            dc.DrawRectangle(Ui.Background, null, all);
            dc.DrawRectangle(new VisualBrush(this) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = Corner, Stretch = Stretch.Fill }, null, all);
        }
        var print = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        print.Render(v);
        print.Freeze();
        return print;
    }
}

public sealed class MovieScreen : TitleScreen
{
    private const double Words = 960;
    private readonly Lettering _head = new(Words, 130, 58);
    private readonly TextBlock _meta = Ui.Label("", 22, Showcase.Soft, maxWidth: Words).Margin(0, 14, 0, 0), _tagline = Ui.Label("", 24, Ui.Accent, maxWidth: Words).Margin(0, 10, 0, 0);
    private readonly TextBlock _summary = Ui.Label("", 23, maxWidth: Words).Margin(0, 14, 0, 0), _note = Ui.Label("", 20, Ui.Danger, maxWidth: Words).Margin(0, 10, 0, 0);
    private readonly TextBlock _when = Ui.Label("", 21, Showcase.Soft);
    private readonly WrapPanel _badges = new() { Margin = new Thickness(0, 14, 0, 0) };
    private readonly System.Windows.Shapes.Rectangle _done = new() { Fill = Ui.Accent, RadiusX = 3, RadiusY = 3, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _bar;
    private readonly Lines _words;
    private PlexItem _item;
    /// <summary>What is wrong. It takes no room while nothing is.</summary>
    private string Note { set => (_note.Text, _note.Visibility) = (value, value.Length > 0 ? Visibility.Visible : Visibility.Collapsed); }
    private bool _shown;

    public MovieScreen(IShell shell, PlexItem item) : base(shell, 0, ButtonsTop, false)
    {
        _item = item;
        _summary.MaxHeight = 126;
        _bar = new Grid { Width = 300, Height = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 18, 0), Children = { new System.Windows.Shapes.Rectangle { Fill = Showcase.Glassy, RadiusX = 3, RadiusY = 3 }, _done } };
        var time = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0), Children = { _bar, _when } };
        // The buttons have their place whatever is known about a film, so a long description gets shorter. All of it is under About.
        _words = new Lines(ButtonsTop - WordsTop - 20, _summary, _tagline) { Margin = new Thickness(70, WordsTop, 0, 0) };
        foreach (var e in new UIElement[] { _head, _tagline, _meta, _badges, _summary, time, _note }) _words.Children.Add(e);
        (_words.HorizontalAlignment, _words.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        Children.Add(_words);
        Status.Text = Note = "";
        FocusRow(Buttons);
        Board.Activated += i => Details.Open(shell, i);
        Paint(false);
    }

    protected override PlexItem Title => _item;
    internal override bool IsAbout(PlexItem item) => item.RatingKey == _item.RatingKey;

    internal override Task Seek(PlexItem item)
    {
        if (!_shown) OnShown();
        FocusRow(Buttons);
        return Task.CompletedTask;
    }
    protected override IEnumerable<UIElement> Moving => base.Moving.Prepend(_words);
    protected override Rect PreviewArea => Corner;

    internal override void Left(PlexItem film, long at)
    {
        if (film.RatingKey != _item.RatingKey) return;
        _item.ViewOffset = at;
        Paint(true);
    }

    protected override void Follow() => Showcase.Show(_item, Buttons.Active ? () => TitleMenus.InWindow(this, PreviewArea) : null);

    public override async void OnShown()
    {
        if (_shown) Shell.Titles.Forget(_item.RatingKey); // It may have been watched since.
        _shown = true;
        Follow();
        LoadRelated();
        try
        {
            if (await Shell.Titles.Get(_item.RatingKey) is not { } full) return;
            _item = full;
            Paint(true);
            BuildRows();
            LookForBetter();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { Note = "Can't reach the server."; }
    }

    private void Paint(bool full)
    {
        _head.Show(Shell, _item.Title, _item.Logo);
        Showcase.Say(_meta, _item, Shell);
        _tagline.Text = _item.Tagline ?? "";
        _tagline.Visibility = string.IsNullOrEmpty(_item.Tagline) ? Visibility.Collapsed : Visibility.Visible;
        _summary.Text = _item.Summary ?? _summary.Text;
        var left = _item.Remaining;
        _bar.Visibility = left > 0 ? Visibility.Visible : Visibility.Collapsed;
        _done.Width = Math.Max(7, 300 * _item.Progress);
        _when.Text = _item.Duration <= 0 ? "" : left > 0 ? $"{Ui.Duration(left)} left   ·   ends at {DateTime.Now.AddMilliseconds(left):t}" : $"Ends at {DateTime.Now.AddMilliseconds(_item.Duration):t} if you start now";
        if (full)
        {
            _badges.Children.Clear();
            var media = MediaChoice.Best(_item);
            foreach (var b in media?.Badges() ?? []) _badges.Children.Add(Ui.Badge(b));
            Note = media?.Hdr == HdrKind.DolbyVisionOnly
                ? "This file only has a Dolby Vision (profile 5) picture. VLC can't decode that, so colours will look wrong." : "";
        }
        BuildButtons();
    }

    protected override void BuildRows() => Board.SetRows(Extras().ToList(), Board.Row, Board.Column);

    /// <summary>A similar title was marked as watched, or the like.</summary>
    protected override void Changed() => LoadRelated(true);

    protected override void BuildButtons()
    {
        var index = Buttons.Index;
        Buttons.Clear();
        if (_item.ViewOffset > 0)
        {
            Buttons.Add($"Resume from {Ui.Time(_item.ViewOffset)}", () => Shell.Play(_item), 22).Icon(MenuIcons.Play);
            Buttons.Add("Start over", () => Shell.Play(_item, true), 22).Icon(MenuIcons.Restart);
        }
        else Buttons.Add("Play", () => Shell.Play(_item), 22).Icon(MenuIcons.Play);
        if (MediaChoice.Best(_item) is { } c)
        {
            if (c.Subtitles.Count > 0) Buttons.Add(TitleMenus.Short(c.CurrentSubtitle?.Label ?? "Subtitles off"), () => TitleMenus.Subtitles(Shell, _item, null, BuildButtons), 22).Icon(MenuIcons.Subtitles);
            if (c.Audio.Count > 1) Buttons.Add(TitleMenus.Short(c.CurrentAudio?.Label), () => TitleMenus.Audio(Shell, _item, null, BuildButtons), 22).Icon(MenuIcons.Sound);
        }
        AddQuality();
        AddTrailer();
        Buttons.Add(_item.ViewCount > 0 ? "Watched" : "Mark as watched", ToggleWatched, 22).Icon(_item.ViewCount > 0 ? MenuIcons.Check : MenuIcons.Plus);
        Buttons.Add("About", () => Shell.Open(new AboutScreen(Shell, _item)), 22).Icon(MenuIcons.About);
        Glass(Buttons);
        Buttons.Focus(index);
    }

    private async void ToggleWatched()
    {
        try
        {
            await Shell.Server.SetWatchedAsync(_item, _item.ViewCount == 0);
            OnShown();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { Note = "Can't reach the server."; }
    }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.PlayPause or Nav.Play && (Buttons.Active || Board.Selected is not { IsPlayable: true })) { Shell.Play(_item); return true; }
        if (!Buttons.Active)
        {
            if (key != Nav.Up || Board.Row > 0) return base.OnNav(key);
            FocusRow(Buttons);
            Sounds.Play(Cue.Move);
            return true;
        }
        if (key == Nav.Down && !Board.IsEmpty) { FocusRow(null); Sounds.Play(Cue.Move); return true; }
        return Buttons.OnNav(key);
    }

    internal override void ToEnd(bool last)
    {
        if (Buttons.Active) Buttons.Focus(last ? int.MaxValue : 0);
        else base.ToEnd(last);
    }
}

/// <summary>A series: all its episodes in one line, with the seasons over it to jump along. Those that are not out yet stand faintly in their places.</summary>
public sealed class ShowScreen : TitleScreen
{
    private sealed record Season(int Number, string Title, int First, int Count, SeasonProgress Progress);

    private readonly string _showKey, _name;
    private readonly int? _season;
    private readonly Lettering _head = new(1060, 104, 50);
    private readonly ChipRow _tabs = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _tabBox;
    private readonly SeasonStrip _strip = new() { Margin = new Thickness(70, 556, 70, 0) };
    private int _stripOf;
    private readonly Grid _ways = new();
    private readonly ListArrow _tabsBefore, _tabsAfter;
    private bool _lifted;
    private List<PlexItem> _own = [], _episodes = []; // Those of the library, and the same with those that are still to come.
    private (string? Key, int Column) _on; // The episode in focus, or the last one that was.
    private List<Season> _seasons = [];
    private PlexItem? _show, _next;
    private string? _played;
    private bool _built;

    public ShowScreen(IShell shell, string showKey, string title, int? season, PlexItem? known = null) : base(shell, 156, 414, true, EpisodesTop)
    {
        (_showKey, _name, _season, _show) = (showKey, title, season, known);
        _head.VerticalAlignment = VerticalAlignment.Top;
        _head.Margin(70, 40, 0, 0);
        Children.Add(_head);
        _head.Show(shell, title, known?.Logo);
        if (known is not null) Showcase.Show(known, null); // Its artwork is there at once, and the episodes follow.
        Children.Add(_tabBox = Line(_tabs, 484));
        Children.Add(_strip);
        _ways.Children.Add(_tabsBefore = new ListArrow(-1, 50, () => { if (_stripOf > 0) { ToSeason(_seasons[_stripOf - 1]); FocusRow(null); } }).Margin(14, 485, 0, 0));
        _ways.Children.Add(_tabsAfter = new ListArrow(1, 50, () => { if (_stripOf < _seasons.Count - 1) { ToSeason(_seasons[_stripOf + 1]); FocusRow(null); } }).Margin(0, 485, 14, 0));
        Children.Add(_ways);
        _tabBox.ScrollChanged += (_, _) => ShowWays();
        Status.Margin = new Thickness(70, 580, 0, 0);
        Board.Margin = new Thickness(0, EpisodesTop, 0, -Lift);
        Board.Active = true;
        Board.Activated += Play;
        _tabs.Clicked += () => FocusRow(_tabs);
    }

    protected override PlexItem? Title => _show;
    internal override PlexItem? Choice => base.Choice is { Comes: null } c ? c : _show;
    internal override bool IsAbout(PlexItem item) => item.GrandparentRatingKey == _showKey;

    private string? _wanted; // The episode to open on.
    private readonly TaskCompletionSource _ready = new();

    internal override Task Seek(PlexItem item)
    {
        (_wanted, _played) = (item.RatingKey, null);
        if (!_built) OnShown();
        else if (_episodes.FindIndex(e => e.RatingKey == _wanted) is >= 0 and var i) { Board.Select(0, i); FocusRow(null); }
        return _ready.Task;
    }
    protected override IEnumerable<UIElement> Moving => base.Moving.Append(_tabBox).Append(_strip).Append(_head).Append(_ways);
    private const double EpisodesTop = 604, Lift = 104; // The rows below the episodes take the place of the seasons and the words under them.
    protected override double Rest(UIElement part) => part == Board && _built && !OnEpisodes ? -Lift : 0;
    private bool OnEpisodes => Board.Row == 0 && _episodes.Count > 0;
    protected override Rect PreviewArea => OnEpisodes ? base.PreviewArea : Rect.Empty;

    internal override void Left(PlexItem film, long at)
    {
        var i = _episodes.FindIndex(e => e.RatingKey == film.RatingKey);
        if (i < 0) return;
        (_episodes[i].ViewOffset, _episodes[i].LastViewedAt, _played) = (at, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), film.RatingKey);
        FindSeasons();
        ShowStrip();
        if (Board.Active && OnEpisodes) Board.SetRows(Rows(), 0, i); // Perhaps a later one than was started.
    }

    private void Play(PlexItem item)
    {
        if (item.Comes is { } day) { Shell.Together.Note.Show(null, "Not out yet", Upcoming.Words(day, Shell.Upcoming.Today), MenuIcons.Clock); return; }
        if (item.Type != "episode") { Details.Open(Shell, item); return; }
        _played = item.RatingKey;
        Shell.Play(item);
    }

    protected override void FocusRow(ChipRow? row)
    {
        _tabs.Active = row == _tabs;
        base.FocusRow(row);
    }

    /// <summary>The words are about the episode in focus, and about the series while the buttons or the rows below have it.</summary>
    protected override void Follow()
    {
        if (_seasons.Count == 0) return;
        var about = OnEpisodes && !Buttons.Active;
        Showcase.Show(about ? Board.Selected : _show, about && Board.Active ? () => TitleMenus.InWindow(Board, PreviewArea) : null, PreviewBar);
        Ui.Animate(_tabBox, OpacityProperty, OnEpisodes ? 1 : 0, 180);
        Ui.Animate(_strip, OpacityProperty, OnEpisodes ? 1 : 0, 180);
        if (_lifted != !OnEpisodes)
        {
            _lifted = !OnEpisodes;
            if (Board.RenderTransform is not TranslateTransform { IsFrozen: false } move) Board.RenderTransform = move = new TranslateTransform();
            Ui.Animate(move, TranslateTransform.YProperty, Rest(Board), 260);
        }
        _tabBox.IsHitTestVisible = _strip.IsHitTestVisible = OnEpisodes;
        ShowWays();
        if (!OnEpisodes) return;
        _on = (Board.Selected?.RatingKey, Board.Column);
        ShowStrip();
        var at = Math.Max(0, _seasons.FindLastIndex(s => Board.Column >= s.First));
        for (var i = 0; i < _tabs.Children.Count; i++) ((Chip)_tabs.Children[i]).Current = i == at;
        if (_tabs.Index != at) _tabs.Focus(at);
        ((Chip)_tabs.Children[at]).BringIntoView();
    }

    public override async void OnShown()
    {
        if (_built) Follow();
        try
        {
            var episodes = Shell.Server.GetEpisodesAsync(_showKey);
            var show = Shell.Server.GetItemAsync(_showKey);
            await Task.WhenAll(episodes, show);
            _show = await show ?? _show;
            _head.Show(Shell, _show?.Title ?? _name, _show?.Logo);
            _own = await episodes;
            _episodes = Woven();
            FindSeasons();
            var was = Board.Row == 0 && _built ? At(_on) : Board.Column; // Something may have come in before it.
            var (row, column) = _built ? AfterPlaying(was) : (0, Start());
            _next = _seasons.FirstOrDefault(s => s.Number != 0 && s.Progress.Watched < s.Progress.Count) is { } on ? _episodes[on.First + on.Progress.Current] : null;
            var rise = !_built;
            _built = true;
            BuildTabs();
            BuildButtons();
            Board.SetRows(Rows(), row, column);
            if (rise && _wanted is null) Board.Rise(); // A film that comes back into its place needs it to be there.
            _ready.TrySetResult();
            Status.Text = _episodes.Count == 0 ? "No episodes." : "";
            LoadRelated();
            LookForBetter();
            LookCloser();
            LookAhead();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _ready.TrySetResult();
            if (!_built) Status.Text = InHand.Say("Can't reach the server. Press Back and try again.");
        }
    }

    private List<PlexItem> Woven() => Upcoming.Weave(_own, _show, Shell.Upcoming.AtHand(_show?.GuidUri), Shell.Upcoming.Today);

    /// <summary>What is still to come is asked for once the page is there, and then appears in its place. The focus stays on its episode.</summary>
    private async void LookAhead()
    {
        var of = _own;
        await Shell.Upcoming.OfAsync(_show?.GuidUri);
        if (Shell.Upcoming.Problem is { } problem) InputLog.Note($"Plex's catalog didn't say which episodes are coming: {problem}");
        if (of != _own) return; // Read again meanwhile.
        var now = Woven();
        if (now.Select(e => (e.RatingKey, e.Title, e.Comes)).SequenceEqual(_episodes.Select(e => (e.RatingKey, e.Title, e.Comes)))) return;
        var (row, column, seasons) = (Board.Row, Board.Column, _seasons.Select(s => s.Number).ToHashSet());
        _episodes = now;
        FindSeasons();
        BuildTabs();
        foreach (var (s, tab) in _seasons.Zip(_tabs.Children.OfType<Chip>())) if (!seasons.Contains(s.Number)) Ui.Animate(tab, OpacityProperty, 1, TileBoard.AppearMs, 0);
        Board.Appears();
        Board.SetRows(Rows(), row, row == 0 ? At(_on) : column);
    }

    /// <summary>Where that episode is now. One that has come out since has another name, and is in the same place.</summary>
    private int At((string? Key, int Column) on) => _episodes.FindIndex(e => e.RatingKey == on.Key) is >= 0 and var i ? i : Math.Clamp(on.Column, 0, Math.Max(0, _episodes.Count - 1));

    private List<PlexItem> _asked = [];

    /// <summary>The list of episodes tells how many lines they have. HDR and the sound are only known of an episode that is asked for by itself.</summary>
    private async void LookCloser()
    {
        var of = _own;
        var asked = await Task.WhenAll(OwnCopies.ToAsk(_own).Select(async e =>
        {
            try { return await Shell.Server.GetItemAsync(e.RatingKey); }
            catch (Exception x) when (Errors.IsNetwork(x)) { return null; }
        }));
        if (of != _own) return; // Read again meanwhile.
        _asked = [.. asked.OfType<PlexItem>()];
        ShowStrip();
    }

    private List<BoardRow> Rows() => [new(null, TileShape.Landscape, _episodes.Count, i => _episodes[i]) { Peek = 96, Column = At(_on) }, .. Extras()];
    protected override void BuildRows() { if (_built) Board.SetRows(Rows(), Board.Row, Board.Column); }

    private void FindSeasons()
    {
        var first = 0;
        _seasons = _episodes.GroupBy(e => e.ParentIndex ?? 0).Select(g =>
        {
            var s = new Season(g.Key, (g.First().ParentTitle ?? $"Season {g.Key}") + (g.All(e => e.IsWatched || e.Comes is not null) && g.Any(e => e.Comes is null) ? "  ✓" : ""), first, g.Count(), SeasonProgress.Of(g.ToList()));
            first += s.Count;
            return s;
        }).ToList();
    }

    /// <summary>The words are about the season in focus.</summary>
    private void ShowStrip()
    {
        if (!OnEpisodes) return;
        _stripOf = Math.Max(0, _seasons.FindLastIndex(s => Board.Column >= s.First));
        var season = _seasons[_stripOf];
        _strip.Show(season.Progress, _own.Count(e => e.IsWatched), _own.Count);
        _strip.Quality(OwnCopies.OfSeason(_episodes.GetRange(season.First, season.Count), _asked));
    }

    /// <summary>Where the line of seasons goes on out of sight. With the episodes, their own pictures at the edges show it.</summary>
    private void ShowWays()
    {
        var on = OnEpisodes && _seasons.Count > 0;
        _tabsBefore.Show(on && _tabBox.HorizontalOffset > 1);
        _tabsAfter.Show(on && _tabBox.HorizontalOffset < _tabBox.ScrollableWidth - 20);
    }

#if DEBUG
    internal string Ways => $"{_strip.Describe()}; buttons {string.Join(", ", Buttons.Children.OfType<Chip>().Select(c => c.Label))}; seasons: more before {_tabsBefore.Shows}, more after {_tabsAfter.Shows}; on {Board.Selected?.DisplaySubtitle}; coming {string.Join(", ", _episodes.Where(e => e.Comes is not null).Select(e => $"S{e.ParentIndex} E{e.Index} {e.Comes:yyyy-MM-dd}"))}";
#endif

    private void BuildTabs()
    {
        var index = _tabs.Index;
        _tabs.Clear();
        foreach (var s in _seasons) _tabs.Add(s.Title, () => { ToSeason(s); FocusRow(null); }, 22);
        Glass(_tabs);
        _tabs.Focus(index);
    }

    /// <summary>To the episode one is on, or else to its first.</summary>
    private void ToSeason(Season s) => Board.Select(0, Place(s));
    private static int Place(Season s) => s.First + Math.Max(0, s.Progress.Current);

    protected override void BuildButtons()
    {
        var index = Buttons.Index;
        Buttons.Clear();
        if (_next is { } n) Buttons.Add($"{(n.ViewOffset > 0 ? "Resume" : "Play")} S{n.ParentIndex} · E{n.Index}", () => Play(n), 22).Icon(MenuIcons.Play);
        if (_show is { } show)
        {
            AddQuality();
            AddTrailer();
            Buttons.Add("About the series", () => Shell.Open(new AboutScreen(Shell, show, OwnCopies.OfSeries(_own, _asked)?.Words ?? "")), 22).Icon(MenuIcons.About);
            Buttons.Add(show.IsWatched ? "Mark all as unwatched" : "Mark all as watched", async () =>
            {
                try { await Shell.Server.SetWatchedAsync(show, !show.IsWatched); }
                catch (Exception e) when (Errors.IsNetwork(e)) { return; }
                OnShown();
            }, 22).Icon(MenuIcons.Check);
        }
        Glass(Buttons);
        Buttons.Focus(index);
    }

    /// <summary>The focus moves on once the episode that was started has been watched, also when several played in a row.</summary>
    private (int, int) AfterPlaying(int was)
    {
        var i = _episodes.FindIndex(e => e.RatingKey == _played);
        _played = null;
        if (i < 0 || !_episodes[i].IsWatched || _episodes[i].ViewOffset > 0) return (Board.Row, was);
        var next = _episodes.FindIndex(i, e => e.Comes is null && !e.IsWatched);
        return (0, next < 0 ? i : next);
    }

    /// <summary>Opens on the chosen episode or season, or on the first episode not yet watched.</summary>
    private int Start()
    {
        if (_wanted is not null && _episodes.FindIndex(e => e.RatingKey == _wanted) is >= 0 and var at) return at;
        if (_seasons.FirstOrDefault(s => s.Number == _season) is not { } wanted) return _seasons.FirstOrDefault(s => s.Progress.Watched < s.Progress.Count) is { } on ? Place(on) : 0;
        return Place(wanted);
    }

    public override bool OnNav(Nav key)
    {
        var line = Buttons.Active ? Buttons : _tabs.Active ? _tabs : null;
        // From the top: the buttons, the seasons, the episodes and the other rows.
        ChipRow? to = null;
        if (line is null)
        {
            if (key != Nav.Up || Board.Row > 0) return base.OnNav(key);
            if (_seasons.Count == 0) return false;
            to = _tabs;
        }
        else if (key == Nav.Up)
        {
            if (line == Buttons) return false;
            to = Buttons;
        }
        else if (key == Nav.Down) to = line == Buttons && OnEpisodes ? _tabs : null;
        else
        {
            if (key is Nav.PlayPause or Nav.Play && line == _tabs && Board.Selected is { } episode) { Play(episode); return true; }
            var was = _tabs.Index;
            var used = line.OnNav(key);
            if (line == _tabs && _tabs.Active && _tabs.Index != was) ToSeason(_seasons[_tabs.Index]);
            return used;
        }
        FocusRow(to);
        Sounds.Play(Cue.Move);
        return true;
    }
}

/// <summary>Everything in the libraries with somebody in it, or by them.</summary>
public sealed class PersonScreen(IShell shell, PlexItem person) : TitlesScreen(shell, person, " in your libraries")
{
    protected override async Task<List<PlexItem>> Ask() => Of.RatingKey.Split(':', 2) is [var part, { Length: > 0 } id] ? await Shell.Server.GetByPersonAsync(id, part) : [];
    protected override string Empty => "Nothing else in your libraries.";
}

/// <summary>A grid of titles that have something in common, with its name and picture above them.</summary>
public abstract class TitlesScreen : BoardScreen
{
    protected readonly PlexItem Of;
    private readonly string _where;
    private readonly TextBlock _count = Ui.Label("", 22, Showcase.Soft).Margin(0, 2, 0, 0);
    private List<PlexItem>? _items;
    private int _columns;

    protected abstract Task<List<PlexItem>> Ask();
    protected abstract string Empty { get; }

    /// <param name="where">Follows the number of titles.</param>
    protected TitlesScreen(IShell shell, PlexItem person, string where) : base(shell, true, 126, 426, false)
    {
        (Of, _where) = (person, where);
        var face = new System.Windows.Shapes.Ellipse { Fill = Ui.PanelHigh };
        var letters = Ui.Label(TileBoard.Initials(person.Title), 28, Ui.Dim, true);
        (letters.HorizontalAlignment, letters.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var round = new Grid { Width = 76, Height = 76, Margin = new Thickness(0, 0, 20, 0), Children = { face, letters } };
        var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(70, 40, 0, 0), Children = { round, Ui.Stack(Ui.Label(person.Title, 32, Ui.Accent, true), _count) } };
        Children.Add(head);
        Status.Margin = new Thickness(70, 440, 0, 0);
        Board.Active = true;
        Board.Activated += i => Details.Open(shell, i);
        Board.SizeChanged += (_, _) => Build();
        if (person.Thumb is not null) Face(face, letters, person.Thumb);
    }

    private async void Face(System.Windows.Shapes.Ellipse face, TextBlock letters, string thumb)
    {
        if (await Shell.Images.LoadAsync(PlexServer.ImagePath(thumb, 200, 200), 200, CancellationToken.None) is not { } picture) return;
        letters.Visibility = Visibility.Collapsed;
        face.Fill = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
    }

    public override void OnShown()
    {
        if (_items is null) Load();
        else Follow();
    }

    protected override void Changed() => Load();

    private async void Load()
    {
        try
        {
            _items = await Ask();
            _count.Text = _items.Count switch { 0 => "", 1 => $"1 title{_where}", var n => $"{n} titles{_where}" };
            Status.Text = _items.Count == 0 ? Empty : "";
            Build(true);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { if (_items is null) Status.Text = InHand.Say("Can't reach the server. Press Back and try again."); }
    }

    private void Build(bool force = false)
    {
        var columns = Board.ColumnsFor(Board.ActualWidth);
        if (_items is not { } items || Board.ActualWidth < 1 || (columns == _columns && !force)) return;
        var (index, first) = (Board.Row * Math.Max(1, _columns) + Board.Column, _columns == 0);
        _columns = columns;
        Board.SetRows(Enumerable.Range(0, (items.Count + columns - 1) / columns).Select(r => new BoardRow(null, TileShape.Poster, Math.Min(columns, items.Count - r * columns), i => items[r * columns + i])).ToList(), index / columns, index % columns);
        if (first) Board.Rise();
    }
}
