// Usage: DemoServer <folder made by make_demo_media.py> [port]
using VibeCast.Tests;

var folder = Path.GetFullPath(args[0]);
var port = args.Length > 1 ? int.Parse(args[1]) : 32499;
using var server = new FakePlex(port, media: Path.Combine(folder, "film.mkv"), image: request =>
{
    // "/library/metadata/17/thumb/1|420|630"
    var p = request.Split('|');
    var id = int.Parse(p[0].Split('/')[3]);
    return File.ReadAllBytes(Path.Combine(folder, $"{(int.Parse(p[1]) > int.Parse(p[2]) ? "wide" : "poster")}{id % 12}.jpg"));
});
Console.WriteLine($"Stand-in Plex server on {server.Url}");
var seen = 0;
while (true)
{
    await Task.Delay(200);
    foreach (var r in server.Requests.Skip(seen).Where(r => !r.Contains("/photo/"))) Console.WriteLine(r);
    seen = server.Requests.Count;
}
