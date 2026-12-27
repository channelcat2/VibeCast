using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;
using Path = System.Windows.Shapes.Path;

namespace VibeCast;

/// <summary>
/// Play for what to watch, in three steps. First comes a ticket, which says what one plays for: one of those there are, or one that somebody asks for. Then a game
/// of the fair, a crane machine, or a card pack to rip. What is won can be watched or played. A group chooses its tickets together, and then one after the other
/// takes a shot.
/// </summary>
internal sealed partial class FairScreen : Screen, ITakesSpeech
{
    private enum At { Home, Make, Games, Rip, Game, Line, Table }

    private const double Side = 72, RestAfter = 240;
    private static readonly List<Prize> Winnings = []; // Until VibeCast closes.

    private readonly MainWindow _window;
    private FairPrizes? _find; // Null until the titles are there.
    private Action<int> _open = _ => { };
    private readonly Grid _wide = new() { Background = Brushes.Transparent };
    private readonly FairView _view;
    private readonly HubScene _ring = new();
    // At the top: where one is, and what can be set.
    private readonly StackPanel _steps = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly ChipRow _pills = new() { HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Grid _bar = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new(Side, 34, Side, 0) };
    // In the middle: what this is about.
    private readonly TextBlock _head = Centred(Ui.Label("", 44, bold: true)), _sub = Centred(Ui.Label("", 23));
    private readonly StackPanel _sign = new();
    // Below: what is in front.
    private readonly TextBlock _name = Centred(Ui.Label("", 44, bold: true)), _facts = Centred(Ui.Label("", 23)), _why = Centred(Ui.Label("", 21, Ui.Accent, true)), _rare = Centred(Ui.Label("", 20, bold: true)), _rating = Centred(Ui.Label("", 21, Ui.Accent, true)), _story = Centred(Ui.Label("", 21)), _credit = Centred(Ui.Label("", 15, Ui.Dim));
    private CancellationTokenSource? _asks; // For the rating of the one that is looked at.
    private readonly StackPanel _told = new();
    /// <summary>The facts, with the sign of where it is.</summary>
    private readonly StackPanel _line2 = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ContentControl _mark = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _odds = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ChipRow _after = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 92) };
    private readonly FairTiles _games = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 150) };
    private readonly TextBlock _gameAbout = Centred(Ui.Label("", 23));
    private readonly StackPanel _tries = new() { Orientation = Orientation.Horizontal };
    private readonly Border _triesBox = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 22, 0, 0), Padding = new(22, 9, 26, 10), CornerRadius = new(32), Background = HintBack, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Border _signBox = new() { IsHitTestVisible = false }, _toldBox = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, CornerRadius = new(20), IsHitTestVisible = false, Opacity = 0 };
    private readonly Border _hints = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 26), Padding = new(20, 9, 20, 10), CornerRadius = new(16), IsHitTestVisible = false };
    private readonly Border _shade;
    private readonly System.Windows.Threading.DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private At _at;
    private bool _closed, _onPills, _downHere;
    private Prize? _on;
    private long _touched = Stopwatch.GetTimestamp(), _since, _pressedOk; // Since when the games are shown, and the last OK there.
    private Point _down;
    private bool _pressed, _pulls;

    public const string AppId = "fair";
    public static readonly Look Card = new("Play for it", "Win what you watch, in fun games", Look.Rgb(0x1C0A33), Look.Rgb(0xE8408F), Look.Rgb(0xFFB23D), [(FairWay.Ticket, 1)]);
    /// <summary>The one that is open, also while one is at a crane machine.</summary>
    internal static FairScreen? Front { get; private set; }

    /// <summary>From its card on the home page: it finds out by itself what there is and what somebody likes.</summary>
    public FairScreen(MainWindow window) : this(window, null, null) => Load();

    /// <param name="finds">From Discover, which has them already.</param>
    /// <param name="open">Opens the page of a title of Discover.</param>
    public FairScreen(MainWindow window, (Finds Finds, Taste Taste)? finds, Action<int>? open)
    {
        (_window, Front) = (window, this);
        if (finds is { } f) { (_open, _find) = (open!, new(window, f.Finds, f.Taste)); ReadOwn(); }
        Background = new SolidColorBrush(Color.FromRgb(8, 6, 18));
        Toys.ReadyForFair();
        _view = new() { Scale = () => _window.UiScale * _window.Dpi, Scene = _ring };
        _view.Drawn += () => { Steer(); Tries(); };
        _view.Pictured += () => { if (FairView.Broken) Head("", "The graphics card of this PC can't show the games."); };
        _wide.Children.Add(_view);
        var shade = new LinearGradientBrush(Color.FromArgb(190, 4, 3, 12), Color.FromArgb(0, 4, 3, 12), 90);
        shade.Freeze();
        _wide.Children.Add(_shade = new() { Height = 250, VerticalAlignment = VerticalAlignment.Top, Background = shade, IsHitTestVisible = false });
        Children.Add(_wide);

        _line2.Children.Add(_mark.Margin(0, 0, 14, 0));
        _line2.Children.Add(_facts);
        _facts.VerticalAlignment = VerticalAlignment.Center;
        _bar.Children.Add(_steps);
        _bar.Children.Add(_pills);
        _sign.Children.Add(_head);
        _sign.Children.Add(_sub.Margin(0, 6, 0, 0));
        foreach (var t in new FrameworkElement[] { _rare, _name, _line2.Margin(0, 6, 0, 0), _rating.Margin(0, 5, 0, 0), _why.Margin(0, 6, 0, 0), _story.Margin(0, 8, 0, 0), _credit.Margin(0, 3, 0, 0), _odds.Margin(0, 16, 0, 0) }) _told.Children.Add(t);
        (_name.TextWrapping, _name.TextTrimming, _name.MaxWidth) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, 1200);
        (_story.TextWrapping, _story.MaxWidth, _story.TextAlignment) = (TextWrapping.Wrap, 1120, TextAlignment.Center);
        _games.Row(FairGame.All.Select(Tile));
        _games.Children.Add(_gameAbout.Margin(0, 16, 0, 0));
        _games.Moved += () => _gameAbout.Text = _games.On?.About ?? "";
        _games.Clicked += () => { Touch(); Pills(false); };
        _pills.Clicked += () => { Touch(); Pills(true); };
        _after.Clicked += () => { Touch(); Pills(false); _downHere = _after.Active = true; };
        foreach (var e in new UIElement[] { _signBox, _toldBox, _after, _games, _people, _bar, _triesBox, _sheet, _hints }) Children.Add(e);
        (_signBox.Child, _toldBox.Child, _triesBox.Child, _sheet.Child) = (_sign, _told, _tries, SheetBody());

        _wide.MouseMove += (_, e) => Moved(e.GetPosition(_wide));
        _wide.MouseLeftButtonDown += (_, e) => { (_down, _pressed, _pulls) = (e.GetPosition(_wide), true, false); _wide.CaptureMouse(); };
        _wide.MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            _wide.ReleaseMouseCapture();
            Touch();
            Pills(false);
            _downHere = _after.Active = false;
            Do(s => { if (_pulls) s.LetGo(); else s.Click(Here(e.GetPosition(_wide))); });
        };
        _wide.LostMouseCapture += (_, _) => { if (_pressed) { _pressed = false; Do(s => s.LetGo()); } };
        _tick.Tick += (_, _) => { Run(); Everyone(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Touch(); Run(); };
        InHand.While(this, Hint);
        _window.Link.BrowsingChanged += Heard;
        Options();
        Home();
        Run();
    }

    private async void Load()
    {
        var finds = await Task.Run(() => new Finds(Atlas.Shipped));
        if (_closed) return;
        var taste = new Taste(finds.Atlas);
        // The first packs should already go with what was watched. A server that takes its time only counts for the next ones.
        await Task.WhenAny(DiscoverScreen.LearnAsync(_window, finds, taste, () => _closed), Task.Delay(1500));
        if (_closed) return;
        (_open, _find) = (t => DiscoverScreen.Open(_window, finds, t), new(_window, finds, taste));
        ReadOwn();
        _loaded.TrySetResult(_find);
        Options();
        if (_early is { } said) { _early = null; Ask(said); } else if (_at == At.Home) Home();
    }
    private string? _early; // What somebody said before the titles were there.
    private readonly TaskCompletionSource<FairPrizes> _loaded = new();
    private Task<FairPrizes> Found => _find is { } f ? Task.FromResult(f) : _loaded.Task;

    private static TextBlock Centred(TextBlock t) { (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center); return t; }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != Middle.BesideProperty || _wide is null) return;
        _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
        _sheet.Margin = _wide.Margin;
    }

    private static Path Shape(string data, double size, Brush fill) => new() { Data = Geometry.Parse(data), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size };

    private FairTile Tile(FairGame game)
    {
        var tries = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < game.Tries.Many; i++) tries.Children.Add(Shape(game.Tries.Mark, 17, Ui.Accent).Margin(2, 0, 2, 0));
        var all = Ui.Stack(Centre(Shape(game.Mark, 58, Ui.Text)), Centred(Ui.Label(game.Name, 22, bold: true)).Margin(0, 14, 0, 0), tries.Margin(0, 12, 0, 0),
            Centred(Ui.Label(game.Tries.Many == 1 ? $"1 {game.Tries.One}" : $"{game.Tries.Many} {game.Tries.More}", 18, Ui.Dim)).Margin(0, 4, 0, 0));
        return new(all, 228, 212, () => Play(game)) { About = game.About };
        static Path Centre(Path p) { p.HorizontalAlignment = HorizontalAlignment.Center; return p; }
    }

    // ---- Going from one step to the next ----

    private void Enter(At at, FairScene scene)
    {
        var old = _view.Scene;
        (_at, _downHere, _onPills) = (at, false, false);
        _pills.Active = _after.Active = false;
        if (_sheet.Visibility == Visibility.Visible) CloseSheet();
        var plays = at is At.Rip or At.Game;
        if (at != At.Home) _deleted = null;
        Show(_after, at is At.Line or At.Table);
        Show(_games, at == At.Games);
        Show(_people, at == At.Table);
        Show(_pills, at is At.Home or At.Games or At.Table);
        Show(_shade, !plays);
        Show(_steps, !plays);
        _games.Active = at == At.Games;
        (_toldBox.Margin, _toldBox.Padding, _toldBox.Background) = (new(0, 0, 0, at switch { At.Line => 168, At.Table => 330, At.Home or At.Make => _own.Count > 0 || _deleted is not null ? 168 : 96, At.Game => 34, _ => 92 }), at == At.Game ? new(30, 12, 30, 14) : default, at == At.Game ? HintBack : null);
        _hints.HorizontalAlignment = plays ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        _hints.Margin = new(0, 0, plays ? Side - 20 : 0, 26);
        Steps(at is At.Home or At.Make or At.Table ? 0 : at == At.Line ? 2 : 1);
        if (_view.Scene != scene)
        {
            scene.Turned += () => { if (_view.Scene == scene) Hint(); };
            scene.Said += line => { if (_view.Scene == scene) Head(_head.Text, line); };
            scene.Ended += won => { if (_view.Scene == scene) Won(won); };
            if (scene is GameScene game) game.Got += p => { if (_view.Scene == scene) { Tell(p); Got(p); } };
            _view.Scene = scene;
            // The thread that draws may still be in the old one. The ring is used again.
            if (old is IDisposable gone && old != _ring) lock (old) gone.Dispose();
        }
        Tries();
        Hint();
        Said();

        static void Show(UIElement e, bool on)
        {
            if (on && e.Visibility != Visibility.Visible) { e.Opacity = 0; e.Visibility = Visibility.Visible; Ui.Animate(e, OpacityProperty, 1, 260); }
            else if (!on) e.Visibility = Visibility.Collapsed;
        }
    }

    private void Steps(int now)
    {
        if (_steps.Tag is int was && was == now) return;
        _steps.Tag = now;
        _steps.Children.Clear();
        _steps.Children.Add(Shape(FairWay.Ticket, 40, Ui.Accent).Margin(0, 0, 14, 0));
        _steps.Children.Add(Ui.Label("Play for it", 30, bold: true).Margin(0, 0, 30, 0));
        string[] names = ["Ticket", "Game", "Prize"];
        for (var i = 0; i < names.Length; i++)
        {
            var (on, done) = (i == now, i < now);
            var disc = new Border { Width = 34, Height = 34, CornerRadius = new(17), VerticalAlignment = VerticalAlignment.Center, Background = on ? Ui.Accent : new SolidColorBrush(Color.FromArgb(done ? (byte)90 : (byte)45, 255, 255, 255)) };
            disc.Child = done ? NeedLook.Centred(MenuIcons.Draw(MenuIcons.Check, 19, Ui.Text, 3)) : NeedLook.Centred(Ui.Label($"{i + 1}", 19, on ? Ui.OnAccent : Ui.Dim, true));
            _steps.Children.Add(disc);
            var name = Ui.Label(names[i], 22, on ? Ui.Text : Ui.Dim, on);
            name.VerticalAlignment = VerticalAlignment.Center;
            _steps.Children.Add(name.Margin(10, 0, i < 2 ? 14 : 0, 2));
            if (i < 2) _steps.Children.Add(new Border { Width = 26, Height = 2, Background = Ui.Dim, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 14, 0) });
            if (!on) continue;
            var size = new ScaleTransform(1, 1);
            (disc.RenderTransformOrigin, disc.RenderTransform) = (new(0.5, 0.5), size);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(size, p, 1, 380, 0, 0.4, new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.9 });
        }
    }

    // ---- What the page says ----

    /// <param name="bad">Something went wrong, or is not as it was asked for. The line is then larger and brighter, to be read from the sofa.</param>
    private void Head(string name, string line, bool bad = false)
    {
        (_head.Text, _head.Visibility) = (name, name.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        (_sub.Text, _sub.Visibility) = (line, line.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        var plays = _at is At.Rip or At.Game;
        // In a game it stands in the corner, where it covers nothing.
        (_signBox.HorizontalAlignment, _signBox.VerticalAlignment, _signBox.Margin, _signBox.Padding, _signBox.Background, _signBox.CornerRadius) = plays ? (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(Side - 40, 22, 0, 0), new Thickness(24, 10, 26, 13), HintBack, new CornerRadius(20)) : (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, bad ? 92 : 112, 0, 0), bad ? new Thickness(34, 8, 34, 14) : default, bad ? HintBack : null, bad ? new CornerRadius(24) : default); // Two lines reach over the tickets, so they need a ground of their own.
        (_head.FontSize, _sub.FontSize, _sub.MaxWidth) = plays ? (28, 20, 420) : (44, bad ? 30 : 23, bad ? 1640 : 1500);
        _sub.Foreground = bad ? Warns : Ui.Text;
        foreach (var t in new[] { _head, _sub }) (t.HorizontalAlignment, t.TextAlignment) = plays ? (HorizontalAlignment.Left, TextAlignment.Left) : (HorizontalAlignment.Center, TextAlignment.Center);
    }

    private static readonly Brush Warns = Frozen(0xFF, 0xD2, 0x7A);
    private static Brush Frozen(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    internal static Brush Tone(Rarity r)
    {
        var c = FairFrame.Rare[(int)r];
        static byte B(float v) => (byte)(255 * Math.Min(1, v * 0.7f + 0.3f));
        var b = new SolidColorBrush(Color.FromRgb(B(c.X), B(c.Y), B(c.Z)));
        b.Freeze();
        return b;
    }
    /// <summary>One more point with each step, so that it can be told without the colours.</summary>
    internal static StackPanel Gems(Rarity r, double size)
    {
        var all = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i <= (int)r; i++) all.Children.Add(Shape("M12 1.500L20.500 12 12 22.500 3.500 12z", size, Tone(r)).Margin(1, 0, 1, 0));
        return all;
    }

    private void Tell(Prize? p)
    {
        _on = p;
        _odds.Visibility = Visibility.Collapsed;
        _asks?.Cancel();
        _asks = null;
        if (p is null) { Ui.Animate(_toldBox, OpacityProperty, 0, 160); return; }
        (_rare.Text, _rare.Foreground) = ($"{p.Rarity}{(p.Reason.Length > 0 ? "  ·  " + p.Reason : "")}", Tone(p.Rarity));
        (_name.Text, _facts.Text, _why.Text) = (p.Name, p.Detail, p.Why);
        (_story.Text, _credit.Text, _rating.Text) = (p.Story, p.Story.Length > 0 ? p.Credit : "", "");
                (_mark.Content, _mark.Visibility) = (p.Mark?.Show(38), p.Mark is null ? Visibility.Collapsed : Visibility.Visible);
        Shown();
        if (p.Rating is not { } rating) return;
        _rating.Visibility = Visibility.Hidden; // Its line is kept free, so that nothing jumps when it comes.
        Rated(p, rating, (_asks = new()).Token);
    }
    /// <summary>A rating may take a moment, and may have to be looked up. So it is only asked for once somebody has stayed at this one.</summary>
    private async void Rated(Prize p, Func<CancellationToken, Task<string?>> rating, CancellationToken ct)
    {
        try
        {
            await Task.Delay(350, ct);
            var said = await Task.Run(() => rating(ct), ct);
            if (_on != p || ct.IsCancellationRequested) return;
            if (string.IsNullOrEmpty(said)) { _rating.Visibility = Visibility.Collapsed; return; }
            (_rating.Text, _rating.Visibility, _rating.Opacity) = (said, Visibility.Visible, 0);
            Ui.Animate(_rating, OpacityProperty, 1, 260);
        }
        catch (Exception e) when (e is OperationCanceledException or System.Net.Http.HttpRequestException or System.IO.IOException or System.Text.Json.JsonException) { if (_on == p && !ct.IsCancellationRequested) _rating.Visibility = Visibility.Collapsed; }
    }

    private void Tell(PackKind k)
    {
        _asks?.Cancel();
        (_story.Text, _credit.Text, _rating.Text) = ("", "", "");
        _on = null;
        _mark.Visibility = Visibility.Collapsed;
        (_rare.Text, _name.Text, _facts.Text, _why.Text) = ("", k.Name, FromSay(k), "");
        if (k.Id == PackKind.Make.Id) _odds.Visibility = Visibility.Collapsed;
        else
        {
            _odds.Visibility = Visibility.Visible;
            _odds.Children.Clear();
            foreach (var r in Enum.GetValues<Rarity>())
                _odds.Children.Add(Ui.Stack(Gems(r, 13), Centred(Ui.Label(r.ToString(), 18, Tone(r), true)).Margin(0, 3, 0, 0)).Margin(16, 0, 16, 0));
        }
        if (_at == At.Home) TicketChips(k);
        Shown();
    }
    private void Shown()
    {
        foreach (var t in new[] { _rare, _why, _facts, _rating, _story, _credit }) t.Visibility = t.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Ui.Animate(_toldBox, OpacityProperty, 1, 220);
    }

    /// <summary>The tries that are left, one drawing for each. A used one falls away.</summary>
    private void Tries()
    {
        var tries = _at == At.Game && _game is { } g && _view.Scene is GameScene s ? s.Tries is { } n ? (g, n.Left, n.Of) : ((FairGame, int, int)?)null : null;
        if (tries == _tried) return;
        var was = _tried;
        _tried = tries;
        _triesBox.Visibility = tries is null ? Visibility.Collapsed : Visibility.Visible;
        if (tries is not { } t) { _tries.Children.Clear(); return; }
        var (game, left, of) = t;
        if (was is not { } w || w.Game != game || w.Of != of || w.Left < left)
        {
            _tries.Children.Clear();
            for (var i = 0; i < of; i++)
            {
                var mark = Shape(game.Tries.Mark, 40, Ui.Accent);
                (mark.RenderTransformOrigin, mark.RenderTransform) = (new(0.5, 0.5), new TransformGroup { Children = { new ScaleTransform(1, 1), new TranslateTransform() } });
                _tries.Children.Add(mark.Margin(5, 0, 5, 0));
            }
            var words = Ui.Label("", 24, bold: true);
            words.VerticalAlignment = VerticalAlignment.Center;
            _tries.Children.Add(words.Margin(16, 0, 0, 2));
        }
        ((TextBlock)_tries.Children[^1]).Text = left == 0 ? $"No {game.Tries.More} left" : left == 1 ? $"1 {game.Tries.One} left" : $"{left} {game.Tries.More} left";
        for (var i = left; i < of; i++)
        {
            var mark = (Path)_tries.Children[i];
            if (mark.Tag is not null) continue;
            mark.Tag = "used";
            mark.Fill = Ui.Dim;
            Ui.Animate(mark, OpacityProperty, 0.28, 300);
            var size = (ScaleTransform)((TransformGroup)mark.RenderTransform).Children[0];
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(size, p, 0.7, 380, 0, 1.6);
        }
        Said();
    }
    private (FairGame Game, int Left, int Of)? _tried;

    private void Hint()
    {
        _hints.Child = null;
        List<(Nav Key, string Does)> all = [];
        if (_sheet.Visibility == Visibility.Visible) all = [(Nav.Select, "Choose"), (Nav.Back, "Done")];
        else if (_onPills) all = [(Nav.Select, "Open"), (Nav.Down, "Back to the tickets")];
        else if (_downHere) all = [(Nav.Select, "Choose"), .. _line.Count > 0 || _at is At.Table or At.Home ? new[] { (Nav.Up, _at == At.Table ? "Look at the tickets" : _at == At.Home ? "Back to the tickets" : "Your prizes") } : []];
        else if (_at == At.Games) all = [(Nav.Right, "Choose a game"), (Nav.Select, "Play"), (Nav.Back, "Other tickets")];
        else if (_view.Scene is { } scene) lock (scene) all = [.. scene.Hints];
        if (_sheet.Visibility == Visibility.Visible) { }
        else if (_at == At.Line && !_downHere) all.Add((Nav.Down, "More"));
        else if (_at == At.Home && !_onPills && !_downHere && all.Count > 0) { all.Add((Nav.Up, "Set up")); if (_after.Children.Count > 0) all.Add((Nav.Down, "More")); }
        if (InHand.With != Hand.Mouse && all.Count > 0)
        {
            if (InHand.With == Hand.Controller)
            {
                static PadButton[] Of(Nav k) => k switch { Nav.Select => [PadButton.South], Nav.Back => [PadButton.East], Nav.Down => [PadButton.Down], Nav.Up => [PadButton.Up], _ => [PadButton.Left, PadButton.Right] };
                _hints.Child = PadGlyph.Row(InHand.Pad, 28, [.. all.Select(h => (Of(h.Key), h.Does))]);
            }
            else if (InHand.With == Hand.Remote) _hints.Child = RemoteGlyph.Row(28, all.Select(h => (h.Key is Nav.Left or Nav.Right ? new[] { Nav.Left, Nav.Right } : [h.Key], h.Does)));
            else
            {
                var line = new TextBlock { FontFamily = Ui.Font, FontSize = 20 };
                foreach (var (k, does) in all)
                {
                    if (line.Inlines.Count > 0) line.Inlines.Add("          ");
                    line.Inlines.Add(new System.Windows.Documents.Run(k is Nav.Left or Nav.Right ? "←  →" : k == Nav.Down ? "↓" : k == Nav.Up ? "↑" : InHand.Name(k) ?? "OK") { Foreground = Ui.Text, FontWeight = FontWeights.SemiBold });
                    line.Inlines.Add(new System.Windows.Documents.Run("   " + does) { Foreground = Ui.Dim });
                }
                _hints.Child = line;
            }
        }
        _hints.Background = _hints.Child is null ? null : HintBack;
    }
    private static readonly Brush HintBack = new SolidColorBrush(Color.FromArgb(185, 5, 5, 11));

    // ---- Keys, controller, mouse and voice ----

    private void Do(Action<FairScene> what) { if (_view.Scene is { } s) Do(s, what); }
    private static void Do<T>(T scene, Action<T> what) where T : FairScene { lock (scene) what(scene); }

    private void Pills(bool on)
    {
        if (_onPills == on) return;
        _onPills = _pills.Active = on;
        if (_at == At.Games) _games.Active = !on;
        if (_at == At.Table) _after.Active = _downHere && !on;
        Hint();
    }

    public override bool OnNav(Nav key)
    {
        Touch();
        if (_sheet.Visibility == Visibility.Visible)
        {
            if (key == Nav.Back) { CloseSheet(); return true; }
            if (key == Nav.Menu) return false;
            _choices.OnNav(key);
            return true;
        }
        if (_onPills)
        {
            if (key is Nav.Down or Nav.Back) { Pills(false); return true; }
            return _pills.OnNav(key) || key is Nav.Up or Nav.Left or Nav.Right;
        }
        if (_at == At.Games)
        {
            // Whoever holds OK a little too long on a ticket should not be in a game before they have seen which there are.
            if (key == Nav.Select)
            {
                var (early, held) = (Stopwatch.GetElapsedTime(_since).TotalSeconds < 0.6, Stopwatch.GetElapsedTime(_pressedOk).TotalSeconds < 0.35);
                _pressedOk = Stopwatch.GetTimestamp();
                if (early || held) return true;
            }
            if (_games.OnNav(key)) return true;
            if (key == Nav.Up) { Pills(true); return true; }
            if (key == Nav.Back) { Return(); return true; }
            return key == Nav.Down;
        }
        if (_downHere)
        {
            if (_at == At.Home && key is Nav.Up or Nav.Back) { (_downHere, _after.Active) = (false, false); Hint(); return true; }
            if (key == Nav.Up && (_at == At.Table ? _table.Count > 0 : _line.Count > 0)) { (_downHere, _after.Active) = (false, false); Hint(); return true; }
            if (key == Nav.Up && _at == At.Table) { Pills(true); return true; }
            if (key == Nav.Back) { Return(); return true; }
            return _after.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
        }
        if (key == Nav.Down && (_at is At.Line or At.Table || _at == At.Home && _after.Children.Count > 0)) { _downHere = _after.Active = true; Hint(); return true; }
        var used = false;
        Do(s => used = s.OnNav(key));
        if (used) return true;
        if (key == Nav.Up && _at is At.Home or At.Table) { Pills(true); return true; }
        if (key == Nav.Back) return Return();
        return key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
    }

    /// <summary>One step back. False when that leaves the page.</summary>
    private bool Return()
    {
        switch (_at)
        {
            case At.Home when !Group || _table.Count == 0: return false;
            case At.Home: Table(); return true;
            case At.Table: return false;
            case At.Make: return TakeBack();
            case At.Rip or At.Game: Choose(_pack!); return true;
            default: if (Group) Table(); else Home(); return true;
        }
    }

    public override void SetActive(bool active) { if (!active) (_pills.Active, _after.Active, _games.Active) = (false, false, false); else (_pills.Active, _after.Active, _games.Active) = (_onPills, _downHere && !_onPills, _at == At.Games && !_onPills); }

    private Vector2 Here(Point p) => new((float)(p.X / Math.Max(1, _wide.ActualWidth) * 2 - 1), (float)(1 - p.Y / Math.Max(1, _wide.ActualHeight) * 2));
    private void Moved(Point p)
    {
        if (Pointer.Hidden) return;
        Touch();
        if (!_pressed) { Do(s => s.Point(Here(p))); return; }
        if (!_pulls && (p - _down).Length < 12) return;
        _pulls = true;
        Do(s => { s.Point(Here(p)); s.Pull(Here(_down), Here(p)); });
    }

    /// <summary>With each picture: a game that takes the stick of a controller gets it.</summary>
    private void Steer()
    {
        if (_view.Scene is not { } scene) return;
        var takes = _window.PagesVisible && _window.KeyPage == this && scene.Sticks && _sheet.Visibility != Visibility.Visible;
        _window.Pads.StickFree = takes;
        var stick = takes ? _window.Pads.Stick : default;
        if (stick.Length() < 0.18f) stick = default; else Touch();
        lock (scene) scene.Stick = new(stick.X, -stick.Y);
    }

    SpokenBox? ITakesSpeech.Box => _at is At.Game or At.Make ? null : new(SpokenField.Words, Ask) { Commands = true, Says = "Say what you want to play for, such as “funny films from the eighties”" };

    // ---- Coming and going ----

    private void Touch() { _touched = Stopwatch.GetTimestamp(); Run(); }
    private void Run()
    {
        if (_closed) return;
        _tick.IsEnabled = IsVisible;
        _view.Runs = IsVisible && _window.PagesVisible && Stopwatch.GetElapsedTime(_touched).TotalSeconds < RestAfter;
        if (!_view.Runs || _window.KeyPage != this) _window.Pads.StickFree = false;
    }
    public override void OnShown() { Touch(); if (_crane is not null && !_closed) FromCrane(); else if (_at is At.Home or At.Table) Options(); }
    public override void OnHidden() => _window.Pads.StickFree = false;
    public override void OnLeaving() => _view.Runs = false;

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        if (Front == this) Front = null;
        _window.Link.BrowsingChanged -= Heard;
        _tick.Stop();
        _look.Cancel();
        _window.Pads.StickFree = false;
        _view.Close();
        if (_view.Scene is IDisposable scene) lock (scene) scene.Dispose();
    }
}
