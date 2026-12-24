using System.IO.Compression;
using System.Text.Json;

namespace VibeCast.Server;

/// <summary>
/// Keeps the server at the version of the released VibeCasts, which update themselves too. A new one is put beside this one as "next", and
/// the program ends. What started it, see start.sh, then starts the new one. As a Windows service it is a single file, which takes the place of this one.
/// </summary>
internal sealed class Updater(string folder, string releases, Func<bool> quiet, Action end)
{
    public const string Releases = "https://api.github.com/repos/channelcat2/VibeCast/releases/latest", Folder = "VibeCast.Server.zip", Single = "VibeCastServer-win-Setup.exe";
    /// <summary>The file this runs from, when it is the one from Setup.</summary>
    public string? Program { get; init; }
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
            if (Program is not null) Swap(Program);
            Console.WriteLine("A new version is ready. Starting it.");
            end();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"Could not put in the update: {e.Message}"); }
    }

    /// <summary>Brings the newest release here, if it is newer. True when it is ready.</summary>
    internal async Task<bool> Fetch(CancellationToken ct)
    {
        using var about = JsonDocument.Parse(await _http.GetStringAsync(releases, ct));
        if (!Version.TryParse(about.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v) || new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0) <= Now) return false;
        var asset = about.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == (Program is null ? Folder : Single));
        if (asset.ValueKind != JsonValueKind.Object) return false;
        var (part, next) = (Path.Combine(folder, "next.part"), Path.Combine(folder, "next"));
        var (from_, sum) = (asset.GetProperty("browser_download_url").GetString()!, asset.TryGetProperty("digest", out var d) ? d.GetString() : null);
        if (Program is not null)
        {
            await Get(from_, sum, part + ".exe", ct);
            File.Move(part + ".exe", next + ".exe", true);
            Console.WriteLine($"Version {v} is here.");
            return true;
        }
        if (Directory.Exists(part)) Directory.Delete(part, true);
        var zip = part + ".zip";
        await Get(from_, sum, zip, ct);
        ZipFile.ExtractToDirectory(zip, part);
        File.Delete(zip);
        if (!File.Exists(Path.Combine(part, "VibeCast.Server.dll"))) throw new InvalidDataException("The download holds no server");
        if (Directory.Exists(next)) Directory.Delete(next, true);
        Directory.Move(part, next);
        Console.WriteLine($"Version {v} is here.");
        return true;
    }

    /// <summary>Windows lets nobody write into a program that runs, but it can be moved away.</summary>
    internal void Swap(string now)
    {
        File.Move(now, now + ".old", true);
        try { File.Move(Path.Combine(folder, "next.exe"), now); }
        catch { File.Move(now + ".old", now); throw; }
    }

    /// <param name="sum">What GitHub says its checksum is, such as "sha256:0a1b".</param>
    private async Task Get(string url, string? sum, string file, CancellationToken ct)
    {
        await using (var to = File.Create(file)) await using (var from = await _http.GetStreamAsync(url, ct)) await from.CopyToAsync(to, ct);
        await using var got = File.OpenRead(file);
        if (sum is not null && !sum.Equals("sha256:" + Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(got, ct)), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download is damaged");
    }
}
