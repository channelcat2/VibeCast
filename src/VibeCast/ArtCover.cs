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

    private ArtCover(nint main, Rect window, Size full, ImageSource image, Glide.Look from)
    {
        _from = from;
        _full = new(window, window, 0, 1);
        _image = new Image { Source = image, Stretch = Stretch.UniformToFill };
        _source = new HwndSource(new HwndSourceParameters("VibeCast artwork")
        {
            ParentWindow = main, WindowStyle = 0x40000000, Width = (int)window.Width, Height = (int)window.Height, // A child window, not visible yet.
            HwndSourceHook = KeepStyle,
        })
        {
            RootVisual = new Grid { Background = Brushes.Black, Children = { new Grid { Width = full.Width, Height = full.Height, ClipToBounds = true, Children = { _image } } } },
        };
    }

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
    public void Fade(int ms) => _glide?.Fade(1, 0, ms);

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
