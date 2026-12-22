using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// The artwork that grows until it fills the window while a film loads. It lies in a layer of its own over everything else, so it
/// moves evenly however busy the app is, and it can fade away over the film without the film itself being touched.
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

    /// <summary>Goes up like the curtain of a theatre, from wherever the slow movement has brought it. The film is under it.</summary>
    public void Lift(int ms)
    {
        var left = _drifting.IsRunning ? 1 - Math.Min(1, _drifting.Elapsed.TotalMilliseconds / DriftMs) : 1;
        var from = Near(DriftBy * (1 - left * left * left));
        var (window, seen) = (from.Window, from.Seen);
        window.Offset(0, -seen.Height);
        seen.Offset(0, -seen.Height);
        _glide?.Move(from, new(window, seen, 0, 1), ms, both: true);
    }

    public void Dispose()
    {
        ShowWindow(_source.Handle, 0);
        _glide?.Dispose();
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
