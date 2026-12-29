using System.Buffers.Text;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// Checks that somebody really has the account they sign in with, see <see cref="Logins"/>. Google and Apple sign a statement about it, and Discord is asked
/// with the code that it gave. Of the account only a key is kept, made with the id of this server: it tells whether it is the same account again, and nothing else.
/// </summary>
internal sealed class LoginDesk(string server, string pin, HttpMessageHandler? net = null)
{
    private const int MostOpen = 100, MostOfDevice = 3, Tries = 5, MostProof = 6000, Choices = 6;
    private static readonly TimeSpan KeysLast = TimeSpan.FromHours(6), KeysAgain = TimeSpan.FromMinutes(1), Leeway = TimeSpan.FromMinutes(5);

    private sealed class Try_(string device, LoginService service, bool phone)
    {
        public string Id { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        public string Challenge { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        public string Device { get; } = device;
        public LoginService Service { get; } = service;
        public bool Phone { get; } = phone;
        public DateTime Until { get; } = DateTime.UtcNow + Logins.Lasts;
        public int Left = Tries;
        /// <summary>The account, once it is known.</summary>
        public string? Key { get; set; }
        /// <summary>What a phone proved it with, as a hash. Only that phone hears the number.</summary>
        public string? By { get; set; }
        /// <summary>The number that this phone shows, and those that the screen offers.</summary>
        public int Number { get; init; }
        public List<int> Numbers { get; init; } = [];
    }

    private readonly HttpClient _http = new(net ?? new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 200_000 };
    private readonly Lock _gate = new();
    private readonly List<Try_> _open = [];
    private readonly Dictionary<string, (Dictionary<string, JsonElement> Keys, DateTime At)> _keys = [];
    private readonly SemaphoreSlim _fetching = new(1);
    /// <summary>Each try can make the server ask a service, so nobody may begin them without end.</summary>
    private readonly Dictionary<string, Patience> _begun = [];

    public LoginStart? Begin(string device, LoginService service, bool phone, string? address)
    {
        lock (_gate)
        {
            _open.RemoveAll(t => t.Until < DateTime.UtcNow);
            if (!(_begun.TryGetValue(device, out var p) ? p : _begun[device] = new(20, 30_000)).Take(Environment.TickCount64)) return null;
            while (_open.Where(t => t.Device == device).ToList() is { Count: >= MostOfDevice } mine) _open.Remove(mine[0]);
            if (_open.Count >= MostOpen) return null;
            HashSet<int> numbers = [];
            while (numbers.Count < Choices) numbers.Add(RandomNumberGenerator.GetInt32(10, 100));
            var t = new Try_(device, service, phone) { Number = numbers.First(), Numbers = [.. numbers.Order()] };
            _open.Add(t);
            return new(t.Id, t.Challenge, (int)Logins.Lasts.TotalSeconds, address);
        }
    }

    private const string Over = "This took too long. Start again.", Bad = "The sign-in couldn't be verified. Try again.",
        Taken = "Another phone signed in with this code first. On your screen, choose None of these. Then scan the new code.", Other = "That isn't the number on the phone, so nothing was connected. Scan the new code.";
    private static (int, string) Away(string name) => (502, $"{name} isn't responding. Try again in a moment.");

    /// <summary>Takes what the service gave. A phone knows the id of the try alone, and brings its proof only for one that was meant for a phone.</summary>
    /// <param name="device">Null for a phone.</param>
    public async Task<(int Status, string Why)?> Prove(string? device, string id, string proof, CancellationToken stop)
    {
        Try_? t;
        lock (_gate)
        {
            t = _open.Find(o => ServerCode.Same(o.Id, id) && o.Until > DateTime.UtcNow);
            if (t is null || (device is null ? !t.Phone : t.Phone || t.Device != device)) return (410, Over);
            if (t.Key is not null) return Same(t, proof) ? null : (409, Taken);
            if (--t.Left < 0) { _open.Remove(t); return (410, Over); }
        }
        if (proof.Length is 0 or > MostProof) return (400, Bad);
        var bound = Logins.Bound(pin, t.Challenge, t.Phone);
        try
        {
            var who = t.Service.Issuer is null ? await Ask(t.Service, proof, bound, t.Phone, stop) : await Read(t.Service, proof, bound, DateTime.UtcNow, stop);
            if (who is null) return (403, Bad);
            lock (_gate)
            {
                // The first counts, when two come at once.
                if (t.Key is not null) return Same(t, proof) ? null : (409, Taken);
                (t.Key, t.By) = (KeyOf(t.Service.Id, who), Hash(proof));
                return null;
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !stop.IsCancellationRequested) { return Away(t.Service.Name); }
    }

    private static string Hash(string proof) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(proof)));
    /// <summary>It is the same phone again, which may not have heard the answer.</summary>
    private static bool Same(Try_ t, string proof) => t.By is { } by && ServerCode.Same(by, Hash(proof));

    /// <summary>The number to show on the phone that has just proved an account.</summary>
    public int NumberOf(string id, string proof) { lock (_gate) return _open.Find(o => ServerCode.Same(o.Id, id)) is { } t && Same(t, proof) ? t.Number : 0; }

    /// <summary>The numbers to choose from, none as long as no phone has proved anything, and null when there is no such try any more.</summary>
    public List<int>? Waits(string device, string id) { lock (_gate) return Mine(device, id) is not { Phone: true } t ? null : t.Key is null ? [] : t.Numbers; }

    private Try_? Mine(string device, string id) => _open.Find(o => ServerCode.Same(o.Id, id) && o.Device == device && o.Until > DateTime.UtcNow);

    /// <summary>
    /// The account of a try, which is over with that. One that a phone brought counts only with the number on that phone. So whoever scans the code of
    /// somebody else gets nowhere, and neither does whoever has somebody else scan theirs. A wrong number ends the try, so nobody can go through them.
    /// </summary>
    public (int Status, string Why)? Take(string device, string id, int? number, out (string Service, string Key, bool Phone) who)
    {
        who = default;
        lock (_gate)
        {
            if (Mine(device, id) is not { } t) return (410, Over);
            if (t.Phone && number is null || t.Key is not { } key) return (425, "Not signed in yet.");
            _open.Remove(t);
            if (t.Phone && number != t.Number) return (403, Other);
            who = (t.Service.Id, key, t.Phone);
            return null;
        }
    }

    internal string KeyOf(string service, string who) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(server), Encoding.UTF8.GetBytes($"{service}|{who}")));

    /// <summary>
    /// Discord says who it is to whoever has the code and what it was asked for with. That is made from the certificate of this server, so a code that somebody
    /// gave another server is refused by Discord. What Discord gives for asking is forgotten right away.
    /// </summary>
    private async Task<string?> Ask(LoginService s, string code, string bound, bool phone, CancellationToken stop)
    {
        var api = Logins.StandIn is { } other ? other + "/discord" : "https://discord.com/api";
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = s.App, ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Logins.Back(phone), ["code_verifier"] = bound });
        using var got = await _http.PostAsync(api + "/oauth2/token", form, stop);
        if ((int)got.StatusCode is 400 or 401 or 403) return null;
        got.EnsureSuccessStatusCode();
        if (Text(await got.Content.ReadFromJsonAsync<JsonElement>(stop), "access_token") is not { } token) return null;
        using var ask = new HttpRequestMessage(HttpMethod.Get, api + "/users/@me") { Headers = { Authorization = new("Bearer", token) } };
        using var me = await _http.SendAsync(ask, stop);
        me.EnsureSuccessStatusCode();
        return Text(await me.Content.ReadFromJsonAsync<JsonElement>(stop), "id");
    }

    /// <summary>Who a signed statement is about, or null when it isn't good: another signature, app, try or server, or too old.</summary>
    internal async Task<string?> Read(LoginService s, string statement, string bound, DateTime now, CancellationToken stop)
    {
        if (statement.Split('.') is not [var head, var body, var sign]) return null;
        JsonElement h, b;
        byte[] signature;
        try
        {
            (h, b, signature) = (JsonDocument.Parse(Base64Url.DecodeFromChars(head)).RootElement, JsonDocument.Parse(Base64Url.DecodeFromChars(body)).RootElement, Base64Url.DecodeFromChars(sign));
        }
        catch (Exception e) when (e is FormatException or JsonException) { return null; }
        if (Text(h, "kid") is not { } kid || await KeyFor(s, kid, stop) is not { } key || !Signed(key, Text(h, "alg"), Encoding.ASCII.GetBytes($"{head}.{body}"), signature)) return null;
        // Google writes its name without https:// too.
        if (Text(b, "iss") is not { } by || (by.StartsWith("https://", StringComparison.Ordinal) ? by : "https://" + by) != s.Issuer) return null;
        if (Text(b, "aud") != s.App || !ServerCode.Same(Text(b, "nonce"), bound)) return null;
        var time = new DateTimeOffset(now).ToUnixTimeSeconds();
        if (Number(b, "exp") is not { } until || until + (long)Leeway.TotalSeconds < time || Number(b, "iat") is not { } since || since - (long)Leeway.TotalSeconds > time) return null;
        return Text(b, "sub") is { Length: > 0 and <= 255 } who ? who : null;
    }

    private static string? Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static long? Number(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : null;

    /// <summary>The kind of the key decides how it is checked, never what the statement says about itself alone.</summary>
    private static bool Signed(JsonElement key, string? how, byte[] what, byte[] signature)
    {
        try
        {
            switch (Text(key, "kty"), how)
            {
                case ("RSA", "RS256"):
                    using (var rsa = RSA.Create(new RSAParameters { Modulus = Base64Url.DecodeFromChars(Text(key, "n")), Exponent = Base64Url.DecodeFromChars(Text(key, "e")) }))
                        return rsa.KeySize >= 2048 && rsa.VerifyData(what, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                case ("EC", "ES256") when Text(key, "crv") == "P-256":
                    using (var ec = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = Base64Url.DecodeFromChars(Text(key, "x")), Y = Base64Url.DecodeFromChars(Text(key, "y")) } }))
                        return ec.VerifyData(what, signature, HashAlgorithmName.SHA256);
                default: return false;
            }
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { return false; }
    }

    /// <summary>The services change their keys now and then. One that isn't known yet is looked for once a minute at most, so nobody can have them asked again and again.</summary>
    private async Task<JsonElement?> KeyFor(LoginService s, string kid, CancellationToken stop)
    {
        await _fetching.WaitAsync(stop);
        try
        {
            var (keys, at) = _keys.GetValueOrDefault(s.Id);
            if (keys?.TryGetValue(kid, out var known) == true && DateTime.UtcNow - at < KeysLast) return known;
            if (keys is not null && DateTime.UtcNow - at < KeysAgain) return null;
            var all = await _http.GetFromJsonAsync<JsonElement>(s.Keys, stop);
            keys = [];
            if (all.ValueKind == JsonValueKind.Object && all.TryGetProperty("keys", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var k in list.EnumerateArray()) if (Text(k, "kid") is { } id) keys[id] = k.Clone();
            _keys[s.Id] = (keys, DateTime.UtcNow);
            return keys.TryGetValue(kid, out var found) ? found : null;
        }
        finally { _fetching.Release(); }
    }
}
