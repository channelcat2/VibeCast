// Draws crane machines into pictures: CraneShots <folder> <machine>[:key=value...] ... at 1280x720, or SIZE=2560x1440.
// Keys: go=x,z (steers there first, in parts of the way) drop=1 (and drops the claw) again=1 (and lets go of the balls in Takoyaki Drop) t=seconds (that go by afterwards) side=1 (from the left) row=1 (all machines, before this one) cards=1 (prizes have pictures) films=1 (films in their cases) near=0..1 zoom=2 (closer) x= y= (where to, with zoom) lose=1 (no fur)
// CraneShots <folder> toys draws the portraits of the toys.
// CraneShots src/VibeCast/Themes home draws the first machines into the picture behind the home page. After each change of how they look.
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast;
using VibeCast.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var folder = Directory.CreateDirectory(args[0]).FullName;
var size = (Environment.GetEnvironmentVariable("SIZE") ?? "1280x720").Split('x').Select(int.Parse).ToArray();
var source = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(source, "src", "VibeCast", "Crane", "crane.hlsl"))) source = Path.GetDirectoryName(source)!;
CranePainter.Source = () => File.ReadAllText(Path.Combine(source, "src", "VibeCast", "Crane", "crane.hlsl"));
CranePainter.Themed = name => File.OpenRead(Path.Combine(source, "src", "VibeCast", "Themes", name));
CranePainter.RoomSource = () => string.Join("\n", new[] { "Themes/themes.hlsli", "Themes/arcade.hlsl", "Crane/room.hlsl" }.Select(f => File.ReadAllText(Path.Combine(source, "src", "VibeCast", f))));
CranePainter.Kept = Path.Combine(Path.GetTempPath(), "CraneShots");
var clock = Stopwatch.StartNew();
void Save(StorePainting p, string name, PixelFormat? format = null)
{
    using var f = File.Create(Path.Combine(folder, name));
    new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(p.Width, p.Height, 96, 96, format ?? PixelFormats.Bgr32, null, p.Pixels, p.Width * 4)) } }.Save(f);
}
if (args[1] == "toys")
{
    foreach (var (id, b) in await CraneWords.Portraits) { using var f = File.Create(Path.Combine(folder, id + ".png")); new PngBitmapEncoder { Frames = { BitmapFrame.Create(b) } }.Save(f); }
    Console.WriteLine($"toys after {clock.ElapsedMilliseconds} ms");
    return;
}
var home = args[1] == "home";
if (home) (size, CranePainter.NoCranes) = ([2560, 1440], true);
using var painter = new CranePainter(0, size[0], size[1]);
Console.WriteLine($"ready after {clock.ElapsedMilliseconds} ms");
foreach (var (i, l) in CraneLook.All.Index()) painter.Sign(i, StoreBlocks.Pack((await CraneWords.Sign(l)).Pixels, CranePainter.SignWide, CranePainter.SignHigh, CranePainter.SignLevels));
var portraits = await CraneWords.Portraits;
var toys = ToyModel.All.Select(t => new CranePrize(t.Id, t.Name) { Rarity = t.Rarity }).ToList();
var cards = Enumerable.Range(0, 24).Select(i => new CranePrize("film" + i, new[] { "The Long Harbour", "Paper Moonlight", "Nine Lanterns", "Copper Sky", "Hello, Tuesday", "The Quiet Engine" }[i % 6]) { Rarity = (CraneRarity)(i % 5) }).ToList();
foreach (var (i, t) in toys.Index()) painter.Cover(i, StoreBlocks.Pack((await CraneWords.Cover(t, portraits[t.Id])).Pixels, CranePainter.CoverWide, CranePainter.CoverHigh, CranePainter.CoverLevels));
foreach (var (i, t) in cards.Index()) painter.Cover(i + 13, StoreBlocks.Pack((await CraneWords.Cover(t, null)).Pixels, CranePainter.CoverWide, CranePainter.CoverHigh, CranePainter.CoverLevels));
int[] years = [1984, 1992, 1999, 2003, 2009, 2013, 2019, 2024];
var films = Enumerable.Range(0, 11).Select(i => new CranePrize("case" + i, new[] { "The Long Harbour", "Paper Moonlight", "Nine Lanterns", "Copper Sky", "Hello, Tuesday", "The Quiet Engine" }[i % 6]) { Rarity = (CraneRarity)(i % 5), Kind = i == 10 ? CraneKindOf.Game : i == 9 ? CraneKindOf.Video : i % 5 == 4 ? CraneKindOf.Series : CraneKindOf.Film, Year = years[i % 8], Detail = i == 2 ? "Animation · 1 h 30 min" : "Drama · 1 h 48 min", Story = "A keeper of a lighthouse finds letters in bottles that have not been written yet, and sets out to meet the person who will send them." }).ToList();
var tones = new Vector3[films.Count];
painter.Kinds(StoreBlocks.Pack((await StoreWords.Marks()).Pixels, CranePainter.KindsSize, CranePainter.KindsSize, CranePainter.KindsLevels));
foreach (var (i, t) in films.Index())
{
    var front = (await CraneWords.Cover(t, null)).Pixels;
    painter.Cover(i + 37, StoreBlocks.Pack(front, CranePainter.CoverWide, CranePainter.CoverHigh, CranePainter.CoverLevels));
    painter.Wrap(i + 37, StoreBlocks.Pack((await CraneWords.Wrap(t, CraneCase.Of(t)!.Value, tones[i] = StorePictures.ToneOf(front))).Pixels, CranePainter.WrapWide, CranePainter.WrapHigh, CranePainter.WrapLevels));
}
Console.WriteLine($"signs and boxes after {clock.ElapsedMilliseconds} ms");
if (home) { Home(); return; }
var number = 0;
foreach (var shot in args.Skip(1))
{
    var parts = shot.Split(':');
    var keys = parts.Skip(1).Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
    float Key(string k, float or) => keys.TryGetValue(k, out var v) ? float.Parse(v) : or;
    var kind = Enum.Parse<CraneKind>(parts[0], true);
    var pictured = Key("cards", 0) > 0;
    var filmed = Key("films", 0) > 0;
    var prizes = filmed ? films : pictured ? cards : toys;
    var row = Key("row", 0) > 0;
    var at = Array.FindIndex(CraneLook.All, l => l.Kind == kind);
    var stands = CraneLook.All.Index().Where(l => l.Item.Kind == kind || Math.Abs(l.Index - at) < (row ? 3 : 2) && Key("side", 0) == 0 && Key("alone", 0) == 0).AsParallel().AsOrdered()
        .Select(l => new CraneStand(CraneGame.Of(l.Item.Kind, prizes, pictured, 5, new(Key("easy", 0) > 0 ? CraneGrip.Easy : CraneGrip.Kind)), l.Index * CraneCamera.Apart, l.Index) { CoverOf = p => prizes.IndexOf(p) + (filmed ? 37 : pictured ? 13 : 0), ToneOf = p => films.IndexOf(p) is >= 0 and var n ? tones[n] : new(0.03f) }).ToList();
    var stand = stands.First(s => s.Game.Kind == kind);
    var game = stand.Game;
    if (keys.TryGetValue("go", out var go))
    {
        var to = go.Split(',').Select(float.Parse).ToArray();
        var goal = new Vector2((game.Room.From.X + game.Room.To.X) / 2 + to[0] * (game.Room.To.X - game.Room.From.X) / 2, (game.Room.From.Y + game.Room.To.Y) / 2 + to[1] * (game.Room.To.Y - game.Room.From.Y) / 2);
        for (var i = 0; i < 1200; i++) { var d = goal - new Vector2(game.Carriage.X, game.Carriage.Z); if (i > 5 && d.Length() < 0.006f) break; game.Step(new(Vector2.Clamp(new(d.X * 20, -d.Y * 20), new(-1), new(1)), false)); }
        if (Key("drop", 0) > 0) game.Step(new(default, true));
    }
    // again=1: as soon as there is something to let go, in Takoyaki Drop, it does.
    for (var i = 0; i < Key("t", 0) * 120; i++) game.Step(new(default, Key("again", 0) > 0 && game.Stage == CraneStage.Aiming && game.Since > 0.3f));
    var aspect = size[0] / (float)size[1];
    var lens = keys.ContainsKey("way") ? float.Lerp(CraneCamera.Lens, CraneCamera.HomeLens(aspect), Key("way", 0)) : CraneCamera.Lens;
    var (eye, look) = row ? CraneCamera.Row(stand) : CraneCamera.Play(stand, Key("side", 0), Key("near", 0));
    if (Key("zoom", 1) is > 1 and var zoom) { look += new Vector3(Key("x", 0), Key("y", 0), 0); eye = look + (eye - look) / zoom; }
    if (keys.ContainsKey("way")) { var h = CraneCamera.Home(3); (eye, look) = (Vector3.Lerp(eye, h.Eye, Key("way", 0)), Vector3.Lerp(look, h.To, Key("way", 0))); }
    var (right, up, ahead) = CraneWords.Axes(eye, look);
    var view = CraneWords.View(eye, look, lens, aspect);
    CraneFrameValues Frame(CraneStand s)
    {
        var f = s.Frame(view, eye, right * lens * aspect, up * lens, ahead, 3 + Key("t", 0), Key("ring", 0), 1, 0, 12);
        unsafe { foreach (var o in stands) { var g = CraneShape.Lin(o.Look.A); (f.RoomAt[o.Number * 4], f.RoomAt[o.Number * 4 + 3]) = (o.X, o.Wide / 2); (f.RoomGlow[o.Number * 4], f.RoomGlow[o.Number * 4 + 1], f.RoomGlow[o.Number * 4 + 2]) = (g.X, g.Y, g.Z); } }
        return f;
    }
    double took = 0;
    var cpu = Stopwatch.StartNew();
    for (var again = 0; again < 8; again++)
    {
        painter.Fit(1);
        painter.Begin(Frame(stand), room: new(3 + Key("t", 0), Key("soft", 0)));
        foreach (var s in stands.OrderByDescending(s => Math.Abs(s.X - stand.X))) { s.Gather(0, default, false, 0.1f); painter.Machine(Frame(s), s.Inside, s.Outside, Key("lose", 0) > 0 ? 0 : s == stand ? 12 : 6); }
        painter.End([], 1, lid: Key("lid", 0), time: 3 + Key("t", 0));
        painter.Photo();
        took = painter.Took;
    }
    Save(painter.Photo(), $"{number++:00}-{shot.Replace(':', '-').Replace(',', '_')}.png");
    Console.WriteLine($"{shot}: {took:0.00} ms on the card, {cpu.Elapsed.TotalMilliseconds / 8:0.0} ms all, {stand.Inside.Blocks.Count + stand.Outside.Blocks.Count} blocks, {game.Stage}");
}

// The machines as the home page has them: what they cover, their light with the bulbs dark, and the bulbs at three moments.
void Home()
{
    var kinds = CraneLook.All.Take(4).Index().ToList();
    var stands = kinds.Select(l => new CraneStand(CraneGame.Of(l.Item.Kind, toys, false, CraneCamera.HomeSeed + l.Index), l.Index * CraneCamera.Apart, l.Index) { CoverOf = p => toys.IndexOf(p), ToneOf = _ => new(0.03f), Rich = true }).ToList();
    foreach (var s in stands) for (var i = 0; i < 360; i++) s.Game.Step(default);
    var (w, h, aspect) = (size[0], size[1], size[0] / (float)size[1]);
    var (eye, look) = CraneCamera.Home(null);
    var (right, up, ahead) = CraneWords.Axes(eye, look);
    var view = CraneWords.View(eye, look, CraneCamera.HomeWhole, aspect);
    byte[] Drawn(float time, bool machines)
    {
        CraneFrameValues Frame(CraneStand s)
        {
            var f = s.Frame(view, eye, right * CraneCamera.HomeWhole * aspect, up * CraneCamera.HomeWhole, ahead, time, 0, s.Number == 0 ? 1 : 0.85f, 0, 14);
            if (machines) unsafe { foreach (var l in CraneLook.All.Index()) { var g = CraneShape.Lin(l.Item.A); (f.RoomAt[l.Index * 4], f.RoomAt[l.Index * 4 + 3]) = (l.Index * CraneCamera.Apart, stands[Math.Min(l.Index, stands.Count - 1)].Wide / 2); (f.RoomGlow[l.Index * 4], f.RoomGlow[l.Index * 4 + 1], f.RoomGlow[l.Index * 4 + 2]) = (g.X, g.Y, g.Z); } }
            return f;
        }
        for (var again = 0; again < 2; again++)
        {
            painter.Fit(1);
            painter.Begin(Frame(stands[0]), room: new(100));
            if (machines) foreach (var s in stands.AsEnumerable().Reverse()) { s.Gather(0, default, false, 0.1f); painter.Machine(Frame(s), s.Inside, s.Outside, s.Number == 0 ? 14 : 4); }
            painter.End([], 1);
            painter.Photo();
        }
        return painter.Photo().Pixels;
    }
    var bare = Drawn(CraneCamera.HomeMoment, false);
    var all = Enumerable.Range(0, 3).Select(k => Drawn(CraneCamera.HomeMoment + k * CraneCamera.BulbRound / 3, true)).ToArray();
    var covered = painter.Covered();
    var (light, shape, chase) = (new byte[w * h * 4], new byte[w * h * 4], new byte[w * h * 4]);
    for (var i = 0; i < w * h; i++)
    {
        float Of(int k, int c) => Math.Max(0, all[k][i * 4 + c] - bare[i * 4 + c] * (1 - covered[i]));
        for (var c = 0; c < 3; c++)
        {
            light[i * 4 + c] = (byte)Math.Min(255, MathF.Round(Math.Min(Of(0, c), Math.Min(Of(1, c), Of(2, c)))));
            shape[i * 4 + c] = (byte)MathF.Round(covered[i] * 255);
        }
        // Blue comes first in a picture, and the first moment is its red.
        for (var k = 0; k < 3; k++) { var more = Of(k, 1) - light[i * 4 + 1]; chase[i * 4 + 2 - k] = (byte)Math.Clamp(more < 3 ? 0 : more / 0.88f, 0, 255); }
    }
    foreach (var (name, dots, fine) in new[] { ("cranes", light, 93), ("shape", shape, 90), ("chase", chase, 88) })
    {
        var file = Path.Combine(folder, $"arcade-{name}.jpg");
        using (var f = File.Create(file)) new JpegBitmapEncoder { QualityLevel = fine, Frames = { BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, dots, w * 4)) } }.Save(f);
        Console.WriteLine($"arcade-{name}.jpg {new FileInfo(file).Length / 1024} KB");
    }
}
