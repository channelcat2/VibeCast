using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VibeCast.Server;

/// <summary>What went wrong, in words for people. It never holds an address, for the one of DuckDNS has the token in it.</summary>
internal sealed class WebNameTrouble(string why) : Exception(why);

/// <summary>Gets a certificate that every phone trusts from Let's Encrypt, for a name that is proven with an entry in the DNS (RFC 8555). So no port has to be open for it.</summary>
internal sealed class Acme(HttpClient http, string directory, ECDsa account)
{
    private const int MostTries = 60;
    private JsonElement _all;
    private string? _nonce, _me;

    private static string Text(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string Text(string s) => Text(Encoding.UTF8.GetBytes(s));

    /// <summary>The public part of the key, with its fields in the order that the thumbprint needs.</summary>
    private JsonObject Key()
    {
        var q = account.ExportParameters(false).Q;
        return new() { ["crv"] = "P-256", ["kty"] = "EC", ["x"] = Text(q.X), ["y"] = Text(q.Y) };
    }

    /// <param name="prove">Puts this text into the DNS and returns once it can be seen there.</param>
    /// <returns>The certificate and those between it and the root, as text, and its key.</returns>
    public async Task<(string Chain, ECDsa Key)> Order(string host, Func<string, Task> prove, TimeSpan between, CancellationToken stop)
    {
        using (var r = await http.GetAsync(directory, stop)) _all = JsonDocument.Parse(await Read(r, stop)).RootElement;
        // Whoever sets the name agrees to the terms, which the page in VibeCast says.
        _me = (await Ask(_all.GetProperty("newAccount").GetString()!, new JsonObject { ["termsOfServiceAgreed"] = true }, stop)).At ?? throw new WebNameTrouble("Let's Encrypt gave no account.");
        var (order, where) = await Ask(_all.GetProperty("newOrder").GetString()!, new JsonObject { ["identifiers"] = new JsonArray(new JsonObject { ["type"] = "dns", ["value"] = host }) }, stop);
        if (where is null) throw new WebNameTrouble("Let's Encrypt took no order.");
        foreach (var a in order.GetProperty("authorizations").EnumerateArray())
        {
            var one = (await Ask(a.GetString()!, null, stop)).Said;
            if (one.GetProperty("status").GetString() == "valid") continue; // It was proven not long ago.
            var way = one.GetProperty("challenges").EnumerateArray().First(c => c.GetProperty("type").GetString() == "dns-01");
            await prove(Text(SHA256.HashData(Encoding.UTF8.GetBytes($"{way.GetProperty("token").GetString()}.{Text(SHA256.HashData(Encoding.UTF8.GetBytes(Key().ToJsonString())))}"))));
            await Ask(way.GetProperty("url").GetString()!, new JsonObject(), stop);
            await Until(a.GetString()!, "valid", between, stop);
        }
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(host);
            var ask = new CertificateRequest("", key, HashAlgorithmName.SHA256);
            ask.CertificateExtensions.Add(names.Build());
            await Ask((await Until(where, "ready", between, stop)).GetProperty("finalize").GetString()!, new JsonObject { ["csr"] = Text(ask.CreateSigningRequest()) }, stop);
            var done = await Until(where, "valid", between, stop);
            using var r = await Post(done.GetProperty("certificate").GetString()!, null, stop);
            return (await Read(r, stop), key);
        }
        catch { key.Dispose(); throw; }
    }

    private async Task<JsonElement> Until(string where, string state, TimeSpan between, CancellationToken stop)
    {
        for (var n = 0; n < MostTries; n++)
        {
            var now = (await Ask(where, null, stop)).Said;
            var is_ = now.GetProperty("status").GetString();
            if (is_ == state || is_ == "valid") return now;
            if (is_ is "invalid" or "deactivated" or "expired" or "revoked") throw new WebNameTrouble("Let's Encrypt couldn't confirm the name. VibeCast tries again later.");
            await Task.Delay(between, stop);
        }
        throw new WebNameTrouble("Let's Encrypt took too long. VibeCast tries again later.");
    }

    private async Task<(JsonElement Said, string? At)> Ask(string url, JsonObject? body, CancellationToken stop)
    {
        using var r = await Post(url, body, stop);
        return (JsonDocument.Parse(await Read(r, stop)).RootElement, r.Headers.Location?.ToString());
    }

    /// <summary>Everything is asked with a signature. Without a body it only reads.</summary>
    private async Task<HttpResponseMessage> Post(string url, JsonObject? body, CancellationToken stop)
    {
        for (var tries = 0; ; tries++)
        {
            if (_nonce is null)
            {
                using var head = await http.SendAsync(new(HttpMethod.Head, _all.GetProperty("newNonce").GetString()), stop);
                Nonce(head);
            }
            var top = new JsonObject { ["alg"] = "ES256", ["nonce"] = _nonce, ["url"] = url };
            if (_me is null) top["jwk"] = Key(); else top["kid"] = _me;
            _nonce = null; // Each is good once.
            var (first, second) = (Text(top.ToJsonString()), body is null ? "" : Text(body.ToJsonString()));
            var signed = new JsonObject { ["protected"] = first, ["payload"] = second, ["signature"] = Text(account.SignData(Encoding.ASCII.GetBytes($"{first}.{second}"), HashAlgorithmName.SHA256)) };
            using var content = new StringContent(signed.ToJsonString());
            content.Headers.ContentType = new MediaTypeHeaderValue("application/jose+json");
            var r = await http.PostAsync(url, content, stop);
            Nonce(r);
            if (r.StatusCode != HttpStatusCode.BadRequest || tries >= 3 || !(await r.Content.ReadAsStringAsync(stop)).Contains("badNonce")) return r;
            r.Dispose();
        }
    }
    private void Nonce(HttpResponseMessage r) { if (r.Headers.TryGetValues("Replay-Nonce", out var n)) _nonce = n.First(); }

    private static async Task<string> Read(HttpResponseMessage r, CancellationToken stop)
    {
        var said = await r.Content.ReadAsStringAsync(stop);
        if (r.IsSuccessStatusCode) return said;
        throw new WebNameTrouble(said.Contains("rateLimited") ? "Let's Encrypt gave out too many certificates for this name. VibeCast tries again later." : $"Let's Encrypt refused ({(int)r.StatusCode}). VibeCast tries again later.");
    }
}
