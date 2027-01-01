using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The card that says a new version is ready, or has just been put in, and what it brings. It slides in over the pages, lit like the home page, and has the buttons to act on it.
/// It only comes while nobody is pressing anything and nothing plays; see <see cref="MainWindow"/>.
/// </summary>
internal sealed class UpdateNotice : Grid
{
    private const double CardWidth = 920, Edge = 70, TextWidth = 600;
    private const int MostLines = 4, MostNamed = 4;
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 },
        Out = new CubicEase { EasingMode = EasingMode.EaseOut }, In = new CubicEase { EasingMode = EasingMode.EaseIn }, Swing = new SineEase { EasingMode = EasingMode.EaseInOut };

    private readonly Rectangle _scrim = new() { Fill = Ui.Background, Opacity = 0 };
    private readonly Grid _card = new() { Width = CardWidth, MinHeight = 300, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly TranslateTransform _slide = new(), _sheen = new(-400, 0), _lightMove = new();
    private readonly ScaleTransform _size = new(1, 1), _markSize = new(1, 1);
    private readonly Rectangle _halo;
    private readonly StackPanel _words = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(206, 34, 24, 34) };
    private readonly DispatcherTimer _enough = new() { Interval = TimeSpan.FromSeconds(25) };
    private readonly Action _update;
    private readonly Action<IReadOnlyList<News>> _all;
    private readonly UIElement[] _waves;
    private readonly ChipRow _buttons = new() { HoverFocus = true };
    private long _opened;
    private int _turn;
    private readonly SolidColorBrush _ground = new();
    private readonly Action _colour;

    public bool IsOpen { get; private set; }

    /// <summary>What the card says, for scripted checks.</summary>
    internal string Said { get; private set; } = "";

    /// <param name="update">Starts the update.</param>
    /// <param name="all">Opens everything the card is about, over it.</param>
    public UpdateNotice(Action update, Action<IReadOnlyList<News>> all)
    {
        (_update, _all) = (update, all);
        _enough.Tick += (_, _) => Close();
        Visibility = Visibility.Collapsed;
        ClipToBounds = true;
        var light = new RadialGradientBrush();
        _halo = new Rectangle { Fill = light, Margin = new Thickness(-170, -150, -170, -150), Opacity = 0, IsHitTestVisible = false };

        var mark = Ui.Logo(150);
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin(34, 0, 0, 0);
        mark.RenderTransformOrigin = new Point(0.5, 0.5);
        mark.RenderTransform = _markSize;
        var parts = ((Canvas)mark.Child).Children;
        _waves = [parts[1], parts[2]];

        _buttons.Active = true;
        var (near, far) = (new RadialGradientBrush(), new RadialGradientBrush());
        var body = new Grid
        {
            Children =
            {
                new LookBorder { Background = _ground, CornerRadius = new CornerRadius(26), Touched = true },
                new Canvas { Children = { Light(near, -260, -330, 760), Light(far, 490, 60, 620) }, RenderTransform = _lightMove },
                mark, _words,
                new Canvas { Children = { Sheen() }, IsHitTestVisible = false },
            },
        };
        body.SizeChanged += (_, e) => body.Clip = Theming.Outline(new Rect(e.NewSize), 26); // As high as the list needs.
        _card.Children.Add(_halo);
        _card.Children.Add(body);
        _card.Children.Add(new LookBorder { BorderBrush = Theming.Edge, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(26), IsHitTestVisible = false });
        _card.Margin = new Thickness(0, 0, Edge, Edge);
        SizeChanged += (_, e) => _card.Margin = new Thickness(0, 0, Edge + Middle.Beside(e.NewSize.Width), Edge);
        _card.RenderTransformOrigin = new Point(0.5, 0.5);
        _card.RenderTransform = new TransformGroup { Children = { _size, _slide } };
        _card.MouseLeftButtonUp += (_, e) => e.Handled = true;
        _scrim.MouseLeftButtonUp += (_, e) => { e.Handled = true; Dismiss(); };
        _colour = () =>
        {
            var now = Theming.Now;
            _ground.Color = now.Touch == LookTouch.None ? Color.FromRgb(0x16, 0x19, 0x1F) : now.GroundHigh;
            foreach (var (brush, colour, how) in new[] { (light, now.Accent, 0x90), (near, now.Touch == LookTouch.None ? now.Accent : MenuLook.Mix(now.Accent, now.GroundLow, 0.35), 0xD8), (far, now.Touch == LookTouch.None ? Color.FromRgb(0xB0, 0x20, 0x8A) : now.Second, 0x90) })
                brush.GradientStops = [new(MenuLook.Thin(colour, (byte)how), 0), new(MenuLook.Thin(colour, 0), 1)];
        };
        Children.Add(_scrim);
        Children.Add(_card);

        static Ellipse Light(Brush brush, double x, double y, double size)
        {
            var e = new Ellipse { Width = size, Height = size, Fill = brush };
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            return e;
        }
    }

    private Rectangle Sheen()
    {
        var shine = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
            GradientStops = { new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(0x38, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 1) },
        };
        shine.Freeze();
        return new Rectangle { Width = 230, Height = 700, Fill = shine, RenderTransform = new TransformGroup { Children = { new SkewTransform(-18, 0), _sheen } } };
    }

    /// <summary>A new version is ready.</summary>
    /// <param name="news">What it brings, with the plugins that go in along with it.</param>
    public void Offer(IReadOnlyList<News> news)
    {
        if (IsOpen) return;
        Fill(news.Count == 1 ? "Update available" : $"{news.Count} updates available", $"VibeCast restarts once to install {(news.Count == 1 ? "it" : "everything")}. That takes about ten seconds.", news, [(news.Count == 1 ? "Update now" : "Update all", _update)], ("Later", Close));
        Open();
    }

    /// <summary>New versions of plugins are here, and take over with a restart.</summary>
    public void OfferPlugins(IReadOnlyList<News> news)
    {
        if (IsOpen) return;
        Fill(news.Count == 1 ? "Plugin update available" : "Plugin updates available", "VibeCast needs to restart and reopens automatically.", news, [(news.Count == 1 ? "Update now" : "Update all", _update)], ("Later", Close));
        Open();
    }

    /// <summary>New versions have just been put in. This one leaves by itself after a while.</summary>
    public void Tell(IReadOnlyList<News> news)
    {
        if (IsOpen) return;
        var own = news.FirstOrDefault(n => n.Name == News.Own);
        Fill(own is not null ? "VibeCast was updated" : news.Count == 1 ? $"{news[0].Name} was updated" : "Your plugins were updated",
            news.Count > 1 ? "What's new since you last used VibeCast" : news[0].Versions.Count > 1 ? $"What's new since version {news[0].Has}" : $"What's new in version {news[0].Gets}", news, [("OK", Close)], null);
        Open();
        _enough.Start();
    }

    /// <summary>Something else than updates, for the same place.</summary>
    /// <param name="yes">What the first button says.</param>
    /// <param name="refuse">What the other button and Back do. Without it there is only one button, and Back does the same. Neither is called when something else takes the card away.</param>
    public void Ask(string title, string detail, IReadOnlyList<string> lines, string yes, Action agree, string? no = null, Action? refuse = null)
    {
        if (IsOpen) return;
        Fill(title, detail, [], [(yes, () => { Close(); agree(); })], no is null ? null : (no, Dismiss), lines);
        Open();
        (AboutUpdates, _dismissed) = (false, refuse ?? agree);
    }

    private Action? _dismissed;
    /// <summary>It is about new versions, and not a question of somebody else.</summary>
    public bool AboutUpdates { get; private set; } = true;

    /// <summary>The person closes it, which is an answer.</summary>
    public void Dismiss()
    {
        if (!IsOpen) return;
        var then = _dismissed;
        Close();
        then?.Invoke();
    }

    private void Fill(string title, string detail, IReadOnlyList<News> news, (string Label, Action Do)[] first, (string Label, Action Do)? last, IReadOnlyList<string>? lines = null)
    {
        _words.Children.Clear();
        _words.Children.Add(Ui.Label(title, 38, bold: true, maxWidth: TextWidth));
        _words.Children.Add(Ui.Label(detail, 22, Theming.Dim, maxWidth: TextWidth).Margin(0, 6, 0, 14));
        // Each gets its share of the lines, so that one that skipped many versions does not hide the others.
        var named = news.Count > 1 || news.Any(n => n.Name != News.Own);
        var each = news.Count switch { 1 => MostLines, 2 => 2, _ => 1 };
        var said = new List<string>();
        foreach (var n in news.Take(MostNamed))
        {
            var items = n.Versions.SelectMany(v => v.Items).ToList();
            // One line too many is as long as saying that there is one more.
            var shown = items.Count <= each + 1 && news.Count == 1 ? items.Count : Math.Min(each, items.Count);
            if (named) _words.Children.Add(NewsView.Head(n, 23, items.Count > shown ? $"{items.Count} changes" : null).Margin(0, 10, 0, 2));
            foreach (var item in items.Take(shown)) _words.Children.Add(NewsView.Line(item, 21, TextWidth).Margin(0, 4, 0, 4));
            if (!named && items.Count > shown) _words.Children.Add(Ui.Label($"And {items.Count - shown} more", 21, Theming.Dim).Margin(24, 4, 0, 4));
            said.Add($"{n.Name} {n.Range}: {string.Join(" | ", items.Take(shown))}{(items.Count > shown ? $" of {items.Count}" : "")}");
        }
        if (news.Count > MostNamed) _words.Children.Add(Ui.Label($"And {news.Count - MostNamed} more plugins", 21, Theming.Dim).Margin(0, 10, 0, 4));
        foreach (var line in lines ?? []) { _words.Children.Add(NewsView.Line(line, 21, TextWidth).Margin(0, 4, 0, 4)); said.Add(line); }
        _buttons.Clear();
        foreach (var f in first) _buttons.Add(f.Label, f.Do);
        if (news.Any(n => n.Versions.Count > 0)) _buttons.Add("See all changes", () => { _enough.Stop(); _all(news); });
        if (last is { } l) _buttons.Add(l.Label, l.Do);
        _words.Children.Add(_buttons.Margin(0, 20, 0, 0));
        foreach (UIElement w in _words.Children) w.RenderTransform = new TranslateTransform();
        Said = $"{title}: {detail} {string.Join(" / ", said)}";
    }

    private void Open()
    {
        (AboutUpdates, _dismissed) = (true, null);
        _colour();
        IsOpen = true;
        _turn++;
        _opened = Environment.TickCount64;
        _buttons.Focus(0);
        IsHitTestVisible = true;
        Visibility = Visibility.Visible;
        Move(_scrim, OpacityProperty, 0.5, 400);
        Move(_card, OpacityProperty, 1, 260, from: 0);
        Move(_slide, TranslateTransform.XProperty, 0, 720, from: CardWidth + Edge, ease: Spring);
        Move(_size, ScaleTransform.ScaleXProperty, 1, 620, from: 0.9);
        Move(_size, ScaleTransform.ScaleYProperty, 1, 620, from: 0.9);
        Move(_halo, OpacityProperty, 0.7, 900, 350, from: 0);
        Move(_markSize, ScaleTransform.ScaleXProperty, 1, 700, 260, from: 0.4, ease: Spring);
        Move(_markSize, ScaleTransform.ScaleYProperty, 1, 700, 260, from: 0.4, ease: Spring);
        for (var i = 0; i < _words.Children.Count; i++)
        {
            Move(_words.Children[i], OpacityProperty, 1, 420, 260 + 70 * i, from: 0);
            Move(_words.Children[i].RenderTransform, TranslateTransform.YProperty, 0, 560, 260 + 70 * i, from: 34);
        }
        Move(_sheen, TranslateTransform.XProperty, CardWidth + 260, 1100, 700, from: -400);
        // The waves leave the mark one after the other, as if it were sending, and the light wanders. Both come to rest after a while.
        if (!SystemParameters.ClientAreaAnimation) return;
        for (var i = 0; i < _waves.Length; i++)
            _waves[i].BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames
            {
                BeginTime = TimeSpan.FromMilliseconds(900), RepeatBehavior = new RepeatBehavior(12), FillBehavior = FillBehavior.Stop,
                KeyFrames =
                {
                    new EasingDoubleKeyFrame(0.15, At(i * 260), Swing), new EasingDoubleKeyFrame(1, At(i * 260 + 420), Swing),
                    new LinearDoubleKeyFrame(1, At(1900)), new EasingDoubleKeyFrame(0.15, At(2400), Swing),
                },
            });
        _lightMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 130, TimeSpan.FromSeconds(7)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), EasingFunction = Swing });

        static KeyTime At(int ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
    }

    /// <summary>Slides away. The update stays ready, and goes in when VibeCast closes.</summary>
    public async void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _enough.Stop();
        IsHitTestVisible = false;
        var turn = ++_turn;
        Move(_scrim, OpacityProperty, 0, 260);
        Move(_card, OpacityProperty, 0, 260, 60);
        Move(_slide, TranslateTransform.XProperty, CardWidth + Edge, 320, ease: In);
        await Task.Delay(340);
        if (turn != _turn) return;
        foreach (var w in _waves) w.BeginAnimation(OpacityProperty, null);
        _lightMove.BeginAnimation(TranslateTransform.XProperty, null);
        Visibility = Visibility.Collapsed;
    }

    public void OnNav(Nav key)
    {
        if (key is Nav.Back or Nav.Escape or Nav.Menu) { Dismiss(); return; }
        // A press that was meant for the page, just as the card came up, must not start the update.
        if (key == Nav.Select && Environment.TickCount64 - _opened < 800) return;
        _buttons.OnNav(key);
    }

    private static void Move(DependencyObject target, DependencyProperty property, double to, int ms, int delay = 0, double? from = null, IEasingFunction? ease = null)
    {
        var a = new DoubleAnimationUsingKeyFrames();
        if (from is { } start)
        {
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        }
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), ease ?? Out));
        ((IAnimatable)target).BeginAnimation(property, a, HandoffBehavior.SnapshotAndReplace);
    }
}
