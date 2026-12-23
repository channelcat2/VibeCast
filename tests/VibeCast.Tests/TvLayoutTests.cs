using System.Diagnostics;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>
/// Opens every streaming app's page in the engine that VibeCast uses, with the scripts put together as the app does it, and looks whether the
/// TV layout really comes up. The pages in the folder Pages are invented: "x.html" is the page and "x.json" what its service answers.
/// Nothing is ever asked of the internet. A service that changes its own page is therefore not noticed here.
/// </summary>
public class TvLayoutTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    internal static string Source([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src", "VibeCast"));
    internal static string Read(string name) => File.ReadAllText(Path.Combine(Source(), name));

    /// <summary>Every app in the list of the app itself, so that a new one without a sample page fails here.</summary>
    public static TheoryData<string, string> Apps
    {
        get
        {
            var all = new TheoryData<string, string>();
            foreach (Match m in Regex.Matches(Read("WebApps.cs"), """^\s+new\("(\w+)", "[^"]+", "(https://[^"]+)",""", RegexOptions.Multiline)) all.Add(m.Groups[1].Value, m.Groups[2].Value);
            return all;
        }
    }

    [Fact]
    public void TheListOfAppsIsFound() => Assert.True(Apps.Count >= 9, $"Only {Apps.Count} apps were found in WebApps.cs.");

    [Theory, MemberData(nameof(Apps))]
    public async Task TheTvLayoutComesUp(string id, string home)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        // In the order of the app.
        await page.AddScript(Read("subtitles.js"));
        await page.AddScript("window.__vibecastSimple = true;\n" + TvLayout.Script(id, Read));
        await page.AddScript(Read("remote.js"));
        await page.Go(home);

        var now = await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2 && d.TryGetProperty("title", out var t) && t.GetString() == "Sample One", "the TV layout with its rows");
        Assert.Equal(0, now.GetProperty("at").GetInt32());
        // Not only there, but in front of the website, over the whole window.
        Assert.Equal("true", await page.Evaluate("[[300, 300], [innerWidth / 2, innerHeight / 2], [innerWidth - 60, innerHeight - 60]].every(([x, y]) => !!document.elementFromPoint(x, y)?.shadowRoot && document.elementFromPoint(x, y).matches(':popover-open'))"));

        // The remote moves through it.
        await page.Press("ArrowRight", 39);
        await page.Until(d => d.GetProperty("title").GetString() == "Sample Two", "the second title after Right");
        await page.Press("ArrowDown", 40);
        await page.Until(d => d.GetProperty("at").GetInt32() == 1, "the second row after Down");
        Assert.Empty(page.Errors);
    }

    /// <summary>What the scripts complain of reaches VibeCast's log, without the addresses in it.</summary>
    [Fact]
    public async Task TroubleIsTold()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("twitch", end.Token);
        await page.AddScript("window.told = []; (window.chrome ??= {}).webview = { postMessage: m => told.push(m), addEventListener() {} }; window.fetch = () => Promise.reject(new Error('No answer from https://gql.twitch.tv/secret?a=b today'));");
        await page.AddScript(TvLayout.Script("twitch", Read));
        await page.Go("https://www.twitch.tv/");
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.GetProperty("rows").GetArrayLength() == 1, "the layout without titles");
        var told = await page.Evaluate("told.filter(m => m.vibecast === 'trouble').map(m => m.what)");
        Assert.Contains("Error: No answer from (address) today", told);
        Assert.DoesNotContain("secret", told);
    }

    /// <summary>How many rows hold something. They are told as "Name:4".</summary>
    internal static int Filled(JsonElement d) => d.GetProperty("rows").EnumerateArray().Count(r => !r.GetString()!.EndsWith(":0", StringComparison.Ordinal));
}

/// <summary>The same for turning the TV layout off and on.</summary>
public class TvLayoutSwitchTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private static string Read(string name) => TvLayoutTests.Read(name);
    private static int Filled(JsonElement d) => TvLayoutTests.Filled(d);

    /// <summary>Turned off, the website stays. Turned on again, the layout comes back without loading the page anew.</summary>
    [Theory, MemberData(nameof(TvLayoutTests.Apps), MemberType = typeof(TvLayoutTests))]
    public async Task TheTvLayoutCanBeTurnedOffAndOn(string id, string home)
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open(id, end.Token);
        await page.AddScript("window.__vibecastSimple = false;\n" + TvLayout.Script(id, Read));
        await page.AddScript(Read("remote.js"));
        await page.Go(home);
        await page.Wait("document.readyState === 'complete' && window.__vibecastTv");
        await Task.Delay(1200, end.Token); // It looks once a second whether it should come back.
        Assert.Equal("false", await page.Evaluate("__vibecastTv.open || !!document.querySelector(':popover-open')"));
        await page.Evaluate("window.same = true; __vibecast.hint('Sample hint')");
        Assert.Equal("\"Sample hint\"", await page.Evaluate("document.querySelector('vibecast-hint:popover-open').shadowRoot.textContent"));
        await page.Evaluate("__vibecastTv.enable(true)");
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the TV layout after it was turned on");
        Assert.Equal("true", await page.Evaluate("window.same === true"));
    }
}

/// <summary>The same for what only Netflix does. In a class and an Edge of its own, so that it runs beside the others.</summary>
public class NetflixLayoutTests(HeadlessEdge edge) : IClassFixture<HeadlessEdge>
{
    private static string Read(string name) => TvLayoutTests.Read(name);
    private static int Filled(JsonElement d) => TvLayoutTests.Filled(d);

    /// <summary>Netflix asks who is watching each time it opens. The profile is picked, and the layout does not make way for the question.</summary>
    [Fact]
    public async Task NetflixGoesPastTheQuestionWhoIsWatching()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix-profiles", end.Token);
        await page.AddScript(TvLayout.Script("netflix", Read));
        await page.Go("https://www.netflix.com/browse");
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the TV layout in front of the question");
        await page.Wait("!document.querySelector('[data-uia=\"profile-gate-screen\"]')");
        Assert.Equal("[\"profile-selector+tile-SAMPLE\"]", await page.Evaluate("clicks"));
        await Task.Delay(700, end.Token); // It looks every 300 ms.
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the TV layout after the question");
        Assert.Empty(page.Errors);
    }

    /// <summary>What was kept of an older version of Netflix's site is refused. The layout then reads it anew, instead of staying empty.</summary>
    [Fact]
    public async Task NetflixGetsOverWhatIsOutOfDate()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix", end.Token);
        await page.AddScript("""
            localStorage.setItem('vibecast-netflix', JSON.stringify({ src: 'https://assets.nflxext.com/akiraClient.js', ids: { MiniModalQuery: 'old', VideoDetailsModalSimilars: 'old' }, manner: { headers: {}, version: 1 } }));
            window.refused = 0;
            const real = window.fetch;
            window.fetch = (what, o) => /"id":"old"/.test(o?.body) ? (refused++, Promise.resolve(new Response('{"errors":[{"message":"PersistedQueryNotFound"}]}', { status: 400 }))) : real(what, o);
            """);
        await page.AddScript(TvLayout.Script("netflix", Read));
        await page.Go("https://www.netflix.com/browse");
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the TV layout with titles");
        Assert.Equal("true", await page.Evaluate("refused > 0"));
        Assert.Contains("mini-1", await page.Evaluate("localStorage.getItem('vibecast-netflix')"));
    }

    [Fact]
    public async Task NetflixShowsItsOwnQuestionForAPin()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await edge.Open("netflix-pin", end.Token);
        await page.AddScript(TvLayout.Script("netflix", Read));
        await page.Go("https://www.netflix.com/browse");
        await page.Wait("document.querySelector('input[type=tel]')");
        await page.Until(d => !d.GetProperty("open").GetBoolean(), "Netflix's question for the PIN");
    }

    /// <summary>From an episode to its series, at that episode, and back to the screen where it was started.</summary>
    [Fact]
    public async Task NetflixGoesFromAnEpisodeToItsSeries()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token);
        await page.Until(d => d.GetProperty("open").GetBoolean() && Filled(d) >= 2, "the TV layout");
        // As if a row held an episode: the site's own router goes to it, and this screen stays below.
        await page.Evaluate("netflix.appContext.state.history.pushState('/watch/522')");
        await Choose(page, "Go to series");
        var there = await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at the episode that was on");
        Assert.Equal("Season 2:3", there.GetProperty("rows")[there.GetProperty("at").GetInt32()].GetString());
        Assert.Equal("\"/browse\"", await page.Evaluate("location.pathname"));

        // Going there from an episode that was started on that page does not add a step to the way back.
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/522'");
        await Choose(page, "Go to series");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third" && d.GetProperty("trail").GetInt32() == 1, "the series once more");
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the first page after Back");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task NetflixGoesFromAFilmToItsPage()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/browse", end.Token);
        await page.Until(d => d.GetProperty("open").GetBoolean() && d.TryGetProperty("title", out var t) && t.GetString() == "Sample One", "the TV layout");
        await page.Press("Enter", 13);
        await page.Wait("location.pathname === '/watch/1'");
        await Choose(page, "Go to film");
        await page.Until(d => IsOpen(d, "film") && d.GetProperty("title").GetString() == "Continue", "the page of the film");
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the first page after Back");
        Assert.Empty(page.Errors);
    }

    /// <summary>An episode that was started on VibeCast's own home page has a page of its own, and Back from the series leads to VibeCast.</summary>
    [Fact]
    public async Task NetflixGoesToTheSeriesAndBackToVibeCast()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/522", end.Token);
        await page.Evaluate("window.__vibecastDirect = true");
        await Choose(page, "Go to series");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at the episode that was on");
        Assert.Equal("[true,false]", await page.Evaluate("['\"stay\"', '\"start\"'].map(w => localStorage.getItem('told').includes(w))"));
        await page.Press("Backspace", 8);
        await page.Wait("localStorage.getItem('told').includes('\"start\"')");
        Assert.Empty(page.Errors);
    }

    /// <summary>A film that got a page of its own without VibeCast's home page, as when the site's router is missing.</summary>
    [Fact]
    public async Task NetflixGoesToTheSeriesFromAPageOfItsOwn()
    {
        using var end = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var page = await OpenNetflixFilm("/watch/522", end.Token);
        await Choose(page, "Go to series");
        await page.Until(d => IsOpen(d, "series") && d.GetProperty("title").GetString() == "Third", "the series at the episode that was on");
        await page.Press("Backspace", 8);
        await page.Until(d => IsOpen(d, "home") && d.GetProperty("title").GetString() == "Sample One", "the first page after Back");
        Assert.Empty(page.Errors);
    }

    private async Task<SamplePage> OpenNetflixFilm(string path, CancellationToken end)
    {
        var page = await edge.Open("netflix-film", end);
        // What the app is told outlives the page here.
        await page.AddScript("(window.chrome ??= {}).webview = { postMessage: m => localStorage.setItem('told', (localStorage.getItem('told') || '') + JSON.stringify(m)), addEventListener() {} };");
        await page.AddScript("window.__vibecastSimple = true;\n" + TvLayout.Script("netflix", Read));
        await page.AddScript(Read("remote.js"));
        await page.Go("https://www.netflix.com" + path);
        return page;
    }

    private static bool IsOpen(JsonElement d, string screen) =>
        d.GetProperty("open").GetBoolean() && !d.GetProperty("busy").GetBoolean() && d.GetProperty("screen").GetString() == screen && d.TryGetProperty("title", out _);

    /// <summary>Opens the buttons over a playing film with Down, goes to one of them and presses it.</summary>
    private static async Task Choose(SamplePage page, string button)
    {
        await page.Until(d => !d.GetProperty("open").GetBoolean() && !d.GetProperty("covering").GetBoolean(), "the film");
        await page.Wait("document.querySelector('.watch-video video')?.currentTime > 0");
        await page.Press("ArrowDown", 40);
        var now = await page.Until(d => d.GetProperty("mode").GetString() == "bar", "the buttons");
        for (var i = 0; i < 9 && now.GetProperty("button").GetString() != button; i++)
        {
            var before = now.GetProperty("button").GetString();
            Assert.DoesNotContain("Episodes", before);
            await page.Press("ArrowRight", 39);
            now = await page.Until(d => d.GetProperty("button").GetString() != before, $"a button after {before}, on the way to {button}");
        }
        Assert.Equal(button, now.GetProperty("button").GetString());
        await page.Press("Enter", 13);
    }
}

/// <summary>Edge without a window and with an empty profile of its own. It is part of Windows, and the engine of WebView2.</summary>
public sealed class HeadlessEdge : IAsyncLifetime
{
    private readonly string _profile = Path.Combine(Path.GetTempPath(), "vibecast-edge-" + Guid.NewGuid().ToString("N"));
    private Process? _edge;
    private string _address = "";

    public async Task InitializeAsync()
    {
        var exe = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("The tests of the TV layouts need Microsoft Edge.");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--headless=new", "--remote-debugging-port=0", "--user-data-dir=" + _profile, "--no-first-run", "--no-default-browser-check", "--disable-gpu", "--mute-audio",
            "--disable-extensions", "--disable-sync", "--disable-background-networking", "--disable-component-update", "--window-size=1600,900",
            "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1", "about:blank" }) start.ArgumentList.Add(a); // Even what slips past the samples goes nowhere.
        _edge = Process.Start(start)!;
        _edge.OutputDataReceived += (_, _) => { };
        _edge.ErrorDataReceived += (_, _) => { };
        _edge.BeginOutputReadLine();
        _edge.BeginErrorReadLine();
        var port = Path.Combine(_profile, "DevToolsActivePort");
        for (var i = 0; i < 300; i++, await Task.Delay(100))
        {
            try { if (File.Exists(port) && await File.ReadAllLinesAsync(port) is [var number, var path, ..]) { _address = $"ws://127.0.0.1:{number}{path}"; return; } }
            catch (IOException) { } // Being written.
        }
        throw new TimeoutException("Edge did not start.");
    }

    public async Task<SamplePage> Open(string id, CancellationToken end)
    {
        var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(_address), end);
        var page = new SamplePage(socket, id, end);
        await page.Start();
        return page;
    }

    public async Task DisposeAsync()
    {
        try { _edge?.Kill(true); if (_edge is not null) await _edge.WaitForExitAsync(); } catch (InvalidOperationException) { }
        _edge?.Dispose();
        for (var i = 0; i < 20 && Directory.Exists(_profile); i++)
            try { Directory.Delete(_profile, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
    }
}

/// <summary>One page in it, whose every request is answered from the samples.</summary>
public sealed class SamplePage(ClientWebSocket socket, string id, CancellationToken end) : IAsyncDisposable
{
    private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly string _html = File.ReadAllText(Sample(id, "html"));
    private readonly JsonElement[] _answers = File.Exists(Sample(id, "json")) ? JsonSerializer.Deserialize<JsonElement[]>(File.ReadAllText(Sample(id, "json")))! : [];
    private readonly Dictionary<int, TaskCompletionSource<JsonElement>> _asked = [];
    private readonly SemaphoreSlim _turn = new(1);
    private readonly List<string> _errors = [];
    private string? _session, _context;
    private int _last;

    /// <summary>What went wrong in a script and was not caught.</summary>
    public string[] Errors { get { lock (_errors) return [.. _errors]; } }

    private static string Sample(string id, string kind) => Path.Combine(AppContext.BaseDirectory, "Pages", $"{id}.{kind}");

    public async Task Start()
    {
        _ = Listen();
        // A context of its own, so that no app finds what another one kept.
        _context = (await Call("Target.createBrowserContext", new { })).GetProperty("browserContextId").GetString();
        var target = (await Call("Target.createTarget", new { url = "about:blank", browserContextId = _context })).GetProperty("targetId").GetString();
        _session = (await Call("Target.attachToTarget", new { targetId = target, flatten = true })).GetProperty("sessionId").GetString();
        await Call("Page.enable", new { });
        await Call("Runtime.enable", new { });
        await Call("Fetch.enable", new { patterns = new[] { new { urlPattern = "*" } } });
        await Call("Emulation.setFocusEmulationEnabled", new { enabled = true });
        await Call("Emulation.setDeviceMetricsOverride", new { width = 1600, height = 900, deviceScaleFactor = 1, mobile = false });
    }

    public Task AddScript(string source) => Call("Page.addScriptToEvaluateOnNewDocument", new { source });
    public Task Go(string url) => Call("Page.navigate", new { url });
    public async Task Press(string key, int code)
    {
        foreach (var type in new[] { "rawKeyDown", "keyUp" }) await Call("Input.dispatchKeyEvent", new { type, key, code = key, windowsVirtualKeyCode = code });
    }

    /// <summary>The value of an expression as JSON.</summary>
    public async Task<string> Evaluate(string expression)
    {
        var r = await Call("Runtime.evaluate", new { expression, returnByValue = true });
        return r.GetProperty("result").TryGetProperty("value", out var v) ? v.GetRawText() : "null";
    }

    /// <summary>Waits until something is so on the page.</summary>
    public async Task Wait(string condition)
    {
        for (var clock = Stopwatch.StartNew(); await Evaluate($"!!({condition})") != "true"; await Task.Delay(50, end))
            if (clock.Elapsed > TimeSpan.FromSeconds(20)) throw new Xunit.Sdk.XunitException($"{id} never came to: {condition}");
    }

    /// <summary>Waits until what the layout tells about itself is as wanted.</summary>
    public async Task<JsonElement> Until(Func<JsonElement, bool> wanted, string what)
    {
        var said = "nothing: the layout is not there";
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(20); await Task.Delay(100, end))
        {
            if (JsonSerializer.Deserialize<string?>(await Evaluate("window.__vibecastTv?.describe() ?? null")) is not { } now)
            {
                if (Errors.Length > 0) break; // A script that stopped does not come back.
                continue;
            }
            var d = JsonSerializer.Deserialize<JsonElement>(said = now);
            if (wanted(d)) return d;
        }
        throw new Xunit.Sdk.XunitException($"{id} never showed {what}.\nIt told: {said}\nErrors: {string.Join("\n", Errors)}");
    }

    private async Task<JsonElement> Call(string method, object values)
    {
        var done = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        await _turn.WaitAsync(end);
        try
        {
            var number = ++_last;
            lock (_asked) _asked[number] = done;
            var message = new Dictionary<string, object> { ["id"] = number, ["method"] = method, ["params"] = values };
            if (_session is not null) message["sessionId"] = _session;
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, end);
        }
        finally { _turn.Release(); }
        return await done.Task.WaitAsync(end);
    }

    private async Task Listen()
    {
        var piece = new byte[1 << 16];
        try
        {
            while (true)
            {
                using var whole = new MemoryStream();
                WebSocketReceiveResult got;
                do { got = await socket.ReceiveAsync(piece, end); if (got.MessageType == WebSocketMessageType.Close) return; whole.Write(piece, 0, got.Count); } while (!got.EndOfMessage);
                var m = JsonSerializer.Deserialize<JsonElement>(whole.ToArray());
                if (m.TryGetProperty("id", out var number))
                {
                    TaskCompletionSource<JsonElement>? done;
                    lock (_asked) _asked.Remove(number.GetInt32(), out done);
                    if (m.TryGetProperty("error", out var e)) done?.TrySetException(new InvalidOperationException(e.GetRawText())); else done?.TrySetResult(m.GetProperty("result"));
                }
                else if (m.GetProperty("method").GetString() == "Fetch.requestPaused") _ = Answer(m.GetProperty("params"));
                else if (m.GetProperty("method").GetString() == "Runtime.exceptionThrown")
                {
                    var d = m.GetProperty("params").GetProperty("exceptionDetails");
                    lock (_errors) _errors.Add($"{d.GetProperty("text").GetString()} {(d.TryGetProperty("exception", out var x) && x.TryGetProperty("description", out var w) ? w.GetString() : "")} (line {d.GetProperty("lineNumber").GetInt32() + 1})");
                }
            }
        }
        catch (Exception e)
        {
            lock (_asked) foreach (var a in _asked.Values) a.TrySetException(e);
        }
    }

    private async Task Answer(JsonElement paused)
    {
        var asked = paused.GetProperty("request");
        string url = asked.GetProperty("url").GetString()!, method = asked.GetProperty("method").GetString()!, kind = paused.GetProperty("resourceType").GetString()!, sent = asked.TryGetProperty("postData", out var p) ? p.GetString()! : "";
        var (status, type, body) = (404, "text/plain", Array.Empty<byte>());
        if (method == "OPTIONS") status = 204;
        else if (_answers.FirstOrDefault(a => url.Contains(a.GetProperty("url").GetString()!) && (!a.TryGetProperty("body", out var b) || sent.Contains(b.GetString()!))) is { ValueKind: JsonValueKind.Object } known)
            (status, type, body) = known.TryGetProperty("text", out var text) ? (200, known.GetProperty("type").GetString()!, Encoding.UTF8.GetBytes(text.GetString()!)) : (200, "application/json", Encoding.UTF8.GetBytes(known.GetProperty("answer").GetRawText()));
        else if (kind == "Document") (status, type, body) = (200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(url.Contains("vibecast-preview.example") ? "" : _html));
        else if (kind == "Image") (status, type, body) = (200, "image/png", Dot);
        var origin = asked.GetProperty("headers").TryGetProperty("Origin", out var o) ? o.GetString()! : "*";
        try
        {
            await Call("Fetch.fulfillRequest", new
            {
                requestId = paused.GetProperty("requestId").GetString(), responseCode = status, body = Convert.ToBase64String(body),
                responseHeaders = new[] { new { name = "content-type", value = type }, new { name = "access-control-allow-origin", value = origin }, new { name = "access-control-allow-headers", value = "client-id, authorization, content-type" } },
            });
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or WebSocketException) { } // The page has gone on.
    }

    public async ValueTask DisposeAsync()
    {
        try { _session = null; await Call("Target.disposeBrowserContext", new { browserContextId = _context }); }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or WebSocketException) { }
        socket.Dispose();
        _turn.Dispose();
    }
}
