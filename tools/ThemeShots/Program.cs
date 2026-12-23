// Draws a theme of the home page into a picture: ThemeShots <folder> <theme>[:key=value...] ... at 1280x720, or SIZE=2560x1440.
// Keys: hour=21.5 season=3.0 holiday=9 cloud= rain= snow= fog= wind= thunder= turned= white=(snow on the ground) t=seconds sun=degrees(height) phase= free=1 (no page over it)
// PAGE=1 lays the shade and the places of the home page over it. It says how long the graphics card takes for each.
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = Directory.CreateDirectory(args[0]).FullName;
var size = (Environment.GetEnvironmentVariable("SIZE") ?? "1280x720").Split('x').Select(int.Parse).ToArray();
var page = Environment.GetEnvironmentVariable("PAGE") == "1";
var source = AppContext.BaseDirectory;
while (!Directory.Exists(Path.Combine(source, "src", "VibeCast", "Themes"))) source = Path.GetDirectoryName(source)!;
source = Path.Combine(source, "src", "VibeCast", "Themes");
ThemePainter.Text = name => File.ReadAllText(Path.Combine(source, name));
using var painter = new ThemePainter();
painter.Fit(size[0], size[1]);
var number = 0;
foreach (var shot in args.Skip(1))
{
    var parts = shot.Split(':');
    var keys = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => float.Parse(p[1]));
    float Key(string k, float or) => keys.GetValueOrDefault(k, or);
    try
    {
        var clock = Stopwatch.StartNew();
        painter.Take(parts[0], false);
        var made = clock.ElapsedMilliseconds;
        var hour = Key("hour", 21);
        var m = ThemeSky.Moment(hour, Key("season", 3.05f), Key("phase", 0.42f), keys.TryGetValue("sun", out var h) ? h : null);
        m.Time.X = Key("t", 40);
        m.Time.W = Key("free", 0);
        (m.Bright, m.Second, m.Deep) = (new(0.898f, 0.627f, 0.051f, 1), new(0.541f, 0.184f, 0.420f, 1), new(0.353f, 0.196f, 0, 1));
        m.Weather = new(Key("cloud", 0.35f), Key("rain", 0), Key("snow", 0), Key("fog", 0));
        m.Wind = new(Key("wind", 0.2f), Key("thunder", 0), Key("turned", 0.4f), Math.Abs(Key("wind", 0.2f)));
        m.Holiday = new(Key("holiday", 0), Key("white", 0), 0, 0);
        painter.Draw(m, default, 0);
        var bytes = painter.Read();
        var times = new List<double>();
        for (var i = 0; i < 30; i++) { m.Time.X += 1 / 60f; clock.Restart(); painter.Draw(m, default, 0); times.Add(clock.Elapsed.TotalMilliseconds); }
        times.Sort();
        BitmapSource picture = BitmapSource.Create(size[0], size[1], 96, 96, PixelFormats.Bgr32, null, bytes, size[0] * 4);
        if (page) picture = Page(picture);
        var file = Path.Combine(folder, $"{++number:00}-{parts[0]}.png");
        using (var f = File.Create(file)) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(picture)); e.Save(f); }
        Console.WriteLine($"{shot}: {times[15]:0.00} ms, made in {made} ms");
    }
    catch (System.Runtime.InteropServices.COMException e) { Console.WriteLine($"{shot}: {e.Message}"); }
}

// Where the page has its tiles.
BitmapSource Page(BitmapSource under)
{
    var v = new DrawingVisual();
    using (var d = v.RenderOpen())
    {
        d.DrawImage(under, new Rect(0, 0, 1920, 1080));
        for (var i = 0; i < 5; i++) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb((byte)(40 + 20 * i), 40, 60)), null, new Rect(70 + 362 * i, 300, 332, 220), 22, 22);
        for (var i = 0; i < 4; i++) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(50, 50, (byte)(60 + 20 * i))), null, new Rect(70 + 440 * i, 600, 420, 236), 10, 10);
        for (var i = 0; i < 9; i++) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(60, 50, (byte)(40 + 10 * i))), null, new Rect(70 + 206 * i, 930, 190, 285), 10, 10);
    }
    var b = new RenderTargetBitmap(1280, 720, 64, 64, PixelFormats.Pbgra32);
    b.Render(v);
    return b;
}
