using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Shows a theme behind the home page. A thread of its own draws each picture while the one before is shown, so neither waits for the other. How many
/// pixels it draws is <see cref="ThemePace"/>'s. It stands still when nobody has touched anything for a while and while a menu lies over it. Once the page has
/// been away, the graphics card keeps only what took long to make, and the last picture, so that both are there at once when the page comes back. After a
/// while longer it keeps only that picture, unless the PC has plenty of memory: the page then begins with it, and it moves again a moment later.
/// The thread of the page never waits for the graphics card here: the other thread also copies each picture to where WPF reads it.
/// </summary>
internal sealed class ThemeView : FrameworkElement
{
    private const int KeepFor = 8000, KeepMore = 40_000;

    private readonly SentImage _image = new();
    private IOutside _outside;
    /// <summary>Whose weather, planes and camera it shows. Airplanes lends the picture of the home page, and it goes on without a break.</summary>
    public IOutside Outside { set => _outside = value; }
    private readonly Vector4[] _things = new Vector4[ThemePainter.MostThings * ThemePainter.Each];
    private Worker? _worker;
    private HomeTheme _theme = HomeTheme.Classic;
    private readonly ThemePace _pace = new();
    private bool _moves, _hears, _fresh, _front = true;
    private double _seconds = 40, _speed, _free;
    private TimeSpan _before, _shown;
    private int _turn;
    private readonly System.Windows.Threading.DispatcherTimer _away = new() { Interval = TimeSpan.FromMilliseconds(KeepFor) };
    private Vector4 _bright, _second, _deep, _toBright, _toSecond, _toDeep;

    /// <summary>The graphics card can't do it. The home page looks as it always did then.</summary>
    public static bool Broken { get; private set; }
    public HomeTheme Theme => _theme;
    /// <summary>There is a picture to look at, so what is behind it need not be drawn.</summary>
    public event Action<bool>? Showing;
    /// <summary>How much of the page is out of the way, from 0 to 1. Themes may show more then.</summary>
    public double Free { get; set; }
    /// <summary>How long all of that takes, in seconds.</summary>
    public double FreeTakes { get; set; } = 0.35;
    /// <summary>As many pictures as the screen can show. A home page is calm with sixty of them, but a flight one steers is not.</summary>
    public bool Fluent { get; set; }
    /// <summary>How many dots of the screen a unit of the page has. By itself it asks the page around it.</summary>
    public Func<double>? Scale { get; init; }

    private readonly EvenBeat _even = new();
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _even;

    public ThemeView(IOutside outside)
    {
        AddVisualChild(_even);
        _outside = outside;
        ThemePainter.Kept = Path.Combine(Settings.Folder, "themes");
        (Opacity, IsHitTestVisible) = (0, false);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        _away.Tick += (_, _) =>
        {
            var all = _away.Interval.TotalMilliseconds > KeepFor;
            _away.Stop();
            if (_worker is null) return;
            Slim(all);
            if (all || Lean.Now.Roomy) return;
            _away.Interval = TimeSpan.FromMilliseconds(KeepMore);
            _away.Start();
        };
        Lean.Rests += Rest;
        _image.IsFrontBufferAvailableChanged += (_, _) => { _front = _image.IsFrontBufferAvailable; if (_front) { Forget(); if (IsVisible) Wake(); } };
    }

    private void Slim(bool all)
    {
        Lock(4); // So that WPF is done with the last picture.
        _worker?.Slim(all);
    }

    /// <summary>Nobody comes back for long, so it does not wait with that.</summary>
    private void Rest()
    {
        if (_worker is null || IsVisible) return;
        _away.Stop();
        Slim(true);
    }

    /// <summary>All of the page, whatever size the picture has.</summary>
    protected override void OnRender(DrawingContext d) => d.DrawImage(_image, new Rect(RenderSize));

    /// <summary>Changes over to this theme.</summary>
    public void Take(HomeTheme theme)
    {
        if (theme == _theme) return;
        _theme = theme;
        var turn = ++_turn;
        if (Opacity > 0 || theme == HomeTheme.Classic)
        {
            Showing?.Invoke(false);
            Ui.Animate(this, OpacityProperty, 0, 260);
            _ = Later();
            async Task Later() { await Task.Delay(270); if (turn == _turn) Begin(); }
        }
        else Begin();
    }

    private void Begin()
    {
        if (_theme == HomeTheme.Classic || Broken) { Forget(); return; }
        (_fresh, _warm) = (true, 0);
        if (IsVisible) Wake();
    }

    /// <summary>In the colours of what is highlighted now.</summary>
    public void Tint(Look look)
    {
        static Vector4 Of(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, 1);
        (_toBright, _toSecond, _toDeep) = (Of(look.Bright), Of(look.Second), Of(look.Deep));
        if (_bright == default) (_bright, _second, _deep) = (_toBright, _toSecond, _toDeep);
    }

    /// <summary>Whether it moves. Without that it slows down and stands still, with a new picture now and then.</summary>
    public bool Moves
    {
        set
        {
            _moves = value && Launcher.Rich;
            if (_moves) Wake();
        }
    }

    /// <summary>
    /// Something moves over the page. The graphics card has better things to do then, so this keeps the picture it has, or none, until <see cref="Release"/>.
    /// </summary>
    public bool Held
    {
        get;
        set { field = value; if (value) Hear(false); else { Covered = false; if (IsVisible) Wake(); } }
    }

    /// <summary>It has no picture yet, though it should.</summary>
    public bool Fresh => _theme != HomeTheme.Classic && !Broken && (_fresh || _worker is null);

    /// <summary>A picture of the page lies over it, so what comes now need not fade in.</summary>
    public bool Covered { get; private set; }

    /// <summary>It may draw again. Done when there is something of it to see.</summary>
    public Task Release()
    {
        Held = false;
        if (_theme == HomeTheme.Classic || Broken || !Fresh || !IsVisible) return Task.CompletedTask;
        Covered = true;
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Told(bool _) { Showing -= Told; Covered = false; seen.TrySetResult(); }
        Showing += Told;
        return seen.Task;
    }

    /// <summary>The page is there again.</summary>
    public void Wake()
    {
        _away.Stop();
        if (_theme == HomeTheme.Classic || Broken || Held) return;
        if (_worker is null) { _worker = new(Trouble); (_fresh, _warm) = (true, 0); }
        Hear(true);
    }

    /// <summary>The page is gone. What is on the graphics card stays for a moment, in case somebody comes right back.</summary>
    public void Leave()
    {
        Hear(false);
        if (_worker is not null) { _away.Stop(); _away.Interval = TimeSpan.FromMilliseconds(KeepFor); _away.Start(); }
    }

    /// <summary>While it stands still: the picture of this minute.</summary>
    public void Refresh() { if (!_hears && IsVisible && _worker is not null) Hear(true); }

    private void Hear(bool on)
    {
        if (_hears == on || on && Held) return;
        _hears = on;
        if (on) { _pace.Begin(); Here.Add(this); } else { Say(); Here.Remove(this); }
        Listen(on);
    }
    /// <summary>What it was like goes into plugins.log, with that of the other moving pages.</summary>
    private void Say() { if (_pace.Said() is { } said) PluginManager.Log("theme", $"{_theme.Id}: {said}{(_theme.Outside ? _outside.Said() : null)}"); }

    /// <summary>Listening alone keeps the page drawing, so it doesn't while nothing is to be drawn or counted.</summary>
    private void Listen(bool on)
    {
        if (_listens == on) return;
        _listens = on;
        _before = _shown = _last = TimeSpan.Zero;
        if (on) CompositionTarget.Rendering += Beat; else CompositionTarget.Rendering -= Beat;
    }
    private bool _listens;

    // ---- What goes first ----

    /// <summary>Those that show just now.</summary>
    private static readonly HashSet<ThemeView> Here = [];
    /// <summary>One of them moves just now. While a menu holds its picture it doesn't.</summary>
    public static bool Moving => Here.Any(t => t._speed > 0 && t._listens);
    private static bool _menu;
    private static long _menuUntil;
    private long _busyUntil;

    /// <summary>A menu comes over the page or leaves it. Themes hold their picture as long as it is there, and until it is gone.</summary>
    public static void Menu(bool open)
    {
        _menu = open;
        MenuMoves(open ? 1200 : 320);
        if (!open) foreach (var t in Here.ToList()) _ = t.After(330);
    }
    /// <summary>Something in the menu moves for so many milliseconds.</summary>
    public static void MenuMoves(int ms = 500)
    {
        _menuUntil = Environment.TickCount64 + ms;
        foreach (var t in Here.ToList()) t.Listen(true);
    }
    private async Task After(int ms) { await Task.Delay(ms); if (_hears) Listen(true); }

    /// <summary>The page moves for so many milliseconds, and that goes first.</summary>
    public void PageMoves(int ms) => _busyUntil = Math.Max(_busyUntil, Environment.TickCount64 + ms);

    private TimeSpan _last;
    private double _busy; // How long the thread of the page had been busy at the last beat.
    private void Beat(object? sender, EventArgs e)
    {
        var began = Stopwatch.GetTimestamp();
        Next(e);
        _pace.Cost(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
    }

    private void Next(EventArgs e)
    {
        // When this picture of the page will be on the screen. That goes on evenly, and the moment somebody gets to ask does not.
        if (e is not RenderingEventArgs { RenderingTime: var now } || now == _last) return;
        var clock = Environment.TickCount64;
        var use = _menu || clock < _menuUntil ? ThemeUse.Menu : clock < _busyUntil ? ThemeUse.Moving : ThemeUse.Rest;
        if (_last != TimeSpan.Zero)
        {
            var busy = WayHome.SpentByNow;
            _pace.Beat((now - _last).TotalSeconds, use, (busy - _busy) / 1000, _gave);
            _busy = busy;
            // Only while it moves at its full speed.
            if (_pace.Second(use != ThemeUse.Rest || _speed < 1 || !_moves || _fresh ? 0 : (now - _last).TotalSeconds, _gave) is { } slow) PluginManager.Log("theme", $"{_theme.Id}: {slow}{(_worker?.LastCard is { Ms: > 0 } c ? FormattableString.Invariant($"; the card needed {c.Ms:0.0} ms at {c.Clock} MHz") : "")}");
        }
        _gave = false;
        _last = now;
        _even.Next();
        if (_worker is not { } worker || !_front || ActualWidth < 1 || ActualHeight < 1) return;
        if (!_fresh && (use == ThemeUse.Menu || use == ThemeUse.Moving && _pace.Strained))
        {
            // It holds its picture, and gathers speed again afterwards.
            Holds = true;
            (_speed, _before, _shown) = (0, TimeSpan.Zero, TimeSpan.Zero);
            if (_menu && clock >= _menuUntil) Listen(false); // Until the menu moves again.
            return;
        }
        Holds = false;
        var pause = _shown == TimeSpan.Zero ? 1 : (now - _shown).TotalSeconds;
        if (!_fresh && !_pace.Due(pause, Fluent)) return;
        // One that is finished and only has to be handed over is worth a moment. Otherwise the last one would stay for twice as long.
        if (!worker.Ready && worker.Has && Lock(2)) worker.Await(3);
        if (worker.Ready)
        {
            if (!Lock()) return;
            try
            {
                var surface = worker.Give();
                if (surface != 0) _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, surface, true);
                if (_image.PixelWidth > 0) _image.AddDirtyRect(new Int32Rect(0, 0, _image.PixelWidth, _image.PixelHeight));
            }
            catch (COMException x) { Unlock(); Trouble(worker, x.Message); return; }
            Unlock();
#if DEBUG
            Traced?.Invoke(now, worker.Stamp);
#endif
            worker.LetGo();
            _ahead = 0;
            _ = Dispatcher.BeginInvoke(LockAhead, System.Windows.Threading.DispatcherPriority.Background);
            if (_shown != TimeSpan.Zero && !_fresh) _pace.Shown(pause, worker.Took);
            if (worker.Card is { } card) { _pace.Card(card.Ms, card.Clock); worker.LastCard = card.Clock > 0 ? card : (card.Ms, worker.LastCard.Clock); worker.Card = null; }
            (_shown, _gave) = (now, true);
            // The first ones take long, as the card gets everything for them. All that happens while nobody sees it, or it would stand still right away.
            if (_fresh && worker.Turn == _turn && ++_warm >= 5)
            {
                (_fresh, _failed) = (false, 0);
                var at = Covered; // Whoever hears of it takes the cover away.
                Showing?.Invoke(true);
                Ui.Animate(this, OpacityProperty, 1, at ? 1 : 700, 0);
            }
            if (_pace.Full) Say();
        }
        else _pace.Waited(Lock() || !worker.Has ? ThemePace.Wait.Drawing : ThemePace.Wait.Reading); // The worker may wait for the lock.
        // It has come to rest, and the last one is there: nothing until somebody comes back.
        if (!_moves && _speed == 0 && _free == Free && !_fresh && _still)
        {
            if (worker.Idle) { _still = false; Hear(false); }
            return;
        }
        if (!worker.Room) { _pace.Waited(ThemePace.Wait.Asking); return; }
        var gone = _before == TimeSpan.Zero ? 1 / 60.0 : _pace.Step;
        _before = now;
        _pace.Goes(gone);
        if (_fresh) _free = Free;
        _speed = Math.Clamp(_speed + (_moves ? gone / 0.8 : -gone / 2.5), 0, 1);
        _seconds = (_seconds + gone * _speed) % 36000;
        _free += Math.Clamp(Free - _free, -gone / FreeTakes, gone / FreeTakes);
        var free = _free * _free * (3 - 2 * _free);
        _still = !_moves && _speed == 0 && _free == Free;
        var near = (float)(1 - Math.Exp(-gone * 3.2));
        _bright = Vector4.Lerp(_bright, _toBright, near); _second = Vector4.Lerp(_second, _toSecond, near); _deep = Vector4.Lerp(_deep, _toDeep, near);
        var dpi = Scale?.Invoke() ?? VisualTreeHelper.GetDpi(this).DpiScaleY * ((Parent as FrameworkElement)?.LayoutTransform is ScaleTransform s ? s.ScaleY : 1);
        var high = _pace.High(ActualHeight * dpi, Fluent && _theme.Steps);
        var (h, w) = ((int)Math.Ceiling(high / 8) * 8, (int)Math.Ceiling(high * ActualWidth / ActualHeight / 8) * 8);
        var moment = Moment(gone * _speed, free);
        moment.Holiday.Z = _pace.Low ? 1 : 0;
        var count = !_theme.Things ? 0 : _theme.Outside ? _outside.Fill(_things, _seconds, free) : TownLife.Fill(_things, _seconds, (int)(moment.Holiday.X + 0.5f), moment.Time.Z, moment.Time.Y, _pace.Low);
        if (_theme.Outside && _outside.Focus is { } with) (worker.Number, worker.Dials) = (with.Plane.Registration, new((float)with.Plane.Knots, (float)with.Plane.Feet, (float)with.Plane.Climb, (float)DateTime.UtcNow.TimeOfDay.TotalSeconds));
        worker.Below = _theme.Outside ? _outside.Below : default;
        worker.Ask(_theme, _turn, moment, w, h, _things.AsSpan(0, count * ThemePainter.Each), count);
    }
    private bool _still, _gave;
    /// <summary>It stands still on purpose, as a menu is open or the page moves.</summary>
    public bool Holds { get; private set; }
    private int _warm; // Pictures since something new was to be drawn.

    // ---- Where WPF reads ----

    private bool _locked;
    /// <summary>
    /// From now on Windows does not read the picture, so the next one can go there. The page goes on showing a copy of its own. False when Windows has not
    /// read the last one yet, or WPF has not sent it. A lock that failed has to be given back all the same, or none ever works again.
    /// </summary>
    private bool Lock(int ms = 0)
    {
        if (_locked) return true;
        if (_image.Waits) return false;
        if (!_image.TryLock(new Duration(TimeSpan.FromMilliseconds(ms)))) { _image.Unlock(); return false; }
        _locked = true;
        _worker?.Open(true);
        return true;
    }
    private void Unlock()
    {
        if (!_locked) return;
        _locked = false;
        _worker?.Open(false);
        _image.Unlock();
    }
    /// <summary>Right after the page was drawn, so that the next picture is there in time. Otherwise the next beat does it.</summary>
    private void LockAhead()
    {
        // WPF may still wait for the screen before it reads the last one. Presses get their turn in between.
        if (_worker is not null && _listens && !Lock(1) && ++_ahead < 5) _ = Dispatcher.BeginInvoke(LockAhead, System.Windows.Threading.DispatcherPriority.Background);
    }
    private int _ahead;

    /// <summary>Where themes begin in which things happen, in seconds. Checks with a pretended time always see the same.</summary>
    private static readonly double Begins =
#if DEBUG
        Environment.GetEnvironmentVariable("VIBECAST_NOW") is not null ? 0 :
#endif
        Random.Shared.NextDouble() * 30000;

    private ThemeMoment Moment(double gone, double free)
    {
        var m = ThemeSky.At(Now, _outside.Place, South);
        m.Time.X = (float)((_seconds + (_theme.Varies ? Begins : 0)) % 36000);
        m.Time.W = (float)free;
        (m.Bright, m.Second, m.Deep) = (_bright, _second, _deep);
        m.Holiday = new((float)Almanac.Celebrated(Now.LocalDateTime, RegionInfo.CurrentRegion.TwoLetterISORegionName == "US"), 0, 0, 0);
        if (_theme.Outside) _outside.Fill(ref m, gone, free);
        else { m.Weather = new(0.35f, 0, 0, 0); m.Wind = new(0.2f, 0, 0, 0.2f); }
        return m;
    }

    /// <summary>The time there is. A check can choose another one.</summary>
    internal static DateTimeOffset Now
    {
        get
        {
#if DEBUG
            if (Pretended is { } p) return p;
#endif
            return DateTimeOffset.Now;
        }
    }
    /// <summary>All that <see cref="Free"/> asks for is on the screen.</summary>
    internal bool Clear => _free == Free;
    /// <summary>How long the theme has gone on. Whoever shows the same as it goes on from there, and hands it back.</summary>
    internal double Seconds
    {
        get => (_seconds + (_theme.Varies ? Begins : 0)) % 36000;
        set => (_seconds, _speed) = ((value - (_theme.Varies ? Begins : 0) + 72000) % 36000, 1);
    }
    /// <summary>What the graphics card drew last. A shot of the page may show an older picture of the theme, as WPF keeps a copy for that.</summary>
    internal BitmapSource Drawn() => _image.Copy();
#if DEBUG
    /// <summary>For tools/Smooth: when a picture of the theme goes to the screen, and the moment it shows, in seconds.</summary>
    internal Action<TimeSpan, double>? Traced;
    internal string Says => (_pace.Said() ?? "nothing said") + _outside.Said();
    internal static DateTimeOffset? Pretended = DateTimeOffset.TryParse(Environment.GetEnvironmentVariable("VIBECAST_NOW"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var then) ? then : null;
    internal string Describe() => $"theme {_theme.Id}, opacity {Opacity:0.00}, hears {_hears}, speed {_speed:0.00}, {(_worker is null ? "nothing on the graphics card" : _pace.Describe())}{(Broken ? ", BROKEN" : "")}";
#endif

    /// <summary>South of the equator the seasons are the other way round. Only the settings of Windows are asked.</summary>
    internal static bool South => RegionInfo.CurrentRegion.TwoLetterISORegionName is "AU" or "NZ" or "ZA" or "AR" or "CL" or "UY" or "PY" or "BR" or "PE" or "BO" or "NA" or "BW" or "ZW" or "MZ" or "MG";

    /// <summary>It could not be drawn. Comes on the thread of the page.</summary>
    private void Trouble(Worker from, string trouble)
    {
        if (from != _worker) return; // It clears up after itself.
        VlcEngine.Log("theme: " + trouble);
        if (++_failed > 2) Broken = true; // Once can be a new driver.
        _theme = Broken ? HomeTheme.Classic : _theme;
        Forget();
        if (!Broken && IsVisible) Wake();
    }
    private static int _failed;

    private void Forget()
    {
        Hear(false);
        _away.Stop();
        if (_worker is not { } worker) return;
        Unlock();
        _worker = null;
        Showing?.Invoke(false);
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        _image.Lock();
        _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, 0, true);
        _image.Unlock();
        worker.Dispose();
    }

    public void Close() { Lean.Rests -= Rest; Forget(); }

    /// <summary>The thread that draws, with what it has on the graphics card.</summary>
    private sealed unsafe class Worker : IDisposable
    {
        private readonly Action<Worker, string> _trouble;
        private readonly System.Windows.Threading.Dispatcher _page = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        private readonly AutoResetEvent _wanted = new(false);
        private volatile bool _ready, _stop, _asked, _slim, _none;
        private int _out; // How many were asked for and not taken yet.
        private readonly ManualResetEventSlim _open = new();
        private (HomeTheme Theme, int Turn, ThemeMoment Moment, int Width, int Height, int Things) _ask;
        private readonly Vector4[] _things = new Vector4[ThemePainter.MostThings * ThemePainter.Each];
        private nint _nine, _device, _surface, _old, _new;

        /// <summary>
        /// It can be asked for another one. When a picture was not ready in time there are two on the way from then on: one waits, finished, while the next is
        /// drawn, so one that takes long is not seen.
        /// </summary>
        public bool Room => !_asked && _out < 2;
        /// <summary>Everything it was asked for has been taken.</summary>
        public bool Idle => _out == 0;
        /// <summary>A picture is where WPF can read it. Until <see cref="LetGo"/> no other goes there.</summary>
        public bool Ready => _ready;
        /// <summary>One is finished, but not there yet.</summary>
        public bool Has => _has;
        private volatile bool _has;
        private readonly ManualResetEventSlim _given = new();
        /// <summary>Waits until it is there, for so many milliseconds at most.</summary>
        public void Await(int ms) => _given.Wait(ms);
        /// <summary>What the last one took, in milliseconds.</summary>
        public double Took { get; private set; }
        /// <summary>What the graphics card itself needed, now and then, and how fast it ran.</summary>
        public (double Ms, int Clock)? Card;
        public (double Ms, int Clock) LastCard;
        private int _drawn;
        /// <summary>The moment that the one that is ready shows, in seconds.</summary>
        public double Stamp { get; private set; }
        /// <summary>Which change of themes the one that is ready belongs to.</summary>
        public int Turn { get; private set; }

        public Worker(Action<Worker, string> trouble)
        {
            _trouble = trouble;
            new Thread(Work) { IsBackground = true, Name = "Theme", Priority = ThreadPriority.AboveNormal }.Start();
        }

        /// <summary>The surface with the finished picture, when it is another one than before.</summary>
        public nint Give() => _new;

        /// <summary>Whether WPF leaves the surface alone, so that the next picture can go there.</summary>
        public void Open(bool open) { if (open) { _open.Set(); _wanted.Set(); } else _open.Reset(); }

        /// <summary>Gives back what can be made again in a moment. The picture that was shown last stays.</summary>
        /// <param name="all">Everything else too, with the device it is on.</param>
        public void Slim(bool all) { _none = all; _slim = true; _wanted.Set(); }

        /// <summary>What is written on the plane in focus.</summary>
        public string? Number;
        /// <summary>See <see cref="ThemePainter.Dials"/>.</summary>
        public Vector4 Dials;
        /// <summary>See <see cref="IOutside.Below"/>.</summary>
        public (TrueLand? Land, float Unit, bool Comes) Below;

        public void Ask(HomeTheme theme, int turn, ThemeMoment moment, int width, int height, ReadOnlySpan<Vector4> things, int count)
        {
            things.CopyTo(_things); // It has taken the last ones, or there would be no room.
            _ask = (theme, turn, moment, width, height, count);
            Interlocked.Increment(ref _out);
            _asked = true;
            _wanted.Set();
        }

        /// <summary>The page has taken the new surface, so the one before can go.</summary>
        public void LetGo()
        {
            if (_old != 0) Marshal.Release(_old);
            (_old, _new) = (0, 0);
            Interlocked.Decrement(ref _out);
            _given.Reset();
            _ready = false;
            _wanted.Set();
        }

        private void Work()
        {
            ThemePainter? painter = null;
            HomeTheme? shown = null;
            try
            {
                var things = new Vector4[_things.Length];
                var finished = 0; // Drawn, and not yet where WPF reads them. The painter has room for two.
                var (turn, before, stamp, stamped) = (0, 0, 0.0, 0.0); // What the last one of them belongs to, and the one before it.
                while (true)
                {
                    if (!Next()) _wanted.WaitOne();
                    if (_stop) break;
                }

                // Does the next thing there is to do, and says whether there was one.
                bool Next()
                {
                    if (_stop) return false;
                    if (_slim)
                    {
                        _slim = false;
                        Interlocked.Add(ref _out, -finished);
                        finished = 0;
                        _has = false;
                        // What it lent to the page lives on there.
                        if (_none) { painter?.Dispose(); (painter, shown) = (null, null); } else painter?.Slim();
                    }
                    if (finished > 0 && !_ready)
                    {
                        // The page leaves the surface alone in a moment. Handing over first is worth waiting for that: the next one may take longer than there is time.
                        if (_asked) for (var i = 0; i < 6 && _new == 0 && !_open.IsSet && !_stop; i++) painter!.Rest(0.5);
                        if (_new != 0 || _open.IsSet) // Nobody reads a new surface yet.
                        {
                            painter!.Give(finished > 1);
                            (Turn, Stamp) = finished > 1 ? (before, stamped) : (turn, stamp);
                            finished--;
                            _has = finished > 0;
                            _ready = true;
                            _given.Set();
                            return true;
                        }
                    }
                    if (!_asked || finished > 1) return false;
                    var ask = _ask;
                    var other = shown is not null && ask.Theme != shown;
                    // Those of the size before have to be gone first.
                    if ((other || painter is null || painter.Size != (ask.Width, ask.Height)) && (finished > 0 || _ready)) return false;
                    _things.AsSpan(0, ask.Things * ThemePainter.Each).CopyTo(things);
                    var (number, dials, below) = (Number, Dials, Below);
                    _asked = false;
                    // Another theme gets a new device. What the last one had is some hundred megabytes, and the card gives back all of it only with its device.
                    if (other) { painter?.Dispose(); painter = null; }
                    painter ??= new() { Double = true };
                    if (ask.Theme != shown) { painter.Take(ask.Theme.Id, ask.Theme.Things, ask.Theme.Steps); shown = ask.Theme; }
                    if (painter.Size != (ask.Width, ask.Height))
                    {
                        painter.Fit(ask.Width, ask.Height);
                        if (_new != 0) Marshal.Release(_surface); else _old = _surface; // Nobody has taken the last one, or the page still shows it.
                        _surface = _new = Lend(painter);
                    }
                    (painter.Number, painter.Dials) = (number, dials);
                    (painter.Land, painter.Unit, painter.LandComes) = below;
                    var ask1 = _drawn++ % 240; // Some of them are measured, and only then is the card asked for its clock.
                    painter.Timed = ask1 % 30 == 20;
                    var began = Stopwatch.GetTimestamp();
                    painter.Draw(ask.Moment, things.AsSpan(0, ask.Things * ThemePainter.Each), ask.Things);
                    Took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    if (painter.Card is { } ms) Card = (ms, ask1 == 20 ? CardClock.Now : 0);
                    (before, turn, stamped, stamp) = (turn, ask.Turn, stamp, ask.Moment.Time.X);
                    finished++;
                    _has = true;
                    return true;
                }
            }
            catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or FileNotFoundException)
            {
                _page.BeginInvoke(() => _trouble(this, e.Message));
                while (!_stop) _wanted.WaitOne();
            }
            finally
            {
                painter?.Dispose();
                foreach (var p in new[] { _old, _surface, _device, _nine }) if (p != 0) Marshal.Release(p);
                _old = _surface = _device = _nine = 0;
                _wanted.Dispose();
            }
        }

        private nint Lend(ThemePainter painter) => ThemeView.Lend(ref _nine, ref _device, painter.Shared, painter.Size.Width, painter.Size.Height);

        public void Dispose() { _stop = true; _open.Set(); try { _wanted.Set(); } catch (ObjectDisposedException) { } }
    }

    /// <summary>A picture of Direct3D 11 once more as a surface of Direct3D 9, which is what WPF can show. Both are the same memory. The first time makes the device for it.</summary>
    internal static unsafe nint Lend(ref nint nine, ref nint device, nint shared, int width, int height)
    {
        nint p;
        if (device == 0)
        {
            ThemePainter.Check(Direct3DCreate9Ex(32, &p)); nine = p;
            var how = new Present { Width = 1, Height = 1, Effect = 1, Windowed = 1, Window = GetDesktopWindow(), Interval = 0x80000000 };
            // On the same thread or not, without changing how numbers are rounded, and with the card doing the work.
            ThemePainter.Check(((delegate* unmanaged<nint, uint, int, nint, uint, Present*, nint, nint*, int>)ThemePainter.At(nine, 20))(nine, 0, 1, how.Window, 0x40 | 0x4 | 0x2, &how, 0, &p)); device = p;
        }
        nint texture;
        ThemePainter.Check(((delegate* unmanaged<nint, uint, uint, uint, uint, uint, uint, nint*, nint*, int>)ThemePainter.At(device, 23))(device, (uint)width, (uint)height, 1, 1, 21, 0, &texture, &shared));
        try { ThemePainter.Check(((delegate* unmanaged<nint, uint, nint*, int>)ThemePainter.At(texture, 18))(texture, 0, &p)); return p; }
        finally { Marshal.Release(texture); }
    }

    private struct Present { public uint Width, Height, Format, Buffers, Samples, Quality, Effect; public nint Window; public int Windowed, Depth; public uint DepthFormat, Flags, Rate, Interval; }
    [DllImport("d3d9")] private static extern unsafe int Direct3DCreate9Ex(uint sdk, nint* nine);
    [DllImport("user32")] private static extern nint GetDesktopWindow();
}
