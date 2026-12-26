using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// Shows a <see cref="FairScene"/>. A thread of its own moves everything and draws, as in <see cref="SpaceView"/>, so the page never waits for it. It draws
/// fewer pixels when the graphics card needs too long.
/// </summary>
internal sealed class FairView : FrameworkElement
{
    private static int MostHigh => Lean.Now.Tight ? 1080 : 1620;
    private static readonly double[] Sizes = [1, 0.8, 0.667, 0.5, 0.4];

    private readonly SentImage _image = new();
    private volatile FairScene? _scene;
    private Worker? _worker;
    private bool _hears, _locked, _front = true, _pictured, _runs;
    private TimeSpan _last;
    private static int _failed;

    /// <summary>The graphics card can't do it.</summary>
    public static bool Broken { get; private set; }
    /// <summary>The first picture is there, or it turned out that there will be none.</summary>
    public event Action? Pictured;
    /// <summary>For each new picture.</summary>
    public event Action? Drawn;
    public Func<double>? Scale { get; init; }

    /// <summary>What it shows. The pictures stay for the next one.</summary>
    public FairScene? Scene { get => _scene; set => _scene = value; }

    public FairView()
    {
        ThemePainter.Kept = Path.Combine(Settings.Folder, "themes");
        (Opacity, IsHitTestVisible) = (0, false);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        _image.IsFrontBufferAvailableChanged += (_, _) => { _front = _image.IsFrontBufferAvailable; if (_front && _runs) { Forget(); Runs = true; } };
    }

#if DEBUG
    private BitmapSource? _still;
    private volatile bool _asked;
    private (byte[] Pixels, int Width, int Height)? _photo;
    /// <summary>Shows a copy of the newest picture, for a screenshot: that would only ever get the first one otherwise. False goes back.</summary>
    internal async Task Still(bool on)
    {
        _still = null;
        if (on && _runs)
        {
            (_photo, _asked) = (null, true);
            for (var i = 0; i < 100 && _photo is null; i++) await Task.Delay(20);
            if (_photo is { } p) _still = BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Bgr32, null, p.Pixels, p.Width * 4);
        }
        InvalidateVisual();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }
    protected override void OnRender(DrawingContext d) => d.DrawImage(_still ?? (ImageSource)_image, new Rect(RenderSize));
#else
    protected override void OnRender(DrawingContext d) => d.DrawImage(_image, new Rect(RenderSize));
#endif

    /// <summary>Whether it moves. Without that the last picture stays.</summary>
    public bool Runs
    {
        get => _runs;
        set
        {
            _runs = value;
            var on = value && !Broken;
            if (on && _worker is null) _worker = new(this);
            if (_hears == on) return;
            _hears = on;
            _last = default;
            if (on) CompositionTarget.Rendering += Beat; else CompositionTarget.Rendering -= Beat;
        }
    }

    private void Beat(object? sender, EventArgs e)
    {
        if (_worker is not { } worker || worker.Busy || _scene is null || _locked || !_front || ActualWidth < 1 || ActualHeight < 1) return;
        // The time at which this picture is meant to show. That goes evenly, while the calls come now a little sooner and now a little later.
        var now = e is RenderingEventArgs r ? r.RenderingTime : TimeSpan.FromSeconds(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        if (_last == default) _last = now - TimeSpan.FromMilliseconds(8);
        var gone = Math.Min(0.25, (now - _last).TotalSeconds);
        if (_image.Waits) return;
        // As fast as the screen, up to 240 pictures a second.
        if (gone < 0.0036) return;
        if (!_image.TryLock(new Duration(TimeSpan.FromMilliseconds(4)))) { _image.Unlock(); return; }
        _last = now;
        _locked = true;
        var high = Math.Min(MostHigh, ActualHeight * (Scale?.Invoke() ?? 1)) * Sizes[worker.Down];
        worker.Ask((float)gone, (int)Math.Ceiling(high * ActualWidth / ActualHeight / 8) * 8, (int)Math.Ceiling(high / 8) * 8);
    }

    private void Done(Worker from, nint surface, string? trouble)
    {
        if (from != _worker) return;
        if (trouble is not null)
        {
            VlcEngine.Log("fair: " + trouble);
            if (++_failed > 2) Broken = true;
            var ran = _runs;
            Forget();
            if (Broken) Pictured?.Invoke(); else if (ran) Runs = true;
            return;
        }
        if (surface != 0) _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, surface, true);
        from.LetGo();
        if (_image.PixelWidth > 0) _image.AddDirtyRect(new Int32Rect(0, 0, _image.PixelWidth, _image.PixelHeight));
        Unlock();
        _scene?.Hear();
        Drawn?.Invoke();
        if (_pictured) return;
        (_pictured, _failed) = (true, 0);
        Ui.Animate(this, OpacityProperty, 1, 500, 0);
        Pictured?.Invoke();
    }

    private void Unlock()
    {
        if (!_locked) return;
        _locked = false;
        _image.Unlock();
    }

    private void Forget()
    {
        Runs = false;
        if (_worker is not { } worker) return;
        _worker = null;
        _pictured = false;
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (!_locked) { _image.Lock(); _locked = true; }
        _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, 0, true);
        Unlock();
        worker.Dispose();
    }

    public void Close() => Forget();
    public string Describe() => _worker?.Describe() ?? $"nothing on the graphics card{(Broken ? ", BROKEN" : "")}";

    private sealed unsafe class Worker : IDisposable
    {
        private readonly FairView _view;
        private readonly AutoResetEvent _wanted = new(false);
        private volatile bool _busy, _stop;
        private (float Gone, int Width, int Height) _ask;
        private nint _nine, _device, _surface, _old;
        private double _took, _moved;
        private int _slow, _count;
        private long _began = Stopwatch.GetTimestamp();
        private FairShelf? _shelf;

        public bool Busy => _busy;
        public int Down { get; private set; }

        public Worker(FairView view)
        {
            _view = view;
            new Thread(Work) { IsBackground = true, Name = "Fair", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public void Ask(float gone, int width, int height) { _ask = (gone, width, height); _busy = true; _wanted.Set(); }

        public void LetGo()
        {
            if (_old != 0) Marshal.Release(_old);
            _old = 0;
            _busy = false;
        }

        public string Describe()
        {
            var told = $"{_ask.Width}x{_ask.Height}, moving {_moved:0.0} ms, drawing {_took:0.0} ms, {_count / Math.Max(0.1, Stopwatch.GetElapsedTime(_began).TotalSeconds):0} a second, down {Down}, {_shelf?.There} pictures";
            (_count, _began) = (0, Stopwatch.GetTimestamp());
            return told;
        }

        private void Work()
        {
            FairPainter? painter = null;
            try
            {
                while (true)
                {
                    _wanted.WaitOne();
                    if (_stop) break;
                    var ask = _ask;
                    nint fresh = 0;
                    painter ??= new();
                    _shelf ??= new();
                    if (_view._scene is not { } scene) { _busy = false; continue; }
                    if (painter.Size != (ask.Width, ask.Height))
                    {
                        painter.Fit(ask.Width, ask.Height);
                        _old = _surface;
                        _surface = fresh = Lend(painter);
                    }
                    var began = Stopwatch.GetTimestamp();
                    _shelf.Step(painter, ask.Gone);
                    double moved;
                    long draws;
                    lock (scene)
                    {
                        scene.Frame.Slot = _shelf.Of;
                        // Little steps, so that nothing leaps when a picture took long.
                        for (var left = Math.Max(0.001f, ask.Gone); left > 0; left -= 0.04f) scene.Step(Math.Min(left, 0.04f), ask.Width / (float)ask.Height);
                        moved = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                        draws = Stopwatch.GetTimestamp();
                        painter.Draw(scene.Frame);
#if DEBUG
                        if (_view._asked) { _view._photo = (painter.Photo(), painter.Size.Width, painter.Size.Height); _view._asked = false; }
#endif
                    }
                    var took = Stopwatch.GetElapsedTime(draws).TotalMilliseconds;
                    _took += (took - _took) * 0.06;
                    _moved += (moved - _moved) * 0.06;
                    _count++;
                    _slow = took > 7 ? _slow + 2 : Math.Max(0, _slow - 1);
                    if (_slow > 60 && Down < Sizes.Length - 1) { Down++; _slow = 0; _took = 0; }
                    _view.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () => _view.Done(this, fresh, null));
                }
            }
            catch (Exception e) when (e is COMException or SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException or FileNotFoundException)
            {
                _view.Dispatcher.BeginInvoke(() => _view.Done(this, 0, e.Message));
                while (!_stop) _wanted.WaitOne();
            }
            finally
            {
                _shelf?.Dispose();
                painter?.Dispose();
                foreach (var p in new[] { _old, _surface, _device, _nine }) if (p != 0) Marshal.Release(p);
                _old = _surface = _device = _nine = 0;
                _wanted.Dispose();
            }
        }

        private nint Lend(FairPainter painter) => ThemeView.Lend(ref _nine, ref _device, painter.Shared, painter.Size.Width, painter.Size.Height);

        public void Dispose() { _stop = true; try { _wanted.Set(); } catch (ObjectDisposedException) { } }
    }
}
