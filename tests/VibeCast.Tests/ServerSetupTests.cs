using System.Net;
using System.Security.Cryptography;
using System.Text;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>From a new server to one with an owner that other houses reach.</summary>
public class ServerSetupTests : ServerTestsShared
{
    private static async Task<string> Why(Task asked) => (await Assert.ThrowsAsync<ServerRefused>(() => asked)).Message;
    private static string Other(string code) => code == "123456" ? "123457" : "123456";

    [Fact]
    public async Task Nobody_owns_a_new_server_without_its_setup_code()
    {
        using var stranger = new ServerClient(_server.Address);
        var hello = await stranger.Hello();
        Assert.True(hello.Setup && hello.Claimed && !hello.Open); // "Claimed" has an older VibeCast ask for the six digits.
        Assert.Contains("needs its setup code", await Why(stranger.Join("Stranger", null)));

        // The page for browsers says where the code is, and not what it is.
        using var http = new HttpClient(new SocketsHttpHandler { SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true } });
        var code = await _server.Setup();
        var page = await http.GetStringAsync($"https://{_server.Address}/");
        Assert.Contains("setup-code.txt", page);
        Assert.DoesNotContain(code, page.Replace(" ", ""));

        // Trying it out ends it, and the next one is another.
        for (var i = 0; i < 5; i++) Assert.Contains("isn't the setup code", await Why(stranger.Join("Stranger", Other(code))));
        Assert.NotEqual(HttpStatusCode.OK, await Refused(stranger.Join("Stranger", code)));
        var next = (await _server.Ask("invite")).Said.Split('\n')[0].Trim().Replace(" ", "");
        Assert.Equal(next, await _server.Setup());

        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", next);
        Assert.True((await owner.Add(new("Ann", "fox", 0))).People.Single().Owner);
        Assert.False((await stranger.Hello()).Setup);
        Assert.False(File.Exists(Path.Combine(_server.Data, "setup-code.txt")));
        Assert.DoesNotContain("setup-code.txt", await http.GetStringAsync($"https://{_server.Address}/"));
    }

    [Fact]
    public async Task Somebody_who_never_said_who_they_are_does_not_keep_the_server()
    {
        using var gone = new ServerClient(_server.Address);
        await gone.Join("Gone", await _server.Setup());
        Assert.False(File.Exists(Path.Combine(_server.Data, "setup-code.txt"))); // It lets in one.
        await _server.Stop();
        await _server.Start();
        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", await _server.Setup());
        Assert.True((await owner.Add(new("Ann", "fox", 0))).People.Single().Owner);
    }

    [Fact]
    public async Task A_code_from_the_installer_counts_for_some_minutes()
    {
        var file = Path.Combine(_server.Data, "setup-code.txt");
        var code = ServerInvite.Make(null);
        await _server.Stop();
        File.WriteAllText(file, code);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-11));
        await _server.Start();
        Assert.Equal(6, (await _server.Setup()).Length);

        await _server.Stop();
        File.WriteAllText(file, code);
        await _server.Start();
        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", code);
        Assert.True((await owner.Add(new("Ann", "fox", 0))).People.Single().Owner);
    }

    [Fact]
    public async Task The_owner_opens_it_to_other_houses()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        await ann.Add(new("Ann", "fox", 0));
        var (ben, _) = await Come(ann, "Ben", Level.Admin);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Remote(true)));
        Assert.False((await ann.Admin()).Remote);
        Assert.Equal(HttpStatusCode.Conflict, await Refused(ann.Reach()));

        var digits = (await ann.Invite()).Code;
        Assert.Equal(6, digits.Length);
        var after = await ann.Remote(true);
        Assert.True(after is { Remote: true, MayWebName: true });
        using var stranger = new ServerClient(_server.Address);
        Assert.True((await stranger.Hello()).Open);
        // Six digits could be tried out from the internet.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(stranger.Join("Stranger", digits)));
        Assert.Equal(ServerReach.Unknown, (await ben.Reach()).Is); // It only answers this PC here, so it asks nobody.
        var invite = (await ann.Invite()).Code;
        Assert.Equal(ServerInvite.Length, invite.Length);

        await _server.Stop();
        await _server.Start();
        Assert.True((await stranger.Hello()).Open);
        await stranger.Join("Friend", invite);

        Assert.False((await ann.Remote(false)).Remote);
        Assert.False((await stranger.Hello()).Open);
        ben.Dispose();
    }

    [Fact]
    public async Task What_is_in_the_way_of_starting_is_said_plainly()
    {
        var (code, said) = await _server.Ask();
        Assert.Equal(1, code);
        Assert.Contains($"Port {_server.Address.Split(':')[1]} is in use", said);
        Assert.DoesNotContain("   at ", said);
        // And the one that runs still answers whoever is at its computer.
        Assert.Equal(0, (await _server.Ask("invite")).Code);
    }
}

public class ServerReachTests
{
    private sealed class Net(Func<HttpResponseMessage> say) : HttpMessageHandler
    {
        public int Asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
        {
            Assert.Equal("https://ifconfig.co/port/30053", ask.RequestUri!.ToString());
            Asked++;
            return Task.FromResult(say());
        }
    }

    [Theory]
    [InlineData("""{"ip":"203.0.113.7","port":30053,"reachable":true}""", false, "yes")]
    [InlineData("""{"ip":"203.0.113.7","port":30053,"reachable":false}""", true, "no")]
    [InlineData("""{"ip":"203.0.113.9","port":30053,"reachable":true}""", false, "unknown")] // Another router than the one of the name.
    [InlineData("""{"ip":"203.0.113.9","port":30053,"reachable":false}""", true, "yes")]
    [InlineData("busy", true, "yes")]
    [InlineData("[]", false, "unknown")]
    [InlineData(null, false, "unknown")]
    public async Task Asks_from_outside(string? answer, bool meets, string expected)
    {
        var net = new Net(() => answer is null ? new(HttpStatusCode.TooManyRequests) : new(HttpStatusCode.OK) { Content = new StringContent(answer) });
        var reach = new Reach(() => Task.FromResult<IPAddress?>(IPAddress.Parse("203.0.113.7")), () => "203.0.113.7:30053", () => 30053, (_, _, _) => Task.FromResult(meets), net);
        var got = await reach.Look("192.168.1.20", default);
        Assert.Equal(expected, got.Is);
        await reach.Look(null, default);
        Assert.Equal(1, net.Asked); // Once a minute is enough.
        if (expected == "no") Assert.Contains("forward TCP port 30053 to 192.168.1.20", got.Text);
    }

    [Fact]
    public async Task Knows_when_there_is_no_internet() =>
        Assert.Equal(ServerReach.Offline, (await new Reach(() => Task.FromResult<IPAddress?>(null), () => null, () => 30053, (_, _, _) => Task.FromResult(false), new Net(() => throw new HttpRequestException())).Look(null, default)).Is);
}

public class ServerUpdateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("vibecast-update").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public async Task The_service_of_Windows_takes_the_place_of_its_own_file()
    {
        var (now, bytes) = (Path.Combine(_folder, "VibeCast.Server.exe"), Encoding.ASCII.GetBytes("the new one"));
        File.WriteAllText(now, "the old one");
        using var web = new HttpListener();
        int port;
        using (var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0)) { l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; }
        var at = $"http://127.0.0.1:{port}/";
        web.Prefixes.Add(at);
        web.Start();
        var sum = "00";
        _ = Task.Run(async () =>
        {
            while (web.IsListening)
            {
                var c = await web.GetContextAsync();
                await c.Response.OutputStream.WriteAsync(c.Request.Url!.AbsolutePath == "/exe" ? bytes : Encoding.UTF8.GetBytes($$"""{"tag_name":"v99.0.0","assets":[{"name":"VibeCast.Server.zip","browser_download_url":"{{at}}zip"},{"name":"VibeCastServer-win-Setup.exe","digest":"sha256:{{sum}}","browser_download_url":"{{at}}exe"}]}"""));
                c.Response.Close();
            }
        });
        var updater = new Updater(_folder, at, () => true, () => { }) { Program = now };
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.Fetch(default)); // Not what was published.
        Assert.False(File.Exists(Path.Combine(_folder, "next.exe")));
        sum = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.True(await updater.Fetch(default));
        updater.Swap(now);
        Assert.Equal("the new one", File.ReadAllText(now));
        Assert.Equal("the old one", File.ReadAllText(now + ".old"));
    }
}
