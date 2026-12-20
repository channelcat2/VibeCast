using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>How one app looks on the home page. Plex has no <see cref="WebApp"/>. Marks are drawn on a 24 by 24 square.</summary>
internal sealed record AppLook(WebApp? App, string Name, string Tagline, Color Deep, Color Bright, Color Second, (string Path, double Opacity)[] Marks)
{
    public static readonly AppLook[] All =
    [
        new(null, "Plex", "Your own films and series", C(0x5A3200), C(0xE5A00D), C(0x8A2F6B),
            [("M11.643 0H4.68l7.679 12L4.68 24h6.963l7.677-12-7.677-12", 1)]),
        new(Web("youtube"), "YouTube", "Videos, music and live", C(0x6E0016), C(0xFF1F3D), C(0xB0208A),
            [("M23.498 6.186a3.016 3.016 0 0 0-2.122-2.136C19.505 3.545 12 3.545 12 3.545s-7.505 0-9.377.505A3.017 3.017 0 0 0 .502 6.186C0 8.07 0 12 0 12s0 3.93.502 5.814a3.016 3.016 0 0 0 2.122 2.136c1.871.505 9.376.505 9.376.505s7.505 0 9.377-.505a3.015 3.015 0 0 0 2.122-2.136C24 15.93 24 12 24 12s0-3.93-.502-5.814zM9.545 15.568V8.432L15.818 12l-6.273 3.568z", 1)]),
        new(Web("netflix"), "Netflix", "Films and series", C(0x2A0206), C(0xB8070F), C(0x3B1C8C),
            [("M13.887 0v24h4.715V0zM5.398 0v24h4.715V0z", 0.62), ("M5.398 0l8.348 23.602c2.346.059 4.856.398 4.856.398L10.113 0z", 1)]),
        new(Web("crunchyroll"), "Crunchyroll", "Anime, new and old", C(0x7A2A00), C(0xFF7A1A), C(0xC2275A),
            [("M2.933 13.467a10.55 10.55 0 1 1 21.067-.8V12c0-6.627-5.373-12-12-12S0 5.373 0 12s5.373 12 12 12h.8a10.617 10.617 0 0 1-9.867-10.533zM19.2 14a3.85 3.85 0 0 1-3.867-3.867c0-1.6 1.067-3.067 2.533-3.6a8.3 8.3 0 0 0-3.2-.667A8.267 8.267 0 0 0 6.4 14.133a8.267 8.267 0 0 0 8.267 8.267 8.267 8.267 0 0 0 8.266-8.267c0-.533 0-1.066-.133-1.6A3.86 3.86 0 0 1 19.2 14z", 1)]),
        new(Web("twitch"), "Twitch", "Live streams", C(0x2E1065), C(0x9146FF), C(0x1F5FD0),
            [("M11.571 4.714h1.715v5.143H11.57zm4.715 0H18v5.143h-1.714zM6 0L1.714 4.286v15.428h5.143V24l4.286-4.286h3.428L22.286 12V0zm14.571 11.143l-3.428 3.428h-3.429l-3 3v-3H6.857V1.714h13.714Z", 1)]),
    ];

    private static WebApp Web(string id) => WebApp.All.First(a => a.Id == id);
    private static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public Brush Fill()
    {
        var b = new LinearGradientBrush(Bright, Deep, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    public Viewbox Mark(double height)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var (path, opacity) in Marks)
            canvas.Children.Add(new Path { Data = Geometry.Parse(path), Fill = Brushes.White, Opacity = opacity });
        return new Viewbox { Height = height, Width = height, Child = canvas };
    }
}

/// <summary>
/// The home page: the apps, and what to go on watching. Everything that moves is a transform or an opacity, so it costs little
/// to draw, and the slow movement of the background stops while the page is hidden or nobody has touched the remote.
/// </summary>
public sealed class Launcher : Grid
{
    private const double CardWidth = 332, CardHeight = 220, CardGap = 30, PageWidth = 1920, Side = 70, MarkHeight = 84, SplashMark = 160;
    private const double HeroTop = 112, AppsTop = 300, RowsTop = 548, AloneDrop = 130;
    private static readonly TimeSpan ChooseAgain = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(1);
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut },
        Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }, Swing = new SineEase { EasingMode = EasingMode.EaseInOut };

    private enum Area { Top, Apps, Rows }

    private readonly IShell _shell;
    private readonly Action<WebApp?> _open;
    private readonly List<Card> _cards = [];
    private readonly Grid _content = new(), _page = new(), _middle = new(), _top = new();
    private readonly Canvas _glow = new();
    private readonly List<(RadialGradientBrush Brush, byte Alpha)> _blobs = [];
    private readonly List<(TranslateTransform Move, DependencyProperty Property, double By, double Seconds)> _drift = [];
    private readonly System.Diagnostics.Stopwatch _drifted = new();
    private readonly TranslateTransform _parallax = new(), _middleMove = new(0, AloneDrop), _heroMove = new(), _pageMove = new();
    private readonly Image[] _art = [NewArt(), NewArt()];
    private readonly TextBlock _title = Ui.Label("", 72, bold: true, maxWidth: 1600), _subtitle = Ui.Label("", 28, Ui.Dim, maxWidth: 1600);
    private readonly TextBlock _clock = Ui.Label("", 34, bold: true), _date = Ui.Label("", 22, Ui.Dim);
    private readonly StackPanel _hero;
    private readonly Viewbox _logo = Ui.Logo(50).Margin(-8, 0, 10, 0);
    public bool ShowsLogo { set => _logo.Opacity = value ? 1 : 0; }
    /// <summary>Where the mark sits on the page, for the one that flies in to join it.</summary>
    public (Point Centre, double Size) LogoOn(Visual layer) { UpdateLayout(); return (_logo.TransformToVisual(layer).Transform(new Point(25, 25)), 50); }
    private readonly Grid _heroFade = new();
    private readonly ChipRow _topChips = new();
    private readonly Canvas _rowBox = new(); // Lets the rows run past the bottom of the screen.
    private readonly Grid _splash = new() { Visibility = Visibility.Collapsed }, _sheetBox = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private TileBoard? _board;
    private List<PlexItem> _plexResume = [], _resume = [], _recommended = [];
    private readonly WebShelf _shelf;
    private readonly Action<WebPlace> _openWeb;
    private DateTime _chosen;
    private Screen? _sheet;
    private Area _area = Area.Apps;
    private int _index, _artFront, _artTurn, _loadTurn;
    private string? _artShown, _plexNote = "Connecting…";
    private bool _drifting, _leaving, _moved;
    private Point _mouse = new(-1, -1);
    private DateTime _touched = DateTime.UtcNow;

    /// <summary>The page is giving way to an app that has not drawn anything yet.</summary>
    public bool Covering => _splash.Visibility == Visibility.Visible && IsVisible;

    public Launcher(IShell shell, Action<WebApp?> open, WebShelf shelf, Action<WebPlace> openWeb)
    {
        (_shell, _open, _shelf, _openWeb) = (shell, open, shelf, openWeb);
        shelf.Changed += () => { if (_board is { } b && IsVisible && !Covering) ShowRows(b); };
        Background = Ui.Background;
        ClipToBounds = true;

        // ---- Background: soft lights in the app's colours, artwork over them, then shade to keep the text readable ----
        _glow.RenderTransform = _parallax;
        Blob(1800, 0xE8, -0.12, -0.75, 260, 150, 23);
        Blob(1700, 0xD0, 0.62, -0.5, -300, 190, 31);
        Blob(1500, 0xA0, 0.3, 0.35, 340, -160, 27);
        Children.Add(_glow);
        foreach (var a in _art) Children.Add(a);
        var shade = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops = { new(Color.FromArgb(0x60, 14, 16, 19), 0), new(Color.FromArgb(0x38, 14, 16, 19), 0.35), new(Color.FromArgb(0xE8, 14, 16, 19), 1) },
        };
        shade.Freeze();
        Children.Add(new Rectangle { Fill = shade });
        Children.Add(new Rectangle { Fill = Grain(), IsHitTestVisible = false });

        // ---- Top line ----
        _top.Margin = new Thickness(Side, 44, Side, 0);
        _top.VerticalAlignment = VerticalAlignment.Top;
        var word = new StackPanel { Orientation = Orientation.Horizontal, Children = { _logo, Ui.Label("VibeCast", 34, bold: true) } };
        var version = Ui.Label(Updates.Version, 18, Ui.Dim).Margin(12, 0, 0, 7);
        (version.VerticalAlignment, version.Opacity) = (VerticalAlignment.Bottom, 0.6);
        word.Children.Add(version);
        BuildChips();
        _topChips.Clicked += () => Focus(Area.Top, 0);
        word.VerticalAlignment = _topChips.VerticalAlignment = _date.VerticalAlignment = _clock.VerticalAlignment = VerticalAlignment.Center;
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(_topChips);
        right.Children.Add(_date.Margin(16, 2, 22, 0));
        right.Children.Add(_clock);
        _top.Children.Add(word);
        _top.Children.Add(right);

        // ---- What is highlighted, in words, above the apps ----
        (_title.TextWrapping, _title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis); // Names of videos can be long.
        _hero = Ui.Stack(_title, _subtitle.Margin(2, 6, 0, 0)).Margin(Side, HeroTop, Side, 0);
        _hero.RenderTransform = _heroMove;
        var apps = new Canvas { Width = PageWidth - 2 * Side, Height = CardHeight, VerticalAlignment = VerticalAlignment.Top };
        apps.Margin = new Thickness(Side, AppsTop, Side, 0);
        for (var i = 0; i < AppLook.All.Length; i++)
        {
            var index = i;
            var card = new Card(AppLook.All[i]);
            Canvas.SetLeft(card, i * (CardWidth + CardGap));
            card.MouseMove += (_, _) => { if (_moved && (_area != Area.Apps || _index != index)) Focus(Area.Apps, index); };
            card.MouseLeftButtonUp += (_, e) => { e.Handled = true; Focus(Area.Apps, index); Open(); };
            _cards.Add(card);
            apps.Children.Add(card);
        }
        _middle.Width = PageWidth;
        _middle.HorizontalAlignment = HorizontalAlignment.Center;
        _middle.RenderTransform = _middleMove;
        _heroFade.Children.Add(_hero);
        _middle.Children.Add(_heroFade);
        _middle.Children.Add(apps);
        _page.Children.Add(_middle);
        _page.Children.Add(_rowBox);
        _page.RenderTransform = _pageMove;
        _content.Children.Add(_page);
        _content.Children.Add(_top);
        _content.Opacity = 0;
        Children.Add(_content);
        Children.Add(_sheetBox);
        Children.Add(_splash);

        SizeChanged += (_, _) => { PlaceBlobs(); PlaceRow(); Paint(0); };
        _tick.Tick += (_, _) => Tick();
        Paint(0);
    }

    // ---- Coming and going ----

    /// <summary>Shows the page. The apps rise into place one after another.</summary>
    public void Enter()
    {
        _leaving = false;
        _touched = DateTime.UtcNow;
        EndSplash();
        BeginAnimation(OpacityProperty, null);
        Opacity = _content.Opacity = 1;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Tick();
        _tick.Start();
        Move(_top, OpacityProperty, 1, 500, from: 0);
        Move(_hero, OpacityProperty, 1, 450, 60, from: 0);
        for (var i = 0; i < _cards.Count; i++) _cards[i].Rise(80 + 55 * i);
        Move(_rowBox, OpacityProperty, 1, 500, 380, from: 0);
        Reload();
    }

    /// <summary>Shows the page as it was left, for a film that shrinks back into it.</summary>
    public void Return()
    {
        _leaving = false;
        _touched = DateTime.UtcNow;
        EndSplash();
        BeginAnimation(OpacityProperty, null);
        Opacity = _content.Opacity = 1;
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Tick();
        _tick.Start();
    }

    /// <summary>The picture in focus, when that is a film to go on watching.</summary>
    public (Rect Area, ImageSource? Image)? Picture =>
        _area == Area.Rows && _board is { Selected: { } item } && item.Web is null && _resume.Contains(item) && TitleMenus.InWindow(_board, _board.FocusArea) is { } r ? (r, _board.FocusImage) : null;

    /// <summary>Hides the page at once.</summary>
    public void Hide()
    {
        _tick.Stop();
        Drift(false);
        Visibility = Visibility.Collapsed;
        EndSplash();
    }

    /// <summary>Fades to whatever is under the page.</summary>
    public async Task Dismiss()
    {
        _leaving = true;
        IsHitTestVisible = false;
        Move(this, OpacityProperty, 0, 240);
        await Task.Delay(250);
        if (_leaving) Hide();
    }

    /// <summary>
    /// The chosen card grows until it fills the screen. Its mark stays, breathing slowly, until the app has something to show:
    /// <see cref="FadeIn"/> may come at any time, also while the card still grows. Done when the movement is.
    /// </summary>
    /// <param name="fromTile">Grows the picture in focus in the rows instead, for opening that title.</param>
    public Task Cover(WebApp? app, bool fromTile = false) => _growing = Grow(app, fromTile);

    private async Task Grow(WebApp? app, bool fromTile)
    {
#if DEBUG
        (_covered, Timing) = (DateTime.UtcNow, "no picture");
#endif
        var card = _cards.First(c => c.Look.App == app);
        var fromCard = IsVisible && !Covering && ActualWidth > 0;
        var tile = fromTile && fromCard && _board is { FocusArea: { IsEmpty: false } area } b && b.FocusImage is { } shown ? (Area: b.TransformToAncestor(this).TransformBounds(area), Image: shown) : ((Rect Area, ImageSource Image)?)null;
        _leaving = false;
        CloseSheet();
        EndSplash();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        IsHitTestVisible = false;
        Visibility = Visibility.Visible;

        var fill = new Rectangle { Fill = card.Look.Fill() };
        var dark = new Rectangle { Fill = Ui.Background, Opacity = 0 };
        var mark = card.Look.Mark(SplashMark);
        Border Pane(Brush? picture) => new() { Background = Ui.Background, Child = new Rectangle { Fill = picture }, Opacity = picture is null ? 0 : 1, RenderTransformOrigin = new Point(0.5, 0.5) };
        _app = Pane(null);
        var window = new Grid();
        if (tile is { } t) window.Children.Add(Pane(new ImageBrush(t.Image) { Stretch = Stretch.UniformToFill }));
        else _splash.Children.Add(fill);
        foreach (var e in new UIElement[] { dark, mark }) (tile is null ? _splash : window).Children.Add(e);
        window.Children.Add(_app);
        _splash.Children.Add(window);
        _splash.Visibility = Visibility.Visible;
        if (fromCard)
        {
            var r = tile?.Area ?? card.TransformToAncestor(this).TransformBounds(new Rect(0, 0, CardWidth, CardHeight));
            var m = tile is null ? card.MarkCentre(this) : new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            // The app keeps its proportions, so the growing card is a window onto the middle of it.
            var (near, aside, edge) = (new ScaleTransform(), new TranslateTransform(), new RectangleGeometry());
            var least = Math.Max(r.Width / ActualWidth, r.Height / ActualHeight);
            foreach (Border pane in window.Children.OfType<Border>()) pane.RenderTransform = new TransformGroup { Children = { near, aside } };
            window.Clip = edge;
            Move(near, ScaleTransform.ScaleXProperty, 1, 380, from: least);
            Move(near, ScaleTransform.ScaleYProperty, 1, 380, from: least);
            Move(aside, TranslateTransform.XProperty, 0, 380, from: r.X + r.Width / 2 - ActualWidth / 2);
            Move(aside, TranslateTransform.YProperty, 0, 380, from: r.Y + r.Height / 2 - ActualHeight / 2);
            edge.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(r, new Rect(0, 0, ActualWidth, ActualHeight), TimeSpan.FromMilliseconds(380)) { EasingFunction = Out });
            var (size, slide) = (new ScaleTransform(), new TranslateTransform());
            fill.RenderTransform = new TransformGroup { Children = { size, slide } };
            Move(size, ScaleTransform.ScaleXProperty, 1, 380, from: r.Width / ActualWidth);
            Move(size, ScaleTransform.ScaleYProperty, 1, 380, from: r.Height / ActualHeight);
            Move(slide, TranslateTransform.XProperty, 0, 380, from: r.X);
            Move(slide, TranslateTransform.YProperty, 0, 380, from: r.Y);
            var (grow, go) = (new ScaleTransform(), new TranslateTransform());
            mark.RenderTransformOrigin = new Point(0.5, 0.5);
            mark.RenderTransform = new TransformGroup { Children = { grow, go } };
            Move(grow, ScaleTransform.ScaleXProperty, 1, 460, from: MarkHeight / SplashMark);
            Move(grow, ScaleTransform.ScaleYProperty, 1, 460, from: MarkHeight / SplashMark);
            Move(go, TranslateTransform.XProperty, 0, 460, from: m.X - ActualWidth / 2);
            Move(go, TranslateTransform.YProperty, 0, 460, from: m.Y - ActualHeight / 2);
        }
        Move(dark, OpacityProperty, tile is null ? 1 : 0.55, 420, fromCard ? 240 : 0, from: 0);
        Drift(false);
        _breathing = Endless(mark, OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(900))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Swing, BeginTime = TimeSpan.FromMilliseconds(900),
        });
        await Task.Delay(fromCard ? 470 : 60);
    }
    private Task _growing = Task.CompletedTask;
#if DEBUG
    private DateTime _covered;
    internal string Timing { get; private set; } = "";
#endif
    private Border? _app;
    private Action? _breathing;

    /// <summary>Fades a picture of the app in over the card, wherever its movement is. Done when the picture fills the screen.</summary>
    public async Task FadeIn(Brush picture)
    {
        if (_app is not { } app) return;
        ((Rectangle)app.Child).Fill = picture;
#if DEBUG
        Timing = $"app fades in {(DateTime.UtcNow - _covered).TotalMilliseconds:0} ms after the choice";
#endif
        Move(app, OpacityProperty, 1, 280, from: 0);
        await Task.WhenAll(_growing, Task.Delay(300));
    }

    private void EndSplash()
    {
        _breathing?.Invoke();
        _breathing = null;
        _splash.Children.Clear();
        _app = null;
        _splash.Visibility = Visibility.Collapsed;
    }

    // ---- Plex ----

    /// <summary>Plex is ready, so there may be something to go on watching.</summary>
    public void PlexConnected()
    {
        (_plexNote, _plexResume, _recommended, _chosen) = (null, [], [], default);
        NewBoard(_shell.Images);
        Reload();
        Paint(0);
    }

    private void NewBoard(ImageLoader images)
    {
        _rowBox.Children.Clear();
        _board = new TileBoard(images, false);
        _board.Clicked += () => Focus(Area.Rows, 0);
        _board.Activated += item =>
        {
            if (item.Web is { } web) _openWeb(web);
            else if (_resume.Contains(item)) _shell.Play(item);
            else Details.Open(_shell, item);
        };
        Canvas.SetTop(_board, RowsTop);
        _rowBox.Children.Add(_board);
        ShowRows(_board);
    }

    /// <summary>Plex cannot be used yet. The note says why, under its name.</summary>
    public void PlexUnavailable(string note)
    {
        _loadTurn++;
        (_plexNote, _plexResume, _recommended) = (note, [], []);
        if (_area == Area.Rows) (_area, _index) = (Area.Apps, 0);
        NewBoard(ImageLoader.Web); // The other services do not need Plex.
    }

    public async void Reload()
    {
        if (_board is not { } board || !IsVisible) return;
        var turn = ++_loadTurn;
        ShowRows(board);
        if (_plexNote is not null) return;
        try
        {
            var hubs = await _shell.Server.GetHomeAsync();
            if (turn != _loadTurn || _board != board) return;
            _plexResume = hubs.Where(h => h.IsResume).SelectMany(h => h.Metadata!).Where(i => i.IsPlayable).DistinctBy(i => i.RatingKey).ToList();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; } // Keep what was there.
        ShowRows(board);
        if (DateTime.UtcNow - _chosen < ChooseAgain) return;
        try
        {
            var chosen = await _shell.Server.GetRecommendedAsync(16, DateOnly.FromDateTime(DateTime.Now).DayNumber);
            if (turn != _loadTurn || _board != board) return;
            (_recommended, _chosen) = (chosen, DateTime.UtcNow);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        ShowRows(board);
    }

    private void ShowRows(TileBoard board)
    {
        var resume = _resume = WebShelf.Merge(_plexResume, _shelf.Places);
        var recommended = _recommended.Where(i => resume.All(r => r.RatingKey != i.RatingKey && r.GrandparentRatingKey != i.RatingKey)).ToList();
        var (selected, row, column) = (board.Selected, board.Row, board.Column);
        var rows = new List<BoardRow>();
        if (resume.Count > 0) rows.Add(new("Continue watching", TileShape.Wide, resume.Count, i => resume[i]));
        if (recommended.Count > 0) rows.Add(new("Recommended for you", TileShape.Story, recommended.Count, i => recommended[i]));
        // Stay on the same title when a row comes or goes above it.
        if (selected is not null)
        {
            var list = recommended.Contains(selected) ? recommended : resume;
            var at = list.FindIndex(i => i.RatingKey == selected.RatingKey);
            if (at >= 0) (row, column) = (list == recommended ? rows.Count - 1 : 0, at);
        }
        board.SetRows(rows, row, column);
        if (rows.Count == 0 && _area == Area.Rows) (_area, _index) = (Area.Apps, 0);
        PlaceRow();
        Settle();
        Paint(0);
    }

    /// <summary>The apps sit nearer the middle while there is nothing under them.</summary>
    private void Settle() => Move(_middleMove, TranslateTransform.YProperty, _board is { IsEmpty: false } ? 0 : AloneDrop, 500);

    /// <summary>Lines the rows up with the apps. They run on to the edge of the screen.</summary>
    private void PlaceRow()
    {
        if (_board is null) return;
        _board.Inset = Side + Math.Max(0, (ActualWidth - PageWidth) / 2);
        (_board.Width, _board.Height) = (ActualWidth, _board.FullHeight);
    }

    // ---- Highlight ----

    private void Focus(Area area, int index)
    {
        var from = _index;
        _area = area;
        if (area == Area.Apps) _index = index;
        Paint(Math.Sign(_index - from));
    }

    private void Paint(int direction)
    {
        for (var i = 0; i < _cards.Count; i++) _cards[i].SetFocus(_area == Area.Apps && i == _index);
        _topChips.Active = _area == Area.Top;
        if (_board is not null) _board.Active = _area == Area.Rows;
        // Scrolls far enough to show all of the highlighted row. The words at the top make room for it.
        var down = _area == Area.Rows && _board is { } rows && ActualHeight > 0 ? Math.Max(0, RowsTop + rows.BottomOfRow + 8 - ActualHeight) : 0;
        Move(_pageMove, TranslateTransform.YProperty, -down, 420);
        Move(_heroFade, OpacityProperty, down > 0 ? 0 : 1, 260);

        var item = _area == Area.Rows ? _board?.Selected : null;
        var look = _area != Area.Rows ? AppLook.All[_index] : AppLook.All.First(l => l.App?.Id == item?.Web?.App);
        var (title, subtitle) = item is null ? (look.Name, look.App is null && _plexNote is { } note ? note : look.Tagline)
            : (item.DisplayTitle, string.Join("   ·   ", new[] { item.DisplaySubtitle, TimeLeft(item) }.Where(t => t.Length > 0)));
        if (title != _title.Text || subtitle != _subtitle.Text)
        {
            (_title.Text, _subtitle.Text) = (title, subtitle);
            Move(_hero, OpacityProperty, 1, 320, from: 0);
            Move(_heroMove, TranslateTransform.XProperty, 0, 380, from: 36 * direction);
        }
        Color[] colours = [look.Bright, look.Second, look.Deep];
        for (var i = 0; i < _blobs.Count; i++) Tint(_blobs[i].Brush, colours[i], _blobs[i].Alpha);
        Move(_parallax, TranslateTransform.XProperty, (2 - _index) * 60, 900);
        ShowArt(item ?? (look.App is null && _area == Area.Apps ? _plexResume.FirstOrDefault() : null));
    }

    private static string TimeLeft(PlexItem i) => i.ViewOffset > 0 && i.Duration > i.ViewOffset ? Ui.Duration(i.Duration - i.ViewOffset) + " left" : "";

    /// <summary>Waits a moment first, so running along a row does not load artwork for every title passed.</summary>
    private async void ShowArt(PlexItem? item)
    {
        var art = item?.Art ?? item?.Thumb;
        var turn = ++_artTurn;
        if (art == _artShown) return;
        BitmapSource? image = null;
        if (art is not null)
        {
            await Task.Delay(180);
            if (turn != _artTurn) return;
            var (from, key) = ImageLoader.For(item!, art, 1920, 1080, _shell.Images);
            image = await from.LoadAsync(key, 1920, CancellationToken.None);
            if (turn != _artTurn) return;
        }
        _artShown = image is null ? null : art;
        Move(_art[_artFront], OpacityProperty, 0, 700);
        if (image is null) return;
        _artFront = 1 - _artFront;
        var next = _art[_artFront];
        next.Source = image;
        Move(next, OpacityProperty, 0.5, 900);
        if (!Rich) return;
        var zoom = (ScaleTransform)next.RenderTransform;
        // At most 2 pixels a step even on a wide 4K screen, so a faster screen has nothing to gain from more.
        Move(zoom, ScaleTransform.ScaleXProperty, 1, 6000, from: 1.08, rate: 60);
        Move(zoom, ScaleTransform.ScaleYProperty, 1, 6000, from: 1.08, rate: 60);
    }

    private static Image NewArt() => new()
    {
        Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0, RenderTransform = new ScaleTransform(), RenderTransformOrigin = new Point(0.5, 0.5), IsHitTestVisible = false,
    };

    private void Open() => _open(_cards[_index].Look.App);

    // ---- Settings and messages, over the page ----

    public void OpenSettings() => OpenPage("Settings", new SettingsScreen(_shell));
    public void OpenSettings(string section) => OpenPage("Settings", new SettingsScreen(_shell).At(section));
    /// <summary>The settings or a message, while they lie over the page.</summary>
    public Screen? Sheet => _sheet;

    private void OpenPage(string name, Screen settings)
    {
        var title = Ui.Label(name, 50, bold: true).Margin(Side, 54, 0, 10);
        settings.SetActive(true);
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        SetRow(settings, 1);
        page.Children.Add(title);
        page.Children.Add(settings);
        OpenSheet(settings, page);
        settings.OnShown();
    }

    /// <summary>Leaves a way to update at the top of the page, for whoever chose to do it later.</summary>
    public void OfferUpdate(Action update)
    {
        if (_update is not null) return;
        _update = update;
        BuildChips();
        Move(_topChips.Children[^1], OpacityProperty, 1, 600, from: 0);
    }
    private Action? _update;
    private bool _discover;

    /// <summary>Discover is there only while VibeCast is connected to the request bot.</summary>
    public void ShowDiscover(bool on)
    {
        if (_discover == on) return;
        _discover = on;
        BuildChips();
    }

    private void BuildChips()
    {
        var at = _topChips.Children.Count > 0 ? ((Chip)_topChips.Children[_topChips.Index]).Label : null;
        _topChips.Clear();
        _topChips.Add("Search", () => _shell.Open(new SearchScreen(_shell, true)), 22);
        if (_discover) _topChips.Add("Discover", () => _shell.Open(new DiscoverScreen(_shell)), 22);
        _topChips.Add("Settings", OpenSettings, 22);
        if (_update is not null) _topChips.Add("Update now", _update, 22).Current = true;
        _topChips.Focus(Math.Max(0, _topChips.Children.Cast<Chip>().ToList().FindIndex(c => c.Label == at)));
    }

    public void ShowMessage(string title, string detail)
    {
        var message = new MessageScreen(title, detail, ("OK", CloseSheet));
        OpenSheet(message, message);
    }

    private async void OpenSheet(Screen screen, UIElement content)
    {
        CloseSheet();
        _sheet = screen;
        _sheetBox.Background = Ui.Background; // Solid, so that the words on the page never mix with those over it.
        _sheetBox.Children.Add(content);
        _sheetBox.Visibility = Visibility.Visible;
        var up = new TranslateTransform();
        content.RenderTransform = up;
        Move(up, TranslateTransform.YProperty, 0, 320, from: 70);
        Move(_sheetBox, OpacityProperty, 1, 240, from: 0);
        Drift(false);
        await Task.Delay(260);
        if (_sheet != screen) return;
        foreach (var a in _art) // Covered by now, so the slow zoom may as well be over.
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) ((ScaleTransform)a.RenderTransform).BeginAnimation(p, null);
    }

    private void CloseSheet()
    {
        if (_sheet is null) return;
        _sheet.Close();
        _sheet = null;
        _sheetBox.Children.Clear();
        _sheetBox.Visibility = Visibility.Collapsed;
        Touch();
    }

    // ---- Remote and mouse ----

    /// <summary>Returns false when the key was not used.</summary>
    public bool OnNav(Nav key)
    {
        Touch();
        if (_sheet is { } sheet)
        {
            if (sheet.OnNav(key)) return true;
            if (key == Nav.Back) CloseSheet();
            return key != Nav.Menu;
        }
        switch (_area)
        {
            case Area.Top:
                if (key is Nav.Down or Nav.Back) { Focus(Area.Apps, _index); Sounds.Play(Cue.Move); return true; }
                return _topChips.OnNav(key);
            case Area.Rows:
                if (key == Nav.Back || (key == Nav.Up && _board?.Row == 0)) { Focus(Area.Apps, _index); Sounds.Play(Cue.Move); return true; }
                if (_board?.OnNav(key) != true) return false;
                if (IsVisible && !Covering) Paint(key == Nav.Left ? -1 : 1);
                return true;
        }
        switch (key)
        {
            case Nav.Left: if (_index > 0) { Focus(Area.Apps, _index - 1); Sounds.Play(Cue.Move); } return true;
            case Nav.Right: if (_index < _cards.Count - 1) { Focus(Area.Apps, _index + 1); Sounds.Play(Cue.Move); } return true;
            case Nav.Up: Focus(Area.Top, 0); Sounds.Play(Cue.Move); return true;
            case Nav.Down: if (_board is { IsEmpty: false }) { Focus(Area.Rows, 0); Sounds.Play(Cue.Move); } return true;
            case Nav.Select: Open(); return true;
            default: return false;
        }
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        // Windows also reports movement when something slides under a pointer that is lying still.
        var p = e.GetPosition(this);
        _moved = _mouse.X >= 0 && (p - _mouse).Length > 1;
        _mouse = p;
        if (_moved) Touch();
    }

    private void Touch()
    {
        _touched = DateTime.UtcNow;
        if (IsVisible && !Covering && _sheet is null) Drift(true);
    }

    // ---- Movement ----

    private void Tick()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToShortTimeString();
        _date.Text = $"{now:dddd}, {now:M}";
        Drift(!Covering && _sheet is null && DateTime.UtcNow - _touched < IdleAfter && Window.GetWindow(this)?.WindowState != WindowState.Minimized);
    }

    /// <summary>
    /// Whether movement that is only there for its looks is worth it. Not without a graphics card, where the processor would draw the whole screen each time,
    /// and not when Windows asks for less movement, as it does over remote desktop.
    /// </summary>
    private static bool Rich =>
#if DEBUG
        Dev.Motion ||
#endif
        (SystemParameters.ClientAreaAnimation && RenderCapability.Tier >> 16 > 0);

    /// <summary>
    /// Starts an animation without an end, and returns what stops it. Replacing or hiding it is not enough:
    /// its clock would keep the window busy until the memory is cleaned up.
    /// </summary>
    private static Action Endless(IAnimatable target, DependencyProperty property, AnimationTimeline a)
    {
        var clock = a.CreateClock();
        target.ApplyAnimationClock(property, clock);
        return () =>
        {
            clock.Controller!.Remove();
            target.ApplyAnimationClock(property, null);
        };
    }
    private readonly Dictionary<(TranslateTransform, DependencyProperty), Action> _stops = [];

    private void Drift(bool on)
    {
        on &= Rich;
        if (_drifting == on) return;
        _drifting = on;
        foreach (var (move, property, by, seconds) in _drift)
        {
            // Taken away rather than paused, because even a paused animation keeps the processor busy.
            var at = move.GetValue(property);
            if (_stops.Remove((move, property), out var stop)) stop();
            move.SetValue(property, at);
            if (!on) continue;
            var a = new DoubleAnimation(-by, by, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Swing, BeginTime = -_drifted.Elapsed, // Goes on from where it stopped.
            };
            Timeline.SetDesiredFrameRate(a, 15); // So slow and soft that a step changes no pixel by more than about one shade.
            _stops[(move, property)] = Endless(move, property, a);
        }
        if (on) _drifted.Start(); else _drifted.Stop();
    }

    private void Blob(double size, byte alpha, double left, double top, double dx, double dy, int seconds)
    {
        var brush = new RadialGradientBrush { GradientStops = { new(Colors.Transparent, 0), new(Colors.Transparent, 0.45), new(Colors.Transparent, 1) } };
        var move = new TranslateTransform(-dx, -dy);
        _glow.Children.Add(new Ellipse { Width = size, Height = size, Fill = brush, RenderTransform = move, Tag = new Point(left, top), IsHitTestVisible = false });
        _blobs.Add((brush, alpha));
        _drift.Add((move, TranslateTransform.XProperty, dx, seconds));
        _drift.Add((move, TranslateTransform.YProperty, dy, seconds * 0.7));
    }

    private void PlaceBlobs()
    {
        foreach (Ellipse e in _glow.Children)
        {
            var at = (Point)e.Tag;
            Canvas.SetLeft(e, at.X * ActualWidth);
            Canvas.SetTop(e, at.Y * ActualHeight);
        }
    }

    private static void Tint(RadialGradientBrush brush, Color c, byte alpha)
    {
        byte[] alphas = [alpha, (byte)(alpha * 0.4), 0];
        for (var i = 0; i < 3; i++)
            brush.GradientStops[i].BeginAnimation(GradientStop.ColorProperty,
                new ColorAnimation(Color.FromArgb(alphas[i], c.R, c.G, c.B), TimeSpan.FromMilliseconds(800)) { EasingFunction = Out });
    }

    /// <summary>A trace of noise. Without it, wide dark gradients show steps on a TV.</summary>
    private static ImageBrush Grain()
    {
        const int n = 128;
        var random = new Random(7);
        var pixels = new uint[n * n];
        for (var i = 0; i < pixels.Length; i++)
        {
            var a = (uint)random.Next(0, 9);
            pixels[i] = random.Next(2) == 0 ? a << 24 : (a << 24) | (a << 16) | (a << 8) | a;
        }
        var b = new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Pbgra32, null, pixels, n * 4))
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, n, n), ViewportUnits = BrushMappingMode.Absolute,
        };
        b.Freeze();
        return b;
    }

    internal static void Move(IAnimatable target, DependencyProperty property, double to, int ms, int delay = 0, double? from = null, IEasingFunction? ease = null, int? rate = null)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        if (rate is not null) Timeline.SetDesiredFrameRate(a, rate);
        if (from is { } start)
        {
            // The start value holds until the movement begins.
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        }
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), ease ?? Out));
        target.BeginAnimation(property, a, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>One app. Lights up, grows and catches the light when highlighted.</summary>
    private sealed class Card : Grid
    {
        private readonly ScaleTransform _scale = new(), _markScale = new();
        private readonly TranslateTransform _lift = new(), _rise = new(), _sheenMove = new(-320, 0);
        private readonly Rectangle _halo, _dim;
        private readonly Border _ring;
        private readonly Viewbox _mark;
        private bool _on;
        public AppLook Look { get; }

        public Card(AppLook look)
        {
            Look = look;
            (Width, Height) = (CardWidth, CardHeight);
            Cursor = Cursors.Hand;
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = new TransformGroup { Children = { _scale, _lift, _rise } };

            var (r, g, b) = (look.Bright.R, look.Bright.G, look.Bright.B);
            var light = new RadialGradientBrush(Color.FromArgb(0xC0, r, g, b), Color.FromArgb(0, r, g, b));
            light.Freeze();
            _halo = new Rectangle { Fill = light, Margin = new Thickness(-110, -90, -110, -110), Opacity = 0, IsHitTestVisible = false };

            var round = new RectangleGeometry(new Rect(0, 0, CardWidth, CardHeight), 22, 22);
            round.Freeze();
            var shine = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                GradientStops = { new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(0x58, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 1) },
            };
            shine.Freeze();
            var sheen = new Rectangle
            {
                Width = 190, Height = CardHeight, Fill = shine, IsHitTestVisible = false,
                RenderTransform = new TransformGroup { Children = { new SkewTransform(-18, 0), _sheenMove } },
            };
            _mark = look.Mark(MarkHeight);
            _mark.RenderTransformOrigin = new Point(0.5, 0.5);
            _mark.RenderTransform = _markScale;
            var name = Ui.Label(look.Name, 27, bold: true).Margin(0, 16, 0, 0);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var face = Ui.Stack(_mark, name);
            face.VerticalAlignment = VerticalAlignment.Center;
            _dim = new Rectangle { Fill = Brushes.Black, Opacity = 0.34 };
            var body = new Grid { Clip = round, Children = { new Rectangle { Fill = look.Fill() }, face, new Canvas { Children = { sheen } }, _dim } };
            _ring = new Border
            {
                BorderBrush = Brushes.White, BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(29),
                Margin = new Thickness(-8), Opacity = 0, IsHitTestVisible = false,
            };
            Children.Add(_halo);
            Children.Add(body);
            Children.Add(_ring);
        }

        public Point MarkCentre(Visual within) => _mark.TransformToAncestor((Visual)within).Transform(new Point(MarkHeight / 2, MarkHeight / 2));

        public void SetFocus(bool on)
        {
            if (_on == on) return;
            _on = on;
            SetZIndex(this, on ? 1 : 0);
            var ease = on ? Spring : Out;
            var ms = on ? 360 : 240;
            Move(_scale, ScaleTransform.ScaleXProperty, on ? 1.1 : 1, ms, ease: ease);
            Move(_scale, ScaleTransform.ScaleYProperty, on ? 1.1 : 1, ms, ease: ease);
            Move(_lift, TranslateTransform.YProperty, on ? -8 : 0, ms, ease: ease);
            Move(_markScale, ScaleTransform.ScaleXProperty, on ? 1.12 : 1, ms + 120, ease: ease);
            Move(_markScale, ScaleTransform.ScaleYProperty, on ? 1.12 : 1, ms + 120, ease: ease);
            Move(_halo, OpacityProperty, on ? 0.75 : 0, 300);
            Move(_dim, OpacityProperty, on ? 0 : 0.34, 220);
            Move(_ring, OpacityProperty, on ? 1 : 0, 160);
            if (on) Move(_sheenMove, TranslateTransform.XProperty, CardWidth + 120, 900, 120, from: -320);
        }

        public void Rise(int delay)
        {
            Move(this, OpacityProperty, 1, 420, delay, from: 0);
            Move(_rise, TranslateTransform.YProperty, 0, 620, delay, from: 90);
        }
    }
}
