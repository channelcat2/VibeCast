using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

/// <summary>
/// Stands in for Google, Discord and Apple, and for the page on VibeCast's site that they lead back to. Give its address to the server and to VibeCast as
/// VIBECAST_LOGIN_STANDIN. Whoever opens a page to sign in is signed in at once, as <see cref="Who"/>. It is as strict as the real ones: only addresses that
/// are registered, a code only once and only with what it was asked for with.
/// </summary>
internal sealed class StandInLogins : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly ConcurrentDictionary<string, (string Who, string Challenge, string Back)> _codes = [];
    private readonly ConcurrentDictionary<string, string> _tokens = [];
    private readonly string? _pages;
    public string Address { get; }
    /// <summary>The account that signs in next.</summary>
    public string Who { get; set; } = "1001";
    /// <summary>Everything that was asked for, without what came with it.</summary>
    public ConcurrentQueue<string> Asked { get; } = [];

    /// <param name="pages">The folder docs/login.</param>
    public StandInLogins(string? pages = null)
    {
        _pages = pages;
        _listener.Start();
        Address = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _ = Task.Run(async () =>
        {
            try { while (true) { var c = await _listener.AcceptTcpClientAsync(); _ = Task.Run(() => Answer(c)); } }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { }
        });
    }

    private async Task Answer(TcpClient c)
    {
        try
        {
            using (c)
            {
                await using var s = c.GetStream();
                using var r = new StreamReader(s, Encoding.Latin1, false, 1024, true);
                if ((await r.ReadLineAsync())?.Split(' ') is not [_, var target, _]) return;
                var (length, bearer) = (0, "");
                while (await r.ReadLineAsync() is { Length: > 0 } line)
                {
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line[15..]);
                    if (line.StartsWith("Authorization: Bearer ", StringComparison.OrdinalIgnoreCase)) bearer = line[22..];
                }
                var body = new char[length];
                if (length > 0) await r.ReadBlockAsync(body); // With nothing to read it would wait for ever.
                var (status, type, said) = Say(target, new string(body), bearer);
                var bytes = Encoding.UTF8.GetBytes(type == "to" ? "" : said);
                await s.WriteAsync(Encoding.Latin1.GetBytes($"HTTP/1.1 {status} x\r\n{(type == "to" ? "Location: " + said : "Content-Type: " + type)}\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"));
                await s.WriteAsync(bytes);
            }
        }
        catch (Exception e) when (e is IOException or SocketException) { }
    }

    private static Dictionary<string, string> Read(string query) => query.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p.ElementAtOrDefault(1)?.Replace('+', ' ') ?? ""));

    private (int Status, string Type, string Said) Say(string target, string body, string bearer)
    {
        var (path, asked) = target.Split('?', 2) is [var p, var q] ? (p, Read(q)) : (target, []);
        Asked.Enqueue(path);
        switch (path)
        {
            case "/google/keys" or "/apple/keys":
                var k = _rsa.ExportParameters(false);
                return (200, "application/json", JsonSerializer.Serialize(new { keys = new[] { new { kty = "RSA", kid = "one", alg = "RS256", use = "sig", n = Base64Url.EncodeToString(k.Modulus), e = Base64Url.EncodeToString(k.Exponent) } } }));
            case "/google/auth" or "/apple/auth" or "/discord/auth":
                var back = asked.GetValueOrDefault("redirect_uri");
                if (back != Address + "/login/" && back != Address + "/login/phone/") return (400, "text/plain", "redirect_uri_mismatch");
                var service = path.Split('/')[1];
                if (asked.GetValueOrDefault("client_id") != "app-" + service) return (400, "text/plain", "invalid_client");
                var state = Uri.EscapeDataString(asked.GetValueOrDefault("state", ""));
                if (Who == "") return (302, "to", $"{back}{(service == "discord" ? '?' : '#')}state={state}&error=access_denied");
                if (service != "discord") return (302, "to", $"{back}#state={state}&id_token={Statement(service, Who, asked["nonce"])}{(service == "apple" ? "&code=unused" : "")}");
                if (asked.GetValueOrDefault("code_challenge_method") != "S256" || asked.GetValueOrDefault("response_type") != "code") return (400, "text/plain", "invalid_request");
                var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
                _codes[code] = (Who, asked["code_challenge"], back);
                return (302, "to", $"{back}?code={code}&state={state}");
            case "/discord/oauth2/token":
                var form = Read(body);
                if (!_codes.TryRemove(form.GetValueOrDefault("code", ""), out var was) || was.Back != form.GetValueOrDefault("redirect_uri") || form.GetValueOrDefault("client_id") != "app-discord"
                    || Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(form.GetValueOrDefault("code_verifier", "")))) != was.Challenge) return (400, "application/json", """{"error":"invalid_grant"}""");
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
                _tokens[token] = was.Who;
                return (200, "application/json", JsonSerializer.Serialize(new { access_token = token, token_type = "Bearer", scope = "identify" }));
            case "/discord/users/@me":
                return _tokens.TryGetValue(bearer, out var who) ? (200, "application/json", JsonSerializer.Serialize(new { id = who, username = "somebody" })) : (401, "application/json", "{}");
        }
        if (_pages is null || !path.StartsWith("/login/", StringComparison.Ordinal) || path.Contains("..")) return (404, "text/plain", "");
        var file = Path.Combine(_pages, path[7..].Replace('/', Path.DirectorySeparatorChar) + (path.EndsWith('/') ? "index.html" : ""));
        return File.Exists(file) ? (200, Path.GetExtension(file) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", _ => "text/css; charset=utf-8" }, File.ReadAllText(file)) : (404, "text/plain", "");
    }

    /// <summary>What Google or Apple would sign.</summary>
    public string Statement(string service, string who, string nonce, string? aud = null, string? iss = null, int minutes = 60, RSA? key = null, string alg = "RS256")
    {
        static string B(string s) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(s));
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var text = B(JsonSerializer.Serialize(new { alg, kid = "one" })) + "." + B(JsonSerializer.Serialize(new { iss = iss ?? (service == "apple" ? "https://appleid.apple.com" : "https://accounts.google.com"), aud = aud ?? "app-" + service, sub = who, nonce, iat = now - 3600 + Math.Min(0, minutes) * 60, exp = now + minutes * 60 }));
        return text + "." + (alg == "none" ? "" : Base64Url.EncodeToString((key ?? _rsa).SignData(Encoding.ASCII.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));
    }

    public void Dispose() { _listener.Stop(); _rsa.Dispose(); }
}
