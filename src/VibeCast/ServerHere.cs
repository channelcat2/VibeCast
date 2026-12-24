using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Puts a VibeCast server on this PC, by the same installer that people can download, see Setup.cs in VibeCast.Server. It gets a setup code that is
/// made here, so that VibeCast becomes the owner without anybody typing one. From then on the server is a program of its own, which stays without VibeCast.
/// </summary>
internal static class ServerHere
{
    private const string Releases = "https://api.github.com/repos/channelcat2/VibeCast/releases/latest", File_ = "VibeCastServer-win-Setup.exe";
    public const string Address = "127.0.0.1";
    private const int PortTaken = 2; // Setup.PortTaken of the server.

    public static bool Installed { get { using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\VibeCastServer"); return key is not null; } }

    /// <param name="step">What it does now, and how much of the download is here.</param>
    /// <returns>The setup code, or what went wrong.</returns>
    public static async Task<(string? Code, string? Wrong)> Install(Action<string, double?> step, CancellationToken stop)
    {
#if DEBUG
        // A copy that is only tried never installs anything. It takes the server of VIBECAST_LINK, with the code from this file.
        for (var i = 0; i < 20; i++) { step("Downloading…", i / 20.0); await Task.Delay(100, stop); }
        step("Installing…", null);
        await Task.Delay(1500, stop);
        return Environment.GetEnvironmentVariable("VIBECAST_SETUP_CODE") is { } from && File.Exists(from) ? (File.ReadAllText(from).Trim().Replace(" ", ""), null) : (null, "This is a Debug build, which installs nothing.");
#else
        var folder = Directory.CreateTempSubdirectory("VibeCast server ").FullName;
        try
        {
            step("Downloading…", 0);
            var file = Path.Combine(folder, File_);
            if (await Fetch(file, share => step("Downloading…", share), stop) is { } wrong) return (null, wrong);
            step("Installing… Windows asks for permission.", null);
            var code = ServerInvite.Make(null);
            using var p = Process.Start(new ProcessStartInfo(file, $"install --quiet --code {code}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (p is null) return (null, "Windows couldn't start the installer.");
            await p.WaitForExitAsync(CancellationToken.None);
            return p.ExitCode switch
            {
                0 => (code, null),
                PortTaken => (null, $"Another program on this PC already uses port {ServerClient.Port}. It may be a VibeCast server in Docker. Close it, then try again."),
                _ => (null, "The server couldn't be installed. Download it from channelcat2.github.io/VibeCast/server-install and open it to see why."),
            };
        }
        catch (Win32Exception e) { return (null, e.NativeErrorCode == 1223 ? "Administrator permission is required. Nothing was changed." : e.Message); }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or KeyNotFoundException or UnauthorizedAccessException || e is OperationCanceledException && !stop.IsCancellationRequested) { return (null, "Couldn't download the server. Check the internet connection, then try again."); }
        finally { try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
#endif
    }

    /// <summary>Only a file with the checksum that GitHub gives is ever started.</summary>
    internal static async Task<string?> Fetch(string file, Action<double> share, CancellationToken stop)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20), DefaultRequestHeaders = { { "User-Agent", "VibeCast" } } };
        using var about = JsonDocument.Parse(await http.GetStringAsync(Releases, stop));
        var asset = about.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == File_);
        if (asset.ValueKind != JsonValueKind.Object) return "The server for Windows isn't available for download right now. Try again in a few minutes.";
        using (var answer = await http.GetAsync(asset.GetProperty("browser_download_url").GetString(), HttpCompletionOption.ResponseHeadersRead, stop))
        {
            answer.EnsureSuccessStatusCode();
            var (whole, got, buffer) = (Math.Max(1, answer.Content.Headers.ContentLength ?? asset.GetProperty("size").GetInt64()), 0L, new byte[1 << 17]);
            await using var from = await answer.Content.ReadAsStreamAsync(stop);
            await using var to = File.Create(file);
            for (int n; (n = await from.ReadAsync(buffer, stop)) > 0; share(Math.Min(1, (double)got / whole))) { await to.WriteAsync(buffer.AsMemory(0, n), stop); got += n; }
        }
        await using var all = File.OpenRead(file);
        return "sha256:" + Convert.ToHexStringLower(await SHA256.HashDataAsync(all, stop)) == asset.GetProperty("digest").GetString() ? null : "The download was damaged. Try again.";
    }
}
