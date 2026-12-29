using System.Net;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The parts of casting that ask nobody.</summary>
public class CastWireTests
{
    private static LoungeMessage Message(string name, object data) => new(name, JsonSerializer.SerializeToElement(data));

    [Fact]
    public void MessagesAreFoundWhereverTheStreamIsCut()
    {
        const string all = "51\n[[7,[\"pause\"]],[8,[\"seekTo\",{\"newTime\":\"12\"}]]]\n30\n[[9,[\"x\",{\"a\":\"]]\\\"[\"}]]]\n7\nnot it\n12\n[[10,[\"noop\"]]]";
        for (var cut = 0; cut <= all.Length; cut++)
        {
            var reader = new LoungeReader();
            var got = reader.Read(all.AsSpan(0, cut)).Concat(reader.Read(all.AsSpan(cut))).ToList();
            Assert.Equal(["pause", "seekTo", "x", "noop"], got.Select(m => m.Name));
            Assert.Equal([7, 8, 9, 10], got.Select(m => m.Aid));
            Assert.Equal(12, got[1].Number("newTime"));
            Assert.Equal("]]\"[", got[2].Text("a"));
        }
    }

    [Fact]
    public void TheQueueFollowsThePhone()
    {
        var q = new CastQueue();
        Assert.False(q.Set(Message("setPlaylist", new { videoIds = "" })));
        Assert.True(q.Set(Message("setPlaylist", new { videoId = "aaaaaaaaaaa", videoIds = "aaaaaaaaaaa,bbbbbbbbbbb,nonsense,aaaaaaaaaaa,ccccccccccc", currentIndex = "2", listId = "RQ1", ctt = "t" })));
        Assert.Equal((2, 4, "bbbbbbbbbbb", "ccccccccccc", "t"), (q.Index, q.Count, q.Previous, q.Next, q.Token)); // The second of the two that are the same.
        Assert.Equal("ccccccccccc", q.Go(1));
        Assert.Equal("", q.Token); // It belonged to the other one.
        Assert.Null(q.Go(1));
        Assert.True(q.Update(Message("updatePlaylist", new { videoIds = "ddddddddddd,ccccccccccc,eeeeeeeeeee", listId = "RQ1" })));
        Assert.Equal((1, "ddddddddddd", "eeeeeeeeeee"), (q.Index, q.Previous, q.Next));
        q.Saw("eeeeeeeeeee");
        Assert.Equal(2, q.Index);
        q.Saw("fffffffffff"); // A recommendation.
        Assert.Equal((-1, null, null), (q.Index, q.Next, q.Previous));
        Assert.False(q.Update(Message("updatePlaylist", new { videoIds = "ddddddddddd" })));
    }

    [Fact]
    public void TheIdentityIsKeptForAWeek()
    {
        var now = DateTimeOffset.UtcNow;
        var all = CastScreens.Read(null).With(true, new("id", "secret", now));
        var again = CastScreens.Read(all.Write());
        Assert.Equal(all, again);
        Assert.Null(again.Video);
        Assert.True(again.Music!.Good(now.AddDays(6)));
        Assert.False(again.Music.Good(now.AddDays(8)));
        Assert.False(again.Music.Good(now.AddDays(-1))); // The clock was wrong.
        Assert.True(Guid.TryParse(CastScreens.Read("{broken").Device, out _));
    }

    [Theory]
    [InlineData("192.168.1.20", 24, "192.168.1.77", true)]
    [InlineData("192.168.1.20", 24, "192.168.2.77", false)]
    [InlineData("10.1.2.3", 8, "10.200.0.1", true)]
    [InlineData("10.1.2.3", 32, "10.1.2.4", false)]
    [InlineData("192.168.1.20", 24, "::ffff:192.168.1.77", true)]
    [InlineData("192.168.1.20", 24, "fe80::1", false)]
    public void OnlyTheSameNetworkCounts(string own, int prefix, string other, bool same) => Assert.Equal(same, new DialPlace(IPAddress.Parse(own), prefix).Has(IPAddress.Parse(other)));
}

/// <summary>A phone finds the screen and is let in, over real sockets of this PC alone.</summary>
public class DialTests
{
    private static readonly DialPlace Here = new(IPAddress.Loopback, 8);
    private static int FreePort() { using var s = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); return ((IPEndPoint)s.Client.LocalEndPoint!).Port; }

    private static async Task<string> Raw(IPEndPoint to, string text)
    {
        using var c = new System.Net.Sockets.TcpClient();
        await c.ConnectAsync(to);
        await c.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes(text));
        return (await new StreamReader(c.GetStream()).ReadToEndAsync()).Split('\r')[0];
    }

    [Fact]
    public async Task APhoneFindsItAndChoosesIt()
    {
        var (port, running, asked) = (FreePort(), false, new List<(string, bool)>());
        await using var dial = new DialServer("VibeCast (Tom & Co <TV>)", "11111111-2222-3333-4444-555555555555", (code, music) => { asked.Add((code, music)); return Task.FromResult(running = code != "bad"); }, () => running, _ => { });
        dial.Start([Here], 0, port);
        var phone = new FakePhone(new(IPAddress.Loopback, port));
        Assert.True(await phone.Find());
        Assert.Contains("USN: uuid:11111111-2222-3333-4444-555555555555::urn:dial-multiscreen-org:service:dial:1\r\n", phone.Answer);
        Assert.Equal("VibeCast (Tom &amp; Co &lt;TV&gt;)", phone.Name);
        Assert.Contains("<state>stopped</state>", await phone.State());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await phone.Launch("bad"));
        Assert.Equal(HttpStatusCode.Created, await phone.Launch("abc-123"));
        Assert.Contains("<state>running</state>", await phone.State());
        Assert.Equal(HttpStatusCode.OK, await phone.Launch("def", true));
        Assert.Equal(HttpStatusCode.BadRequest, await phone.Launch("no spaces"));
        Assert.Equal([("bad", false), ("abc-123", false), ("def", true)], asked);
        Assert.False(await new FakePhone(new(IPAddress.Loopback, port)).Find("urn:schemas-upnp-org:device:MediaRenderer:1", 2)); // Something else is looked for.
    }

    [Fact]
    public async Task WebsitesAndNonsenseGetNothing()
    {
        var asked = 0;
        await using var dial = new DialServer("x", Guid.NewGuid().ToString(), (_, _) => { asked++; return Task.FromResult(true); }, () => false, _ => { });
        dial.Start([Here], 0, FreePort());
        var at = dial.At[0];
        const string end = "Content-Length: 13\r\n\r\npairingCode=a";
        Assert.Contains("403", await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\nHost: evil.example:{at.Port}\r\n{end}")); // A name that leads to this PC.
        Assert.Contains("403", await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\n{end}"));
        Assert.Contains("403", await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\nHost: {at}\r\nOrigin: https://evil.example\r\n{end}"));
        Assert.Contains("413", await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\nHost: {at}\r\nContent-Length: 99999\r\n\r\n"));
        Assert.Contains("411", await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\nHost: {at}\r\nContent-Length: -1\r\n\r\n"));
        Assert.Contains("404", await Raw(at, $"GET /settings.json HTTP/1.1\r\nHost: {at}\r\n\r\n"));
        Assert.Contains("404", await Raw(at, $"POST /apps/Netflix HTTP/1.1\r\nHost: {at}\r\n{end}"));
        Assert.Contains("405", await Raw(at, $"DELETE /apps/YouTube/run HTTP/1.1\r\nHost: {at}\r\n\r\n"));
        Assert.Contains("400", await Raw(at, "what\r\n\r\n"));
        Assert.Contains("431", await Raw(at, "GET / HTTP/1.1\r\nX: " + new string('x', 8192 - 19)));
        Assert.Equal(0, asked);
        Assert.Contains("201", await Raw(at, $"POST /apps/YouTube?x=1 HTTP/1.1\r\nHost: {at}\r\nOrigin: package:com.google.android.youtube\r\n{end}"));
        for (var i = 0; i < 9; i++) await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\nHost: {at}\r\n{end}");
        Assert.Contains("503", await Raw(at, $"POST /apps/YouTube HTTP/1.1\r\nHost: {at}\r\n{end}")); // Too many within a minute.
        Assert.Equal(10, asked);
    }
}

/// <summary>What anybody on the same network could try.</summary>
public class DialTroubleTests
{
    private static int FreePort() { using var s = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0)); return ((IPEndPoint)s.Client.LocalEndPoint!).Port; }

    [Fact]
    public async Task ItOutlivesNonsenseAndThoseWhoHangUp()
    {
        var port = FreePort();
        await using var dial = new DialServer("x", Guid.NewGuid().ToString(), (_, _) => Task.FromResult(true), () => false, _ => { });
        dial.Start([new(IPAddress.Loopback, 8)], 0, port);
        using (var udp = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            foreach (var size in new[] { 0, 1, 5000, 60_000 }) await udp.SendAsync(new byte[size], new IPEndPoint(IPAddress.Loopback, port));
        for (var i = 0; i < 40; i++)
        {
            using var c = new System.Net.Sockets.TcpClient { LingerState = new(true, 0) }; // It is cut off instead of closed.
            await c.ConnectAsync(dial.At[0]);
            if (i % 2 == 0) await c.GetStream().WriteAsync("POST /apps/YouTube HTTP/1.1\r\nContent-Le"u8.ToArray());
        }
        Assert.True(await new FakePhone(new(IPAddress.Loopback, port)).Find());
    }

    [Fact]
    public async Task ThoseWhoSayNothingAreSentAway()
    {
        var port = FreePort();
        await using var dial = new DialServer("x", Guid.NewGuid().ToString(), (_, _) => Task.FromResult(true), () => false, _ => { });
        dial.Start([new(IPAddress.Loopback, 8)], 0, port);
        var silent = new List<System.Net.Sockets.TcpClient>();
        for (var i = 0; i < 16; i++) { var c = new System.Net.Sockets.TcpClient(); await c.ConnectAsync(dial.At[0]); silent.Add(c); }
        foreach (var c in silent) { Assert.Equal(0, await c.GetStream().ReadAsync(new byte[1]).AsTask().WaitAsync(TimeSpan.FromSeconds(60))); c.Dispose(); }
        for (var i = 0; ; i++) // The last of them may still be on its way out.
            try { Assert.True(await new FakePhone(new(IPAddress.Loopback, port)).Find()); break; }
            catch (HttpRequestException) when (i < 100) { await Task.Delay(50); }
    }

    [Fact]
    public async Task OtherNetworksGetNothing()
    {
        var port = FreePort();
        await using var dial = new DialServer("x", Guid.NewGuid().ToString(), (_, _) => Task.FromResult(true), () => false, _ => { });
        dial.Start([new(IPAddress.Loopback, 32)], 0, port); // Only this one address, and the phone comes from another.
        using var udp = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
        var question = System.Text.Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nMAN: \"ssdp:discover\"\r\nST: urn:dial-multiscreen-org:service:dial:1\r\n\r\n");
        await udp.SendAsync(question, new IPEndPoint(IPAddress.Loopback, port));
        Assert.True(await new FakePhone(new(IPAddress.Loopback, port)).Find()); // By now it has read the other one as well.
        Assert.Equal(0, udp.Available);
        using var tcp = new System.Net.Sockets.TcpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
        await tcp.ConnectAsync(dial.At[0]);
        var n = 0;
        try { await tcp.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes($"GET /device.xml HTTP/1.1\r\nHost: {dial.At[0]}\r\n\r\n")); n = await tcp.GetStream().ReadAsync(new byte[100]).AsTask().WaitAsync(TimeSpan.FromSeconds(60)); } catch (IOException) { }
        Assert.Equal(0, n);
    }

    [Fact]
    public async Task NothingListensAfterwards()
    {
        var port = FreePort();
        var dial = new DialServer("x", Guid.NewGuid().ToString(), (_, _) => Task.FromResult(true), () => false, _ => { });
        dial.Start([new(IPAddress.Loopback, 8)], 0, port);
        var at = dial.At[0];
        Assert.True(await new FakePhone(new(IPAddress.Loopback, port)).Find());
        await dial.DisposeAsync();
        var all = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties();
        Assert.DoesNotContain(at, all.GetActiveTcpListeners());
        Assert.DoesNotContain(new IPEndPoint(IPAddress.Loopback, port), all.GetActiveUdpListeners());
    }
}

/// <summary>From a phone to the player and back, with a stand-in for YouTube.</summary>
public class CastReceiverTests
{
    private const string A = "aaaaaaaaaaa", B = "bbbbbbbbbbb", C = "ccccccccccc";

    /// <summary>A player that only has a clock.</summary>
    private sealed class Player : ICastPlayer
    {
        public CastShown? On;
        public (int, bool) Loud = (50, false);
        public bool May = true, More;
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Did = new();
        public Task<CastShown?> Shown(bool more) { More = more; return Task.FromResult(On); }
        public Task<bool> Play(string id, double at) { Did.Enqueue($"play {id} {at}"); if (May) On = new(id, false, false, false, Math.Max(at, 0.1), 200); return Task.FromResult(May); }
        public Task Pause(bool paused) { Did.Enqueue(paused ? "pause" : "resume"); On = On! with { Paused = paused }; return Task.CompletedTask; }
        public Task Seek(double at) { Did.Enqueue($"seek {at}"); On = On! with { At = at }; return Task.CompletedTask; }
        public Task Stop() { Did.Enqueue("stop"); On = null; return Task.CompletedTask; }
        public Task<(int Level, bool Muted)> Volume() => Task.FromResult(Loud);
        public Task SetVolume(int level, bool muted) { Did.Enqueue($"volume {level} {muted}"); Loud = (level, muted); return Task.CompletedTask; }
        public void Joined(string phone, bool music) => Did.Enqueue($"joined {phone}{(music ? " music" : "")}");

        public async Task Does(string what)
        {
            for (var until = Environment.TickCount64 + 60_000; Environment.TickCount64 < until; await Task.Delay(10))
                while (Did.TryDequeue(out var d)) if (d == what) return;
            throw new TimeoutException($"The player was never asked to {what}.");
        }
    }

    private sealed class Counted() : DelegatingHandler(new SocketsHttpHandler())
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> All = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { All.Enqueue(request.RequestUri!.AbsolutePath); return base.SendAsync(request, ct); }
    }

    private sealed class Room : IAsyncDisposable
    {
        public readonly FakeLounge Lounge = new();
        public readonly Player Player = new();
        public readonly CastReceiver Cast;
        public CastScreens Kept;
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Log = new();
        /// <summary>What was sent off, in the moment it was. The stand-in may hear of it later, also when nobody waits for its answer any more.</summary>
        public readonly Counted Sent = new();
        private readonly HttpClient _http;
        public Room(CastScreens? kept = null, int second = 30)
        {
            Kept = kept ?? CastScreens.Read(null);
            _http = new(Sent);
            Cast = new(Lounge.Api, _http, Player, Kept, k => Kept = k, Log.Enqueue, second);
            Cast.Start();
        }
        public async Task Begin(bool music = false)
        {
            Assert.True(await Cast.Launch("code", music));
            Lounge.Join("p1", "Pixel 9", music ? "m" : "cl");
            await Player.Does(music ? "joined Pixel 9 music" : "joined Pixel 9");
        }
        public async ValueTask DisposeAsync() { await Cast.DisposeAsync(); Lounge.Dispose(); _http.Dispose(); }
    }

    private static async Task Until(Func<bool> what) { for (var end = Environment.TickCount64 + 60_000; !what(); await Task.Delay(10)) if (Environment.TickCount64 > end) throw new TimeoutException(); }

    [Fact]
    public async Task APhonePlaysPausesSeeksAndStops()
    {
        await using var r = new Room(second: 1000);
        await r.Begin();
        Assert.Equal("VibeCast", r.Lounge.Paired.Single()["screen_name"]);
        await r.Lounge.Wait("onVolumeChanged", w => w["volume"] == "50" && w["muted"] == "false");
        r.Lounge.Tell("setPlaylist", new { videoId = B, videoIds = $"{A},{B},{C}", currentIndex = "1", currentTime = "42", listId = "RQabc" });
        await r.Player.Does($"play {B} 42");
        Assert.Equal("3", (await r.Lounge.Wait("nowPlaying", w => w["videoId"] == B))["state"]);
        await r.Lounge.Wait("onHasPreviousNextChanged", w => (w["hasPrevious"], w["hasNext"]) == ("true", "true"));
        await r.Lounge.Wait("onStateChange", w => (w["state"], w["currentTime"], w["duration"]) == ("1", "42", "200"));
        Assert.True(r.Player.More);
        r.Lounge.Tell("pause");
        await r.Player.Does("pause");
        await r.Lounge.Wait("onStateChange", w => w["state"] == "2");
        r.Lounge.Tell("seekTo", new { newTime = "100" });
        await r.Player.Does("seek 100");
        await r.Lounge.Wait("onStateChange", w => (w["state"], w["currentTime"]) == ("2", "100"));
        r.Lounge.Tell("play");
        await r.Player.Does("resume");
        await r.Lounge.Wait("onStateChange", w => w["state"] == "1");
        r.Lounge.Tell("setVolume", new { volume = "30", muted = "false" });
        await r.Player.Does("volume 30 False");
        r.Player.Loud = (35, false); // Somebody uses the remote of the TV.
        await r.Lounge.Wait("onVolumeChanged", w => w["volume"] == "35");
        r.Player.On = r.Player.On! with { Paused = true }; // And here as well.
        r.Cast.Look();
        await r.Lounge.Wait("onStateChange", w => w["state"] == "2");
        r.Lounge.Tell("stopVideo");
        await r.Player.Does("stop");
        Assert.Equal("", (await r.Lounge.Wait("nowPlaying", w => w["videoId"] == ""))["listId"]);
    }

    [Fact]
    public async Task TheQueueGoesOnByItselfAndByThePhone()
    {
        await using var r = new Room();
        await r.Begin(true);
        r.Lounge.Tell("setPlaylist", new { videoId = A, videoIds = $"{A},{B}", currentIndex = "0" }, "m");
        await r.Player.Does($"play {A} 0");
        await r.Lounge.Wait("onStateChange", w => w["state"] == "1");
        r.Player.On = r.Player.On! with { Ended = true, At = 200 };
        await r.Player.Does($"play {B} 0");
        await r.Lounge.Wait("nowPlaying", w => (w["videoId"], w["currentIndex"]) == (B, "1"));
        await r.Lounge.Wait("onHasPreviousNextChanged", w => (w["hasPrevious"], w["hasNext"]) == ("true", "false"));
        r.Lounge.Tell("updatePlaylist", new { videoIds = $"{A},{B},{C}" }, "m");
        await r.Lounge.Wait("onHasPreviousNextChanged", w => w["hasNext"] == "true");
        r.Lounge.Tell("next", null, "m");
        await r.Player.Does($"play {C} 0");
        r.Lounge.Tell("previous", null, "m");
        await r.Player.Does($"play {B} 0");
        // The last one ends, and YouTube goes on with something of its own.
        r.Lounge.Tell("updatePlaylist", new { videoIds = $"{A},{B}" }, "m");
        await Until(() => !r.Player.More);
        r.Player.On = r.Player.On! with { Ended = true };
        await r.Lounge.Wait("onStateChange", w => w["state"] == "4");
        r.Player.On = new("zzzzzzzzzzz", false, false, false, 3, 90);
        await r.Lounge.Wait("nowPlaying", w => w["videoId"] == "zzzzzzzzzzz" && w["currentIndex"] == "");
    }

    [Fact]
    public async Task DisconnectingGoesBackAndLosingThePhoneDoesNot()
    {
        await using var r = new Room();
        await r.Begin();
        r.Lounge.Tell("setPlaylist", new { videoId = A, videoIds = A });
        await r.Player.Does($"play {A} 0");
        r.Lounge.Leave("p1", false);
        await Until(() => r.Cast.Phones == 0);
        r.Lounge.Join("p1", "Pixel 9");
        await r.Player.Does("joined Pixel 9");
        await r.Lounge.Wait("nowPlaying", w => w["videoId"] == A); // It still plays, and the phone hears so.
        r.Lounge.Join("p2", "iPad");
        await r.Player.Does("joined iPad");
        r.Lounge.Leave("p1", true);
        await Until(() => r.Cast.Phones == 1);
        Assert.DoesNotContain("stop", r.Player.Did); // Somebody else is still here.
        r.Lounge.Leave("p2", true);
        await r.Player.Does("stop");
    }

    [Fact]
    public async Task ThePhoneHearsWhenTheVideoIsLeftOrRefused()
    {
        await using var r = new Room();
        await r.Begin();
        r.Player.May = false;
        r.Lounge.Tell("setPlaylist", new { videoId = A, videoIds = A });
        await r.Player.Does($"play {A} 0");
        await r.Lounge.Wait("nowPlaying", w => w["videoId"] == "");
        r.Player.May = true;
        r.Lounge.Tell("play");
        await r.Player.Does($"play {A} 0");
        await r.Lounge.Wait("onStateChange", w => w["state"] == "1");
        r.Player.On = null; // Somebody pressed Back.
        await r.Lounge.Wait("nowPlaying", w => w["videoId"] == "");
        r.Lounge.Tell("pause"); // For nothing.
        r.Lounge.Tell("setPlaylist", new { videoId = B, videoIds = B });
        await r.Player.Does($"play {B} 0");
        Assert.DoesNotContain("pause", r.Player.Did);
        Assert.DoesNotContain("stop", r.Player.Did);
    }

    [Fact]
    public async Task MusicAndVideosTakeTurns()
    {
        await using var r = new Room();
        await r.Begin();
        Assert.True(await r.Cast.Launch("code2", true));
        await r.Lounge.Wait("loungeScreenDisconnected");
        r.Lounge.Join("p2", "iPhone", "m");
        await r.Player.Does("joined iPhone music");
        Assert.NotEqual(r.Kept.Video!.Id, r.Kept.Music!.Id);
    }

    [Fact]
    public async Task ItComesBackAfterTheConnectionWasLost()
    {
        await using var r = new Room();
        await r.Begin();
        r.Lounge.Cut();
        await Until(() => r.Lounge.Listens() > 1);
        r.Lounge.Tell("setPlaylist", new { videoId = A, videoIds = A });
        await r.Player.Does($"play {A} 0"); // Only once, although what came before is sent again.
        r.Lounge.Forget();
        await Until(() => r.Lounge.Requests.Count(q => q == "bc/bind begins") == 2);
        r.Lounge.Join("p1", "Pixel 9");
        await r.Lounge.Wait("nowPlaying", w => w["videoId"] == A);
        r.Lounge.Refuses = 500;
        r.Lounge.Forget();
        await Until(() => r.Log.Contains("casting: closed"));
        var asked = r.Sent.All.ToArray();
        await Task.Delay(300);
        Assert.Equal(asked, r.Sent.All); // It leaves YouTube alone.
        Assert.False(await r.Cast.Launch("code", false)); // Somebody chose it once more, so it asks once more.
        Assert.Equal(asked.Length + 1, r.Sent.All.Count);
    }

    [Fact]
    public async Task AnUnknownScreenGetsANewIdOnce()
    {
        var old = CastScreens.Read(null).With(false, new("gone", "old secret", DateTimeOffset.UtcNow));
        await using var r = new Room(old);
        await r.Begin();
        Assert.NotEqual("gone", r.Kept.Video!.Id);
        Assert.Equal(old.Device, r.Kept.Device);
        Assert.Single(r.Lounge.Requests, "pairing/generate_screen_id");
    }

    [Fact]
    public async Task ItAsksOnceWhenYouTubeRefuses()
    {
        await using var r = new Room(second: 1000);
        r.Lounge.Refuses = 403;
        Assert.False(await r.Cast.Launch("code", false));
        Assert.False(await r.Cast.Launch("code", false));
        Assert.Single(r.Lounge.Requests);
    }

    [Fact]
    public async Task ItClosesSomeTimeAfterTheLastPhone()
    {
        await using var r = new Room(second: 2);
        await r.Begin();
        r.Lounge.Leave("p1", true);
        await Until(() => !r.Cast.Running);
        await r.Lounge.Wait("loungeScreenDisconnected");
    }
}
