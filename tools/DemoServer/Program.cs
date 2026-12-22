// Usage: DemoServer <folder made by make_demo_media.py or site/art.py> [port]
using System.Text.Json;
using VibeCast.Tests;

var folder = Path.GetFullPath(args[0]);
var port = args.Length > 1 ? int.Parse(args[1]) : 32499;
var named = Path.Combine(folder, "films.json"); // Only site/art.py makes it. Those pictures have titles on them.
var films = File.Exists(named) ? JsonSerializer.Deserialize<Film[]>(File.ReadAllText(named), JsonSerializerOptions.Web) : null;
using var server = new FakePlex(port, films: films, media: Path.Combine(folder, "film.mkv"), image: request =>
{
    // "/library/metadata/17/thumb/1|420|630"
    var p = request.Split('|');
    var id = int.Parse(p[0].Split('/')[3]);
    return File.ReadAllBytes(Path.Combine(folder, $"{(int.Parse(p[1]) > int.Parse(p[2]) ? "wide" : "poster")}{(films is null ? id % 12 : id >= 5000 ? films.Length - 1 : id % films.Length)}.jpg"));
});
Console.WriteLine($"Stand-in Plex server on {server.Url}");
var seen = 0;
while (true)
{
    await Task.Delay(200);
    foreach (var r in server.Requests.Skip(seen).Where(r => !r.Contains("/photo/"))) Console.WriteLine(r);
    seen = server.Requests.Count;
}
