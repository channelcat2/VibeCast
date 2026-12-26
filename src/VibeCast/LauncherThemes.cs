using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
        _theme.Showing += on => { _themed = on; KeepStage(); if (!on && ThemeView.Broken) { if (_sheet is PlanesScreen) LeaveSheet(); BuildChips(); } Uncover(); if (!on) { _artShown = null; Paint(0); } };
        _theme.IsVisibleChanged += (_, _) => { KeepStage(); if (_theme.IsVisible) { _theme.Wake(); RunTheme(); } else { _theme.Leave(); _outside.Look(_theme.Theme, false, false); } };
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
        Dress(HomeTheme.Of(Kept.Theme), false);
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
        var choosing = _sheet is ThemePicker or PlanesScreen;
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
        Move(_shade, OpacityProperty, !_themed ? 1 : _topHidden && _sheet is not (ThemePicker or PlanesScreen) ? 0.7 : 0, _theme.Covered ? 1 : 500);
        RunTheme();
    }

    /// <summary>Whether the theme moves just now.</summary>
    private void RunTheme()
    {
        _theme.Moves = _themeRuns = _sheet is PlanesScreen planes ? planes.Runs : IsVisible && !Covering && !_leaving && _sheet is null or ThemePicker && DateTime.UtcNow - _touched < ThemeRests && Window.GetWindow(this)?.WindowState != WindowState.Minimized;
        _outside.Look(_theme.Theme, _theme.IsVisible && _themeRuns, _sheet is null && !_topHidden);
        if (DateTime.UtcNow - _themeDrawn < TimeSpan.FromMinutes(1)) return;
        _themeDrawn = DateTime.UtcNow;
        _theme.Refresh(); // The time of day goes on, also while it stands still.
    }

    /// <summary>The menus look like the theme, see <see cref="MenuLooks"/>.</summary>
    private static void Dress(HomeTheme theme, bool moving = true) => Theming.Take(MenuLooks.Of(theme, ThemeView.Now.LocalDateTime, ThemeView.South), moving);
    /// <summary>A menu opens, and another day may have begun since the last one.</summary>
    internal void Dress() { if (_sheet is not ThemePicker) Dress(HomeTheme.Of(Kept.Theme), false); }

    /// <summary>The page makes way for the themes, which show behind a strip to choose from.</summary>
    public async void ChooseTheme()
    {
        if (Covering || _sheet is ThemePicker) return;
        PutDown();
        var over = _sheet is not null; // From the settings, with the page out of sight already.
        if (over) { _sheet!.Close(); _sheet = null; }
        _sheetPage.Children.Clear();
        var picker = new ThemePicker(HomeTheme.Of(Kept.Theme), theme => { _theme.Take(theme); Dress(theme); RunTheme(); }, theme =>
        {
            Kept.Theme = theme.Id;
            Kept.Save();
            _theme.Take(theme);
            Dress(theme);
            BuildChips();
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

    // ---- Airplanes ----

    private const double FreeTakes = 0.35;
    /// <summary>Somebody else in the party opened Airplanes, so its theme is there only for that.</summary>
    private bool _borrowed;
    private static readonly IEasingFunction Off = new CubicEase { EasingMode = EasingMode.EaseIn }, Lands = new QuinticEase { EasingMode = EasingMode.EaseOut };

    /// <summary>
    /// The page flies past the camera, and the sky behind it is the page Airplanes: the same picture goes on, with the same aircraft, while the camera
    /// goes to it.
    /// </summary>
    internal async void OpenPlanes()
    {
        if (Covering || _sheet is PlanesScreen || ThemeView.Broken) return;
        PutDown();
        var over = _sheet is not null;
        if (over) { _sheet!.Close(); _sheet = null; }
        _sheetPage.Children.Clear();
        _borrowed = _theme.Theme.Id != "planes";
        if (_borrowed) _theme.Take(HomeTheme.Of("planes"));
        (_theme.Fluent, _theme.FreeTakes, _theme.Free) = (true, 1.3, 1);
        var window = Window.GetWindow(this);
        var screen = new PlanesScreen(new(Air, () => IsVisible && !Covering && window?.WindowState != WindowState.Minimized, () => ((LayoutTransform as ScaleTransform)?.ScaleY ?? 1) * VisualTreeHelper.GetDpi(this).DpiScaleY,
            () => _shell.Open(new PlaceScreen(_shell)), _theme, _outside.Lend, () => { _theme.Outside = _outside; _outside.Return(); })) { Width = PageWidth, HorizontalAlignment = HorizontalAlignment.Center };
        screen.SetValue(Middle.BesideProperty, Middle.Beside(ActualWidth));
        var at = screen.Towards;
        _sheet = screen;
        var turn = ++_sheetTurn;
        _touched = DateTime.UtcNow;
        _sheetPage.Children.Add(screen);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) { _sheetDepth.BeginAnimation(p, null); _sheetDepth.SetValue(p, 1.0); }
        _sheetBox.BeginAnimation(OpacityProperty, null);
        (_sheetBox.Opacity, _sheetBox.Visibility) = (1, Visibility.Visible);
        Drift(false);
        Uncover();
        Sounds.Play(Cue.Open);
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        if (turn != _sheetTurn) return;
        screen.Enter();
        screen.OnShown();
        Move(_sheetShade, OpacityProperty, 0, InTime);
        if (over) _stage.Visibility = Visibility.Hidden;
        else
        {
            AsOne(true);
            _stage.RenderTransformOrigin = at; // Towards the aircraft.
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Move(_depth, p, 1.9, 720, ease: Off);
            Move(_stage, OpacityProperty, 0, 460, 160, ease: Off);
        }
        await Task.Delay(760);
        if (turn != _sheetTurn) return;
        _stage.Visibility = Visibility.Hidden;
        AsOne(false);
        _stage.RenderTransformOrigin = new(0.5, 0.5);
    }

    /// <summary>The same way back. The page takes the buttons at once.</summary>
    private async void LeavePlanes(PlanesScreen screen)
    {
        var at = screen.Towards;
        screen.Exit();
        _sheet = null;
        var turn = ++_sheetTurn;
        (_theme.FreeTakes, _theme.Free) = (1.0, 0);
        if (_borrowed) _theme.Take(HomeTheme.Of(Kept.Theme));
        _borrowed = false;
        Uncover();
        _stage.Visibility = Visibility.Visible;
        AsOne(true);
        _stage.RenderTransformOrigin = at;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Move(_depth, p, 1, 820, 120, 1.7, Lands);
        Move(_stage, OpacityProperty, 1, 420, 200, 0);
        await Task.Delay(1050);
        if (turn != _sheetTurn) return;
        _stage.RenderTransformOrigin = new(0.5, 0.5);
        Settled();
        Touch();
    }

    // ---- The arcade ----

    /// <summary>Where the machine with the claw stands in the picture: the page flies past it.</summary>
    private static readonly Point Claw = new(0.80, 0.50);
    /// <summary>The page is still out of sight, after one came back out of the arcade.</summary>
    private bool _returns;

    /// <summary>The page flies past the camera, and only the arcade is left. False when that is not what is behind the page.</summary>
    internal bool GiveWay()
    {
        if (Covering || !IsVisible || _sheet is not null || !_themed || _theme.Theme.Id != "arcade" || ThemeView.Broken) return false;
        PutDown();
        IsHitTestVisible = false;
        _touched = DateTime.UtcNow;
        _sheetTurn++;
        (_theme.FreeTakes, _theme.Free) = (Clears / 1000.0, 1);
        Drift(false);
        RunTheme();
        AsOne(true);
        _stage.RenderTransformOrigin = Claw;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Move(_depth, p, 1.9, 620, ease: Off);
        Move(_stage, OpacityProperty, 0, 340, 110, ease: Off);
        foreach (var s in new[] { _themeShade, _shade }) Move(s, OpacityProperty, 0, Clears);
        return true;
    }

    /// <summary>For whoever goes on from what the theme shows, once <see cref="GiveWay"/> has cleared the page away.</summary>
    internal CranePage.Backdrop Backdrop() => new(Cleared(), () => _theme.Seconds, () => _theme.Held = true);
    private async Task Cleared()
    {
        await Task.Delay(Clears + 40);
        for (var i = 0; i < 150 && !_theme.Clear && IsVisible; i++) await Task.Delay(10);
    }
    /// <summary>How long the page takes to get out of the way, in ms.</summary>
    private const int Clears = 460;

    /// <summary>Whether one could come back into the picture behind the page.</summary>
    internal bool CanTakeBack => _sheet is null && Kept.Theme == "arcade" && _theme.Theme.Id == "arcade" && !ThemeView.Broken;

    /// <summary>Shows only the arcade again, under whatever lies over it. Done when it is there.</summary>
    /// <param name="seconds">How long it has gone on by now.</param>
    internal async Task TakeBack(Func<double> seconds)
    {
        // Whoever lies over it is moving, and that goes on by itself. This thread is free in between, for presses.
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        Return();
        Vanish();
        (_theme.FreeTakes, _theme.Free) = (0.01, 1);
        RunTheme();
        for (var i = 0; i < 150 && _theme.Fresh && IsVisible; i++) await Task.Delay(10);
        _theme.Seconds = seconds();
        for (var i = 0; i < 100 && !_theme.Clear && IsVisible; i++) await Task.Delay(10);
        await Task.Delay(100); // The last of it has reached the screen.
        _theme.Seconds = seconds();
    }
    private void Vanish()
    {
        AsOne(true);
        foreach (var e in new UIElement[] { _stage, _themeShade, _shade, _sheetShade }) { e.BeginAnimation(OpacityProperty, null); e.Opacity = 0; }
    }

    /// <summary>One has come back: the page follows, the way it went.</summary>
    internal void Follows()
    {
        Vanish();
        (_returns, IsHitTestVisible) = (true, true);
    }

    private async void FlyIn()
    {
        _returns = false;
        var turn = ++_sheetTurn;
        _theme.Held = false;
        (_theme.FreeTakes, _theme.Free) = (1.0, 0);
        FocusLeft();
        ShadeTheme();
        Uncover();
        _stage.Visibility = Visibility.Visible;
        AsOne(true);
        _stage.RenderTransformOrigin = Claw;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Move(_depth, p, 1, 700, 0, 1.7, Lands);
        Move(_stage, OpacityProperty, 1, 380, 40, 0);
        await Task.Delay(760);
        if (turn != _sheetTurn) return;
        _stage.RenderTransformOrigin = new(0.5, 0.5);
        Settled();
    }

    /// <summary>Pictures of the themes that were only looked at are some hundred megabytes, which .NET would keep for a long time. The page does not wait for this.</summary>
    private static async Task TidyThemes()
    {
        await Task.Delay(1000); // The theme that stays is there by the time this begins.
        Lean.Left();
    }

#if DEBUG
    /// <summary>For tools/Smooth.</summary>
    internal ThemeView ThemeOn => _theme;
    internal System.Windows.Media.Imaging.BitmapSource ThemeDrawn() => _theme.Drawn();
    internal string ThemeSays => _theme.Describe() + "\n" + _outside.Describe();
#endif
}
