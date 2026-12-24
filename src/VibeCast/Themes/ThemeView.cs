using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Shows a theme behind the home page. A thread of its own draws each picture, so the page never waits for it. It draws fewer pixels when the graphics
/// card needs too long, stands still when nobody has touched anything for a while, and keeps nothing on the graphics card once the page has been away.
/// </summary>
internal sealed class ThemeView : FrameworkElement
{
    private const int MostHigh = 1440, KeepFor = 8000;
    private static readonly double[] Sizes = [1, 0.8, 0.64, 0.5, 0.4];
    /// <summary>In milliseconds. Slower than that, and it draws fewer pixels.</summary>
    private const double Slow = 7;

    private readonly D3DImage _image = new();
    private readonly IOutside _outside;
    private readonly Vector4[] _things = new Vector4[ThemePainter.MostThings * ThemePainter.Each];
    private Worker? _worker;
    private HomeTheme _theme = HomeTheme.Classic;
    private bool _moves, _hears, _locked, _fresh, _front = true;
    private double _seconds = 40, _speed, _free;
    private long _before;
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
    /// <summary>How many dots of the screen a unit of the page has. By itself it asks the page around it.</summary>
    public Func<double>? Scale { get; init; }

    public ThemeView(IOutside outside)
    {
        _outside = outside;
        ThemePainter.Kept = Path.Combine(Settings.Folder, "themes");
        (Opacity, IsHitTestVisible) = (0, false);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        _away.Tick += (_, _) => { _away.Stop(); Forget(); };
        _image.IsFrontBufferAvailableChanged += (_, _) => { _front = _image.IsFrontBufferAvailable; if (_front) { Forget(); if (IsVisible) Wake(); } };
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
        _fresh = true;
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

    /// <summary>The page is there again.</summary>
    public void Wake()
    {
        _away.Stop();
        if (_theme == HomeTheme.Classic || Broken) return;
        if (_worker is null) { _worker = new(Done); _fresh = true; }
        Hear(true);
    }

    /// <summary>The page is gone. What is on the graphics card stays for a moment, in case somebody comes right back.</summary>
    public void Leave()
    {
        Hear(false);
        if (_worker is not null) { _away.Stop(); _away.Start(); }
    }

    /// <summary>While it stands still: the picture of this minute.</summary>
    public void Refresh() { if (!_hears && IsVisible && _worker is not null) Hear(true); }

    private void Hear(bool on)
    {
        if (_hears == on) return;
        _hears = on;
        _before = Stopwatch.GetTimestamp();
        if (on) CompositionTarget.Rendering += Beat; else CompositionTarget.Rendering -= Beat;
    }

    private TimeSpan _last;
    private void Beat(object? sender, EventArgs e)
    {
        if (e is RenderingEventArgs r) { if (r.RenderingTime == _last) return; _last = r.RenderingTime; }
        if (_worker is not { } worker || worker.Busy || _locked || !_front || ActualWidth < 1 || ActualHeight < 1) return;
        var now = Stopwatch.GetTimestamp();
        var gone = Math.Min(0.1, (now - _before) / (double)Stopwatch.Frequency);
        // Pictures come at most sixty times a second, also on a faster screen.
        if (gone < 0.0145 && !_fresh) return;
        _before = now;
        if (_fresh) _free = Free;
        _speed = Math.Clamp(_speed + (_moves ? gone / 0.8 : -gone / 2.5), 0, 1);
        _seconds = (_seconds + gone * _speed) % 36000;
        _free += Math.Clamp(Free - _free, -gone / 0.35, gone / 0.35);
        // Windows may still read the last one, mostly for less than a millisecond. A lock that failed has to be given back all the same, or none ever works again.
        if (!_image.TryLock(new Duration(TimeSpan.FromMilliseconds(4)))) { _image.Unlock(); return; }
        _locked = true;
        var near = (float)(1 - Math.Exp(-gone * 3.2));
        _bright = Vector4.Lerp(_bright, _toBright, near); _second = Vector4.Lerp(_second, _toSecond, near); _deep = Vector4.Lerp(_deep, _toDeep, near);
        var dpi = Scale?.Invoke() ?? VisualTreeHelper.GetDpi(this).DpiScaleY * ((Parent as FrameworkElement)?.LayoutTransform is ScaleTransform s ? s.ScaleY : 1);
        var high = Math.Min(MostHigh, ActualHeight * dpi) * Sizes[worker.Step];
        var (h, w) = ((int)Math.Ceiling(high / 8) * 8, (int)Math.Ceiling(high * ActualWidth / ActualHeight / 8) * 8);
        var moment = Moment(gone * _speed);
        moment.Holiday.Z = worker.Step >= 2 ? 1 : 0;
        var count = _theme.Things ? _outside.Fill(_things, _seconds, _free) : 0;
        worker.Ask(_theme, _turn, moment, w, h, _things.AsSpan(0, count * ThemePainter.Each), count);
        // It has come to rest: this is the last one until somebody comes back.
        if (!_moves && _speed == 0 && _free == Free && !_fresh) Hear(false);
    }

    private ThemeMoment Moment(double gone)
    {
        var m = ThemeSky.At(Now, _outside.Place, South);
        m.Time.X = (float)_seconds;
        m.Time.W = (float)_free;
        (m.Bright, m.Second, m.Deep) = (_bright, _second, _deep);
        m.Holiday = new((float)Almanac.Celebrated(Now.LocalDateTime, RegionInfo.CurrentRegion.TwoLetterISORegionName == "US"), 0, 0, 0);
        if (_theme.Outside) _outside.Fill(ref m, gone, _free);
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
#if DEBUG
    internal static DateTimeOffset? Pretended = DateTimeOffset.TryParse(Environment.GetEnvironmentVariable("VIBECAST_NOW"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var then) ? then : null;
    internal string Describe() => $"theme {_theme.Id}, opacity {Opacity:0.00}, hears {_hears}, speed {_speed:0.00}, {(_worker is { } w ? w.Describe() : "nothing on the graphics card")}{(Broken ? ", BROKEN" : "")}";
#endif

    /// <summary>South of the equator the seasons are the other way round. Only the settings of Windows are asked.</summary>
    private static bool South => RegionInfo.CurrentRegion.TwoLetterISORegionName is "AU" or "NZ" or "ZA" or "AR" or "CL" or "UY" or "PY" or "BR" or "PE" or "BO" or "NA" or "BW" or "ZW" or "MZ" or "MG";

    /// <summary>A picture is finished, or it could not be drawn. Comes on the thread of the page.</summary>
    private void Done(Worker from, nint surface, int width, int height, int turn, string? trouble)
    {
        if (from != _worker) return; // It clears up after itself.
        if (trouble is not null)
        {
            VlcEngine.Log("theme: " + trouble);
            if (++_failed > 2) Broken = true; // Once can be a new driver.
            _theme = Broken ? HomeTheme.Classic : _theme;
            Forget();
            if (!Broken && IsVisible) Wake();
            return;
        }
        if (surface != 0) _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, surface, true);
        from.LetGo();
        if (_image.PixelWidth > 0) _image.AddDirtyRect(new Int32Rect(0, 0, _image.PixelWidth, _image.PixelHeight));
        Unlock();
        if (!_fresh || turn != _turn) return;
        (_fresh, _failed) = (false, 0);
        Showing?.Invoke(true);
        Ui.Animate(this, OpacityProperty, 1, 700, 0);
    }
    private static int _failed;

    private void Unlock()
    {
        if (!_locked) return;
        _locked = false;
        _image.Unlock();
    }

    private void Forget()
    {
        Hear(false);
        if (_worker is not { } worker) return;
        _worker = null;
        Showing?.Invoke(false);
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (!_locked) { _image.Lock(); _locked = true; }
        _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, 0, true);
        Unlock();
        worker.Dispose();
    }

    public void Close() => Forget();

    /// <summary>The thread that draws, with what it has on the graphics card.</summary>
    private sealed unsafe class Worker : IDisposable
    {
        private readonly Action<Worker, nint, int, int, int, string?> _done;
        private readonly System.Windows.Threading.Dispatcher _page = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        private readonly AutoResetEvent _wanted = new(false);
        private volatile bool _busy, _stop;
        private (HomeTheme Theme, int Turn, ThemeMoment Moment, int Width, int Height, int Things) _ask;
        private readonly Vector4[] _things = new Vector4[ThemePainter.MostThings * ThemePainter.Each];
        private nint _nine, _device, _surface, _old;
        private double _took;
        private int _slow, _count;
        private long _began;

        public bool Busy => _busy;
        /// <summary>How far down it went in <see cref="Sizes"/>.</summary>
        public int Step { get; private set; }

        public Worker(Action<Worker, nint, int, int, int, string?> done)
        {
            _done = done;
            new Thread(Work) { IsBackground = true, Name = "Theme", Priority = ThreadPriority.BelowNormal }.Start();
        }

        public void Ask(HomeTheme theme, int turn, ThemeMoment moment, int width, int height, ReadOnlySpan<Vector4> things, int count)
        {
            things.CopyTo(_things); // It is not drawing now, or nobody would ask.
            _ask = (theme, turn, moment, width, height, count);
            _busy = true;
            _wanted.Set();
        }

        /// <summary>The page has taken the new surface, so the one before can go.</summary>
        public void LetGo()
        {
            if (_old != 0) Marshal.Release(_old);
            _old = 0;
            _busy = false;
        }

        public string Describe() => $"{_ask.Width}x{_ask.Height}, {_took:0.0} ms each, {_count / Math.Max(0.1, Stopwatch.GetElapsedTime(_began).TotalSeconds):0} a second, step {Step}";

        private void Work()
        {
            ThemePainter? painter = null;
            var (shown, turn) = ((HomeTheme?)null, -1);
            try
            {
                while (true)
                {
                    _wanted.WaitOne();
                    if (_stop) break;
                    var ask = _ask;
                    nint fresh = 0;
                    painter ??= new();
                    if (ask.Theme != shown) { painter.Take(ask.Theme.Id, ask.Theme.Things, ask.Theme.Steps); shown = ask.Theme; (Step, _slow) = (0, 0); }
                    if (ask.Turn != turn) (turn, _count, _began) = (ask.Turn, 0, Stopwatch.GetTimestamp());
                    if (painter.Size != (ask.Width, ask.Height))
                    {
                        painter.Fit(ask.Width, ask.Height);
                        _old = _surface;
                        _surface = fresh = Lend(painter);
                    }
                    var began = Stopwatch.GetTimestamp();
                    painter.Draw(ask.Moment, _things.AsSpan(0, ask.Things * ThemePainter.Each), ask.Things);
                    var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    _took += (took - _took) * (_count++ == 0 ? 1 : 0.06);
                    // Not for one slow picture, but when they stay slow.
                    _slow = took > Slow ? _slow + 2 : Math.Max(0, _slow - 1);
                    if (_slow > 60 && Step < Sizes.Length - 1) { Step++; _slow = 0; _took = 0; }
                    _page.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () => _done(this, fresh, ask.Width, ask.Height, ask.Turn, null));
                }
            }
            catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or FileNotFoundException)
            {
                _page.BeginInvoke(() => _done(this, 0, 0, 0, 0, e.Message));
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

        public void Dispose() { _stop = true; try { _wanted.Set(); } catch (ObjectDisposedException) { } }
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
