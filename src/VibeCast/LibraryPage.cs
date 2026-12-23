using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A whole library as a grid, with its order, what is left out, and a way to any letter above and beside it.</summary>
public sealed class LibraryScreen : BoardScreen
{
    private const int PageSize = 120;
    private const double Line = 12, GridTop = 72, Aside = Showcase.AsideWidth + 70, Rail = 64;
    private static readonly Size Poster = new(180, 270); // Three whole rows fit under the choices.
    private readonly PlexDirectory _library;
    private readonly Dictionary<int, PlexItem> _items = [];
    private readonly HashSet<int> _asked = [];
    private readonly CancellationTokenSource _cts = new();
    private readonly ChipRow _choices = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _line;
    private readonly TextBlock _count = Ui.Label("", 21, Showcase.Soft);
    private readonly LetterRail _rail = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, GridTop + 8, Aside + 26, 14) };
    private readonly Waiting _waiting = new(Poster, 26) { Margin = new Thickness(0, GridTop + 16, Aside + Rail - 60, 0) };
    private List<PlexDirectory> _letters = [], _genres = [];
    private LibraryView _view;
    private int _total = -1, _columns, _version;

    public LibraryScreen(IShell shell, PlexDirectory library) : base(shell, true, Line, GridTop, true, wall: Poster)
    {
        _library = library;
        Board.Margin = new Thickness(0, GridTop, Aside + Rail, 0);
        _view = new(shell.Settings.LibrarySort.GetValueOrDefault(library.Key, "titleSort"));
        _count.VerticalAlignment = VerticalAlignment.Center;
        _line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(70, Line, 0, 0), Children = { _choices, _count } };
        Children.Add(_line);
        Children.Add(_waiting);
        Children.Add(_rail);
        Status.Text = "";
        Status.Margin = new Thickness(70, GridTop + 30, 0, 0);
        _choices.Clicked += () => { shell.FocusContent(); FocusChoices(true); };
        _rail.Chosen += c => { shell.FocusContent(); FocusChoices(false); OnLetter(c); };
        Board.Clicked += () => FocusChoices(false);
        Board.WheeledOut += () => { };
        Board.Activated += item => Details.Open(shell, item);
        Board.SizeChanged += (_, _) => Build();
        BuildChoices();
        _waiting.Start();
        LoadPage(0);
        LoadLetters();
        LoadGenres();
    }

    /// <summary>At the top right, over the description.</summary>
    protected override Rect? PreviewPlace() => Showcase.PicturePlace();
    protected override IEnumerable<UIElement> Moving => [_line, Board, _rail];
    private bool ByTitle => _view.Sort == "titleSort";

    public override void OnShown()
    {
        Follow();
        Again();
    }

    /// <summary>The page is back. What is in view is asked for again, for something may have been watched or added since. Nothing moves or flickers when all is the same.</summary>
    private async void Again()
    {
        if (_total < 0 || _columns == 0) return;
        var (version, page) = (_version, Board.Row * _columns / PageSize);
        try
        {
            var (items, total) = await Shell.Server.GetLibraryPageAsync(_library, page * PageSize, PageSize, _view, _cts.Token);
            if (version != _version) return;
            if (total != _total)
            {
                _version++; // Every place after the new one is another.
                _items.Clear();
                _asked.Clear();
                _asked.Add(page);
                Keep();
                _total = total;
                Count();
                Build(true);
                LoadLetters();
                return;
            }
            var same = items.Select((n, i) => _items.TryGetValue(page * PageSize + i, out var o) && (o.RatingKey, o.IsWatched, o.Progress) == (n.RatingKey, n.IsWatched, n.Progress)).All(s => s);
            Keep();
            if (!same) Board.Renew();

            void Keep() { for (var i = 0; i < items.Count; i++) _items[page * PageSize + i] = items[i]; }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // What was there stays.
    }

    protected override void Follow()
    {
        base.Follow();
        if (ByTitle && LetterAt(Board.Row * _columns + Board.Column) is { } l) _rail.Show(l, Board.Active);
    }

    /// <summary>Asks again for the part of the library that is on the screen.</summary>
    protected override void Changed()
    {
        _version++;
        _items.Clear();
        _asked.Clear();
        Build(true);
    }

    // ---- Order and choices ----

    private void Use(LibraryView view)
    {
        if (view == _view) return;
        _view = view;
        if (Shell.Settings.LibrarySort.GetValueOrDefault(_library.Key, "titleSort") != view.Sort)
        {
            Shell.Settings.LibrarySort[_library.Key] = view.Sort;
            Shell.Settings.Save();
        }
        _version++;
        (_total, _columns) = (-1, 0);
        _items.Clear();
        _asked.Clear();
        _letters = [];
        _rail.Set([]);
        _count.Text = Status.Text = "";
        Board.SetRows([]);
        BuildChoices();
        _waiting.Start();
        LoadPage(0);
        LoadLetters();
    }

    private void BuildChoices()
    {
        var index = _choices.Index;
        _choices.Clear();
        _choices.Add(_view.SortName, () => Shell.ShowMenu(null, () => LibraryView.Sorts.Select(s => new MenuItem(s.Name, () => Use(_view with { Sort = s.Key }), Current: s.Key == _view.Sort) { Radio = true }), "Sort by"), 20).Icon(MenuIcons.Rows);
        var unwatched = _choices.Add("Unwatched", () => Use(_view with { Unwatched = !_view.Unwatched }), 20).Icon(_view.Unwatched ? MenuIcons.Check : MenuIcons.Plus);
        var genre = _choices.Add(_genres.FirstOrDefault(g => g.Key == _view.Genre)?.Title ?? "All genres", () => Shell.ShowMenu(null, Genres, "Genre"), 20).Icon(MenuIcons.Film);
        _choices.Add("Surprise me", Surprise, 20).Icon("M4 7H7.5L16 17H20M4 17H7.5L10 14M13.5 9.8L16 7H20M17.5 4.5L20 7 17.5 9.5M17.5 14.5L20 17 17.5 19.5");
        if (ByTitle && _letters.Count > 1) _choices.Add("Jump to letter", () => Shell.ShowMenu(null, () => _letters.Select(l => new MenuItem(l.Title, () => { FocusChoices(false); OnLetter(l.Title[0]); }) { Value = () => l.Size.ToString("N0") }), "Jump to letter"), 20).Icon("M4 18L8.5 6 13 18M5.6 14H11.4M15 6H20L15 18H20");
        foreach (Chip c in _choices.Children) (c.Rest, c.CornerRadius, c.Padding) = (Showcase.Glassy, new CornerRadius(13), new Thickness(16, 7, 20, 9));
        (unwatched.Current, genre.Current) = (_view.Unwatched, _view.Genre is not null);
        _choices.Focus(index);
    }

    private IEnumerable<MenuItem> Genres() => _genres.Select(g => new MenuItem(g.Title, () => Use(_view with { Genre = g.Key }), Current: g.Key == _view.Genre) { Radio = true })
        .Prepend(new("All genres", () => Use(_view with { Genre = null }), Current: _view.Genre is null) { Radio = true });

    /// <summary>To any title of what is shown, for an evening without a plan.</summary>
    private void Surprise()
    {
        if (_total < 2) return;
        var i = Random.Shared.Next(_total);
        FocusChoices(false);
        Board.Select(i / _columns, i % _columns);
    }

    private void FocusChoices(bool on)
    {
        _choices.Active = on;
        base.SetActive(!on);
    }

    public override void SetActive(bool active)
    {
        _choices.Active = false;
        base.SetActive(active);
    }

    public override bool OnNav(Nav key)
    {
        if (_choices.Active)
        {
            if (key == Nav.Up) { _choices.Active = false; return false; }
            if (key != Nav.Down) return _choices.OnNav(key);
            if (Board.IsEmpty) return true;
            FocusChoices(false);
        }
        else if (key == Nav.Up && Board.Row == 0) FocusChoices(true);
        else return base.OnNav(key);
        Sounds.Play(Cue.Move);
        return true;
    }

    // ---- What is in it ----

    private async void LoadGenres()
    {
        try { _genres = await Shell.Server.GetGenresAsync(_library, _cts.Token); }
        catch (Exception e) when (Errors.IsNetwork(e)) { /* only a convenience, as are the letters */ }
    }

    private async void LoadLetters()
    {
        if (!ByTitle) return;
        var version = _version;
        try
        {
            var letters = await Shell.Server.GetFirstCharactersAsync(_library, _view, _cts.Token);
            if (version != _version) return;
            _letters = letters.Where(l => l.Title.Length > 0).ToList();
            _rail.Set(_letters.Select(l => l.Title[0]).ToList());
            BuildChoices();
            Follow();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    private async void LoadPage(int page)
    {
        if (!_asked.Add(page)) return;
        var version = _version;
        while (!_cts.IsCancellationRequested && version == _version)
        {
            try
            {
                var (items, total) = await Shell.Server.GetLibraryPageAsync(_library, page * PageSize, PageSize, _view, _cts.Token);
                if (version != _version) return;
                for (var i = 0; i < items.Count; i++) _items[page * PageSize + i] = items[i];
                if (total != _total)
                {
                    var first = _total < 0;
                    _total = total;
                    _waiting.Stop();
                    Build(true);
                    if (first) Board.Rise();
                }
                else Board.FillMissing();
                Count();
                Status.Text = total > 0 ? "" : _view is { Unwatched: false, Genre: null } ? "This library is empty." : "No results. Change the filters above.";
                if (total == 0) { _count.Text = ""; FocusChoices(true); }
                return;
            }
            catch (Exception e) when (Errors.IsNetwork(e))
            {
                if (version != _version || _cts.IsCancellationRequested) return;
                if (_total < 0) { _waiting.Stop(); Status.Text = "Can't reach the server. Trying again…"; }
                await Task.Delay(3000);
            }
        }
    }

    private void Count()
    {
        var shows = _library.Type == "show";
        _count.Text = _total == 1 ? shows ? "1 series" : "1 film" : $"{_total:N0} {(shows ? "series" : "films")}";
    }

    private void Build(bool force = false)
    {
        var columns = Board.ColumnsFor(Board.ActualWidth);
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

    private char? LetterAt(int index)
    {
        foreach (var l in _letters)
        {
            if (index < l.Size) return char.ToUpperInvariant(l.Title[0]);
            index -= l.Size;
        }
        return null;
    }

    public override void OnLetter(char c)
    {
        if (_columns == 0) return;
        if (!ByTitle) { ((MainWindow)Shell).TypeToSearch(char.ToLowerInvariant(c).ToString()); return; } // Nothing to jump along.
        var index = 0;
        foreach (var l in _letters)
        {
            if (char.ToUpperInvariant(l.Title[0]) == char.ToUpperInvariant(c))
            {
                Board.Select(index / _columns, index % _columns);
                return;
            }
            index += l.Size;
        }
    }

    public override void Close() => _cts.Cancel();
}

/// <summary>The letters of a library, one under the other. Shows where the focus is, large for a moment while it moves on to another, and a click goes there.</summary>
public sealed class LetterRail : FrameworkElement
{
    private static readonly Typeface Face = new(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private readonly DrawingVisual _bubble = new();
    private List<char> _letters = [];
    private char _at;
    private bool _told;

    public event Action<char>? Chosen;

    public LetterRail()
    {
        (Width, Cursor) = (130, Cursors.Hand);
        AddVisualChild(_bubble);
        _bubble.Opacity = 0;
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _bubble;

    public void Set(List<char> letters)
    {
        _letters = letters;
        _at = default;
        _told = false;
        IsHitTestVisible = letters.Count > 0;
        InvalidateVisual();
    }

    private double Step => Math.Min(30, ActualHeight / Math.Max(1, _letters.Count));
    private double Top => (ActualHeight - Step * _letters.Count) / 2;

    /// <param name="loud">Also shows it large.</param>
    public void Show(char letter, bool loud)
    {
        if (letter == _at || !_letters.Contains(letter)) return;
        _at = letter;
        InvalidateVisual();
        var first = !_told;
        _told = true;
        if (!loud || first || ActualHeight < 1) return;
        var y = Top + (_letters.IndexOf(letter) + 0.5) * Step;
        using (var dc = _bubble.RenderOpen())
        {
            dc.PushOpacity(0, new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(350)) { BeginTime = TimeSpan.FromMilliseconds(650) }.CreateClock());
            y = Math.Clamp(y, 38, Math.Max(38, ActualHeight - 38));
            dc.DrawRoundedRectangle(Ui.Accent, null, new Rect(8, y - 38, 76, 76), 20, 20);
            var t = Text(letter.ToString(), 44, Ui.OnAccent);
            dc.DrawText(t, new Point(46 - t.Width / 2, y - t.Height / 2 - 2));
        }
        _bubble.Opacity = 1;
    }

    private FormattedText Text(string text, double size, Brush brush) => new(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        if (_letters.Count < 2) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(ActualWidth - 40, 0, 40, ActualHeight)); // Only the letters take clicks, not the room for the large one.
        for (var i = 0; i < _letters.Count; i++)
        {
            var here = _letters[i] == _at;
            var t = Text(_letters[i].ToString(), Math.Min(18, Step * 0.78), here ? Ui.Accent : Ui.Dim);
            dc.DrawText(t, new Point(ActualWidth - 20 - t.Width / 2, Top + (i + 0.5) * Step - t.Height / 2));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_letters.Count < 2) return;
        e.Handled = true;
        Chosen?.Invoke(_letters[Math.Clamp((int)((e.GetPosition(this).Y - Top) / Step), 0, _letters.Count - 1)]);
    }
}
