using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// A title in its own lettering, as on its poster, where Plex has a picture of that. Otherwise, and while there is doubt that it
/// could be read on a dark page, in ordinary letters. Keeps its height, so nothing under it moves.
/// </summary>
public sealed class Lettering : Grid
{
    private static readonly ConcurrentDictionary<string, Task<BitmapSource?>> Known = [];
    private readonly TextBlock _text;
    private readonly Image _picture;
    private readonly double _size;
    private string? _shown;
    private int _turn;

    public Lettering(double width, double height, double size)
    {
        _size = size;
        (Height, Width, HorizontalAlignment) = (height, width, HorizontalAlignment.Left);
        _text = Ui.Label("", size, bold: true);
        (_text.VerticalAlignment, _text.MaxHeight) = (VerticalAlignment.Bottom, height + 12);
        _picture = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, MaxHeight = height, MaxWidth = Math.Min(width, height * 5.2), Opacity = 0, Visibility = Visibility.Collapsed };
        RenderOptions.SetBitmapScalingMode(_picture, BitmapScalingMode.HighQuality);
        Children.Add(_text);
        Children.Add(_picture);
    }

    /// <summary>For checks.</summary>
    internal bool Drawn => _picture.Visibility == Visibility.Visible;

    /// <param name="logo">The address of the lettering, or null to write the words.</param>
    public async void Show(IShell shell, string words, string? logo)
    {
        if (words + logo == _shown) return;
        _shown = words + logo;
        var turn = ++_turn;
        _text.Text = words;
        _text.FontSize = words.Length > 28 && _size > 46 ? _size * 0.74 : _size;
        var load = logo is null ? Task.FromResult<BitmapSource?>(null) : Load(shell.Images, logo);
        if (!load.IsCompletedSuccessfully)
        {
            _text.Visibility = _picture.Visibility = Visibility.Collapsed;
            await Task.WhenAny(load, Task.Delay(700)); // The words come first when the server takes its time.
            if (turn != _turn) return;
        }
        if (!load.IsCompletedSuccessfully) Words();
        var picture = load.IsCompleted ? load.Result : await load;
        if (turn != _turn) return;
        if (picture is null) { if (_text.Visibility != Visibility.Visible || _picture.Visibility == Visibility.Visible) Words(); return; }
        _picture.Source = picture;
        (_text.Visibility, _picture.Visibility) = (Visibility.Collapsed, Visibility.Visible);
        Ui.Animate(_picture, OpacityProperty, 1, 320, 0);

        void Words()
        {
            (_text.Visibility, _picture.Visibility) = (Visibility.Visible, Visibility.Collapsed);
            Ui.Animate(_text, OpacityProperty, 1, 260, 0.2);
        }
    }

    private static Task<BitmapSource?> Load(ImageLoader images, string logo)
    {
        if (Known.Count > 200) Known.Clear();
        return Known.GetOrAdd(logo, l => Task.Run(async () =>
        {
            // One of Plex's catalog online has a whole address, and Plex and its token have no part in it.
            var image = await (l.StartsWith("https://", StringComparison.Ordinal) ? ImageLoader.Web.LoadAsync(l, 900, CancellationToken.None) : images.LoadAsync(PlexServer.LogoPath(l), 0, CancellationToken.None)).ConfigureAwait(false);
            if (image is null) Known.TryRemove(l, out _); // Perhaps the server is back the next time.
            return image is null ? null : Trim(image);
        }));
    }

    /// <summary>Cuts off the empty edges. Null for one too dark to be read here.</summary>
    private static BitmapSource? Trim(BitmapSource image)
    {
        var b = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var (w, h) = (b.PixelWidth, b.PixelHeight);
        var pixels = new byte[w * h * 4];
        b.CopyPixels(pixels, w * 4, 0);
        int left = w, top = h, right = -1, bottom = -1;
        long light = 0, seen = 0;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                if (pixels[i + 3] < 40) continue;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                light += (pixels[i] * 11 + pixels[i + 1] * 59 + pixels[i + 2] * 30) / 100;
                seen++;
            }
        // One without any empty part is a box and not lettering.
        if (seen == 0 || light / seen < 70 || seen > 0.97 * w * h) return null;
        var cut = new CroppedBitmap(image, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        cut.Freeze();
        return cut;
    }
}
