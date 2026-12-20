using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A page of rows or a grid, with the title in focus shown large above them.</summary>
public abstract class BoardScreen : Screen
{
    protected readonly IShell Shell;
    protected readonly TileBoard Board;
    protected readonly Showcase Showcase;
    protected readonly TextBlock Status = Ui.Label("Loading…", 26, Ui.Dim).Margin(70, 40, 0, 0);

    protected BoardScreen(IShell shell, bool grid, double top, double boardTop, bool underBar)
    {
        Shell = shell;
        Children.Add(Showcase = new Showcase(shell, top, underBar: underBar));
        Board = new TileBoard(shell.Images, grid, !grid) { Margin = new Thickness(0, boardTop, 0, 0) };
        Children.Add(Board);
        Children.Add(Status);
        Board.Clicked += shell.FocusContent;
        Board.Moved += Follow;
        Board.MenuWanted += (item, at) => TitleMenus.Open(shell, item, Board.TranslatePoint(at, ((MainWindow)Window.GetWindow(this)).Root), Changed);
    }

    /// <summary>Where a silent preview may play, in units of the board.</summary>
    protected virtual Rect PreviewArea => Board.FocusArea;
    /// <summary>Something about a title on this page was changed.</summary>
    protected virtual void Changed() => OnShown();

    /// <summary>Shows the title in focus. Previews only while the rows have the focus.</summary>
    protected void Follow() => Showcase.Show(Board.Selected, Board.Active ? () => TitleMenus.InWindow(Board, PreviewArea) : null);

    public override (Rect Area, ImageSource? Image)? Picture => TitleMenus.InWindow(Board, Board.FocusArea) is { } r ? (r, Board.FocusImage) : null;

    public override void SetActive(bool active)
    {
        if (Board.Active == active) return;
        Board.Active = active;
        Follow();
    }

    public override bool OnNav(Nav key)
    {
        if (key != Nav.Menu || Board.Selected is not { } item) return Board.OnNav(key);
        TitleMenus.Open(Shell, item, null, Changed);
        return true;
    }
}

public sealed class HomeScreen : BoardScreen
{
    private HashSet<PlexItem> _resume = [];
    private bool _failed;

    public HomeScreen(IShell shell) : base(shell, false, 6, Showcase.WordsHeight + 10, true)
    {
        Board.Activated += item =>
        {
            if (_resume.Contains(item) && item.IsPlayable) shell.Play(item);
            else Details.Open(shell, item);
        };
    }

    public override async void OnShown()
    {
        try
        {
            var hubs = await Shell.Server.GetHomeAsync();
            _resume = hubs.Where(h => h.IsResume).SelectMany(h => h.Metadata!).ToHashSet();
            Board.SetRows(hubs.Select(h => new BoardRow(h.Title, TileShape.Poster, h.Metadata!.Count, i => h.Metadata[i])).ToList(),
                Board.Row, Board.Column);
            _failed = false;
            Status.Text = hubs.Count == 0 ? "Nothing here yet. Choose a library above." : "";
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _failed = true;
            Status.Text = Board.IsEmpty ? "Can't reach the server. Press OK to try again." : "";
        }
    }

    public override bool OnNav(Nav key)
    {
        if (key == Nav.Select && _failed && Board.IsEmpty)
        {
            Status.Text = "Loading…";
            OnShown();
            return true;
        }
        return base.OnNav(key);
    }
}

/// <summary>What the libraries have for the words somebody spoke.</summary>
public sealed class SearchScreen : BoardScreen
{
    private readonly TextBlock _head = Ui.Label("", 32, Ui.Accent, true, 1400).Margin(70, 54, 0, 0);
    private string _words = "";

    public SearchScreen(IShell shell) : base(shell, false, 108, 436, false)
    {
        _head.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_head);
        Status.Margin = new Thickness(70, 130, 0, 0);
        Board.Active = true;
        Board.Activated += item => { if (item.Type == "episode") shell.Play(item); else Details.Open(shell, item); };
    }

    public async void Search(string words)
    {
        _words = words;
        _head.Text = $"Plex: “{words}”";
        Status.Text = "Searching…";
        Board.SetRows([], 0, 0);
        try
        {
            var found = await Shell.Server.SearchAsync(words);
            if (words != _words) return; // Something else was asked for since.
            Board.SetRows([.. found.Select(h => new BoardRow(h.Title, TileShape.Poster, h.Metadata!.Count, i => h.Metadata[i]))], 0, 0);
            Status.Text = found.Count == 0 ? "Nothing found in your Plex libraries. Say “… on YouTube” to look there." : "";
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { if (words == _words) Status.Text = "Can't reach the server."; }
    }

    public override void OnShown() => Follow();
}

public sealed class LibraryScreen : BoardScreen
{
    private const int PageSize = 120;
    private readonly PlexDirectory _library;
    private readonly Dictionary<int, PlexItem> _items = [];
    private readonly HashSet<int> _asked = [];
    private readonly CancellationTokenSource _cts = new();
    private List<PlexDirectory>? _letters;
    private int _total = -1, _columns, _version;

    public LibraryScreen(IShell shell, PlexDirectory library) : base(shell, true, 6, Showcase.WordsHeight + 20, true)
    {
        _library = library;
        Board.Activated += item => Details.Open(shell, item);
        Board.SizeChanged += (_, _) => Build();
        LoadPage(0);
        LoadLetters();
    }

    /// <summary>At the top right, beside the description.</summary>
    protected override Rect PreviewArea => new(Board.ActualWidth - 70 - 432, 8 - Board.Margin.Top, 432, 243);

    public override void OnShown() => Follow();

    /// <summary>Asks again for the part of the library that is on the screen.</summary>
    protected override void Changed()
    {
        _version++;
        _items.Clear();
        _asked.Clear();
        Build(true);
    }

    private async void LoadLetters()
    {
        try { _letters = await Shell.Server.GetFirstCharactersAsync(_library, _cts.Token); }
        catch (Exception e) when (Errors.IsNetwork(e)) { /* letter jump is a convenience */ }
    }

    private async void LoadPage(int page)
    {
        if (!_asked.Add(page)) return;
        var version = _version;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var (items, total) = await Shell.Server.GetLibraryPageAsync(_library, page * PageSize, PageSize, _cts.Token);
                if (version != _version) return;
                for (var i = 0; i < items.Count; i++) _items[page * PageSize + i] = items[i];
                if (total != _total) { _total = total; Build(true); }
                else Board.FillMissing();
                Status.Text = total == 0 ? "This library is empty." : "";
                return;
            }
            catch (Exception e) when (Errors.IsNetwork(e))
            {
                if (_total < 0) Status.Text = "Can't reach the server. Trying again…";
                await Task.Delay(3000);
            }
        }
    }

    private void Build(bool force = false)
    {
        var columns = TileBoard.ColumnsFor(Board.ActualWidth);
        if (_total < 0 || Board.ActualWidth < 1 || (columns == _columns && !force)) return;
        var index = Board.Row * _columns + Board.Column;
        _columns = columns;
        var rows = new List<BoardRow>((_total + columns - 1) / columns);
        for (var start = 0; start < _total; start += columns)
        {
            var s = start;
            rows.Add(new BoardRow(null, TileShape.Poster, Math.Min(columns, _total - s), i => Item(s + i)));
        }
        Board.SetRows(rows, index / columns, index % columns);
    }

    private PlexItem? Item(int i)
    {
        if (_items.TryGetValue(i, out var item)) return item;
        LoadPage(i / PageSize);
        return null;
    }

    public override void OnLetter(char c)
    {
        if (_letters is null || _columns == 0) return;
        var index = 0;
        foreach (var l in _letters)
        {
            if (l.Title.Length > 0 && char.ToUpperInvariant(l.Title[0]) == char.ToUpperInvariant(c))
            {
                Board.Select(index / _columns, index % _columns);
                return;
            }
            index += l.Size;
        }
    }

    public override void Close() => _cts.Cancel();
}

public static class Details
{
    public static void Open(IShell shell, PlexItem item)
    {
        switch (item.Type)
        {
            case "movie": shell.Open(new MovieScreen(shell, item)); break;
            case "show": shell.Open(new ShowScreen(shell, item.RatingKey, item.Title, null)); break;
            case "season": shell.Open(new ShowScreen(shell, item.ParentRatingKey ?? item.RatingKey, item.ParentTitle ?? item.Title, item.Index)); break;
            case "episode": shell.Play(item); break;
        }
    }
}

public sealed class MovieScreen : Screen
{
    private const double Words = 880;
    private readonly IShell _shell;
    private readonly TextBlock _meta, _tagline = Ui.Label("", 24, Ui.Accent, maxWidth: Words).Margin(0, 8, 0, 0), _summary = Ui.Label("", 23, maxWidth: Words).Margin(0, 18, 0, 0);
    private readonly TextBlock _people = Ui.Label("", 20, Ui.Dim, maxWidth: Words).Margin(0, 14, 0, 0), _note = Ui.Label("", 20, Ui.Danger, maxWidth: Words).Margin(0, 10, 0, 0);
    private readonly WrapPanel _badges = new() { Margin = new Thickness(0, 16, 0, 0) };
    private readonly ChipRow _chips = new()
    {
        Margin = new Thickness(70, 550, 0, 0), Active = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly Showcase _back;
    private readonly Border _card;
    private readonly ImageBrush _art = new() { Stretch = Stretch.UniformToFill };
    private readonly TileBoard _related;
    private PlexItem _item;
    private bool _asked;

    public MovieScreen(IShell shell, PlexItem item)
    {
        (_shell, _item) = (shell, item);
        Children.Add(_back = new Showcase(shell, 0, false));
        _card = new Border
        {
            CornerRadius = new CornerRadius(10), Background = Ui.Panel, Cursor = System.Windows.Input.Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 76, 70, 0),
        };
        _card.MouseLeftButtonUp += (_, _) => shell.Play(_item);
        Children.Add(_card);

        _meta = Ui.Label(Showcase.Meta(item), 22, Ui.Dim, maxWidth: Words).Margin(0, 8, 0, 0);
        _summary.MaxHeight = 190;
        _people.MaxHeight = 58;
        var title = Ui.Label(item.Title, item.Title.Length > 28 ? 40 : 54, bold: true, maxWidth: Words);
        title.MaxHeight = 110;
        var words = Ui.Stack(title, _tagline, _meta, _badges, _summary, _people, _note).Margin(70, 62, 0, 0);
        words.HorizontalAlignment = HorizontalAlignment.Left;
        words.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(words);
        SizeChanged += (_, e) =>
        {
            // On a narrow window the picture gives way to the words.
            _card.Width = Math.Clamp(e.NewSize.Width * 0.45 - 60, 300, 800);
            _card.Height = _card.Width * 9 / 16;
            words.MaxWidth = Math.Max(300, e.NewSize.Width - _card.Width - 190);
        };
        _chips.Clicked += () => FocusRelated(false);
        Children.Add(_chips);

        _related = new TileBoard(shell.Images, false) { Margin = new Thickness(0, 640, 0, 0) };
        _related.Clicked += () => FocusRelated(true);
        _related.Activated += i => Details.Open(shell, i);
        _related.MenuWanted += (i, at) => TitleMenus.Open(shell, i, _related.TranslatePoint(at, ((MainWindow)Window.GetWindow(this)).Root), LoadRelated);
        Children.Add(_related);
        BuildChips();
    }

    private Rect? CardArea => TitleMenus.InWindow(_card, new Rect(_card.RenderSize));
    public override (Rect Area, ImageSource? Image)? Picture => CardArea is { } r ? (r, _art.ImageSource) : null;

    public override async void OnShown()
    {
        if (!_asked)
        {
            _asked = true;
            LoadArt();
            LoadRelated();
        }
        else _shell.Titles.Forget(_item.RatingKey); // It may have been watched since.
        _back.Show(_item, () => CardArea);
        try
        {
            if (await _shell.Titles.Get(_item.RatingKey) is not { } full) return;
            _item = full;
            _meta.Text = Showcase.Meta(full);
            _tagline.Text = full.Tagline ?? "";
            _tagline.Visibility = string.IsNullOrEmpty(full.Tagline) ? Visibility.Collapsed : Visibility.Visible;
            _summary.Text = full.Summary ?? "";
            _people.Text = string.Join("\n", new[]
            {
                full.Director is { Count: > 0 } d ? "Directed by " + string.Join(", ", d.Take(3).Select(p => p.Tag)) : "",
                full.Role is { Count: > 0 } c ? "With " + string.Join(", ", c.Take(5).Select(p => p.Tag)) : "",
            }.Where(t => t.Length > 0));
            _badges.Children.Clear();
            var media = MediaChoice.Best(full);
            foreach (var b in media?.Badges() ?? []) _badges.Children.Add(Ui.Badge(b));
            _note.Text = media?.Hdr == HdrKind.DolbyVisionOnly
                ? "This file only has a Dolby Vision (profile 5) picture. VLC can't decode that, so colours will look wrong." : "";
            BuildChips();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _note.Text = "Can't reach the server."; }
    }

    private async void LoadArt()
    {
        if (_item.Art is not { } art || await _shell.Images.LoadAsync(PlexServer.ImagePath(art, 1920, 1080), 1920, CancellationToken.None) is not { } image) return;
        _art.ImageSource = image;
        _card.Background = _art;
        Ui.Animate(_art, Brush.OpacityProperty, 1, 250, 0);
    }

    private async void LoadRelated()
    {
        try
        {
            var items = await _shell.Server.GetRelatedAsync(_item.RatingKey);
            _related.SetRows(items.Count == 0 ? [] : [new BoardRow("More like this", TileShape.Poster, items.Count, i => items[i])], 0, _related.Column);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { /* only an extra */ }
    }

    private void FocusRelated(bool on)
    {
        _related.Active = on;
        _chips.Active = !on;
    }

    private void BuildChips()
    {
        var index = _chips.Index;
        _chips.Clear();
        if (_item.ViewOffset > 0)
        {
            _chips.Add($"Resume from {Ui.Time(_item.ViewOffset)}", () => _shell.Play(_item), 22);
            _chips.Add("From the start", () => _shell.Play(_item, true), 22);
        }
        else _chips.Add("Play", () => _shell.Play(_item), 22);
        if (MediaChoice.Best(_item) is { } c)
        {
            if (c.Subtitles.Count > 0) _chips.Add("Subtitles: " + TitleMenus.Short(c.CurrentSubtitle?.Label ?? "Off"), () => TitleMenus.Subtitles(_shell, _item, null, BuildChips), 22);
            if (c.Audio.Count > 1) _chips.Add("Audio: " + TitleMenus.Short(c.CurrentAudio?.Label), () => TitleMenus.Audio(_shell, _item, null, BuildChips), 22);
        }
        _chips.Add("About", () => _shell.Open(new AboutScreen(_shell, _item)), 22);
        if (_shell.Downloads is not null && _item.TmdbId is not null) _chips.Add("Downloads and quality", () => Discover.OpenFor(_shell, _item), 22);
        _chips.Add(_item.ViewCount > 0 ? "Mark unwatched" : "Mark watched", ToggleWatched, 22);
        _chips.Focus(index);
    }

    private async void ToggleWatched()
    {
        try
        {
            await _shell.Server.SetWatchedAsync(_item, _item.ViewCount == 0);
            OnShown();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _note.Text = "Can't reach the server."; }
    }

    public override bool OnNav(Nav key)
    {
        if (_related.Active)
        {
            if (key == Nav.Up) { FocusRelated(false); Sounds.Play(Cue.Move); return true; }
            if (key == Nav.Menu && _related.Selected is { } item) { TitleMenus.Open(_shell, item, null, LoadRelated); return true; }
            return _related.OnNav(key);
        }
        if (key is Nav.PlayPause or Nav.Play) { _shell.Play(_item); return true; }
        if (key == Nav.Down && !_related.IsEmpty) { FocusRelated(true); Sounds.Play(Cue.Move); return true; }
        return _chips.OnNav(key);
    }
}

public sealed class ShowScreen : BoardScreen
{
    private readonly string _showKey;
    private readonly int? _season;
    private readonly ChipRow _chips = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(70, 366, 0, 0) };
    private PlexItem? _show, _next;
    private string? _played;
    private bool _built;

    public ShowScreen(IShell shell, string showKey, string title, int? season) : base(shell, false, 108, 436, false)
    {
        (_showKey, _season) = (showKey, season);
        var head = Ui.Label(title, 32, Ui.Accent, true, 1400).Margin(70, 54, 0, 0);
        head.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(head);
        Children.Add(_chips);
        Status.Margin = new Thickness(70, 460, 0, 0);
        Board.Active = true;
        Board.Activated += Play;
        Board.Clicked += () => FocusChips(false);
        _chips.Clicked += () => FocusChips(true);
    }

    private void Play(PlexItem episode)
    {
        _played = episode.RatingKey;
        Shell.Play(episode);
    }

    private void FocusChips(bool on)
    {
        _chips.Active = on;
        base.SetActive(!on);
    }

    public override async void OnShown()
    {
        try
        {
            var episodes = Shell.Server.GetEpisodesAsync(_showKey);
            var show = Shell.Server.GetItemAsync(_showKey);
            await Task.WhenAll(episodes, show);
            _show = await show;
            var seasons = (await episodes).GroupBy(e => e.ParentIndex ?? 0)
                .OrderBy(g => g.Key == 0 ? int.MaxValue : g.Key) // specials last
                .Select(g => (Number: g.Key, Title: g.First().ParentTitle ?? $"Season {g.Key}", Episodes: g.ToList())).ToList();
            var (row, col) = _built ? AfterPlaying(seasons.Select(s => s.Episodes).ToList()) : Start(seasons.Select(s => (s.Number, s.Episodes)).ToList());
            _built = true;
            _next = seasons.Where(s => s.Number != 0).SelectMany(s => s.Episodes).FirstOrDefault(e => !e.IsWatched);
            BuildChips();
            Board.SetRows(seasons.Select(s => new BoardRow(s.Title, TileShape.Landscape, s.Episodes.Count, i => s.Episodes[i])).ToList(), row, col);
            Status.Text = seasons.Count == 0 ? "No episodes." : "";
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (!_built) Status.Text = "Can't reach the server. Press Back and try again.";
        }
    }

    private void BuildChips()
    {
        var index = _chips.Index;
        _chips.Clear();
        if (_next is { } n) _chips.Add($"{(n.ViewOffset > 0 ? "Resume" : "Play")} S{n.ParentIndex} · E{n.Index}", () => Play(n), 22);
        if (_show is { } show)
        {
            _chips.Add("About the series", () => Shell.Open(new AboutScreen(Shell, show)), 22);
            if (Shell.Downloads is not null && show.TmdbId is not null) _chips.Add("Downloads and quality", () => Discover.OpenFor(Shell, show), 22);
            _chips.Add(show.IsWatched ? "Mark all unwatched" : "Mark all watched", async () =>
            {
                try { await Shell.Server.SetWatchedAsync(show, !show.IsWatched); }
                catch (Exception e) when (Errors.IsNetwork(e)) { return; }
                OnShown();
            }, 22);
        }
        _chips.Focus(index);
    }

    /// <summary>The focus moves on once the episode that was started has been watched, also when several played in a row.</summary>
    private (int, int) AfterPlaying(List<List<PlexItem>> seasons)
    {
        var all = seasons.SelectMany((s, r) => s.Select((e, c) => (Episode: e, Place: (r, c)))).ToList();
        var i = all.FindIndex(x => x.Episode.RatingKey == _played);
        _played = null;
        if (i < 0 || !all[i].Episode.IsWatched || all[i].Episode.ViewOffset > 0) return (Board.Row, Board.Column);
        var next = all.FindIndex(i, x => !x.Episode.IsWatched);
        return all[next < 0 ? i : next].Place;
    }

    /// <summary>Opens on the chosen season, or on the first episode not yet watched.</summary>
    private (int, int) Start(List<(int Number, List<PlexItem> Episodes)> seasons)
    {
        for (var r = 0; r < seasons.Count; r++)
        {
            if (_season is { } wanted && seasons[r].Number != wanted) continue;
            var c = seasons[r].Episodes.FindIndex(e => !e.IsWatched);
            if (c >= 0) return (r, c);
            if (_season is not null) return (r, 0);
        }
        return (0, 0);
    }

    public override bool OnNav(Nav key)
    {
        if (_chips.Active)
        {
            if (key != Nav.Down) return _chips.OnNav(key);
            FocusChips(false);
            Sounds.Play(Cue.Move);
            return true;
        }
        if (key != Nav.Up || Board.Row > 0 || _chips.Children.Count == 0) return base.OnNav(key);
        FocusChips(true);
        Sounds.Play(Cue.Move);
        return true;
    }
}
