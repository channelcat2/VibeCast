using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The upper part of the anime pages: the title in focus as a large picture of a manga. Its wide artwork drifts by, its cover leans in front of that, and
/// what somebody said about it stands in a speech bubble. Everything has the colours of its cover.
/// </summary>
internal sealed class AnimeStage : Grid
{
    /// <summary>How high the artwork is at the left. It ends in a slant.</summary>
    private const double High = 640;
    private const double PanelWide = 432, PanelHigh = 560, BubbleWide = 392;
    private static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(1);

    private readonly TitleColours _colours = new();
    private readonly Grid _wide = new() { ClipToBounds = true }, _band = new() { Height = High, VerticalAlignment = VerticalAlignment.Top };
    private readonly Layer[] _art = [new(), new()];
    private readonly Motes _motes = new();
    private readonly Path _burst = new() { Data = Slants.Burst.Value, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
    private readonly ScaleTransform _burstSize = new();
    private readonly Cover[] _covers = [new(), new()];
    private readonly Canvas _front = new();
    private readonly Grid _bubble = new() { Width = BubbleWide, Opacity = 0, RenderTransformOrigin = new Point(1, 0.4) };
    private readonly ScaleTransform _bubbleSize = new();
    private readonly Path _bubbleShape = new() { Fill = AnimeCard.Fill(0xFFFDFDFD) };
    private readonly TextBlock _said = Ui.Label("", 23, AnimeCard.Fill(0xFF15161C), true, BubbleWide - 56), _by = Ui.Label("", 16, AnimeCard.Fill(0xFF5A5F6B), maxWidth: BubbleWide - 56);
    private readonly TextBlock _why = Ui.Label("", 20, AnimeCard.Fill(0xFF15161C), true), _title = Ui.Label("", 60, bold: true, maxWidth: 830), _facts = Ui.Label("", 22, Showcase.Soft, maxWidth: 830), _next = Ui.Label("", 22, bold: true, maxWidth: 830), _score = Ui.Label("", 22, bold: true);
    private readonly Path _whyBack = new();
    private readonly Grid _whyBox;
    private readonly StackPanel _places = new() { Orientation = Orientation.Horizontal, Height = 34 };
    private readonly StackPanel _words;
    private readonly TranslateTransform _wordsMove = new();
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(130) }, _talk = new(), _idle = new() { Interval = IdleAfter };
    private int _turn, _frontArt, _frontCover, _voice;
    private AnimeTitle? _now;
    private TitlePalette _palette = TitlePalette.Plain;
    private bool _closed;

    public TitleColours Colours => _colours;

    /// <summary>A picture that drifts from side to side.</summary>
    private sealed class Layer : Image
    {
        public readonly TranslateTransform Move = new();
        public Layer()
        {
            (Height, Stretch, Opacity, HorizontalAlignment, RenderTransform) = (High + 20, Stretch.UniformToFill, 0, HorizontalAlignment.Left, Move);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }
    }

    /// <summary>The cover on its slanted panel, with a white edge.</summary>
    private sealed class Cover : Grid
    {
        public readonly ImageBrush Print = new() { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        public readonly TranslateTransform Move = new();
        public readonly RotateTransform Turn = new();
        public Cover()
        {
            (Width, Height, Opacity, RenderTransformOrigin) = (PanelWide, PanelHigh, 0, new Point(0.5, 0.6));
            var shape = Slants.Panel(PanelWide, PanelHigh, 16);
            Children.Add(new Path { Data = shape, Fill = AnimeCard.Fill(0x70000000), RenderTransform = new TranslateTransform(14, 18) });
            Children.Add(new Path { Data = shape, Fill = Print, Stroke = Brushes.White, StrokeThickness = 9, StrokeLineJoin = PenLineJoin.Round });
            RenderTransform = new TransformGroup { Children = { Turn, Move } };
        }
    }

    public AnimeStage()
    {
        IsHitTestVisible = false;
        // The artwork ends in a slant, as panels do.
        void Cut() => _band.Clip = new PathGeometry([new PathFigure(new(0, 0), [new LineSegment(new(_band.ActualWidth, 0), false), new LineSegment(new(_band.ActualWidth, High - 92), false), new LineSegment(new(0, High), false)], true)]);
        _band.SizeChanged += (_, _) => { Cut(); if (_now is not null) foreach (var a in _art) Drift(a); };
        foreach (var a in _art) _band.Children.Add(new Canvas { Children = { a } });
        Rectangle Shade(Point from, Point to, params (double At, double Alpha)[] steps) => new() { Fill = new LinearGradientBrush([.. steps.Select(s => _colours.Stop(s.At, s.Alpha))], from, to), Margin = new Thickness(-1) };
        _band.Children.Add(Shade(new(0, 0), new(1, 0), (0, 0.97), (0.3, 0.92), (0.47, 0.7), (0.7, 0.14), (1, 0.05)));
        _band.Children.Add(new Image { Source = Slants.Dots.Value, Width = 1100, Height = High, Stretch = Stretch.Fill, Opacity = 0.13, HorizontalAlignment = HorizontalAlignment.Right });
        _wide.Children.Add(new Rectangle { Fill = _colours.Deep });
        // A little of its second colour rises from below, so that the lower half is not one plain colour.
        _wide.Children.Add(new Rectangle { Fill = new RadialGradientBrush([_colours.Stop(0, 0.55, true), _colours.Stop(0.5, 0.2, true), _colours.Stop(1, 0, true)]) { Center = new(0.85, 1.05), GradientOrigin = new(0.85, 1.05), RadiusX = 0.8, RadiusY = 0.75 } });
        _wide.Children.Add(_band);
        _wide.Children.Add(_motes);
        Children.Add(_wide);

        _burst.Fill = _colours.Accent;
        _burst.RenderTransform = new TransformGroup { Children = { _burstSize, new TranslateTransform(1640, 330) } };
        _front.Children.Add(_burst);
        foreach (var c in _covers) { Canvas.SetLeft(c, 1424); Canvas.SetTop(c, 46); _front.Children.Add(c); }
        (_said.LineHeight, _said.MaxHeight, _said.TextTrimming) = (30, 152, TextTrimming.WordEllipsis);
        (_by.TextWrapping, _by.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var inside = Ui.Stack(_said, _by.Margin(0, 8, 0, 0));
        inside.Margin = new Thickness(28, 20, 28, 22);
        inside.VerticalAlignment = VerticalAlignment.Top;
        _bubble.Children.Add(new Canvas { Children = { _bubbleShape } });
        _bubble.Children.Add(inside);
        _bubble.RenderTransform = _bubbleSize;
        inside.SizeChanged += (_, e) => _bubbleShape.Data = Slants.Bubble(BubbleWide, inside.ActualHeight + 42, 46);
        Canvas.SetLeft(_bubble, 1014);
        Canvas.SetTop(_bubble, 250);
        _front.Children.Add(_bubble);
        Children.Add(_front);

        _why.TextWrapping = TextWrapping.NoWrap;
        _why.Margin = new Thickness(20, 4, 22, 7);
        _whyBack.Fill = _colours.Accent;
        _why.Foreground = _colours.Ink;
        _whyBox = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Children = { new Canvas { Children = { _whyBack } }, _why } };
        _why.SizeChanged += (_, _) => _whyBack.Data = Slants.Panel(_why.ActualWidth + 42, _why.ActualHeight + 11, 6);
        (_title.LineHeight, _title.LineStackingStrategy, _title.MaxHeight, _title.TextTrimming) = (68, LineStackingStrategy.BlockLineHeight, 138, TextTrimming.WordEllipsis);
        (_facts.TextWrapping, _facts.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        _next.Foreground = _colours.Accent;
        foreach (var t in new[] { _title, _facts, _next, _why, _score, _said, _by }) TextOptions.SetTextHintingMode(t, TextHintingMode.Animated);
        _words = Ui.Stack(_whyBox, _title.Margin(0, 14, 0, 0), _facts.Margin(2, 12, 0, 0), _score.Margin(2, 10, 0, 0), _next.Margin(2, 10, 0, 0), _places.Margin(2, 20, 0, 0));
        (_words.HorizontalAlignment, _words.VerticalAlignment, _words.RenderTransform) = (HorizontalAlignment.Left, VerticalAlignment.Bottom, _wordsMove);
        Children.Add(new Grid { Height = 550, Margin = new Thickness(76, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Children = { _words } });

        _settle.Tick += (_, _) => { _settle.Stop(); Settled(); };
        _talk.Tick += (_, _) => Speak();
        _idle.Tick += (_, _) => Rest();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Rest(); else if (_now is not null) Awake(); };
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    /// <summary>Somebody pressed something, so the picture moves on.</summary>
    public void Awake()
    {
        if (!IsVisible || _closed) return;
        var rested = !_idle.IsEnabled;
        _idle.Stop();
        _idle.Start();
        if (!rested || _now is null) return;
        foreach (var a in _art) Drift(a);
        _motes.Start(TitleMoods.Of(_now.Genres), TitleColours.C(_palette.Accent));
        if (_bubble.Opacity > 0) _talk.Start();
    }

    /// <summary>Nobody is there: everything stands still and costs nothing.</summary>
    private void Rest()
    {
        _idle.Stop();
        _talk.Stop();
        foreach (var a in _art) a.Move.BeginAnimation(TranslateTransform.XProperty, null);
        if (IsVisible) _motes.Rest(); else _motes.Stop();
    }

    public void Close() { _closed = true; _turn++; _settle.Stop(); _talk.Stop(); _idle.Stop(); _motes.Stop(); }

    /// <summary>The words at once, and the pictures once somebody stays on it.</summary>
    public void Show(AnimeTitle t, string? why)
    {
        if (_now == t) { Reason(why); return; }
        var first = _now is null;
        _now = t;
        _turn++;
        _title.Text = t.Name;
        _title.FontSize = t.Name.Length > 46 ? 46 : t.Name.Length > 30 ? 52 : 60;
        _title.LineHeight = _title.FontSize * 1.14;
        _facts.Text = string.Join("   ·   ", new[]
        {
            t.Film ? "Movie" : t.Year is { } y ? y.ToString(CultureInfo.InvariantCulture) : "", t.Film ? t.Year?.ToString(CultureInfo.InvariantCulture) ?? "" : t.Episodes > 1 ? $"{t.Episodes} episodes" : "",
            t.Film && t.Minutes > 0 ? Ui.Duration(t.Minutes * 60_000L) : "", string.Join(", ", t.Genres.Take(3)), t.Studio ?? "",
        }.Where(s => s.Length > 0));
        _score.Text = string.Join("   ·   ", new[] { t.Score > 0 ? $"★ {t.Score}% on AniList" : "", t.Fans >= 1000 ? $"{Short(t.Fans)} fans" : "" }.Where(s => s.Length > 0));
        _next.Text = t.NextUp(DateTimeOffset.Now) ?? (t.Status == "NOT_YET_RELEASED" ? t.Starts is { } d ? $"Starts {d.ToString("MMMM d", CultureInfo.CurrentCulture)}" : "Coming soon, no day yet" : "");
        foreach (var x in new[] { _facts, _score, _next }) x.Visibility = x.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _places.Children.Clear();
        foreach (var s in t.Places.Select(p => ServiceName.Of(p.Site)).Where(s => s.Id is not null).DistinctBy(s => s.Id).Take(6))
            if (ServiceMark.Of(s.Id) is { } mark) { var logo = mark.Draw(110, 30, Ui.Text); logo.VerticalAlignment = VerticalAlignment.Center; _places.Children.Add(logo.Margin(0, 0, 30, 0)); }
        _places.Visibility = _places.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Reason(why);
        Ui.Animate(_words, OpacityProperty, 1, 260, 0.25);
        Ui.Animate(_wordsMove, TranslateTransform.XProperty, 0, 320, 26);
        Hush();
        _settle.Stop();
        if (first) Settled(); else _settle.Start();
        Awake();
    }

    private static string Short(int n) => n >= 1_000_000 ? $"{n / 1e6:0.#}M" : $"{n / 1000}K";

    private void Reason(string? why)
    {
        _why.Text = why ?? "";
        _whyBox.Visibility = _why.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Settled()
    {
        if (_now is not { } t || _closed) return;
        var turn = _turn;
        var cover = t.Cover is { } c ? ImageLoader.Web.TryGet(c) ?? await Load(c, 460) : null;
        if (turn != _turn || _closed) return;
        if (cover is not null)
        {
            Pop(cover);
            var palette = await TitleColours.Of(t.Cover!, cover);
            if (turn != _turn || _closed) return;
            _palette = palette;
            _colours.Take(palette, 450);
            _motes.Start(TitleMoods.Of(t.Genres), TitleColours.C(palette.Accent));
        }
        if (t.Best.Any()) { _voice = -1; _talk.Interval = TimeSpan.FromMilliseconds(650); _talk.Start(); }
        var art = t.Banner is { } b ? ImageLoader.Web.TryGet(b) ?? await Load(b, 1900) : null;
        // Without wide artwork the cover stands in for it, so small that only its colours are left.
        if (art is null && cover is not null) art = await Task.Run(() => Tiny(cover));
        if (turn != _turn || _closed || art is null) return;
        Paint(art);
    }

    private static async Task<BitmapSource?> Load(string url, int wide) => await ImageLoader.Web.LoadAsync(url, wide, CancellationToken.None);

    private static BitmapSource Tiny(BitmapSource from)
    {
        var k = 9.0 / from.PixelWidth;
        var small = new CachedBitmap(new TransformedBitmap(from, new ScaleTransform(k, k)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        small.Freeze();
        return small;
    }

    private void Paint(BitmapSource art)
    {
        if (_art[_frontArt].Source == art) return;
        var before = _art[_frontArt];
        _frontArt = 1 - _frontArt;
        var now = _art[_frontArt];
        Panel.SetZIndex((UIElement)now.Parent, 1);
        Panel.SetZIndex((UIElement)before.Parent, 0);
        now.Source = art;
        Drift(now);
        Ui.Animate(now, OpacityProperty, 1, 600, 0);
        Ui.Move(before, OpacityProperty, 0, 60, 600);
        // Above the shades nothing of it may lie.
        for (var i = 2; i < _band.Children.Count; i++) Panel.SetZIndex(_band.Children[i], 2);
    }

    /// <summary>Slowly from one end to the other and back.</summary>
    private void Drift(Layer a)
    {
        if (a.Source is not BitmapSource { PixelHeight: > 0 } s || _band.ActualWidth <= 0) return;
        a.Width = Math.Max(_band.ActualWidth + 120, a.Height * s.PixelWidth / s.PixelHeight);
        var far = a.Width - _band.ActualWidth;
        var move = new DoubleAnimation(-far * 0.35, -far, TimeSpan.FromSeconds(Math.Max(12, far / 14))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
        Timeline.SetDesiredFrameRate(move, 60);
        a.Move.BeginAnimation(TranslateTransform.XProperty, move);
    }

    /// <summary>The cover swings in over the one before, and lines burst out behind it.</summary>
    private void Pop(BitmapSource cover)
    {
        var before = _covers[_frontCover];
        if (before.Print.ImageSource == cover) return;
        _frontCover = 1 - _frontCover;
        var now = _covers[_frontCover];
        now.Print.ImageSource = cover;
        Panel.SetZIndex(now, 1);
        Panel.SetZIndex(before, 0);
        var spring = new BackEase { Amplitude = 0.5 };
        Ui.Animate(now, OpacityProperty, 1, 160, 0);
        Ui.Move(now.Move, TranslateTransform.XProperty, 0, 420, 0, 130, spring);
        Ui.Move(now.Turn, RotateTransform.AngleProperty, 0, 460, 0, 7, spring);
        Ui.Animate(before, OpacityProperty, 0, 220);
        Ui.Animate(before.Move, TranslateTransform.XProperty, -90, 260);
        Ui.Move(_burst, OpacityProperty, 0, 620, 0, 0.75);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_burstSize, p, 1.12, 620, 0.62);
    }

    private void Hush()
    {
        _talk.Stop();
        Ui.Animate(_bubble, OpacityProperty, 0, 120);
    }

    /// <summary>The next one speaks.</summary>
    private void Speak()
    {
        if (_now?.Best.ToList() is not { Count: > 0 } all) { Hush(); return; }
        _talk.Interval = TimeSpan.FromSeconds(9);
        if (all.Count == 1 && _voice >= 0) { _talk.Stop(); return; }
        _voice = (_voice + 1) % all.Count;
        var v = all[_voice];
        _said.Text = $"“{v.Text}”";
        _by.Text = $"{v.By} on AniList  ·  {v.Score}/100";
        var pop = new BackEase { Amplitude = 0.45 };
        Ui.Animate(_bubble, OpacityProperty, 1, 140, 0);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_bubbleSize, p, 1, 340, 0, 0.6, pop);
    }

    /// <summary>For checks.</summary>
    internal string Describe() => $"{_now?.Name ?? "nothing"}, why \"{_why.Text}\", next \"{_next.Text}\", says \"{(_bubble.Opacity > 0 ? _said.Text : "")}\", moves {_motes.Said}";
}
