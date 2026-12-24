using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace VibeCast;

/// <summary>The moving picture behind the home page, and choosing one. See <see cref="HomeTheme"/> for those there are.</summary>
public sealed partial class Launcher
{
    /// <summary>A theme moves on longer than the soft lights: it is what people look at from the sofa. Then it comes to rest, to save power.</summary>
    private static readonly TimeSpan ThemeRests = TimeSpan.FromMinutes(10);

    private ThemeView _theme = null!;
    private OutsideView _outside = null!;
    /// <summary>The weather and the flights. The page Airplanes shows the same ones.</summary>
    internal Airspace Air { get; private set; } = null!;
    private readonly Grid _outsideBox = new() { IsHitTestVisible = false };
    private bool _themed, _themeRuns;
    private DateTime _themeDrawn;
    private readonly Rectangle _themeShade = new() { Opacity = 0, IsHitTestVisible = false };
    private Rectangle _shade = null!;

    /// <summary>Goes in between the artwork and the page.</summary>
    private void AddTheme(LinearGradientBrush shade)
    {
        Air = new Airspace(_shell.Settings);
        _outside = new OutsideView(Air);
        _theme = new ThemeView(_outside);
        _theme.Showing += on => { _themed = on; Uncover(); if (!on) { _artShown = null; Paint(0); } };
        _theme.IsVisibleChanged += (_, _) => { if (_theme.IsVisible) { _theme.Wake(); RunTheme(); } else { _theme.Leave(); _outside.Look(_theme.Theme, false, false); } };
        _theme.SizeChanged += (_, _) => KeepCard();
        // Lighter than over artwork: a theme is there to be seen. The rows still lie on calm ground.
        var light = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops = { new(Color.FromArgb(0x70, 10, 12, 15), 0), new(Color.FromArgb(0x2C, 10, 12, 15), 0.2), new(Color.FromArgb(0x34, 10, 12, 15), 0.5), new(Color.FromArgb(0xA8, 10, 12, 15), 0.72), new(Color.FromArgb(0xD8, 10, 12, 15), 1) },
        };
        light.Freeze();
        _themeShade.Fill = light;
        _shade = new Rectangle { Fill = shade };
        Children.Add(_theme);
        Children.Add(_shade);
        Children.Add(_themeShade);
        Children.Add(_outside.Names);
        _outsideBox.Margin = new Thickness(Side, 0, Side, 0);
        _outsideBox.Children.Add(_outside.Card);
        _theme.Take(HomeTheme.Of(Kept.Theme));
    }

    /// <summary>
    /// The words about the weather and the flights are kept as a picture with their soft shadow, which would otherwise be made anew for each picture of the theme.
    /// It has as many dots as they take on the screen.
    /// </summary>
    private void KeepCard()
    {
        var scale = ((LayoutTransform as ScaleTransform)?.ScaleY ?? 1) * VisualTreeHelper.GetDpi(this).DpiScaleY;
        if (_outside.Card.CacheMode is BitmapCache { RenderAtScale: var had } && had == scale) return;
        _outside.Card.CacheMode = new BitmapCache(scale) { SnapsToDevicePixels = true };
    }

    /// <summary>What is under a theme is not drawn while it covers everything, and the shade is the one that fits.</summary>
    private async void Uncover()
    {
        var choosing = _sheet is ThemePicker;
        ShadeTheme();
        Move(_themeShade, OpacityProperty, _themed && !choosing ? 1 : 0, _theme.Covered ? 1 : 500);
        if (_themed)
        {
            await Task.Delay(750); // It fades in over them.
            if (!_themed) return;
        }
        var under = _themed ? Visibility.Collapsed : Visibility.Visible;
        if (_glow.Visibility == under) return;
        _glow.Visibility = under;
        foreach (var a in _art) a.Visibility = under;
        var on = _drifting;
        Drift(false);
        Drift(on);
    }

    /// <summary>Down in the rows there are more small words, and less of the theme to see.</summary>
    private void ShadeTheme()
    {
        Move(_shade, OpacityProperty, !_themed ? 1 : _topHidden && _sheet is not ThemePicker ? 0.7 : 0, _theme.Covered ? 1 : 500);
        RunTheme();
    }

    /// <summary>Whether the theme moves just now.</summary>
    private void RunTheme()
    {
        _theme.Moves = _themeRuns = IsVisible && !Covering && !_leaving && _sheet is null or ThemePicker && DateTime.UtcNow - _touched < ThemeRests && Window.GetWindow(this)?.WindowState != WindowState.Minimized;
        _outside.Look(_theme.Theme, _theme.IsVisible && _themeRuns, _sheet is null && !_topHidden);
        if (DateTime.UtcNow - _themeDrawn < TimeSpan.FromMinutes(1)) return;
        _themeDrawn = DateTime.UtcNow;
        _theme.Refresh(); // The time of day goes on, also while it stands still.
    }

    /// <summary>The page makes way for the themes, which show behind a strip to choose from.</summary>
    public async void ChooseTheme()
    {
        if (Covering || _sheet is ThemePicker) return;
        PutDown();
        var over = _sheet is not null; // From the settings, with the page out of sight already.
        if (over) { _sheet!.Close(); _sheet = null; }
        _sheetPage.Children.Clear();
        var picker = new ThemePicker(HomeTheme.Of(Kept.Theme), theme => { _theme.Take(theme); RunTheme(); }, theme =>
        {
            Kept.Theme = theme.Id;
            Kept.Save();
            _theme.Take(theme);
            LeaveSheet();
        });
        _sheet = picker;
        var turn = ++_sheetTurn;
        _touched = DateTime.UtcNow;
        _sheetPage.Children.Add(picker);
        _sheetBox.BeginAnimation(OpacityProperty, null);
        _sheetBox.Opacity = 0;
        _sheetBox.Visibility = Visibility.Visible;
        _theme.Free = 1;
        ThemePainter.Prepare(HomeTheme.All.Where(t => t != HomeTheme.Classic));
        Drift(false);
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        if (turn != _sheetTurn) return;
        if (over) _stage.Visibility = Visibility.Hidden;
        else { AsOne(true); Step(_depth, Near, InTime); Move(_stage, OpacityProperty, 0, 240); }
        Uncover();
        Move(_sheetShade, OpacityProperty, 0, InTime);
        Step(_sheetDepth, 1, InTime, 50, from: Far);
        Move(_sheetBox, OpacityProperty, 1, OutTime, 100, from: 0);
        await Task.Delay(InTime + 80);
        if (turn != _sheetTurn) return;
        _stage.Visibility = Visibility.Hidden;
        AsOne(false);
    }

    /// <summary>Pictures of the themes that were only looked at are some hundred megabytes, which .NET would keep for a long time. The page does not wait for this.</summary>
    private static async Task TidyThemes()
    {
        await Task.Delay(3000); // The theme that stays is there by then.
        await Task.Run(() => GC.Collect(2, GCCollectionMode.Forced, false));
    }

#if DEBUG
    internal System.Windows.Media.Imaging.BitmapSource ThemeDrawn() => _theme.Drawn();
    internal string ThemeSays => _theme.Describe() + "\n" + _outside.Describe();
#endif
}
