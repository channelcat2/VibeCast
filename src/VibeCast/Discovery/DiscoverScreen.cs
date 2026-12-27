using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;
using Path = System.Windows.Shapes.Path;

namespace VibeCast;

/// <summary>
/// The app Discover. First it asks how somebody wants to find something, and the posters behind the question already take the shape of each answer. Then one
/// is inside of that way, see <see cref="Way"/>. All ways share one space with the same posters, so everything flies from one to the next.
/// </summary>
internal sealed class DiscoverScreen : Screen, ITakesSpeech
{
    public const string AppId = "discover";
    public static readonly Look Card = new("Discover", "Find your next film or series", Look.Rgb(0x120A33), Look.Rgb(0x7A5CFF), Look.Rgb(0xFF6FA8),
        [("M12 1.5C6.2 1.5 1.5 6.2 1.5 12S6.2 22.5 12 22.5 22.5 17.8 22.5 12 17.8 1.5 12 1.5zM12 4a8 8 0 1 1 0 16 8 8 0 0 1 0-16z", 1), ("M16.9 7.1l-3 6.8-6.8 3 3-6.8z", 1)]);
    /// <summary>After so many seconds without a press everything stands still.</summary>
    private const double RestAfter = 240;
    private const double Side = 72;

    private readonly MainWindow _window;
    private readonly Grid _wide = new(), _stage = new();
    private readonly Canvas _labels = new() { IsHitTestVisible = false };
    private readonly Dictionary<(string Way, string Text, int Under), Moving> _words = [];
    private readonly StackPanel _hub = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 56) };
    private readonly StackPanel _choices = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _about = Ui.Label("", 24, Ui.Dim);
    private readonly StackPanel _info = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(Side, 0, 0, 50), MaxWidth = 1150, IsHitTestVisible = false, Opacity = 0 };
    private readonly TextBlock _title = Ui.Label("", 52, bold: true), _facts = Ui.Label("", 23), _people = Ui.Label("", 20, Ui.Dim), _why = Ui.Label("", 21, Ui.Accent, true);
    private readonly OneRating _rating = new(30, 50);
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 26, 0, 0), IsHitTestVisible = false };
    private readonly Border _hints = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, Side - 20, 46), Padding = new(20, 10, 20, 10), CornerRadius = new(16), IsHitTestVisible = false };
    private readonly TextBlock _loading = Ui.Label("Loading…", 26, Ui.Dim);
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) }, _settle = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private SpaceView? _view;
    private List<Way> _ways = [];
    private readonly List<(Border Box, TextBlock Name)> _cards = [];
    private Way? _way;
    private int _choice;
    private bool _inside, _closed;
    private long _touched = Stopwatch.GetTimestamp();
    private (Way Way, bool Inside)? _before;

    public Space Space { get; private set; } = null!;
    public Finds Finds { get; private set; } = null!;
    public Taste Taste { get; private set; } = null!;
    /// <summary>Plex's lists of what is new and popular.</summary>
    public List<FoundRow> Rows { get; private set; } = [];
    public float Aspect => ActualHeight > 0 ? (float)(_wide.ActualWidth / _wide.ActualHeight) : 16f / 9;

    public DiscoverScreen(MainWindow window)
    {
        _window = window;
        Background = new SolidColorBrush(Color.FromRgb(4, 4, 10));
        Children.Add(_wide);
        var shade = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1), GradientStops = { new(Color.FromArgb(90, 3, 3, 8), 0), new(Color.FromArgb(0, 3, 3, 8), 0.16), new(Color.FromArgb(0, 3, 3, 8), 0.58), new(Color.FromArgb(225, 3, 3, 8), 1) } };
        shade.Freeze();
        _wide.Children.Add(new Rectangle { Fill = shade, IsHitTestVisible = false });
        _wide.Children.Add(_labels);
        _hub.Children.Add(CentredLabel(Ui.Label("How do you want to find something?", 40, bold: true)).Margin(0, 0, 0, 26));
        _hub.Children.Add(_choices);
        _hub.Children.Add(CentredLabel(_about).Margin(0, 22, 0, 0));
        // Suggestions are still getting better while a service's history is being read.
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var app in WebApp.All)
            if (window.Seen.ReadingWords(app.Id, app.Name, now) is { } reading) _hub.Children.Add(CentredLabel(Ui.Label(reading, 20, Ui.Dim)).Margin(0, 10, 0, 0));
        _hub.Opacity = 0;
        _info.Children.Add(_why.Margin(2, 0, 0, 6));
        _info.Children.Add(RatingMarks.Beside(_title, _rating));
        _info.Children.Add(_facts.Margin(2, 6, 0, 0));
        _info.Children.Add(_people.Margin(2, 6, 0, 0));
        (_title.TextWrapping, _title.MaxWidth) = (TextWrapping.NoWrap, 1150);
        // As high for letters of every language, which come from other fonts.
        foreach (var (t, high) in new[] { (_title, 68d), (_facts, 31), (_people, 27), (_why, 28) }) (t.LineHeight, t.LineStackingStrategy, t.MinHeight) = (high, LineStackingStrategy.BlockLineHeight, high);
        foreach (var e in new UIElement[] { _stage, _dots, _info, _hints, _hub, _loading }) Children.Add(e);
        (_loading.HorizontalAlignment, _loading.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _tick.Tick += (_, _) => Run();
        _settle.Tick += (_, _) => { _settle.Stop(); Preview(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Touch(); Run(); };
        InHand.While(this, Hint);
        Load();
    }

    private static TextBlock CentredLabel(TextBlock t) { (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center); return t; }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    // ---- Coming and going ----

    private async void Load()
    {
        Finds = await Task.Run(() => new Finds(Atlas.Shipped));
        if (_closed) return;
        Taste = new(Finds.Atlas);
        Space = new(Finds.Most);
        for (var i = 0; i < Finds.Count; i++) Space.Colour(i, Finds[i].Colour);
        _view = new SpaceView(Space, Finds.Most, new Posters(Finds, _window.Online).LoadAsync) { Scale = () => _window.UiScale * _window.Dpi };
        _view.Pictured += () => Ui.Animate(_loading, OpacityProperty, 0, 300);
        _view.Drawn += Follow;
        _wide.Children.Insert(0, _view);
        _ways = [new MapWay(this), new NewWay(this), new DuelWay(this), new MoodWay(this), new YearsWay(this), new LikeWay(this), new AnimeWay(this), new SurpriseWay(this), new FairWay(this)];
        foreach (var w in _ways)
        {
            var mark = new Path { Data = Geometry.Parse(w.Mark), Fill = Ui.Text, Stretch = Stretch.Uniform, Width = 38, Height = 38 };
            var name = Ui.Label(w.Name, 20, bold: true);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var box = new Border { Width = 190, Height = 124, Margin = new(5, 0, 5, 0), CornerRadius = new(20), BorderThickness = new(3), Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { mark, name.Margin(0, 12, 0, 0) } } };
            var at = _cards.Count;
            box.MouseLeftButtonDown += (_, e) => e.Handled = true;
            box.MouseLeftButtonUp += (_, e) => { e.Handled = true; Touch(); if (_choice != at) Choose(at); Go(); };
            box.MouseEnter += (_, _) => { if (_choice != at) box.Background = new SolidColorBrush(Color.FromArgb(200, 0x22, 0x26, 0x32)); };
            box.MouseLeave += (_, _) => { if (_choice != at) box.Background = new SolidColorBrush(Color.FromArgb(150, 0x14, 0x16, 0x20)); };
            _cards.Add((box, name));
            _choices.Children.Add(box);
        }
        Space.Jump(new(new(0, 6, 60), new(0, 0, 0)));
        Space.Tint(_ways[0].Mood, true);
        Choose(0);
        Preview();
        Ui.Animate(_hub, OpacityProperty, 1, 500, 0, 250);
        Run();
        _ = Learn();
        _ = News();
    }

    /// <summary>All that was watched, by name, for the anime pages.</summary>
    private readonly TaskCompletionSource<List<SeenTitle>> _seen = new();

    /// <summary>What was watched, from the Plex server and from the history of the streaming apps. It stays on this PC.</summary>
    private async Task Learn()
    {
        try { _seen.TrySetResult(await LearnAsync(_window, Finds, Taste, () => _closed, () => { if (!_inside && Taste.Any) Preview(); })); }
        finally { _seen.TrySetResult([]); } // The anime pages wait for it.
    }

    /// <param name="known">Is called each time when more is known.</param>
    internal static async Task<List<SeenTitle>> LearnAsync(MainWindow window, Finds finds, Taste taste, Func<bool> closed, Action? known = null)
    {
        List<(int Title, DateTime? When, SeenTitle Seen)> all = [];
        try
        {
#if DEBUG
            if (MadeUp.On && Environment.GetEnvironmentVariable("VIBECAST_WATCHED") is { } made)
            {
                taste.Take(made.Split(';').Select(n => n.Split('@')).Select(n => (finds.Atlas.OfName(n[0], null, null), n.Length > 1 ? DateTime.Now.AddDays(-int.Parse(n[1])) : (DateTime?)null)));
                known?.Invoke();
                return [.. made.Split(';').Select(n => new SeenTitle([n.Split('@')[0]], null, finds.Atlas.OfName(n.Split('@')[0], null, false) < 0, "netflix", null))];
            }
#endif
            // Without a year a name can be that of something else. No match says nothing: it may have been watched all the same.
            foreach (var h in window.Seen.Titles)
            {
                var title = finds.Atlas.OfName(h.Title, h.Year, h.Series);
                DateTime? when = h.Estimated ? null : DateTimeOffset.FromUnixTimeSeconds(h.When).LocalDateTime;
                all.Add((title, when, new([h.Title], h.Year, h.Series, h.App, when, h.App != "crunchyroll" && title >= 0 && !IsAnime(finds, title))));
            }
            if (all.Count > 0) Know();
            if (window.Server is not { } server) return Titles();
            var watched = await server.GetLatelyWatchedAsync(800);
            if (closed()) return Titles();
            foreach (var i in watched)
            {
                var title = finds.Atlas.OfPlex(PlexOnline.IdOf(i.GuidUri)) is var a and >= 0 ? a : i.TmdbId is { } id ? finds.Atlas.OfTmdb(i.Type == "show", id) : finds.Atlas.OfName(i.Title, i.Year, i.Type == "show");
                var when = DateTimeOffset.FromUnixTimeSeconds(i.LastViewedAt).LocalDateTime;
                all.Add((title, when, new([i.Title], i.Year, i.Type == "show", "plex", when)));
            }
            Know();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        return Titles();

        List<SeenTitle> Titles() => [.. Latest(all).Select(t => t.Seen)];

        void Know()
        {
            taste.Take(Latest(all).Select(t => (t.Title, t.When)));
            known?.Invoke();
        }
        // Those with a time first. Of the others only the order is known.
        static IEnumerable<(int Title, DateTime? When, SeenTitle Seen)> Latest(List<(int Title, DateTime? When, SeenTitle Seen)> all) => all.OrderByDescending(t => t.When ?? DateTime.MinValue);
    }

    private static bool IsAnime(Finds finds, int title) => finds.Atlas.Genre("Anime") is >= 0 and var g && (finds.Atlas.Titles[title].Genres >> g & 1) != 0;

    private async Task News()
    {
        try
        {
#if DEBUG
            var rows = MadeUp.On ? MadeUp.Rows(Finds) : await _window.Online.RowsAsync();
#else
            var rows = await _window.Online.RowsAsync();
#endif
            if (_closed) return;
            Rows = rows;
            var had = Finds.Count;
            foreach (var r in rows) foreach (var f in r.Items) if (!f.IsLink) Finds.Take(f);
            Do(s => { for (var i = had; i < Finds.Count; i++) s.Colour(i, Finds[i].Colour); });
            if (_way is NewWay n) n.Renew();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    public override void Close()
    {
        _closed = true;
        _tick.Stop();
        _settle.Stop();
        _view?.Close();
    }

    public override void OnLeaving() { if (_view is not null) _view.Runs = false; }
    public override void OnShown() { Touch(); if (_inside && Space is not null) Rate(Space.Selected); } // The settings may have changed.

    private void Touch() { _touched = Stopwatch.GetTimestamp(); Run(); }

    private void Run()
    {
        if (_closed || _view is null) return;
        _tick.IsEnabled = IsVisible;
        _view.Runs = IsVisible && _window.PagesVisible && Stopwatch.GetElapsedTime(_touched).TotalSeconds < RestAfter;
    }

    /// <summary>Something for the posters, with the thread that moves them waiting.</summary>
    public void Do(Action<Space> what) { lock (Space) what(Space); }

    // ---- The question ----

    private void Choose(int index)
    {
        _choice = Math.Clamp(index, 0, _ways.Count - 1);
        for (var i = 0; i < _cards.Count; i++)
        {
            var on = i == _choice;
            _cards[i].Box.Background = new SolidColorBrush(on ? Color.FromArgb(235, 0x2A, 0x2F, 0x3C) : Color.FromArgb(150, 0x14, 0x16, 0x20));
            _cards[i].Box.BorderBrush = on ? Ui.Accent : Brushes.Transparent;
            _cards[i].Name.Foreground = on ? Ui.Text : Ui.Dim;
        }
        _about.Text = _ways[_choice].About;
        // Running along the line shows only the one where it ends.
        _settle.Stop();
        _settle.Start();
    }

    private void Preview()
    {
        if (_ways.Count == 0 || _inside) return;
        _way = _ways[_choice];
        Do(s => s.Tint(_way.Mood));
        _way.Show();
    }

    private void Go()
    {
        _settle.Stop();
        if (_way != _ways[_choice]) Preview();
        if (_way is FairWay) { _window.Open(new FairScreen(_window, (Finds, Taste), Open)); return; }
        if (_way is AnimeWay) { _window.Open(new AnimeScreen(_window, _seen.Task)); return; } // A page of its own, and Back returns to the question.
        _inside = true;
        Ui.Animate(_hub, OpacityProperty, 0, 220);
        _hub.IsHitTestVisible = false;
        In(_way!);
    }

    private void In(Way way)
    {
        _stage.Children.Clear();
        if (way.Controls is { } c) { c.Margin = way.Room; _stage.Children.Add(c); Ui.Animate(c, OpacityProperty, 1, 350, 0); }
        way.Enter();
        Hint();
    }

    private void Out()
    {
        _way?.Leave();
        Tell(-1);
        (_hints.Child, _hints.Background) = (null, null);
        _stage.Children.Clear();
        Progress(0, 0);
        if (_before is { } b)
        {
            _before = null;
            _way = b.Way;
            Do(s => s.Tint(_way.Mood));
            _way.Show();
            In(_way);
            return;
        }
        _inside = false;
        Ui.Animate(_hub, OpacityProperty, 1, 300);
        _hub.IsHitTestVisible = true;
        Preview();
    }

    // ---- For the ways ----

    /// <summary>What is said about the title in focus, or only a line.</summary>
    public void Tell(int title, string? line = null)
    {
        Rate(title);
        if (title < 0 && line is null) { Ui.Animate(_info, OpacityProperty, 0, 160); return; }
        if (title < 0) { (_title.Text, _facts.Text, _people.Text, _why.Text) = (line!, "", "", ""); }
        else
        {
            var f = Finds[title];
            _title.Text = f.Found?.Title ?? f.Name;
            var facts = new List<string> { f.Series ? "Series" : "Film" };
            if (f.Year > 0) facts.Add(f.Series && f.Atlas is { End: > 0 } t && t.End != f.Year ? $"{f.Year}–{t.End}" : f.Year.ToString());
            if (f.Found?.Coming is { } day) facts.Add($"Out {day}");
            if (f.Atlas is { Minutes: > 0 } m && !f.Series) facts.Add(Ui.Duration(m.Minutes * 60000L));
            var genres = f.Atlas is { } a ? Enumerable.Range(0, Finds.Atlas.Genres.Length).Where(g => (a.Genres >> g & 1) != 0).OrderByDescending(g => g == a.Main).Take(3).Select(g => Finds.Atlas.Genres[g]) : f.Found?.Genres.Take(3) ?? [];
            facts.AddRange(genres);
            _facts.Text = string.Join("   ·   ", facts);
            var people = Finds.Atlas.People;
            _people.Text = f.Atlas is null ? "" : string.Join("   ·   ", new[] { f.Atlas.Makers.Length > 0 ? "By " + string.Join(" and ", f.Atlas.Makers.Select(p => people[p])) : "", f.Atlas.Cast.Length > 0 ? "With " + string.Join(", ", f.Atlas.Cast.Take(3).Select(p => people[p])) : "" }.Where(s => s.Length > 0));
            _why.Text = Taste.Knows(title) ? Taste.Ago(title) : _way?.Why(title) ?? "";
        }
        // An empty line keeps its place, so that the name stands at the same height for every title.
        foreach (var t in new[] { _facts, _people, _why }) t.Visibility = t.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        Ui.Animate(_info, OpacityProperty, 1, 260);
    }

    private int _rated;
    /// <summary>How the title in focus is rated, a moment after somebody stays on it, or at once when that is known.</summary>
    private async void Rate(int title)
    {
        var turn = ++_rated;
        if (title < 0 || !_window.ShowsRatings || Finds[title] is not { PlexId.Length: > 0 } f) { _rating.Show(null); return; }
        var ratings = _window.TitleRatings;
#if DEBUG
        IReadOnlyList<Score>? scores = MadeUp.On ? MadeUp.Scores(title) : ratings.AtHand(f.PlexId);
#else
        var scores = ratings.AtHand(f.PlexId);
#endif
        if (scores is null)
        {
            _rating.Show(null);
            await Task.Delay(260);
            if (turn != _rated || _closed) return;
            scores = await ratings.OfAsync(f.PlexId, f.Year);
            if (turn != _rated || _closed) return;
        }
        _rating.Show(RatingSource.One(scores ?? [], _window.Settings.RatingSource));
    }

    public void Progress(int done, int of)
    {
        while (_dots.Children.Count != of) if (_dots.Children.Count < of) _dots.Children.Add(new Border { Width = 46, Height = 7, CornerRadius = new(3.5), Margin = new(5, 0, 5, 0) }); else _dots.Children.RemoveAt(0);
        for (var i = 0; i < of; i++) ((Border)_dots.Children[i]).Background = i < done ? Ui.Accent : new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
    }

    public void Say(string text) => Tell(-1, text);

    /// <summary>The page of a title, with where it can be watched.</summary>
    public void Open(int title) => Open(_window, Finds, title);
    internal static void Open(MainWindow window, Finds finds, int title)
    {
        var f = finds[title];
        // With what the map knows, so that the page has a title before Plex answers, and without an internet connection too.
        var genres = finds.Atlas.Genres;
        var found = f.Found ?? new FoundTitle
        {
            Type = f.Series ? "tv" : "movie", Id = f.Atlas!.Tmdb, PlexId = f.PlexId, Title = f.Name, Year = f.Year.ToString(), Minutes = f.Series ? 0 : f.Atlas.Minutes,
            Genres = [.. Enumerable.Range(0, genres.Length).Where(g => (f.Atlas.Genres >> g & 1) != 0).Take(3).Select(g => genres[g])],
        };
        Discover.Open(window, found.ToItem(), false);
    }

    /// <summary>What is like this title, as a way of its own. Back returns to where one was.</summary>
    public void More(int title)
    {
        if (title < 0 || title >= Finds.Atlas.Titles.Length) return;
        var like = _ways.OfType<LikeWay>().First();
        if (_way != like && _way is not null) { _way.Leave(); Progress(0, 0); _before = (_way, true); }
        _way = like;
        like.From(title);
        Do(s => s.Tint(like.Mood));
        like.Show();
        In(like);
    }

    public void Hint()
    {
        Hints();
        // Readable over posters too.
        _hints.Background = _hints.Child is null ? null : HintBack;
    }
    private static readonly Brush HintBack = new SolidColorBrush(Color.FromArgb(185, 5, 5, 11));

    private void Hints()
    {
        if (!_inside || _way is null) { _hints.Child = null; return; }
        if (InHand.With == Hand.Mouse) { _hints.Child = null; return; }
        var pad = InHand.With == Hand.Controller;
        if (pad)
        {
            PadButton[] Buttons(string k) => k switch { "OK" => [PadButton.South], "Back" => [PadButton.East], "Play" => [PadButton.West], "←  →" => [PadButton.Left, PadButton.Right], "→" => [PadButton.Right], "↑" => [PadButton.Up], _ => [PadButton.Down] };
            _hints.Child = PadGlyph.Row(InHand.Pad, 28, [.. _way.Hints.Select(h => (Buttons(h.Keys), h.Does))]);
            return;
        }
        if (InHand.With == Hand.Remote)
        {
            Nav[] Keys(string k) => k switch { "OK" => [Nav.Select], "Back" => [Nav.Back], "Play" => [Nav.PlayPause], "←  →" => [Nav.Left, Nav.Right], "→" => [Nav.Right], "↑" => [Nav.Up], _ => [Nav.Down] };
            _hints.Child = RemoteGlyph.Row(28, _way.Hints.Select(h => (Keys(h.Keys), h.Does)));
            return;
        }
        string Key(string k) => k switch { "OK" => InHand.Name(Nav.Select) ?? "OK", "Back" => InHand.Name(Nav.Back) ?? "Back", "Play" => "P", _ => k };
        var line = new TextBlock { FontFamily = Ui.Font, FontSize = 20 };
        foreach (var (k, does) in _way.Hints)
        {
            if (line.Inlines.Count > 0) line.Inlines.Add("          ");
            line.Inlines.Add(new System.Windows.Documents.Run(Key(k)) { Foreground = Ui.Text, FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run("   " + does) { Foreground = Ui.Dim });
        }
        _hints.Child = line;
    }

    /// <summary>A word on its way: where it is in the space, how large and how clearly it shows, and how fast that changes.</summary>
    private sealed class Moving(TextBlock block)
    {
        public readonly TextBlock Block = block;
        public readonly ScaleTransform Scale = new();
        public readonly TranslateTransform Move = new();
        public Vector3 At, AtSpeed, Look, LookSpeed; // Look is the size and how much it shows.
        public bool Wanted;
    }

    /// <summary>Words stay with what they belong to, and glide when that goes somewhere else.</summary>
    private void Follow(Matrix4x4 see)
    {
        var gone = (float)Math.Min(0.1, Stopwatch.GetElapsedTime(_followed).TotalSeconds);
        _followed = Stopwatch.GetTimestamp();
        var (w, h) = (_wide.ActualWidth, _wide.ActualHeight);
        foreach (var t in _words.Values) t.Wanted = false;
        if (_way is not null)
            foreach (var word in _way.Words)
            {
                var at = word.At;
                if (word.Under >= 0) { Vector4? shown = null; Do(s => shown = s.Shown(word.Under)); if (shown is not { } c) continue; at = new(c.X, c.Y - c.W / 2 - 0.09f, c.Z); }
                var key = (_way.Id, word.Text, word.Under);
                if (!_words.TryGetValue(key, out var t))
                {
                    var fresh = new TextBlock { Text = word.Text, FontSize = LargestWord, FontFamily = Ui.Font, FontWeight = FontWeights.SemiBold, Foreground = Ui.Text, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 0, Opacity = 0.95 } };
                    TextOptions.SetTextHintingMode(fresh, TextHintingMode.Animated); // Else each line of text jumps from one row of pixels to the next.
                    _words[key] = t = new(fresh) { At = at, Look = new((float)word.Size, 0, 0) };
                    fresh.RenderTransform = new TransformGroup { Children = { t.Scale, t.Move } };
                    fresh.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
                    _labels.Children.Add(fresh);
                }
                t.Wanted = true;
                t.At = word.Under >= 0 ? at : Space.Glide(t.At, at, ref t.AtSpeed, 0.27f, gone);
                t.Look = Space.Glide(t.Look, new((float)word.Size, (float)word.Shows, 0), ref t.LookSpeed, 0.2f, gone);
            }
        foreach (var (key, t) in _words)
        {
            if (!t.Wanted)
            {
                t.Look = Space.Glide(t.Look, t.Look with { Y = 0 }, ref t.LookSpeed, 0.12f, gone);
                if (t.Look.Y < 0.01f || key.Way != _way?.Id) { _labels.Children.Remove(t.Block); _words.Remove(key); continue; }
            }
            var p = Space.On(see, t.At) ?? new(-9, -9);
            var hidden = p.X is < -0.1f or > 1.1f || p.Y is < -0.05f or > 1.05f || !_inside && p.Y > 0.68f; // The question stands there.
            t.Block.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
            if (hidden) continue;
            t.Block.Opacity = Math.Clamp(t.Look.Y, 0, 1);
            var scale = t.Scale.ScaleX = t.Scale.ScaleY = t.Look.X / LargestWord;
            (t.Move.X, t.Move.Y) = (p.X * w - t.Block.DesiredSize.Width * scale / 2, p.Y * h - t.Block.DesiredSize.Height * scale / 2);
        }
        Steer();
    }
    private const double LargestWord = 38;
    private long _followed;

    // ---- Keys, controller and mouse ----

    public override bool OnNav(Nav key)
    {
        Touch();
        if (_way is null) return false;
        if (_inside)
        {
            if (key == Nav.Menu && RemoteGlyph.HoldsForPlay && _way.Hints.Any(h => h.Keys == "Play")) key = Nav.PlayPause;
            if (_way.OnNav(key)) return true;
            if (key != Nav.Back) return false;
            Out();
            return true;
        }
        switch (key)
        {
            case Nav.Left or Nav.Right: Choose((_choice + (key == Nav.Left ? -1 : 1) + _ways.Count) % _ways.Count); return true;
            case Nav.Select: Go(); return true;
            case Nav.Up or Nav.Down: return true;
        }
        return false;
    }

    SpokenBox? ITakesSpeech.Box => _inside ? _way?.Box : null;
    public override bool Writing => _inside && _way?.Writing == true;
    public override bool OnEscape() { if (_inside) _way?.OnEscape(); return false; }
    /// <summary>Letters of a real keyboard come here, everything else as text.</summary>
    public override void OnLetter(char c) => OnText(char.ToLowerInvariant(c).ToString());

    public override bool OnText(string text)
    {
        if (!_inside) return false;
        if (_way?.OnText(text) == true) { Touch(); return true; }
        if (text is "+" or "=" or "-") { Touch(); _way?.Zoom(text == "-" ? -1 : 1); return true; }
        return text is "p" or "P" && OnNav(Nav.PlayPause);
    }

    public bool OnPad(PadButton b)
    {
        if (_inside && _way?.OnPad(b) == true) { Touch(); return true; }
        if (!_inside || b is not (PadButton.LeftTrigger or PadButton.RightTrigger)) return false;
        Touch();
        _way?.Zoom(b == PadButton.RightTrigger ? 1 : -1);
        return true;
    }

    /// <summary>The view leans to where the pointer or the right stick is.</summary>
    private void Steer()
    {
        var (x, y, _) = Controllers.Right;
        if (x != 0 || y != 0) { Touch(); _byStick = true; Do(s => s.Point(new(x, -y))); }
        else if (_byStick) { _byStick = false; Do(s => s.Point(default)); }
    }
    private bool _byStick;
    private Point _mouse;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(_wide);
        if ((at - _mouse).Length < 2 || Space is null) return;
        _mouse = at;
        Touch();
        Do(s => s.Point(new((float)(at.X / _wide.ActualWidth * 2 - 1), (float)(at.Y / _wide.ActualHeight * 2 - 1))));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_inside || _way is null) return;
        Touch();
        var at = e.GetPosition(_wide);
        var hit = -1;
        Do(s => hit = s.Hit(new((float)(at.X / _wide.ActualWidth), (float)(at.Y / _wide.ActualHeight))));
        if (hit < 0) return;
        if (hit == Space.Selected) OnNav(Nav.Select); else _way.Click(hit);
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_inside) { Choose(_choice - Math.Sign(e.Delta)); e.Handled = true; return; }
        _wheel += e.Delta;
        if (Math.Abs(_wheel) < 120) return;
        Touch();
        _way?.Zoom(Math.Sign(_wheel));
        _wheel = 0;
        e.Handled = true;
    }
    private int _wheel;

    // ---- For the menu, and for others ----

    public IEnumerable<MenuItem> Items()
    {
        if (!_inside) yield break;
        var title = Space.Selected;
        if (title >= 0)
        {
            yield return new("Details", () => Open(title)) { Icon = MenuIcons.About, Value = () => Finds[title].Name, Help = "What it is about, and where to watch it." };
            if (title < Finds.Atlas.Titles.Length) yield return new("More like this", () => { Touch(); More(title); }) { Icon = LikeIcon, Help = "Titles that have something in common with it." };
        }
        yield return new("All ways to discover", () => { Touch(); _before = null; Out(); }) { Icon = MenuIcons.Previous, Help = "Back to where Discover starts." };
    }
    private const string LikeIcon = "M12 9.5A2.5 2.5 0 1 0 12 14.5A2.5 2.5 0 1 0 12 9.5M10 10.5L6 6.5M14 10.5L18 6.5M10 13.5L6 17.5M14 13.5L18 17.5";

    /// <summary>What is in focus, for those who follow the host of a party.</summary>
    internal Browsing Looks() => _inside && Space is { Selected: >= 0 and var i }
        ? new(AppId) { Name = "Discover", Title = Finds[i].Found?.Title ?? Finds[i].Name, Detail = Finds[i].Year > 0 ? Finds[i].Year.ToString() : null, Picture = Finds[i].Found?.BackdropUrl ?? Finds[i].Found?.PosterUrl ?? Posters.Address(Finds[i].PlexId) }
        : new(AppId) { Name = "Discover", Title = "Discover", Detail = _way?.Name };

#if DEBUG
    public void Bare() { foreach (UIElement e in Children) if (e != _wide) e.Visibility = Visibility.Hidden; foreach (UIElement e in _wide.Children) if (e != _view) e.Visibility = Visibility.Hidden; }
#endif

    public string Describe() => $"discover {(_inside ? "in" : "at")} {_way?.Id}, focus {(Space is { Selected: >= 0 } ? Finds[Space.Selected].Name : "none")}, {_view?.Describe() ?? "loading"}, watched {Taste?.Watched.Count}, lists {Rows.Count}";
}
