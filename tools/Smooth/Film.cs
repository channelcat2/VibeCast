// Smooth film <folder> [type=B738] [airline=AAL] [from=chase] [to=cockpit] [long=5] [each=15] [then=side after=2] [other=A20N ox=1.5 oz=2] [turn=] [bank=] [hour=] [size=1920x1080] [name=film] [warm=2.5] [cold=1] [tell=2]: flies the
// camera from one view of an aircraft to another as Airplanes does, puts every 15th picture on one sheet, and says which pictures took long. It draws beside the clock, so that what
// is made on the way is late here too. With then it goes on to that view so many seconds later, also in the middle of the way. With other the way is to another aircraft. There is no window.
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast;
using VibeCast.Core;

internal static class Film
{
    public static void Run(string folder, string[] parts, int[] size)
    {
        var words = parts.Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
        float Key(string k, float or) => words.TryGetValue(k, out var v) ? float.Parse(v) : or;
        PlaneView View(string k, string or) => Enum.Parse<PlaneView>(words.GetValueOrDefault(k, or), true);
        // A program for cockpits that the driver of the card has never seen, as on the first day. Making it takes long too, so give it warm=60.
        if (words.ContainsKey("cold")) { var plain = ThemePainter.Text; var cut = $"{{ if (Size.x == {Random.Shared.Next(9000, 9000000)}) discard; "; ThemePainter.Text = n => n == "planes.hlsl" ? plain(n).ReplaceLineEndings("\n").Replace("float4 Cabin(Bit b) : SV_Target\n{", "float4 Cabin(Bit b) : SV_Target\n" + cut) : plain(n); ThemePainter.Kept = Path.Combine(folder, "cold"); }
        using var one = new ThemePainter { Number = "N928AK", Dials = new(452, 35020, 0, 63840) };
        one.Fit(size[0], size[1]);
        var theme = HomeTheme.Of("planes");
        one.Take("planes", theme.Things, theme.Steps);
        var air = new Airspace(Settings.Load());
        Aircraft Made(string type, string airline, Vector3 at)
        {
            var s = new Aircraft { Plane = new("a1b2c3", airline + "123", type, PlaneKind.Airliner, 45, 0, 35000, 450, Key("turn", 1) * 180 / MathF.PI, 0, 0, false), Seen = 1, P = at };
            s.Know(); (s.Livery, s.Track, s.Bank) = (airline == "" ? 0 : Array.FindIndex(Liveries.All, l => l.Codes.Split(',').Contains(airline)), Key("turn", 1) * 180 / MathF.PI, Key("bank", 0.04f));
            s.Frame = Airframe.Known(type)!;
            ((List<Aircraft>)air.All).Add(s);
            return s;
        }
        var first = Made(words.GetValueOrDefault("type", "B738"), words.GetValueOrDefault("airline", ""), new(0, 5, 0));
        var next = words.TryGetValue("other", out var o) ? Made(o, "", new(Key("ox", 1.5f), 4.6f, Key("oz", 2))) : null;
        var director = new PlaneDirector { Far = PlaneCamera.Over, Spot = new(0.10f, 0.42f), Big = 0.30f, Over = air };
        director.Go(first, View("from", "chase"), true);
        var (each, count, warm) = ((int)Key("each", 15), (int)(Key("long", 5) * 60), (int)(Key("warm", 2.5f) * 60));
        var (across, w) = ((int)Key("across", 5), (int)Key("wide", 480)); var h = w * size[1] / size[0];
        var shown = new List<BitmapSource>(); var took = new List<(int At, double Ms)>();
        var things = new Vector4[ThemePainter.MostThings * ThemePainter.Each];
        var m = ThemeSky.Moment(Key("hour", 15), 1.6f, 0.42f, null);
        ThemeSky.True(ref m, new DateTimeOffset(2026, 6, 20, 0, 0, 0, TimeSpan.Zero).AddHours(Key("hour", 15)), 45, 0);
        (m.Weather, m.Time.W, m.Wind, m.Drift) = (new(0.35f, 0, 0, 0), 1, new(0.2f, 0, 0.4f, 0.2f), new(0, 0, 0.98f, -0.17f));
        var began = Stopwatch.StartNew();
        (Vector3 Off, Vector3 Ahead, Vector3 Up) last = default; float turns = 0, goes = 0; (float How, int At) jolt = default, moves = default;
        for (var i = -warm; i < count; i++)
        {
            if (i == 0) director.Go(next ?? first, View("to", "cockpit"));
            if (words.ContainsKey("then") && i == (int)(Key("after", 2) * 60)) director.Go(next ?? first, View("then", "chase"));
            foreach (var s in air.All) s.P += s.Way * 0.0011f;
            m.Time.X = 40 + i / 60f;
            director.Step(m.Time.X, 1 / 60.0, 1).Into(ref m);
            // How far everything turns on the page from one picture to the next, and how suddenly that changes, which is what one sees as a jolt.
            var c = director.Now; var off = (c.Eye - first.P, c.Ahead, c.Up);
            if (i >= 0)
            {
                var turned = MathF.Acos(Math.Clamp(Vector3.Dot(c.Ahead, last.Ahead), -1, 1)) + MathF.Acos(Math.Clamp(Vector3.Dot(c.Up, last.Up), -1, 1));
                var moved = Vector3.Distance(off.Item1, last.Off) / Math.Max(Vector3.Distance(c.Eye, first.P), 0.02f);
                if (i > 1) (jolt, moves) = (Math.Abs(turned - turns) is var j && j > jolt.How ? (j, i) : jolt, Math.Abs(moved - goes) is var g && g > moves.How ? (g, i) : moves);
                (turns, goes) = (turned, moved);
            }
            last = off;
            if (words.ContainsKey("tell") && Math.Abs(i - (int)(Key("tell", 0) * 60)) < 8) { var (wa, wb) = (director.Within(first), next is null ? default : director.Within(next)); Console.WriteLine($"  {i / 60.0:0.00} in {wa.Done:0.0000} and {wb.Done:0.0000}, off {off.Item1:0.000} and {c.Eye - (next ?? first).P:0.000} looks {c.Ahead:0.000} up {c.Up:0.000}"); }
            var many = PlaneScene.Fill(things, air, director, m.Time.X);
            while (began.Elapsed.TotalSeconds < (i + warm) / 60.0) Thread.Sleep(1);
            var clock = Stopwatch.StartNew();
            one.Draw(m, things.AsSpan(0, many * ThemePainter.Each), many);
            if (i >= -warm + 60) took.Add((i, clock.Elapsed.TotalMilliseconds));
            if (i < 0 || i % each != 0) continue;
            var small = new TransformedBitmap(BitmapSource.Create(size[0], size[1], 96, 96, PixelFormats.Bgr32, null, one.Read(), size[0] * 4), new ScaleTransform((double)w / size[0], (double)h / size[1]));
            small.Freeze(); shown.Add(new CachedBitmap(small, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
        }
        var sheet = new DrawingVisual();
        using (var d = sheet.RenderOpen()) for (var i = 0; i < shown.Count; i++) d.DrawImage(shown[i], new(i % across * w, i / across * h, w, h));
        var all = new RenderTargetBitmap(across * w, (shown.Count + across - 1) / across * h, 96, 96, PixelFormats.Pbgra32); all.Render(sheet);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(all));
        using var f = System.IO.File.Create(System.IO.Path.Combine(folder, words.GetValueOrDefault("name", "film") + ".png")); png.Save(f);
        var usual = took.Select(x => x.Ms).Order().ElementAt(took.Count / 2);
        Console.WriteLine($"film: {shown.Count} pictures, usually {usual:0.0} ms each, over 16 ms: {string.Join(", ", took.Where(x => x.Ms > 16).Select(x => $"{x.At / 60.0:0.00} s {x.Ms:0} ms"))}");
        Console.WriteLine($"  the largest change from one picture to the next: {jolt.How * 180 / MathF.PI:0.00} degrees in how it turns at {jolt.At / 60.0:0.00} s, {moves.How * 100:0.0} % in how it moves at {moves.At / 60.0:0.00} s");
        // Other programs use the card too, so what counts is the middle one of each quarter of a second.
        Console.WriteLine("  each quarter of a second: " + string.Join(' ', took.Where(x => x.At >= 0).GroupBy(x => x.At / 15).Select(g => $"{g.Select(x => x.Ms).Order().ElementAt(g.Count() / 2):0.0}")));
    }
}
