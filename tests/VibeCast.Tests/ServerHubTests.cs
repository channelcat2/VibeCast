using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

public sealed class ServerHubTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("vibecast-hub").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>A connection that only listens.</summary>
    private sealed class Ear : WebSocket
    {
        public readonly ConcurrentQueue<Live> Heard = new();
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType type, bool end, CancellationToken ct) { Heard.Enqueue(JsonSerializer.Deserialize<Live>(buffer, ServerClient.Json)!); return Task.CompletedTask; }
        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken ct) { await Task.Delay(-1, ct); throw new OperationCanceledException(); }
        public override WebSocketState State => WebSocketState.Open;
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override string? SubProtocol => null;
        public override void Abort() { }
        public override Task CloseAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) => Task.CompletedTask;
        public override Task CloseOutputAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) => Task.CompletedTask;
        public override void Dispose() { }
    }

    /// <summary>Somebody came in while the server was just telling everybody how things are, and was shown as offline until something else happened.</summary>
    [Fact]
    public async Task What_everybody_hears_last_is_how_things_are()
    {
        var store = new Store(_folder);
        string Device(string name, Level level) => store.Of(store.Admit(name, level)!)!.Id;
        var (one, two) = (Device("One", Level.Owner), Device("Two", Level.Member));
        store.Add(one, new Profile("Ana", "cat", 1));
        var bo = store.Add(two, new Profile("Bo", "fox", 2))!.Id;
        using var stop = new CancellationTokenSource();
        using var held = new ManualResetEventSlim(true);
        using var inside = new ManualResetEventSlim();
        // The title is asked for after it was looked who is there, so the first who asks can be held up right there.
        var holds = 0;
        var hub = new Hub(store, new Parties(_folder) { Blocks = store.Blocks }, new Tips(_folder), () => { if (Interlocked.CompareExchange(ref holds, 2, 1) == 1) { inside.Set(); held.Wait(); } return "Home"; }, () => null, new Connections(_folder, store, _ => false));
        var (ana, other) = (new Ear(), new Ear());
        var all = new List<Task> { Task.Run(() => hub.Serve(one, ana, stop.Token)) };
        await Until(() => !ana.Heard.IsEmpty);
        held.Reset();
        holds = 1;
        var late = Task.Run(hub.Tell);
        inside.Wait();
        all.Add(Task.Run(() => hub.Serve(two, other, stop.Token)));
        await Task.WhenAny(Until(() => !other.Heard.IsEmpty), Task.Delay(1000)); // Long enough to overtake the other, if it can.
        held.Set();
        await late;
        await Until(() => !other.Heard.IsEmpty);
        await Task.Delay(200);
        Assert.True(ana.Heard.Last(m => m.State is not null).State!.People.Single(p => p.Id == bo).Online);
        stop.Cancel();
        await Task.WhenAll(all);
    }

    private static async Task Until(Func<bool> so)
    {
        for (var began = Environment.TickCount64; !so(); await Task.Delay(10)) if (Environment.TickCount64 - began > 30_000) throw new TimeoutException();
    }
}
