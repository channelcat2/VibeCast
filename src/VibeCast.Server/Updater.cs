using System.IO.Compression;
using System.Text.Json;

namespace VibeCast.Server;

/// <summary>
/// Keeps the server at the version of the released VibeCasts, which update themselves too. A new one is put beside this one as "next", and
/// the program ends. What started it, see server/start.sh in the download, then starts the new one.
/// </summary>
internal sealed class Updater(string folder, string releases, Func<bool> quiet, Action end)
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10), DefaultRequestHeaders = { { "User-Agent", "VibeCast-server" } } };
    public static Version Now { get; } = typeof(Updater).Assembly.GetName().Version ?? new();

    public async Task Run(CancellationToken stop)
    {
        try
        {
            for (var wait = TimeSpan.FromSeconds(20); ; wait = TimeSpan.FromHours(3))
            {
                await Task.Delay(wait, stop);
                try { if (await Fetch(stop)) break; }
                catch (Exception e) when (e is HttpRequestException or IOException or JsonException or InvalidDataException or KeyNotFoundException or UnauthorizedAccessException || e is OperationCanceledException && !stop.IsCancellationRequested)
                { Console.WriteLine($"Could not look for an update: {e.Message}"); }
            }
            while (!quiet()) await Task.Delay(TimeSpan.FromMinutes(1), stop); // Nobody is thrown out of what they are doing.
            Console.WriteLine("A new version is ready. Starting it.");
            end();
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Brings the newest release here, if it is newer. True when it is ready.</summary>
    internal async Task<bool> Fetch(CancellationToken ct)
    {
        using var about = JsonDocument.Parse(await _http.GetStringAsync(releases, ct));
        if (!Version.TryParse(about.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v) || new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0) <= Now) return false;
        var asset = about.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == "VibeCast.Server.zip");
        if (asset.ValueKind != JsonValueKind.Object) return false;
        var (part, next) = (Path.Combine(folder, "next.part"), Path.Combine(folder, "next"));
        if (Directory.Exists(part)) Directory.Delete(part, true);
        var zip = part + ".zip";
        await using (var to = File.Create(zip)) await using (var from = await _http.GetStreamAsync(asset.GetProperty("browser_download_url").GetString(), ct)) await from.CopyToAsync(to, ct);
        ZipFile.ExtractToDirectory(zip, part);
        File.Delete(zip);
        if (!File.Exists(Path.Combine(part, "VibeCast.Server.dll"))) throw new InvalidDataException("The download holds no server");
        if (Directory.Exists(next)) Directory.Delete(next, true);
        Directory.Move(part, next);
        Console.WriteLine($"Version {v} is here.");
        return true;
    }
}
