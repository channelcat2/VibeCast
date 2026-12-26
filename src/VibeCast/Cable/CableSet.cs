using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The TV set of a provider. First it shows the emblem, as stations did between programs, and then a picture from one channel after the other.</summary>
internal sealed class CableSet : Grid
{
    private const int EachMs = 3400, IdentMs = 1500, SnowMs = 190;
    private readonly ImageLoader _images;
    private readonly CableArt.TvSet _set;
    private readonly ImageBrush _print = new() { Stretch = Stretch.UniformToFill }, _last = new() { Stretch = Stretch.UniformToFill };
    private readonly System.Windows.Shapes.Rectangle _picture = new(), _before = new(); // The picture before goes on until the new one lies over it.
    private readonly Image _snow = new() { Stretch = Stretch.Fill, Visibility = Visibility.Collapsed };
    private readonly Grid _ident, _over = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _number, _name;
    private readonly System.Windows.Shapes.Path _mark;
    private readonly DispatcherTimer _next = new() { Interval = TimeSpan.FromMilliseconds(IdentMs) }, _flakes = new() { Interval = TimeSpan.FromMilliseconds(45) };
    private IReadOnlyList<(CableChannel Channel, PlexItem Item)> _on = [];
    private DateTime _snowTo;
    private int _at = -1, _flake;
    private bool _plays, _closed, _loading;

    public CableProvider Provider { get; }
    public Rect Screen => _set.Screen;
    public ScaleTransform Size { get; } = new(1, 1);
    public TranslateTransform Slide { get; } = new();

    public CableSet(CableProvider provider, ImageLoader images)
    {
        (Provider, _images, _set) = (provider, images, CableArt.SetOf(provider.Id));
        (Width, Height) = (CableArt.Wide, CableArt.High);
        (_picture.Fill, _before.Fill) = (_print, _last);
        RenderTransform = new TransformGroup { Children = { Size, Slide } };
        var accent = CableArt.Ink(0xFF000000 | provider.Colors.Accent);
        var emblem = CableDrawing.Emblem(provider.Id, Math.Min(_set.Screen.Height * 0.62, 260));
        (emblem.HorizontalAlignment, emblem.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _ident = new Grid { Background = new RadialGradientBrush(CableArt.Tint(0xFF000000 | Paler(provider.Colors.Series)), CableArt.Tint(0xFF000000 | provider.Colors.Films)), Children = { emblem } };
        _number = Ui.Label("", 46, _set.Tube ? CableArt.Ink(0xFF58F06A) : Ui.Text, true);
        if (_set.Tube) _number.FontFamily = new FontFamily("Consolas"); // As the sets of then wrote it.
        _number.HorizontalAlignment = HorizontalAlignment.Right;
        _name = Ui.Label("", 25, bold: true);
        _name.TextWrapping = TextWrapping.NoWrap;
        var shade = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xC8, 0, 0, 0), 90);
        shade.Freeze();
        _over.Children.Add(new Border { Background = shade, Height = 120, VerticalAlignment = VerticalAlignment.Bottom });
        _over.Children.Add(new Border { Margin = new Thickness(0, 18, 30, 0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, Background = CableArt.Ink(0x70000000), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 0, 14, 3), Child = _number });
        _mark = MenuIcons.Draw(CableIcons.Tv, 30, accent, 2.2);
        _over.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24), Children = { _mark.Margin(0, 3, 12, 0), _name } });
        RenderOptions.SetBitmapScalingMode(_snow, BitmapScalingMode.NearestNeighbor);
        var s = _set.Screen;
        var glass = new Grid
        {
            Width = s.Width, Height = s.Height, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(s.X, s.Y, 0, 0),
            Background = Brushes.Black, Clip = new RectangleGeometry(new Rect(0, 0, s.Width, s.Height), _set.Round, _set.Round), Children = { _ident, _before, _picture, _over, _snow },
        };
        Children.Add(new CableDrawing(CableArt.Wide, CableArt.High) { Drawing = _set.Back });
        Children.Add(glass);
        Children.Add(new CableDrawing(CableArt.Wide, CableArt.High) { Drawing = _set.Front, IsHitTestVisible = false });
        _next.Tick += (_, _) => Turn();
        _flakes.Tick += (_, _) => Fall();
        if (_set.Tube) Snow(SnowMs);
    }

    private static uint Paler(uint c) => (Part(c >> 16) << 16) | (Part(c >> 8) << 8) | Part(c);
    private static uint Part(uint c) => Math.Min(255, (c & 255) * 3 / 2 + 24);

    /// <summary>The page is to be seen. Otherwise nothing changes.</summary>
    public bool Plays { get => _plays; set { _plays = value && !_closed; _next.IsEnabled = _plays && _on.Count > 0; } }

    public void Show(IReadOnlyList<(CableChannel, PlexItem)> on)
    {
        _on = on;
        Plays = Plays;
    }

    private async void Turn()
    {
        if (_loading || _on.Count == 0) return;
        _loading = true;
        var at = (_at + 1) % _on.Count;
        var (channel, item) = _on[at];
        var picture = await _images.LoadAsync(PlexServer.ImagePath(item.Art!, 1280, 720), 1280, CancellationToken.None);
        _loading = false;
        _at = at;
        if (!_plays) return;
        _next.Interval = TimeSpan.FromMilliseconds(picture is null ? 200 : EachMs);
        if (picture is null) return; // The next one may have a picture.
        _last.ImageSource = _print.ImageSource;
        (_print.ImageSource, _number.Text, _name.Text, _mark.Data) = (picture, $"{channel.Number}", channel.Name, Geometry.Parse(CableIcons.Of(channel)));
        _over.Visibility = Visibility.Visible;
        if (_set.Tube) Snow(SnowMs); else Ui.Animate(_picture, OpacityProperty, 1, 420, 0);
    }

    /// <summary>What a tube shows between two channels. A set of today fades instead, but all have it when one goes into them.</summary>
    public void Snow(int ms)
    {
        _snowTo = DateTime.UtcNow.AddMilliseconds(ms);
        _snow.Visibility = Visibility.Visible;
        if (!_set.Tube) Ui.Animate(_snow, OpacityProperty, 1, 200, 0);
        Fall();
        _flakes.Start();
    }

    private void Fall()
    {
        if (DateTime.UtcNow >= _snowTo) { _flakes.Stop(); _snow.Visibility = Visibility.Collapsed; return; }
        _snow.Source = Flakes[_flake++ % Flakes.Length];
    }

    private static BitmapSource[] Flakes => field ??= [.. Enumerable.Range(1, 4).Select(Grain)];

    private static BitmapSource Grain(int seed)
    {
        const int wide = 200, high = 130;
        var (some, dots) = (new Random(seed), new byte[wide * high]);
        for (var i = 0; i < dots.Length; i++) dots[i] = (byte)(20 + some.Next(150) * (some.Next(3) == 0 ? 1.0 : 0.45) * (0.75 + 0.25 * Math.Sin((i / wide + seed * 31) * 0.09)));
        var b = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Gray8, null, dots, wide);
        b.Freeze();
        return b;
    }

    public void Close()
    {
        (_closed, _plays) = (true, false);
        _next.Stop();
    }

    internal string Describe() => $"{Provider.Id} on={_on.Count} at={_at} {_number.Text} {_name.Text}";
}
