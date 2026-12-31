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
    public bool Runs => _process is not null;
    /// <summary>Open to the internet.</summary>
    public bool Open { get; init; }
    /// <summary>Instead of Google, Discord and Apple.</summary>
    public string? Logins { get; init; }

    public async Task InitializeAsync()
    {
        for (var tries = 0; ; tries++)
        {
            Address = $"127.0.0.1:{Port()}";
            // Another program can take the port before the server does.
            try { await Start(); return; }
            catch (IOException e) when (tries < 5 && e.Message.Contains("address already in use")) { }
        }
    }

    /// <summary>
    /// A free port that stays free while the server starts again. Windows gives out those from 49152 on, and Linux those from 32768 on, to every
    /// connection, so one of them could be gone in that moment.
    /// </summary>
    private static int Port()
    {
        for (var tries = 0; ; tries++)
        {
            var port = Random.Shared.Next(10_000, 30_000);
            if (!Given.TryAdd(port, true)) continue;
            // Something else may be there, or Windows may have set it aside.
            if (Free(port)) return port;
            if (tries > 100) throw new IOException("No free port was found.");
        }
    }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, bool> Given = [];

    public async Task Start()
    {
        var info = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "VibeCast.Server.dll")]) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        (info.Environment["VIBECAST_SERVER_DATA"], info.Environment["VIBECAST_SERVER_PORT"], info.Environment["VIBECAST_SERVER_NAME"]) = (Data, Address.Split(':')[1], "Test home");
        info.Environment["VIBECAST_SERVER_LOCAL"] = "1";
        info.Environment["VIBECAST_SERVER_ADDRESS"] = "127.0.0.1"; // So that it asks nobody on the internet for it.
        if (Open) info.Environment["VIBECAST_SERVER_ANYWHERE"] = "1";
        if (Logins is not null) info.Environment["VIBECAST_LOGIN_STANDIN"] = Logins;
        _process = Process.Start(info)!;
        var (ready, late, said) = await Hear(_process.StandardOutput, Patience);
        if (ready) return;
        await Stop();
        if (!late) throw new IOException($"The server did not start: {said}");
        throw new TimeoutException($"The server was not ready after {Patience.TotalSeconds:0} s, and was stopped. It said: {said}");
    }

    /// <summary>How long the server may take until it is ready.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Reads until the server says that it is ready, ends, or has had its time. Something else may come before, such as a warning. Without a limit
    /// a server that never got ready held up the whole run, and nobody saw which test it was.
    /// </summary>
    internal static async Task<(bool Ready, bool Late, string Said)> Hear(TextReader output, TimeSpan limit)
    {
        var (said, since) = (new List<string>(), Stopwatch.StartNew());
        while (true)
        {
            var left = limit - since.Elapsed;
            string? line;
            // Reading itself can't be broken off here. It ends with the server.
            try { line = await output.ReadLineAsync().WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero); }
            catch (TimeoutException) { return (false, true, string.Join("\n", said)); }
            if (line is null) return (false, false, string.Join("\n", said));
            said.Add(line);
            if (line.Contains("is ready")) return (true, false, string.Join("\n", said));
        }
    }

    /// <summary>What somebody at the computer of the server asks it.</summary>
    public async Task<(int Code, string Said)> Ask(params string[] what)
    {
        var info = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "VibeCast.Server.dll"), .. what]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        (info.Environment["VIBECAST_SERVER_DATA"], info.Environment["VIBECAST_SERVER_PORT"]) = (Data, Address.Split(':')[1]);
        info.Environment["VIBECAST_SERVER_LOCAL"] = "1";
        using var p = Process.Start(info)!;
        var (said, wrong) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        return (p.ExitCode, await said + await wrong);
    }

    /// <summary>The setup code, which makes its user the owner.</summary>
    public async Task<string> Setup()
    {
        var file = Path.Combine(Data, "setup-code.txt");
        for (var began = Environment.TickCount64; !File.Exists(file) && Environment.TickCount64 - began < 60_000;) await Task.Delay(20);
        return (await File.ReadAllTextAsync(file)).Trim().Replace(" ", "");
    }

    public async Task Stop()
    {
        if (_process is not { } p) return;
        p.Kill();
        await p.WaitForExitAsync();
        p.Dispose();
        _process = null;
        // Windows goes on listening for a program that has ended, for up to a tenth of a second and longer on a busy PC. The next server would find its port in use.
        var port = int.Parse(Address.Split(':')[1]);
        for (var since = Stopwatch.StartNew(); !Free(port);)
        {
            if (since.Elapsed > TimeSpan.FromMinutes(1)) throw new TimeoutException($"Port {port} is still in use a minute after the server was stopped.");
            await Task.Delay(10);
        }
    }

    /// <summary>Whether a server could start there. It listens on both addresses of this PC.</summary>
    private static bool Free(int port)
    {
        foreach (var at in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
            try { using var l = new TcpListener(at, port); l.Start(); }
            catch (SocketException e) when (e.SocketErrorCode is not (SocketError.AddressNotAvailable or SocketError.AddressFamilyNotSupported)) { return false; }
            catch (SocketException) { } // A PC without IPv6.
        return true;
    }

    public async Task DisposeAsync()
    {
        await Stop();
        // A program that was just stopped, or a virus scanner, can hold a file for a moment longer.
        for (var tries = 0; ; tries++)
            try { Directory.Delete(Data, true); return; }
            catch (Exception e) when (tries < 20 && e is IOException or UnauthorizedAccessException && tries < 20) { await Task.Delay(100); }
    }
}

/// <summary>The start of the server for the tests, which must never wait for good.</summary>
public class RunningServerTests
{
    /// <summary>Says these lines, and then nothing more, as a program that goes on running.</summary>
    private sealed class Quiet(params string[] lines) : TextReader
    {
        private int _next;
        public override Task<string?> ReadLineAsync() => _next < lines.Length ? Task.FromResult<string?>(lines[_next++]) : new TaskCompletionSource<string?>().Task;
    }

    [Fact]
    public async Task One_that_never_gets_ready_is_given_up()
    {
        var (ready, late, said) = await RunningServer.Hear(new Quiet("A warning", "Another"), TimeSpan.FromMilliseconds(300)).WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal((false, true), (ready, late));
        Assert.Equal("A warning\nAnother", said);
    }

    [Fact]
    public async Task Something_else_may_be_said_first() => Assert.Equal((true, false, "A warning\nIt is ready"), await RunningServer.Hear(new Quiet("A warning", "It is ready"), TimeSpan.FromMinutes(1)));

    [Fact]
    public async Task One_that_ends_is_not_ready() => Assert.Equal((false, false, "It can't start"), await RunningServer.Hear(new StringReader("It can't start"), TimeSpan.FromMinutes(1)));

    [Fact]
    public async Task The_real_one_is_stopped_when_its_time_is_up()
    {
        var server = new RunningServer { Patience = TimeSpan.Zero };
        var e = await Assert.ThrowsAsync<TimeoutException>(server.InitializeAsync);
        Assert.Contains("was stopped", e.Message);
        Assert.False(server.Runs);
        await server.DisposeAsync();
        Assert.False(Directory.Exists(server.Data));
    }
}

/// <summary>A server for each test. The tests are in several classes, because classes run beside each other.</summary>
public abstract class ServerTestsShared : IAsyncLifetime
{
    protected readonly RunningServer _server = new();
    public Task InitializeAsync() => _server.InitializeAsync();
    public Task DisposeAsync() => _server.DisposeAsync();
    protected static async Task<HttpStatusCode> Refused(Task asked) => (await Assert.ThrowsAsync<ServerRefused>(() => asked)).Status;

    /// <summary>Lets somebody new in with an invitation of that level.</summary>
    protected async Task<(ServerClient Client, string Id)> Come(ServerClient by, string name, Level level)
    {
        var c = new ServerClient(_server.Address);
        await c.Join(name + "'s PC", (await by.Invite(new InviteAsk(level))).Code);
        return (c, (await c.Add(new(name, "bear", 1))).Me!);
    }

    protected static byte[] Packed(byte mark, bool state = true, string? other = null, int size = 100)
    {
        var all = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(all, System.IO.Compression.ZipArchiveMode.Create, true))
            foreach (var name in new[] { state ? NamedSaves.State : null, NamedSaves.Picture, NamedSaves.Memory, other }.OfType<string>())
            {
                using var to = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.NoCompression).Open();
                to.Write([mark, .. new byte[size]]);
            }
        return all.ToArray();
    }
}

public class ServerTests : ServerTestsShared
{
    [Fact]
    public async Task The_first_needs_the_setup_code_and_the_next_one_of_their_own()
    {
        using var first = new ServerClient(_server.Address);
        Assert.True((await first.Hello()).Setup);
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(first.State()));
        await first.Join("Living room", await _server.Setup());
        var state = await first.Add(new("  Ann\n Lee ", "fox", 3));
        var ann = Assert.Single(state.People);
        Assert.Equal(("Ann Lee", true, state.Me), (ann.Name, ann.Owner, ann.Id));

        using var second = new ServerClient(_server.Address);
        Assert.False((await second.Hello()).Setup);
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
    public async Task Whoever_runs_the_server_invites_without_a_VibeCast()
    {
        Assert.StartsWith(await _server.Setup(), (await _server.Ask("invite")).Said.Replace(" ", ""));
        using var first = new ServerClient(_server.Address);
        await first.Join("Living room", await _server.Setup());
        await first.Add(new("Ann", "fox", 3));

        var (code, said) = await _server.Ask("invite");
        Assert.True(code == 0, said);
        using var second = new ServerClient(_server.Address);
        await second.Join("Bedroom", said.Split('\n')[0].Trim());
        Assert.False((await second.Add(new("Ben", "bear", 1))).People.Single(p => p.Name == "Ben").Owner);

        // The key is good for nothing else, and only until the server starts again.
        var key = File.ReadAllText(Path.Combine(_server.Data, "console.key"));
        using var other = new ServerClient(_server.Address, first.Pin, key);
        await other.Invite();
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(other.State()));
        await _server.Stop();
        await _server.Start();
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(other.Invite()));
    }

    [Fact]
    public async Task Everybody_sees_who_is_there()
    {
        using var a = new ServerClient(_server.Address);
        await a.Join("One", await _server.Setup());
        await a.Add(new("Ann", "fox", 0));
        using var b = new ServerClient(_server.Address);
        await b.Join("Two", (await a.Invite()).Code);
        var ben = (await b.Add(new("Ben", "bear", 0))).Me;

        using var wait = new CancellationTokenSource(60_000);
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
        var token = await a.Join("One", await _server.Setup());
        await a.Add(new("Ann", "fox", 0));
        await _server.Stop();
        await _server.Start();
        using var again = new ServerClient(_server.Address, a.Pin, token);
        Assert.Equal("Ann", Assert.Single((await again.State()).People).Name);
        using var wrong = new ServerClient(_server.Address, new string('0', 64), token);
        await Assert.ThrowsAsync<HttpRequestException>(() => wrong.State()); // Another certificate gets nothing.
        Assert.DoesNotContain(token, File.ReadAllText(Path.Combine(_server.Data, "server.json")));
        // Without it, nobody could be made an admin any more.
        Assert.Equal(HttpStatusCode.Conflict, await Refused(again.Leave()));
        using var other = new ServerClient(_server.Address);
        await other.Join("Two", (await again.Invite(new InviteAsk(Level.None, true))).Code);
        Assert.Equal("Ann", (await other.State()) is var s ? s.People.Single(p => p.Id == s.Me).Name : null);
        await again.Leave();
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(again.State()));
    }

    [Fact]
    public async Task Everybody_may_do_what_their_level_allows()
    {
        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", await _server.Setup());
        var first = await owner.Add(new("Ann", "fox", 0));
        Assert.Equal((Level.Owner, true), (first.People.Single().Level, first.May!.Manage));
        var (admin, adminId) = await Come(owner, "Abe", Level.Admin);
        var (admin2, admin2Id) = await Come(owner, "Ada", Level.Admin);
        var (member, memberId) = await Come(admin, "Mia", Level.Member);
        var (guest, guestId) = await Come(admin, "Gus", Level.Guest);
        async Task No(Task asked) => Assert.Equal(HttpStatusCode.Forbidden, await Refused(asked));

        // Nobody becomes somebody else, above all not the owner.
        foreach (var c in new[] { admin, member, guest }) await No(c.Use(first.Me));
        Assert.Equal([memberId], (await member.State()).Mine!);
        await No(guest.Add(new("Second", "owl", 1)));
        // Somebody else on an admin's VibeCast is no admin.
        var kid = await admin2.Add(new("Kid", "owl", 1));
        Assert.Equal(Level.Member, kid.People.Single(p => p.Id == kid.Me).Level);
        await No(admin2.Admin());
        await admin2.Use(admin2Id);

        // Invitations never lead above what admins may give.
        await No(admin.Invite(new InviteAsk(Level.Admin)));
        await No(owner.Invite(new InviteAsk(Level.Owner)));
        await No(member.Invite(new InviteAsk(Level.Guest)));
        await No(guest.Invite(new InviteAsk(Level.Guest)));
        await No(member.Invite());

        // Levels and removing, only downwards.
        await No(admin.SetLevel(admin2Id, Level.Member));
        await No(admin.SetLevel(first.Me!, Level.Guest));
        await No(admin.SetLevel(memberId, Level.Admin));
        await No(admin.SetLevel(adminId, Level.Owner));
        await No(owner.SetLevel(memberId, Level.Owner));
        await No(owner.SetLevel(first.Me!, Level.Guest));
        await No(member.SetLevel(guestId, Level.Member));
        await No(admin.Remove(first.Me!));
        await No(admin.Remove(admin2Id));
        await No(owner.Remove(first.Me!));
        await No(guest.Remove(memberId));

        // The settings of the server.
        await No(member.Admin());
        await No(member.Set(new("Mine", true, true)));
        var info = await admin.Admin();
        Assert.Equal(("Test home", false, true, 5), (info.Options.Title, info.Options.MembersInvite, info.Options.MembersAddGames, info.Devices.Count));
        Assert.Equal("Attic", (await admin.Set(new(" Attic ", true, false))).Title);
        Assert.Equal("Attic", (await guest.Hello()).Title);
        await member.Invite(new InviteAsk(Level.Member));
        await No(member.Invite(new InviteAsk(Level.Admin)));
        await No(guest.Invite(new InviteAsk(Level.Guest)));

        // Games, saves and parties.
        var rom = new byte[0x8000];
        await No(member.Write("v1/games/file?path=One.sfc&time=0", new MemoryStream(rom)));
        await admin.Write("v1/games/file?path=One.sfc&time=0", new MemoryStream(rom));
        await member.Write("v1/saves/all/0000abcd/1.state?rev=000000000000000000000001&had=&time=1", new MemoryStream(rom));
        await guest.Write("v1/saves/all/0000abcd/1.state?rev=000000000000000000000002&had=&time=1", new MemoryStream(rom));
        async Task<string> Rev(ServerClient c, string set) => Assert.Single(await c.Send<List<SharedSave>>(HttpMethod.Get, $"v1/saves/{set}/0000abcd")).Rev;
        Assert.EndsWith("1", await Rev(admin, "all"));
        Assert.EndsWith("2", await Rev(guest, "all")); // Their own, so nobody else's is ever changed.
        Assert.EndsWith("2", await Rev(guest, "mine"));
        await No(guest.Party(new(PartyDo.Invite, memberId)));
        var call = (await member.Party(new(PartyDo.Invite, guestId))).Party!;
        Assert.Equal(2, (await guest.Party(new(PartyDo.Join, call.Id))).Party!.Members.Count);

        // A new level counts at once, and what somebody gave out before does no more.
        var given = await member.Invite(new InviteAsk(Level.Guest));
        await admin.SetLevel(memberId, Level.Guest);
        using var late = new ServerClient(_server.Address);
        await No(late.Join("Late", given.Code));
        await No(member.Invite(new InviteAsk(Level.Guest)));
        await owner.SetLevel(adminId, Level.Member);
        await No(admin.Admin());

        // Whoever is removed is out at once. The other person on the same VibeCast stays.
        using var wait = new CancellationTokenSource(60_000);
        using var live = new LiveSocket(await guest.Open(wait.Token));
        await owner.Remove(guestId);
        try { while (await live.Receive(wait.Token) is not null) { } } catch (System.Net.WebSockets.WebSocketException) { }
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(guest.State()));
        await owner.Remove(admin2Id);
        Assert.Equal((null, 1), (await admin2.State()) is var left ? (left.Me, left.Mine!.Count) : default);
        await No(admin2.Admin());
        foreach (var c in new[] { admin, admin2, member, guest }) c.Dispose();
    }

    [Fact]
    public async Task Open_invitations_are_seen_and_taken_back()
    {
        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", await _server.Setup());
        await owner.Add(new("Ann", "fox", 0));
        var (admin, _) = await Come(owner, "Abe", Level.Admin);
        var guest = await admin.Invite(new InviteAsk(Level.Guest));
        var mine = await admin.Invite(new InviteAsk(Level.None, true));
        var boss = await owner.Invite(new InviteAsk(Level.Admin));
        await owner.Invite(new InviteAsk(Level.None, true));
        // Whoever holds the code for somebody's own VibeCast could be them, so nobody else sees it.
        Assert.Equal([guest.Id, mine.Id], (await admin.Invites()).Select(i => i.Id));
        Assert.DoesNotContain(await owner.Invites(), i => i.Id == mine.Id);
        Assert.Contains(await admin.TakeBack(boss.Id!), i => i.Id == guest.Id);
        Assert.Contains(await owner.Invites(), i => i.Id == boss.Id);
        await admin.TakeBack(guest.Id!);
        using var late = new ServerClient(_server.Address);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(late.Join("Late", guest.Code)));
        await late.Join("Abe's TV", mine.Code);
        var state = await late.State();
        Assert.Equal("Abe", state.People.Single(p => p.Id == state.Me).Name);

        // A lost one is let in no more.
        await admin.Disconnect(state.Device);
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(late.State()));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(owner.Disconnect((await owner.State()).Device)));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(admin.Disconnect((await owner.State()).Device)));
        admin.Dispose();

        // Whoever runs the server can always let the owner back in.
        using var back = new ServerClient(_server.Address);
        await back.Join("New PC", (await _server.Ask("invite", "owner")).Said.Split('\n')[0].Trim());
        Assert.True((await back.State()).May!.Manage);
        Assert.Equal(1, (await _server.Ask("invite", "king")).Code);
    }

    [Fact]
    public async Task People_from_before_there_were_levels_keep_working()
    {
        using var a = new ServerClient(_server.Address);
        var token = await a.Join("One", await _server.Setup());
        await a.Add(new("Ann", "fox", 0));
        var (b, id) = await Come(a, "Ben", Level.Guest);
        await _server.Stop();
        // As an older server wrote it.
        var file = Path.Combine(_server.Data, "server.json");
        var all = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
        foreach (var p in all["People"]!.AsArray()) p!.AsObject().Remove("Level");
        foreach (var d in all["Devices"]!.AsArray()) { d!.AsObject().Remove("Level"); d.AsObject().Remove("Mine"); }
        foreach (var o in new[] { "Title", "MembersInvite", "MembersAddGames" }) all.AsObject().Remove(o);
        File.WriteAllText(file, all.ToJsonString());
        await _server.Start();
        var state = await a.State();
        Assert.Equal((Level.Owner, Level.Member), (state.People.Single(p => p.Id == state.Me).Level, state.People.Single(p => p.Id == id).Level));
        Assert.Equal([id], (await b.State()).Mine!);
        Assert.True((await b.State()).May!.AddGames);
        b.Dispose();
    }

    [Fact]
    public async Task Games_are_added_in_pieces_and_looked_after()
    {
        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", await _server.Setup());
        await owner.Add(new("Ann", "fox", 0));
        var (member, _) = await Come(owner, "Mia", Level.Member);
        var (guest, _) = await Come(owner, "Gus", Level.Guest);
        var folder = Path.Combine(_server.Data, "games");
        var disc = new byte[300_000];
        new Random(1).NextBytes(disc);
        // How fast it takes something: nothing is kept.
        await member.Write("v1/games/speed", new MemoryStream(new byte[2 << 20]));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(guest.Write("v1/games/speed", new MemoryStream(new byte[9]))));
        static string At(string path, int size, int at = 0, bool replace = false) => $"v1/games/file?path={Uri.EscapeDataString(path)}&time=5&size={size}&at={at}{(replace ? "&replace=true" : "")}";
        Task<SharedPart> Part(string path) => member.Send<SharedPart>(HttpMethod.Get, $"v1/games/part?path={Uri.EscapeDataString(path)}&time=5&size={disc.Length}");
        async Task<List<string>> All() { await owner.Send<object>(HttpMethod.Post, "v1/games/look"); return [.. (await guest.Send<SharedIndex>(HttpMethod.Get, "v1/games")).Files.Select(f => f.Path)]; }

        // It breaks off, and goes on from there.
        const string one = "PlayStation/Long (Disc 1)/a.bin";
        await member.Write(At(one, disc.Length), new MemoryStream(disc[..100_000]));
        Assert.Equal(new SharedPart(100_000), await Part(one));
        Assert.Empty(await All());
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, await Refused(member.Write(At(one, disc.Length, 200_000), new MemoryStream(disc[200_000..]))));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(member.Write(At(one, disc.Length, 100_000), new MemoryStream(disc))));
        var have = (int)(await Part(one)).Have;
        await member.Write(At(one, disc.Length, have), new MemoryStream(disc[have..]));
        Assert.Equal(disc, File.ReadAllBytes(Path.Combine(folder, one)));
        Assert.Equal(new SharedPart(0, disc.Length), await Part(one));
        Assert.Equal([one], await All());
        Assert.Equal(HttpStatusCode.Conflict, await Refused(member.Write(At(one, 9), new MemoryStream(new byte[9]))));

        // Only admins change what is there.
        Task Do(ServerClient c, string what, object ask) => c.Send<object>(HttpMethod.Post, "v1/games/" + what, ask);
        var move = new MoveAsk([new(one, "PlayStation/Short/a.bin")]);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(guest.Write(At("b.bin", 9), new MemoryStream(new byte[9]))));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(member.Write(At(one, 9, 0, true), new MemoryStream(new byte[9]))));
        foreach (var c in new[] { member, guest })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(Do(c, "move", move)));
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(Do(c, "remove", new RemoveAsk([one]))));
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(c.Send<object>(HttpMethod.Delete, "v1/games/removed")));
            Assert.Equal(HttpStatusCode.Forbidden, await Refused(c.Send<object>(HttpMethod.Get, "v1/games/removed")));
        }
        Assert.Equal((true, false), await member.Send<SharedRoom>(HttpMethod.Get, "v1/games/room") is var m ? (m.Add, m.Manage) : default);
        Assert.Equal((false, false), await guest.Send<SharedRoom>(HttpMethod.Get, "v1/games/room") is var g ? (g.Add, g.Manage) : default);

        // Never out of the folder.
        foreach (var bad in new[] { "../a.bin", "/a.bin", "a/../../b.bin", ".removed/a.bin", "a/" })
            Assert.Equal(HttpStatusCode.BadRequest, await Refused(Do(owner, "move", new MoveAsk([new(one, bad)]))));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(Do(owner, "remove", new RemoveAsk(["../server.json"]))));
        Assert.True(File.Exists(Path.Combine(_server.Data, "server.json")));

        await Do(owner, "move", move);
        Assert.Equal(["PlayStation/Short/a.bin"], await All());
        Assert.False(Directory.Exists(Path.Combine(folder, "PlayStation/Long (Disc 1)")));

        // Another one in its place, and then none. Both can be brought back.
        await owner.Write(At("PlayStation/Short/a.bin", 9, 0, true), new MemoryStream(new byte[9]));
        Assert.Equal(9, new FileInfo(Path.Combine(folder, "PlayStation/Short/a.bin")).Length);
        await Do(owner, "remove", new RemoveAsk(["PlayStation/Short/a.bin"]));
        Assert.Empty(await All());
        var gone = await owner.Send<List<RemovedFiles>>(HttpMethod.Get, "v1/games/removed");
        Assert.Equal([9, disc.Length], gone.Select(r => r.Size));
        await owner.Send<object>(HttpMethod.Post, "v1/games/removed/" + gone[1].Id);
        Assert.Equal(disc, File.ReadAllBytes(Path.Combine(folder, "PlayStation/Short/a.bin")));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(owner.Send<object>(HttpMethod.Post, "v1/games/removed/" + gone[0].Id)));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(owner.Send<object>(HttpMethod.Post, "v1/games/removed/123")));
        await owner.Send<object>(HttpMethod.Delete, "v1/games/removed");
        Assert.Equal(0, (await owner.Send<SharedRoom>(HttpMethod.Get, "v1/games/room")).Removed);
        Assert.Equal(["PlayStation/Short/a.bin"], await All());
        member.Dispose(); guest.Dispose();
    }
}

public class ServerPartyTests : ServerTestsShared
{
    [Fact]
    public async Task A_game_is_shared_with_the_party_only()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var cat = new ServerClient(_server.Address);
        await cat.Join("Three", (await ann.Invite()).Code);
        await cat.Add(new("Cat", "cat", 2));
        using var wait = new CancellationTokenSource(60_000);
        var party = (await ann.Party(new(PartyDo.Play, Item: new("", PartyItem.Game, "g1", "A game", null, "")))).Party!;
        await ann.Party(new(PartyDo.Invite, b));
        await ben.Party(new(PartyDo.Join, party.Id));

        var early = ben.Open("v1/game?watch=g1", wait.Token); // It does not run yet, and waits for that.
        await Assert.ThrowsAnyAsync<Exception>(() => ben.Open("v1/game?show=g1", wait.Token)); // It is Ann's.
        using var show = await ann.Open("v1/game?show=g1", wait.Token);
        await Assert.ThrowsAnyAsync<Exception>(() => cat.Open("v1/game?watch=g1", wait.Token));
        using var look = await early;
        Assert.Equal([255, 1, 0, .. System.Text.Encoding.UTF8.GetBytes(b)], await Take(show));
        Assert.Equal([255, 3], await Take(show));
        await Send(show, [2, 7]); // Of no use without the one before.
        await Send(show, [1, 8]);
        await Send(show, [3, 9]);
        Assert.Equal([1, 8], await Take(look));
        Assert.Equal([3, 9], await Take(look));
        // Some things are only for those who asked for them.
        await Send(show, [10, 2, 0, 1]);
        await Send(show, [10, 0, 1, 2]);
        await Send(show, [10, 5, 0, 3]);
        Assert.Equal([10, 5, 0, 3], await Take(look));
        await Send(look, [20, 5]);
        Assert.Equal([0, 20, 5], await Take(show));

        // Whoever leaves the party sees nothing more.
        await ben.Party(new(PartyDo.Leave));
        Assert.Null(await Take(look));
        Assert.Equal([255, 2, 0], await Take(show));
        Assert.Equal(a, (await ann.State()).Party!.Now!.Item.By);

        async Task Send(System.Net.WebSockets.WebSocket s, byte[] m) => await s.SendAsync(m, System.Net.WebSockets.WebSocketMessageType.Binary, true, wait.Token);
        async Task<byte[]?> Take(System.Net.WebSockets.WebSocket s)
        {
            var buffer = new byte[1000];
            System.Net.WebSockets.WebSocketReceiveResult got;
            try { got = await s.ReceiveAsync(buffer, wait.Token); }
            catch (System.Net.WebSockets.WebSocketException) { return null; } // It was cut off.
            return got.MessageType == System.Net.WebSockets.WebSocketMessageType.Close ? null : buffer[..got.Count];
        }
    }

    [Fact]
    public async Task The_party_walks_through_the_video_store_of_its_host()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        await ann.Add(new("Ann", "fox", 0));
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        Task Bring(ServerClient who, string what, byte[] all) => who.Write(StoreShare.Path + what, new MemoryStream(all));
        async Task<byte[]> Look(ServerClient who, string what) { await using var s = await who.Read(StoreShare.Path + what); var all = new MemoryStream(); await s.CopyToAsync(all); return all.ToArray(); }

        Assert.Equal(HttpStatusCode.Forbidden, await Refused(Look(ben, ""))); // Without a party.
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        Assert.True(party.Shops);
        await ben.Party(new(PartyDo.Join, party.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(Bring(ben, "", [4])));

        // The host is asked once for each thing, however many want it, and everybody gets it.
        using var live = new LiveSocket(await ann.Open());
        Assert.NotNull(await live.Receive()); // From then on the server can ask her.
        var asked = new List<string>();
        var share = new StoreShare("abc", [new("Action", StoreKind.Aisle, [new("12", "One") { Key = "plex://movie/12" }])]);
        var host = Task.Run(async () =>
        {
            while (asked.Count < 3 && await live.Receive() is { } m)
            {
                if (m.Kind != StoreShare.Kind) continue;
                asked.Add(m.Text!);
                await Bring(ann, m.Text == StoreShare.Stock ? "" : "/" + m.Text, m.Text switch { StoreShare.Stock => share.Pack(), "12-s" => [1, 2], _ => [] });
            }
        });
        var both = await Task.WhenAll(Look(ben, ""), Look(ann, ""));
        Assert.All(both, p => Assert.Equal(share.Mark, StoreShare.Unpack(p)!.Mark));
        Assert.Equal([1, 2], await Look(ben, "/12-s"));
        Assert.Equal([1, 2], await Look(ben, "/12-s"));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(Look(ben, "/13-l"))); // The host has none, and says so.
        await host.WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal([StoreShare.Stock, "12-s", "13-l"], asked);
        Assert.Equal(HttpStatusCode.NotFound, await Refused(Look(ben, "/..-s")));
        await Assert.ThrowsAnyAsync<Exception>(() => Bring(ann, "/12-s", new byte[StoreShare.MostPoster + 1]));

        // The same shelves again change nothing. With other ones the posters go too, and another host has another store.
        await Bring(ann, "", share.Pack());
        Assert.Equal([1, 2], await Look(ben, "/12-s"));
        await Bring(ann, "", [9]);
        Assert.Equal([9], await Look(ben, ""));
        await ann.Party(new(PartyDo.Leave));
        await Bring(ben, "", [7]);
        Assert.Equal([7], await Look(ben, ""));
    }

    [Fact]
    public async Task The_party_sees_the_games_of_its_host_and_suggests_them()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        PartyItem Wish(string key) => new("", PartyItem.Game, key, "A game", null, "");
        Task Show(ServerClient who, byte[] games) => who.Write("v1/party/shelf", new MemoryStream(games));
        async Task<byte[]> Look(ServerClient who) { await using var s = await who.Read("v1/party/shelf"); var all = new MemoryStream(); await s.CopyToAsync(all); return all.ToArray(); }

        Assert.Equal(HttpStatusCode.Forbidden, await Refused(Show(ann, [1]))); // Without a party.
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        Assert.Null(party.Shelf);
        await Show(ann, [1, 2, 3]);
        Assert.Equal(HttpStatusCode.NotFound, await Refused(Look(ben))); // Not in it yet.
        var first = (await ben.Party(new(PartyDo.Join, party.Id))).Party!.Shelf;
        Assert.NotNull(first);
        Assert.Equal([1, 2, 3], await Look(ben));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(Show(ben, [4])));
        await Assert.ThrowsAnyAsync<Exception>(() => Show(ann, new byte[(1 << 20) + 1])); // Told so, or cut off while it still sends.
        await Show(ann, [5]);
        Assert.NotEqual(first, (await ben.State()).Party!.Shelf);

        // A wish waits for the host, once, and does not come on by itself.
        await ben.Party(new(PartyDo.Add, Item: Wish("abc")));
        var wish = Assert.Single((await ben.Party(new(PartyDo.Add, Item: Wish("abc")))).Party!.Queue);
        Assert.Equal((PartyItem.Game, "abc", b), (wish.App, wish.Key, wish.By));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(ann.Party(new(PartyDo.Play, wish.Id))));
        var film = (await ann.Party(new(PartyDo.Play, Item: new("", "youtube", "https://www.youtube.com/watch?v=x", "x", null, "")))).Party!.Now!.Item;
        var over = (await ben.Party(new(PartyDo.Next, film.Id, On: true))).Party!;
        Assert.Null(over.Now);
        Assert.Single(over.Queue);
        Assert.Equal(wish.Id, over.Next()!.Id); // The host's VibeCast starts it, and not the server.

        // Somebody else has other games.
        party = (await ann.Party(new(PartyDo.Host, b))).Party!;
        Assert.Null(party.Shelf);
        Assert.Equal(HttpStatusCode.NotFound, await Refused(Look(ann)));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(ann.Party(new(PartyDo.Add, Item: Wish("def")))));
        Assert.Equal(a, party.Members[0]);
    }

    [Fact]
    public async Task Shots_reach_everybody_in_the_party_and_nobody_else()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var cat = new ServerClient(_server.Address);
        await cat.Join("Three", (await ann.Invite()).Code);
        await cat.Add(new("Cat", "cat", 2));
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        using var three = new LiveSocket(await cat.Open(wait.Token));
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        await ben.Party(new(PartyDo.Join, party.Id));

        static Live At(string from, double x, double y) => new(Shot.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new Shot(from, x, y), ServerClient.Json) };
        await three.Send(At(a, 0.1, 0.1), wait.Token); // Not in the party, and says that it was Ann.
        await one.Send(At(a, 7, 0.5), wait.Token); // Nowhere.
        await one.Send(new(Shot.Kind), wait.Token);
        await one.Send(At(b, 0.25, 0.75), wait.Token); // It was Ann, whatever she says.
        await one.Send(new(Reaction.Kind) { Text = Reaction.Gun }, wait.Token);
        await one.Send(new(Reaction.Kind) { Text = "x" }, wait.Token);
        await one.Send(new(Reaction.Kind) { Text = Reaction.All[^1] }, wait.Token);
        await one.Send(At(b, 0.4, 0.3) with { Kind = Shot.Aiming }, wait.Token);
        foreach (var hears in new[] { one, two })
        {
            async Task<Live> Next() { while (await hears.Receive(wait.Token) is { } m) if (m.Kind is Shot.Kind or Reaction.Kind or Shot.Aiming) return m; throw new IOException("It ended."); }
            Assert.Equal(new Shot(a, 0.25, 0.75), Shot.Read((await Next()).Data!.Value));
            Assert.Equal(Reaction.Gun, (await Next()).Data!.Value.GetProperty("what").GetString());
            Assert.Equal(Reaction.All[^1], (await Next()).Data!.Value.GetProperty("what").GetString());
            if (hears != two) continue;
            // Where somebody aims is for the others only.
            var aims = await Next();
            Assert.Equal((Shot.Aiming, new Shot(a, 0.4, 0.3)), (aims.Kind, Shot.Read(aims.Data!.Value)));
        }

        // As many as somebody can press, but no flood.
        for (var i = 0; i < 200; i++) await two.Send(At(b, 0.5, 0.5), wait.Token);
        await two.Send(new(Reaction.Kind) { Text = Reaction.First[0] }, wait.Token);
        var shots = 0;
        while (await one.Receive(wait.Token) is { } m && m.Kind != Reaction.Kind) { Assert.NotEqual(Shot.Aiming, m.Kind); if (m.Kind == Shot.Kind) shots++; }
        Assert.InRange(shots, Shot.Most, 150);
    }

    [Fact]
    public async Task Popups_reach_the_party()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var cat = new ServerClient(_server.Address);
        await cat.Join("Three", (await ann.Invite()).Code);
        await cat.Add(new("Cat", "cat", 2));
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        using var three = new LiveSocket(await cat.Open(wait.Token));
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        await ben.Party(new(PartyDo.Join, party.Id));

        static Live Of(string from, string text) => new(PartyPopup.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new PartyPopup(from, new(TimeSpan.FromSeconds(5), PopupKind.Fact, "🎬", text) { X = 0.5, Y = 0.25, Effect = "confetti", Tally = "Sips", Total = 4 }), ServerClient.Json) };
        await three.Send(Of(a, "Not in the party"), wait.Token);
        await one.Send(Of(b, "It was Ann, whatever she says"), wait.Token);
        Live? got;
        while ((got = await two.Receive(wait.Token)) is { } m && m.Kind != PartyPopup.Kind) { }
        var popup = PartyPopup.Read(got!.Data!.Value)!;
        Assert.Equal((a, "It was Ann, whatever she says", 0.25, "confetti", 4), (popup.From, popup.Popup.Text, popup.Popup.Y, popup.Popup.Effect, popup.Popup.Total));
    }

    [Fact]
    public async Task A_laser_pointer_shines_for_the_others_and_goes_out_when_its_owner_does()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var cat = new ServerClient(_server.Address);
        await cat.Join("Three", (await ann.Invite()).Code);
        await cat.Add(new("Cat", "cat", 2));
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        using var three = new LiveSocket(await cat.Open(wait.Token));
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        await ben.Party(new(PartyDo.Join, party.Id));

        static Live At(string from, double x, double y, bool on) => new(Laser.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new Laser(from, x, y, on), ServerClient.Json) };
        async Task<Laser> Next(LiveSocket at) { while (await at.Receive(wait.Token) is { } m) if (m.Kind == Laser.Kind) return Laser.Read(m.Data!.Value)!; throw new IOException("It ended."); }
        await three.Send(At(a, 0.1, 0.1, true), wait.Token); // Not in the party, and says that it was Ann.
        await one.Send(At(a, 0.2, 0.2, false), wait.Token); // It never shone.
        await one.Send(At(b, 0.25, 0.75, true), wait.Token); // It was Ann, whatever she says.
        Assert.Equal(new Laser(a, 0.25, 0.75, true), await Next(two));

        // However many there are, that it goes out is never left out.
        for (var i = 0; i < 300; i++) await one.Send(At(a, 0.5, 0.5, true), wait.Token);
        await one.Send(At(a, 0.6, 0.5, false), wait.Token);
        var shone = 0;
        Laser last;
        while ((last = await Next(two)).On) shone++;
        Assert.InRange(shone, 1, 250);
        Assert.Equal(new Laser(a, 0.6, 0.5, false), last);

        // Ann drops out while she holds the button. She never hears of her own.
        await Task.Delay(Laser.MoveMs * 4, wait.Token); // After so many, the server takes one again only now.
        await one.Send(At(a, 0.3, 0.4, true), wait.Token);
        Assert.Equal(new Laser(a, 0.3, 0.4, true), await Next(two));
        await two.Send(At(b, 0.7, 0.7, true), wait.Token);
        Assert.Equal(b, (await Next(one)).From);
        one.Dispose();
        while ((last = await Next(two)).On) { }
        Assert.Equal((a, false), (last.From, last.On));
    }

    [Fact]
    public async Task People_watch_together()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var cat = new ServerClient(_server.Address);
        await cat.Join("Three", (await ann.Invite()).Code);
        var c = (await cat.Add(new("Cat", "cat", 2))).Me!;
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        static PartyItem Clip(string title) => new("", "youtube", "https://www.youtube.com/watch?v=" + title, title, null, "somebody");

        Assert.Equal(HttpStatusCode.Conflict, await Refused(ben.Party(new(PartyDo.Leave))));
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        Assert.Equal((a, 1, 1), (party.Host, party.Members.Count, party.Invited.Count));
        // Only who is invited gets in, or sees anything of it.
        Assert.Equal(HttpStatusCode.NotFound, await Refused(cat.Party(new(PartyDo.Join, party.Id))));
        Assert.Null((await cat.State()).Party);
        Assert.Equal([new(party.Id, a)], (await ben.State()).Calls!);
        await ben.Party(new(PartyDo.Join, party.Id));

        // Everybody adds, the host puts it on.
        await ben.Party(new(PartyDo.Add, Item: Clip("x")));
        var queue = (await ann.Party(new(PartyDo.Add, Item: Clip("y")))).Party!.Queue;
        Assert.Equal([("x", b), ("y", a)], queue.Select(i => (i.Title, i.By)));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Play, queue[0].Id))));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Drop, queue[1].Id))));
        // The host puts it in order, to no place that isn't there.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Move, queue[0].Id, At: 1))));
        var moved = (await ann.Party(new(PartyDo.Move, queue[0].Id, At: 1))).Party!;
        Assert.Equal((true, "y x"), (moved.Sorts, string.Join(' ', moved.Queue.Select(i => i.Title))));
        Assert.Equal("y x", string.Join(' ', (await ann.Party(new(PartyDo.Move, queue[0].Id, At: 99))).Party!.Queue.Select(i => i.Title)));
        Assert.Equal("x y", string.Join(' ', (await ann.Party(new(PartyDo.Move, queue[0].Id, At: -3))).Party!.Queue.Select(i => i.Title)));
        var on = (await ann.Party(new(PartyDo.Play, queue[0].Id))).Party!;
        Assert.Equal(("x", false, 1), (on.Now!.Item.Title, on.Now.Paused, on.Queue.Count));

        // Only the host pauses, until the host wants it otherwise.
        Assert.False(on.Open);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Sync, on.Now.Item.Id, At: 1))));
        await ann.Party(new(PartyDo.Open, On: true));
        var state = await ben.Party(new(PartyDo.Sync, on.Now.Item.Id, At: 5000, On: true));
        Assert.Equal((true, 5000L), (state.Party!.Now!.Paused, state.Party.Now.Where(state.Clock + 9000)));
        await ann.Party(new(PartyDo.Open, On: false));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Sync, on.Now.Item.Id, At: 1))));
        state = await ann.Party(new(PartyDo.Sync, on.Now.Item.Id, At: 6000));
        Assert.InRange(state.Party!.Now!.Where(state.Clock + 1000), 7000, 7500);

        // How it goes for one of them reaches the others, whoever it claims to be about, and whoever comes later. Anybody else hears nothing.
        System.Text.Json.JsonElement Goes(string how) => System.Text.Json.JsonSerializer.SerializeToElement(new PartyHere(a, how) { Item = on.Now!.Item.Id, Off = 4000 }, ServerClient.Json);
        using var three = new LiveSocket(await cat.Open(wait.Token));
        await three.Send(new(PartyHere.Kind) { Data = Goes("away") }, wait.Token);
        await two.Send(new(PartyHere.Kind) { Data = Goes(PartyIs.Off) }, wait.Token);
        PartyHere? here = null;
        while (here is null && await one.Receive(wait.Token) is { } told) if (told.Kind == PartyHere.Kind) here = PartyHere.Read(told.Data!.Value);
        Assert.Equal((b, PartyIs.Off, 4000L), (here!.Who, here.Is, here.Off));
        Assert.Equal([here], (await ann.State()).Party!.Here!);

        // It ends for both, and only one next thing comes on.
        await ben.Party(new(PartyDo.Next, on.Now.Item.Id, On: true));
        state = await ann.Party(new(PartyDo.Next, on.Now.Item.Id, On: true));
        Assert.Equal(("y", 0), (state.Party!.Now!.Item.Title, state.Party.Queue.Count));

        // Messages reach those they are for.
        await ben.Say(new(null, " hi\nall "));
        while (await one.Receive(wait.Token) is { } heard) if (heard.Kind == "message") { Assert.Equal("hi all", heard.Data!.Value.GetProperty("text").GetString()); break; }
        Assert.Single(await ann.Messages(null));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(cat.Say(new(null, "me too"))));
        await cat.Say(new(b, "psst"));
        Assert.Equal("psst", Assert.Single(await ben.Messages(c)).Text);
        Assert.Empty(await ann.Messages(c));

        // The clock of the server is known to a few milliseconds.
        await one.Send(new("ping") { Text = "7" }, wait.Token);
        while (await one.Receive(wait.Token) is { } heard) if (heard.Kind == "pong") { Assert.StartsWith("7/", heard.Text); break; }

        // When the host leaves, somebody else is it. With the last one it ends.
        await ann.Party(new(PartyDo.Leave));
        Assert.Equal(b, (await ben.State()).Party!.Host);
        await ben.Party(new(PartyDo.Leave));
        Assert.Null((await ben.State()).Party);

        // Only the host ends it for everybody, those who are only asked included.
        party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        await ann.Party(new(PartyDo.Invite, c));
        await ben.Party(new(PartyDo.Join, party.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.End))));
        Assert.Null((await ann.Party(new(PartyDo.End))).Party);
        Assert.Null((await ben.State()).Party);
        Assert.Empty((await cat.State()).Calls!);
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(ann.Party(new(PartyDo.Play, Item: new("", "Bad App", "x", "x", null, "")))));
    }

    /// <summary>What the others may do is for the host to say, holds for everybody at once, and is kept by the server, whatever version they have.</summary>
    [Fact]
    public async Task The_host_says_what_others_may_do()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        static PartyItem Clip(string title) => new("", "youtube", "https://www.youtube.com/watch?v=" + title, title, null, "");
        async Task<Party> Host(string what, bool on) => (await ann.Party(new(what, On: on))).Party!;
        await ben.Party(new(PartyDo.Join, (await ann.Party(new(PartyDo.Invite, b))).Party!.Id));
        var party = (await ann.Party(new(PartyDo.Play, Item: Clip("a")))).Party!;
        Assert.Equal((false, true, false, a), (party.Open, party.Adds, party.Switches, party.Now!.By));
        Assert.Equal((false, true, false), (party.MayPause(b), party.MayAdd(b), party.MaySwitch(b)));
        foreach (var what in new[] { PartyDo.Open, PartyDo.Adds, PartyDo.Switches }) Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(what, On: true))));

        // The queue.
        await ben.Party(new(PartyDo.Add, Item: Clip("b")));
        Assert.False((await Host(PartyDo.Adds, false)).MayAdd(b));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Add, Item: Clip("c")))));
        party = (await ann.Party(new(PartyDo.Add, Item: Clip("c")))).Party!;
        Assert.Equal("b c", string.Join(' ', party.Queue.Select(i => i.Title)));

        // Another film, one that was chosen now or from the queue.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Play, party.Queue[0].Id))));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Next, party.Now!.Item.Id))));
        Assert.True((await Host(PartyDo.Switches, true)).MaySwitch(b));
        party = (await ben.Party(new(PartyDo.Play, party.Queue[0].Id))).Party!;
        Assert.Equal(("b", b), (party.Now!.Item.Title, party.Now.By));
        party = (await ben.Party(new(PartyDo.Play, Item: Clip("d")))).Party!;
        Assert.Equal(("d", b), (party.Now!.Item.Title, party.Now.By));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Stop))));

        // It is known who paused. One permission doesn't bring another.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Sync, party.Now.Item.Id, On: true))));
        await Host(PartyDo.Open, true);
        party = (await ben.Party(new(PartyDo.Sync, party.Now.Item.Id, At: 7, On: true))).Party!;
        Assert.Equal((true, b), (party.Now!.Paused, party.Now.By));
        Assert.Equal(a, (await ann.Party(new(PartyDo.Sync, party.Now.Item.Id, At: 7))).Party!.Now!.By);

        // Games stay with the host.
        var game = new PartyItem("", PartyItem.Game, "g", "A game", null, "");
        Assert.False(party.MayPut(b, game));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Play, Item: game))));
        party = (await ann.Party(new(PartyDo.Play, Item: game))).Party!;
        Assert.False(party.MaySwitch(b));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Play, Item: Clip("e")))));
    }

    [Fact]
    public async Task Others_follow_what_the_host_looks_at()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        var party = (await ann.Party(new(PartyDo.Invite, b))).Party!;
        party = (await ben.Party(new(PartyDo.Join, party.Id))).Party!;
        Assert.Equal((false, 0, 0), (party.Locked, party.Follows!.Count, party.Looks!.Count));

        // Everybody chooses for themselves, except the host, whom nobody else can follow for them.
        Assert.Equal([b], (await ben.Party(new(PartyDo.Follow, On: true))).Party!.Follows!);
        Assert.Equal([b], (await ann.Party(new(PartyDo.Follow, On: true))).Party!.Follows!);
        Assert.Empty((await ben.Party(new(PartyDo.Follow))).Party!.Follows!);

        // Only the host locks it, and anybody can still leave.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Lock, On: true))));
        Assert.True((await ann.Party(new(PartyDo.Lock, On: true))).Party!.Locked);

        // What one looks at reaches the others, whoever it claims to be about, and those who come later. An address that is none is left out.
        static System.Text.Json.JsonElement Looks(Browsing? now) => System.Text.Json.JsonSerializer.SerializeToElement(new Browsed("x", now), ServerClient.Json);
        async Task<Browsed> Hears(LiveSocket who)
        {
            while (await who.Receive(wait.Token) is { } told) if (told.Kind == Browsing.Kind) return Browsed.Read(told.Data!.Value)!;
            throw new InvalidOperationException();
        }
        await one.Send(new(Browsing.Kind) { Data = Looks(new("retro") { Item = "abc", Title = "A\ngame", Place = "snes", Who = b, Picture = "file:///c:/x" }) }, wait.Token);
        var said = await Hears(two);
        Assert.Equal((a, a, "retro", "abc", "snes", "A game", null), (said.Who, said.Now!.Who, said.Now.App, said.Now.Item, said.Now.Place, said.Now.Title, said.Now.Picture));
        Assert.Equal([said.Now], (await ben.State()).Party!.Looks!);
        await one.Send(new(Browsing.Kind) { Data = Looks(null) }, wait.Token);
        Assert.Null((await Hears(two)).Now);
        await one.Send(new(Browsing.Kind) { Data = Looks(new("Not an app")) }, wait.Token);
        Assert.Null((await Hears(two)).Now);
        Assert.Empty((await ben.State()).Party!.Looks!);

        // Another host starts without the lock.
        party = (await ann.Party(new(PartyDo.Host, b))).Party!;
        Assert.Equal((b, false), (party.Host, party.Locked));
        await ben.Party(new(PartyDo.Lock, On: true));
        await ben.Party(new(PartyDo.Leave));
        Assert.False((await ann.State()).Party!.Locked);
    }

    [Fact]
    public async Task The_host_chooses_how_much_is_for_everybody()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        var id = (await ann.Party(new(PartyDo.Invite, b))).Party!.Id;
        var party = (await ben.Party(new(PartyDo.Join, id))).Party!;
        Assert.Equal((PartyMode.Shared, true), (party.Mode, party.Screens));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Mode, PartyMode.Lock))));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(ann.Party(new(PartyDo.Mode, "else"))));

        // An app is for everybody. It ends what is on, and clears the queue only when it was asked to.
        var film = new PartyItem("", "youtube", "abc", "A film", null, "");
        var app = new PartyItem("", PartyItem.Place, "netflix", "Netflix", null, "");
        await ann.Party(new(PartyDo.Play, Item: film));
        await ann.Party(new(PartyDo.Add, Item: film with { Key = "def" }));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Play, Item: app))));
        party = (await ann.Party(new(PartyDo.Play, Item: app))).Party!;
        Assert.Equal((null, "netflix", a, 1), (party.Now, party.App!.Key, party.App.By, party.Queue.Count));
        party = (await ann.Party(new(PartyDo.Play, Item: app, On: true))).Party!;
        Assert.Empty(party.Queue);
        // From the queue it comes after the film before it, and goes with the next film.
        await ann.Party(new(PartyDo.Play, Item: film));
        party = (await ben.Party(new(PartyDo.Add, Item: app))).Party!;
        Assert.Null(party.App);
        party = (await ben.Party(new(PartyDo.Next, party.Now!.Item.Id, On: true))).Party!;
        Assert.Equal((null, "netflix", 0), (party.Now, party.App!.Key, party.Queue.Count));

        // On their own, a game takes nothing from those who watch.
        party = (await ann.Party(new(PartyDo.Mode, PartyMode.Apart))).Party!;
        Assert.Equal((PartyMode.Apart, null), (party.Mode, party.App));
        await ann.Party(new(PartyDo.Play, Item: film));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(ann.Party(new(PartyDo.Play, Item: new("", PartyItem.Game, "g", "A game", null, "")))));

        // The screen of the host is only passed on while the party is locked, and only to those in it.
        await Assert.ThrowsAnyAsync<Exception>(() => ann.Open($"v1/screen?show={id}", wait.Token));
        party = (await ann.Party(new(PartyDo.Mode, PartyMode.Lock))).Party!;
        Assert.True(party.Locked);
        await Assert.ThrowsAnyAsync<Exception>(() => ben.Open($"v1/screen?show={id}", wait.Token));
        using var shows = await ann.Open($"v1/screen?show={id}", wait.Token);
        using var looks = await ben.Open($"v1/screen?watch={id}", wait.Token);
        // As a screen does, it sends again and again: the first ones are lost when the server has let Ben in, but not yet noted that he watches.
        var into = new byte[10];
        var first = looks.ReceiveAsync(into.AsMemory(), wait.Token).AsTask();
        do await shows.SendAsync(new byte[] { 1, 42 }, System.Net.WebSockets.WebSocketMessageType.Binary, true, wait.Token);
        while (await Task.WhenAny(first, Task.Delay(100, wait.Token)) != first && !wait.IsCancellationRequested);
        var got = await first;
        Assert.Equal((2, 42), (got.Count, into[1]));
        Assert.Equal(PartyMode.Shared, (await ann.Party(new(PartyDo.Mode, PartyMode.Shared))).Party!.Mode);
        try { do got = await looks.ReceiveAsync(into.AsMemory(), wait.Token); while (got.MessageType == System.Net.WebSockets.WebSocketMessageType.Binary); Assert.Equal(System.Net.WebSockets.WebSocketMessageType.Close, got.MessageType); }
        catch (System.Net.WebSockets.WebSocketException) { } // Cut off is as good.
    }

    [Fact]
    public async Task Saves_are_for_everybody_or_for_one()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ann.Send<List<SharedSave>>(HttpMethod.Get, "v1/saves/mine/1a2b")));
        await ann.Add(new("Ann", "fox", 0));
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        await ben.Add(new("Ben", "bear", 1));
        using var wait = new CancellationTokenSource(60_000);
        using var live = new LiveSocket(await ben.Open(wait.Token));

        static Task Put(ServerClient who, string set, string rev, string had, byte[] what, string name = "1.state") => who.Write($"v1/saves/{set}/1a2b/{name}?rev={rev}&had={had}&time={DateTime.UtcNow.Ticks}&note=x%20y", new MemoryStream(what));
        static Task<List<SharedSave>> List(ServerClient who, string set) => who.Send<List<SharedSave>>(HttpMethod.Get, $"v1/saves/{set}/1a2b");
        static async Task<byte[]> Get(ServerClient who, string set, string rev) { await using var s = await who.Read($"v1/saves/{set}/1a2b/1.state?rev={rev}"); var b = new MemoryStream(); await s.CopyToAsync(b); return b.ToArray(); }

        // One's own are seen by nobody else.
        await Put(ann, "mine", "aa", "", [1]);
        Assert.Empty(await List(ben, "mine"));
        Assert.Empty(await List(ben, "all"));
        await Put(ann, "all", "aa", "", [1, 2]);
        while (await live.Receive(wait.Token) is { } heard) if (heard.Kind == SaveSets.Told) { Assert.Equal("all/1a2b", heard.Text); break; }
        var there = Assert.Single(await List(ben, "all"));
        Assert.Equal(("1.state", "aa", 2L, "Ann", "x y"), (there.Name, there.Rev, there.Size, there.By, there.Note));
        Assert.Equal([1, 2], await Get(ben, "all", "aa"));

        // Whoever didn't know the last one replaces nothing.
        await Put(ben, "all", "bb", "aa", [3]);
        Assert.Equal(HttpStatusCode.Conflict, await Refused(Put(ann, "all", "cc", "aa", [4])));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(Put(ann, "all", "cc", "", [4])));
        await Put(ann, "all", "bb", "aa", [3]); // The same thing twice does no harm.
        Assert.Equal(HttpStatusCode.NotFound, await Refused(Get(ann, "all", "aa")));
        Assert.Equal([3], await Get(ann, "all", "bb"));
        Assert.Equal([1], await Get(ann, "mine", "aa"));

        await Put(ann, "all", "dd", "", new byte[3 << 20], "2.state");
        Assert.Equal(HttpStatusCode.Conflict, await Refused(ann.Send<object>(HttpMethod.Delete, "v1/saves/all/1a2b/1.state?had=aa")));
        await ann.Send<object>(HttpMethod.Delete, "v1/saves/all/1a2b/1.state?had=bb");
        Assert.Equal(["2.state"], (await List(ben, "all")).Select(s => s.Name));
        foreach (var bad in new[] { "..%2F..%2Fserver.json", ".hidden", "A" }) Assert.Equal(HttpStatusCode.BadRequest, await Refused(Put(ann, "all", "ee", "", [1], bad)));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(List(ann, "of-somebody")));
    }
}

public class ServerSavesTests : ServerTestsShared
{
    [Fact]
    public async Task Shared_saves_have_names_and_know_who_played_them()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        async Task<(ServerClient, string)> Other(string name, Level level = Level.Member)
        {
            var c = new ServerClient(_server.Address);
            await c.Join(name, (await ann.Invite(new InviteAsk(level))).Code);
            return (c, (await c.Add(new(name, "bear", 1))).Me!);
        }
        var ((ben, b), (cy, _), (guest, _)) = (await Other("Ben"), await Other("Cy"), await Other("Gus", Level.Guest));
        using var wait = new CancellationTokenSource(60_000);
        using var live = new LiveSocket(await ann.Open(wait.Token));
        using var bens = new LiveSocket(await ben.Open(wait.Token));
        const string at = "v1/shared-saves/1a2b";
        Task Put(ServerClient who, string id, string rev, string had, byte[] what, string more = "&state=true") => who.Write($"{at}/{id}?rev={rev}&had={had}&time={DateTime.UtcNow.Ticks}{more}", new MemoryStream(what));
        Task<List<NamedSave>> List(ServerClient who) => who.Send<List<NamedSave>>(HttpMethod.Get, at);
        static async Task<byte[]> All(Task<Stream> from) { await using var s = await from; var m = new MemoryStream(); await s.CopyToAsync(m); return m.ToArray(); }

        // Shared by Ben, and seen by the others but not by guests.
        await Put(ben, "x1", "aa", "", Packed(1), "&state=true&name=%20Boss%20%20rush&core=c0re&disc=1");
        while (await live.Receive(wait.Token) is { } heard) if (heard.Kind == NamedSaves.Told) { Assert.Equal("1a2b", heard.Text); break; }
        var one = Assert.Single(await List(ann));
        Assert.Equal(("Boss rush", b, "Ben", true), (one.Name, one.By, one.ByName, one.May)); // Ann owns the server.
        Assert.Equal((true, "c0re", 1), (one.Plays[0].State, one.Plays[0].Core, one.Plays[0].Disc));
        Assert.False(Assert.Single(await List(cy)).May);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(List(guest)));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(Put(guest, "x2", "aa", "", Packed(1), "&state=true&name=x")));
        Assert.Equal(Packed(1).Length, (await All(ann.Read($"{at}/x1?rev=aa"))).Length);
        Assert.Equal(1, (await All(ann.Read($"{at}/x1/picture?rev=aa")))[0]);

        // Two go on from the same place: the second one is told, and nothing of the first is lost.
        await Put(ann, "x1", "bb", "aa", Packed(2), $"&state=true&seconds=600&with={b},nobody,{b}");
        await Put(ann, "x1", "bb", "aa", Packed(2)); // The answer was not heard.
        Assert.Equal(HttpStatusCode.Conflict, await Refused(Put(cy, "x1", "cc", "aa", Packed(3))));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(Put(cy, "x1", "cc", "", Packed(3), "&state=true&name=x")));
        one = Assert.Single(await List(cy));
        Assert.Equal(["aa", "bb"], one.Plays.Select(p => p.Rev));
        Assert.Equal(("Ann,Ben", $"{a},{b}", 600L), (string.Join(',', one.Plays[1].Names), string.Join(',', one.Plays[1].People), one.Plays[1].Seconds));

        // Who plays it now, until their VibeCast is gone.
        await ben.Send<object>(HttpMethod.Post, at + "/x1/playing", new PlayingAsk(true));
        Assert.Equal([b], Assert.Single(await List(ann)).Now);
        await bens.Close();
        for (var i = 0; i < 100 && (await List(ann))[0].Now.Count > 0; i++) await Task.Delay(50);
        Assert.Empty((await List(ann))[0].Now);

        // Names, and going back.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(cy.Send<object>(HttpMethod.Put, at + "/x1/name", new NameAsk("Mine"))));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(ben.Send<object>(HttpMethod.Put, at + "/x1/name", new NameAsk(" "))));
        await ben.Send<object>(HttpMethod.Put, at + "/x1/name", new NameAsk("Final castle"));
        await cy.Send<object>(HttpMethod.Post, at + "/x1/restore", new RevAsk("aa"));
        one = Assert.Single(await List(ann));
        Assert.Equal(("Final castle", "aa bb aa"), (one.Name, string.Join(' ', one.Plays.Select(p => p.Rev))));
        Assert.All(one.Plays, p => Assert.True(p.Kept));

        // Only the older ones go, and all plays stay in the list.
        for (var i = 0; i < 14; i++) await Put(ann, "x1", $"r{i}", i == 0 ? "aa" : $"r{i - 1}", Packed((byte)i));
        one = Assert.Single(await List(ann));
        Assert.Equal((17, 11), (one.Plays.Count, one.Plays.Where(p => p.Kept).Select(p => p.Rev).Distinct().Count()));
        Assert.Equal(HttpStatusCode.Gone, await Refused(All(ann.Read($"{at}/x1?rev=aa"))));

        // What is not a save, or didn't arrive whole, changes nothing.
        foreach (var (what, more) in new[] { (Packed(1, other: "game.sfc"), "&state=true"), (Packed(1, false), "&state=true"), (new byte[50], "&state=true"), (Packed(1), "") })
            Assert.Equal(HttpStatusCode.BadRequest, await Refused(Put(ann, "x3", "aa", "", what, more + "&name=Bad")));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(Put(ann, "x3", "aa", "", Packed(1))));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(Put(ann, "..%2Fx", "aa", "", Packed(1), "&state=true&name=x")));
        await Put(ann, "x4", "aa", "", Packed(1, false), "&name=Cartridge");
        Assert.Equal(2, (await List(ann)).Count);

        // Deleted: nobody can go on with it, and says so to whoever still plays it.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Send<object>(HttpMethod.Delete, at + "/x4")));
        await ben.Send<object>(HttpMethod.Delete, at + "/x1");
        Assert.Equal(HttpStatusCode.Gone, await Refused(Put(ann, "x1", "zz", "r13", Packed(1))));
        await _server.Stop();
        await _server.Start();
        Assert.Equal("Cartridge", Assert.Single(await List(ann)).Name);
        foreach (var c in new[] { ben, cy, guest }) c.Dispose();
    }

    [Fact]
    public async Task The_saves_of_everybody_become_shared_saves()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me;
        Task Old(string name, string rev, string had, byte mark) => ann.Write($"v1/saves/all/1a2b/{name}?rev={rev}&had={had}&time=5&note=2", new MemoryStream([mark]));
        Task<List<NamedSave>> List() => ann.Send<List<NamedSave>>(HttpMethod.Get, "v1/shared-saves/1a2b");
        await Old("auto.png", "p1", "", 9);
        await Old("auto.state", "a1", "", 1);
        await Old("3.state", "c1", "", 3);
        await Old("memory.zip", "m1", "", 4);
        var all = await List();
        Assert.Equal(["set-3", "set-auto"], all.Select(s => s.Id).Order());
        var auto = all.Find(s => s.Id == "set-auto")!;
        Assert.Equal((a, "Ann", 2, true), (auto.By, auto.ByName, auto.Plays[0].Disc, auto.Plays[0].State));
        Assert.Equal(2, (await List()).Count);

        // An older VibeCast goes on with the set.
        await Old("auto.state", "a2", "a1", 2);
        Assert.Equal(["a1", "a2"], (await List()).Find(s => s.Id == "set-auto")!.Plays.Select(p => p.Rev));
        // Now somebody went on with it here, and the older one as well.
        await ann.Write("v1/shared-saves/1a2b/set-auto?rev=n1&had=a2&time=7&state=true", new MemoryStream(Packed(1)));
        await Old("auto.state", "a3", "a2", 3);
        all = await List();
        Assert.Equal((3, "n1"), (all.Count, all.Find(s => s.Id == "set-auto")!.Plays[^1].Rev));
        Assert.Equal("a3", all.Find(s => s.Id == "set-auto-a3")!.Plays[^1].Rev);
        // One that was deleted stays so, and the set is as it was.
        await ann.Send<object>(HttpMethod.Delete, "v1/shared-saves/1a2b/set-3");
        Assert.Equal(2, (await List()).Count);
        Assert.Equal(4, (await ann.Send<List<SharedSave>>(HttpMethod.Get, "v1/saves/all/1a2b")).Count);
    }

    [Fact]
    public async Task Pictures_of_games_are_kept_for_everybody()
    {
        using var a = new ServerClient(_server.Address);
        await a.Join("One", await _server.Setup());
        await a.Add(new("Ann", "fox", 0));
        byte[] picture = [0x89, (byte)'P', (byte)'N', (byte)'G', .. new byte[2 << 20]]; // More than anything else may be.
        var key = new string('a', 32);
        Task Send(ServerClient by, string to, byte[] what) => by.Write("v1/art/" + to, new MemoryStream(what));
        var none = await a.Send<SharedArt>(HttpMethod.Get, "v1/art");
        Assert.True(none is { Keys: [], Add: true, Manuals: true });
        Assert.Equal(HttpStatusCode.NotFound, await Refused(a.Read("v1/art/" + key)));
        await Send(a, key, picture);
        await Send(a, key, [0xFF, 0xD8, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0]); // The first one stays.
        foreach (var bad in new[] { "short", new string('A', 32), new string('g', 32) }) Assert.Equal(HttpStatusCode.BadRequest, await Refused(Send(a, bad, picture)));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(Send(a, new string('b', 32), "<html>not a picture"u8.ToArray())));
        // A manual may be larger than any picture, and has a folder of its own.
        byte[] manual = [.. "%PDF-1.4"u8, .. new byte[41 << 20]];
        var paper = new string('d', 32);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await Refused(Send(a, new string('b', 32), [.. picture, .. manual])));
        await Send(a, paper, manual);
        Assert.True(File.Exists(Path.Combine(_server.Data, "manuals", "dd", paper)));

        // A guest sees them and adds none.
        using var guest = new ServerClient(_server.Address);
        await guest.Join("Two", (await a.Invite(new InviteAsk(Level.Guest))).Code);
        await guest.Add(new("Gus", "owl", 1));
        await _server.Stop();
        await _server.Start();
        var all = await guest.Send<SharedArt>(HttpMethod.Get, "v1/art?have=" + none.Rev);
        Assert.False(all.Add);
        Assert.Equal([key, paper], all.Keys);
        Assert.Empty((await guest.Send<SharedArt>(HttpMethod.Get, "v1/art?have=" + all.Rev)).Keys);
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(Send(guest, new string('c', 32), [0xFF, 0xD8, 0xFF])));
        var got = new MemoryStream();
        await using (var from = await guest.Read("v1/art/" + key)) await from.CopyToAsync(got);
        Assert.Equal(picture, got.ToArray());
        got.SetLength(0);
        await using (var from = await guest.Read("v1/art/" + paper)) await from.CopyToAsync(got);
        Assert.True(got.GetBuffer().AsSpan(0, (int)got.Length).SequenceEqual(manual));
        using var stranger = new ServerClient(_server.Address);
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(stranger.Read("v1/art/" + key)));
    }

    [Fact]
    public async Task Games_are_listed_fetched_in_parts_and_taken()
    {
        using var a = new ServerClient(_server.Address);
        await a.Join("One", await _server.Setup());
        await a.Add(new("Ann", "fox", 0));
        var folder = Path.Combine(_server.Data, "games");
        var rom = new byte[0x8000];
        rom[5] = 1;
        var old = DateTime.UtcNow.AddDays(-1);
        void Put(string name, byte[] what) { var f = Path.Combine(folder, name); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllBytes(f, what); File.SetLastWriteTimeUtc(f, old); }
        Put("One.sfc", rom);
        Put("in/Copied.smc", [.. new byte[512], .. rom]);
        Put("Disc.cue", "FILE \"Disc.bin\" BINARY"u8.ToArray());
        Put(".hidden", rom);
        using (var zip = new MemoryStream())
        {
            using (var z = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, true)) using (var e = z.CreateEntry("Two.sfc").Open()) e.Write(rom);
            Put("Two.zip", zip.ToArray());
        }
        using var wait = new CancellationTokenSource(60_000);
        using var live = new LiveSocket(await a.Open(wait.Token));
        await a.Send<object>(HttpMethod.Post, "v1/games/look");
        while ((await live.Receive(wait.Token))!.Kind != "games") { }
        var index = await a.Send<SharedIndex>(HttpMethod.Get, "v1/games?have=");
        Assert.Equal(["Disc.cue", "in/Copied.smc", "One.sfc", "Two.zip"], index.Files.Select(f => f.Path).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Single(index.Files.SelectMany(f => f.Roms ?? []).Select(r => (r.Crc, r.Length)).Distinct());
        Assert.StartsWith("FILE", index.Files.Single(f => f.Text is not null).Text);
        Assert.Empty((await a.Send<SharedIndex>(HttpMethod.Get, "v1/games?have=" + index.Rev)).Files);

        await using (var part = await a.Read("v1/games/file?path=One.sfc", 4, 3))
        {
            var b = new MemoryStream();
            await part.CopyToAsync(b);
            Assert.Equal([0, 1, 0], b.ToArray());
        }
        foreach (var bad in new[] { "../server.json", ".hidden", "certificate.pfx", "/etc/passwd" }) Assert.Equal(HttpStatusCode.NotFound, await Refused(a.Read("v1/games/file?path=" + Uri.EscapeDataString(bad))));

        Task Send(string to, byte[] what) => a.Write($"v1/games/file?path={Uri.EscapeDataString(to)}&time={old.Ticks}", new MemoryStream(what));
        var large = new byte[3 << 20]; // More than anything else may be.
        await Send("Super Nintendo/New one.sfc", large);
        Assert.Equal(HttpStatusCode.Conflict, await Refused(Send("Super Nintendo/New one.sfc", rom)));
        foreach (var bad in new[] { "../out.sfc", "a/../../out.sfc", "/out.sfc", "C:/out.sfc", "a//b.sfc", "x.part", "" }) Assert.Equal(HttpStatusCode.BadRequest, await Refused(Send(bad, rom)));
        await a.Send<object>(HttpMethod.Post, "v1/games/look");
        var there = (await a.Send<SharedIndex>(HttpMethod.Get, "v1/games?have=")).Files.Single(f => f.Path == "Super Nintendo/New one.sfc");
        Assert.Equal((large.Length, old.Ticks), (there.Size, there.Time));
        using var stranger = new ServerClient(_server.Address);
        Assert.Equal(HttpStatusCode.Unauthorized, await Refused(stranger.Read("v1/games/file?path=One.sfc")));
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
}

public class OpenServerTests : IAsyncLifetime
{
    private readonly RunningServer _server = new() { Open = true };
    public Task InitializeAsync() => _server.InitializeAsync();
    public Task DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task Nobody_owns_it_without_the_invitation_in_its_folder()
    {
        async Task<string> Why(Task asked) => (await Assert.ThrowsAsync<ServerRefused>(() => asked)).Message;
        using var stranger = new ServerClient(_server.Address);
        var hello = await stranger.Hello();
        Assert.True(hello.Open && hello.Claimed && hello.Setup); // An older VibeCast would else try without a code.
        Assert.InRange(hello.Now, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 60_000, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Assert.Contains("needs its setup code", await Why(stranger.Join("Stranger", null)));
        var file = Path.Combine(_server.Data, "setup-code.txt");
        while (!File.Exists(file)) await Task.Delay(50);
        var first = ServerInvite.Read(await File.ReadAllTextAsync(file))!;
        Assert.Equal(IPAddress.Loopback, ServerInvite.Address(first));

        using var owner = new ServerClient(_server.Address);
        await owner.Join("One", first);
        var state = await owner.Add(new("Ann", "fox", 0));
        Assert.True(state.People.Single().Owner);
        Assert.Equal(_server.Address, state.Outside);
        Assert.False(File.Exists(file));
        Assert.Contains("incorrect", await Why(stranger.Join("Stranger", first))); // It worked once.

        // Wrong ones end neither the invitation nor a restart does, and whoever goes on trying is turned away.
        var invite = (await owner.Invite()).Code;
        for (var i = 0; i < 9; i++) Assert.Contains("incorrect", await Why(stranger.Join("Stranger", ServerInvite.Make(null))));
        Assert.Contains("Too many", await Why(stranger.Join("Stranger", ServerInvite.Make(null))));
        await _server.Stop();
        await _server.Start();
        using var friend = new ServerClient(_server.Address);
        await friend.Join("Two", invite);
        Assert.False((await friend.Add(new("Ben", "bear", 1))).People.Single(p => p.Name == "Ben").Owner);
        Assert.False(File.Exists(file));
    }
}

public class ServerWordsTests
{
    [Fact]
    public void Invitations()
    {
        var at = IPAddress.Parse("203.0.113.7");
        for (var i = 0; i < 200; i++)
        {
            var invite = ServerInvite.Make(at);
            Assert.Equal(invite, ServerInvite.Read(" " + ServerInvite.Show(invite).ToLowerInvariant().Replace('0', 'o').Replace('1', 'l') + "\n"));
            Assert.Equal(at, ServerInvite.Address(invite));
        }
        Assert.Null(ServerInvite.Address(ServerInvite.Make(null)));
        var good = ServerInvite.Make(at);
        Assert.True(Enumerable.Range(0, 32).Count(i => ServerInvite.Read(good[..7] + "0123456789ABCDEFGHJKMNPQRSTVWXYZ"[i] + good[8..]) is not null) < 8); // Most mistakes are told.
        Assert.Null(ServerInvite.Read("123456"));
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
