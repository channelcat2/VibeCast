using System.Collections.Concurrent;
using System.Net.WebSockets;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Every VibeCast that is connected right now, and what each is told as it happens.</summary>
internal sealed class Hub(Store store, string title)
{
    private sealed class Line(string device, LiveSocket socket, CancellationTokenSource stop)
    {
        public string Device { get; } = device;
        public LiveSocket Socket { get; } = socket;
        public CancellationTokenSource Stop { get; } = stop;
        /// <summary>What waits to be sent. One that takes nothing for long is dropped, so that it holds up nobody else.</summary>
        public System.Threading.Channels.Channel<Live> Out { get; } = System.Threading.Channels.Channel.CreateBounded<Live>(256);
    }

    private readonly ConcurrentDictionary<string, Line> _lines = []; // By device. A new connection of the same one takes over.

    /// <summary>Nobody would notice if the server were away for a few seconds.</summary>
    public bool Quiet => true;

    public ServerState State(string device)
    {
        var online = _lines.Keys.Select(d => store.Device(d)?.Person).OfType<string>().ToHashSet();
        return new(title, device, store.Device(device)?.Person,
            [.. store.People.Select(p => new Person(p.Id, p.Name, p.Face, p.Colour) { Owner = p.Owner, Online = online.Contains(p.Id) })]);
    }

    /// <summary>Tells everybody how things are now.</summary>
    public void Tell() { foreach (var l in _lines.Values) Say(l, new Live("state") { State = State(l.Device) }); }

    private static void Say(Line l, Live message) { if (!l.Out.Writer.TryWrite(message)) l.Stop.Cancel(); }

    public void Drop(string device) { if (_lines.TryGetValue(device, out var l)) l.Stop.Cancel(); }

    public async Task Serve(string device, WebSocket socket, CancellationToken stopping)
    {
        using var live = new LiveSocket(socket);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var line = new Line(device, live, stop);
        _lines.AddOrUpdate(device, line, (_, old) => { old.Stop.Cancel(); return line; });
        Tell();
        var sending = Task.Run(async () =>
        {
            try
            {
                await foreach (var m in line.Out.Reader.ReadAllAsync(stop.Token))
                {
                    using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    slow.CancelAfter(10_000);
                    await live.Send(m, slow.Token);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { stop.Cancel(); }
        }, CancellationToken.None);
        try { while (await live.Receive(stop.Token) is { } message) Heard(line, message); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or System.Text.Json.JsonException) { }
        finally
        {
            _lines.TryRemove(new(device, line));
            stop.Cancel();
            await sending;
            await live.Close();
            Tell();
        }
    }

    private static void Heard(Line from, Live message) { if (message.Kind == "ping") Say(from, new Live("pong")); }
}
