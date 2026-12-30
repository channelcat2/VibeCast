using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The full details of titles, kept for a while. Lists only carry the short version.</summary>
public sealed class Titles(PlexServer server)
{
    private readonly Dictionary<string, (DateTime At, Task<PlexItem?> Item)> _known = [];

    public Task<PlexItem?> Get(string key)
    {
        if (_known.TryGetValue(key, out var k) && !k.Item.IsFaulted && !k.Item.IsCanceled && DateTime.UtcNow - k.At < TimeSpan.FromMinutes(10)) return k.Item;
        if (_known.Count > 300) _known.Clear();
        var item = server.GetItemAsync(key);
        _known[key] = (DateTime.UtcNow, item);
        return item;
    }

    /// <summary>Something about it changed, such as the chosen subtitles.</summary>
    public void Forget(string key) => _known.Remove(key);
}

/// <summary>Shows the title in focus: its artwork behind the page, its description, and after a moment a silent preview.</summary>
public sealed class Showcase : Canvas
{
    public const double WordsHeight = 286;
    private const double ArtWidth = 1560, ArtHeight = ArtWidth * 9 / 16, ArtLevel = 0.82;

    private readonly IShell _shell;
    private readonly Image[] _art = [NewArt(), NewArt()];
    private readonly Grid _box;
    private readonly Lettering _title;
    private readonly bool _letters;
    private readonly TextBlock _meta, _summary;
    private readonly WrapPanel _badges = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly StackPanel _words;
    private readonly ScaleTransform _settle = new();
    private readonly FrameworkElement _right = Shade(new(1, 0), new(0.7, 0)); // On a wide screen the picture ends in the middle of it.
    private readonly double _level;
    private readonly System.Windows.Shapes.Rectangle? _picture; // The title's picture over the words, where they stand beside a grid. Previews play in it.
    private readonly ImageBrush? _print;
    private int _turn, _front, _finding;
    private string? _shown, _artShown;
    private (bool, string) _rated; // How ratings were to be shown when the words were written.

    /// <param name="top">Where the words start.</param>
    /// <param name="words">False for a page that has its own description.</param>
    /// <param name="underBar">The bar is above the page, and the artwork reaches up behind it to the top of the window.</param>
    /// <param name="letters">Shows the title in its own lettering.</param>
    /// <param name="aside">The words stand in a column at the right, for a page that is a grid.</param>
    public Showcase(IShell shell, double top, bool words = true, bool underBar = false, bool letters = true, bool aside = false)
    {
        _shell = shell;
        IsHitTestVisible = false;
        // Shades in the page's own colour, rather than a transparency mask, which would cost a second pass over the screen.
        _box = new Grid { Width = ArtWidth, Height = ArtHeight, ClipToBounds = true,
            Children = { new Grid { Children = { _art[0], _art[1] }, RenderTransform = _settle, RenderTransformOrigin = new Point(0.7, 0.3) }, Shade(new(0, 0), new(0.85, 0), true), Shade(new(0, 1), new(0, 0.2), true), _right } };
        if (underBar) _box.Children.Add(new System.Windows.Shapes.Rectangle { Fill = UnderBar, Height = 200, VerticalAlignment = VerticalAlignment.Top }); // The names of the tabs lie over it.
        Children.Add(_box);
        _letters = letters;
        _level = aside ? 0.5 : ArtLevel;
        _title = aside ? new Lettering(AsideWidth, 78, 38) : new Lettering(1060, letters ? 96 : 58, 46);
        _meta = Ui.Label("", 22, Soft).Margin(0, letters ? 10 : 6, 0, 0);
        if (!aside) _meta.TextWrapping = TextWrapping.NoWrap;
        _summary = Ui.Label("", 22).Margin(0, 14, 0, 0);
        _summary.MaxHeight = aside ? 300 : 90;
        _words = Ui.Stack(_title, _meta, _badges, _summary);
        _words.MaxWidth = 1060;
        if (aside)
        {
            _picture = new() { Width = AsideWidth, Height = AsideWidth * 9 / 16, RadiusX = 10, RadiusY = 10, Fill = _print = new ImageBrush { Stretch = Stretch.UniformToFill }, Margin = new Thickness(0, 0, 0, 8) };
            _words.Children.Insert(0, _picture);
            _words.Width = AsideWidth;
            _title.Margin = new Thickness(0, 2, 0, 0);
            SetRight(_words, 70);
        }
        else SetLeft(_words, 70);
        SetTop(_words, top);
        if (words) Children.Add(_words);
        _right.Visibility = Visibility.Collapsed;
        SetRight(_box, 0);
        SetTop(_box, underBar ? -112 : 0);
    }

    public const double AsideWidth = 432;
    private static readonly Brush UnderBar = MakeUnderBar();
    private static Brush MakeUnderBar()
    {
        var page = ((SolidColorBrush)Ui.Background).Color;
        var b = new LinearGradientBrush(Color.FromArgb(0xB0, page.R, page.G, page.B), Color.FromArgb(0, page.R, page.G, page.B), 90);
        b.Freeze();
        return b;
    }

    internal FrameworkElement Words => _words;
    /// <summary>Where the picture over the words is, in units of the window. Null while there is none to be seen.</summary>
    internal Rect? PicturePlace() => _picture is null ? null : TitleMenus.InWindow(_picture, new Rect(0, 0, _picture.Width, _picture.Height));

    /// <summary>The page of another tab gives its artwork to this one, so that it changes over and is never gone in between. That page keeps none, and with it nothing on the graphics card.</summary>
    internal void TakeOver(Showcase before)
    {
        var (front, back) = (_art[_front], _art[1 - _front]);
        foreach (var i in _art) i.BeginAnimation(OpacityProperty, null);
        (back.Source, back.Opacity) = (null, 0);
        (front.Source, front.Opacity) = (before._art[before._front].Source, before._level);
        Ui.Animate(front, OpacityProperty, _level, 300, before._level);
        (_artShown, _shown) = (before._artShown, null);
        before._turn++;
        foreach (var i in before._art) i.Source = null;
        (before._artShown, before._shown) = (null, null);
    }

    private static Image NewArt() => new() { Stretch = Stretch.UniformToFill, Opacity = 0 };

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Middle.BesideProperty) _right.Visibility = (double)e.NewValue > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Between the colours for text and for details: words that lie over a picture.</summary>
    internal static readonly Brush Soft = Frozen(0xFFCDD2DA), Glassy = Frozen(0x30FFFFFF);
    private static Brush Frozen(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    /// <summary>The artwork behind the page, and where it is in the window.</summary>
    public (Rect Area, ImageSource? Image)? Art => TitleMenus.InWindow(_box, new Rect(0, 0, ArtWidth, ArtHeight)) is { } r ? (r, _art[_front].Source) : null;
    /// <summary>For checks.</summary>
    internal bool Lettered => _title.Drawn;

    /// <param name="eased">Stays dark for longer where words are, and ends without an edge.</param>
    private static FrameworkElement Shade(Point from, Point to, bool eased = false)
    {
        var page = ((SolidColorBrush)Ui.Background).Color;
        var b = new LinearGradientBrush(page, Color.FromArgb(0, page.R, page.G, page.B), from, to);
        if (eased)
            foreach (var (at, alpha) in new[] { (0.2, 0.93), (0.45, 0.68), (0.65, 0.4), (0.85, 0.12) })
                b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * 255), page.R, page.G, page.B), at));
        b.Freeze();
        return new System.Windows.Shapes.Rectangle { Fill = b, Margin = new Thickness(-1) };
    }

    /// <summary>The first line of a narrow column: what kind of thing it is. What it is about comes below.</summary>
    private static string Short(PlexItem i) =>
        string.Join("   ·   ", new[] { i.Year?.ToString() ?? "", i.LeafCount is > 0 ? $"{i.LeafCount} episodes" : i.Duration > 0 ? Ui.Duration(i.Duration) : "", i.ContentRating ?? "" }.Where(t => t.Length > 0));

    /// <summary>Writes the line below the name of a title on its own page: what it is, and how everybody rates it.</summary>
    public static void Say(TextBlock line, PlexItem i, IShell shell) => RatingMarks.Say(line, Meta(i), shell.Settings.Shown(i.Scores));

    /// <param name="named">The series is named beside it already.</param>
    internal static string Meta(PlexItem i, bool named = false) => string.Join("   ·   ", new[]
    {
        i.Type is "episode" or Upcoming.Type && named ? $"Season {i.ParentIndex}, episode {i.Index}" : i.Type == "episode" ? i.GrandparentTitle is null ? "" : $"{i.GrandparentTitle}, season {i.ParentIndex} episode {i.Index}" : i.Type == "season" ? i.Title : i.Year?.ToString() ?? "",
        i.Comes is { } day ? Upcoming.Words(day, DateOnly.FromDateTime(DateTime.Today)) : i.LeafCount is > 0 ? $"{i.LeafCount} episodes" : i.Duration > 0 ? Ui.Duration(i.Duration) : "", i.ContentRating ?? "", string.Join(", ", i.Genres.Take(3)),
    }.Where(t => t.Length > 0));

    private const int LookMs = 300; // Not for every title that is passed along a row.

    /// <summary>Follows the focus. <paramref name="preview"/> says where a preview may play, in units of the window. Null shows none.</summary>
    /// <param name="bar">The bar of the title in that place, which stays in sight over the preview.</param>
    public async void Show(PlexItem? item, Func<Rect?>? preview, Func<Rect?>? bar = null)
    {
        var turn = ++_turn;
        _shell.Preview.Stop();
        if (item is null) return;
        if (item.RatingKey != _shown)
        {
            if (_shown is not null) await Task.Delay(110); // Running along a row costs nothing here.
            if (turn != _turn) return;
            _shown = item.RatingKey;
            Head(item);
            _badges.Children.Clear();
            _summary.Text = "";
            Ui.Animate(_meta, OpacityProperty, 1, 260, 0);
            ShowArt(item, item.Art ?? item.Thumb);
        }
        if (item.Found is not null || item.Catalog is not null || item.Web is not null || item.Comes is not null || item.Type is "playlist" or "collection")
        {
            // All there is to know came with it, and there is no file to preview.
            var about = item.Found?.Overview ?? item.Summary ?? item.Tagline ?? "";
            if (_summary.Text != about) { _summary.Text = about; Ui.Animate(_summary, OpacityProperty, 1, 260, 0); }
            return;
        }
        if (!IsVisible) return; // Loaded behind another page. Shown again when this one comes back.
        PlexItem? full;
        try { full = await _shell.Titles.Get(item.RatingKey); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        if (turn != _turn || full is null) return;
        if (_rated != Rated) Head(full); // Changed in the settings since.
        if (_summary.Text != (full.Summary ?? ""))
        {
            Head(full);
            _summary.Text = full.Summary ?? "";
            _badges.Children.Clear();
            foreach (var b in MediaChoice.Best(full)?.Badges() ?? []) _badges.Children.Add(Ui.Badge(b, 16));
            Ui.Animate(_summary, OpacityProperty, 1, 260, 0);
            Ui.Animate(_badges, OpacityProperty, 1, 260, 0);
        }
        if (preview is not null) _shell.Preview.Start(full, item.ViewOffset, preview, bar);
        await Task.Delay(LookMs);
        if (turn == _turn && IsVisible) _shell.LookAhead(full);
    }

    /// <summary>An episode under the lettering of its series says its own name in the line below.</summary>
    private void Head(PlexItem item)
    {
        _rated = Rated;
        _finding++;
        var logo = _letters ? item.Logo : null;
        _title.Visibility = !_letters && item.Type == "show" ? Visibility.Collapsed : Visibility.Visible; // The page has its name above.
        _title.Show(_shell, item.Type != "episode" ? item.DisplayTitle : logo is null ? item.Title : item.GrandparentTitle ?? item.Title, logo);
        // The name is lettering here, as wide as it is, so the rating stands in the line below it. An episode is named there too, and what rates its series would mislead.
        var known = item.Type == "episode" ? default : RatingMarks.One(item);
        Write(known.Score);
        if (known.Later) Find();

        void Write(Score? s)
        {
            Score[] one = s is null ? [] : [s];
            if (_print is not null) RatingMarks.Say(_meta, Short(item), one, string.Join(", ", item.Genres.Take(3)));
            else RatingMarks.Say(_meta, item.Type == "episode" && logo is not null ? $"{item.Title}   ·   {Meta(item, true)}" : Meta(item, !_letters), one, most: _words.MaxWidth);
        }

        async void Find()
        {
            var turn = ++_finding;
            if (await RatingMarks.FindAsync(item) is { } found && turn == _finding && _shown == item.RatingKey) Write(found);
        }
    }

    private (bool, string) Rated => (_shell.Settings.Ratings, _shell.Settings.RatingSource);

    private async void ShowArt(PlexItem item, string? art)
    {
        if (art == _artShown) { if (_print is not null) _print.ImageSource = _art[_front].Source; return; }
        var (from, key) = art is null ? default : ImageLoader.For(item, art, 1920, 1080, _shell.Images);
        if (_artShown is null && art is not null && from.TryGet(key) is { } there)
        {
            // The page before this one showed it too. It stays as it is while everything else changes over it.
            _artShown = art;
            _art[_front].Source = there;
            _art[_front].Opacity = _level;
            if (_print is not null) _print.ImageSource = there;
            return;
        }
        var image = art is null ? null : await from.LoadAsync(key, 1920, CancellationToken.None);
        if (_shown != item.RatingKey) return;
        _artShown = art;
        Ui.Animate(_art[_front], OpacityProperty, 0, 500);
        if (_print is not null) _print.ImageSource = image;
        if (image is null) return;
        _front = 1 - _front;
        _art[_front].Source = image;
        Ui.Animate(_art[_front], OpacityProperty, _level, 600);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_settle, p, 1, 1400, 1.045);
    }
}

/// <summary>Plays a little of a title, small and without sound, over the picture in focus. Plex is not told, so nothing counts as watched.</summary>
public sealed class Preview(MainWindow window, VideoHost host)
{
    private const int WaitMs = 800, PlayMs = 60_000;
    private VlcEngine? _engine;
    private Task _stopping = Task.CompletedTask;
    private Func<Rect?>? _place, _bar;
    private int _turn;
    private bool _playing, _waiting;
    internal bool Playing => _playing;

    /// <param name="full">The title with its files, or a series.</param>
    /// <param name="from">Where the person stopped watching, or 0.</param>
    public async void Start(PlexItem full, long from, Func<Rect?> place, Func<Rect?>? bar)
    {
        Stop();
        var turn = _turn;
        if (window is not { Settings.Previews: true }) return; // tools/Smooth has no window.
        await Task.Delay(WaitMs);
        if (!Wanted()) return;
        try
        {
            if (!full.IsPlayable)
            {
                // A series shows the episode that comes next.
                var episodes = await window.Server.GetEpisodesAsync(full.Type == "season" ? full.ParentRatingKey ?? full.RatingKey : full.RatingKey);
                var next = episodes.FirstOrDefault(e => !e.IsWatched && e.ParentIndex != 0 && (full.Type != "season" || e.ParentIndex == full.Index)) ?? episodes.FirstOrDefault();
                if (next is null || !Wanted()) return;
                full = next;
            }
            if (MediaChoice.Best(full) is not { } choice || choice.Hdr == HdrKind.DolbyVisionOnly) return;
            var engine = await window.Playback.Engine();
            await _stopping;
            await window.Hdr.Settled();
            if (!Wanted()) return;
            var player = engine.Small;
            if (_engine != engine)
            {
                _engine = engine;
                player.TimeChanged += (_, _) => { if (_waiting) window.Dispatcher.BeginInvoke(Reveal); };
            }
            if (from <= 0) from = full.Duration / 8;
            using var media = new LibVLCSharp.Shared.Media(engine.Lib, new Uri(window.Server.FileUrl(choice.Part.Key)));
            media.AddOption(string.Create(System.Globalization.CultureInfo.InvariantCulture, $":start-time={from / 1000.0:0.###}"));
            foreach (var o in new[] { ":no-audio", ":sub-track=999", ":input-fast-seek", ":network-caching=700" }) media.AddOption(o);
            (_place, _bar) = (place, bar);
            player.Hwnd = host.Handle;
#if DEBUG
            Dev.Note("preview opens");
#endif
            _playing = _waiting = true;
            player.CropGeometry = "16:9";
            if (!player.Play(media)) { Stop(); return; }
            await Task.Delay(PlayMs);
            if (turn == _turn) Stop();
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is LibVLCSharp.Shared.VLCException) { if (turn == _turn) Stop(); }

        bool Wanted() => turn == _turn && window.PagesVisible;
    }

    /// <summary>The first picture is there, so the film takes the place of the artwork.</summary>
    private async void Reveal()
    {
        if (!_waiting || !_playing) return;
        _waiting = false;
        var turn = _turn;
        await Task.Delay(Playback.FirstPictureMs);
        if (turn != _turn) return;
        if (!window.PagesVisible || _place?.Invoke() is not { IsEmpty: false } r) { Stop(); return; }
        (host.Width, host.Height) = (Math.Round(r.Width), Math.Round(r.Height));
        host.Margin = new Thickness(Math.Round(r.X), Math.Round(r.Y), 0, 0);
        var dpi = VisualTreeHelper.GetDpi(host).DpiScaleX;
        host.Corner = (int)(10 * window.UiScale * dpi);
        host.Gap = _bar?.Invoke() is { IsEmpty: false } b ? new Rect((b.X - host.Margin.Left) * dpi, (b.Y - host.Margin.Top) * dpi, b.Width * dpi, b.Height * dpi) : Rect.Empty;
        host.Visibility = Visibility.Visible;
    }

    public void Stop()
    {
        _turn++;
        _waiting = false;
        if (_glide is not null) ShowWindow(host.Handle, 0); // Before it is given back, or it would flash.
        host.Visibility = Visibility.Hidden;
        _glide?.Dispose();
        _glide = null;
        if (!_playing || _engine is not { } engine) return;
        _playing = false;
        _stopping = Task.Run(engine.Small.Stop); // Waits for VLC's own threads, so not here.
    }

    private Glide? _glide;
    private Glide.Look _full;

    /// <summary>The preview that is showing grows until it fills the window, and goes on playing there until the film takes over.</summary>
    public bool Lift(nint main, Size view, double dpi, int ms)
    {
        if (!_playing || _waiting || !host.IsVisible) return false;
        _turn++; // Nothing stops it by itself any more.
        host.Corner = 0;
        var at = new Rect(host.Margin.Left * dpi, host.Margin.Top * dpi, host.Width * dpi, host.Height * dpi);
        var full = Zoom.FullArea(view);
        full.Scale(dpi, dpi);
        var from = new Glide.Look(at, at, 10 * window.UiScale * dpi, 1);
        _full = new(full, full, 0, 1);
        _glide = Glide.Take(main, host.Handle, from);
        if (_glide is null) return false;
        _glide.Move(from, _full, ms);
        return true;
    }
    public bool Lifted => _glide is not null;

    /// <summary>The film is there, under the preview, which fades away.</summary>
    public async Task Yield(int ms)
    {
        var turn = _turn;
        _glide?.Fade(1, 0, ms);
        await Task.Delay(ms + 30);
        if (turn == _turn) Stop();
    }

    [System.Runtime.InteropServices.DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);

    internal string Describe() => $"preview visible={host.IsVisible} at {host.Margin.Left:0},{host.Margin.Top:0} {host.Width:0}x{host.Height:0} playing={_playing} time={(_playing ? _engine?.Small.Time : null)}";
}

/// <summary>The picture that grows until it fills the window while a film starts behind it, and shrinks back when the film ends.</summary>
public sealed class Zoom : Grid
{
    public const int GrowMs = 420;
    private readonly Border _black = new() { Background = Brushes.Black };
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private readonly Grid _frame;
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private readonly RectangleGeometry _corners = new();
    private int _turn;

    /// <summary>The roundness of the pictures it grows from.</summary>
    public double Corner { get; set; }

    public Zoom()
    {
        Visibility = Visibility.Collapsed;
        _frame = new Grid
        {
            Clip = _corners, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new TransformGroup { Children = { _scale, _move } }, Children = { _image },
        };
        Children.Add(_black);
        Children.Add(_frame);
        SizeChanged += (_, _) => Fit();
    }

    // As large as a 16:9 film in this window.
    private void Fit()
    {
        var s = Full(new Size(ActualWidth, ActualHeight));
        (_frame.Width, _frame.Height) = (s.Width, s.Height);
        _corners.Rect = new Rect(s);
    }
    private static Size Full(Size view) => view.Width * 9 > view.Height * 16 ? new(view.Height * 16 / 9, view.Height) : new(view.Width, view.Width * 9 / 16);

    public static Rect FullArea(Size view) => new(new Point((view.Width - Full(view).Width) / 2, (view.Height - Full(view).Height) / 2), Full(view));

    private void To(Rect? area, Size view, int ms, Rect? from = null)
    {
        var full = Full(view);
        (double S, double X, double Y) At(Rect? r) => r is not { } a ? (1, 0, 0)
            : (a.Width / full.Width, a.X - (view.Width - full.Width) / 2, a.Y - (view.Height - full.Height) / 2);
        var to = At(area);
        (double S, double X, double Y)? start = from is null ? null : At(from);
        foreach (var p in new[] { RectangleGeometry.RadiusXProperty, RectangleGeometry.RadiusYProperty })
            Ui.Animate(_corners, p, to.S < 1 ? Corner / to.S : 0, ms, start is { S: < 1 } s ? Corner / s.S : 0);
        Ui.Animate(_scale, ScaleTransform.ScaleXProperty, to.S, ms, start?.S);
        Ui.Animate(_scale, ScaleTransform.ScaleYProperty, to.S, ms, start?.S);
        Ui.Animate(_move, TranslateTransform.XProperty, to.X, ms, start?.X);
        Ui.Animate(_move, TranslateTransform.YProperty, to.Y, ms, start?.Y);
    }

    /// <summary>Grows from an area of the window, or fades in without one.</summary>
    public async Task Grow(Rect? from, ImageSource? image, Size view)
    {
        _turn++;
        _image.Source = image;
        Visibility = Visibility.Visible;
        Ui.Animate(_black, OpacityProperty, 1, GrowMs, 0);
        Ui.Animate(_frame, OpacityProperty, 1, from is null ? GrowMs : 1, from is null ? 0 : 1);
        To(null, view, GrowMs, from ?? FullArea(view));
        _image.BeginAnimation(OpacityProperty, null); // Still dimmed from the last film.
        // Steps back a little, so the words over it can be read while the film loads.
        Ui.Animate(_image, OpacityProperty, 0.55, 900, 1, GrowMs);
        await Task.Delay(GrowMs + 20);
    }

    /// <summary>Puts a better picture in place while the film loads.</summary>
    public void Sharpen(ImageSource image) { if (IsVisible) _image.Source = image; }

    /// <summary>Goes back to an area of the window, or fades out without one.</summary>
    /// <param name="soft">Fades on the way.</param>
    /// <param name="dim">How bright it starts. It was dimmed for the words, or there was a film in its place.</param>
    public async Task Shrink(Rect? to, Size view, bool soft = false, double dim = 1)
    {
        var turn = ++_turn;
        Visibility = Visibility.Visible;
        Ui.Animate(_image, OpacityProperty, 1, 200, dim);
        Ui.Animate(_black, OpacityProperty, 0, 320, 1);
        if (to is null) Ui.Animate(_frame, OpacityProperty, 0, 320, 1);
        else
        {
            To(to, view, 360, FullArea(view));
            if (soft) Ui.Animate(_frame, OpacityProperty, 0, 340, 1);
        }
        await Task.Delay(380);
        if (turn == _turn) Clear();
    }

    public void Hide() => Visibility = Visibility.Collapsed;

    public void Clear()
    {
        _turn++;
        Visibility = Visibility.Collapsed;
        _image.Source = null;
    }
}
