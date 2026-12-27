using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

/// <summary>
/// Stands in for the whole internet: every site that a browser of the app asks for ends up here, and gets the invented pages of the tests.
/// Nothing ever reaches a real service.
/// </summary>
internal sealed class Sites(string pages) : IAsyncDisposable
{
    private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    /// <summary>The app, and a part of the name of its site.</summary>
    public static readonly (string App, string Site)[] All = [("youtube", "youtube.com"), ("netflix", "netflix.com"), ("crunchyroll", "crunchyroll.com"), ("twitch", "twitch.tv"), ("disney", "disneyplus.com"), ("hulu", "hulu.com"),
        ("max", "hbomax.com"), ("prime", "primevideo.com"), ("appletv", "tv.apple.com"), ("instagram", "instagram.com")];
    private WebApplication? _app;
    private readonly Dictionary<string, (string Html, JsonElement[] Answers)> _pages = All.ToDictionary(a => a.App, a => (File.ReadAllText(Path.Combine(pages, a.App + ".html")),
        Path.Combine(pages, a.App + ".json") is var f && File.Exists(f) ? JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(f))! : []));

    /// <summary>What the browser of a copy has to be told, so that it asks nobody else.</summary>
    public string Browser { get; private set; } = "";
    /// <summary>The same for the guest of a party. What it plays has a logo of six seconds before it.</summary>
    public string Guest { get; private set; } = "";
    private int _guest;

    /// <summary>A film of Netflix that only has a clock. During a logo the player says that it runs, and its place stands still.</summary>
    private const string Watch = """
        <!DOCTYPE html><title>Sample</title><body style="background: #123"><div class=watch-video><video style="position: fixed; inset: 0; width: 100vw; height: 100vh"></video></div><script>
        const v = document.querySelector('video'), all = { at: 0, since: performance.now() + LOGO, rate: 1, paused: false };
        const now = () => all.paused ? all.at : all.at + Math.max(0, performance.now() - all.since) / 1000 * all.rate;
        const stand = () => { all.at = now(); all.since = Math.max(all.since, performance.now()); };
        const has = (name, get, set) => Object.defineProperty(v, name, { configurable: true, get, set }), to = t => { stand(); all.at = t; };
        has('currentTime', now, to); has('duration', () => 3600); has('readyState', () => 4); has('seeking', () => false); has('ended', () => false); has('paused', () => all.paused);
        has('playbackRate', () => all.rate, r => { stand(); all.rate = r; });
        v.play = async () => { stand(); all.paused = false; }; v.pause = () => { stand(); all.paused = true; };
        const player = { getCurrentTime: () => now() * 1000, getDuration: () => 3600000, seek: ms => to(ms / 1000), isPaused: () => all.paused, play: () => v.play(), pause: () => v.pause() };
        window.netflix = { appContext: { state: { playerApp: { getAPI: () => ({ videoPlayer: { getAllPlayerSessionIds: () => ['watch-1'], getVideoPlayerBySessionId: () => player } }) } } } };
        </script>
        """;

    public async Task Start()
    {
        using var key = RSA.Create(2048);
        var name = new CertificateRequest("CN=stand-in", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var made = name.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(2));
        var own = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
        var b = WebApplication.CreateSlimBuilder();
        b.Logging.ClearProviders();
        b.WebHost.ConfigureKestrel(k => { for (var i = 0; i < 2; i++) k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(own)); });
        _app = b.Build();
        _app.Run(Answer);
        await _app.StartAsync();
        var ports = _app.Urls.Select(u => new Uri(u).Port).ToArray();
        _guest = ports[1];
        (Browser, Guest) = (To(ports[0]), To(ports[1]));
        static string To(int port) => $"--host-resolver-rules=\"MAP * 127.0.0.1:{port}\" --ignore-certificate-errors";
    }

    private async Task Answer(HttpContext c)
    {
        var (asked, answer) = (c.Request, c.Response);
        answer.Headers.AccessControlAllowOrigin = asked.Headers.Origin.FirstOrDefault() ?? "*";
        answer.Headers.AccessControlAllowHeaders = asked.Headers["Access-Control-Request-Headers"].FirstOrDefault() ?? "*";
        answer.Headers.AccessControlAllowCredentials = "true";
        if (asked.Method == "OPTIONS") { answer.StatusCode = 204; return; }
        var url = $"https://{asked.Host}{asked.Path}{asked.QueryString}";
        var sent = asked.ContentLength > 0 ? await new StreamReader(asked.Body).ReadToEndAsync() : "";
        // A picture or a call to another address of a service belongs to the page that asked for it.
        var from = $"{asked.Host} {asked.Headers.Origin} {asked.Headers.Referer}";
        var app = All.FirstOrDefault(a => from.Contains(a.Site)).App;
        var kind = asked.Headers["Sec-Fetch-Dest"].FirstOrDefault();
        if (kind == "document" && app == "netflix" && url.Contains("/watch/")) await Send("text/html; charset=utf-8", Encoding.UTF8.GetBytes(Watch.Replace("LOGO", c.Connection.LocalPort == _guest ? "6000" : "0")));
        else if (app is not null && _pages[app].Answers.FirstOrDefault(a => url.Contains(a.GetProperty("url").GetString()!) && (!a.TryGetProperty("body", out var body) || sent.Contains(body.GetString()!))) is { ValueKind: JsonValueKind.Object } known)
        {
            if (known.TryGetProperty("text", out var text)) await Send(known.GetProperty("type").GetString()!, Encoding.UTF8.GetBytes(text.GetString()!));
            else await Send("application/json", Encoding.UTF8.GetBytes(known.GetProperty("answer").GetRawText()));
        }
        else if (kind == "document" && app is not null) await Send("text/html; charset=utf-8", Encoding.UTF8.GetBytes(_pages[app].Html));
        else if (kind == "image") await Send("image/png", Dot);
        else answer.StatusCode = 404;

        async Task Send(string type, byte[] what) { answer.ContentType = type; await answer.Body.WriteAsync(what); }
    }

    public async ValueTask DisposeAsync() { if (_app is not null) await _app.DisposeAsync(); }
}
