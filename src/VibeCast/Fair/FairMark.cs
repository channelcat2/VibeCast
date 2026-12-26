using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Says where a prize comes from: the sign of its app on its colours, or the console of a retro game. It can be drawn by any thread.</summary>
internal sealed class FairMark
{
    private readonly Brush? _fill;
    private readonly List<(Geometry Shape, double Opacity)> _signs = [];
    private readonly Rect _box;
    private readonly BitmapSource? _console;

    private FairMark(Color deep, Color bright, IEnumerable<(string Path, double Opacity)> signs)
    {
        _fill = new LinearGradientBrush(bright, deep, new Point(0, 0), new Point(1, 1));
        _fill.Freeze();
        _box = Rect.Empty;
        foreach (var (path, opacity) in signs) { var g = Geometry.Parse(path); g.Freeze(); _signs.Add((g, opacity)); _box.Union(g.Bounds); }
    }
    private FairMark(BitmapSource console) => _console = console;

    /// <summary>The consoles as Retro games calls them. Their pictures are those of its game room.</summary>
    private static readonly Dictionary<string, string> Consoles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Super Nintendo"] = "snes", ["DOS PC"] = "dos", ["Nintendo (NES)"] = "nes", ["Master System"] = "sms", ["Genesis"] = "genesis", ["Game Boy"] = "gb", ["Game Gear"] = "gg", ["Game Boy Color"] = "gbc",
        ["Game Boy Advance"] = "gba", ["PlayStation"] = "psx", ["Nintendo 64"] = "n64", ["Dreamcast"] = "dc", ["PlayStation 2"] = "ps2", ["Xbox"] = "xbox", ["PlayStation 3"] = "ps3", ["Xbox 360"] = "x360",
        ["GameCube"] = "gc", ["Wii"] = "wii", ["Wii U"] = "wiiu", ["Arcade"] = "arcade", ["Macintosh"] = "mac",
    };
    private static readonly Dictionary<string, FairMark?> Known = [];

    /// <param name="app">The id of the app, or empty.</param>
    /// <param name="look">How it looks, when a plugin brings it.</param>
    /// <param name="console">What a game runs on, or empty.</param>
    /// <returns>Null when it would say nothing.</returns>
    public static FairMark? Of(string app, Look? look = null, string console = "")
    {
        if (app.Length == 0) return null;
        var on = Consoles.GetValueOrDefault(console, "");
        lock (Known)
        {
            if (Known.TryGetValue($"{app} {on}", out var there)) return there;
            var made = on.Length > 0 && Picture(on) is { } p ? new FairMark(p) : look is not null ? new(look.Deep, look.Bright, look.Marks) : ServiceMark.Of(app) is { } m ? new(m.Deep, m.Bright, m.Paths) : null;
            return Known[$"{app} {on}"] = made;
        }
    }

    private static BitmapSource? Picture(string console)
    {
        using var s = typeof(FairMark).Assembly.GetManifestResourceStream($"consoles.{console}.png");
        if (s is null) return null;
        var p = BitmapFrame.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        p.Freeze();
        return p;
    }

    /// <summary>In the top right corner of this place, about so high.</summary>
    /// <param name="middle">In the middle instead, for a picture whose corners don't show.</param>
    public void Draw(DrawingContext d, double right, double top, double high, bool middle = false)
    {
        if (_console is { } c)
        {
            // Consoles are wide or high. They all get the same area.
            var by = Math.Sqrt(high * high * 1.9 / ((double)c.PixelWidth * c.PixelHeight));
            var (w, h) = (c.PixelWidth * by, c.PixelHeight * by);
            var at = new Rect(middle ? right - w / 2 : right - w, top, w, h);
            var dark = new RadialGradientBrush(Color.FromArgb(190, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
            d.DrawEllipse(dark, null, new(at.X + w / 2, at.Y + h / 2), w * 0.78, h * 0.86);
            var brush = new ImageBrush(c) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            d.DrawRectangle(brush, null, at);
            return;
        }
        var r = high / 2;
        var o = new Point(middle ? right : right - r, top + r);
        d.DrawEllipse(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), null, new(o.X + r * 0.05, o.Y + r * 0.09), r * 1.05, r * 1.05);
        d.DrawEllipse(_fill, new Pen(new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), high * 0.045), o, r, r);
        var size = Math.Min(high * 0.62 / Math.Max(1, _box.Width), high * 0.50 / Math.Max(1, _box.Height));
        d.PushTransform(new MatrixTransform(size, 0, 0, size, o.X - (_box.X + _box.Width / 2) * size, o.Y - (_box.Y + _box.Height / 2) * size));
        foreach (var (shape, opacity) in _signs) { d.PushOpacity(opacity); d.DrawGeometry(Brushes.White, null, shape); d.Pop(); }
        d.Pop();
    }

    /// <summary>For a line of the page.</summary>
    public FrameworkElement Show(double high)
    {
        var v = new DrawingGroup();
        using (var d = v.Open()) Draw(d, 0, 0, _console is { } c ? Math.Min(high, 1.25 * high / Math.Sqrt(1.9 * c.PixelHeight / c.PixelWidth)) : high); // A console that stands is no higher than its line.
        v.Freeze();
        return new System.Windows.Controls.Image { Source = new DrawingImage(v), Stretch = Stretch.None, VerticalAlignment = VerticalAlignment.Center };
    }
}
