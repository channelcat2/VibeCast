using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The first thing somebody new sees: the plugins as large cards, with those that suit this PC chosen already. One press fetches them all, in sight,
/// and the home page takes over with whatever they added. It comes once, and never to those who used VibeCast before. See <see cref="Settings.WelcomeDue"/>.
/// </summary>
internal sealed class PluginWelcome : Grid
{
    private const double Wide = 332, Gap = 26, Side = 70, CardsTop = 372;
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut }, In = new CubicEase { EasingMode = EasingMode.EaseIn },
        Gently = new CubicEase { EasingMode = EasingMode.EaseInOut }, Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }, Swing = new SineEase { EasingMode = EasingMode.EaseInOut };

    private enum Stage { Looking, Choosing, Fetching, Done, Failed }

    private readonly PluginManager _all;
    private readonly Func<Visual, (Point Centre, double Size)> _logoPlace;
    private readonly Action<string, string> _tell;
    private readonly Action _begun, _left;
    private readonly Rectangle _back = new() { Fill = Ui.Background };
    private readonly Rectangle _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0x78, 14, 16, 19)), IsHitTestVisible = false };
    private readonly Canvas _glow = new();
    private readonly List<(RadialGradientBrush Brush, byte Alpha)> _lights = [];
    private readonly Grid _page = new() { RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _pageSize = new();
    private readonly Canvas _top = new(), _cards = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Viewbox _logo;
    private readonly TextBlock _name = Ui.Label("VibeCast", 34, bold: true);
    private readonly TextBlock _title = Middling(Ui.Label("", 64, bold: true)), _detail = Middling(Ui.Label("", 28, Ui.Dim, maxWidth: 1300)), _hint = Middling(Ui.Label("", 22, Ui.Dim, maxWidth: 1300));
    private readonly ChipRow _buttons = new() { HoverFocus = true, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<Pick> _picks = [];
    private readonly Dictionary<string, string> _problems = [];
    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromMinutes(1) };
    private Stage _stage;
    private bool _onButtons;
    private int _index;
    private long _opened;
    private string _chips = "";

    public bool IsOpen { get; private set; }

    /// <param name="logoPlace">Where the home page has its mark, on the layer it is given. The one here lies right over it, so that it stays when this page goes.</param>
    /// <param name="tell">Says something once this page is gone: a title and a sentence.</param>
    /// <param name="begun">Somebody has chosen, so this need not come again.</param>
    /// <param name="left">This page is on its way out, and the home page may come.</param>
    public PluginWelcome(PluginManager all, Func<Visual, (Point, double)> logoPlace, Action<string, string> tell, Action begun, Action left)
    {
        (_all, _logoPlace, _tell, _begun, _left) = (all, logoPlace, tell, begun, left);
        Visibility = Visibility.Collapsed;
        ClipToBounds = true;
        Children.Add(_back);
        Light(1900, 0xC8, -0.15, -0.7, 220, 23);
        Light(1700, 0xA8, 0.6, -0.45, -260, 31);
        Light(1500, 0x70, 0.25, 0.4, 300, 27);
        Children.Add(_glow);
        Children.Add(_shade);

        _logo = Ui.Logo(50);
        _top.Children.Add(_logo);
        _top.Children.Add(_name);
        Children.Add(_top);

        _title.Margin = new Thickness(0, 150, 0, 0);
        _detail.Margin = new Thickness(0, 246, 0, 0);
        _hint.Margin = new Thickness(0, CardsTop + Pick.Tall + 54, 0, 0);
        _buttons.Margin = new Thickness(0, CardsTop + Pick.Tall + 118, 0, 0);
        _buttons.VerticalAlignment = VerticalAlignment.Top;
        _cards.Margin = new Thickness(0, CardsTop, 0, 0);
        foreach (var e in new FrameworkElement[] { _title, _detail, _cards, _hint, _buttons }) _page.Children.Add(e);
        foreach (var e in new UIElement[] { _title, _detail, _hint, _buttons }) e.RenderTransform = new TranslateTransform();
        _page.RenderTransform = _pageSize;
        Children.Add(_page);

        _buttons.Clicked += () => Go(true);
        InHand.While(this, () => { if (IsOpen) SayHint(); });
        SizeChanged += (_, _) =>
        {
            _page.MaxWidth = Middle.Beside(ActualWidth) > 0 ? Middle.Width : double.PositiveInfinity;
            foreach (Ellipse e in _glow.Children) { var at = (Point)e.Tag; Canvas.SetLeft(e, at.X * ActualWidth); Canvas.SetTop(e, at.Y * ActualHeight); }
            PlaceLogo();
            LoadPictures();
            Place(0);
        };
        MouseLeftButtonUp += (_, e) => e.Handled = true;
        MouseRightButtonUp += (_, e) => e.Handled = true;
        _rest.Tick += (_, _) => { _rest.Stop(); foreach (var p in _picks) p.Light.Running = false; }; // Nobody is there.
    }

    private static TextBlock Middling(TextBlock t)
    {
        (t.HorizontalAlignment, t.VerticalAlignment, t.TextAlignment, t.IsHitTestVisible) = (HorizontalAlignment.Center, VerticalAlignment.Top, TextAlignment.Center, false);
        return t;
    }

    // ---- What suits this PC ----

    /// <summary>What a plugin is in a few words, how it looks, and what to do once it is here. One that is not known here shows what the list says of it.</summary>
    private sealed record About(string Words, string Next, uint Deep, uint Bright, uint Second, int Order, Func<bool>? Suits = null, string Why = "");

    private static readonly Dictionary<string, About> Known = new()
    {
        ["steam"] = new("Play your Steam games from the couch, and install more.", "Added to your home page.", 0x0B1A33, 0x2A78B8, 0x3FB6E0, 1, HasSteam, "Steam is on this PC"),
        ["xbox"] = new("Your PC games from the Xbox app, and all of Game Pass.", "Added to your home page.", 0x0B3D0B, 0x2E9E2E, 0x9BE09B, 2, HasXboxGames, "Xbox games are on this PC"),
        ["filters"] = new("Visual effects for films and online videos, such as a CRT television or cinema colours.", "Choose Filter in the menu while a film or a YouTube video plays.", 0x3A0F3F, 0xC23A78, 0xF2A03D, 3, () => true, "Good with every film"),
        ["retro"] = new("Your own classic games, in a game room with the real consoles.", "Open it on the home page and choose the folder with your games.", 0x2B1B5A, 0x7E62C9, 0xB9A7EE, 4),
        ["assistant"] = new("Say what you're in the mood for, and Claude, ChatGPT, Gemini or Grok helps you choose.", "Choose who answers in Settings > Plugins.", 0x1B1030, 0x6C5CE7, 0xF2A65C, 5),
        ["reelhound"] = new("Downloads into Plex, for those who run the Reelhound bot.", "Connect it in Settings > Plugins.", 0x052C3A, 0x12A596, 0x2C6BE0, 100),
    };

    /// <summary>Asks Windows only whether it is there. Nothing leaves this PC.</summary>
    private static bool HasSteam()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return key?.GetValue("SteamPath") is string folder && System.IO.File.Exists(System.IO.Path.Combine(folder, "steam.exe"));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { return false; }
    }

    private static bool HasXboxGames()
    {
        try { using var games = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\GamingServices\GameConfig"); return games?.SubKeyCount > 0; }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    // ---- Coming and going ----

    /// <summary>For the mark that flies in from the opening.</summary>
    public bool ShowsLogo { set => _logo.Opacity = value ? 1 : 0; }

    public void Open()
    {
        IsOpen = true;
        _opened = Environment.TickCount64;
        Visibility = Visibility.Visible;
        UpdateLayout();
        PlaceLogo();
        Tint(Look.Rgb(0x8B3DFF), Look.Rgb(0xFF2E7E), Look.Rgb(0xE5A00D));
        Ui.Move(_glow, OpacityProperty, 1, 900, from: 0);
        Ui.Move(_name, OpacityProperty, 1, 500, 200, from: 0);
        Drift();
        _all.Changed += Follow;
        Show(Stage.Looking);
        if (_all.Registry is null && _all.ListProblem is null) _ = Ask();
        else Follow();
        Touch();

        async Task Ask()
        {
            await Task.Delay(100);
            if (_all.Registry is null) await _all.Refresh(); // Asked for already as VibeCast started, but it may have been too early for the network.
        }
    }

    /// <summary>Makes way for the home page. What is still being fetched goes on arriving.</summary>
    /// <param name="atOnce">Something else is opened, and has a movement of its own.</param>
    public async void Close(bool atOnce = false)
    {
        if (!IsOpen) return;
        IsOpen = false;
        IsHitTestVisible = false;
        _rest.Stop();
        _all.Changed -= Follow;
        foreach (var p in _picks) p.Light.Running = false;
        _left();
        if (!atOnce)
        {
            Ui.Move(_page, OpacityProperty, 0, 240);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_pageSize, p, 1.05, 300, ease: In);
            foreach (var e in new UIElement[] { _back, _glow, _shade }) Ui.Move(e, OpacityProperty, 0, 420, 90);
            foreach (var e in new UIElement[] { _logo, _name }) Ui.Move(e, OpacityProperty, 0, 160, 480); // The one of the home page is under it by then.
            await Task.Delay(660);
        }
        Visibility = Visibility.Collapsed;
        foreach (Ellipse e in _glow.Children) foreach (var p in new[] { TranslateTransform.XProperty, TranslateTransform.YProperty }) e.RenderTransform.BeginAnimation(p, null);
        (Parent as Panel)?.Children.Remove(this);
    }

    private void PlaceLogo()
    {
        if (ActualWidth <= 0 || !IsVisible) return;
        var (at, size) = _logoPlace(this);
        (_logo.Width, _logo.Height) = (size, size);
        Canvas.SetLeft(_logo, at.X - size / 2);
        Canvas.SetTop(_logo, at.Y - size / 2);
        _name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_name, at.X + size / 2 + 10);
        Canvas.SetTop(_name, at.Y - _name.DesiredSize.Height / 2);
    }

    // ---- The steps ----

    /// <summary>The list of plugins has come, or something about one of them is different.</summary>
    private void Follow()
    {
        if (!IsOpen) return;
        if (_stage is Stage.Looking or Stage.Failed)
        {
            if (_all.Registry is not null) { Fill(); if (_picks.Count == 0) Close(); else Show(Stage.Choosing); }
            else if (_all.ListProblem is not null) Show(Stage.Failed);
            return;
        }
        if (_stage == Stage.Fetching) Paint();
    }

    private void Fill()
    {
        foreach (var (p, about) in _all.Registry!.Plugins.Where(p => p.Newest(PluginApi.Oldest, PluginApi.Version) is not null && _all.Installed.All(m => m.Id != p.Id))
                     .Select(p => (p, About: Known.GetValueOrDefault(p.Id) ?? new About(p.Description, "It's ready to use.", 0x1B2333, 0x4A5F8C, 0xE5A00D, 50))))
        {
            // Only what can really be had, together with what it needs.
            var (fetch, problem) = Plugins.Plan(_all.Registry, new Dictionary<string, string>(), p.Id, PluginApi.Oldest, PluginApi.Version);
            if (problem is not null) continue;
            var suits = about.Suits?.Invoke() == true;
            _picks.Add(new Pick(p, about, suits, fetch.Where(f => f.Plugin.Id != p.Id).Select(f => f.Plugin.Id).ToList(), fetch.First(f => f.Plugin.Id == p.Id).Release.Size) { Chosen = suits });
        }
        // What suits this PC comes first.
        _picks.Sort((a, b) => (a.Suits ? 0 : 1, a.Order).CompareTo((b.Suits ? 0 : 1, b.Order)));
        foreach (var pick in _picks)
        {
            Panel.SetZIndex(pick.Halo, -1);
            _cards.Children.Add(pick.Halo);
            _cards.Children.Add(pick);
            pick.MouseMove += (_, _) => { if (!Pointer.Hidden && _stage == Stage.Choosing && (_onButtons || Shown[_index] != pick)) { Touch(); _index = Shown.IndexOf(pick); Go(false, false); } };
            pick.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_stage != Stage.Choosing) return;
                Touch();
                _index = Shown.IndexOf(pick);
                Go(false, false);
                Toggle(pick);
            };
        }
        LoadPictures();
        Along();
        for (var i = 0; i < _picks.Count; i++) _picks[i].Rise(120 + 90 * i);
    }

    private List<Pick> Shown => _stage is Stage.Fetching or Stage.Done ? _picks.Where(p => p.Wanted).ToList() : _picks;

    private void Show(Stage stage)
    {
        var first = _title.Text == "";
        _stage = stage;
        switch (stage)
        {
            case Stage.Looking:
                Say("Welcome to VibeCast", "Looking for plugins that suit this PC…", first);
                Chips([("Not now", () => Leave())]);
                Go(true, false);
                break;
            case Stage.Failed:
                Say("Welcome to VibeCast", $"{_all.ListProblem} You can add plugins any time in Settings > Plugins.", first);
                Chips([("Go to home page", () => Leave()), ("Try again", () => { Show(Stage.Looking); _ = _all.Refresh(); })]);
                Go(true, false);
                break;
            case Stage.Choosing:
                Say("Welcome to VibeCast", "Choose the plugins you want. You can change this any time in Settings > Plugins.", first);
                _index = 0;
                Place(0);
                Offer();
                Go(false, false);
                break;
            case Stage.Fetching:
                Say("Installing plugins", "You can start now. The installation continues in the background.", first);
                Chips([("Go to home page", () => Leave())]);
                Place(620);
                Go(true, false);
                break;
            case Stage.Done:
                var bad = _problems.Count;
                Say(bad == 0 ? "You're all set" : bad == Shown.Count ? "Couldn't install plugins" : "Some plugins couldn't be installed", bad == 0 ? "Have fun." : _problems.Values.First() + " You can also add " + (bad == 1 ? "it" : "them") + " later in Settings > Plugins.", first);
                Chips(bad == 0 ? [("Start", () => Leave())] : [("Try again", () => Fetch()), ("Go to home page", () => Leave())]);
                Go(true, false);
                if (bad == 0) { Sounds.Play(Cue.Open); foreach (var (p, i) in Shown.Select((p, i) => (p, i))) p.Cheer(120 * i); }
                break;
        }
        SayHint();
    }

    private void Say(string title, string detail, bool first)
    {
        foreach (var (block, text, delay) in new[] { (_title, title, 0), (_detail, detail, 90) })
        {
            if (block.Text == text) continue;
            block.Text = text;
            Ui.Move(block, OpacityProperty, 1, 420, delay + (first ? 150 : 0), from: 0);
            Ui.Move(block.RenderTransform, TranslateTransform.YProperty, 0, 560, delay + (first ? 150 : 0), from: 30);
        }
    }

    private void SayHint()
    {
        var text = _stage != Stage.Choosing ? "" : InHand.Say("Press OK to select or clear a plugin.");
        if (_hint.Text == text) return;
        _hint.Text = text;
        Ui.Move(_hint, OpacityProperty, 1, 420, 500, from: 0);
    }

    private void Chips((string Label, Action Do)[] all)
    {
        var key = string.Join("|", all.Select(a => a.Label));
        if (key == _chips) return;
        var rise = _chips == "" || _stage != Stage.Choosing || _shownStage != _stage;
        (_chips, _shownStage) = (key, _stage);
        var at = _buttons.Index;
        _buttons.Clear();
        foreach (var (label, act) in all) _buttons.Add(label, act, 28);
        ((Chip)_buttons.Children[^1]).Margin = new Thickness(0);
        if (!rise) { _buttons.Focus(at); return; }
        Ui.Move(_buttons, OpacityProperty, 1, 420, 260, from: 0);
        Ui.Move(_buttons.RenderTransform, TranslateTransform.YProperty, 0, 560, 260, from: 30);
    }
    private Stage _shownStage;

    /// <summary>The buttons under the cards, which say what is going to happen.</summary>
    private void Offer()
    {
        var chosen = _picks.Where(p => p.Wanted).ToList();
        Chips(chosen.Count == 0 ? [("Continue without plugins", () => Leave())]
            : [(chosen.Count == 1 ? $"Add {chosen[0].Title}" : $"Add {chosen.Count} plugins", () => Fetch()), ("Not now", () => Leave())]);
    }

    private void Toggle(Pick pick)
    {
        pick.Chosen = !pick.Chosen;
        Along();
        Offer();
    }

    /// <summary>What others need comes along with them, and the cards say so.</summary>
    private void Along()
    {
        var needed = _picks.Where(p => p.Chosen).SelectMany(p => p.Needs.Select(n => (Id: n, By: p.Title))).ToList();
        foreach (var p in _picks) p.Along = needed.FirstOrDefault(n => n.Id == p.Entry.Id).By;
    }

    private void Leave() { _begun(); Close(); }

    private async void Fetch()
    {
        _begun();
        foreach (var id in _problems.Keys.ToList()) _problems.Remove(id);
        // The small ones first, so that something is ready soon.
        var chosen = _picks.Where(p => p.Chosen && !_all.Runs(p.Entry.Id)).OrderBy(p => p.Size).ToList();
        foreach (var p in _picks) p.Begin();
        Show(Stage.Fetching);
        await Task.Delay(700); // The cards come together first.
        foreach (var p in chosen)
        {
            var id = p.Entry.Id;
            while (_all.Fetching is not null) await Task.Delay(200); // The hourly look may be at it.
            if ((_all.Runs(id) ? null : await _all.Add(id) ?? _all.Problem(id)) is { } problem) _problems[id] = problem;
            if (!IsOpen) continue;
            Paint();
            await Task.Delay(450); // Long enough to see that it is done.
        }
        if (IsOpen) { await Task.Delay(500); if (IsOpen) Show(Stage.Done); }
        else if (_problems.Count > 0) _tell(_problems.Count == 1 ? $"{_all.NameOf(_problems.Keys.First())} couldn't be added" : "Some plugins couldn't be added", "Try again in Settings > Plugins.");
    }

    /// <summary>How far each one is.</summary>
    private void Paint()
    {
        foreach (var p in Shown)
        {
            var id = p.Entry.Id;
            if (_problems.ContainsKey(id)) p.Fail();
            else if (_all.Runs(id)) p.Finish();
            else if (_all.Fetching is { } f && f.Id == id) p.Progress(f.Share);
        }
    }

    // ---- Highlight ----

    /// <summary>To the cards or to the buttons.</summary>
    private void Go(bool buttons, bool sound = true)
    {
        _onButtons = buttons || _stage != Stage.Choosing;
        _buttons.Active = _onButtons;
        if (sound) Sounds.Play(Cue.Move);
        foreach (var p in _picks) p.SetFocus(!_onButtons && Shown.IndexOf(p) == _index);
        if (_stage == Stage.Choosing && _index < _picks.Count) { var a = _picks[_index].Colours; Tint(a.Bright, a.Second, a.Deep); }
        Place(320);
    }

    /// <summary>Puts the cards beside each other in the middle. More than fit slide along with the highlight.</summary>
    private void Place(int ms)
    {
        var shown = Shown;
        var width = _page.ActualWidth;
        if (shown.Count == 0 || width <= 0) return;
        var (all, room) = (shown.Count * (Wide + Gap) - Gap, width - 2 * Side);
        var from = all <= room ? (width - all) / 2 : Side - Math.Clamp(Math.Min(_index, shown.Count - 1) * (Wide + Gap) + Wide / 2 - room / 2, 0, all - room);
        for (var i = 0; i < shown.Count; i++) shown[i].MoveTo(from + i * (Wide + Gap), ms);
        foreach (var p in _picks.Except(shown)) p.Go();
    }

    public void OnNav(Nav key)
    {
        Touch();
        if (key is Nav.Back or Nav.Escape) { Leave(); return; }
        // A press that was meant to skip the opening must not choose anything.
        if (Environment.TickCount64 - _opened < 900) return;
        if (_onButtons)
        {
            if (key == Nav.Up && _stage == Stage.Choosing) Go(false);
            else _buttons.OnNav(key);
            return;
        }
        switch (key)
        {
            case Nav.Left when _index > 0: _index--; Go(false); break;
            case Nav.Right when _index < _picks.Count - 1: _index++; Go(false); break;
            case Nav.Down: _buttons.Focus(0); Go(true); break;
            case Nav.Select when _stage == Stage.Choosing: Toggle(_picks[_index]); break;
        }
    }

    private void Touch()
    {
        _rest.Stop();
        _rest.Start();
        foreach (var p in _picks) p.Light.Running = p.On;
    }

#if DEBUG
    /// <summary>For checks.</summary>
    internal string Describe() => $"welcome open={IsOpen} {_stage} \"{_title.Text}\" on {(_onButtons ? "button " + ((Chip)_buttons.Children[_buttons.Index]).Label : _index < _picks.Count ? _picks[_index].Title : "nothing")}, buttons {_chips}, "
        + string.Join(", ", _picks.Select(p => $"{p.Entry.Id}{(p.Chosen ? "+" : "")}{(p.Along is not null ? "~" : "")} \"{p.Says}\"")) + (_problems.Count > 0 ? "; " + string.Join(", ", _problems.Values) : "");
#endif

    // ---- The lights behind it ----

    private void Light(double size, byte alpha, double left, double top, double by, int seconds)
    {
        var brush = new RadialGradientBrush { GradientStops = { new(Colors.Transparent, 0), new(Colors.Transparent, 0.45), new(Colors.Transparent, 1) } };
        _glow.Children.Add(new Ellipse { Width = size, Height = size, Fill = brush, RenderTransform = new TranslateTransform(-by, by / 2), Tag = new Point(left, top), IsHitTestVisible = false });
        _lights.Add((brush, alpha));
        _seconds.Add((by, seconds));
    }
    private readonly List<(double By, int Seconds)> _seconds = [];

    /// <summary>They wander for some minutes, then come to rest.</summary>
    private void Drift()
    {
        if (!Launcher.Rich) return;
        for (var i = 0; i < _seconds.Count; i++)
            foreach (var (property, by, seconds) in new[] { (TranslateTransform.XProperty, _seconds[i].By, _seconds[i].Seconds * 0.6), (TranslateTransform.YProperty, -_seconds[i].By / 2, _seconds[i].Seconds * 0.4) })
            {
                var a = new DoubleAnimation(-by, by, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(TimeSpan.FromMinutes(3)), EasingFunction = Swing };
                Timeline.SetDesiredFrameRate(a, 20);
                _glow.Children[i].RenderTransform.BeginAnimation(property, a);
            }
    }

    private void Tint(params Color[] to)
    {
        for (var i = 0; i < _lights.Count; i++)
        {
            var ((brush, alpha), c) = (_lights[i], to[i]);
            byte[] alphas = [alpha, (byte)(alpha * 0.4), 0];
            for (var s = 0; s < 3; s++)
                brush.GradientStops[s].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(alphas[s], c.R, c.G, c.B), TimeSpan.FromMilliseconds(700)) { EasingFunction = Out });
        }
    }

    private void LoadPictures()
    {
        if (ActualHeight <= 0) return;
        var pixels = (int)Math.Min(800, Math.Ceiling(Pick.ArtWide * 1.1 * ((LayoutTransform as ScaleTransform)?.ScaleY ?? 1) * VisualTreeHelper.GetDpi(this).DpiScaleY / 40) * 40);
        foreach (var p in _picks) p.Load(pixels);
    }

    // ---- One plugin ----

    private sealed class Pick : Grid
    {
        public const double Tall = 408, ArtWide = Wide + 28;
        private const double ArtTall = 212, Ring = 104;
        private static readonly double Around = Math.PI * (Ring - 9) / 9; // The length of the ring, in widths of its line.

        private readonly ScaleTransform _size = new(), _backSize = new(), _frontSize = new(), _badgeSize = new(), _ringSize = new(), _burstSize = new();
        private readonly TranslateTransform _place = new(), _lift = new(), _sheen = new(-320, 0);
        private readonly Image _back, _front;
        private readonly Rectangle _dim = new() { Fill = Ui.Background, Opacity = 0.35 };
        private readonly Border _frame;
        private readonly Ellipse _badge = new() { Width = 46, Height = 46, StrokeThickness = 2.5, Stroke = Brushes.White };
        private readonly SolidColorBrush _badgeFill = new(Color.FromArgb(0xA0, 14, 16, 19));
        private readonly Path _check;
        private readonly Ellipse _share, _burst;
        private readonly Grid _wait;
        private readonly Path _waitMark;
        private readonly TextBlock _foot = Ui.Label("", 20, Ui.Dim), _words;
        private readonly About _about;
        private int _pixels;
        private bool _chosen, _placed, _gone, _done, _failed;
        private string? _along;

        public PluginEntry Entry { get; }
        public string Title => Entry.Name;
        public int Order => _about.Order;
        public bool Suits { get; }
        public List<string> Needs { get; }
        public long Size { get; }
        public RingLight Light { get; }
        /// <summary>The light around it, which lies under all cards.</summary>
        public Rectangle Halo { get; }
        public bool On { get; private set; }
        public (Color Deep, Color Bright, Color Second) Colours { get; }
        public bool Wanted => Chosen || Along is not null;
        public string Says => _foot.Text;

        public Pick(PluginEntry entry, About about, bool suits, List<string> needs, long size)
        {
            (Entry, _about, Suits, Needs, Size) = (entry, about, suits, needs, size);
            Colours = (Look.Rgb(about.Deep), Look.Rgb(about.Bright), Look.Rgb(about.Second));
            var look = new Look(entry.Name, "", Colours.Deep, Colours.Bright, Colours.Second, []);
            (Width, Height, Cursor) = (Wide, Tall, Cursors.Hand);
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = new TransformGroup { Children = { _size, _lift, _place } };

            var c = Colours.Bright;
            var light = new RadialGradientBrush(Color.FromArgb(0xB0, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
            light.Freeze();
            Halo = new Rectangle { Fill = light, Width = Wide + 280, Height = Tall + 260, Margin = new Thickness(-140, -130, 0, 0), Opacity = 0, IsHitTestVisible = false, RenderTransform = _place };

            Image Layer(Transform size)
            {
                var i = new Image { Width = ArtWide, Height = ArtWide * 530 / 800, Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.6, 0.5), RenderTransform = size };
                Canvas.SetLeft(i, (Wide - ArtWide) / 2);
                Canvas.SetTop(i, (ArtTall - ArtWide * 530 / 800) / 2);
                return i;
            }
            (_back, _front) = (Layer(_backSize), Layer(_frontSize));

            var mark = MenuIcons.Draw(entry.Icon ?? MenuIcons.Plugin, 52, Brushes.White, 1.9);
            (mark.HorizontalAlignment, mark.VerticalAlignment, mark.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(24, 0, 0, 20));
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0.6, 0.2) };
            var d = Colours.Deep;
            foreach (var (at, alpha) in new[] { (0, (byte)0xD0), (0.5, (byte)0x60), (1.0, (byte)0) }) shade.GradientStops.Add(new(Color.FromArgb(alpha, d.R, d.G, d.B), at));
            shade.Freeze();

            // The ring that fills while it is fetched, over the darkened picture.
            Ellipse Circle(Brush line, double width, Transform? turn = null) => new() { Width = Ring, Height = Ring, Stroke = line, StrokeThickness = width, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = turn ?? Transform.Identity };
            _share = Circle(Ui.Accent, 9, new RotateTransform(-90));
            (_share.StrokeDashArray, _share.StrokeDashOffset, _share.StrokeDashCap) = ([Around, Around * 2], Around, PenLineCap.Round);
            _share.Opacity = 0;
            _burst = Circle(new SolidColorBrush(Colours.Second), 5, _burstSize);
            _burst.Opacity = 0;
            _waitMark = Stroke("M7 12.6L10.6 16.2 17.2 8.6", 46);
            _wait = new Grid
            {
                Width = Ring, Height = Ring, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0, IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _ringSize,
                Children = { new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0x90, 14, 16, 19)) }, Circle(new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), 9), _share, _waitMark },
            };

            _badge.Fill = _badgeFill;
            _check = Stroke("M7 12.6L10.6 16.2 17.2 8.6", 34);
            var badge = new Grid
            {
                Width = 46, Height = 46, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 16, 0),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _badgeSize, Children = { _badge, _check },
            };
            _corner = badge;

            var shine = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
                GradientStops = { new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(0x40, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 1) },
            };
            shine.Freeze();
            var picture = new Grid { Height = ArtTall, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true, Children = { new Rectangle { Fill = look.Fill() }, new Canvas { Children = { _back, _front } }, new Rectangle { Fill = shade }, mark, _dim } };
            _words = Ui.Label(about.Words, 21, new SolidColorBrush(Color.FromRgb(0xCD, 0xD2, 0xDA)));
            (_words.Height, _words.TextTrimming) = (90, TextTrimming.WordEllipsis);
            var words = Ui.Stack(Ui.Label(entry.Name, 29, bold: true), _words.Margin(0, 6, 0, 0));
            words.Margin = new Thickness(24, ArtTall + 14, 20, 0);
            (_foot.VerticalAlignment, _foot.Margin) = (VerticalAlignment.Bottom, new Thickness(24, 0, 20, 18));
            var round = new RectangleGeometry(new Rect(0, 0, Wide, Tall), 24, 24);
            round.Freeze();
            var body = new Grid
            {
                Clip = round,
                Children =
                {
                    new Rectangle { Fill = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x1F)) }, picture, words, _foot,
                    new Canvas { IsHitTestVisible = false, Children = { new Rectangle { Width = 190, Height = Tall + 60, Fill = shine, RenderTransform = new TransformGroup { Children = { new SkewTransform(-18, 0), _sheen } } } } },
                },
            };
            var edge = new LinearGradientBrush(Color.FromArgb(0x50, 255, 255, 255), Color.FromArgb(0x10, 255, 255, 255), 90);
            edge.Freeze();
            Light = new RingLight(Colors.White, Color.FromRgb((byte)((c.R + 60) / 1.24), (byte)((c.G + 60) / 1.24), (byte)((c.B + 60) / 1.24)));
            _frame = new Border { BorderBrush = Light.Brush, BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(31), Margin = new Thickness(-8), Opacity = 0, IsHitTestVisible = false };
            Children.Add(body);
            Children.Add(new Rectangle { Stroke = edge, StrokeThickness = 1.5, RadiusX = 24, RadiusY = 24, IsHitTestVisible = false });
            Children.Add(new Grid { Height = ArtTall, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Children = { new Grid { Width = Ring, Height = Ring, Children = { _burst } }, _wait } });
            Children.Add(badge);
            Children.Add(_frame);
            Opacity = 0;
            Paint(false);
        }
        private readonly Grid _corner;

        private const double CheckLength = 17; // Longer than the tick, in widths of the drawing.
        /// <summary>A tick that can draw itself.</summary>
        private static Path Stroke(string shape, double size)
        {
            var p = MenuIcons.Draw(shape, size, Ui.OnAccent, 2.8);
            (p.HorizontalAlignment, p.StrokeDashArray, p.StrokeDashOffset, p.Opacity) = (HorizontalAlignment.Center, [CheckLength, CheckLength], CheckLength, 0);
            return p;
        }

        private static void Draw(Path tick, bool on, int delay = 0)
        {
            Ui.Move(tick, OpacityProperty, on ? 1 : 0, on ? 40 : 120, delay);
            if (on) Ui.Move(tick, Shape.StrokeDashOffsetProperty, 0, 460, delay, from: CheckLength);
        }

        private static void Scale(ScaleTransform s, double to, int ms, int delay = 0, double? from = null, IEasingFunction? ease = null)
        {
            Ui.Move(s, ScaleTransform.ScaleXProperty, to, ms, delay, from, ease);
            Ui.Move(s, ScaleTransform.ScaleYProperty, to, ms, delay, from, ease);
        }

        public bool Chosen { get => _chosen; set { if (_chosen == value) return; _chosen = value; Paint(true); } }
        /// <summary>The plugin that needs this one, which then comes along whether it was picked or not.</summary>
        public string? Along { get => _along; set { if (_along == value) return; _along = value; Paint(true); } }
        private bool _ticked;

        private void Paint(bool moving)
        {
            Tell(Chosen ? Suits ? _about.Why : $"Selected  ·  {Megabytes}" : Along is { } by ? $"Required by {by}" : Suits ? _about.Why : Megabytes, Wanted ? Ui.Accent : Ui.Dim);
            Ui.Move(_dim, OpacityProperty, On || Wanted ? 0 : 0.35, 240);
            if (_ticked == Wanted) return;
            _ticked = Wanted;
            var accent = ((SolidColorBrush)Ui.Accent).Color;
            _badgeFill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Wanted ? accent : Color.FromArgb(0xA0, 14, 16, 19), TimeSpan.FromMilliseconds(200)));
            _badge.Stroke = Wanted ? Ui.Accent : Brushes.White;
            Draw(_check, Wanted, moving ? 60 : 700);
            if (moving) Scale(_badgeSize, 1, 420, from: Wanted ? 0.6 : 0.85, ease: Spring);
        }

        private string Megabytes => Size < 1 << 20 ? "Under 1 MB" : $"{Size >> 20} MB";
        private void Tell(string text, Brush colour) { if (_foot.Text != text) _foot.Text = text; _foot.Foreground = colour; }

        public async void Load(int pixels)
        {
            if (pixels == _pixels) return;
            _pixels = pixels;
            var (back, front) = await TileArt.Own(Entry.Id).Load(pixels); // One that VibeCast has no picture of keeps its colours.
            if (_pixels == pixels) (_back.Source, _front.Source) = (back, front);
        }

        public void SetFocus(bool on)
        {
            if (On == on) return;
            On = on;
            Panel.SetZIndex(this, on ? 1 : 0);
            Scale(_size, on ? 1.06 : 1, on ? 360 : 240, ease: on ? Spring : Out);
            Ui.Move(_lift, TranslateTransform.YProperty, on ? -8 : 0, on ? 360 : 240, ease: on ? Spring : Out);
            Scale(_backSize, on ? 1.03 : 1, on ? 900 : 400);
            Scale(_frontSize, on ? 1.08 : 1, on ? 900 : 400);
            Ui.Move(Halo, OpacityProperty, on ? 0.7 : 0, 300);
            Ui.Move(_frame, OpacityProperty, on ? 1 : 0, 180);
            Ui.Move(_dim, OpacityProperty, on || Wanted ? 0 : 0.35, 240);
            if (on) Ui.Move(_sheen, TranslateTransform.XProperty, Wide + 160, 900, 100, from: -320);
            Light.Running = on;
        }

        // ---- Movement ----

        public void MoveTo(double x, int ms)
        {
            _gone = false;
            if (!_placed || ms == 0) { _placed = true; _place.BeginAnimation(TranslateTransform.XProperty, null); _place.X = x; }
            else Ui.Move(_place, TranslateTransform.XProperty, x, ms, ease: Gently);
        }

        public void Rise(int delay)
        {
            Ui.Move(this, OpacityProperty, 1, 420, delay, from: 0);
            Ui.Move(_place, TranslateTransform.YProperty, 0, 720, delay, from: 130, ease: Spring);
        }

        /// <summary>It was not picked, and sinks away.</summary>
        public void Go()
        {
            if (_gone) return;
            _gone = true;
            IsHitTestVisible = false;
            Ui.Move(this, OpacityProperty, 0, 260);
            Ui.Move(_place, TranslateTransform.YProperty, 90, 380, ease: In);
        }

        /// <summary>It is about to be fetched, or tried once more.</summary>
        public void Begin()
        {
            Cursor = null;
            if (!Wanted || _done) return;
            _failed = false;
            Tell("Waiting", Ui.Dim);
            Ui.Move(_corner, OpacityProperty, 0, 200);
            Ui.Move(_dim, OpacityProperty, 0.5, 400, 200);
            Ui.Move(_wait, OpacityProperty, 1, 300, 420);
            Scale(_ringSize, 1, 480, 420, from: 0.6, ease: Spring);
        }

        public void Progress(double share)
        {
            if (_done || _failed) return;
            Tell(share >= 0.995 ? "Installing" : share > 0 ? $"Downloading  ·  {share:0%}" : "Downloading", Ui.Text);
            _share.Opacity = share > 0 ? 1 : 0;
            Ui.Move(_share, Shape.StrokeDashOffsetProperty, Around * (1 - Math.Clamp(share, 0, 1)), 350);
        }

        /// <summary>The ring closes, the tick draws itself, and the picture lights up again.</summary>
        public void Finish()
        {
            if (_done) return;
            _done = true;
            _share.Opacity = 1;
            Ui.Move(_share, Shape.StrokeDashOffsetProperty, 0, 260);
            _share.Fill = Ui.Accent;
            Draw(_waitMark, true, 160);
            Scale(_ringSize, 1, 520, 160, from: 0.86, ease: Spring);
            Ui.Move(_burst, OpacityProperty, 0, 900, 200, from: 0.9);
            Scale(_burstSize, 3.4, 900, 200, from: 1);
            Ui.Move(_dim, OpacityProperty, 0, 500, 200);
            Ui.Move(_sheen, TranslateTransform.XProperty, Wide + 160, 1000, 260, from: -320);
            Tell("Ready", Ui.Accent);
            Sounds.Play(Cue.Select);
            Ui.Move(_wait, OpacityProperty, 0, 300, 1300);
            Ui.Move(_corner, OpacityProperty, 1, 300, 1400);
        }

        public void Fail()
        {
            if (_failed) return;
            _failed = true;
            _share.Opacity = 0;
            Ui.Move(_wait, OpacityProperty, 0, 240);
            Tell("Not installed", Ui.Danger);
        }

        /// <summary>All are here. This one says what comes next.</summary>
        public void Cheer(int delay)
        {
            Ui.Move(_lift, TranslateTransform.YProperty, 0, 700, delay, from: -18, ease: new BounceEase { Bounces = 1, Bounciness = 3 });
            _words.Text = _about.Next;
            Ui.Move(_words, OpacityProperty, 1, 500, delay, from: 0);
        }
    }
}
