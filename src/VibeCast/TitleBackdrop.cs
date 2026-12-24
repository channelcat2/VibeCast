using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The colours of the page of a title, as brushes that change over gently when they become known.</summary>
internal sealed class TitleColours
{
    public SolidColorBrush Deep { get; } = new(C(TitlePalette.Plain.Deep));
    public SolidColorBrush Accent { get; } = new(C(TitlePalette.Plain.Accent));
    public SolidColorBrush Ink { get; } = new(C(TitlePalette.Plain.Ink));
    /// <summary>What a button in focus is filled with: the accent, lighter at its top.</summary>
    public Brush Light { get; }
    private readonly GradientStop _top = new(Lighter(C(TitlePalette.Plain.Accent)), 0), _bottom = new(C(TitlePalette.Plain.Accent), 1);
    private readonly List<(GradientStop Stop, byte Alpha, bool Second)> _stops = [];
    private TitlePalette _now = TitlePalette.Plain;

    public TitleColours() => Light = new LinearGradientBrush([_top, _bottom], 90);

    private static readonly ConcurrentDictionary<string, TitlePalette> Known = [];
    public static Color C(Rgb c, byte alpha = 255) => Color.FromArgb(alpha, c.R, c.G, c.B);
    private static Color Lighter(Color c) => Color.FromRgb((byte)(c.R + (255 - c.R) * 0.28), (byte)(c.G + (255 - c.G) * 0.28), (byte)(c.B + (255 - c.B) * 0.28));

    /// <summary>A part of a gradient that has the colour behind the page, or the second one.</summary>
    public GradientStop Stop(double at, double alpha, bool second = false)
    {
        var a = (byte)Math.Round(alpha * 255);
        var stop = new GradientStop(C(second ? _now.Second : _now.Deep, a), at);
        _stops.Add((stop, a, second));
        return stop;
    }

    /// <summary>The colours of a picture. Worked out on another thread, and kept.</summary>
    public static async Task<TitlePalette> Of(string key, BitmapSource picture)
    {
        if (Known.TryGetValue(key, out var known)) return known;
        if (!picture.IsFrozen) return TitlePalette.Plain;
        var found = await Task.Run(() =>
        {
            var k = Math.Min(1, 96.0 / picture.PixelWidth);
            var small = new FormatConvertedBitmap(new TransformedBitmap(picture, new ScaleTransform(k, k)), PixelFormats.Bgra32, null, 0);
            var pixels = new byte[small.PixelWidth * small.PixelHeight * 4];
            small.CopyPixels(pixels, small.PixelWidth * 4, 0);
            return TitlePalette.From(pixels);
        });
        if (Known.Count > 500) Known.Clear();
        return Known[key] = found;
    }

    public void Take(TitlePalette p, int ms)
    {
        if (p == _now) return;
        _now = p;
        void To(Animatable what, DependencyProperty property, Color to) => what.BeginAnimation(property, new ColorAnimation(to, TimeSpan.FromMilliseconds(Math.Max(1, ms))) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        To(Deep, SolidColorBrush.ColorProperty, C(p.Deep));
        To(Accent, SolidColorBrush.ColorProperty, C(p.Accent));
        To(Ink, SolidColorBrush.ColorProperty, C(p.Ink));
        To(_top, GradientStop.ColorProperty, Lighter(C(p.Accent)));
        To(_bottom, GradientStop.ColorProperty, C(p.Accent));
        foreach (var (stop, alpha, second) in _stops) To(stop, GradientStop.ColorProperty, C(second ? p.Second : p.Deep, alpha));
    }
}

/// <summary>What lies behind the page of a title: its artwork, in its colours, and something small that moves and fits its genre. It fills the whole screen, however wide.</summary>
internal sealed class TitleBackdrop : Grid
{
    private readonly TitleColours _colours;
    private readonly Grid _wide = new() { IsHitTestVisible = false, ClipToBounds = true }, _pictures = new();
    private readonly Image[] _art = [NewArt(), NewArt()];
    private readonly Rectangle _dark;
    private readonly TranslateTransform _lift = new();
    private readonly ScaleTransform _settle = new();
    private readonly Motes _motes;
    private int _front;
    private readonly double _level;

    /// <param name="theme">The id of a <see cref="TitleTheme"/>. Classic is plain, and in the others the artwork is alive.</param>
    public TitleBackdrop(TitleColours colours, string theme)
    {
        _colours = colours;
        Themed = theme != "classic";
        _level = theme == "poster" ? 0.4 : 1;
        IsHitTestVisible = false;
        _pictures.RenderTransform = new TransformGroup { Children = { _settle, _lift } };
        _pictures.RenderTransformOrigin = new Point(0.7, 0.3);
        foreach (var a in _art) _pictures.Children.Add(a);
        _wide.Children.Add(new Rectangle { Fill = colours.Deep });
        _wide.Children.Add(_pictures);
        // The words stand at the left and the row at the bottom, so it is dark there. In steps, so that nobody sees where it ends.
        _wide.Children.Add(Shade(new(0, 0), new(1, 0), (0, 0.97), (0.25, 0.92), (0.45, 0.74), (0.62, 0.4), (0.8, 0.12), (1, 0)));
        _wide.Children.Add(Shade(new(0, 1), new(0, 0), (0, 1), (0.12, 0.94), (0.28, 0.72), (0.42, 0.36), (0.56, 0.1), (0.7, 0)));
        if (Themed)
            _wide.Children.Add(new Rectangle
            {
                Fill = new RadialGradientBrush([colours.Stop(0, 0.62, true), colours.Stop(0.45, 0.24, true), colours.Stop(1, 0, true)])
                    { Center = new Point(0.95, 1.05), GradientOrigin = new Point(0.95, 1.05), RadiusX = 0.75, RadiusY = 0.85 },
            });
        _wide.Children.Add(_motes = new Motes());
        _wide.Children.Add(_dark = new Rectangle { Fill = colours.Deep, Opacity = 0 });
        Children.Add(_wide);
    }

    public bool Themed { get; }

    private static Image NewArt()
    {
        var i = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }

    private Rectangle Shade(Point from, Point to, params (double At, double Alpha)[] steps) =>
        new() { Margin = new Thickness(-1), Fill = new LinearGradientBrush([.. steps.Select(s => _colours.Stop(s.At, s.Alpha))], from, to) };

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    /// <summary>Changes over to this picture.</summary>
    public void Show(BitmapSource picture)
    {
        var first = _art[_front].Source is null;
        if (_art[_front].Source == picture) return;
        // The old one stays beneath until the new one covers it, so it never becomes darker in between.
        _front = 1 - _front;
        var (now, before) = (_art[_front], _art[1 - _front]);
        SetZIndex(now, 1);
        SetZIndex(before, 0);
        now.Source = picture;
        Ui.Animate(now, OpacityProperty, _level, first ? 520 : 700, first ? _level * 0.35 : 0);
        if (!first) { Ui.Move(before, OpacityProperty, 0, 60, 700); return; }
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_settle, p, 1, 1500, 1.05);
    }

    /// <summary>The page has scrolled: the picture goes along more slowly, and makes way for what there is to read.</summary>
    public void Scrolled(double y)
    {
        _lift.Y = -Math.Min(y * 0.22, 240);
        _dark.Opacity = Math.Clamp(y / 620, 0, 1) * 0.8;
    }

    public void Move(TitleMood mood, TitlePalette palette) { if (Themed) _motes.Start(mood, TitleColours.C(palette.Accent)); }
    public void Rest() => _motes.Rest();
    public void Stop() => _motes.Stop();
    /// <summary>For checks.</summary>
    internal string Moves => _motes.Said;
}

/// <summary>Sparks, snow, stars, petals or whatever fits a title, drifting over its artwork. Windows moves them, at 30 pictures a second, and they rest when nobody is there.</summary>
internal sealed class Motes : FrameworkElement
{
    private const int Many = 34;
    private readonly VisualCollection _all;
    private TitleMood? _mood;
    private Color _colour;
    private Size _made;
    private bool _resting;

    public Motes()
    {
        _all = new(this);
        SizeChanged += (_, _) => { if (_mood is not null && !_resting && (Math.Abs(_made.Width - ActualWidth) > 40 || Math.Abs(_made.Height - ActualHeight) > 40)) Make(); };
    }

    internal string Said => $"{_mood?.ToString() ?? "none"} {_all.Count}{(_resting ? " resting" : "")}";
    protected override int VisualChildrenCount => _all.Count;
    protected override Visual GetVisualChild(int index) => _all[index];

    public void Start(TitleMood mood, Color colour)
    {
        if (!_resting && _mood == mood && _colour == colour) return;
        (_mood, _colour, _resting) = (mood, colour, false);
        if (ActualWidth > 0) Make();
    }

    /// <summary>Fades away, and then costs nothing.</summary>
    public void Rest()
    {
        if (_resting || _mood is null) return;
        _resting = true;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(900));
        fade.Completed += (_, _) => { if (_resting) _all.Clear(); };
        BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>At once, for a page that is covered or closed.</summary>
    public void Stop()
    {
        if (_mood is null) return;
        _resting = true;
        _all.Clear();
    }

    private void Make()
    {
        _all.Clear();
        _made = new(ActualWidth, ActualHeight);
        Ui.Animate(this, OpacityProperty, 1, 1200, 0);
        var r = new Random(7);
        var mood = _mood!.Value;
        for (var i = 0; i < Many; i++) _all.Add(One(mood, r));
    }

    private DrawingVisual One(TitleMood mood, Random r)
    {
        double In(double from, double to) => from + r.NextDouble() * (to - from);
        var (w, h) = (ActualWidth, ActualHeight);
        var near = In(0.35, 1); // Near ones are larger, clearer and faster.
        var white = Color.FromRgb(0xF4, 0xF6, 0xFA);
        var warm = Mix(_colour, Color.FromRgb(0xFF, 0x9A, 0x3C), 0.55);
        // How large it is, how clear, how far it goes from its place, how long that takes, and how often it turns meanwhile.
        var (size, clear, dx, dy, seconds, turns) = mood switch
        {
            TitleMood.Embers => (In(2, 5) * near, 0.85, In(-120, 220), -In(0.5, 1.05) * h, In(7, 15) / near, 0.0),
            TitleMood.Stars => (In(1.6, 4.2) * near, 0.9, In(-26, -8), In(-6, 6), In(7, 14), 0),
            TitleMood.Petals => (In(9, 19) * near, 0.7, In(-460, -160), In(0.5, 1.0) * h, In(13, 24) / near, In(-1.2, 1.2)),
            TitleMood.Confetti => (In(7, 13) * near, 0.6, In(-120, 120), In(0.55, 1.05) * h, In(12, 22) / near, In(-2, 2)),
            TitleMood.Dust => (In(2, 6) * near, 0.5, In(120, 420), In(-130, 50), In(13, 26), 0),
            TitleMood.Rain => (In(26, 58) * near, 0.32, -In(60, 110), In(0.7, 1.1) * h, In(1.7, 3.2) / near, 0),
            TitleMood.Bubbles => (In(8, 30) * near, 0.34, In(-90, 90), -In(0.45, 0.95) * h, In(14, 28) / near, 0),
            _ => (In(3, 8) * near, 0.65, In(-130, 130), In(0.6, 1.1) * h, In(12, 25) / near, 0),
        };
        var v = new DrawingVisual();
        var colour = mood switch
        {
            TitleMood.Embers => Mix(warm, Color.FromRgb(0xFF, 0xD9, 0x8A), r.NextDouble() * 0.7), TitleMood.Petals => Mix(_colour, Color.FromRgb(0xFF, 0xC4, 0xD6), 0.7),
            TitleMood.Confetti => new[] { _colour, white, Color.FromRgb(0x5B, 0xC8, 0xF5), Color.FromRgb(0xFF, 0x7E, 0xA8), Color.FromRgb(0xFF, 0xCF, 0x5A) }[r.Next(5)],
            TitleMood.Dust => Mix(_colour, Color.FromRgb(0xFF, 0xE9, 0xC4), 0.6), _ => Mix(_colour, white, 0.75),
        };
        var (x, y) = (In(0, w), mood is TitleMood.Stars ? In(0, h * 0.8) : mood is TitleMood.Dust ? In(0, h) : dy < 0 ? In(h * 0.55, h * 1.05) : In(-h * 0.15, h * 0.4));
        var (move, turn) = (new TranslateTransform(x, y), new RotateTransform(In(0, 360)));
        v.Transform = turns == 0 ? move : new TransformGroup { Children = { turn, move } };
        var time = TimeSpan.FromSeconds(seconds);
        var begun = TimeSpan.FromSeconds(-r.NextDouble() * seconds); // As if they had been there all along.
        Go(move, TranslateTransform.XProperty, new DoubleAnimation(x, x + dx, time) { EasingFunction = mood is TitleMood.Rain ? null : new SineEase { EasingMode = EasingMode.EaseInOut } });
        Go(move, TranslateTransform.YProperty, new DoubleAnimation(y, y + dy, time));
        if (turns != 0) Go(turn, RotateTransform.AngleProperty, new DoubleAnimation(turn.Angle, turn.Angle + 360 * turns, time));
        var shows = new DoubleAnimationUsingKeyFrames { Duration = time };
        foreach (var (at, o) in new[] { (0, 0.0), (0.18, 1), (mood is TitleMood.Stars ? 0.5 : 0.72, mood is TitleMood.Stars ? 0.45 : 1), (1, 0) })
            shows.KeyFrames.Add(new LinearDoubleKeyFrame(o * clear * (0.45 + 0.55 * near), KeyTime.FromPercent(at)));
        Timeline.SetDesiredFrameRate(shows, 30);
        (shows.BeginTime, shows.RepeatBehavior) = (begun, RepeatBehavior.Forever);
        using (var dc = v.RenderOpen())
        {
            dc.PushOpacity(0, shows.CreateClock());
            var fill = Frozen(new SolidColorBrush(colour));
            switch (mood)
            {
                case TitleMood.Petals:
                    dc.DrawGeometry(fill, null, Frozen(Geometry.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M0,{-size / 2} C{size * 0.6},{-size * 0.3} {size * 0.5},{size * 0.3} 0,{size / 2} C{-size * 0.35},{size * 0.2} {-size * 0.4},{-size * 0.25} 0,{-size / 2}Z"))));
                    break;
                case TitleMood.Confetti: dc.DrawRoundedRectangle(fill, null, new(-size / 2, -size / 4, size, size / 2), 1.5, 1.5); break;
                case TitleMood.Rain:
                    var streak = Frozen(new LinearGradientBrush(Color.FromArgb(0, colour.R, colour.G, colour.B), colour, 90));
                    dc.PushTransform(new RotateTransform(5));
                    dc.DrawRoundedRectangle(streak, null, new(-0.9, 0, 1.8, size), 0.9, 0.9);
                    dc.Pop();
                    break;
                case TitleMood.Bubbles:
                    dc.DrawEllipse(Frozen(new RadialGradientBrush(Color.FromArgb(0x10, colour.R, colour.G, colour.B), Color.FromArgb(0x70, colour.R, colour.G, colour.B))), Frozen(new Pen(fill, 1.2)), default, size, size);
                    dc.DrawEllipse(Brushes.White, null, new(-size * 0.38, -size * 0.42), size * 0.13, size * 0.1);
                    break;
                default:
                    // A soft light around a small bright point.
                    dc.DrawEllipse(Frozen(new RadialGradientBrush(Color.FromArgb(0x90, colour.R, colour.G, colour.B), Color.FromArgb(0, colour.R, colour.G, colour.B))), null, default, size * 2.4, size * 2.4);
                    dc.DrawEllipse(fill, null, default, size * 0.62, size * 0.62);
                    break;
            }
        }
        return v;

        void Go(Animatable what, DependencyProperty property, DoubleAnimation a)
        {
            Timeline.SetDesiredFrameRate(a, 30);
            (a.BeginTime, a.RepeatBehavior) = (begun, RepeatBehavior.Forever);
            what.BeginAnimation(property, a);
        }
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Color Mix(Color a, Color b, double k) => Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
}
