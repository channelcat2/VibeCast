// Usage: DemoServer <folder made by make_demo_media.py or site/art.py> [port] [what the server calls itself, for two different ones]
using System.Text.Json;
using VibeCast.Tests;

var folder = Path.GetFullPath(args[0]);
var port = args.Length > 1 ? int.Parse(args[1]) : 32499;
var named = Path.Combine(folder, "films.json"); // Only site/art.py makes it. Those pictures have titles on them.
var films = File.Exists(named) ? JsonSerializer.Deserialize<Film[]>(File.ReadAllText(named), JsonSerializerOptions.Web) : null;
using var server = new FakePlex(port, films: films, media: Path.Combine(folder, "film.mkv"), image: request =>
{
    // "/library/metadata/17/thumb/1|420|630"
    // "/library/metadata/17/clearLogo/1|900|260" is its lettering, and "/library/parts/2/indexes/sd/40000" a small picture of the film.
    if (request.Contains("/indexes/")) return Read("peek.jpg");
    var p = request.Split('|');
    var id = int.Parse(p[0].Split('/')[3]);
    if (p[0].Contains("/clearLogo/")) return films is null ? null : Read($"logo{(id >= 5000 ? films.Length - 1 : id % films.Length)}.png");
    return File.ReadAllBytes(Path.Combine(folder, $"{(int.Parse(p[1]) > int.Parse(p[2]) ? "wide" : "poster")}{(films is null ? id % 12 : id >= 5000 ? films.Length - 1 : id % films.Length)}.jpg"));
}) { MachineId = args.Length > 2 ? args[2] : "machine-1" };
byte[]? Read(string name) => Path.Combine(folder, name) is var file && File.Exists(file) ? File.ReadAllBytes(file) : null;
Console.WriteLine($"Stand-in Plex server on {server.Url}");
var seen = 0;
while (true)
{
    await Task.Delay(200);
    foreach (var r in server.Requests.Skip(seen).Where(r => !r.Contains("/photo/"))) Console.WriteLine(r);
    seen = server.Requests.Count;
}
