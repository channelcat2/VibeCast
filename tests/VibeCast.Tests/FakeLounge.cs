using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace VibeCast.Tests;

/// <summary>Stands in for the part of YouTube that passes messages between phones and screens. Only this PC can reach it.</summary>
public sealed class FakeLounge : IDisposable
{
    public sealed record Word(string Name, IReadOnlyDictionary<string, string> Fields)
    {
        public string this[string key] => Fields.GetValueOrDefault(key, "");
    }
    private sealed class Line
    {
        public required string Theme, Id;
        public int Next;
        public readonly List<(int Aid, string Text)> All = [];
        public Channel<string> Out = Channel.CreateUnbounded<string>();
        public int Heard, Offset;
    }

    private readonly HttpListener _listener;
    private readonly ConcurrentDictionary<string, Line> _lines = new();
    private readonly ConcurrentDictionary<string, string> _screens = new(); // With their secrets.
    private readonly CancellationTokenSource _end = new();
    private readonly object _gate = new();
    private int _made;

    public Uri Api { get; }
    public ConcurrentQueue<string> Requests { get; } = new();
    /// <summary>What the screen has said, in its order.</summary>
    public ConcurrentQueue<Word> Said { get; } = new();
    public ConcurrentQueue<IReadOnlyDictionary<string, string>> Paired { get; } = new();
    /// <summary>Every request gets this answer.</summary>
    public int? Refuses { get; set; }

    public FakeLounge()
    {
        for (var tries = 0; ; tries++)
        {
            var port = Random.Shared.Next(10_000, 30_000);
            _listener = new HttpListener { Prefixes = { $"http://127.0.0.1:{port}/" } };
            try { _listener.Start(); Api = new($"http://127.0.0.1:{port}/api/lounge/"); break; }
            catch (HttpListenerException) when (tries < 20) { }
        }
        _ = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext c;
                try { c = await _listener.GetContextAsync(); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
                _ = Task.Run(async () => { try { await Answer(c); } catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { } });
            }
        });
    }

    public void Dispose() { _end.Cancel(); _listener.Close(); }

    private static Dictionary<string, string> Form(string text) => text.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Split('=', 2)).ToDictionary(f => Uri.UnescapeDataString(f[0]), f => Uri.UnescapeDataString(f[^1].Replace('+', ' ')));

    private async Task Answer(HttpListenerContext c)
    {
        var (asked, answer) = (c.Request, c.Response);
        var what = asked.Url!.AbsolutePath["/api/lounge/".Length..];
        var query = Form(asked.Url.Query.TrimStart('?'));
        var body = asked.HasEntityBody ? Form(await new StreamReader(asked.InputStream).ReadToEndAsync()) : [];
        Requests.Enqueue(what + (query.TryGetValue("RID", out var rid) ? rid == "rpc" ? " listens" : query.ContainsKey("SID") ? " says" : " begins" : ""));
        if (Refuses is { } code) { answer.StatusCode = code; answer.Close(); return; }
        switch (what)
        {
            case "pairing/generate_screen_id":
                var screen = $"screen{Interlocked.Increment(ref _made)}";
                _screens[screen] = "secret of " + screen;
                await Send(JsonSerializer.Serialize(new { screenId = screen, screenIdSecret = _screens[screen] }));
                break;
            case "pairing/get_lounge_token_batch":
                await Send(JsonSerializer.Serialize(new { screens = _screens.ContainsKey(body["screen_ids"]) ? new[] { new { screenId = body["screen_ids"], loungeToken = "token of " + body["screen_ids"] } } : [] }));
                break;
            case "pairing/register_pairing_code":
                if (_screens.GetValueOrDefault(body["screen_id"]) != body.GetValueOrDefault("screenIdSecret")) { answer.StatusCode = 403; answer.Close(); break; }
                Paired.Enqueue(body);
                await Send("");
                break;
            case "bc/bind" when !query.ContainsKey("SID"):
                if (!_screens.Values.Contains(query.GetValueOrDefault("screenIdSecret", ""))) { answer.StatusCode = 403; answer.Close(); break; }
                var line = new Line { Theme = query["theme"], Id = $"sid{Interlocked.Increment(ref _made)}" };
                lock (_gate) { Put(line, "c", line.Id, "", 8); Put(line, "S", "session"); Put(line, "loungeStatus", new { devices = "[]" }); }
                _lines[line.Id] = line;
                await Send(Piece(string.Join(',', line.All.Select(m => m.Text))));
                break;
            case "bc/bind" when !_lines.TryGetValue(query["SID"], out _) || query["gsessionid"] != "session": answer.StatusCode = 404; answer.Close(); break;
            case "bc/bind" when query["RID"] == "rpc":
                await Listen(_lines[query["SID"]], int.Parse(query["AID"]), answer);
                break;
            case "bc/bind":
                var from = _lines[query["SID"]];
                var count = int.Parse(body["count"]);
                lock (_gate)
                {
                    if (int.Parse(body["ofs"]) != from.Offset) { answer.StatusCode = 400; answer.Close(); return; }
                    from.Offset += count;
                    for (var i = 0; i < count; i++) Said.Enqueue(new(body[$"req{i}__sc"], body.Where(f => f.Key.StartsWith($"req{i}_") && !f.Key.StartsWith($"req{i}__")).ToDictionary(f => f.Key[$"req{i}_".Length..], f => f.Value)));
                }
                await Send("");
                break;
            default: answer.StatusCode = 404; answer.Close(); break;
        }

        async Task Send(string text) { await answer.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(text)); answer.Close(); }
    }

    private static string Piece(string messages) => $"{messages.Length + 2}\n[{messages}]\n";
    private static string Put(Line line, string name, params object[] data)
    {
        var text = JsonSerializer.Serialize(new object[] { line.Next, (object[])[name, .. data] });
        line.All.Add((line.Next++, text));
        return text;
    }

    private async Task Listen(Line line, int after, HttpListenerResponse answer)
    {
        Channel<string> news;
        List<string> missed;
        lock (_gate) { line.Out.Writer.TryComplete(); news = line.Out = Channel.CreateUnbounded<string>(); missed = [.. line.All.Where(m => m.Aid > after).Select(m => m.Text)]; line.Heard++; }
        answer.SendChunked = true;
        foreach (var m in missed) await Write(m);
        await foreach (var m in news.Reader.ReadAllAsync(_end.Token)) await Write(m);
        answer.Close();

        async Task Write(string m)
        {
            var bytes = Encoding.UTF8.GetBytes(Piece(m));
            // Cut in the middle, as it comes over a real network.
            await answer.OutputStream.WriteAsync(bytes.AsMemory(0, bytes.Length / 2));
            await answer.OutputStream.FlushAsync();
            await answer.OutputStream.WriteAsync(bytes.AsMemory(bytes.Length / 2));
            await answer.OutputStream.FlushAsync();
        }
    }

    // ---- What the phones do ----

    private readonly List<(string Id, string Name)> _phones = [];
    private Line Open(string theme) => _lines.Values.Where(l => l.Theme == theme).OrderBy(l => int.Parse(l.Id[3..])).Last();

    public void Tell(string name, object? data = null, string theme = "cl")
    {
        lock (_gate) { var line = Open(theme); line.Out.Writer.TryWrite(data is null ? Put(line, name) : Put(line, name, data)); }
    }
    public void Join(string id, string name, string theme = "cl") { _phones.Add((id, name)); Status(theme, id, null); }
    /// <param name="ui">Somebody pressed Disconnect. Otherwise the phone only went out of reach.</param>
    public void Leave(string id, bool ui, string theme = "cl") { _phones.RemoveAll(p => p.Id == id); Status(theme, id, ui ? "true" : "false"); }
    private void Status(string theme, string id, string? ui) => Tell("loungeStatus", new
    {
        devices = JsonSerializer.Serialize(_phones.Select(p => new { id = p.Id, name = p.Name, type = "REMOTE_CONTROL", theme, app = "android-phone", capabilities = "que,dsdtr,atp" }).Append<object>(new { id = "me", type = "LOUNGE_SCREEN" })),
        connectionEventDetails = JsonSerializer.Serialize(new { deviceId = id, ui }),
    }, theme);

    /// <summary>The screen listens again, from where it was.</summary>
    public void Cut(string theme = "cl") { lock (_gate) Open(theme).Out.Writer.TryComplete(); }
    /// <summary>The session is unknown from now on, as after a long sleep.</summary>
    public void Forget(string theme = "cl") { Line line; lock (_gate) { line = Open(theme); _lines.TryRemove(line.Id, out _); line.Out.Writer.TryComplete(); } }
    public void ForgetScreens() => _screens.Clear();
    public int Listens(string theme = "cl") => _lines.Values.Where(l => l.Theme == theme).Sum(l => l.Heard);

    /// <summary>Waits for what the screen says after those that were taken before.</summary>
    public async Task<Word> Wait(string name, Func<Word, bool>? which = null, int seconds = 60)
    {
        for (var until = Environment.TickCount64 + seconds * 1000L; Environment.TickCount64 < until; await Task.Delay(10))
            while (Said.TryDequeue(out var w)) if (w.Name == name && which?.Invoke(w) != false) return w;
        throw new TimeoutException($"The screen never said {name}.");
    }
}

/// <summary>A phone that looks for screens, as the apps of YouTube do.</summary>
public sealed partial class FakePhone(IPEndPoint search)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    public string Answer { get; private set; } = "";
    public string Name { get; private set; } = "";
    public Uri? Apps { get; private set; }

    /// <summary>Asks until somebody answers, and reads the name.</summary>
    public async Task<bool> Find(string what = "urn:dial-multiscreen-org:service:dial:1", int tries = 100)
    {
        using var s = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        s.Client.IOControl(unchecked((int)0x9800000C), [0], null); // Nobody may be there yet.
        var question = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: {what}\r\n\r\n");
        for (var i = 0; i < tries; i++)
        {
            await s.SendAsync(question, search);
            using var wait = new CancellationTokenSource(300);
            try { Answer = Encoding.ASCII.GetString((await s.ReceiveAsync(wait.Token)).Buffer); } catch (OperationCanceledException) { continue; }
            using var about = await Http.GetAsync(Place().Match(Answer).Groups[1].Value);
            Name = Called().Match(await about.Content.ReadAsStringAsync()).Groups[1].Value;
            Apps = new(about.Headers.GetValues("Application-URL").Single() + "/YouTube");
            return true;
        }
        return false;
    }

    public Task<string> State() => Http.GetStringAsync(Apps);
    public async Task<HttpStatusCode> Launch(string code, bool music = false)
    {
        using var answer = await Http.PostAsync(Apps, new StringContent($"pairingCode={code}&theme={(music ? "m" : "cl")}&v=ignored&t=0", Encoding.UTF8, "text/plain"));
        return answer.StatusCode;
    }

    [GeneratedRegex(@"LOCATION: (\S+)")] private static partial Regex Place();
    [GeneratedRegex("<friendlyName>(.*?)</friendlyName>")] private static partial Regex Called();
}
