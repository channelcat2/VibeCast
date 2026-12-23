using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// The artwork that grows until it fills the window while a film loads. It lies in a layer of its own over everything else, so it
/// moves evenly however busy the app is, and it can dissolve over the film without the film itself being touched.
/// </summary>
public sealed class ArtCover : IDisposable
{
    private readonly HwndSource _source;
    private readonly Image _image;
    private readonly Glide.Look _from, _full;
    private Glide? _glide;
    private const int DriftMs = 14_000;
    private const double DriftBy = 0.08;
    private readonly Stopwatch _drifting = new();

    private ArtCover(nint main, Rect window, Size full, ImageSource image, Glide.Look from)
    {
        _from = from;
        _full = new(window, window, 0, 1);
        _box = new(window.Width, window.Width * full.Height / full.Width);
        if (_box.Height > window.Height) _box = new(window.Height * full.Width / full.Height, window.Height);
        _image = new Image { Source = image, Stretch = Stretch.UniformToFill };
        _source = Layer(main, window.Size, new Grid { Background = Brushes.Black, Children = { new Grid { Width = full.Width, Height = full.Height, ClipToBounds = true, Children = { _image } } } });
    }

    /// <summary>A child window that WPF draws in, not visible yet. In screen pixels.</summary>
    internal static HwndSource Layer(nint main, Size size, Visual content) => new(new HwndSourceParameters("VibeCast artwork")
    {
        ParentWindow = main, WindowStyle = 0x40000000, Width = (int)size.Width, Height = (int)size.Height, HwndSourceHook = KeepStyle,
    }) { RootVisual = content };

    /// <summary>A picture of the whole window, which fills it. Null when Windows cannot show such a layer.</summary>
    public static ArtCover? Whole(nint main, Size view, double dpi, ImageSource image)
    {
        var window = new Rect(0, 0, Math.Round(view.Width * dpi), Math.Round(view.Height * dpi));
        var cover = new ArtCover(main, window, view, image, new(window, window, 0, 1));
        cover._glide = Glide.Take(main, cover._source.Handle, cover._from with { Opacity = 0 });
        if (cover._glide is null) { cover.Dispose(); return null; }
        return cover;
    }
    internal Glide? Moving => _glide;
    internal Glide.Look Full => _full;

    /// <summary>Lies exactly over an area of the window. Null when Windows cannot show such a layer.</summary>
    public static ArtCover? Over(nint main, Size view, double dpi, ImageSource image, Rect area, double corner)
    {
        area.Scale(dpi, dpi);
        var window = new Rect(0, 0, Math.Round(view.Width * dpi), Math.Round(view.Height * dpi));
        var cover = new ArtCover(main, window, Zoom.FullArea(view).Size, image, Glide.In(area, window.Size, 16.0 / 9, corner * dpi));
        cover._glide = Glide.Take(main, cover._source.Handle, cover._from);
        if (cover._glide is null) { cover.Dispose(); return null; }
        return cover;
    }

    public void Grow(int ms)
    {
        _glide?.Move(_from, _full, ms);
        // Steps back a little, so the words over it can be read while the film loads.
        Ui.Animate(_image, UIElement.OpacityProperty, 0.55, 900, 1, ms);
    }

    public void Sharpen(ImageSource image) => _image.Source = image;

    /// <summary>Comes slowly closer while the film takes its time, so that the screen is not dead. Windows does that by itself.</summary>
    public void Drift()
    {
        _drifting.Restart();
        _glide?.Move(_full, Near(DriftBy), DriftMs);
    }
    private Glide.Look Near(double by)
    {
        var r = _full.Window;
        r.Inflate(r.Width * by / 2, r.Height * by / 2);
        return _full with { Window = r };
    }

    /// <summary>Gets the dissolve ready, which takes the graphics card a moment.</summary>
    public async Task Prepare()
    {
        var dissolve = await Dissolve.Ready(_image.Source, (int)_full.Window.Width, (int)_full.Window.Height, _box, true, Now(0));
        if (_gone) dissolve?.Dispose(); else _dissolve = dissolve;
    }

    /// <summary>Dissolves from the middle out, while the slow movement goes on. The film is under it. Without the graphics card for it, it fades.</summary>
    public async Task Part(int ms)
    {
        var from = _drifting.IsRunning ? _drifting.Elapsed.TotalMilliseconds : 0;
        var (light, drifts) = (_image.Opacity, _drifting.IsRunning);
        if (_glide is null) return;
        if (_dissolve is null || !_glide.Lay(_dissolve, new(0, 0), true))
        {
            _glide.Fade(1, 0, ms);
            await Task.Delay(ms);
            return;
        }
        await _dissolve.Run(true, ms, at => new(1 + (drifts ? Drifted(from + at) : 0), light));
    }
    private Dissolve.Lie Now(double more) => new(1 + (_drifting.IsRunning ? Drifted(_drifting.Elapsed.TotalMilliseconds + more) : 0), _image.Opacity);
    private static double Drifted(double ms)
    {
        var left = 1 - Math.Min(1, ms / DriftMs);
        return DriftBy * (1 - left * left * left);
    }
    private Dissolve? _dissolve;
    private readonly Size _box; // The picture itself, in the middle of a wide window.
    private bool _gone;

    public void Dispose()
    {
        ShowWindow(_source.Handle, 0);
        _gone = true;
        _glide?.Dispose();
        _dissolve?.Dispose();
        _source.Dispose();
    }

    // WPF takes the style of a layer off its own windows. This puts it back before Windows sees the change.
    private static nint KeepStyle(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg != 0x7C || w != -20) return 0;
        Marshal.WriteInt32(l, 4, Marshal.ReadInt32(l, 4) | 0x80000);
        handled = true;
        return 0;
    }

    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);
}
