using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>
/// The card that says a new version is ready. It slides in over the pages, lit like the home page, and has the buttons to act on it.
/// It only comes while nobody is pressing anything and nothing plays; see <see cref="MainWindow"/>.
/// </summary>
internal sealed class UpdateNotice : Grid
{
    private const double CardWidth = 700, CardHeight = 300, Edge = 70;
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 },
        Out = new CubicEase { EasingMode = EasingMode.EaseOut }, In = new CubicEase { EasingMode = EasingMode.EaseIn }, Swing = new SineEase { EasingMode = EasingMode.EaseInOut };

    private readonly Rectangle _scrim = new() { Fill = Ui.Background, Opacity = 0 };
    private readonly Grid _card = new() { Width = CardWidth, Height = CardHeight, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly TranslateTransform _slide = new(), _sheen = new(-400, 0), _lightMove = new();
    private readonly ScaleTransform _size = new(1, 1), _markSize = new(1, 1);
    private readonly Rectangle _halo;
    private readonly UIElement[] _words;
    private readonly UIElement[] _waves;
    private readonly TextBlock _detail = Ui.Label("", 23, Ui.Dim, maxWidth: 470);
    private readonly ChipRow _buttons = new() { HoverFocus = true };
    private long _opened;
    private int _turn;

    public bool IsOpen { get; private set; }

    public UpdateNotice(Action update)
    {
        Visibility = Visibility.Collapsed;
        ClipToBounds = true;
        var light = new RadialGradientBrush(Color.FromArgb(0x90, 0xE5, 0xA0, 0x0D), Color.FromArgb(0, 0xE5, 0xA0, 0x0D));
        light.Freeze();
        _halo = new Rectangle { Fill = light, Margin = new Thickness(-170, -150, -170, -150), Opacity = 0, IsHitTestVisible = false };

        var mark = Ui.Logo(150);
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin(34, 0, 0, 0);
        mark.RenderTransformOrigin = new Point(0.5, 0.5);
        mark.RenderTransform = _markSize;
        var parts = ((Canvas)mark.Child).Children;
        _waves = [parts[1], parts[2]];

        var title = Ui.Label("A new VibeCast is ready", 38, bold: true, maxWidth: 480);
        _buttons.Add("Update now", () => { Leave(true); update(); });
        _buttons.Add("Later", Close);
        _buttons.Active = true;
        _words = [title, _detail.Margin(0, 8, 0, 26), _buttons];
        foreach (var w in _words) w.RenderTransform = new TranslateTransform();
        var text = Ui.Stack(_words);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Margin(206, 0, 24, 0);

        var round = new RectangleGeometry(new Rect(0, 0, CardWidth, CardHeight), 26, 26);
        round.Freeze();
        var body = new Grid
        {
            Clip = round,
            Children =
            {
                new Rectangle { Fill = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x1F)) },
                new Canvas { Children = { Light(0xD8, 0xE5, 0xA0, 0x0D, -260, -330, 760), Light(0x90, 0xB0, 0x20, 0x8A, 330, 40, 620) }, RenderTransform = _lightMove },
                mark, text,
                new Canvas { Children = { Sheen() }, IsHitTestVisible = false },
            },
        };
        var edge = new LinearGradientBrush(Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0x14, 255, 255, 255), new Point(0, 0), new Point(1, 1));
        edge.Freeze();
        _card.Children.Add(_halo);
        _card.Children.Add(body);
        _card.Children.Add(new Border { BorderBrush = edge, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(26), IsHitTestVisible = false });
        _card.Margin = new Thickness(0, 0, Edge, Edge);
        _card.RenderTransformOrigin = new Point(0.5, 0.5);
        _card.RenderTransform = new TransformGroup { Children = { _size, _slide } };
        _card.MouseLeftButtonUp += (_, e) => e.Handled = true;
        _scrim.MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); };
        Children.Add(_scrim);
        Children.Add(_card);

        static Ellipse Light(byte a, byte r, byte g, byte b, double x, double y, double size)
        {
            var brush = new RadialGradientBrush(Color.FromArgb(a, r, g, b), Color.FromArgb(0, r, g, b));
            brush.Freeze();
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
        return new Rectangle { Width = 230, Height = CardHeight, Fill = shine, RenderTransform = new TransformGroup { Children = { new SkewTransform(-18, 0), _sheen } } };
    }

    public void Open(string version)
    {
        if (IsOpen) return;
        IsOpen = true;
        _turn++;
        _opened = Environment.TickCount64;
        _detail.Text = $"Version {version}. VibeCast restarts by itself, in about ten seconds.";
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
        for (var i = 0; i < _words.Length; i++)
        {
            Move(_words[i], OpacityProperty, 1, 420, 260 + 90 * i, from: 0);
            Move(_words[i].RenderTransform, TranslateTransform.YProperty, 0, 560, 260 + 90 * i, from: 34);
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
    public void Close() => Leave(false);

    private async void Leave(bool updating)
    {
        if (!IsOpen) return;
        IsOpen = false;
        IsHitTestVisible = false;
        var turn = ++_turn;
        if (updating)
        {
            // Everything sinks into the dark the update screen starts from. That screen covers this one, so it stays.
            Move(_scrim, OpacityProperty, 1, 320);
            Move(_card, OpacityProperty, 0, 260);
            Move(_size, ScaleTransform.ScaleXProperty, 1.06, 300);
            Move(_size, ScaleTransform.ScaleYProperty, 1.06, 300);
            return;
        }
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
        if (key is Nav.Back or Nav.Escape or Nav.Menu) { Close(); return; }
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
