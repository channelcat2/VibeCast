// Draws a theme of the home page into a picture: ThemeShots <folder> <theme>[:key=value...] ... at 1280x720, or SIZE=2560x1440.
// Keys: hour=21.5 season=3.0 holiday=9 cloud= rain= snow= fog= wind= thunder= turned= white=(snow on the ground) t=seconds sun=degrees(height) phase= free=1 (no page over it) low=1 (a slow graphics card) later=200 (after so many pictures)
// PACE=1 draws no faster than the home page does, so the card stays as slow as it is there.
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
var pace = Environment.GetEnvironmentVariable("PACE") == "1";
var page = Environment.GetEnvironmentVariable("PAGE") == "1";
var source = AppContext.BaseDirectory;
while (!Directory.Exists(Path.Combine(source, "src", "VibeCast", "Themes"))) source = Path.GetDirectoryName(source)!;
source = Path.Combine(source, "src", "VibeCast", "Themes");
ThemePainter.Text = name => File.ReadAllText(Path.Combine(source, name));
ThemePainter.Kept = Path.Combine(Path.GetTempPath(), "ThemeShots");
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
        var theme = HomeTheme.Of(parts[0]);
        painter.Take(parts[0], theme.Things, theme.Steps);
        var made = clock.ElapsedMilliseconds;
        var hour = Key("hour", 21);
        var m = ThemeSky.Moment(hour, Key("season", 3.05f), Key("phase", 0.42f), keys.TryGetValue("sun", out var h) ? h : null);
        m.Time.X = Key("t", 40);
        m.Time.W = Key("free", 0);
        (m.Bright, m.Second, m.Deep) = (new(0.898f, 0.627f, 0.051f, 1), new(0.541f, 0.184f, 0.420f, 1), new(0.353f, 0.196f, 0, 1));
        m.Weather = new(Key("cloud", 0.35f), Key("rain", 0), Key("snow", 0), Key("fog", 0));
        m.Wind = new(Key("wind", 0.2f), Key("thunder", 0), Key("turned", 0.4f), Math.Abs(Key("wind", 0.2f)));
        m.Holiday = new(Key("holiday", 0), Key("white", 0), Key("low", 0), 0);
        var things = new List<Vector4>();
        if (theme.Things) Planes(things, m.Time.X, m.Time.W, (int)Key("near", 0), Key("turn", 1));
        void Draw() => painter.Draw(m, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(things), things.Count / 4);
        clock.Restart();
        Draw();
        var first = clock.Elapsed.TotalMilliseconds;
        for (var i = (int)Key("later", 0); i > 0; i--) { m.Time.X += 1 / 60f; Draw(); }
        var bytes = painter.Read();
        var times = new List<double>();
        for (var i = 0; i < 240; i++) { m.Time.X += 1 / 60f; if (pace) Thread.Sleep(12); clock.Restart(); Draw(); if (i >= 140) times.Add(clock.Elapsed.TotalMilliseconds); } // The card needs a moment to come up to speed.
        times.Sort();
        BitmapSource picture = BitmapSource.Create(size[0], size[1], 96, 96, PixelFormats.Bgr32, null, bytes, size[0] * 4);
        if (page) picture = Page(picture);
        var file = Path.Combine(folder, $"{++number:00}-{parts[0]}.png");
        using (var f = File.Create(file)) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(picture)); e.Save(f); }
        Console.WriteLine($"{shot}: {times[50]:0.00} ms, the first {first:0} ms, made in {made} ms");
    }
    catch (System.Runtime.InteropServices.COMException e) { Console.WriteLine($"{shot}: {e.Message}"); }
}

// Aircraft for Airplanes, which OutsideView has from outside: near=1 to 5 shows one of each kind close by, turned by turn=.
void Planes(List<Vector4> all, float t, float free, int near, float turn)
{
    void Add(Vector4 a, Vector4 b, Vector4 c, Vector4 d) { all.Add(a); all.Add(b); all.Add(c); all.Add(d); }
    var a = 0.10f * MathF.Sin(t * 0.021f);
    var eye = new Vector3(13 * MathF.Sin(a), float.Lerp(2.7f, 5.6f, free), -13 * MathF.Cos(a));
    var ahead = Vector3.Normalize(new Vector3(-MathF.Sin(a), -float.Lerp(0.185f, 0.200f, free), MathF.Cos(a)));
    var chance = new Random(5);
    for (var i = 0; i < 22 && near == 0; i++)
    {
        var p = new Vector3((float)chance.NextDouble() * 22 - 11, 1.2f + (float)chance.NextDouble() * 3.6f, (float)chance.NextDouble() * 20 - 8);
        var h = (float)chance.NextDouble() * MathF.Tau;
        var way = new Vector3(MathF.Sin(h), 0, MathF.Cos(h));
        var ink = new Vector4((float)chance.NextDouble() * 0.6f, (float)chance.NextDouble() * 0.5f, (float)chance.NextDouble() * 0.6f, 0);
        var kind = i % 9 == 4 ? 2 : i % 9 == 7 ? 3 : i % 5 == 0 ? 1 : 0;
        var size = kind > 1 ? 0.30f : 0.42f;
        if (kind < 2) Add(new(p - way * size * 0.9f, 0.04f), new(p - way * 3.5f, 0), new(0.9f, 0.95f, 1, 0.6f), new(0, 1, 0, 1));
        Add(new(p, size), new(h, 0, 0, kind), ink, new(0, 1, i * 0.13f, 0));
    }
    if (near > 0) Add(new(eye + ahead * 1.15f, 0.42f), new(turn, 0.04f, -0.2f, near - 1), new(0.02f, 0.10f, 0.42f, 1), new(0, 1, 0.3f, 0));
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
