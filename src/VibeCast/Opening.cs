using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>
/// How VibeCast arrives and leaves. The window fades in, the mark builds up and sends out its waves, then flies to its place on the
/// home page. On the way out it draws back in and the window fades away. Plex connects meanwhile, and any button skips the arrival.
/// </summary>
public sealed class Opening : Grid
{
    private const double Size = 210;
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }, In = new CubicEase { EasingMode = EasingMode.EaseIn };

    private readonly Window _window;
    private readonly Rectangle _back = new() { Fill = Ui.Background };
    private readonly Ellipse _glow;
    private readonly Canvas _waves = new() { Width = Size, Height = Size };
    private readonly Viewbox _mark;
    private readonly TextBlock _name = Ui.Label("VibeCast", 58, bold: true);
    private readonly Part _v = new("M6.9 12.4L12 20 17.1 12.4", 2.9), _near = new("M7.24 8.22A12.7 12.7 0 0 1 16.76 8.22", 1.8), _far = new("M6.01 5.16A16 16 0 0 1 17.99 5.16", 1.8);
    private readonly ScaleTransform _size = new(), _glowSize = new();
    private readonly TranslateTransform _place = new(), _nameMove = new();
    private readonly TaskCompletionSource _skip = new();
    private bool _leaving;

    /// <summary>The arrival is still on screen.</summary>
    public bool Arriving { get; private set; }

    public Opening(Window window)
    {
        _window = window;
        var light = new RadialGradientBrush
        {
            GradientStops =
            {
                new(Color.FromArgb(0xB0, 0xFF, 0x2E, 0x7E), 0), new(Color.FromArgb(0x70, 0x8B, 0x3D, 0xFF), 0.4),
                new(Color.FromArgb(0x20, 0x8B, 0x3D, 0xFF), 0.72), new(Color.FromArgb(0, 0x8B, 0x3D, 0xFF), 1),
            },
        };
        light.Freeze();
        _glow = new Ellipse { Width = 1300, Height = 1300, Fill = light, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _glowSize };
        // On a canvas, so that a light larger than the window is not cut to its size.
        var lightBox = new Canvas { Width = 0, Height = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { _glow } };
        Canvas.SetLeft(_glow, -650);
        Canvas.SetTop(_glow, -650);
        _mark = new Viewbox
        {
            Width = Size, Height = Size, Child = new Canvas { Width = 24, Height = 24, Children = { _v.Shape, _near.Shape, _far.Shape } },
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TransformGroup { Children = { _size, _place } },
        };
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        _name.VerticalAlignment = VerticalAlignment.Center;
        _name.Margin = new Thickness(0, Size + 110, 0, 0);
        _name.RenderTransform = _nameMove;
        MouseDown += (_, _) => Skip();
        Children.Add(_back);
        Children.Add(lightBox);
        Children.Add(_waves);
        Children.Add(_mark);
        Children.Add(_name);
        _name.Opacity = _v.Shape.Opacity = _near.Shape.Opacity = _far.Shape.Opacity = 0;
    }

    /// <summary>Makes the new window see-through before it is first shown, so that it can fade in.</summary>
    public void Prepare()
    {
        Arriving = true;
        SetValue(FadeProperty, 0.0);
        // Whatever else goes wrong, VibeCast must not stay invisible.
        _ = Task.Delay(4000).ContinueWith(_ => Dispatcher.BeginInvoke(() => { if (Arriving) Solid(); }));
    }

    /// <summary>Plays the arrival. <paramref name="reveal"/> runs when the page under it should come to life.</summary>
    /// <param name="target">Where on this layer the mark ends up, and how large.</param>
    public async Task Arrive(Func<(Point Centre, double Size)> target, Action reveal)
    {
        Sounds.Play(Cue.Open);
        FadeTo(1, 260);
        Launcher.Move(_glow, OpacityProperty, 0.75, 700, 60, from: 0);
        Grow(_glowSize, 0.35, 1, 1100, 60);
        Launcher.Move(_v.Shape, OpacityProperty, 1, 160, 100, from: 0);
        Grow(_v.Scale, 0.2, 1, 460, 100, Spring);
        Launcher.Move(_near.Shape, OpacityProperty, 1, 160, 330, from: 0);
        Grow(_near.Scale, 0.55, 1, 380, 330, Spring);
        Launcher.Move(_far.Shape, OpacityProperty, 1, 160, 450, from: 0);
        Grow(_far.Scale, 0.6, 1, 380, 450, Spring);
        for (var i = 0; i < 3; i++) Wave(420 + i * 170);
        Launcher.Move(_name, OpacityProperty, 1, 380, 480, from: 0);
        Launcher.Move(_nameMove, TranslateTransform.YProperty, 0, 460, 480, from: 34);
        await Task.WhenAny(Task.Delay(1350), _skip.Task);
        if (_leaving) return; // Closed already, and that has its own animation.

        Solid();
        reveal();
        IsHitTestVisible = false;
        var (centre, size) = target();
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        Launcher.Move(_size, ScaleTransform.ScaleXProperty, size / Size, 520, ease: ease);
        Launcher.Move(_size, ScaleTransform.ScaleYProperty, size / Size, 520, ease: ease);
        Launcher.Move(_place, TranslateTransform.XProperty, centre.X - ActualWidth / 2, 520, ease: ease);
        Launcher.Move(_place, TranslateTransform.YProperty, centre.Y - ActualHeight / 2, 520, ease: ease);
        Launcher.Move(_name, OpacityProperty, 0, 180);
        Launcher.Move(_waves, OpacityProperty, 0, 200);
        Launcher.Move(_glow, OpacityProperty, 0, 480);
        Launcher.Move(_back, OpacityProperty, 0, 460);
        Arriving = false; // Buttons reach the page from here on.
        await Task.Delay(530);
        if (!_leaving) Visibility = Visibility.Collapsed;
    }

    /// <summary>A button was pressed: go straight to the page.</summary>
    public void Skip() => _skip.TrySetResult();

    /// <summary>Plays the way out. The window is see-through at the end.</summary>
    /// <param name="covered">A website or film filled the window. It cannot be faded, so this starts from darkness.</param>
    public async Task Leave(bool covered)
    {
        _leaving = true;
        Arriving = false;
        Skip();
        Solid();
        Sounds.Play(Cue.Home);
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        _waves.Children.Clear();
        foreach (var t in new[] { _place, _nameMove }) { Set(t, TranslateTransform.XProperty, 0); Set(t, TranslateTransform.YProperty, 0); }
        Set(_name, OpacityProperty, 0);
        Launcher.Move(_back, OpacityProperty, 1, 240, from: covered ? 1 : 0);
        Launcher.Move(_glow, OpacityProperty, 0.7, 240, from: 0);
        Grow(_glowSize, 1, 0.25, 640, 120, In);
        Grow(_size, 1.35, 1, 300, 0);
        foreach (var p in new[] { _v, _near, _far }) { Launcher.Move(p.Shape, OpacityProperty, 1, 200, from: 0); Grow(p.Scale, 1, 1, 1, 0); }
        await Task.Delay(330);
        // The waves go back into the foot of the V, and the V follows.
        Launcher.Move(_far.Shape, OpacityProperty, 0, 170, from: 1);
        Grow(_far.Scale, 1, 0.5, 190, 0, In);
        Launcher.Move(_near.Shape, OpacityProperty, 0, 170, 80, from: 1);
        Grow(_near.Scale, 1, 0.4, 190, 80, In);
        Launcher.Move(_v.Shape, OpacityProperty, 0, 220, 200, from: 1);
        Grow(_v.Scale, 1, 0.1, 260, 180, In);
        Launcher.Move(_glow, OpacityProperty, 0, 260, 180);
        await Task.Delay(260);
        FadeTo(0, 240);
        await Task.Delay(260);
    }

    private void Wave(int delay)
    {
        var size = new ScaleTransform(0.3, 0.3);
        var stroke = new LinearGradientBrush(Color.FromRgb(0x8B, 0x3D, 0xFF), Color.FromRgb(0xFF, 0x9A, 0x1F), 45);
        stroke.Freeze();
        var ring = new Ellipse
        {
            Width = Size, Height = Size, Stroke = stroke, StrokeThickness = 3, Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = size, IsHitTestVisible = false,
        };
        _waves.Children.Add(ring);
        var light = new DoubleAnimationUsingKeyFrames(); // Dark until it sets off.
        light.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.Zero));
        light.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.6, TimeSpan.FromMilliseconds(delay)));
        light.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(delay + 1000)));
        ring.BeginAnimation(OpacityProperty, light);
        Grow(size, 0.5, 4.2, 1000, delay);
    }

    private static void Grow(ScaleTransform t, double from, double to, int ms, int delay, IEasingFunction? ease = null)
    {
        Launcher.Move(t, ScaleTransform.ScaleXProperty, to, ms, delay, from, ease);
        Launcher.Move(t, ScaleTransform.ScaleYProperty, to, ms, delay, from, ease);
    }

    private static void Set(IAnimatable target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    // ---- The window itself ----

    private static readonly DependencyProperty FadeProperty = DependencyProperty.Register("Fade", typeof(double), typeof(Opening),
        new PropertyMetadata(1.0, (d, e) => ((Opening)d).Show((double)e.NewValue)));

    /// <summary>Windows offers this only for a "layered" window, which is slower to draw, so it is one only while it fades.</summary>
    private void Show(double opacity)
    {
        var h = new WindowInteropHelper(_window).Handle;
        if (h == 0) return;
        var style = GetWindowLongPtrW(h, -20);
        _layered = true;
        if ((style & 0x80000) == 0) SetWindowLongPtrW(h, -20, style | 0x80000);
        SetLayeredWindowAttributes(h, 0, (byte)(Math.Clamp(opacity, 0, 1) * 255), 2);
    }
    private bool _layered;

    private void FadeTo(double opacity, int ms) => BeginAnimation(FadeProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(ms)));

    private void Solid()
    {
        BeginAnimation(FadeProperty, null);
        SetValue(FadeProperty, 1.0);
        _layered = false;
        var h = new WindowInteropHelper(_window).Handle;
        if (h != 0) SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) & ~(nint)0x80000);
    }

    /// <summary>WPF takes the layered style off windows it did not make so. This keeps it while it is needed.</summary>
    public bool KeepStyle(int message, nint which, nint styles)
    {
        if (message != 0x7C || which != -20 || !_layered) return false;
        Marshal.WriteInt32(styles, 4, Marshal.ReadInt32(styles, 4) | 0x80000);
        return true;
    }

#if DEBUG
    internal string Describe()
    {
        var h = new WindowInteropHelper(_window).Handle;
        var layered = (GetWindowLongPtrW(h, -20) & 0x80000) != 0;
        return $"arriving={Arriving} layer={Visibility} layered={layered} alpha={(layered && GetLayeredWindowAttributes(h, out _, out var a, out _) ? a : 255)}";
    }
    [DllImport("user32")] private static extern bool GetLayeredWindowAttributes(nint hwnd, out uint key, out byte alpha, out uint flags);
#endif

    /// <summary>A piece of the mark, which grows out of the foot of the V.</summary>
    private sealed class Part
    {
        public ScaleTransform Scale { get; } = new(1, 1, 12, 20);
        public Path Shape { get; }
        public Part(string path, double width) => Shape = new Path
        {
            Data = Geometry.Parse(path), Stroke = Brushes.White, StrokeThickness = width, RenderTransform = Scale,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
    }

    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
}
