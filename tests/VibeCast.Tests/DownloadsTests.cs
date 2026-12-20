using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class DownloadsTests
{
    /// <summary>A stand-in for the request bot, over TLS with a certificate of its own.</summary>
    private sealed class FakeBot : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 _certificate;
        private readonly CancellationTokenSource _stop = new();
        public List<string> Asked { get; } = [];
        public string Token { get; } = "token-" + Guid.NewGuid().ToString("N");
        public string Address => $"127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        public string Pin => Convert.ToHexString(_certificate.GetCertHash(HashAlgorithmName.SHA256));

        public FakeBot()
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest("CN=overseerr-discord-bot", key, HashAlgorithmName.SHA256);
            using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            _certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null); // Windows wants the key from a PFX.
            _listener.Start();
            _ = Serve();
        }

        private async Task Serve()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
                catch (OperationCanceledException) { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    using (var tls = new SslStream(client.GetStream()))
                    {
                        try
                        {
                            await tls.AuthenticateAsServerAsync(_certificate);
                            await Answer(tls);
                        }
                        catch (Exception e) when (e is IOException or System.Security.Authentication.AuthenticationException) { }
                    }
                });
            }
        }

        private async Task Answer(Stream s)
        {
            var head = new StringBuilder();
            var one = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n") && await s.ReadAsync(one) == 1) head.Append((char)one[0]);
            var lines = head.ToString().Split("\r\n");
            var (method, path) = (lines[0].Split(' ')[0], lines[0].Split(' ')[1]);
            var length = lines.Select(l => l.Split(": ", 2)).Where(p => p.Length == 2 && p[0].Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Select(p => int.Parse(p[1])).FirstOrDefault();
            var body = new byte[length];
            await s.ReadExactlyAsync(body);
            var authorized = lines.Any(l => l == $"Authorization: Bearer {Token}");
            lock (Asked) Asked.Add($"{method} {path} {Encoding.UTF8.GetString(body)}");
            var (status, json) = (method, path) switch
            {
                ("GET", "/v1/hello") => (200, """{"name":"overseerr-discord-bot","api":1}"""),
                ("POST", "/v1/pair") => Encoding.UTF8.GetString(body).Contains("\"12345678") ? (200, $$"""{"token":"{{Token}}","addresses":["reelhound.example.com:30052","https://elsewhere.example.com/path?x=1"]}""") : (403, """{"error":"Wrong or expired code"}"""),
                _ when !authorized => (401, """{"error":"Not paired"}"""),
                ("GET", "/v1/home") => (200, """{"plexServer":"machine-1","rows":[{"id":"trending","title":"Trending","items":[{"type":"movie","id":603,"title":"The Matrix","year":"1999","poster":"/m.jpg","backdrop":"/b.jpg","rating":8.2,"genres":["Action"],"state":"available","plexKey":"42"}]},{"id":"soon","title":"Coming soon","items":[]}]}"""),
                ("GET", "/v1/progress") => (200, """{"items":[{"type":"tv","id":1399,"title":"Quiet Town","year":"2011","stage":"downloading","queue":"downloading","percent":0.42,"eta":4102444800,"quality":"WEBDL-1080p"}],"recent":[{"type":"movie","id":7,"title":"Arrived","year":"2024","stage":"available","quality":"4K","at":1}]}"""),
                ("POST", "/v1/recommend") => (200, """{"items":[{"type":"tv","id":9,"title":"Quiet Town","year":"2020","state":"none","genres":[]}]}"""),
                ("GET", "/v1/title/movie/603") => (200, """{"type":"movie","id":603,"title":"The Matrix","year":"1999","state":"available","plexKey":"42","minutes":136,"options":[{"id":"4k","label":"Upgrade to 4K"}]}"""),
                ("POST", "/v1/title/movie/603") => Encoding.UTF8.GetString(body).Contains("\"4k\"") ? (200, """{"ok":true}""") : (409, """{"error":"No longer offered"}"""),
                _ => (404, """{"error":"Not found"}"""),
            };
            var bytes = Encoding.UTF8.GetBytes(json);
            await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} X\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"));
            await s.WriteAsync(bytes);
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _certificate.Dispose();
        }
    }

    [Fact]
    public async Task LearnsWhereTheBotIsOutsideTheHome()
    {
        using var bot = new FakeBot();
        using var d = new Downloads(bot.Address, null);
        await d.HelloAsync();
        Assert.Equal(bot.Token, await d.PairAsync("123456780000", "Test"));
        Assert.Equal(["reelhound.example.com:30052"], d.Outside); // Never an address with a path or a query.
        Assert.Empty(await d.WhereAsync()); // A bot from before that has no /v1/info.
    }

    [Theory]
    [InlineData("0000271A", "0010")]
    [InlineData("FFFFFFFF00", "7295")]
    [InlineData("12", null)]
    [InlineData(null, null)]
    public void ChecksTheDigitsOfTheCertificate(string? pin, string? digits) => Assert.Equal(digits, Downloads.CheckDigits(pin));

    [Theory]
    [InlineData("192.168.1.136", "192.168.1.136:30052")]
    [InlineData("reelhound.example.com:443", "reelhound.example.com:443")]
    [InlineData("https://reelhound.example.com", "reelhound.example.com:443")]
    [InlineData("https://reelhound.example.com:8443/", "reelhound.example.com:8443")]
    [InlineData("http://reelhound.example.com", null)]
    [InlineData("https://user@reelhound.example.com", null)]
    [InlineData("reelhound.example.com/v1", null)]
    [InlineData("", null)]
    public void ReadsAddresses(string typed, string? address) => Assert.Equal(address, Downloads.ParseAddress(typed));

    [Fact]
    public void LooksThroughTheVpnOnTheUsualHomeNetworks()
    {
        var nets = Downloads.CommonNetworks();
        Assert.Contains(((uint)192 << 24 | 168 << 16 | 1 << 8, 24), nets);
        Assert.All(nets, n => Assert.Equal(24, n.Bits));
        Assert.Contains(Downloads.NearNetworks(["192.168.7.20:32400", "8.8.8.8"]), n => n == ((uint)192 << 24 | 168 << 16 | 7 << 8, 24));
        Assert.DoesNotContain(Downloads.NearNetworks(["8.8.8.8"]), n => n.Net >> 24 == 8);
    }

    [Fact]
    public async Task PairsAndLearnsTheCertificate()
    {
        using var bot = new FakeBot();
        using var d = new Downloads(bot.Address, null);
        await d.HelloAsync();
        Assert.Equal(bot.Pin, d.Pin);
        Assert.Null(await d.PairAsync("00000000", "Test"));
        Assert.Equal(bot.Token, await d.PairAsync("12345678", "Test"));

        var home = await d.HomeAsync();
        Assert.Equal("machine-1", home.PlexServer);
        Assert.Equal("The Matrix", home.Rows[0].Items[0].Title);
        Assert.Equal("42", home.Rows[0].Items[0].PlexKey);
        var list = await d.ProgressAsync();
        var progress = Assert.Single(list.Items);
        var arrived = Assert.Single(list.Recent!).ToItem();
        Assert.Equal(("Arrived", "In your Plex"), (arrived.Title, arrived.Found!.Note));
        Assert.Equal(0.42, progress.Percent);
        Assert.Equal("Downloading 42%", progress.Short);
        Assert.Equal("Quiet Town", Assert.Single(await d.RecommendAsync([new Seed("movie", 603, null), new Seed(null, null, "Dark")])).Title);
        Assert.Contains(bot.Asked, a => a.StartsWith("POST /v1/recommend") && a.Contains("\"id\":603") && a.Contains("\"title\":\"Dark\"") && !a.Contains("null"));
        var title = await d.TitleAsync("movie", 603);
        Assert.Equal("Upgrade to 4K", Assert.Single(title.Options!).Label);
        Assert.Null(await d.ActAsync("movie", 603, "4k"));
        Assert.Contains("no longer on offer", await d.ActAsync("movie", 603, "1080p"));
    }

    [Fact]
    public async Task WithoutTheTokenNothingButHelloAnswers()
    {
        using var bot = new FakeBot();
        using var d = new Downloads(bot.Address, null, "wrong");
        await d.HelloAsync();
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => d.HomeAsync());
        Assert.Contains("no longer knows this PC", Downloads.Why(e));
    }

    [Fact]
    public async Task SendsNothingToAnotherCertificate()
    {
        using var bot = new FakeBot();
        using var other = new FakeBot();
        using var d = new Downloads(other.Address, bot.Pin, bot.Token); // As if something else took the NAS's address.
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => d.HomeAsync());
        Assert.Contains("did not trust it", Downloads.Why(e));
        Assert.Empty(other.Asked);
        Assert.Equal(bot.Pin, d.Pin);
    }

    [Fact]
    public async Task FollowsTheNasToItsNewAddress()
    {
        using var bot = new FakeBot();
        using var d = new Downloads("127.0.0.1:1", bot.Pin, bot.Token) { Elsewhere = () => ["127.0.0.1:2", bot.Address] }; // The router gave the NAS another address.
        var moved = 0;
        d.Moved += () => moved++;
        Assert.Equal("The Matrix", (await d.HomeAsync()).Rows[0].Items[0].Title);
        Assert.Equal(bot.Address, d.Address);
        Assert.Equal(1, moved);
        Assert.Null(await d.ActAsync("movie", 603, "4k")); // Now straight there, with its body.
        Assert.Equal(1, moved);
        Assert.Contains(bot.Asked, a => a.StartsWith("POST /v1/title/movie/603") && a.Contains("\"4k\""));
    }

    [Fact]
    public async Task DoesNotFollowToAnotherCertificate()
    {
        using var bot = new FakeBot();
        using var other = new FakeBot();
        using var d = new Downloads("127.0.0.1:1", bot.Pin, bot.Token) { Elsewhere = () => [other.Address] };
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => d.HomeAsync());
        Assert.Contains("did not trust it", Downloads.Why(e));
        Assert.Empty(other.Asked);
        Assert.Equal("127.0.0.1:1", d.Address);
    }

    [Theory]
    [InlineData("http://192.168.1.136:32400", "192.168.1.136")]
    [InlineData("https://192-168-1-136.0123456789abcdef.plex.direct:32400", "192.168.1.136")]
    [InlineData("https://nas.example.com:32400", null)]
    [InlineData("https://evil-host.plex.direct:32400", null)]
    [InlineData(null, null)]
    public void FindsTheNasFromPlex(string? plex, string? host) => Assert.Equal(host, Downloads.HostOf(plex));

    [Theory]
    [InlineData("/abc_DEF-1.jpg", "https://image.tmdb.org/t/p/w500/abc_DEF-1.jpg")]
    [InlineData("//evil.example/x.jpg", null)]
    [InlineData("/../x.jpg", null)]
    [InlineData("/x.jpg?y=1", null)]
    [InlineData("https://evil.example/x.jpg", null)]
    [InlineData(null, null)]
    public void PicturesOnlyComeFromTmdb(string? file, string? url) => Assert.Equal(url, FoundTitle.Picture(file, "w500"));

    [Fact]
    public void TitlesLookLikePlexOnesButAreNot()
    {
        var item = new FoundTitle { Type = "tv", Id = 1399, Title = "Quiet Town", Year = "2011", Poster = "/p.jpg", State = "requested" }.ToItem();
        Assert.Equal("show", item.Type);
        Assert.Equal("tmdb:tv:1399", item.RatingKey);
        Assert.Null(item.Web);
        Assert.NotNull(item.Found);
        Assert.Equal("Requested", item.DisplaySubtitle);
        Assert.StartsWith("https://image.tmdb.org/", item.Thumb);
        var downloading = new DownloadProgress { Type = "movie", Id = 1, Title = "A", Stage = "downloading", Percent = 0.5, Eta = 1000 + 7200, Quality = "Bluray-2160p" };
        Assert.Equal("Downloading 50%   ·   about 2 hours left   ·   Bluray-2160p", downloading.Describe(1000));
        Assert.Equal(0.5, downloading.ToItem().Progress);
    }

    [Fact]
    public async Task PlexTitlesCarryTheirTmdbNumber()
    {
        using var plex = new FakePlex(movies: 3);
        using var http = new HttpClient();
        var server = new PlexServer(http, "client", plex.Url, "token");
        Assert.Equal(1, (await server.GetItemAsync("1"))?.TmdbId);
        Assert.Equal(1399, (await server.GetItemAsync("5000"))?.TmdbId);
    }
}
