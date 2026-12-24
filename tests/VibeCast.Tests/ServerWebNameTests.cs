using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The name by which phones reach the server without a warning. DuckDNS and Let's Encrypt are stand-ins here, so nothing goes out.</summary>
public class ServerWebNameTests : IDisposable
{
    /// <summary>
    /// Who signs the certificates, by another name in each run. Windows keeps what it has seen of them in the person's own store, and with many of
    /// one name it tries them all and gives up after 100 signatures. So those of this run are also taken out again.
    /// </summary>
    private static readonly string Signer = $"CN=Stand-in {Guid.NewGuid():N}";

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var store = new X509Store(StoreName.CertificateAuthority, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadWrite);
        foreach (var c in store.Certificates.Where(c => c.Subject == Signer)) store.Remove(c);
    }

    private const string Token = "0a1b2c3d-1111-2222-3333-444455556666", Host = "my-home.duckdns.org";

    private static async Task<HttpStatusCode> Refused(Task asked) => (await Assert.ThrowsAsync<ServerRefused>(() => asked)).Status;
    private static byte[] Bytes(string text) => Convert.FromBase64String(text.Replace('-', '+').Replace('_', '/').PadRight((text.Length + 3) / 4 * 4, '='));

    /// <summary>Both services. It checks every signature, and that the DNS holds what proves the name.</summary>
    private sealed class Net : HttpMessageHandler
    {
        private const string At = "https://acme.test/";
        private readonly ECDsa _root = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private readonly HashSet<string> _nonces = [];
        private ECDsa? _account;
        private string _print = "", _chain = "";
        private bool _proven, _lost;
        private int _made;
        public string? Txt;
        public List<string> Ips { get; } = [];
        public bool Refuses, Proves = true;
        public TimeSpan Lasts = TimeSpan.FromDays(90);
        public int Orders;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
        {
            var url = ask.RequestUri!;
            if (url.Host == "www.duckdns.org") return Duck(url);
            Assert.StartsWith(At, url.ToString());
            Assert.NotEmpty(ask.Headers.UserAgent);
            var what = url.AbsolutePath[1..];
            if (what == "directory") return Say(new { newNonce = At + "nonce", newAccount = At + "account", newOrder = At + "order" });
            if (what == "nonce") return Say(new { });

            Assert.Equal("application/jose+json", ask.Content!.Headers.ContentType!.ToString());
            var all = JsonDocument.Parse(await ask.Content.ReadAsStringAsync(stop)).RootElement;
            string Of(string name) => all.GetProperty(name).GetString()!;
            var top = JsonDocument.Parse(Bytes(Of("protected"))).RootElement;
            Assert.Equal(url.ToString(), top.GetProperty("url").GetString());
            Assert.True(_nonces.Remove(top.GetProperty("nonce").GetString()!));
            if (!_lost) { _lost = true; return Say(new { type = "urn:ietf:params:acme:error:badNonce" }, HttpStatusCode.BadRequest); } // As it happens now and then.
            if (what == "account")
            {
                var k = top.GetProperty("jwk");
                string K(string n) => k.GetProperty(n).GetString()!;
                _account = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = Bytes(K("x")), Y = Bytes(K("y")) } });
                _print = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($$"""{"crv":"P-256","kty":"EC","x":"{{K("x")}}","y":"{{K("y")}}"}"""))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            }
            else Assert.Equal(At + "me", top.GetProperty("kid").GetString());
            Assert.True(_account!.VerifyData(Encoding.ASCII.GetBytes($"{Of("protected")}.{Of("payload")}"), Bytes(Of("signature")), HashAlgorithmName.SHA256));
            var said = Of("payload") is { Length: > 0 } p ? JsonDocument.Parse(Bytes(p)).RootElement : default;

            switch (what)
            {
                case "account": Assert.True(said.GetProperty("termsOfServiceAgreed").GetBoolean()); return Say(new { status = "valid" }, HttpStatusCode.Created, "me");
                case "order":
                    Orders++;
                    (_proven, _chain) = (false, "");
                    Assert.Equal(Host, said.GetProperty("identifiers")[0].GetProperty("value").GetString());
                    return Say(Order(), HttpStatusCode.Created, "order/1");
                case "order/1": return Say(Order());
                case "proof": return Say(new { status = _proven ? "valid" : Proves ? "pending" : "invalid", challenges = new[] { new { type = "http-01", token = "no", url = At + "no" }, new { type = "dns-01", token = "tok", url = At + "try" } } });
                case "try":
                    _proven = Proves && Txt == Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("tok." + _print))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                    Assert.True(_proven || !Proves);
                    return Say(new { status = "processing" });
                case "finish":
                    Assert.True(_proven);
                    Issue(Bytes(said.GetProperty("csr").GetString()!));
                    return Say(Order());
                case "certificate": return Answer(new StringContent(_chain));
                default: throw new InvalidOperationException(what);
            }
        }

        private object Order() => new { status = _chain.Length > 0 ? "valid" : _proven ? "ready" : "pending", authorizations = new[] { At + "proof" }, finalize = At + "finish", certificate = At + "certificate" };

        private void Issue(byte[] csr)
        {
            var now = DateTimeOffset.UtcNow;
            var top = new CertificateRequest(Signer, _root, HashAlgorithmName.SHA256);
            top.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var root = top.CreateSelfSigned(now.AddDays(-100), now.AddDays(100));
            var ask = CertificateRequest.LoadSigningRequest(csr, HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);
            using var made = ask.Create(root, now.AddHours(-1), now + Lasts, [1, 2, (byte)++_made]);
            _chain = made.ExportCertificatePem() + "\n" + root.ExportCertificatePem() + "\n";
        }

        private HttpResponseMessage Duck(Uri url)
        {
            var q = System.Web.HttpUtility.ParseQueryString(url.Query);
            if (Refuses || q["domains"] != "my-home" || q["token"] != Token) return Answer(new StringContent("KO"));
            if (q["clear"] == "true") Txt = null;
            else if (q["txt"] is { } t) Txt = t;
            else Ips.Add(q["ip"]!);
            return Answer(new StringContent("OK"));
        }

        private HttpResponseMessage Say(object what, HttpStatusCode status = HttpStatusCode.OK, string? at = null)
        {
            var r = Answer(new StringContent(JsonSerializer.Serialize(what)), status);
            if (at is not null) r.Headers.Location = new(At + at);
            return r;
        }
        private HttpResponseMessage Answer(HttpContent content, HttpStatusCode status = HttpStatusCode.OK)
        {
            var r = new HttpResponseMessage(status) { Content = content };
            var nonce = Guid.NewGuid().ToString("N");
            _nonces.Add(nonce);
            r.Headers.Add("Replay-Nonce", nonce);
            return r;
        }
    }

    private static WebName Made(string folder, Net net, Func<IPAddress?> ip, bool loops = true) => new(folder, ip, (_, _, _) => Task.FromResult(loops), net, "https://acme.test/directory", TimeSpan.FromMilliseconds(1));

    [Fact]
    public async Task A_name_gets_its_certificate_keeps_it_and_renews_it_in_time()
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-name").FullName;
        var net = new Net();
        IPAddress ip = new([203, 0, 113, 7]);
        using (var web = Made(folder, net, () => ip))
        {
            Assert.Null(web.State);
            Assert.NotNull(await web.Set("not a name", Token, default));
            Assert.NotNull(await web.Set("my-home&token=x", Token, default)); // Nothing gets into the address that way.
            Assert.NotNull(await web.Set("my-home", "abc", default));
            Assert.NotNull(await web.Set("my-home", Guid.NewGuid().ToString(), default));
            Assert.Null(web.State);

            Assert.Null(await web.Set(" https://My-Home.duckdns.org/ ", Token.ToUpperInvariant(), default));
            Assert.Equal((Host, WebNameState.Working), (web.State!.Name, web.State.Is));
            Assert.Null(web.Host);
            await web.Look(default);
            Assert.Equal((WebNameState.Ready, null), (web.State.Is, web.State.Why));
            Assert.Equal(Host, web.Host);
            Assert.Equal(("https://my-home.duckdns.org:30053", "https://my-home.duckdns.org:30053"), (web.Link(true, 30053), web.Link(false, 30053)));
            Assert.Null(net.Txt); // Tidied up.
            Assert.True(web.For("MY-HOME.duckdns.org")!.TargetCertificate.MatchesHostname(Host));
            Assert.Null(web.For("192.168.1.5"));
            Assert.Null(web.For(null));

            // A new address is told once, and a certificate with much time left stays.
            ip = new([203, 0, 113, 8]);
            await web.Look(default);
            await web.Look(default);
            Assert.Equal(["203.0.113.7", "203.0.113.8"], net.Ips);
            Assert.Equal(1, net.Orders);
        }

        // A router that lets nobody in from inside: phones at home use the address there, and the others the name.
        using (var blocked = Made(folder, net, () => ip, false))
        {
            await blocked.Look(default);
            Assert.Null(blocked.Link(true, 30053));
            Assert.NotNull(blocked.Link(false, 30053));
            Assert.True(WebName.Inside("192.168.1.5"));
            Assert.False(WebName.Inside("203.0.113.7"));
            Assert.False(WebName.Inside("home.example"));
        }

        // After a new start it's there at once.
        using (var again = Made(folder, net, () => ip))
        {
            Assert.Equal(Host, again.Host);
            await again.Look(default);
            Assert.Equal(1, net.Orders);
            again.Clear();
            Assert.Null(again.Host);
            Assert.Empty(Directory.GetFiles(folder));
        }

        // One with little time left is renewed.
        net.Lasts = TimeSpan.FromMinutes(20); // Of an hour and twenty minutes.
        using var late = Made(folder, net, () => ip);
        Assert.Null(await late.Set("my-home", Token, default));
        await late.Look(default);
        Assert.Equal(2, net.Orders);
        net.Lasts = TimeSpan.FromDays(45);
        await late.Look(default);
        Assert.Equal(3, net.Orders);
        await late.Look(default);
        Assert.Equal(3, net.Orders);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task What_goes_wrong_is_said_without_the_token()
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-name").FullName;
        var net = new Net { Proves = false };
        using var web = Made(folder, net, () => null);
        Assert.Null(await web.Set("my-home", Token, default));
        await web.Look(default);
        Assert.Equal(WebNameState.Failed, web.State!.Is);
        Assert.Null(web.Host);
        net.Refuses = true;
        await Task.Delay(100); // Longer than it waits after a failure here.
        await web.Look(default);
        Assert.Contains("DuckDNS", web.State.Why);
        Assert.DoesNotContain(Token, JsonSerializer.Serialize(web.State));
        Assert.DoesNotContain(Token, new WebNameAsk("my-home", Token).ToString());
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Only_who_asks_for_the_name_gets_its_certificate_and_only_admins_may_set_it()
    {
        var server = new RunningServer();
        // What an earlier start left behind.
        using (var web = Made(server.Data, new Net(), () => null))
        {
            await web.Set("my-home", Token, default);
            await web.Look(default);
        }
        await server.InitializeAsync();
        try
        {
            async Task<string> Shown(string name)
            {
                using var line = new TcpClient();
                await line.ConnectAsync(IPAddress.Loopback, int.Parse(server.Address.Split(':')[1]));
                string? found = null;
                await using var safe = new SslStream(line.GetStream(), false, (_, c, _, _) => { found = ((X509Certificate2)c!).GetNameInfo(X509NameType.DnsName, false); return true; });
                await safe.AuthenticateAsClientAsync(name);
                return found!;
            }
            Assert.Equal(Host, await Shown(Host));
            Assert.Equal("VibeCast server", await Shown("localhost"));

            using var ann = new ServerClient(server.Address);
            await ann.Join("Living room", await server.Setup());
            await ann.Add(new("Ann", "fox", 3));
            var admin = await ann.Admin();
            Assert.False(admin.MayWebName); // Not open to the internet, so phones couldn't come by it.
            Assert.Equal(HttpStatusCode.Conflict, await Refused(ann.WebName(new("my-home", Token))));
            using var ben = new ServerClient(server.Address);
            await ben.Join("Ben's PC", (await ann.Invite(new InviteAsk(Level.Member))).Code);
            await ben.Add(new("Ben", "bear", 1));
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.WebName(new("my-home", Token))));
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.WebName(null)));
            Assert.Null((await ann.WebName(null)).WebName);
            Assert.Equal("VibeCast server", await Shown(Host));
        }
        finally { await server.DisposeAsync(); }
    }
}
