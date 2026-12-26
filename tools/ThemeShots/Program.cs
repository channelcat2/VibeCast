// Draws a theme of the home page into a picture: ThemeShots <folder> <theme>[:key=value...] ... at 1280x720, or SIZE=2560x1440.
// Keys: hour=21.5 season=3.0 holiday=9 cloud= rain= snow= fog= wind= thunder= turned= white=(snow on the ground) t=seconds sun=degrees(height) phase= free=1 (no page over it) low=1 (a slow graphics card) empty=1 (nobody is out in Holiday town) later=200 (after so many pictures) fly=0.05 (with later: the camera goes sideways so far for each picture and ends where it is said to be)
// Airplanes: type=B738 airline=ASA (or the number of a livery) turn= shows one close by. ex= ey= ez= is where the camera is, look= up= lean= where it looks, in degrees, and lens= how near.
// ThemeShots <folder> portraits[:turn=1.5708] draws one of each livery as the interface shows them, and portraits:of=B738,A320[:airline=ASA:big=2] these types.
// ThemeShots <folder> outline:of=B738,A320 writes the lines of these from the side, from above and from the front, 100 units for a metre with the nose at 1000,2000, to lay them over a photo or a drawing.
// ThemeShots src/VibeCast/Themes/made made makes the programs of Airplanes anew, after each change of planes.hlsl or themes.hlsli.
// ThemeShots <folder> touches[:from=40:steps=4000] draws Pixel quest for each pixel the fox runs, and says whether stones and slimes only go when it touches them. Run it after each change of quest.hlsl.
// PACE=1 draws no faster than the home page does, so the card stays as slow as it is there.
// QUICK=1 only draws, and measures nothing.
// COSTS=1 says what each step of a theme that has them takes.
// PAGE=1 lays the shade and the places of the home page over it. It says how long the graphics card takes for each.
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast;
using VibeCast.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = Directory.CreateDirectory(args[0]).FullName;
var size = (Environment.GetEnvironmentVariable("SIZE") ?? "1280x720").Split('x').Select(int.Parse).ToArray();
var pace = Environment.GetEnvironmentVariable("PACE") == "1";
var page = Environment.GetEnvironmentVariable("PAGE") == "1";
var source = AppContext.BaseDirectory;
while (!Directory.Exists(Path.Combine(source, "src", "VibeCast", "Themes"))) source = Path.GetDirectoryName(source)!;
source = Path.Combine(source, "src", "VibeCast", "Themes");
ThemePainter.Text = name => File.ReadAllText(Path.Combine(source, name));
ThemePainter.Picture = name => File.OpenRead(Path.Combine(source, name));
TownLife.Land = () => ThemePainter.Picture("town-ground.bin");
ThemePainter.Kept = Path.Combine(Path.GetTempPath(), "ThemeShots");
using var painter = new ThemePainter();
painter.Fit(size[0], size[1]);
painter.Patient = true; painter.Number = "N928AK";
var number = 0;
foreach (var shot in args.Skip(1))
{
    var parts = shot.Split(':');
    if (parts[0] == "outline") { Outline(parts[1].Split('=')[1]); continue; }
    if (parts[0] == "tails")
    {
        // The drawn tails, four beside each other. tails[:of=ASA] draws one of them large.
        var one = parts.Length > 1 ? Livery(parts[1].Split('=')[1]) : -1;
        var t = new Thread(() =>
        {
            const int w = 1024, h = 444;
            var list = one >= 0 ? [one] : PlaneSkins.Drawn.ToList();
            var (ww, hh) = one >= 0 ? (PlaneSkins.LargeWidth, PlaneSkins.LargeHeight) : (w, h);
            var sheet = new DrawingVisual();
            using (var d = sheet.RenderOpen()) for (var i = 0; i < list.Count; i++) d.DrawImage(BitmapSource.Create(ww, hh, 96, 96, PixelFormats.Bgra32, null, PlaneSkins.Tail(list[i], ww, hh), ww * 4), new(i % (one >= 0 ? 1 : 3) * w, i / (one >= 0 ? 1 : 3) * h, one >= 0 ? ww : w, one >= 0 ? hh : h));
            var all = new RenderTargetBitmap(one >= 0 ? ww : 3 * w, one >= 0 ? hh : (list.Count + 2) / 3 * h, 96, 96, PixelFormats.Pbgra32); all.Render(sheet);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(all));
            using var f = File.Create(Path.Combine(folder, "tails.png")); png.Save(f);
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        continue;
    }
    if (parts[0] == "portraits") { Portraits(parts); continue; }
    if (parts[0] == "made") { Made(); continue; }
    if (parts[0] == "touches") { Touches(parts); continue; }
    if (parts[0] == "land")
    {
        // The true land below the shots that follow: land:lat=34.1:lon=-118.2:miles=40. LAND is the folder it is kept in. What isn't there is asked for once.
        var at1 = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => double.Parse(p[1]));
        var kept = Environment.GetEnvironmentVariable("LAND") ?? Path.Combine(Path.GetTempPath(), "ThemeShots", "land");
        var (here, miles) = (new VibeCast.Core.RoughPlace("", at1["lat"], at1["lon"]), (int)at1.GetValueOrDefault("miles", 40));
        var took = Stopwatch.StartNew();
        painter.Land = TrueLand.Open(kept, here, miles) ?? await TrueLand.Make(kept, here, miles, keep: true);
        painter.Unit = painter.Land!.Unit;
        Console.WriteLine($"{shot}: {took.Elapsed.TotalSeconds:0.0} s, floor {painter.Land.Floor} m, here {painter.Land.Height(0, 0):0.000}, managed {GC.GetTotalMemory(false) >> 20} MB");
        continue;
    }
    var words = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
    var (type, airline) = (words.GetValueOrDefault("type"), words.GetValueOrDefault("airline", ""));
    var keys = words.Where(p => p.Key is not ("type" or "airline")).ToDictionary(p => p.Key, p => float.Parse(p.Value));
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
        m.Holiday = new(Key("holiday", 0), Key("white", 0), Key("low", 0), Key("ice", 0.3f));
        // Airplanes has them where they truly are. The day of the year comes from the season.
        if (parts[0] == "planes") m.Time.Y = type is null ? 0 : Key("far", 1.15f);
        if (parts[0] == "planes") ThemeSky.True(ref m, new DateTimeOffset(2026, 3, 20, 0, 0, 0, TimeSpan.Zero).AddDays(MathF.Round(Key("season", 1.6f) * 91.3f)).AddHours(hour), Key("lat", 45), 0);
        var windy = Key("from", 260) * MathF.PI / 180;
        m.Drift = new(0, 0, -MathF.Sin(windy), -MathF.Cos(windy));
        m.Rush = new(Key("rx", 0.4f), Key("ry", -1.5f), Key("rz", 0), 3.3f);
        var things = new List<Vector4>();
        var cam = keys.ContainsKey("ey") ? new PlaneCamera(new(Key("ex", 0), Key("ey", 5), Key("ez", -13)), PlaneCamera.Way(Key("look", 0) * MathF.PI / 180, Key("up", -10) * MathF.PI / 180), Key("lean", 0) * MathF.PI / 180, Key("lens", 1.25f)) : PlaneCamera.Over(m.Time.X, m.Time.W);
        // From the seat in its cockpit.
        var inside = keys.ContainsKey("seat") && type is not null;
        if (inside)
        {
            var a = Airframe.Known(type!)!; var (x, y, z) = ThemePainter.Axes(Key("turn", 1), Key("climb", 0.0f), Key("bank", -0.2f)); var seat = CabinMesh.Seat(a) * (0.05f / ((float)a.Length / 2));
            var (st, ct) = MathF.SinCos(Key("look", 0) * MathF.PI / 180); var (su, cu) = MathF.SinCos(Key("up", -11.5f) * MathF.PI / 180);
            var ahead = (x * ct + z * st) * cu + y * su; var over = y * cu - (x * ct + z * st) * su; var plain = new PlaneCamera(default, ahead);
            cam = new(new Vector3(0, 5, 0) + x * seat.X + y * seat.Y + z * seat.Z, ahead, MathF.Atan2(-Vector3.Dot(over, plain.Right), Vector3.Dot(over, plain.Up)), Key("lens", 0.74f));
        }
        painter.Dials = new(Key("knots", 452), Key("feet", 35020), Key("climb", 0.0f) * 9000, 63840);
        cam.Into(ref m);
        if (theme.Things && theme.Outside) Planes(things, cam, type, Key("turn", 1), Livery(airline), Key("far", 1.15f), Key("bank", -0.2f), Key("climb", 0.0f), inside);
        // Then it may look a bit aside, at a part of it.
        if (keys.ContainsKey("ax") || keys.ContainsKey("ay")) new PlaneCamera(cam.Eye, cam.Ahead + cam.Right * Key("ax", 0) + cam.Up * Key("ay", 0), cam.Lean, cam.Lens).Into(ref m);
        m.Eye.X -= Key("fly", 0) * Key("later", 0);
        void Draw()
        {
            if (parts[0] == "holidays" && Key("empty", 0) == 0) { var town = new Vector4[ThemePainter.MostThings * ThemePainter.Each]; things = [.. town.AsSpan(0, TownLife.Fill(town, m.Time.X, (int)m.Holiday.X, m.Time.Z, m.Time.Y, m.Holiday.Z > 0.5f) * 4)]; }
            painter.Draw(m, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(things), things.Count / 4);
        }
        clock.Restart();
        Draw();
        var first = clock.Elapsed.TotalMilliseconds;
        for (var i = (int)Key("later", 0); i > 0; i--) { m.Time.X += 1 / 60f; m.Eye.X += Key("fly", 0); Draw(); }
        var bytes = painter.Read();
        var times = new List<double>();
        var most = Environment.GetEnvironmentVariable("QUICK") == "1" ? 0 : 240;
        for (var i = 0; i < most; i++) { m.Time.X += 1 / 60f; if (pace) Thread.Sleep(12); clock.Restart(); Draw(); if (i >= 140) times.Add(clock.Elapsed.TotalMilliseconds); } // The card needs a moment to come up to speed.
        times.Sort();
        var costs = "";
        if (theme.Steps && Environment.GetEnvironmentVariable("COSTS") == "1")
        {
            painter.Costs = [];
            for (var i = 0; i < 60; i++) { m.Time.X += 1 / 60f; if (pace) Thread.Sleep(12); Draw(); }
            costs = " (" + string.Join(", ", painter.Costs.Select(c => $"{c.Key} {c.Value / 60:0.00}")) + ")";
            painter.Costs = null;
        }
        BitmapSource picture = BitmapSource.Create(size[0], size[1], 96, 96, PixelFormats.Bgr32, null, bytes, size[0] * 4);
        if (page) picture = Page(picture);
        var file = Path.Combine(folder, $"{++number:00}-{parts[0]}.png");
        using (var f = File.Create(file)) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(picture)); e.Save(f); }
        Console.WriteLine($"{shot}: {(times.Count > 50 ? times[50] : 0):0.00} ms, the first {first:0} ms, made in {made} ms{costs}");
    }
    catch (System.Runtime.InteropServices.COMException e) { Console.WriteLine($"{shot}: {e.Message}"); }
}

static int Livery(string code) => code == "" ? 0 : int.TryParse(code, out var n) ? n : Array.FindIndex(Liveries.All, l => l.Codes.Split(',').Contains(code));

// Aircraft for Airplanes, which PlaneScene has from outside.
void Planes(List<Vector4> all, PlaneCamera cam, string? near, float turn, int code, float far, float bank, float climb, bool inside)
{
    void Add(Vector4 a, Vector4 b, Vector4 c, Vector4 d) { all.Add(a); all.Add(b); all.Add(c); all.Add(d); }
    var chance = new Random(5);
    var many = new List<(Vector3 P, int I, float H)>();
    for (var i = 0; i < 26 && near is null; i++) many.Add((new((float)chance.NextDouble() * 22 - 11, 1.2f + (float)chance.NextDouble() * 3.6f, (float)chance.NextDouble() * 20 - 8), i, (float)chance.NextDouble() * MathF.Tau));
    foreach (var (p, i, h) in many.OrderByDescending(x => Vector3.Distance(x.P, cam.Eye)))
    {
        var way = new Vector3(MathF.Sin(h), 0, MathF.Cos(h));
        var a = Airframe.Known(new[] { "B738", "A20N", "B789", "A321", "CRJ9", "BCS3", "B744", "AT76", "B77W", "C56X", "B739", "EC35", "SR22" }[i % 13])!;
        var form = a.Form;
        var size = 0.05f * MathF.Pow((float)a.Length / 40f, 0.6f) + 0.011f * Vector3.Distance(p, cam.Eye);
        if (form is PlaneForm.Narrow or PlaneForm.Jumbo or PlaneForm.Wide or PlaneForm.Regional) Add(new(p - way * size * 0.9f, 0.014f), new(p - way * 3.5f, 0), new(0.9f, 0.95f, 1, 0.5f), new(0, 1, 0, 1));
        Add(new(p, size), new(h, 0, 0, a.Number), new(i * 3 % Liveries.All.Length, 0, 0, 0), new(0, 1, i * 0.13f, 0));
    }
    if (near is not null) Add(new(inside ? new(0, 5, 0) : cam.Eye + cam.Ahead * far, inside ? 0.05f : 0.42f), new(turn, climb, bank, Airframe.Known(near)!.Number), new(code, 1, inside ? 1 : 0, 0), new(0, 1, 0.3f, 0));
}

// The programs of Airplanes and Holiday town, which come with VibeCast. Those that are still right stay.
void Made()
{
    var all = ThemePainter.PlaneParts.Select(p => (File: "planes.hlsl", p.Entry, p.Profile)).Concat(new[] { ("Show", "ps_5_0"), ("Place", "vs_5_0"), ("Thing", "ps_5_0") }.Select(p => (File: "holidays.hlsl", Entry: p.Item1, Profile: p.Item2))).ToList();
    var names = all.Select(p => ThemePainter.Name(p.File, p.Entry)).ToHashSet();
    foreach (var old in Directory.GetFiles(folder, "*.cso")) if (!names.Contains(Path.GetFileName(old))) File.Delete(old);
    Parallel.ForEach(all.Where(p => !File.Exists(Path.Combine(folder, ThemePainter.Name(p.File, p.Entry)))), p => File.WriteAllBytes(Path.Combine(folder, ThemePainter.Name(p.File, p.Entry)), ThemePainter.Code(p.File, p.Entry, p.Profile)));
}

// Pixel quest by what is truly drawn: its program then gives what each pixel belongs to in place of its colour.
void Touches(string[] parts)
{
    const int Stone = 1, Slime = 2, Flat = 4, Fox = 8, Path_ = 16;
    var keys = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => float.Parse(p[1]));
    var plain = ThemePainter.Text; const string end = "return float4(saturate(o), 1);";
    if (plain("quest.hlsl").Split(end).Length != 2) throw new InvalidOperationException("quest.hlsl no longer ends as this expects.");
    ThemePainter.Text = name => name == "quest.hlsl" ? plain(name).Replace(end, "return float4(seen / 255.0, 0, 0, 1);") : plain(name);
    painter.Take("quest", false);
    // The same as in the program: how large a pixel of the game is, and where its rows and columns begin.
    int w = size[0], h = size[1], big = Math.Max(1, (int)Math.Floor(h / 234f + 0.35f)), middle = (int)Math.Floor((float)w / big * 0.5f), lift = (int)Math.Floor((float)h / big - 240), columns = w / big;
    int first = (int)(keys.GetValueOrDefault("from", 40) * 34), steps = (int)keys.GetValueOrDefault("steps", 4000), wrong = 0, taken = 0, missed = 0, beaten = 0, passed = 0;
    void Wrong(int run, string what) { if (++wrong <= 20) Console.WriteLine($"  at t={(run + 0.5) / 34:0.00}: {what}"); }
    var before = new Dictionary<(int X, int Y), int>();
    var m = ThemeSky.Moment(14, 1.5f, 0.42f, null);
    for (var run = first; run < first + steps; run++)
    {
        m.Time.X = (run + 0.5f) / 34; painter.Draw(m, default, 0);
        var bytes = painter.Read();
        var now = new Dictionary<(int X, int Y), int>(); // By where it is in the land.
        for (var y = 100; y < 240; y++)
            for (var x = 0; x < columns; x++)
            {
                int sx = x * big + big / 2, sy = (y + lift) * big + big / 2; if (sy < 0 || sy >= h) continue;
                var k = bytes[(sy * w + sx) * 4 + 2]; if ((k & ~Path_) != 0) now[(x - middle + run, y)] = k;
            }
        var fox = now.Where(p => (p.Value & Fox) != 0).Select(p => p.Key).ToHashSet();
        if (fox.Count < 100) Wrong(run, "the fox is not there");
        int tail = fox.Min(p => p.X), feet = fox.Max(p => p.Y);
        if (now.Any(p => (p.Value & Fox) != 0 && (p.Value & (Stone | Slime)) != 0)) Wrong(run, "the fox is in front of something it should have taken");
        if (now.Any(p => p.Value == (Fox | Path_))) Wrong(run, "the fox is in the ground");
        List<List<(int X, int Y)>> Parts(Dictionary<(int X, int Y), int> all, int what)
        {
            var list = new List<List<(int X, int Y)>>();
            foreach (var p in all.Where(p => (p.Value & what) != 0).Select(p => p.Key).OrderBy(p => p.X)) if (list.Count > 0 && p.X - list[^1][^1].X <= 1) list[^1].Add(p); else list.Add([p]);
            return list;
        }
        int Middle(List<(int X, int Y)> p) => (p[0].X + p[^1].X) / 2;
        bool Near(List<(int X, int Y)> p) => p.Any(a => fox.Contains(a) || fox.Contains((a.X - 1, a.Y)) || fox.Contains((a.X + 1, a.Y)) || fox.Contains((a.X, a.Y - 1)) || fox.Contains((a.X, a.Y + 1)));
        var left = run - middle + 12; // What is at the edge of the picture leaves it.
        var stones = Parts(now, Stone);
        foreach (var p in Parts(before, Stone))
        {
            if (stones.Any(q => Math.Abs(Middle(q) - Middle(p)) <= 3) || p[0].X < left) continue;
            taken++; if (!Near(p)) Wrong(run, $"a stone went {Middle(p) - tail} right of the tail, {feet - p.Max(a => a.Y)} over the feet, untouched");
        }
        missed += stones.Count(p => p[^1].X == tail);
        foreach (var p in stones) if (p[^1].X == tail) Wrong(run, "a stone stayed behind the fox");
        var slimes = Parts(now, Slime);
        foreach (var p in Parts(before, Slime))
        {
            if (slimes.Any(q => Math.Abs(Middle(q) - Middle(p)) <= 3) || p[0].X < left) continue;
            beaten++;
            // The lowest pixels of the fox stand right on it, all of them, and none are in it.
            var on = fox.Where(a => a.Y == feet).ToList();
            if (p.Any(fox.Contains) || !on.All(a => p.Contains((a.X, a.Y + 1)))) Wrong(run, $"a slime went without feet on it, {p.Min(a => a.Y) - feet} under them");
            if (before.Where(b => (b.Value & Fox) != 0).Max(b => b.Key.Y) >= feet) Wrong(run, "the fox did not come from above");
            if (!now.Any(b => (b.Value & Flat) != 0)) Wrong(run, "a slime went without getting flat");
        }
        passed += slimes.Count(p => p[^1].X == tail);
        foreach (var p in slimes) if (p[^1].X == tail) Wrong(run, "a slime stayed behind the fox");
        before = now;
    }
    ThemePainter.Text = plain;
    Console.WriteLine($"{w}x{h}, {steps} pixels of the way from t={first / 34f:0}: {taken} stones taken, {missed} missed, {beaten} slimes jumped on, {passed} missed, {wrong} faults");
    if (wrong > 0 || taken == 0 || beaten == 0) Environment.ExitCode = 1;
}

void Outline(string of)
{
    foreach (var type in of.Split(','))
    {
        var a = Airframe.Known(type)!; var m = PlaneMesh.Of(a);
        foreach (var (name, view) in new[] { ("side", Vector3.UnitZ), ("top", Vector3.UnitY), ("front", Vector3.UnitX) })
        {
            // An edge is seen where one side of it faces this way and the other does not.
            var edges = new Dictionary<(Vector3, Vector3), int>();
            Vector3 Near(uint i) { var q = m.Corners[i].P; return new(MathF.Round(q.X, 3), MathF.Round(q.Y, 3), MathF.Round(q.Z, 3)); }
            for (var i = 0; i + 2 < m.Solid; i += 3)
            {
                var p = new[] { Near(m.Triangles[i]), Near(m.Triangles[i + 1]), Near(m.Triangles[i + 2]) };
                var n = Vector3.Dot(Vector3.Cross(p[1] - p[0], p[2] - p[0]), view); if (n == 0) continue;
                for (var j = 0; j < 3; j++)
                {
                    var (b, e) = (p[j], p[(j + 1) % 3]); if (b == e) continue;
                    var turned = (b.X, b.Y, b.Z).CompareTo((e.X, e.Y, e.Z)) > 0; var key = turned ? (e, b) : (b, e);
                    edges[key] = edges.GetValueOrDefault(key) + (turned ? -1 : 1) * Math.Sign(n);
                }
            }
            var text = new System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='10000' height='4000' viewBox='0 0 10000 4000'><path fill='none' stroke='#0c0' stroke-width='5' d='");
            string At(Vector3 q) => name switch { "side" => $"{1000 + 100 * (a.Length / 2 - q.X):0} {2000 - 100 * q.Y:0}", "top" => $"{1000 + 100 * (a.Length / 2 - q.X):0} {2000 - 100 * q.Z:0}", _ => $"{1000 + 100 * q.Z:0} {2000 - 100 * q.Y:0}" };
            foreach (var ((b, e), n) in edges) if (n != 0) text.Append($"M{At(b)}L{At(e)}");
            File.WriteAllText(Path.Combine(folder, $"{type}-{name}.svg"), text.Append("'/></svg>").ToString());
        }
    }
}

void Portraits(string[] parts)
{
    var words = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
    var keys = words.Where(p => p.Key is not ("of" or "airline")).ToDictionary(p => p.Key, p => float.Parse(p.Value));
    var of = words.GetValueOrDefault("of")?.Split(',');
    if (of is ["all"]) of = Airframe.Every.Select(a => Airframe.Codes.First(c => Airframe.Known(c) == a)).ToArray();
    var big = keys.GetValueOrDefault("big", 1);
    int w = (int)(460 * big), h = (int)(170 * big * keys.GetValueOrDefault("high", 1)), across = (int)(6 / big);
    var first = (int)keys.GetValueOrDefault("first", 0);
    if (of is not null) of = of[first..Math.Min(of.Length, first + 60)];
    using var one = new ThemePainter();
    var v = new DrawingVisual();
    var number1 = of?.Length ?? Math.Min(66, Liveries.All.Length - first);
    using (var d = v.RenderOpen())
    {
        d.DrawRectangle(new SolidColorBrush(Color.FromRgb(38, 50, 66)), null, new Rect(0, 0, w * across, h * ((number1 + across - 1) / across)));
        for (var i = 0; i < number1; i++)
        {
            var (livery, type) = of is not null ? (Livery(words.GetValueOrDefault("airline", "")), of[i]) : (first + i, (first + i) switch { >= 122 => "SR22", >= 115 => "C56X", _ => (first + i) % 3 == 1 ? "B789" : "B738" });
            var clock = Stopwatch.StartNew();
            var bytes = one.Portrait(Airframe.Known(type)!.Number, livery, w, h, keys.GetValueOrDefault("turn", MathF.PI / 2), keys.GetValueOrDefault("up", 0.06f), keys.GetValueOrDefault("wide", 1.08f), keys.GetValueOrDefault("middle", 0.09f));
            if (i < 3) Console.WriteLine($"portrait {clock.ElapsedMilliseconds} ms");
            d.DrawImage(BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, bytes, w * 4), new Rect(i % across * w, i / across * h, w, h));
        }
    }
    var b = new RenderTargetBitmap(w * across, h * ((number1 + across - 1) / across), 96, 96, PixelFormats.Pbgra32);
    b.Render(v);
    using var f = File.Create(Path.Combine(folder, $"{++number:00}-portraits.png"));
    var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(f);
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
