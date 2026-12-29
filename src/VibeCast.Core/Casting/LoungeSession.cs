using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace VibeCast.Core;

/// <summary>
/// The connection to YouTube through which a phone and this screen talk. It only exists while somebody casts. Phones of YouTube and of YouTube Music need one each.
/// </summary>
/// <param name="api">Where it is, ending with a slash.</param>
/// <param name="heard">Gets every message, in their order.</param>
/// <param name="ended">It can't be kept up any longer, and why.</param>
/// <param name="second">How long a second is. Tests have no time.</param>
public sealed class LoungeSession(Uri api, HttpClient http, bool music, string device, string name, Action<LoungeMessage> heard, Action<string> ended, Action<string> log, int second = 1000) : IAsyncDisposable
{
    public static readonly Uri YouTube = new("https://www.youtube.com/api/lounge/");
    private const int Tries = 3, MostAtOnce = 20, MostAnew = 3;

    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<LoungeWord> _out = Channel.CreateBounded<LoungeWord>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly SemaphoreSlim _line = new(1);
    private CastScreen _screen = new("", "", default);
    private string _token = "", _sid = "", _gsession = "";
    private int _rid, _sent, _last, _anew;
    private Task _listens = Task.CompletedTask, _sends = Task.CompletedTask;

    public bool Music => music;

    /// <summary>A new id with its secret.</summary>
    public static async Task<CastScreen> NewScreen(Uri api, HttpClient http, CancellationToken ct)
    {
        using var wait = Patience(ct);
        using var answer = await http.GetAsync(new Uri(api, "pairing/generate_screen_id?enable_screen_id_secret_generation=true"), wait.Token).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        using var d = Parse(await answer.Content.ReadAsStringAsync(wait.Token).ConfigureAwait(false));
        string Text(string key) => d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        var screen = new CastScreen(Text("screenId"), Text("screenIdSecret"), DateTimeOffset.UtcNow);
        return screen.Id != "" && screen.Secret != "" ? screen : throw new InvalidDataException("YouTube gave no screen id.");
    }

    /// <summary>Connects. Throws when that isn't possible.</summary>
    public async Task Open(CastScreen screen)
    {
        _screen = screen;
        await Begin(_stop.Token).ConfigureAwait(false);
        _listens = Task.Run(Listen);
        _sends = Task.Run(SendAll);
    }

    /// <summary>Lets the phone in that has shown this code to the screen at home.</summary>
    public async Task Pair(string code)
    {
        using var answer = await Post("pairing/register_pairing_code",
        [
            ("access_type", "permanent"), ("app", App), ("pairing_code", code), ("screen_id", _screen.Id), ("screen_name", name), ("device_id", device),
            ("screenIdSecret", _screen.Secret), ("screen_id_secret", _screen.Secret), ("enforce_screen_id_secret_validation", "true"),
        ], _stop.Token).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
    }

    public void Send(params IEnumerable<LoungeWord> words) { foreach (var w in words) _out.Writer.TryWrite(w); }

    /// <summary>Says good bye, as far as that is still possible.</summary>
    public async ValueTask DisposeAsync()
    {
        Send(new LoungeWord("loungeScreenDisconnected"));
        _out.Writer.TryComplete();
        await Task.WhenAny(_sends, Task.Delay(Math.Max(3 * second, 3000))).ConfigureAwait(false);
        await _stop.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(_listens, _sends).ConfigureAwait(false);
    }

    // ---- Beginning ----

    private const string App = "vibecast";

    private async Task Begin(CancellationToken ct)
    {
        using (var answer = await Post("pairing/get_lounge_token_batch", [("screen_ids", _screen.Id)], ct).ConfigureAwait(false))
        {
            answer.EnsureSuccessStatusCode();
            using var d = Parse(await answer.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            _token = d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("screens", out var all) && all.ValueKind == JsonValueKind.Array && all.GetArrayLength() > 0
                && all[0].ValueKind == JsonValueKind.Object && all[0].TryGetProperty("loungeToken", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } token ? token : throw new InvalidDataException("YouTube gave no token.");
        }
        (_sid, _gsession, _sent, _last) = ("", "", 0, -1);
        _rid = RandomNumberGenerator.GetInt32(41000, 50000);
        List<LoungeMessage> first;
        using (var answer = await Post("bc/bind?" + Query(("deviceInfo", Info), ("RID", $"{_rid++}"), ("CVER", "1")), [("count", "0")], ct).ConfigureAwait(false))
        {
            answer.EnsureSuccessStatusCode();
            first = new LoungeReader().Read(await answer.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        }
        foreach (var m in first)
            if (m.Name == "c") _sid = Word(m.Data);
            else if (m.Name == "S") _gsession = Word(m.Data);
        if (_sid == "" || _gsession == "") throw new InvalidDataException("YouTube opened no session.");
        Hear(first);

        static string Word(JsonElement? e) => e is { ValueKind: JsonValueKind.String } s ? s.GetString()! : "";
    }

    private static readonly string Info = JsonSerializer.Serialize(new { brand = "VibeCast", model = "VibeCast", year = 0, os = "Windows", osVersion = "10.0", chipset = "", clientName = "TVHTML5", dialAdditionalDataSupportLevel = "unsupported", mdxDialServerType = "MDX_DIAL_SERVER_TYPE_UNKNOWN" });

    private string Query(params (string, string)[] more) => Form(
    [
        ("device", "LOUNGE_SCREEN"), ("id", device), ("obfuscatedGaiaId", ""), ("name", name), ("app", App), ("theme", music ? "m" : "cl"), ("capabilities", "dsp,mic,dpa,ntb"), ("cst", "m"), ("mdxVersion", "2"),
        ("loungeIdToken", _token), ("VER", "8"), ("v", "2"), ("zx", Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6))), ("t", "1"),
        ("screenIdSecret", _screen.Secret), ("enforce_screen_id_secret_validation", "true"), .. more,
    ]);

    private static string Form(IEnumerable<(string Key, string Value)> fields) => string.Join('&', fields.Select(f => $"{Uri.EscapeDataString(f.Key)}={Uri.EscapeDataString(f.Value)}"));

    private async Task<HttpResponseMessage> Post(string where, IEnumerable<(string, string)> fields, CancellationToken ct)
    {
        using var wait = Patience(ct);
        using var body = new StringContent(Form(fields), Encoding.UTF8, "application/x-www-form-urlencoded");
        try { return await http.PostAsync(new Uri(api, where), body, wait.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new HttpRequestException("YouTube didn't answer in time."); }
    }

    private static CancellationTokenSource Patience(CancellationToken ct)
    {
        var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(20));
        return wait;
    }

    private static JsonDocument Parse(string text)
    {
        try { return JsonDocument.Parse(text); }
        catch (JsonException) { throw new InvalidDataException("YouTube's answer can't be read."); }
    }

    // ---- What comes ----

    private void Hear(List<LoungeMessage> all)
    {
        foreach (var m in all)
        {
            if (m.Aid <= _last) continue; // Sent once more after the connection was cut.
            _last = m.Aid;
            if (m.Name is not ("c" or "S" or "noop")) heard(m);
        }
    }

    /// <summary>One request stays open, and YouTube writes into it whatever comes. It ends now and then, and the next one goes on from there.</summary>
    private async Task Listen()
    {
        var ct = _stop.Token;
        var (failed, quick) = (0, 0);
        try
        {
            while (true)
            {
                var began = Environment.TickCount64;
                string wrong;
                var over = false;
                try
                {
                    using var answer = await http.GetAsync(new Uri(api, "bc/bind?" + Query(("RID", "rpc"), ("SID", _sid), ("CI", "0"), ("AID", $"{Math.Max(_last, 0)}"), ("gsessionid", _gsession), ("TYPE", "xmlhttp"))),
                        HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                    if (answer.IsSuccessStatusCode)
                    {
                        await Read(answer, ct).ConfigureAwait(false);
                        failed = 0;
                        if (Environment.TickCount64 - began > 60L * second) _anew = 0; // It works again.
                        // It normally stays open for minutes. Whatever ends it at once must not be asked again and again.
                        quick = Environment.TickCount64 - began < 5L * second ? Math.Min(quick + 1, 5) : 0;
                        if (quick > 0) await Task.Delay((1 << quick) * second / 2, ct).ConfigureAwait(false);
                        continue;
                    }
                    wrong = $"YouTube answered {(int)answer.StatusCode}";
                    over = (int)answer.StatusCode is >= 400 and < 500; // The session is unknown by now, or its token too old.
                }
                catch (Exception e) when (Usual(e) && !ct.IsCancellationRequested) { wrong = e.Message; }
                log($"casting: the connection was cut. {wrong}");
                if (!over && ++failed <= Tries) { await Task.Delay(failed * failed * second, ct).ConfigureAwait(false); continue; }
                failed = 0;
                await Anew(ct).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (Usual(e)) { if (!ct.IsCancellationRequested) ended(e.Message); }
    }

    private async Task Read(HttpResponseMessage answer, CancellationToken ct)
    {
        var reader = new LoungeReader();
        using var text = new StreamReader(await answer.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), Encoding.UTF8);
        var buffer = new char[4096];
        while (true)
        {
            // Something comes at least every half minute or so. Without it, the network has gone without a word, such as after the PC slept.
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(TimeSpan.FromMilliseconds(150L * second));
            int n;
            try { n = await text.ReadAsync(buffer, wait.Token).ConfigureAwait(false); }
            catch (Exception e) when (!ct.IsCancellationRequested && e is OperationCanceledException or IOException or HttpRequestException) { return; }
            if (n == 0) return;
            Hear(reader.Read(buffer.AsSpan(0, n)));
        }
    }

    /// <summary>A new session for the same screen. The phones find it by themselves. Not again and again.</summary>
    private async Task Anew(CancellationToken ct)
    {
        if (++_anew > MostAnew) throw new HttpRequestException("The connection to YouTube was lost.");
        await _line.WaitAsync(ct).ConfigureAwait(false);
        try { await Begin(ct).ConfigureAwait(false); }
        finally { _line.Release(); }
        log("casting: connected again");
    }

    private static bool Usual(Exception e) => e is HttpRequestException or IOException or OperationCanceledException or InvalidDataException;

    // ---- What goes ----

    private async Task SendAll()
    {
        var ct = _stop.Token;
        try
        {
            while (await _out.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                var some = new List<LoungeWord>();
                while (some.Count < MostAtOnce && _out.Reader.TryRead(out var w)) some.Add(w);
                await _line.WaitAsync(ct).ConfigureAwait(false);
                try { await SendSome(some, ct).ConfigureAwait(false); }
                finally { _line.Release(); }
            }
        }
        catch (Exception e) when (Usual(e)) { }
    }

    private async Task SendSome(List<LoungeWord> some, CancellationToken ct)
    {
        var fields = new List<(string, string)> { ("count", $"{some.Count}"), ("ofs", $"{_sent}") };
        for (var i = 0; i < some.Count; i++)
        {
            fields.Add(($"req{i}__sc", some[i].Name));
            foreach (var (key, value) in some[i].Fields) fields.Add(($"req{i}_{key}", value));
        }
        var rid = _rid++;
        _sent += some.Count;
        for (var again = 0; again < 2; again++) // The same number tells YouTube that it is the same request.
        {
            try
            {
                using var answer = await Post("bc/bind?" + Query(("deviceInfo", Info), ("SID", _sid), ("RID", $"{rid}"), ("AID", $"{Math.Max(_last, 0)}"), ("gsessionid", _gsession)), fields, ct).ConfigureAwait(false);
                if (answer.IsSuccessStatusCode) return;
                log($"casting: YouTube answered {(int)answer.StatusCode} to {string.Join(", ", some.Select(s => s.Name))}");
                if ((int)answer.StatusCode < 500) return; // The other request notices as well, and connects again.
            }
            catch (HttpRequestException e) { log("casting: " + e.Message); }
            if (again == 0) await Task.Delay(second, ct).ConfigureAwait(false);
        }
    }
}
