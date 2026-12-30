using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Plays one title at a time: display setup, VLC, on-screen controls, and progress reports to Plex.</summary>
public sealed partial class Playback
{
    private const long ReportEveryMs = 10_000, HideAfterMs = 3500;

    private readonly MainWindow _window;
    private readonly VideoHost _host;
    private readonly Settings _settings;
    private readonly DispatcherTimer _tick, _seek;
    private Task<VlcEngine>? _engine;
    private PlexServer _server = null!;

    private PlexItem? _item;
    private MediaChoice? _choice;
    private int _run;            // Goes up whenever the current title changes, so late answers are ignored.
    private bool _pictured;      // The film's first picture is on the screen.
    private IReadOnlyList<PlexStream> _subtitles = []; // By their number in VLC.
    private int? _spu;           // The subtitle picked here. VLC takes a moment to confirm one.
    private string? _lastSubtitle;
    // What was said until now, for questions about the film.
    private readonly ShownLines _shown = new();
    private string? _drawn;
    private PlexMarker? _marker, _passed; // The intro or credits playing now, and the one the person has dealt with.
    private long _markerUntil;
    private bool _onButtons;
    private bool _started, _paused, _buffering, _refreshChanged, _dragging;
    private long? _seekTarget;
    private long? _held;         // The place where the film is about to start. VLC says 0 until it is there.
    private long _heldUntil;
    private long _seekHoldUntil, _lastReport, _hideAt, _lastSkip, _lastFill;
    private double _fillTo = -1, _fillWidth;
    private string? _fillItem;
    private int _skipRun;
    private string? _displayDevice;

    // Controls
    private readonly OverlayWindow _bar, _menu, _about, _details, _skip;
    private readonly PlayerButtons _buttons = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly ScrollViewer _aboutText = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    private readonly Chip _skipChip;
    private const double BarHeight = 360, MostBar = BarHeight + 70;
    private readonly TextBlock _title = Ui.Label("", 34, bold: true), _sub = Ui.Label("", 21, Ui.Dim), _state = Ui.Label("", 24, Ui.Accent, true);
    private readonly TextBlock _now = Ui.Label("0:00", 25, bold: true), _left = Ui.Label("", 22, Showcase.Soft), _ends = Ui.Label("", 22, Showcase.Soft);
    private readonly Whole _times;
    private readonly ScaleTransform _knobSize = new(), _open = new();
    private bool _hovering;
    private readonly StackPanel _facts = new();
    private readonly Border _track, _fill, _scrub, _hover;
    private readonly System.Windows.Shapes.Ellipse _knob;
    private readonly Canvas _ticks = new() { IsHitTestVisible = false };
    private readonly TextBlock _hoverTime = Ui.Label("", 20, bold: true), _hoverName = Ui.Label("", 18, Ui.Dim, maxWidth: PeekWidth);
    private readonly Image _peek = new() { Width = PeekWidth, Height = PeekWidth * 9 / 16, Stretch = Stretch.UniformToFill };
    private readonly Border _peekBox;
    private readonly StackPanel _names;
    private readonly NextCard _nextCard = new();
    private readonly TextBlock _menuHead = Ui.Label("", 32, bold: true);
    private const double PeekWidth = 300;
    private long _peekWanted = -1, _peekShown = -1, _hoverUntil;
    private bool _peeking;
    private PlexItem? _next;         // The episode after this one.
    private PlexMarker? _tail;       // The last seconds, when the next one is about to start by itself.
    private bool _stay;              // The person does not want it to.
    private const long TailMs = 20_000;
    private readonly MenuList _choices = new(54, 21);

    public bool Active { get; private set; }
    /// <summary>Playback has ended and the pages should come back. Carries a message when something failed.</summary>
    public event Action<string?>? Finished;
    /// <summary>The film has its first picture. Until then something else may be shown in its place.</summary>
    public event Action? PictureReady;
    /// <summary>Takes the running film off the screen, before it is stopped.</summary>
    public Func<Task<bool>>? Leaving { get; set; }
    /// <summary>A film was closed at this place, before its end.</summary>
    public event Action<PlexItem, long>? Left;
    /// <summary>Width over height of the picture itself.</summary>
    public double Shape
    {
        get
        {
            uint w = 0, h = 0;
            return Player is { } p && p.Size(0, ref w, ref h) && w > 0 && h > 0 ? (double)w / h / (_cropped ? _bars.Height : 1) : 16.0 / 9;
        }
    }
    private readonly StackPanel _controls;
    private readonly Border _shade;
    /// <summary>A right-click on the controls. Carries the place, in units of the main window.</summary>
    public event Action<Point>? RightClicked;

    public Playback(MainWindow window, VideoHost host, Settings settings)
    {
        (_window, _host, _settings) = (window, host, settings);
        FilmSubtitles.Drawn += OnLine;
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => Tick(), window.Dispatcher) { IsEnabled = false };
        _seek = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => ApplySeek(), window.Dispatcher) { IsEnabled = false };

        _fill = new Border { Background = Ui.Accent, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        // At the end of the line, and as much of it outside as inside.
        _fill.Child = _knob = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(-10, -6, -10, -6), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _knobSize };
        _track = new Border { Background = new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255)), CornerRadius = new CornerRadius(4), Height = 8, Child = new Grid { Children = { _ticks, _fill } }, VerticalAlignment = VerticalAlignment.Center };
        _track.SizeChanged += (_, _) => { PlaceTicks(); UpdateBar(); };
        // Taller than the line it holds, so it is easy to hit. Not fully transparent: clicks fall through pixels that are.
        _scrub = new Border { Background = new SolidColorBrush(Color.FromArgb(2, 0, 0, 0)), Height = 40, Child = _track, Cursor = Cursors.Hand, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TransformGroup { Children = { _open, new TranslateTransform() } } };
        _hoverTime.HorizontalAlignment = _hoverName.HorizontalAlignment = HorizontalAlignment.Center;
        (_hoverName.TextWrapping, _hoverName.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        _peekBox = new Border { CornerRadius = new CornerRadius(8), Background = Brushes.Black, Child = _peek, Margin = new Thickness(0, 4, 0, 6), Clip = new RectangleGeometry(new Rect(0, 0, _peek.Width, _peek.Height), 8, 8) };
        _hover = new Border { Background = Ui.PanelHigh, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 5, 10, 7), Child = Ui.Stack(_peekBox, _hoverTime, _hoverName), Opacity = 0, RenderTransform = new TranslateTransform(), IsHitTestVisible = false };
        _scrub.MouseLeftButtonDown += (_, e) => { if (_started && Length > 0 && !Refuses() && _scrub.CaptureMouse()) { _dragging = true; Scrub(PointerFraction(e)); } };
        _scrub.MouseMove += (_, e) =>
        {
            ShowHover(PointerFraction(e));
            if (_dragging) Scrub(PointerFraction(e));
        };
        _scrub.MouseLeftButtonUp += (_, _) => _scrub.ReleaseMouseCapture();
        _scrub.LostMouseCapture += (_, _) => EndScrub();
        _scrub.MouseLeave += (_, _) => { if (!_dragging) HideHover(); };
        _state.HorizontalAlignment = HorizontalAlignment.Right;
        foreach (var t in new[] { _now, _left, _ends }) System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); // So that the seconds do not make it tremble.
        _left.Margin = new Thickness(18, 0, 0, 0);
        _now.VerticalAlignment = _left.VerticalAlignment = _ends.VerticalAlignment = VerticalAlignment.Center;
        _times = new Whole { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Height = 82, Margin = new Thickness(30, 6, 0, 0), Children = { _now, _left, _ends } };
        // What stands at the end of a line gets only the room that is left there, so that nothing lies over anything in a narrow window.
        DockPanel.SetDock(_buttons, Dock.Left);
        DockPanel.SetDock(_state, Dock.Right);
        _state.Margin = new Thickness(24, 0, 0, 0);
        _bar = new OverlayWindow(window, _shade = new Border
        {
            Background = MakeShade(),
            Padding = new Thickness(70, 70, 70, 26),
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = _controls = Ui.Stack(_names = Ui.Stack(new DockPanel { Children = { _state, _title } }, _sub), new Canvas { Children = { _hover } }, _scrub, new DockPanel { Children = { _buttons, _times } }),
        });
        _controls.VerticalAlignment = VerticalAlignment.Bottom;
        _names.RenderTransform = new TranslateTransform();
        _buttons.RenderTransform = new TranslateTransform();
        _times.RenderTransform = new TranslateTransform();
        // The pointer lights a button up while it is over it.
        _buttons.Pointed += over => { _buttons.Active = _onButtons = over && _bar!.Open; SizeKnob(); };
        _about = new OverlayWindow(window, Side(new Border { Padding = new Thickness(44, 44, 44, 20), Child = _aboutText }));
        _skipChip = new Chip("", () => SkipMarker(), 26) { Focused = true, Margin = new Thickness(0) };
        _skipChip.MouseLeftButtonUp += (_, _) => SkipMarker();
        _nextCard.MouseLeftButtonUp += (_, _) => SkipMarker();
        _skip = new OverlayWindow(window, new Grid { Children = { _skipChip, _nextCard } });
        _details = new OverlayWindow(window, Side(new Border { Padding = new Thickness(44, 44, 44, 20), Child = Ui.Stack(Ui.Label("Details", 32, bold: true).Margin(0, 0, 0, 18), _facts) }));
        var head = Ui.Stack(_menuHead.Margin(0, 0, 0, 12)).Margin(18, 0, 0, 0);
        DockPanel.SetDock(head, Dock.Top);
        _menu = new OverlayWindow(window, Side(new Border { Padding = new Thickness(30, 36, 30, 24), Child = new DockPanel { Children = { head, _choices.Margin(0, 10, 0, 0) } } }));
        _choices.Chosen += c =>
        {
            if (c.Adjust is null) c.Do();
        };
        _bar.MouseRightButtonUp += (_, e) =>
        {
            var p = e.GetPosition(_bar);
            RightClicked?.Invoke(new Point(p.X, p.Y + _window.ViewSize.Height - _bar.ActualHeight));
        };
        _bar.MouseMove += (_, _) => { if (_bar.Open) _hideAt = Environment.TickCount64 + HideAfterMs; };
        host.MouseMoved += Stir;
    }

    /// <summary>The looks of the panels beside the film, which slide in from the right.</summary>
    private static Grid Side(FrameworkElement content)
    {
        var line = new LinearGradientBrush(Color.FromArgb(0x50, 255, 255, 255), Color.FromArgb(0x08, 255, 255, 255), 90);
        line.Freeze();
        return new Grid
        {
            RenderTransform = new TranslateTransform(),
            Children = { new System.Windows.Shapes.Rectangle { Fill = Ui.Glass }, new System.Windows.Shapes.Rectangle { Fill = line, Width = 1.5, HorizontalAlignment = HorizontalAlignment.Left }, content },
        };
    }

    /// <summary>Dark enough to read on at the bottom, and without an edge at the top.</summary>
    private static Brush MakeShade()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (at, alpha) in new[] { (0, 0), (0.16, 0x18), (0.38, 0x78), (0.6, 0xC0), (1.0, 0xF0) }) b.GradientStops.Add(new(Color.FromArgb((byte)alpha, 10, 12, 15), at));
        b.Freeze();
        return b;
    }

    // ---- Engine ----

    /// <summary>Loads VLC in the background, so the first film starts quickly.</summary>
    public Task<VlcEngine> Engine()
    {
        if (Small) return _engine!; // Another one would end the film in the corner.
        if (_engine is { IsFaulted: false } && _engineKey == VlcEngine.KeyFor(_settings)) return _engine;
        var old = _engine;
        _engineKey = VlcEngine.KeyFor(_settings);
        return _engine = Task.Run(async () =>
        {
            if (old is not null)
            {
                await LookEnds();
                try { (await old).Dispose(); }
                catch (VLCException) { }
            }
            var e = new VlcEngine(_settings);
            e.Player.Playing += (_, _) => On(() => OnPlaying(e));
            e.Player.TimeChanged += (_, _) => { if (!_pictured) On(() => _ = OnPicture()); };
            e.Player.Paused += (_, _) => On(() => { if (_early) { Lies(e); return; } _paused = true; Report("paused"); if (_quietly) UpdateBar(); else ShowBar(); });
            e.Player.EndReached += (_, _) => On(() => _ = OnEnd());
            e.Player.EncounteredError += (_, _) => On(() => _ = Fail("VLC couldn't play this file."));
            e.Player.Buffering += (_, b) => On(() => { _buffering = b.Cache < 100; UpdateBar(); });
            return e;
        });
    }
    private string? _engineKey;

    // VLC raises events on its own threads and must never be called back from there.
    private void On(Action a)
    {
        var run = _run;
        _window.Dispatcher.BeginInvoke(() => { if (Active && run == _run) a(); });
    }

    private MediaPlayer? Player => _engine is { IsCompletedSuccessfully: true } ? _engine.Result.Player : null;

    // ---- Starting and stopping ----

    /// <param name="air">It is on a channel of cable TV, and begins where the channel is by now. When that has not begun, it waits.</param>
    /// <param name="at">Where it begins, in milliseconds, instead of where Plex has it.</param>
    public async Task Play(PlexServer server, PlexItem item, bool fromStart, Airing? air = null, long? at = null)
    {
        var run = ++_run;
        air ??= Tv?.Resumes(item);
        (_air, Waits, _early, _began) = (air, false, false, Environment.TickCount64);
        Tv?.Opens(air);
        if (air is not null) (fromStart, at) = (true, null); // Places kept in Plex mean nothing here.
        _server = server;
        Active = true;
        _started = _pictured = _paused = _dragging = _onButtons = _over = _quietly = false; // An episode may come right after another one.
        (_spu, _marker, _passed, _hushed) = (null, null, null, null);
        _heard = null;
        _decodes = false;
        (_next, _tail, _stay, _peekWanted, _peekShown, _peek.Source) = (null, null, false, -1, -1, null);
        HideHover();
        _ticks.Children.Clear();
        _buffering = true;
        _seekTarget = null;
        Hold(at ?? (fromStart ? 0 : item.ViewOffset));
        _item = item;
        _choice = null;
        _shown.Clear();
        _read.Clear();
        EndPictures();
        _drawn = null;
        LeaveBars();
        _subtitles = [];
        ClosePanels();
        _skip.Hide();
        if (air is not null) Hold(air.At(DateTime.UtcNow));
        BuildButtons();
        Displays.KeepAwake(true);
        _ = _window.MusicRests(); // Waited for in PrepareDisplay, before the sound begins.
        _tick.Start();
        if (!_bar.IsVisible) _arriveAfter = _bar.AppearAfter = Zoom.GrowMs; // Not over the picture while it grows.
        ShowBar();
        try
        {
            var full = IsClip && item.Media is { Count: > 0 } ? item
                : _ready is var (film, when) && film.RatingKey == item.RatingKey && Environment.TickCount64 - when < 60_000 ? film : await server.GetItemAsync(item.RatingKey);
            (_ready, _switched) = (null, false);
            if (run != _run) return;
            if (full is null || MediaChoice.Best(full) is not { } choice) { await Fail("This title has no playable file."); return; }
            (_item, _choice) = (full, choice);
            var begins = at < full.Duration ? at.Value : fromStart ? 0 : full.ViewOffset;
            if (air is not null) _air = air = Tv?.Fitted(full, air) ?? air;
            Hold(air?.At(DateTime.UtcNow) ?? begins);
            BuildButtons();
            PlaceTicks();
            ShowBar();
            if (air is null) FindNext(full, run);
            _ = BarsBeforePicture(choice, run); // On the side. The display often needs long enough for it.
            await PrepareDisplay(choice);
            if (run != _run) return;
            var engine = await Engine();
            if (run != _run) return;
            TakeBars(choice); // Never waited for. What isn't known yet is found out once the film runs.
            CropBars();

            if (air is not null)
            {
                Waits = true;
                if (air.Resumes(DateTime.UtcNow) - DateTime.UtcNow > TimeSpan.FromSeconds(1)) Tv?.Rests();
                while (air.Resumes(DateTime.UtcNow) - DateTime.UtcNow - (Tv?.Ahead ?? default) is { Ticks: > 0 } left)
                {
                    await Task.Delay(left < TimeSpan.FromMilliseconds(500) ? left : TimeSpan.FromMilliseconds(500));
                    if (run != _run) return;
                }
                Waits = false;
                _early = Tv?.Ahead > TimeSpan.Zero && air.Resumes(DateTime.UtcNow) > DateTime.UtcNow;
                Tv?.Begins(full, air);
            }
            using var media = new Media(engine.Lib, new Uri(server.FileUrl(choice.Part.Key)));
            if (air?.At(DateTime.UtcNow) is > 2000 and var into)
            {
                Hold(into);
                media.AddOption(string.Create(System.Globalization.CultureInfo.InvariantCulture, $":start-time={into / 1000.0:0.###}"));
            }
            // Everybody in a party waits while one loads, so one that seldom has to is worth a moment more at the beginning.
            if (_window.Together.InOne) media.AddOption($":network-caching={Math.Max(PartyBufferMs, _settings.BufferMs)}");
            if (_early) media.AddOption(":start-paused");
            if (begins > 0)
                media.AddOption(string.Create(System.Globalization.CultureInfo.InvariantCulture, $":start-time={begins / 1000.0:0.###}"));
            // Follow the tracks chosen in Plex. 999 matches no track, which stops VLC turning subtitles on by itself. This number goes before
            // everything else VLC is told, also for the files beside the film, which count on from the film's own subtitles.
            var audio = choice.Audio.ToList().FindIndex(s => s.Selected);
            if (audio >= 0) media.AddOption($":audio-track={audio}");
            _subtitles = choice.SubtitlesInVlc();
            var sub = _subtitles.ToList().FindIndex(s => s.Selected);
            media.AddOption($":sub-track={(sub >= 0 ? sub : 999)}");
            var files = _subtitles.Where(s => s.IsExternal).ToList();
            for (var i = 0; i < Math.Min(files.Count, Priorities); i++)
                media.AddSlave(MediaSlaveType.Subtitle, (uint)(Priorities - 1 - i), server.FileUrl(files[i].Key!));

            _filter ??= new(_host.Handle, _window.Filtering.FilterFailed);
            UseFilter();
            UseSound(true);
            UseSubtitles();
            UseOutput(engine);
            VlcLight.Use(engine.Player.NativeReference, _white > 0);
            engine.Player.Hwnd = _host.Handle;
#if DEBUG
            Dev.Note("film opens");
#endif
            if (!engine.Player.Play(media)) await Fail("VLC couldn't open this file.");
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is VLCException)
        {
            if (run == _run) await Fail(e is VLCException ? "VLC couldn't start." : "Can't reach the server.");
        }
    }

    // ---- Cable TV ----

    /// <summary>The channels. They show a banner of their own instead of the controls, and choose what comes next.</summary>
    internal CableTv? Tv { get; set; }
    private Airing? _air;
    private long _began;
    /// <summary>What the channel has on that is tuned in here, or null.</summary>
    internal Airing? Air => Active || Small ? _air : null;
    /// <summary>The channel has a break, and the next one is ready to begin.</summary>
    internal bool Waits { get; private set; }
    /// <summary>From a channel, here or at the host of the party. Plex is told nothing of it: no place, and not that it was watched.</summary>
    internal bool OnAir => _air is not null || Tv?.FromHost == true;

    /// <summary>The film stands still while a break of its channel has the screen and the speakers.</summary>
    internal void Interrupt(bool on)
    {
        if (!_started || Player is not { } p) return;
        _paused = on;
        // What goes to the receiver undecoded keeps the output for itself, also while it is paused.
        if (on && SendsSound && p.AudioTrack is > -1 and var track) { _hushed = track; p.SetPause(true); p.SetAudioTrack(-1); return; }
        if (!on && _hushed is { } back) { _hushed = null; p.SetAudioTrack(back); }
        p.SetPause(on);
    }
    private int? _hushed;
    /// <summary>It opens under the commercials before it, and stands still on its first picture until they are over.</summary>
    private bool _early;
    private void Lies(VlcEngine e)
    {
        _early = false;
        _started = _paused = true;
        if (_settings.AudioDelayMs != 0) e.Player.SetAudioDelay(_settings.AudioDelayMs * 1000L);
        if (Tv?.Holds() != true) { _paused = false; e.Player.SetPause(false); }
        _ = OnPicture();
    }
    /// <summary>The same for a film that has gone into the corner.</summary>
    internal void GoOnSmall()
    {
        if (Player is not { } p) return;
        if (_hushed is { } back) { _hushed = null; p.SetAudioTrack(back); }
        _paused = false;
        p.SetPause(false);
    }

    /// <summary>The picture is gone, and the next one is about to be chosen. The film before is no longer heard.</summary>
    internal async Task Blank()
    {
        _run++;
        Hold(Position);
        _seekTarget = null;
        _started = _pictured = Waits = false;
        if (Player is { } p) await Task.Run(p.Stop);
    }

    /// <summary>One film that can't be played is no reason to leave the channel.</summary>
    private Task Fail(string error)
    {
        if (_air is null || Tv is not { } tv) return Finish(error);
        _run++;
        _started = false;
        tv.Failed(error);
        return Task.CompletedTask;
    }

    // ---- Black bars that are part of the video ----

    private readonly FilmShapes _shapes = new();
    private FilmPicture _bars;   // What is known of this film. Whole, until something is.
    private int _rows;           // How many the video has.
    private bool _barsDone, _cropped;
    private bool _looked;        // This film was looked at, whatever came of it.
    private CancellationTokenSource _lookStop = new();
    private Task _looking = Task.CompletedTask;
    private const int FirstPlaces = 8, FirstMs = 4500, EveryMs = 45_000, RestMs = 1200, GrowMs = 500, ShelfRestMs = 4000, SoonPlaces = 5, ShelfMost = 12, FarPlaces = 16;

    private static double ShapeOf(PlexMedia m) => m.AspectRatio > 0.5 ? m.AspectRatio : m.Height > 0 ? (double)m.Width / m.Height : 16.0 / 9;

    /// <summary>The window is wider than 16:9 and than the video, so bars would keep the picture small.</summary>
    private bool WideWindow => !IsClip && _choice is { } c && Wide(c);

    private void LeaveBars()
    {
        _filter?.Watch(null);
        _lookStop.Cancel();
        (_lookStop, _bars, _barsDone, _looked) = (new(), default, false, false);
    }

    /// <summary>A few places of a film, looked at before it starts or right after.</summary>
    private sealed record FirstLook(string Part, CancellationTokenSource Stop) { public Task Ends { get; set; } = Task.CompletedTask; }
    private FirstLook? _first;
    private readonly HashSet<string> _unsure = []; // Looked at without learning enough. Not again before the next start of VibeCast.

    private bool Wide(MediaChoice c) => _settings.CropBars && c.Media.Height > 0 && _window.ViewSize is { Height: > 0 } view && BlackBars.Helps(view.Width / view.Height, ShapeOf(c.Media));

    /// <summary>Films are only looked at before they are opened when that costs nobody anything: not over the internet, nor on a connection that is paid by what it loads.</summary>
    private static bool MayLookAhead(PlexServer server)
    {
        if (!server.IsNear) return false;
        try { return Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetConnectionCost()?.NetworkCostType is null or Windows.Networking.Connectivity.NetworkCostType.Unrestricted or Windows.Networking.Connectivity.NetworkCostType.Unknown; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>Someone is looking at this title, so it may be played next. Finds its bars now, so that it starts at once and in the size it keeps.</summary>
    /// <param name="full">The title with its files.</param>
    public void LookAhead(PlexServer server, PlexItem full)
    {
        if (Small || full.Type is not ("movie" or "episode") || !MayLookAhead(server) || MediaChoice.Best(full) is not { } choice || !Wide(choice)) return;
        _ = Look(server, choice, full.Duration, Active ? 1 : 4); // One at a time while a film plays.
    }

    private int _shelf;
    /// <summary>
    /// Finds the bars of titles that are on a page, one after the other, so that whatever is chosen there starts in the size it keeps.
    /// Each is looked at once and then known for good. Waits while a film, a game or another app has the screen, and while a title in focus is looked at.
    /// </summary>
    /// <param name="full">Gives a title with its files.</param>
    public async void LookAhead(PlexServer server, IEnumerable<PlexItem> titles, Func<string, Task<PlexItem?>> full)
    {
        var turn = ++_shelf;
        foreach (var title in titles.Where(t => t.IsPlayable).Take(ShelfMost).ToList())
        {
            do await Task.Delay(ShelfRestMs); while (turn == _shelf && (Active || Small || !_window.PagesVisible && !_window.Home.IsVisible || _first is { Ends.IsCompleted: false }));
            if (turn != _shelf || !_settings.CropBars || !MayLookAhead(server)) return;
            if (_window.ViewSize is not { Height: > 0 } view || !BlackBars.Helps(view.Width / view.Height, 16.0 / 9)) return; // Nothing would come of it on this screen.
            try
            {
                if (await full(title.RatingKey) is not { } item || MediaChoice.Best(item) is not { } choice || !Wide(choice)) continue;
                if (turn != _shelf || Active || Small) continue;
                await Look(server, choice, item.Duration, 1); // There is no hurry, and the server may have others to serve.
            }
            catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        }
    }

    /// <summary>Looks at a few places of a film, unless that was done. What comes of it is in <see cref="_shapes"/>.</summary>
    /// <param name="soon">The film plays already, so fewer places have to do. The rest of it is looked through anyway.</param>
    private Task Look(PlexServer server, MediaChoice choice, long duration, int parallel, bool soon = false)
    {
        var part = choice.Part.Key;
        if (_shapes.Of(part) is not null || _unsure.Contains(part)) return Task.CompletedTask;
        if (_first is { Ends.IsCompleted: false } now && now.Part == part && !now.Stop.IsCancellationRequested) return now.Ends;
        _first?.Stop.Cancel();
        var first = _first = new(part, new());
        first.Ends = LookFirst(server, choice, duration, parallel, soon, first.Stop.Token);
        _looking = Task.WhenAll(_looking, first.Ends);
        return first.Ends;
    }

    private async Task LookFirst(PlexServer server, MediaChoice choice, long duration, int parallel, bool soon, CancellationToken stop)
    {
        try
        {
            var lib = (await Engine()).Lib;
            var (part, url, height, shape) = (choice.Part.Key, server.FileUrl(choice.Part.Key), choice.Media.Height, ShapeOf(choice.Media));
            var length = choice.Part.Duration is > 0 and var ms ? ms : duration;
            if (length <= 0 || stop.IsCancellationRequested) return;
            using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
            enough.CancelAfter(soon ? server.IsNear ? 2 * FirstMs : FirstMs : // Over the internet the film itself needs the connection.
                 FirstMs * 4 / parallel);
            var (seen, rows) = (new List<(int, int)>(), height);
            // The first and last minutes are often dark, and logos and credits have shapes of their own. They are looked at later.
            try
            {
                await Parallel.ForAsync(0, FirstPlaces, new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = enough.Token }, async (i, token) =>
                {
                    if (await FilmShapes.Look(lib, url, height, (long)(length * (0.08 + 0.8 * i / (FirstPlaces - 1))), token) is not { } black) return;
                    lock (seen)
                    {
                        seen.Add((black.Top, black.Bottom));
                        rows = black.Real;
                        if (BlackBars.Judge(seen, height, shape) is { } so && (so.Whole || soon && seen.Count >= SoonPlaces)) enough.Cancel(); // More pictures can't change that it is whole.
                    }
                });
            }
            catch (OperationCanceledException) { }
            if (BlackBars.Judge(seen, height, shape) is { } found) _shapes.Keep(part, found, rows, found.Whole);
            else if (!stop.IsCancellationRequested && seen.Count >= SoonPlaces) _unsure.Add(part); // With fewer, the server was slow, and the next time may do better.
#if DEBUG
            Dev.Note($"{FilmShapes.Loaded / 1e6:0} MB so far, bars: {(_shapes.Of(part) is { } k ? k.ToString() : "not known")}");
#endif
        }
        catch (VLCException) { } // The film itself then says so.
    }

    /// <summary>Uses what is known of the film.</summary>
    private void TakeBars(MediaChoice choice)
    {
        if (_first is { } first && first.Part != choice.Part.Key) first.Stop.Cancel();
        if (!WideWindow || _shapes.Of(choice.Part.Key) is not { } known) return;
        (_bars, _rows, _barsDone, _looked) = (known.Picture, known.Height, known.Done, true);
    }

    /// <summary>Starts looking while the film opens. When the bars are known before its first picture, it has the right size from the start.</summary>
    private async Task BarsBeforePicture(MediaChoice choice, int run)
    {
        if (!WideWindow) return;
        await Look(_server, choice, _item?.Duration ?? 0, FirstPlaces, true);
        if (run != _run || !Active || _pictured || _looked) return;
        TakeBars(choice);
        if (_looked && Player is { State: VLCState.Opening or VLCState.Buffering or VLCState.Playing }) CropBars(); // Before that, Play does it.
    }

    /// <summary>For a film that already plays.</summary>
    private async Task FindBars(int run)
    {
        if (_looked || !WideWindow || _choice is not { } choice) return;
        _looked = true;
        await Look(_server, choice, _item?.Duration ?? 0, FirstPlaces, true);
        if (run == _run) TakeBars(choice);
    }

    /// <summary>Has VLC leave the bars out, or show everything. VLC keeps this from film to film.</summary>
    /// <param name="share">Less than 1 while the picture grows into its size.</param>
    private void CropBars(double share = 1)
    {
        if (Player is not { } p) return;
        _cropped = !_bars.Whole && WideWindow;
        var (top, bottom) = ((int)Math.Round(_rows * _bars.Top * share) & ~1, (int)Math.Round(_rows * _bars.Bottom * share) & ~1);
        p.CropGeometry = _cropped ? $"0+{top}+0+{bottom}" : null; // What to leave out at the left, top, right and bottom. VLC 3 miscalculates the other way of saying it, with a size and a place.
        if (_cropped || _filter is not null) (_filter ??= new(_host.Handle, _window.Filtering.FilterFailed)).Watch(_cropped ? () => On(ShowWhole) : null);
        TellSize();
    }

    /// <summary>Something of the picture is in the bars after all, such as a scene for IMAX. From now on this film is shown whole, so that its size changes once at most.</summary>
    private void ShowWhole()
    {
        if (!_cropped || _choice is not { } choice) return;
        _lookStop.Cancel(); // Nothing is left to find out.
        (_lookStop, _bars, _barsDone) = (new(), default, true);
        _shapes.Keep(choice.Part.Key, default, _rows, true);
        CropBars();
#if DEBUG
        Dev.Note("shown whole from here on");
#endif
    }

    /// <summary>While a film plays without its bars, the rest of it is looked through, one picture at a time, for scenes that are taller.</summary>
    private void LookOn()
    {
        if (!_cropped || _barsDone || _choice is not { } choice || Player is null) return;
        var (lib, url, stop) = (_engine!.Result.Lib, _server.FileUrl(choice.Part.Key), _lookStop.Token);
        var (bars, height, from, length) = (_bars, choice.Media.Height, Position, choice.Part.Duration is > 0 and var ms ? ms : _item?.Duration ?? 0);
        _shapes.Keep(choice.Part.Key, bars, _rows, false);
        var every = MayLookAhead(_server) ? EveryMs : Math.Max(EveryMs, length / FarPlaces); // Each picture loads a few megabytes. The edges are watched all the same.
        var look = Task.Run(async () =>
        {
            foreach (var at in BlackBars.Places(from + every / 2, length, every))
            {
                do await Task.Delay(RestMs, stop); while (_buffering); // The film comes first.
                if (await FilmShapes.Look(lib, url, height, at, stop) is not { } rows) continue;
                if (rows.Top >= height * bars.Top && rows.Bottom >= height * bars.Bottom) continue;
#if DEBUG
                Dev.Note($"taller picture at {at / 1000} s: {rows}");
#endif
                On(ShowWhole);
                return;
            }
            On(() =>
            {
                if (!_cropped || stop.IsCancellationRequested) return;
                _barsDone = true;
                _shapes.Keep(choice.Part.Key, bars, _rows, true);
#if DEBUG
                Dev.Note("looked through the whole film");
#endif
            });
        }, stop);
        _looking = Task.WhenAll(_looking, look.ContinueWith(_ => { }, TaskScheduler.Default));
    }

    /// <summary>The window has another shape. A film that was not looked at yet, because the window was not wide, is looked at now.</summary>
    private async void FitWindow()
    {
        if (!Active || !_pictured || _cropped == (!_bars.Whole && WideWindow) && (_looked || !WideWindow)) return;
        var run = _run;
        await FindBars(run);
        if (run != _run || !Active) return;
        if (!_cropped && !_bars.Whole && WideWindow)
        {
            var bars = _bars;
            for (var time = Stopwatch.StartNew(); time.ElapsedMilliseconds < GrowMs; await Task.Delay(15))
            {
                if (run != _run || !Active || _bars != bars || !WideWindow) return;
                var at = time.ElapsedMilliseconds / (double)GrowMs;
                CropBars(at * at * (3 - 2 * at));
            }
            if (run != _run || !Active || _bars != bars) return;
        }
        CropBars();
        LookOn();
    }

    private async Task LookEnds()
    {
        _lookStop.Cancel();
        _first?.Stop.Cancel();
        try { await _looking; }
        catch (OperationCanceledException) { }
    }

    private FilmFilter? _filter;
    /// <summary>For checks.</summary>
    internal string? Filtered => _filter?.Describe();
#if DEBUG
    /// <summary>VLC goes over to another output by itself, as when the chosen one was away for a moment.</summary>
    internal async Task LoseOutput() => (await Engine()).Player.SetOutputDevice("{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}");
    internal async Task<string> Light() => _filter is null ? "no film" : await Task.WhenAny(_filter.Probe(), Task.Delay(3000).ContinueWith(_ => "no picture came")).Unwrap() + $", lit {_white > 0}, white {_white}";
#endif

    /// <summary>Some filters work on the film's own pixels, and not on those of the screen.</summary>
    private void TellSize()
    {
        if (_filter is null || Player is not { } p) return;
        uint w = 0, h = 0;
        _filter.Made = p.Size(0, ref w, ref h) && w > 0 && h > 0 ? ((int)w, (int)Math.Round(h * (_cropped ? _bars.Height : 1))) : default;
    }

    /// <summary>The film or episode, and its series, as this Plex server calls them.</summary>
    internal Watched Watched => new("plex", _item is { RatingKey.Length: > 0 } i ? $"{_settings.ServerId}/{i.RatingKey}" : null, _item is { Type: "episode", GrandparentRatingKey: { Length: > 0 } show } ? $"{_settings.ServerId}/{show}" : null);

    /// <summary>Puts the chosen filter on the film, or takes it off. Shows at once, also while the film is paused.</summary>
    public void UseFilter()
    {
        if (_filter is null) return;
        TellSize();
        var choice = _settings.VideoFilters.Find(Watched).Choice;
        var filter = _window.Plugins.Filters.FirstOrDefault(f => f.Id == choice.Filter);
        _filter.HdrFilm = _choice?.Hdr is HdrKind.Hdr10 or HdrKind.Hlg or HdrKind.DolbyVision;
        _filter.White = _white;
        try { _filter.Use(filter, filter?.Values(choice)); }
        catch (Exception e) { _window.Filtering.FilterFailed(filter!, e); }
    }

    private MediaPlayer? _soundOn; // The player that was told about a mode, and how it sends Dolby and DTS since.
    private int _sends;

    /// <summary>Puts the chosen sound mode on the film, or takes it off. Can be heard at once. A player that never had one is left alone.</summary>
    /// <param name="next">For the next film, so nothing plays.</param>
    public void UseSound(bool next = false)
    {
        if (Player is not { } p) return;
        var choice = _settings.FilmSound;
        if (!choice.Active && !_settings.Passthrough && _soundOn != p) return; // Undecoded sound always needs it, or it begins late. See Play in vlc/vibecast.c.
        var normal = _settings.Passthrough ? 2 : 0;
        if (_soundOn != p) _sends = normal;
        var sends = choice.Active && _settings.ModesForDolby ? 0 : normal;
        _soundOn = p;
        if (!FilmSound.Use(p.NativeReference, choice, _settings.AudioDevice, sends, !next) || sends == _sends) return;
        _sends = sends;
        // Whether a track is decoded is settled when it starts.
        if (_started && p.AudioTrack is > -1 and var track) { p.SetAudioTrack(-1); p.SetAudioTrack(track); }
    }

    private bool _decodes; // Sending this film's Dolby or DTS undecoded gave no sound, so it is decoded here.
    private bool _undo; // VLC still has to hear that the next one may be sent again.

    /// <summary>
    /// Before each film. VLC keeps its sound output from film to film, and when the chosen device was away for a moment, as with a receiver that
    /// was switched or an output that changed its format, VLC took the usual one of Windows and never came back.
    /// </summary>
    private void UseOutput(VlcEngine engine)
    {
        engine.Sound.Begin();
        if (_undo)
        {
            _undo = false;
            FilmSound.Use(engine.Player.NativeReference, _settings.FilmSound, _settings.AudioDevice, _soundOn == engine.Player ? _sends : _settings.Passthrough ? 2 : 0);
        }
        if (_settings.AudioDevice is { Length: > 0 } device) engine.Player.SetOutputDevice(device);
    }

    private const int SoundAfterMs = 2500, SoundForMs = 1500;

    /// <summary>Notes how the sound of a film went out. When none does, the track starts once more, decoded on this PC.</summary>
    private async Task CheckSound(int run)
    {
        if (_choice is not { } choice || Player is not { } p || !_engine!.IsCompletedSuccessfully) return;
        var notes = _engine.Result.Sound;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var flows = false;
            for (var tries = 0; ; tries++)
            {
                await Task.Delay(SoundAfterMs);
                if (run != _run || !Active || _hushed is not null || p.AudioTrack < 0 && choice.Audio.Count == 0) return;
                if (!Runs(p)) { if (tries > 200) return; continue; }
                var (at, before) = (p.Time, Played(p));
                await Task.Delay(SoundForMs);
                if (run != _run || !Active) return;
                // Only while the film itself moved on. A pause, a jump or a slow line proves nothing.
                if (!Runs(p) || p.Time - at is < SoundForMs / 2 or > SoundForMs * 2) continue;
                flows = SoundNotes.Flows(before, Played(p));
                break;
            }
#if DEBUG
            if (attempt == 0 && Environment.GetEnvironmentVariable("VIBECAST_DEAF") == "1") flows = false; // A check of what happens then.
#endif
            var track = _heard ?? choice.CurrentAudio;
            InputLog.Note($"Sound of the film: {track?.Codec ?? "no track"}, {track?.Channels} channels, {notes.Tell()}. {(flows ? "It plays" : "NO SOUND GOES OUT")}{(attempt > 0 ? ", after another start" : "")}{(flows && FilmSound.LateMs is { } late ? FormattableString.Invariant($", {Math.Abs(late):0} ms {(late < 0 ? "before" : "after")} the picture as it leaves this PC") : "")}. "
                + $"Passthrough {(_settings.Passthrough ? "on" : "off")}, sound mode {(_settings.FilmSound.Active ? _settings.FilmSound.Name : "none")}, Windows' usual output has {await Task.Run(SurroundOutput.Tell)}, VibeCast's volume {(_window.OwnVolume.IsReceivers ? "is the receiver's" : _window.OwnVolume.Status)}");
            if (_window.OwnVolume.IsReceivers) _window.Receivers.NoteSignal("with a film", 0);
            if (flows || attempt > 0 || run != _run || p.AudioTrack is not (> -1 and var id)) return;
            if (SendsSound && FilmSound.Use(p.NativeReference, _settings.FilmSound, _settings.AudioDevice, 0))
            {
                _decodes = _undo = true;
                await _window.SurroundOut.Use(Film, NeedsSurround, _settings.AudioDevice); // It goes through Windows' mixer now.
                if (run != _run || !Active) return;
            }
            if (_settings.AudioDevice is { Length: > 0 } device) p.SetOutputDevice(device);
            p.SetAudioTrack(-1);
            p.SetAudioTrack(id);
        }

        bool Runs(MediaPlayer player) => !_paused && !_buffering && _seekTarget is null && player.State == VLCState.Playing;
        static int Played(MediaPlayer player)
        {
            using var media = player.Media;
            return media?.Statistics.PlayedAudioBuffers ?? 0;
        }
    }

    public void SetSound(SoundChoice choice)
    {
        _settings.FilmSound = choice;
        ChangeSound();
    }

    private const string Film = "film";
    private PlexStream? _heard; // The sound track that was chosen during the film.
    private int _soundTurn;

    /// <summary>The film goes to the receiver undecoded, which leaves no room for any other sound.</summary>
    internal bool SendsSound => Active && _settings.Passthrough && !_decodes && !(_settings.FilmSound.Active && _settings.ModesForDolby) && (_heard ?? _choice?.CurrentAudio) is { IsBitstream: true };
    /// <summary>Whether Windows has to send surround for the film. What goes to the receiver undecoded doesn't pass through Windows' mixer.</summary>
    private bool NeedsSurround => (_heard ?? _choice?.CurrentAudio) is { } track && !(_settings.Passthrough && !_decodes && !(_settings.FilmSound.Active && _settings.ModesForDolby) && track.IsBitstream)
        && (_settings.FilmSound.Surround || track.Channels > 2);

    /// <summary>The film goes on with another mode. Windows is set to surround first, since the mode looks at how many speakers there are.</summary>
    private async void ChangeSound()
    {
        var (turn, run) = (++_soundTurn, _run);
        var needs = Active && NeedsSurround;
        if (needs) await _window.SurroundOut.Use(Film, true, _settings.AudioDevice);
        if (turn != _soundTurn || run != _run) return; // Another step came meanwhile, and does this.
        UseSound();
        if (Active && !needs) await _window.SurroundOut.Use(Film, false);
    }

    private async void PickedAudio(PlexStream track)
    {
        _heard = track;
        if (Active) await _window.SurroundOut.Use(Film, NeedsSurround, _settings.AudioDevice);
    }

    public MenuItem ModesForDolby => new("Apply to Dolby and DTS", SwitchDolby, Then.Stay) { On = () => _settings.ModesForDolby, Adjust = _ => SwitchDolby(), Help = MainWindow.DolbyHelp };

    internal const string NextLine = "Changes apply from the next line. " + SubtitleLooks.Own;

    private void SwitchDolby()
    {
        _settings.ModesForDolby = !_settings.ModesForDolby;
        ChangeSound();
        _window.SaveSoon();
    }

    /// <summary>What the chosen sound mode does here, or why it can't.</summary>
    public string SoundNow()
    {
        var c = _settings.FilmSound;
        if (!c.Active) return "Surround sound, dialogue boost and night mode.";
        if (!_pictured) return "Applies to all Plex films until you turn it off.";
        return FilmSound.Now switch
        {
            null when _settings.Passthrough => "This film is sent to your receiver unchanged, so sound modes don't apply. See “Apply to Dolby and DTS”.",
            null => "Sound modes don't support this film's audio.",
            (_, <= 2) when SoundMode.Of(c.Mode) is not null => _settings.AutoSurround ? "This sound output only supports stereo. Surround requires a TV or receiver that supports 5.1 or 7.1."
                : "Windows is set to stereo. For surround, turn on Automatic surround output in Settings > Sound.",
            var (from, to) => $"{Set(from)} in the film, {Set(to)} to your speakers.",
        };
        static string Set(int n) => n switch { 1 => "Mono", 2 => "Stereo", 6 => "5.1", 7 => "6.1", 8 => "7.1", _ => $"{n} channels" };
    }

    /// <summary>Puts the chosen look on subtitles without one of their own. A film that plays takes it up with the next line.</summary>
    public void UseSubtitles()
    {
        if (Player is { } p) FilmSubtitles.Use(p.NativeReference, _settings.Subtitles);
    }

    // ---- A film that is about to begin ----

    private (PlexItem Film, long When)? _ready;
    private int _readies;
    private bool _switched;
    /// <summary>
    /// Does what takes long before a film can begin, while something else is on the screen: it reads what there is of it, and the screen and the sound
    /// change to what it needs. Only the refresh rate waits, for whatever is on now has to move smoothly.
    /// </summary>
    /// <returns>Done when the screen has what it needs. A real one is black for some seconds while it changes over.</returns>
    public async Task Ready(PlexServer server, PlexItem item)
    {
        if (Active || Ending || Small) return;
        var turn = ++_readies;
        bool Gone() => turn != _readies || Active;
        try
        {
            var full = await server.GetItemAsync(item.RatingKey);
            if (Gone() || full is null || MediaChoice.Best(full) is not { } choice) return;
            _ready = (full, Environment.TickCount64);
            (_choice, _heard, _switched) = (choice, null, true);
            await _window.MusicRests();
            if (Gone()) return;
            await _window.Atmos.Off();
            if (Gone()) return;
            await _window.SurroundOut.Use(Film, NeedsSurround, _settings.AudioDevice);
            if (Gone()) return;
            if (choice.Hdr is not (HdrKind.Hdr10 or HdrKind.Hlg or HdrKind.DolbyVision)) await _window.Hdr.Off();
            else if (_settings.AutoHdr) await _window.Hdr.On(_window.Display.Device);
            if (!Gone()) _ = Warm();
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is VLCException) { } // Whoever starts it hears of it.
    }

    private async Task Warm() { try { await Engine(); } catch (VLCException) { } }

    /// <summary>It doesn't begin after all.</summary>
    public void Unready()
    {
        _readies++;
        _ready = null;
        if (!_switched) return;
        _switched = false;
        if (Active) return; // It is the film's now, which puts it back.
        _ = _window.Hdr.Off();
        _ = _window.SurroundOut.Use(Film, false);
    }

    /// <summary>Until it has a picture, another one stays. The controls only come up when that takes long.</summary>
    internal bool Behind { get; set; }
    private const int BehindMs = 6000;

    private int _white; // This film has no HDR, but goes to the screen as HDR, with its white at so many nits. 0 for all others. See FilmLight.

    private async Task PrepareDisplay(MediaChoice choice)
    {
        var device = _displayDevice = _window.Display.Device;
        var wantHdr = choice.Hdr is HdrKind.Hdr10 or HdrKind.Hlg or HdrKind.DolbyVision;
        var run = _run;
        // VLC asks the display what it can show when it opens, so wait until the switch is real.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var before = Displays.CurrentHz(device);
        await _window.MusicRests();
        if (run != _run) return;
        await _window.Atmos.Off(); // It would be in the way of Dolby and DTS that go to the receiver untouched.
        if (run != _run) return;
        var sound = clock.ElapsedMilliseconds;
        await _window.SurroundOut.Use(Film, NeedsSurround, _settings.AudioDevice); // VLC looks at the speakers when it opens.
        var speakers = clock.ElapsedMilliseconds;
        if (!wantHdr) await _window.Hdr.Off();
        else if (_settings.AutoHdr) await _window.Hdr.On(device);
        if (run != _run) return; // Stopped meanwhile, which has put the display back.
        var hdr = clock.ElapsedMilliseconds;
        // In a window the rest of the desktop is in use too, so its refresh rate is left alone. A channel goes from one film to the next, and a screen that goes black each time would be worse.
        await _rate;
        if (run != _run) return;
        if (_settings.MatchRefreshRate && !OnAir && _window.Fullscreen && choice.Video is { FrameRate: > 0 } v && await Task.Run(() => Displays.MatchRefreshRate(device, v.FrameRate)))
        {
            _refreshChanged = true;
            await Task.Delay(800);
        }
        // Asked at the very end, because the switches before may have changed it.
        var (on, white) = await Task.Run(() => Displays.GetHdr(device).On ? (true, Displays.White(device)) : (false, 0));
        if (run != _run) return;
        _white = on && choice.Hdr == HdrKind.Sdr && FilmLight.Knows(choice.Video?.ColorTrc) ? FilmLight.White(_settings.FilmNits, _settings.FilmLight) : 0;
        if (_white > FilmLight.WhiteNits && !FilmLight.Sure(choice.Video?.ColorTrc, choice.Video?.BitDepth)) _white = FilmLight.WhiteNits;
        InputLog.Note(FormattableString.Invariant($"A film begins: {choice.Hdr} (curve {choice.Video?.ColorTrc ?? "not named"}, {choice.Video?.BitDepth?.ToString() ?? "?"} bits), {(on ? $"the screen is in HDR, Windows shows white at {white:0} nits{(_white > 0 ? $", this film at {_white}" : "")}" : "the screen is not in HDR")}, {choice.Media.Width}x{choice.Media.Height}, {choice.Video?.FrameRate:0.###} pictures a second, the screen went from {before} to {Displays.CurrentHz(device)} Hz. In ms: Atmos {sound}, speakers {speakers - sound}, HDR {hdr - speakers}, refresh rate {clock.ElapsedMilliseconds - hdr}"));
    }

    private void OnPlaying(VlcEngine e)
    {
        _paused = false;
        if (!_started)
        {
            _started = true;
            if (_settings.AudioDelayMs != 0) e.Player.SetAudioDelay(_settings.AudioDelayMs * 1000L);
        }
        Report("playing");
        if (_quietly) UpdateBar(); else ShowBar();
    }

    /// <summary>Time has moved, so there is a picture.</summary>
    private async Task OnPicture()
    {
        if (_pictured || !_started) return;
        _pictured = true;
        TellSize();
#if DEBUG
        Dev.Mark("pictured");
        Dev.Note("pictured");
#endif
        foreach (var s in _subtitles.Where(s => s.IsExternal).Skip(Priorities)) // One after the other, so in this order.
            Player?.AddSlave(MediaSlaveType.Subtitle, _server.FileUrl(s.Key!), false);
        BuildButtons(); // VLC knows its tracks now, and how long the film really is.
        if (_looked) LookOn(); else FitWindow();
        PlaceTicks();
        var run = _run;
        _ = CheckSound(run);
        await Task.Delay(FirstPictureMs);
        if (run == _run && Active) PictureReady?.Invoke();
    }
    /// <summary>How many files VLC can be given in a certain order before the film opens. See <see cref="MediaChoice.SubtitlesInVlc"/>.</summary>
    private const int Priorities = 5;
    /// <summary>VLC's clock starts a moment before the first picture is drawn.</summary>
    internal const int FirstPictureMs = 180;

    /// <summary>Whether the next episode may start by itself. A party with a queue goes on with that instead.</summary>
    public Func<bool>? MayGoOn { get; set; }
    /// <summary>Whether something else follows at once, chosen by the party, in whatever app. The player then waits for it instead of making way for the pages.</summary>
    public Func<bool>? Follows { get; set; }
    private bool _over; // This one has ended, and waits for that.
    private const int FollowMs = 15_000;
    /// <summary>The film has ended, and the next one is not here yet.</summary>
    internal bool Over => _over;
    private bool GoesOn => _settings.AutoplayNext && MayGoOn?.Invoke() != false;

    private async Task OnEnd()
    {
        var item = _item!;
        var server = _server;
        Report("stopped", Length);
        var run = ++_run; // Nothing more from the finished title.
        _started = false;
        _seekTarget = null;
        Hold(Length);
        if (IsClip) { await Finish(null); return; }
        if (_air is not null && MayGoOn?.Invoke() != false && Tv is { } tv) { tv.Ended(); return; }
        if (_air is null && Tv?.FromHost == true && MayGoOn?.Invoke() != false)
        {
            // The host's channel has a break, and what comes next is theirs to begin.
            _over = true;
            Tv.Rests();
            for (var i = 0; i < 1200 && run == _run && Tv.FromHost; i++) await Task.Delay(500);
            if (run == _run) await Finish(null);
            return;
        }
        _over = Follows?.Invoke() == true;
        try { if (!OnAir) await server.SetWatchedAsync(item, true); }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        if (run != _run) return;
        if (_over)
        {
            await Task.Delay(FollowMs);
            if (run == _run) await Finish(null); // It did not come.
            return;
        }
        PlexItem? next = null;
        if (GoesOn && !_stay) next = _next ?? await Neighbour(item, 1);
        if (run != _run) return;
        if (next is null) { await Finish(null); return; }
        if (Player is { } p) await Task.Run(p.Stop);
        if (run == _run) await Play(server, next, true);
    }

    private async Task<PlexItem?> Neighbour(PlexItem item, int by)
    {
        if (item.Type != "episode" || item.GrandparentRatingKey is null) return null;
        try
        {
            var all = await _server.GetEpisodesAsync(item.GrandparentRatingKey);
            var i = all.FindIndex(e => e.RatingKey == item.RatingKey);
            return i < 0 ? null : all.ElementAtOrDefault(i + by);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return null; }
    }

    /// <summary>Asks early for the episode after this one, so that its picture is there when it is offered.</summary>
    private async void FindNext(PlexItem item, int run)
    {
        if (await Neighbour(item, 1) is not { } next || run != _run) return;
        _next = next;
        BuildButtons();
        _nextCard.Fill(next, null);
        if ((next.Thumb ?? next.Art) is not { } art) return;
        if (await _window.Images.LoadAsync(PlexServer.ImagePath(art, 480, 270), 480, CancellationToken.None) is { } picture && run == _run) _nextCard.Fill(next, picture);
    }

    public bool IsEpisode => _item?.Type == "episode";
    /// <summary>A trailer or the like. Plex keeps no place in it and does not count it as watched.</summary>
    public bool IsClip => _item?.Type == "clip";
    public PlexItem? Item => _item;
    /// <summary>There is a page about it, or about its series.</summary>
    private bool HasPage => _item is { Type: "movie" } or { Type: "episode", GrandparentRatingKey: not null };
    /// <summary>Where the film is, and how long it is, in milliseconds.</summary>
    public (long At, long Length) Time => (Position, Length);
    public bool Started => _started;
    internal bool Pictured => _pictured;

    public void StartAgain()
    {
        if (!_started || Refuses()) return;
        _seekTarget = 0;
        _marker = _passed = null; // An intro at the start is offered again.
        ApplySeek();
        SetPaused(false);
        ShowBar();
    }

    public async void Jump(int by)
    {
        var run = _run;
        if (_item is null || await Neighbour(_item, by) is not { } next || run != _run) return;
        if (Asks is { } asks && await asks(next, () => { if (run == _run) _ = GoOnWith(next); }) || run != _run) return;
        await GoOnWith(next);
    }
    /// <summary>Whether a party has to be asked before another episode comes on. It then plays it here by the second, or not at all.</summary>
    internal Func<PlexItem, Action, Task<bool>>? Asks { get; set; }

    /// <summary>From one film straight to another one. The player, the screen and the sound stay as they are where the next one needs the same.</summary>
    internal async Task GoOnWith(PlexItem next, bool fromStart = false, Airing? air = null, long? at = null)
    {
        Report("stopped");
        var run = ++_run;
        Hold(Position); // VLC goes back to 0 when it stops.
        _seekTarget = null;
        _started = false;
        if (Player is { } p) await Task.Run(p.Stop);
        if (run == _run) await Play(_server, next, fromStart, air, at);
    }

    /// <param name="plain">Without showing the page the film came from.</param>
    /// <param name="hands">Whatever comes next takes care of HDR. Turning it off and on again would only take time.</param>
    /// <param name="rate">Whoever calls this gives the refresh rate back too, with <see cref="RateBack"/>.</param>
    /// <param name="until">The player stands still and silent until then, because its last picture is still on the screen.</param>
    public Task Stop(bool plain = false, bool hands = false, bool rate = false, Task? until = null)
    {
        if (!Active) return _ending;
        (_hands, _keepsRate, _until) = (hands, rate, until);
        if (_started) Report("stopped");
        return Finish(null, plain);
    }

    private bool _hands, _keepsRate;
    private Task? _until;
    private Task _ending = Task.CompletedTask;
    /// <summary>The film is over, but VLC and the display are not ready for anything else yet.</summary>
    public bool Ending { get; private set; }

    /// <summary>The film left the whole window but plays on in the corner. For everything else here, nothing is playing.</summary>
    internal bool Small { get; private set; }
    /// <summary>Whether this film goes into the corner instead of ending.</summary>
    public Func<PlexItem, bool>? Lends { get; set; }
    /// <summary>Takes it there, and shows the page again unless told not to. False when that isn't possible.</summary>
    public Func<bool, Task<bool>>? Shrinking { get; set; }
    /// <summary>The film needs the screen in HDR.</summary>
    internal bool IsHdr => _choice?.Hdr is HdrKind.Hdr10 or HdrKind.Hlg or HdrKind.DolbyVision;
    internal MediaPlayer? Lent => Small ? Player : null;

    /// <summary>The film in the corner has the whole window again, and all its controls. False when it is over.</summary>
    internal bool TakeBack()
    {
        if (!Small || Player is not { State: VLCState.Playing or VLCState.Paused or VLCState.Buffering } p) return false;
        Small = false;
        _run++;
        Active = _started = _pictured = true;
        (_paused, _buffering, _dragging, _onButtons, _seekTarget, _held) = (p.State == VLCState.Paused, false, false, false, null, null);
        BuildButtons();
        PlaceTicks();
        _tick.Start();
        _host.PointerVisible = false;
        CropBars(); // Watching the edges ended with the controls.
        LookOn();
        Report(_paused ? "paused" : "playing");
        if (_paused) ShowBar();
        return true;
    }

    /// <summary>The film in the corner is no longer wanted.</summary>
    internal void EndSmall()
    {
        if (!Small) return;
        Small = false;
        Ending = true;
        _ending = Rest();
        async Task Rest()
        {
            try
            {
                if (Player is { } p) await Task.Run(p.Stop);
                _filter?.Rest();
                RateBack();
                Displays.KeepAwake(false);
                _ = _window.SurroundOut.Use(Film, false);
            }
            finally { Ending = false; }
        }
    }

    private Task _rate = Task.CompletedTask;
    /// <summary>The screen has the refresh rate again that it had before the film.</summary>
    internal void RateBack()
    {
        if (!_refreshChanged || _displayDevice is not { } device) return;
        _refreshChanged = false;
        // Windows only answers once the screen has switched, which can take seconds. The page goes on meanwhile.
        _rate = Task.Run(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Displays.RestoreRefreshRate(device);
            InputLog.Note($"The screen has its own refresh rate back, after {clock.ElapsedMilliseconds} ms");
        });
    }

    private Task Finish(string? error, bool plain = true) => Active ? _ending = End(error, plain) : _ending;

    private async Task End(string? error, bool plain)
    {
        var until = _until;
        _until = null;
        if (until is not null && _started) Player?.SetPause(true);
        var live = !plain && _pictured && Player?.State is VLCState.Playing or VLCState.Paused or VLCState.Buffering;
        var stays = error is null && _pictured && Player?.State is VLCState.Playing or VLCState.Paused && _item is { } film && Lends?.Invoke(film) == true;
        Ending = true;
        Behind = false;
        if (live)
        {
            if (!stays) Player!.SetPause(true); // The picture that flies back is still, and there is no more sound.
            // Plex keeps no place in the first minute, and counts what is nearly over as watched.
            if (_item is { } item && !IsClip && !OnAir && (item.ViewOffset > 0 || Position >= 60_000) && Length > 0 && Position is > 0 and var at && at < Length * 0.9) Left?.Invoke(item, at);
        }
        Active = _started = _pictured = _over = false;
        _run++;
        _lookStop.Cancel();
        EndPictures();
        _tick.Stop();
        _seek.Stop();
        HideBar();
        Tv?.Leave(stays ? _air : null);
        foreach (var o in Overlays.ToList()) o.Hide(); // At once, because the film is about to shrink.
        _host.PointerVisible = true;
        if (stays)
        {
            Small = true;
            if (await Shrinking!(plain))
            {
                Ending = false;
                Finished?.Invoke(null);
                return;
            }
            Small = false;
            if (live) Player!.SetPause(true);
        }
        var back = false; // The home page is there already.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Stopping waits for VLC's own window thread, so it must not hold up this one.
        try
        {
            if (Player is { } p)
            {
                if (live && Leaving is { } leave) back = await leave();
                if (until is not null) await until;
                clock.Restart();
                await Task.Run(p.Stop);
                _filter?.Rest();
            }
            if (!_keepsRate) RateBack();
            // The pages of Plex wait for this, because a preview would keep the wrong colours. The home page has none, and takes buttons meanwhile.
            if (!_hands && _window.Hdr.Off() is var off && !back) await off;
            Displays.KeepAwake(false);
            _ = _window.SurroundOut.Use(Film, false); // Not waited for: it stays a moment, for the next episode.
            InputLog.Note($"The film is over, and the player let go after {clock.ElapsedMilliseconds} ms");
        }
        finally { Ending = _hands = _keepsRate = false; }
#if DEBUG
        Dev.Note("pages come back");
#endif
        Finished?.Invoke(error);
    }

    private bool _leaving;

    /// <summary>VibeCast is closing: silence, and nothing over the closing animation.</summary>
    public void Leave()
    {
        _leaving = true;
        Tv?.Leave();
        if (Active) SetPaused(true);
        foreach (var o in Overlays.ToList()) o.Hide();
    }

    public async Task Shutdown()
    {
        var ends = Stop();
        var told = _told;
        await ends;
        RateBack();
        EndSmall();
        await _ending;
        await LookEnds();
        if (_engine is not null)
        {
            try { var e = await _engine; await Task.Run(e.Dispose); }
            catch (VLCException) { }
        }
        await Task.WhenAny(Task.WhenAll(told, _rate), Task.Delay(3000)); // Plex has to know the place, and the screen has its own refresh rate back.
    }

    // ---- Progress ----

    private long Length => Player is { Length: > 0 } p && _started ? p.Length : _item?.Duration ?? 0;
    private long Position => _seekTarget ?? _held ?? (_started && Player is { } p ? Math.Max(0, p.Time) : _item?.ViewOffset ?? 0);

    /// <summary>The timeline stays at this place until VLC has got there.</summary>
    private void Hold(long at) => (_held, _heldUntil) = (Math.Max(0, at), long.MaxValue);

    /// <summary>VLC may start a little before the place it was given, or at 0 with a file that can't be entered in the middle. That shows after a while.</summary>
    private void LetGo(long now)
    {
        if (_held is not { } at || !_started || Player is not { Time: > 0 } p) return;
        if (_heldUntil == long.MaxValue) _heldUntil = now + 3000;
        if (p.Time >= at || now > _heldUntil) _held = null;
    }

    private Task _told = Task.CompletedTask;

    private async void Report(string state, long? at = null)
    {
        if (_item is not { } item || !_started || IsClip || OnAir) return;
        // Whether the host has it from a channel comes a moment after the film itself.
        if (_window.Together is { With: true, IsHost: false } && Environment.TickCount64 - _began < KnownMs) { _lastReport = Environment.TickCount64 - ReportEveryMs + KnownMs; return; }
        _lastReport = Environment.TickCount64;
        try { await (_told = _server.ReportTimelineAsync(item, state, at ?? Position, Length)); }
        catch (Exception e) when (Errors.IsNetwork(e)) { /* progress is retried by the next report */ }
    }

    private const long KnownMs = 5000;
    private const int PartyBufferMs = 4000;

    private void Tick()
    {
        var now = Environment.TickCount64;
        if (Behind && !_pictured && now - _began > BehindMs) { Behind = false; ShowBar(); }
        if (_seekTarget is not null && !_dragging && !_seek.IsEnabled && now > _seekHoldUntil) _seekTarget = null;
        LetGo(now);
        if (_started && !_paused && now - _lastReport > ReportEveryMs) Report("playing");
        if (_bar.Open)
        {
            if (_started && !Stands && (!_buffering || _quietly) && !_dragging && now > _hideAt) { HideBar(); _host.PointerVisible = false; }
            else UpdateBar();
        }
        if (_details.Open) UpdateInfo();
        if (_hoverUntil > 0 && now > _hoverUntil && _seekTarget is null) HideHover();
        if (_pictured && !_subtitled && SubtitleChoices().Count > 0) BuildButtons(); // VLC found the subtitles after the film had started.
        else if (_bar.Open) _buttons.Paint(); // Some names are only known later, such as those of many subtitle files, or change with the chapter.
        FollowMarkers(now);
    }

    // ---- Intro and credits ----

    /// <summary>Offers to pass over the intro, and at the credits to go on to the next episode. The offer leaves after a while.</summary>
    private void FollowMarkers(long now)
    {
        if (!_started || !_pictured) return;
        if (OnAir) { _skip.Vanish(160); return; }
        var at = Position;
        // Before the next one starts by itself, it says so and counts down. Back keeps it from starting.
        if (_next is not null && GoesOn && Length > 3 * TailMs / 2) _tail ??= new PlexMarker { Type = "credits", StartTimeOffset = Length - TailMs, EndTimeOffset = Length };
        var tail = _tail is not null && at >= _tail.StartTimeOffset ? _tail : null;
        var m = tail ?? _item?.Marker?.FirstOrDefault(x => at >= x.StartTimeOffset && at < x.EndTimeOffset - 1500 && (x.Type == "intro" || (x.Type == "credits" && _next is not null)));
        if (m != _marker)
        {
            if (_next is { } soon && (tail is not null || m?.Type == "credits")) LookAhead(_server, soon);
            _marker = m;
            _markerUntil = m == _tail ? long.MaxValue : now + 12_000;
            if (m is null) _passed = null;
        }
        var intro = m?.Type == "intro";
        if (m is null || m == _passed || TracksOpen || now > _markerUntil || intro && Fixed?.Invoke() == true) { _skip.Vanish(160); return; }
        _skipChip.Label = "Skip intro  ›";
        var other = intro != (_skipChip.Visibility == Visibility.Visible);
        (_skipChip.Visibility, _nextCard.Visibility) = intro ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        if (!intro) _nextCard.Say(m == _tail ? $"Up next in {Math.Max(1, (Length - at + 999) / 1000)}" : "Up next");
        if (_skip.Open && !other) return;
        PlaceSkip();
        var offer = intro ? (FrameworkElement)_skipChip : _nextCard;
        Ui.Move(offer.RenderTransform = new TranslateTransform(), TranslateTransform.XProperty, 0, 420, from: Math.Min(120, offer.DesiredSize.Width * 0.4));
    }

    private void PlaceSkip()
    {
        if (_leaving) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        var offer = _nextCard.Visibility == Visibility.Visible ? (FrameworkElement)_nextCard : _skipChip;
        offer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (w, h) = (offer.DesiredSize.Width * s, offer.DesiredSize.Height * s);
        _skip.ShowAt(_window.PointAt(view.Right - w - 70 * s, view.Height - (FullBar + 30) * s - h), w + 1, h + 1, s);
        _window.Escape.Raise();
    }

    private void SkipMarker()
    {
        if (_marker is not { } m) return;
        _passed = m;
        _skip.Vanish(160);
        if (m.Type != "intro") { Jump(1); return; }
        _seekTarget = m.EndTimeOffset;
        ApplySeek();
    }

    // ---- Remote keys ----

    public bool OnNav(Nav key)
    {
        if (_about.Open)
        {
            if (key is Nav.PlayPause or Nav.Play or Nav.Pause) TogglePause(key);
            else if (key == Nav.Stop) GoOut();
            else if (!TitleMenus.Read(_aboutText, key)) SlideOut(_about);
            return true;
        }
        if (_menu.Open) return MenuNav(key);
        if (!_details.Open && OnAir && Tv!.OnNav(key)) return true;
        if (_details.Open)
        {
            if (key is Nav.PlayPause or Nav.Play or Nav.Pause) TogglePause(key);
            else if (key == Nav.Stop) GoOut();
            else if (key is not (Nav.Up or Nav.Down)) SlideOut(_details);
            return true;
        }
        if (_onButtons && _bar.Open)
        {
            _hideAt = Environment.TickCount64 + 2 * HideAfterMs;
            switch (key)
            {
                case Nav.Up or Nav.Back: FocusButtons(false); ShowBar(); return true;
                case Nav.Down: return true;
                case Nav.Left or Nav.Right or Nav.Select: _buttons.OnNav(key); return true;
            }
        }
        if (_skip.Open && key == Nav.Select) { SkipMarker(); return true; }
        if (_skip.Open && key == Nav.Back) { _passed = _marker; _stay = _marker == _tail; _skip.Vanish(160); return true; }
        switch (key)
        {
            case Nav.Select or Nav.PlayPause: TogglePause(); break;
            case Nav.Play: if (_paused) TogglePause(key); break;
            case Nav.Pause: if (!Paused) TogglePause(key); break;
            case Nav.Left: Skip(-_settings.SkipSeconds); break;
            case Nav.Right: Skip(_settings.SkipSeconds); break;
            case Nav.Rewind: Skip(-60); break;
            case Nav.Forward: Skip(60); break;
            case Nav.PageUp: Skip(300); break;
            case Nav.PageDown: Skip(-300); break;
            case Nav.Up: ShowBar(); break;
            case Nav.Down: ShowBar(); FocusButtons(true); break;
            case Nav.Menu: OpenMenu(); break;
            case Nav.Next: if (Chapters.Count > 1) ToChapter(1); else Jump(1); break;
            case Nav.Previous when Chapters.Count > 1: ToChapter(-1); break;
            // As on most players: Previous starts this one over, and a second press soon after goes to the one before.
            case Nav.Previous: if (Position > 10_000) StartAgain(); else Jump(-1); break;
            case Nav.Back when _bar.Open && _started && !Stands: HideBar(); break;
            case Nav.Back or Nav.Stop: GoOut(); break;
        }
        return true;
    }

    /// <summary>True when the film can't be left now, because the host of the party has locked it. That is said to the person here.</summary>
    public Func<bool>? Stays { get; set; }
    /// <summary>The person here wants to leave the film.</summary>
    internal void GoOut() { if (Stays?.Invoke() != true) _ = Stop(); }

    /// <summary>Somebody else in a party decides when the film pauses and where it goes.</summary>
    public Func<bool>? Fixed { get; set; }
    /// <summary>The person here tried it all the same.</summary>
    public Action? Refused { get; set; }
    private bool Refuses()
    {
        if (Fixed?.Invoke() != true) return false;
        Refused?.Invoke();
        return true;
    }

    /// <param name="key">Play and Pause mean only that, and everything else changes it.</param>
    internal void TogglePause(Nav key)
    {
        if (!_started || Tv?.Resting == true) ShowBar(); // Nobody pauses commercials.
        else if (Refuses()) { }
        else if (key != Nav.Play && Held)
        {
            // To whoever presses it the film is playing. It stays where it is, and the others hear of it, for the party believes that it goes on in a moment.
            _quietly = false;
            _window.Together.PauseHeld(Position);
            ShowBar();
            _window.Together.Suggest();
        }
        else { SetPaused(!_paused); if (_paused) _window.Together.Suggest(); }
    }
    internal void TogglePause() => TogglePause(Nav.PlayPause);

    /// <summary>The party holds the film for a moment to keep everybody together, and has not said so. Nobody here takes that for a pause.</summary>
    private bool Held => _paused && _quietly && _window.Together.HoldsBriefly;

    /// <summary>Goes on, where the person here decides about that. Not under commercials, for it would be heard with them.</summary>
    public void Resume() { if (Fixed?.Invoke() != true && Tv?.Resting != true) SetPaused(false); }

    /// <summary>As it looks to whoever watches.</summary>
    public bool Paused => _paused && !Held;

    /// <summary>The party did it by itself to keep everybody together, so the controls don't come up for it.</summary>
    private bool _quietly;
    /// <summary>Somebody paused it, so the controls stay.</summary>
    private bool Stands => _paused && !_quietly;

    public void SetPaused(bool paused, bool quietly = false)
    {
        if (!_started || paused == _paused) return;
        _quietly = quietly;
        // Set now, not when VLC confirms, so quick presses never act on an old state.
        _paused = paused;
        Player?.SetPause(paused);
        if (quietly) UpdateBar(); else ShowBar();
    }

    /// <summary>How it is, for watching together.</summary>
    public PlayerNow Now => _over ? new(true, false, Length, false) : new(_started && _pictured, _paused, Position, _buffering && !_paused || _dragging || _seekTarget is not null || _held is not null);

    internal string Trace() => $"at={Position} vlc={Player?.Time ?? -1} paused={_paused} busy={Now.Busy} buffers={_buffering} bar={_bar.Open} pictured={_pictured}";

    /// <summary>Brings the film to this place, running or paused.</summary>
    /// <param name="to">Null when it stays where it is.</param>
    public void Put(bool paused, long? to, bool quietly = false)
    {
        if (!_started) return;
        if (to is { } at && Math.Abs(Position - at) > 250) { _seekTarget = Math.Clamp(at, 0, Math.Max(0, Length - 3000)); ApplySeek(); }
        if (paused == _paused) _quietly |= quietly;
        SetPaused(paused, quietly);
    }

    /// <summary>A click on the picture.</summary>
    public void OnClick()
    {
        if (TracksOpen) ClosePanels();
        else TogglePause();
    }

    /// <summary>
    /// Quick presses add up and are sent to VLC once, so holding the key does not stutter. Held longer, the steps grow,
    /// so that a remote crosses a film in seconds.
    /// </summary>
    private void Skip(int seconds)
    {
        if (!_started || Refuses()) return;
        var now = Environment.TickCount64;
        _skipRun = now - _lastSkip < 450 ? _skipRun + 1 : 0;
        _lastSkip = now;
        var step = _skipRun > 24 ? Math.Max(Math.Abs(seconds), 60) : _skipRun > 8 ? Math.Max(Math.Abs(seconds), 30) : Math.Abs(seconds);
        _seekTarget = Math.Clamp(Position + Math.Sign(seconds) * step * 1000L, 0, Math.Max(0, Length - 3000));
        _seek.Stop();
        _seek.Start();
        ShowBar();
        PeekAt(_seekTarget.Value);
    }

    // ---- Chapters ----

    /// <summary>Of a film. In an episode, Next and Previous go to another episode.</summary>
    private List<PlexChapter> Chapters => _started && !IsEpisode && _item?.Chapter is { } all ? all : [];
    private static int ChapterAt(List<PlexChapter> all, long at) => Math.Max(0, all.FindLastIndex(c => c.StartTimeOffset <= at));

    /// <summary>As on a disc player: back goes to the start of this chapter first, and to the one before right after it.</summary>
    private void ToChapter(int by)
    {
        var (all, at) = (Chapters, Position);
        var i = ChapterAt(all, at);
        if (by > 0) i++;
        else if (at - all[i].StartTimeOffset < 4000) i--;
        if (i < all.Count) GoTo(all[Math.Max(0, i)].StartTimeOffset);
    }

    private void GoTo(long ms)
    {
        if (!_started || Refuses()) return;
        _seekTarget = Math.Clamp(ms, 0, Math.Max(0, Length - 3000));
        _seek.Stop();
        _seek.Start();
        ShowBar();
        PeekAt(_seekTarget.Value);
    }

    public void OpenChapters()
    {
        if (_item?.Chapter is not { Count: > 1 } all || !_started) return;
        ClosePanels();
        var here = ChapterAt(all, Position);
        _menuHead.Text = "Chapters";
        _choices.Fill(all.Select((c, i) => new MenuItem(c.Name, () => { SlideOut(_menu); GoTo(c.StartTimeOffset); }, Current: i == here) { Radio = true, Value = () => Ui.Time(c.StartTimeOffset) }), here);
        HideBar();
        SlideIn(_menu, 640);
        _choices.Arrive(60, 80);
    }

    /// <summary>Small gaps in the timeline where chapters start.</summary>
    private void PlaceTicks()
    {
        _ticks.Children.Clear();
        if (_item?.Chapter is not { Count: > 1 } all || Length <= 0) return;
        foreach (var c in all.Where(c => c.StartTimeOffset > 0 && c.StartTimeOffset < Length))
        {
            var tick = new System.Windows.Shapes.Rectangle { Width = 3, Height = 8, Fill = TickColour };
            Canvas.SetLeft(tick, (double)c.StartTimeOffset / Length * _track.ActualWidth - 1.5);
            _ticks.Children.Add(tick);
        }
    }
    private static readonly Brush TickColour = new SolidColorBrush(Color.FromArgb(230, 14, 16, 19));

    private void ApplySeek()
    {
        _seek.Stop();
        if (_seekTarget is not { } t || Player is not { } p) return;
        p.Time = t;
        _held = null;
        _seekHoldUntil = Environment.TickCount64 + 900;
        _lastReport = 0;
    }

    // ---- Timeline with the mouse ----

    private double PointerFraction(MouseEventArgs e) => _track.ActualWidth > 0 ? Math.Clamp(e.GetPosition(_track).X / _track.ActualWidth, 0, 1) : 0;

    /// <summary>Follows the pointer. The picture catches up a few times a second, so dragging stays smooth over a network.</summary>
    internal void Scrub(double fraction)
    {
        if (!_started || Length <= 0) return;
        _seekTarget = Math.Clamp((long)(fraction * Length), 0, Math.Max(0, Length - 3000));
        if (!_seek.IsEnabled) _seek.Start();
        ShowBar();
    }

    internal void EndScrub()
    {
        _dragging = false;
        HideHover();
        if (_started) ApplySeek();
    }

    internal void ShowHover(double fraction)
    {
        if (Length <= 0) return;
        var at = (long)(fraction * Length);
        _hoverUntil = 0;
        _hoverTime.Text = Ui.Time(at);
        _hoverName.Text = _item?.Chapter is { Count: > 1 } all ? all[ChapterAt(all, at)].Name : "";
        _hoverName.Visibility = _hoverName.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var pictures = _choice?.Part.HasPictures == true;
        _peekBox.Visibility = pictures ? Visibility.Visible : Visibility.Collapsed;
        if (pictures)
        {
            _peekWanted = at / 5000 * 5000;
            LoadPeek();
            if (!_hovering) Ui.Animate(_names, UIElement.OpacityProperty, 0, 120); // The picture lies over them.
        }
        if (!_hovering)
        {
            _hovering = true;
            Ui.Animate(_hover, UIElement.OpacityProperty, 1, 140);
            Ui.Move(_hover.RenderTransform, TranslateTransform.YProperty, 0, 240, from: 14);
            SizeKnob();
        }
        _hover.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = _hover.DesiredSize.Width;
        Canvas.SetLeft(_hover, Math.Clamp(fraction * _track.ActualWidth - width / 2, 0, Math.Max(0, _track.ActualWidth - width)));
        Canvas.SetTop(_hover, 8 - _hover.DesiredSize.Height);
    }

    /// <summary>Skipping with a remote shows what the mouse does, until a moment after it ends.</summary>
    private void PeekAt(long ms)
    {
        if (Length <= 0 || _track.ActualWidth <= 0) return;
        ShowHover((double)ms / Length);
        _hoverUntil = Environment.TickCount64 + 1200;
    }

    private void HideHover()
    {
        _hoverUntil = 0;
        if (!_hovering) return;
        _hovering = false;
        Ui.Animate(_names, UIElement.OpacityProperty, 1, 200);
        Ui.Animate(_hover, UIElement.OpacityProperty, 0, 140);
        SizeKnob();
    }

    /// <summary>One picture at a time, and always the last one asked for next, so a held key never leaves a queue behind.</summary>
    private async void LoadPeek()
    {
        if (_peeking || _choice is not { } choice) return;
        _peeking = true;
        try
        {
            while (_peekWanted != _peekShown && choice == _choice)
            {
                var at = _peekWanted;
                var picture = await _window.Images.LoadAsync(PlexServer.PicturePath(choice.Part, at), 0, CancellationToken.None);
                if (choice != _choice) break;
                if (picture is not null) _peek.Source = picture;
                _peekShown = at;
            }
        }
        finally { _peeking = false; }
        if (_choice is not null && choice != _choice && _hovering) LoadPeek();
    }

    // ---- Controls ----

    /// <summary>The quick menu comes in the place of the buttons, and they come back after it when the film is paused.</summary>
    internal void MakeRoom(bool on) { if (on) HideBar(); else if (Active && Stands) ShowBar(); }

    private void HideBar()
    {
        Tv?.HideBanner();
        HideHover();
        if (_bar.Open)
        {
            foreach (var (part, by) in Parts) Ui.Animate(part, TranslateTransform.YProperty, by, 200);
            _bar.Vanish(190);
        }
        FocusButtons(false);
    }

    /// <summary>What the controls are made of, and how far each of them moves on its way in and out.</summary>
    private (Transform Move, double By)[] Parts => [(_names.RenderTransform, 10), (((TransformGroup)_scrub.RenderTransform).Children[1], 16), (_buttons.RenderTransform, 24), (_times.RenderTransform, 24)];
    private int _arriveAfter;

    /// <summary>The title comes up, the timeline opens out, and the buttons follow one after the other. All of it is short, and then stands still.</summary>
    /// <param name="turned">They were still on their way out, and come back from where they are.</param>
    private void Arrive(bool turned)
    {
        if (turned)
        {
            foreach (var (part, _) in Parts) Ui.Animate(part, TranslateTransform.YProperty, 0, 200);
            return;
        }
        var after = _arriveAfter;
        _arriveAfter = 0;
        foreach (var (part, by) in Parts) Ui.Move(part, TranslateTransform.YProperty, 0, 380, after, from: by);
        Ui.Move(_open, ScaleTransform.ScaleXProperty, 1, 420, after, from: 0.94);
        Ui.Move(_times, UIElement.OpacityProperty, 1, 300, after + 120, from: 0);
        _buttons.Arrive(after + 40);
    }

    /// <summary>The knob is small while the buttons have the focus, and large while the film is moved.</summary>
    private void SizeKnob()
    {
        var to = _hovering || _dragging ? 1.3 : _onButtons ? 0.7 : 1;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_knobSize, p, to, 160);
    }

    /// <summary>The main window moved or changed size.</summary>
    public void Reposition()
    {
        if (_bar.Open) PlaceBar();
        if (_menu.Open) PlacePanel(_menu, 640);
        if (_about.Open) PlacePanel(_about, 860);
        if (_details.Open) PlacePanel(_details, 640);
        if (_skip.Open) PlaceSkip();
        Tv?.Reposition();
        FitWindow();
    }

    /// <summary>With room for the pictures over the timeline, when there are any.</summary>
    private double FullBar => _choice?.Part.HasPictures == true ? MostBar : BarHeight;

    /// <summary>Shows the window of the controls once, far off the screen, while nobody waits for it. The first time takes three times as long as all others.</summary>
    internal void WarmBar()
    {
        if (Active || _bar.IsVisible) return;
        _bar.ShowAt(new Point(-32000, 0), _window.ViewSize.Width, MostBar * _window.UiScale, _window.UiScale);
        _bar.Vanish(100); // On its way out at once, so nothing takes it for open.
    }

    private void PlaceBar()
    {
        var (s, view) = (_window.UiScale, _window.ViewSize);
        _controls.MaxWidth = _window.Frame.Width < view.Width ? Middle.Width - 140 : double.PositiveInfinity; // The shade behind them goes on to the sides.
        // The window always has the size of the tallest. Another size has WPF draw all of it at once while everything else waits, in the middle of a film's start.
        (_shade.VerticalAlignment, _shade.Height) = (VerticalAlignment.Bottom, FullBar);
        _bar.ShowAt(_window.PointAt(0, view.Height - MostBar * s), view.Width, MostBar * s, s);
        _window.Together.Faces.Fronts();
        _window.Escape.Raise();
    }

    private void PlacePanel(OverlayWindow panel, double width)
    {
        var (s, view) = (_window.UiScale, _window.Frame);
        panel.ShowAt(_window.PointAt(view.Right - width * s, 0), width * s, view.Height, s);
    }

    /// <summary>Keeps the controls away from the picture, while its filter is chosen.</summary>
    public bool Bare
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (value) HideBar();
            else if (Stands) ShowBar();
        }
    }

    /// <summary>No controls while the emojis are up. A film that stands still gets them back afterwards.</summary>
    internal bool Quiet
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (value) HideBar();
            else if (Stands) ShowBar();
        }
    }

    /// <summary>The mouse is in use over the film, or over something in front of it.</summary>
    internal void Stir() { if (Active) { _host.PointerVisible = true; ShowBar(); } }

    /// <summary>A page of a plugin lies over the film. The controls would shine through it, so they come back with the paused film.</summary>
    internal void Covered(bool on)
    {
        if (!Active) return;
        if (on) HideBar(); else if (Stands) ShowBar();
    }

    private void ShowBar()
    {
        _hideAt = Environment.TickCount64 + HideAfterMs;
        UpdateBar();
        if (Bare || Quiet || Behind || TracksOpen || !Active || _leaving || _window.Over?.IsOpen == true || _window.Escape.Quick) return;
        if (OnAir) { if (_bar.Open) HideBar(); Tv!.Shows(); return; }
        var (open, there) = (_bar.Open, _bar.IsVisible);
        PlaceBar();
        if (!open) Arrive(there);
    }

    private void UpdateBar()
    {
        if (_item is not { } item) return;
        _title.Text = item.DisplayTitle;
        _sub.Text = item.Type == "episode" ? item.DisplaySubtitle : string.Join("  ·  ", _choice?.Badges() ?? []);
        _state.Text = !_started ? "Loading…" : Paused ? "Paused" : _buffering ? "Buffering…" : "";
        var (pos, len) = (Position, Length);
        _now.Text = Ui.Time(pos);
        _left.Text = len > 0 ? $"{Ui.Time(len - pos)} left" : "";
        _ends.Text = len > 0 ? $"   ·   ends at {DateTime.Now.AddMilliseconds(len - pos):t}" : "";
        if (Paused != _pauseDrawn) BuildButtons();
        PlaceFill(len > 0 ? Math.Clamp((double)pos / len, 0, 1) * _track.ActualWidth : 0);
    }

    /// <summary>
    /// While the bar is up the line glides to each new place, in about the time between two presses of a held key, so skipping moves
    /// it evenly instead of in jumps. It appears in place, also for another title, and follows a dragged pointer at once.
    /// </summary>
    private void PlaceFill(double width)
    {
        var jump = !_bar.Open || _dragging || _track.ActualWidth != _fillWidth || _item?.RatingKey != _fillItem;
        if (!jump && Math.Abs(width - _fillTo) < 0.5) return;
        (_fillWidth, _fillItem) = (_track.ActualWidth, _item?.RatingKey);
        _fillTo = width;
        var now = Environment.TickCount64;
        var ms = Math.Clamp(now - _lastFill, 90, 160);
        _lastFill = now;
        if (jump)
        {
            _fill.BeginAnimation(FrameworkElement.WidthProperty, null);
            _fill.Width = width;
        }
        else _fill.BeginAnimation(FrameworkElement.WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(width, TimeSpan.FromMilliseconds(ms)));
    }

    public void CloseTracks() => ClosePanels();

    private void ClosePanels()
    {
        foreach (var panel in new[] { _menu, _about, _details }) SlideOut(panel);
    }

    public bool TracksOpen => _menu.Open || _about.Open || _details.Open;

    // ---- Buttons under the timeline ----

    private void BuildButtons()
    {
        _pauseDrawn = Paused;
        _subtitled = SubtitleChoices().Count > 0;
        var chapters = _pictured && _item?.Chapter is { Count: > 1 } ? _item.Chapter : null;
        // In the same order as over the streaming services: play, subtitles, the rest of what is used most, and what is only looked up now and then.
        List<PlayerButton> all = [new("play", Paused ? MenuIcons.Play : WidePause, () => Paused ? "Play" : "Pause", TogglePause, Main: true)];
        if (_subtitled) all.Add(new("subtitles", MenuIcons.Subtitles, () => SubtitleLabel, ToggleSubtitles, () => SubtitlesOn));
        if (_pictured) all.Add(new("sound", MenuIcons.Tracks, () => _subtitled ? "Audio and subtitles" : "Audio", OpenMenu));
        if (_next is { } next) all.Add(new("next", MenuIcons.Next, () => $"Next: {next.Title}", () => Jump(1)));
        if (chapters is not null) all.Add(new("chapters", MenuIcons.Episodes, () => "Chapters: " + chapters[ChapterAt(chapters, Position)].Name, OpenChapters));
        if (_window.OwnVolume is { IsReceivers: false } own)
            all.Add(new("volume", own.Muted ? MenuIcons.Muted : MenuIcons.Sound, () => "Volume", () => _window.OpenVolume(_buttons.PlaceOf("volume")), Value: () => own.Status, Wheel: own.Press));
        all.Add(new("restart", MenuIcons.Restart, () => "Start over", StartAgain, Apart: true));
        if (HasPage) all.Add(new("page", MenuIcons.Leave, () => IsEpisode ? "Go to series" : "Go to film", () => _ = _window.LeaveToPage(_item!)));
        all.Add(new("about", MenuIcons.About, () => "Description", OpenAbout));
        all.Add(new("details", MenuIcons.Screen, () => "Details", OpenDetails));
        _buttons.Fill(all);
    }
    private const string WidePause = "M7 5.5H9.5V18.5H7ZM14.5 5.5H17V18.5H14.5Z";
    private bool _pauseDrawn, _subtitled;

    /// <summary>The volume, or what it belongs to, is different.</summary>
    internal void VolumeChanged()
    {
        if (!Active) return;
        BuildButtons();
        if (_menu.Open) _choices.Refresh();
        if (_bar.Open) _hideAt = Math.Max(_hideAt, Environment.TickCount64 + HideAfterMs);
    }

    private void FocusButtons(bool on)
    {
        if (on && !_onButtons) _buttons.Focus(0); // Play and pause first, as everywhere: one press down, one on OK.
        _buttons.Active = _onButtons = on;
        SizeKnob();
    }

    // ---- Subtitles in one press ----

    public bool SubtitlesOn => SubtitleChoices().Skip(1).Any(c => c.Current);
    private string SubtitleLabel => "Subtitles: " + TitleMenus.Short(SubtitleChoices().Skip(1).FirstOrDefault(c => c.Current)?.Label ?? "Off");

    /// <summary>Off, or back to the last ones used. The first time, those in the language of this PC.</summary>
    public void ToggleSubtitles()
    {
        var all = SubtitleChoices();
        if (all.Count < 2) return;
        var now = all.Skip(1).FirstOrDefault(c => c.Current);
        if (now is not null)
        {
            _lastSubtitle = now.Label;
            all[0].Pick();
        }
        else
        {
            var language = System.Globalization.CultureInfo.CurrentUICulture;
            var name = (language.IsNeutralCulture ? language : language.Parent).EnglishName;
            (all.Skip(1).FirstOrDefault(c => c.Label == _lastSubtitle) ?? all[1 + MediaChoice.PreferredSubtitle(all.Skip(1).Select(c => c.Label).ToList(), name)]).Pick();
        }
        ShowBar();
    }

    /// <summary>What the film is about, beside it while it plays on.</summary>
    public void OpenAbout()
    {
        if (_item is not { } item) return;
        HideBar();
        ClosePanels();
        _aboutText.Content = TitleMenus.About(_window, item, 770);
        _aboutText.ScrollToTop();
        SlideIn(_about, 860);
    }

    /// <summary>What is really playing: the picture, its dynamic range, the sound and how the screen keeps up. It stays up to date while open.</summary>
    public void OpenDetails()
    {
        if (_choice is null) return;
        HideBar();
        ClosePanels();
        UpdateInfo();
        SlideIn(_details, 640);
    }

    private void SlideIn(OverlayWindow panel, double width)
    {
        var content = (Grid)((Grid)panel.Content).Children[0];
        Launcher.Move(content.RenderTransform, TranslateTransform.XProperty, 0, 340, from: width * 0.5);
        Launcher.Move(content, UIElement.OpacityProperty, 1, 200, from: 0);
        PlacePanel(panel, width);
    }

    private static void SlideOut(OverlayWindow panel)
    {
        if (!panel.Open) return;
        var content = (Grid)((Grid)panel.Content).Children[0];
        Ui.Animate(content.RenderTransform, TranslateTransform.XProperty, panel.ActualWidth * 0.3, 220);
        panel.Vanish(180);
    }

    public void OpenMenu() => OpenMenu(false);

    /// <param name="sound">Starts at the sound modes, to go through them while the film plays.</param>
    public void OpenMenu(bool sound)
    {
        if (!_started || Player is null || _choice is null) return;
        ClosePanels();
        _menuHead.Text = "Audio and subtitles";
        var tracks = Group("Audio", AudioChoices()).Concat(Group("Subtitles", SubtitleChoices())).ToList();
        var volume = _window.OwnVolumeItem.ToList();
        _choices.Fill(volume.Concat(tracks).Concat(
        [
            .. _choice.Subtitles.Count > 0 ? SubtitleLooks.Menu(() => _settings.Subtitles, _window.SetSubtitles, NextLine).Prepend(MenuItem.Heading("Subtitle appearance")) : [],
            MenuItem.Heading("Sound mode"),
            .. SoundMenu.Short(() => _settings.FilmSound, c => { SetSound(c); _window.SaveSoon(); }),
            .. _settings.Passthrough ? [ModesForDolby] : Array.Empty<MenuItem>(),
            MenuItem.Heading("Audio and subtitle sync"),
            new("Audio delay", () => { }) { Value = () => $"{_settings.AudioDelayMs} ms", Adjust = by => DelayAudio(by * 25) },
            new("Subtitle delay", () => { }) { Value = () => $"{(Player?.SpuDelay ?? 0) / 1000} ms", Adjust = by => Player?.SetSpuDelay(Player.SpuDelay + by * 25_000L) },
        ]), sound ? volume.Count + tracks.Count + 1 : null);
        HideBar();
        SlideIn(_menu, 640);
        _choices.Arrive(60, 80);

        static IEnumerable<MenuItem> Group(string name, List<TrackChoice> all) => all.Count == 0 ? []
            : all.Select(c => new MenuItem(c.Label, c.Pick, Then.Stay, c.Current) { Radio = true }).Prepend(MenuItem.Heading(name));
    }

    /// <summary>It comes from a thread of VLC, which must not be held up nor asked for the time there.</summary>
    private void OnLine(string line)
    {
        if (line == _drawn) return;
        _drawn = line;
        _window.Dispatcher.BeginInvoke(() => { if (Active && _pictured && _seekTarget is null) _shown.Add(TimeSpan.FromMilliseconds(Position), line); });
    }

    /// <summary>
    /// What was said until now, and whether that is all of it from the beginning. A file beside the film has it all, also with subtitles off. From
    /// subtitles inside the film, VibeCast knows the lines that were on the screen.
    /// </summary>
    internal async Task<(bool Whole, List<SubtitleLine> Lines)> Said(CancellationToken ct)
    {
        var now = TimeSpan.FromMilliseconds(Position);
        var (whole, all) = await Script(ct, false);
        // With only a part of the file, what was on the screen fills the rest.
        return all.Count == 0 ? (false, _shown.Until(now)) : (whole, SubtitleLines.Until(whole ? all : all.Concat(_shown.Until(now)).DistinctBy(l => ((int)l.At.TotalSeconds / 2, l.Text)), now));
    }

    /// <summary>
    /// What is said in all of the film, from a subtitle file beside it or from the subtitles inside of it. Empty when there are none that are text.
    /// Whole is false when not all of it could be read in time.
    /// </summary>
    /// <param name="looks">Subtitles that are pictures are read too, once for each film. That takes some 20 seconds or more. Without it they are only there when that was done.</param>
    internal async Task<(bool Whole, List<SubtitleLine> Lines)> Script(CancellationToken ct, bool looks = true)
    {
        var on = SubtitleChoices().Skip(1).ToList().FindIndex(c => c.Current);
        var chosen = on >= 0 && on < _subtitles.Count ? _subtitles[on] : null;
        var run = _run;
        var got = await FilmScript.Best(_subtitles, chosen, Length, FilmScript.Language, s => run == _run ? FilmScript.Seen(s) ? Looked(s, looks, ct) : LinesOf(s, ct) : Task.FromResult((false, new List<SubtitleLine>())), true);
        if (run == _run && looks && _saidWhy != (run, got.Lines.Count == 0))
        {
            _saidWhy = (run, got.Lines.Count == 0);
            InputLog.Note(got.Lines.Count == 0 ? $"Subtitles for the assistant: no lines, {FilmScript.Why(_subtitles)}" : $"Subtitles for the assistant: {got.Lines.Count} lines{(got.Whole ? "" : ", not all")}");
        }
        return run == _run ? got : (false, []);
    }

    /// <summary>Somebody begins to speak, and may ask for something that needs all that is said. So that is read while they do.</summary>
    internal async void ReadAhead()
    {
        try { if (Active) await Script(CancellationToken.None); }
        catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
    }

    private async Task<(bool Whole, List<SubtitleLine> Lines)> LinesOf(PlexStream stream, CancellationToken ct)
    {
        if (_read.TryGetValue(stream.Id, out var known) && (known.Whole || known.Lines.Count == 0)) return known;
        var (run, server, choice) = (_run, _server, _choice);
        if (choice is null) return (false, []);
        (bool Whole, List<SubtitleLine> Lines) got;
        try { got = await FilmScript.Read(server, choice.Part.Key, stream, VlcEngine.Log, ct); }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { return (false, []); } // What was on the screen is there still.
        if (run == _run) _read[stream.Id] = got;
        return got;
    }
    private readonly Dictionary<string, (bool Whole, List<SubtitleLine> Lines)> _read = []; // Of this film.
    private (int, bool) _saidWhy = (-1, false);

    private readonly Dictionary<string, Task<(bool Whole, List<SubtitleLine> Lines)>> _pictureLines = []; // Of this film, those that are pictures.
    private CancellationTokenSource? _endPictures;
    private void EndPictures() { _endPictures?.Cancel(); _endPictures = null; _pictureLines.Clear(); }

    /// <summary>The lines of one that is pictures. It goes on when nobody waits for it any more, until the film is over.</summary>
    private async Task<(bool Whole, List<SubtitleLine> Lines)> Looked(PlexStream stream, bool begin, CancellationToken ct)
    {
        if (!_pictureLines.TryGetValue(stream.Id, out var all))
        {
            if (!begin || _choice is not { } choice) return (false, []);
            _endPictures ??= new();
            _pictureLines[stream.Id] = all = Look(_server, choice.Part.Key, stream, _endPictures.Token);
        }
        if (begin && !all.IsCompleted) await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(75), ct));
        ct.ThrowIfCancellationRequested();
        return all.IsCompletedSuccessfully ? all.Result : (false, []);

        static async Task<(bool Whole, List<SubtitleLine> Lines)> Look(PlexServer server, string file, PlexStream stream, CancellationToken ct)
        {
            var clock = Stopwatch.StartNew();
            var said = "";
            try
            {
                if (await ReadLines.Get(file, stream.Id) is { } kept) { said = $"{kept.Count} lines were read before"; return (true, kept); }
                if (LineReader.For(stream.LanguageTag ?? stream.LanguageCode) is not { } see) { said = $"Windows can't read {stream.Label}"; return (false, []); }
                var got = await FilmScript.Read(server, file, stream, s => said = s, ct, see);
                if (got.Whole) await ReadLines.Keep(file, stream.Id, got.Lines);
                return got.Lines.Count > 0 ? (true, got.Lines) : got; // Nothing more comes, also when a few could not be read.
            }
            catch (Exception e) when (Errors.IsNetwork(e) || e is System.Runtime.InteropServices.COMException) { said = $"{e.GetType().Name}, {e.Message}"; return (false, []); }
            finally { if (!ct.IsCancellationRequested) InputLog.Note($"Subtitles that are pictures: {said}, {clock.ElapsedMilliseconds} ms"); }
        }
    }

    public sealed record TrackChoice(string Label, bool Current, Action Pick);

    public List<TrackChoice> AudioChoices() => !_started || Player is not { } p || _choice is not { } c ? []
        : Tracks(p.AudioTrackDescription, p.AudioTrack, c.Audio, false, p.SetAudioTrack, s => { PickedAudio(s); return _item is { } film ? _server.SelectAudioAsync(film, c.Part, s) : Task.CompletedTask; });

    public List<TrackChoice> SubtitleChoices() => !_started || Player is not { } p || _choice is not { } c ? []
        : Tracks(p.SpuDescription, _spu ?? p.Spu, _subtitles, true, PickSubtitle, s => _server.SelectStreamAsync(c.Part, null, s.Id));

    private bool PickSubtitle(int id)
    {
        _spu = id;
        var ok = Player?.SetSpu(id) ?? false;
        _buttons.Paint();
        return ok;
    }

    /// <summary>Uses Plex's fuller track names when both sides agree on how many tracks there are.</summary>
    private static List<TrackChoice> Tracks(LibVLCSharp.Shared.Structures.TrackDescription[] vlc, int current,
        IReadOnlyList<PlexStream> plex, bool canBeOff, Func<int, bool> select, Func<PlexStream, Task> remember)
    {
        var real = vlc.Where(t => t.Id != -1).ToList();
        var named = real.Count == plex.Count;
        var choices = new List<TrackChoice>();
        if (canBeOff && real.Count > 0) Add("Off", -1, named ? new PlexStream { Id = "0" } : null);
        for (var i = 0; i < real.Count; i++)
            Add(named ? plex[i].Label : real[i].Name ?? $"Track {i + 1}", real[i].Id, named ? plex[i] : null);
        return choices;

        void Add(string label, int id, PlexStream? stream) => choices.Add(new(label, id == current, () => Pick(id, stream)));
        async void Pick(int id, PlexStream? stream)
        {
            select(id);
            if (stream is null) return;
            try { await remember(stream); }
            catch (Exception e) when (Errors.IsNetwork(e)) { /* only the memory of the choice is lost */ }
        }
    }

    private bool MenuNav(Nav key)
    {
        switch (key)
        {
            case Nav.Back or Nav.Menu: SlideOut(_menu); break;
            case Nav.Stop: GoOut(); break;
            case Nav.PlayPause: TogglePause(); break;
            default: _choices.OnNav(key); break;
        }
        return true;
    }

    /// <summary>Receivers add a fixed delay, so this one is kept for every film.</summary>
    private void DelayAudio(int ms)
    {
        _settings.AudioDelayMs += ms;
        _settings.Save();
        Player?.SetAudioDelay(_settings.AudioDelayMs * 1000L);
    }

    private void UpdateInfo()
    {
        if (_choice is null) return;
        _facts.Children.Clear();
        foreach (var (name, value) in Facts())
            _facts.Children.Add(Ui.Stack(Ui.Label(name, 17, Ui.Dim), Ui.Label(value, 22, maxWidth: 552)).Margin(0, 0, 0, 14));
    }

    /// <summary>With the names they have in the menu. In an episode too, where the buttons do something else.</summary>
    internal List<(TimeSpan At, string Name)> ChapterList => _started && _item?.Chapter is { Count: > 1 } all ? [.. all.Select(c => (TimeSpan.FromMilliseconds(c.StartTimeOffset), c.Name))] : [];

    /// <summary>What the page of details says.</summary>
    internal List<(string Name, string Value)> Facts()
    {
        if (_choice is not { } c) return [];
        var p = Player;
        using var media = p?.Media;
        var stats = media?.Statistics;
        var v = c.Video;
        var range = c.Hdr switch
        {
            HdrKind.Hdr10 => "HDR10",
            HdrKind.Hlg => "HLG",
            HdrKind.DolbyVision or HdrKind.DolbyVisionOnly => "Dolby Vision" + (v?.DoviProfile is { } profile ? $", profile {profile}" : ""),
            _ => _white > 0 ? $"SDR, white at {_white} nits on an HDR screen" : "SDR",
        };
        var audio = c.CurrentAudio;
        var sound = AudioChoices().FirstOrDefault(t => t.Current)?.Label ?? audio?.ExtendedDisplayTitle ?? audio?.DisplayTitle ?? "None";
        if (audio is not null && MediaChoice.IsAtmos(audio) && !sound.Contains("atmos", StringComparison.OrdinalIgnoreCase)) sound += ", Dolby Atmos";
        var screen = _displayDevice is { } d ? $"{(Displays.GetHdr(d).On ? "HDR" : "SDR")}, {Displays.CurrentHz(d)} Hz" : "";
        var rate = stats is { InputBitrate: > 0 } st ? $"{c.Media.Bitrate / 1000.0:0.#} Mb/s in the file, {st.InputBitrate * 8:0.#} Mb/s now" : $"{c.Media.Bitrate / 1000.0:0.#} Mb/s";
        (string, string)[] facts =
        [
            ("Picture", $"{c.Media.Width} \u00d7 {c.Media.Height}, {c.Media.VideoCodec?.ToUpperInvariant()}{(v is { FrameRate: > 0 } ? $", {v.FrameRate:0.###} fps" : "")}"),
            ("Black bars", _cropped ? $"Cropped to {c.Media.Width} \u00d7 {c.Media.Height * _bars.Height:0}" : ""),
            ("Dynamic range", range),
            ("Sound", sound),
            ("Audio output", FilmSound.Now is null && _settings.Passthrough ? "Sent to receiver (passthrough)" : "Decoded on this PC"),
            ("Sound mode", !_settings.FilmSound.Active ? "" : FilmSound.Now is null ? $"{_settings.FilmSound.Name}, waiting" : _settings.FilmSound.Name),
            ("Subtitles", SubtitleChoices().Skip(1).FirstOrDefault(t => t.Current)?.Label ?? "Off"),
            ("Bit rate", rate),
            ("Playback", "Original file from Plex, in VLC"),
            ("Screen", screen),
            ("Frames", $"{stats?.DisplayedPictures ?? 0:N0} shown, {stats?.LostPictures ?? 0:N0} dropped"),
        ];
        return [.. facts.Where(f => f.Item2.Length > 0)];
    }

    /// <summary>For checks: presses one of the buttons, wherever it is among them.</summary>
    internal void Press(string id)
    {
        BuildButtons();
        FocusButtons(true);
        while (_buttons.Selected?.Id != id) if (!_buttons.OnNav(Nav.Right)) throw new ArgumentException("No button " + id);
        _buttons.OnNav(Nav.Select);
    }

    /// <summary>For checks: the place that the timeline shows, as a share of it, and the time beside it.</summary>
    /// <summary>The title, the timeline and the buttons are over the film.</summary>
    internal bool Controls => _bar.Open;
    /// <summary>Their window, or 0 while they are not there.</summary>
    internal nint ControlsWindow => _bar.IsVisible ? new System.Windows.Interop.WindowInteropHelper(_bar).Handle : 0;
    /// <summary>The buttons and the timeline, on a page of 1920 by 1080 in the middle of the window, for whoever sits behind them.</summary>
    internal List<InFront> InFront
    {
        get
        {
            var all = new List<InFront>();
            if (!_bar.IsVisible || _bar.ActualHeight <= 0) return all;
            var (s, view) = (_window.UiScale, _window.Frame);
            void Add(FrameworkElement e, double round)
            {
                if (!e.IsVisible || e.ActualWidth <= 0 || !e.IsDescendantOf(_bar)) return;
                var r = e.TransformToAncestor(_bar).TransformBounds(new Rect(e.RenderSize));
                all.Add(new((r.X - view.Left) / s, 1080 - (_bar.ActualHeight - r.Y) / s, r.Width / s, r.Height / s, round < 0 ? r.Height / s / 2 : round));
            }
            foreach (var (e, round) in _buttons.Shapes) Add(e, round);
            Add(_track, 4);
            return all;
        }
    }
    internal string Shown => !_bar.IsVisible ? "no bar" : $"{(_track.ActualWidth > 0 ? _fill.ActualWidth / _track.ActualWidth * 100 : 0):0}% {_now.Text}, {_left.Text.Split(' ')[0]} left";

    /// <summary>For checks: what the engine reports right now.</summary>
    internal string Describe()
    {
        using var media = Player?.Media;
        var s = media?.Statistics;
        return $"crop={Player?.CropGeometry ?? "none"} done={_barsDone} filter={Filtered} state={Player?.State} time={Player?.Time} len={Player?.Length} audio={Player?.AudioTrack} spu={Player?.Spu} "
            + $"shown={s?.DisplayedPictures} lost={s?.LostPictures} bar={_bar.Open} fill={_fill.ActualWidth:0}/{_track.ActualWidth:0} menu={_menu.Open} about={_about.Open} details={_details.Open} skip={(!_skip.Open ? "no" : _nextCard.IsVisible ? _nextCard.Said : _skipChip.Label)} peek={(_hovering ? $"{_hoverTime.Text} {_hoverName.Text} {(_peek.Source is null ? "no picture" : "picture")}" : "no")} buttons={(_onButtons ? _buttons.Selected?.Name() : "no")} host={_host.IsVisible}";
    }

    /// <summary>For checks: presses the timeline through the same events a mouse raises, and says what is at that point.</summary>
    internal string PressTimeline(double x, double y)
    {
        var hit = _bar.InputHitTest(new Point(x * _bar.ActualWidth, y * _bar.ActualHeight)) as DependencyObject;
        while (hit is not null && hit != _scrub) hit = VisualTreeHelper.GetParent(hit);
        MouseButtonEventArgs Args(RoutedEvent e) => new(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = e };
        _scrub.RaiseEvent(Args(UIElement.MouseLeftButtonDownEvent));
        var held = _dragging;
        var target = _seekTarget;
        _scrub.RaiseEvent(Args(UIElement.MouseLeftButtonUpEvent));
        return $"timeline under point={hit is not null}, held={held}, target={target}, released={!_dragging}";
    }

    internal IEnumerable<Window> Overlays => new Window[] { _bar, _menu, _about, _details, _skip }.Concat(Tv?.Windows ?? []).Where(w => w.IsVisible);
}

/// <summary>Offers the episode that comes next, with its picture.</summary>
public sealed class NextCard : Border
{
    private readonly Border _picture = new() { Width = 224, Height = 126, CornerRadius = new CornerRadius(10), Background = Ui.PanelHigh };
    private readonly TextBlock _said = Ui.Label("Up next", 20, Ui.Accent, true), _title = Ui.Label("", 26, bold: true, maxWidth: 330), _which = Ui.Label("", 20, Ui.Dim, maxWidth: 330);

    public string Said => _said.Text;

    public NextCard()
    {
        (Background, BorderBrush, BorderThickness, CornerRadius, Padding, Cursor) = (Ui.Glass, Ui.Accent, new Thickness(3), new CornerRadius(18), new Thickness(14), Cursors.Hand);
        (_title.TextWrapping, _title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var words = Ui.Stack(_said, _title.Margin(0, 4, 0, 2), _which);
        (words.Width, words.VerticalAlignment, words.Margin) = (330, VerticalAlignment.Center, new Thickness(20, 0, 10, 0));
        Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _picture, words } };
        Visibility = Visibility.Collapsed;
    }

    public void Fill(PlexItem next, ImageSource? picture)
    {
        _title.Text = next.Title;
        _which.Text = $"Season {next.ParentIndex}, episode {next.Index}";
        _picture.Background = picture is null ? Ui.PanelHigh : new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
    }

    public void Say(string text) { if (_said.Text != text) _said.Text = text; }
}
