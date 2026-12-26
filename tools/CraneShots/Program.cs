// Draws crane machines into pictures: CraneShots <folder> <machine>[:key=value...] ... at 1280x720, or SIZE=2560x1440.
// Keys: go=x,z (steers there first, in parts of the way) drop=1 (and drops the claw) t=seconds (that go by afterwards) side=1 (from the left) row=1 (all machines, before this one) cards=1 (prizes have pictures) films=1 (films in their cases) near=0..1 zoom=2 (closer) x= y= (where to, with zoom) lose=1 (no fur)
// CraneShots <folder> toys draws the portraits of the toys.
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
        .Select(l => new CraneStand(CraneGame.Of(l.Item.Kind, prizes, pictured, 5), l.Index * CraneCamera.Apart, l.Index) { CoverOf = p => prizes.IndexOf(p) + (filmed ? 37 : pictured ? 13 : 0), ToneOf = p => films.IndexOf(p) is >= 0 and var n ? tones[n] : new(0.03f) }).ToList();
    var stand = stands.First(s => s.Game.Kind == kind);
    var game = stand.Game;
    if (keys.TryGetValue("go", out var go))
    {
        var to = go.Split(',').Select(float.Parse).ToArray();
        var goal = new Vector2((game.Room.From.X + game.Room.To.X) / 2 + to[0] * (game.Room.To.X - game.Room.From.X) / 2, (game.Room.From.Y + game.Room.To.Y) / 2 + to[1] * (game.Room.To.Y - game.Room.From.Y) / 2);
        for (var i = 0; i < 1200; i++) { var d = goal - new Vector2(game.Carriage.X, game.Carriage.Z); if (i > 5 && d.Length() < 0.006f) break; game.Step(new(Vector2.Clamp(new(d.X * 20, -d.Y * 20), new(-1), new(1)), false)); }
        if (Key("drop", 0) > 0) game.Step(new(default, true));
    }
    for (var i = 0; i < Key("t", 0) * 120; i++) game.Step(default);
    var aspect = size[0] / (float)size[1];
    var (eye, look) = row ? CraneCamera.Row(stand.X, stand.Wide) : CraneCamera.Play(stand, Key("side", 0), Key("near", 0));
    if (Key("zoom", 1) is > 1 and var zoom) { look += new Vector3(Key("x", 0), Key("y", 0), 0); eye = look + (eye - look) / zoom; }
    var (right, up, ahead) = CraneWords.Axes(eye, look);
    var view = CraneWords.View(eye, look, CraneCamera.Lens, aspect);
    CraneFrameValues Frame(CraneStand s)
    {
        var f = s.Frame(view, eye, right * CraneCamera.Lens * aspect, up * CraneCamera.Lens, ahead, 3 + Key("t", 0), s == stand && game.Stage is CraneStage.Steering or CraneStage.Dropping ? 1 : 0, 1, 0, 12);
        unsafe { foreach (var o in stands) { var g = CraneShape.Lin(o.Look.A); (f.RoomAt[o.Number * 4], f.RoomAt[o.Number * 4 + 3]) = (o.X, o.Wide / 2); (f.RoomGlow[o.Number * 4], f.RoomGlow[o.Number * 4 + 1], f.RoomGlow[o.Number * 4 + 2]) = (g.X, g.Y, g.Z); } }
        return f;
    }
    double took = 0;
    var cpu = Stopwatch.StartNew();
    for (var again = 0; again < 8; again++)
    {
        painter.Fit(1);
        painter.Begin(Frame(stand));
        foreach (var s in stands.OrderByDescending(s => Math.Abs(s.X - stand.X))) { s.Gather(0, default, false, 0.1f); painter.Machine(Frame(s), s.Inside, s.Outside, Key("lose", 0) > 0 ? 0 : s == stand ? 12 : 6); }
        painter.End([], 1);
        painter.Photo();
        took = painter.Took;
    }
    Save(painter.Photo(), $"{number++:00}-{shot.Replace(':', '-').Replace(',', '_')}.png");
    Console.WriteLine($"{shot}: {took:0.00} ms on the card, {cpu.Elapsed.TotalMilliseconds / 8:0.0} ms all, {stand.Inside.Blocks.Count + stand.Outside.Blocks.Count} blocks, {game.Stage}");
}
