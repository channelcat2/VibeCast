using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The real server, started as a program of its own on a free port.</summary>
public sealed class RunningServer : IAsyncLifetime
{
    public string Data { get; } = Directory.CreateTempSubdirectory("vibecast-server").FullName;
    public string Address { get; private set; } = "";
    private Process? _process;

    public async Task InitializeAsync()
    {
        using (var l = new TcpListener(IPAddress.Loopback, 0)) { l.Start(); Address = $"127.0.0.1:{((IPEndPoint)l.LocalEndpoint).Port}"; }
        await Start();
    }

    public async Task Start()
    {
        var info = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "VibeCast.Server.dll")]) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        (info.Environment["VIBECAST_SERVER_DATA"], info.Environment["VIBECAST_SERVER_PORT"], info.Environment["VIBECAST_SERVER_NAME"]) = (Data, Address.Split(':')[1], "Test home");
        _process = Process.Start(info)!;
        var line = await _process.StandardOutput.ReadLineAsync();
        Assert.Contains("is ready", line);
    }

    public async Task Stop()
    {
        if (_process is not { } p) return;
        p.Kill();
        await p.WaitForExitAsync();
        p.Dispose();
        _process = null;
    }

    public async Task DisposeAsync()
    {
        await Stop();
        Directory.Delete(Data, true);
    }
}

public class ServerTests : IAsyncLifetime
{
    private readonly RunningServer _server = new();
    public Task InitializeAsync() => _server.InitializeAsync();
    public Task DisposeAsync() => _server.DisposeAsync();

    private static async Task<HttpStatusCode> Refused(Task asked) => (await Assert.ThrowsAsync<ServerRefused>(() => asked)).Status;

    [Fact]
    public async Task The_first_needs_no_code_and_the_next_do()
    {
        using var first = new ServerClient(_server.Address);
        Assert.False((await first.Hello()).Claimed);
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(first.State()));
        await first.Join("Living room", null);
        var state = await first.Add(new("  Ann\n Lee ", "fox", 3));
        var ann = Assert.Single(state.People);
        Assert.Equal(("Ann Lee", true, state.Me), (ann.Name, ann.Owner, ann.Id));

        using var second = new ServerClient(_server.Address);
        Assert.True((await second.Hello()).Claimed);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(second.Join("Bedroom", null)));
        var code = (await first.Invite()).Code;
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(second.Join("Bedroom", code == "123456" ? "123457" : "123456")));
        await second.Join("Bedroom", code);
        using var third = new ServerClient(_server.Address);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(third.Join("Kitchen", code))); // Good for one only.
        state = await second.Add(new("Ben", "bear", 1));
        Assert.Equal(2, state.People.Count);

        // Only one's own profile, and only the owner removes somebody.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(second.Change(ann.Id, new("Bad", "fox", 1))));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(second.Remove(ann.Id)));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(second.Change(state.Me!, new("  ", "fox", 1))));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(second.Change(state.Me!, new("Ben", "../x", 1))));
        Assert.Contains((await second.Change(state.Me!, new("Benny", "owl", 2))).People, p => p is { Name: "Benny", Face: "owl", Colour: 2 });
        await first.Remove(state.Me!);
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(second.State()));
    }

    [Fact]
    public async Task Everybody_sees_who_is_there()
    {
        using var a = new ServerClient(_server.Address);
        await a.Join("One", null);
        await a.Add(new("Ann", "fox", 0));
        using var b = new ServerClient(_server.Address);
        await b.Join("Two", (await a.Invite()).Code);
        var ben = (await b.Add(new("Ben", "bear", 0))).Me;

        using var wait = new CancellationTokenSource(10_000);
        using var live = new LiveSocket(await a.Open(wait.Token));
        async Task Until(Func<ServerState, bool> so) { while (true) if (await live.Receive(wait.Token) is { State: { } s } && so(s)) return; }
        await Until(s => s.People.Single(p => p.Id == s.Me).Online && !s.People.Single(p => p.Id == ben).Online);
        var other = new LiveSocket(await b.Open(wait.Token));
        await Until(s => s.People.All(p => p.Online));
        await other.Close();
        other.Dispose();
        await Until(s => !s.People.Single(p => p.Id == ben).Online);
    }

    [Fact]
    public async Task A_restart_keeps_people_and_the_certificate()
    {
        using var a = new ServerClient(_server.Address);
        var token = await a.Join("One", null);
        await a.Add(new("Ann", "fox", 0));
        await _server.Stop();
        await _server.Start();
        using var again = new ServerClient(_server.Address, a.Pin, token);
        Assert.Equal("Ann", Assert.Single((await again.State()).People).Name);
        using var wrong = new ServerClient(_server.Address, new string('0', 64), token);
        await Assert.ThrowsAsync<HttpRequestException>(() => wrong.State()); // Another certificate gets nothing.
        Assert.DoesNotContain(token, File.ReadAllText(Path.Combine(_server.Data, "server.json")));
        await again.Leave();
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(again.State()));
    }

    [Fact]
    public async Task A_new_version_is_put_beside_the_old_one()
    {
        using var web = new HttpListener();
        // The number after the one of the server may be in use.
        var free = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var at = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}/";
        free.Stop();
        web.Prefixes.Add(at);
        web.Start();
        using var zip = new MemoryStream();
        using (var z = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, true)) z.CreateEntry("VibeCast.Server.dll");
        var version = "v99.0.0";
        _ = Task.Run(async () =>
        {
            while (web.IsListening)
            {
                var c = await web.GetContextAsync();
                var bytes = c.Request.Url!.AbsolutePath == "/zip" ? zip.ToArray() : System.Text.Encoding.UTF8.GetBytes($$"""{"tag_name":"{{version}}","assets":[{"name":"VibeCast.Server.zip","browser_download_url":"{{at}}zip"}]}""");
                await c.Response.OutputStream.WriteAsync(bytes);
                c.Response.Close();
            }
        });
        var updater = new VibeCast.Server.Updater(_server.Data, at, () => true, () => { });
        Assert.True(await updater.Fetch(default));
        Assert.True(File.Exists(Path.Combine(_server.Data, "next", "VibeCast.Server.dll")));
        version = "v0.0.1";
        Assert.False(await updater.Fetch(default));
    }

    [Theory]
    [InlineData("nas", "nas:30053"), InlineData("192.168.1.5:9", "192.168.1.5:9"), InlineData("https://a.example.com/", "a.example.com:30053"), InlineData("http://x", null), InlineData("a/b", null)]
    public void Addresses(string typed, string? address) => Assert.Equal(address, HomeNetwork.Address(typed, 30053));

    [Theory]
    [InlineData("192.168.1.5", true), InlineData("172.32.0.1", false), InlineData("8.8.8.8", false), InlineData("::ffff:10.1.2.3", true), InlineData("100.100.1.1", true)]
    public void Homes(string address, bool home) => Assert.Equal(home, HomeNetwork.IsHome(IPAddress.Parse(address)));

    [Fact]
    public void Names() => Assert.Equal((null, "a b", "abc"), (ServerText.Clean(" \u202e\n", 9), ServerText.Clean("a\u0000\u200b b", 9), ServerText.Clean("abcdef", 3)));
}
