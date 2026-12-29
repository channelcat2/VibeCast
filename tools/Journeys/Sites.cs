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
        BEFORE
        const v = document.querySelector('video'), all = { at: 0, since: performance.now() + LOGO, rate: 1, paused: false };
        const now = () => all.paused ? all.at : all.at + Math.max(0, performance.now() - all.since) / 1000 * all.rate;
        const stand = () => { all.at = now(); all.since = Math.max(all.since, performance.now()); };
        const has = (name, get, set) => Object.defineProperty(v, name, { configurable: true, get, set }), to = t => { stand(); all.at = t; };
        has('currentTime', now, to); has('duration', () => 3600); has('readyState', () => 4); has('seeking', () => false); has('ended', () => false); has('paused', () => all.paused);
        has('playbackRate', () => all.rate, r => { stand(); all.rate = r; });
        v.play = async () => { stand(); all.paused = false; }; v.pause = () => { stand(); all.paused = true; };
        const texts = [{ trackId: 'off', isNoneTrack: true, displayName: 'Off' }, { trackId: 'ja', bcp47: 'ja', displayName: 'Japanese', rawTrackType: 'SUBTITLES' }, { trackId: 'en', bcp47: 'en', displayName: 'English', rawTrackType: 'CLOSEDCAPTIONS' }], files = [];
        window.chosen = ['off'];
        const player = { getMovieId: () => 81000001, getAudioTrack: () => ({ bcp47: 'en-US' }), getTimedTextTrackList: () => texts, getTimedTextTrack: () => texts.find(t => t.trackId === chosen.at(-1)),
          setTimedTextTrack: async t => { chosen.push(t.trackId); if (t.bcp47) setTimeout(() => files.push({ type: 'timedtext', trackId: t.trackId, urls: [{ url: `https://ipv4-c001.oca.nflxvideo.net/?subs=${t.trackId}` }] }), 200); }, getCurrentTime: () => now() * 1000, getDuration: () => 3600000, seek: ms => to(ms / 1000), isPaused: () => all.paused, play: () => v.play(), pause: () => v.pause() };
        window.netflix = { appContext: { state: { playerApp: { getState: () => ({ videoPlayer: { cadmiumPlayerRepository: { playersById: { 'watch-1': { deep: { er: files } } } } } }), getAPI: () => ({ videoPlayer: { getAllPlayerSessionIds: () => ['watch-1'], getVideoPlayerBySessionId: () => player } }) } } } };
        </script>
        """;

    /// <summary>A film of YouTube that really runs, and a player that goes on to another within the page. One whose id begins with "s" takes only eight seconds.</summary>
    private const string Tube = """
        <!DOCTYPE html><html><head><title>A video - YouTube</title><script>window.ytcfg = { get: k => ({ LOGGED_IN: false, INNERTUBE_CONTEXT: { client: { clientName: 'WEB' } } })[k] };</script></head>
        <body style="margin:0;background:#234"><ytd-app><div id="movie_player" class="html5-video-player ytp-fullscreen" style="position:fixed;inset:0"><div class="html5-video-container"><video class="html5-main-video" style="position:fixed;inset:0;width:100%;height:100%"></video></div></div></ytd-app>
        <script>
        const v = document.querySelector('video'), all = { id: '', at: 0, since: 0, paused: false, over: false };
        const length = () => all.id[0] === 's' ? 8 : 600, says = what => v.dispatchEvent(new Event(what, { bubbles: true }));
        const now = () => all.paused || all.over ? all.at : Math.min(length(), all.at + (performance.now() - all.since) / 1000), to = t => { all.at = t; all.since = performance.now(); all.over = false; };
        const open = () => { const u = new URLSearchParams(location.search); all.id = u.get('v'); all.paused = false; to(parseInt(u.get('t')) || 0); setTimeout(() => says('playing')); };
        open();
        setInterval(() => { if (all.over || all.paused) return; if (now() < length()) says('timeupdate'); else { all.at = length(); all.over = true; says('ended'); } }, 250);
        const has = (name, get, set) => Object.defineProperty(v, name, { configurable: true, get, set });
        has('currentTime', now, t => { to(t); says('seeked'); }); has('duration', length); has('readyState', () => 4); has('seeking', () => false); has('ended', () => all.over); has('paused', () => all.paused || all.over);
        v.play = async () => { if (all.over) to(0); if (all.paused) { all.paused = false; all.since = performance.now(); says('play'); } }; v.pause = () => { if (!all.paused) { all.at = now(); all.paused = true; says('pause'); } };
        const about = () => ({ videoId: all.id, title: 'Video ' + all.id, author: 'Sample', lengthSeconds: String(length()) });
        Object.assign(document.querySelector('#movie_player'), {
          getProgressState: () => ({ current: now(), duration: length(), loaded: length(), seekableStart: 0, seekableEnd: length(), allowSeeking: true }), getVideoData: () => ({ video_id: all.id, title: about().title, author: 'Sample', isLive: false }),
          getPlayerResponse: () => ({ videoDetails: about() }), getPlayerState: () => all.over ? 0 : all.paused ? 2 : 1, getOption: () => null, isSubtitlesOn: () => false, getCurrentTime: now, getDuration: length,
          seekTo: t => { v.currentTime = t; }, playVideo: () => v.play(), pauseVideo: () => v.pause() });
        document.querySelector('ytd-app').fire = (what, { endpoint }) => { history.pushState(null, '', endpoint.commandMetadata.webCommandMetadata.url); if (location.pathname === '/watch') open(); else v.pause(); setTimeout(() => dispatchEvent(new Event('yt-navigate-finish')), 50); };
        </script></body></html>
        """;

    /// <summary>
    /// The same film at other services, whose players were told where its subtitles are. None of them is on. The next episode is asked about too, and a trailer came before. At Prime Video that is all there is for a while.
    /// </summary>
    private static readonly Dictionary<string, (string Path, string Tag, string Asks)> Films = new()
    {
        ["hulu"] = ("/watch/", "div", "fetch('https://play.hulu.com/v6/playlist', { method: 'POST', body: '{}' })"),
        ["prime"] = ("/detail/", "div id=dv-web-player", "fetch('https://atv-ps.primevideo.com/cdp/catalog/GetVodPlaybackResources?titleId=trailer', { method: 'POST', body: '{}' }).then(() => setTimeout(() => fetch('https://atv-ps.primevideo.com/cdp/catalog/GetVodPlaybackResources?titleId=film', { method: 'POST', body: '{}' }), 2500))"),
        ["max"] = ("/video/watch/", "div", "fetch('https://cdn.hbomaxcdn.com/film/all.mpd')"),
        ["disney"] = ("/play/", "disney-web-player", "fetch('https://cdn.dssedge.com/film/all.m3u8')"),
    };

    /// <summary>What is said in the film: a line every 100 seconds.</summary>
    private static string Vtt(int from, int to, string words, string map = "") =>
        $"WEBVTT\n{map}\n" + string.Concat(Enumerable.Range(0, 36).Select(i => i * 100 + 2).Where(s => s >= from && s < to).Select(s => $"{TimeSpan.FromSeconds(s):hh\\:mm\\:ss}.000 --> {TimeSpan.FromSeconds(s + 3):hh\\:mm\\:ss}.000\n{words} {s}\n\n"));

    private static (string Type, string Text)? Subtitles(string url) => url switch
    {
        _ when url.Contains("hulu.com/v6/playlist") => ("application/json", """{"content_eab_id":"EAB::film","transcripts_urls":{"webvtt":{"es":"https://assets.huluim.com/subs/es.vtt","en":"https://assets.huluim.com/subs/en.vtt"}}}"""),
        _ when url.Contains("titleId=trailer") => ("application/json", """{"timedTextUrls":{"result":{"subtitleUrls":[{"languageCode":"en-us","displayName":"English","type":"subtitle","url":"https://m.media-amazon.com/subs/trailer.ttml2"}]}}}"""),
        _ when url.Contains("titleId=film") => ("application/json", """{"timedTextUrls":{"result":{"subtitleUrls":[{"languageCode":"de-de","displayName":"Deutsch","type":"subtitle","url":"https://m.media-amazon.com/subs/de.vtt"},{"languageCode":"en-us","displayName":"English [CC]","type":"sdh","url":"https://m.media-amazon.com/subs/en.vtt"}]}}}"""),
        _ when url.EndsWith("/all.mpd") => ("application/dash+xml", """
            <MPD xmlns="urn:mpeg:dash:schema:mpd:2011" mediaPresentationDuration="PT1H"><Period id="0"><AdaptationSet contentType="video" mimeType="video/mp4"><Representation id="v1"/></AdaptationSet>
            <AdaptationSet contentType="text" mimeType="text/vtt" lang="en-US"><Role value="forced-subtitle"/><Representation id="f"><BaseURL>subs/forced.vtt</BaseURL></Representation></AdaptationSet>
            <AdaptationSet contentType="text" mimeType="text/vtt" lang="en-US"><Role value="caption"/><SegmentTemplate media="subs/$RepresentationID$/$Number$.vtt" startNumber="1" timescale="1000"><SegmentTimeline><S t="0" d="1800000" r="1"/></SegmentTimeline></SegmentTemplate><Representation id="t1"/></AdaptationSet></Period></MPD>
            """),
        _ when url.EndsWith("/all.m3u8") => ("application/vnd.apple.mpegurl", "#EXTM3U\n#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"s\",NAME=\"English\",LANGUAGE=\"en\",FORCED=YES,URI=\"forced.m3u8\"\n#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"s\",NAME=\"English [CC]\",LANGUAGE=\"en\",FORCED=NO,URI=\"en.m3u8\"\n#EXT-X-STREAM-INF:BANDWIDTH=1,SUBTITLES=\"s\"\nv.m3u8\n"),
        _ when url.EndsWith("/en.m3u8") => ("application/vnd.apple.mpegurl", "#EXTM3U\n#EXTINF:1800,\nsubs/t1/1.vtt\n#EXTINF:1800,\nsubs/t1/2.vtt\n#EXT-X-ENDLIST\n"),
        _ when url.EndsWith("/subs/t1/1.vtt") => ("text/vtt", Vtt(0, 1800, "Line", "X-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000\n")),
        _ when url.EndsWith("/subs/t1/2.vtt") => ("text/vtt", Vtt(1800, 3600, "Line", "X-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000\n")),
        _ when url.EndsWith("/subs/en.vtt") => ("text/vtt", Vtt(0, 3600, "Line")),
        _ when url.EndsWith("/subs/trailer.ttml2") => ("text/vtt", Vtt(0, 320, "Trailer")),
        _ when url.Contains("?subs=en") => ("application/octet-stream", "<?xml version=\"1.0\"?><tt xmlns=\"http://www.w3.org/ns/ttml\" xmlns:ttp=\"http://www.w3.org/ns/ttml#parameter\" ttp:tickRate=\"10000000\"><body><div>"
            + string.Concat(Enumerable.Range(0, 36).Select(i => i * 100L + 2).Select(s => $"<p begin=\"{s * 10000000}t\" end=\"{(s + 3) * 10000000}t\">Line {s}</p>")) + "</div></body></tt>"),
        _ => null,
    };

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
        if (Subtitles(url) is { } known1) await Send(known1.Type, Encoding.UTF8.GetBytes(known1.Text));
        else if (kind == "document" && app is not null && Films.TryGetValue(app, out var film) && asked.Path.Value!.Contains(film.Path))
            await Send("text/html; charset=utf-8", Encoding.UTF8.GetBytes(Watch.Replace("LOGO", "0").Replace("div class=watch-video", film.Tag).Replace("</video></div>", $"</video></{film.Tag.Split(' ')[0]}>").Replace("BEFORE", film.Asks + ";")
                .Replace("</script>", "const d = document.querySelector('disney-web-player'); if (d) d.mediaPlayer = { timeline: { get info() { return { playheadPositionMs: now() * 1000, hasEnd: true, programDurationMs: 3600000 }; } } };</script>")));
        else if (kind == "document" && app == "youtube" && asked.Path == "/watch") await Send("text/html; charset=utf-8", Encoding.UTF8.GetBytes(Tube));
        else if (kind == "document" && app == "netflix" && url.Contains("/watch/")) await Send("text/html; charset=utf-8", Encoding.UTF8.GetBytes(Watch.Replace("BEFORE", "").Replace("LOGO", c.Connection.LocalPort == _guest ? "6000" : "0")));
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
