using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace VibeCast.Server;

/// <summary>
/// Passes a game on that one person of a party runs, or the screen of the host: its picture and sound to everybody who looks on, and their buttons back. What is in the
/// messages is between the VibeCasts. The server only knows the first byte of what is shown: 1 is a picture that stands on its own, 2 one that
/// needs those before it, 10 is only for those whose bits are set in the two bytes after it, anything else must arrive. What comes back is given on with the number of who sent it in front.
/// </summary>
/// <param name="may">Whether a person may look on.</param>
/// <param name="shows">Whether a person may show, where not everybody who looks on may.</param>
internal sealed class Relay(Func<string, string, bool> may, Func<string, string, bool>? shows = null)
{
    public const byte Whole = 1, Part = 2, Some = 10, Server = 255, Came = 1, Left = 2, WantsWhole = 3;
    private const int Most = 1 << 20, MostWatchers = 16;

    private sealed class Show(string key, string person)
    {
        public string Key { get; } = key;
        public string Person { get; } = person;
        public Outbox Out { get; } = new();
        public CancellationTokenSource Stop { get; } = new();
        public ConcurrentDictionary<byte, Watcher> Watchers { get; } = [];
        private long _asked;
        /// <summary>Asks for a picture that stands on its own, but not again and again.</summary>
        public void Ask()
        {
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref _asked) < 300) return;
            Interlocked.Exchange(ref _asked, now);
            Out.Pass([Server, WantsWhole]);
        }
    }
    private sealed record Watcher(string Person, Outbox Out, CancellationTokenSource Stop);

    private readonly ConcurrentDictionary<string, Show> _shows = [];

    /// <summary>Takes the game of a person until they stop or the connection ends.</summary>
    public async Task Give(string key, string person, WebSocket socket, CancellationToken stopping)
    {
        var show = new Show(key, person);
        if (!_shows.TryAdd(key, show)) return;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping, show.Stop.Token);
        try
        {
            await Both(socket, show.Out, stop, message =>
            {
                var some = message[0] == Some && message.Length > 2 ? message[1] | message[2] << 8 : -1;
                foreach (var (n, w) in show.Watchers) if ((some >> n & 1) != 0 && w.Out.Put(message)) show.Ask();
            });
        }
        finally
        {
            _shows.TryRemove(key, out _);
            foreach (var w in show.Watchers.Values) w.Stop.Cancel();
        }
    }

    /// <summary>Shows it to a person, and passes on what they press.</summary>
    public async Task Look(string key, string person, WebSocket socket, CancellationToken stopping)
    {
        if (!_shows.TryGetValue(key, out var show)) return;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping, show.Stop.Token);
        var me = new Watcher(person, new Outbox(waits: true), stop);
        byte number = 0;
        while (number < MostWatchers && !show.Watchers.TryAdd(number, me)) number++;
        if (number == MostWatchers) return;
        show.Out.Pass([Server, Came, number, .. Encoding.UTF8.GetBytes(person)]);
        show.Ask();
        try { await Both(socket, me.Out, stop, message => show.Out.Pass([number, .. message])); }
        finally
        {
            show.Watchers.TryRemove(number, out _);
            show.Out.Pass([Server, Left, number]);
        }
    }

    public bool Has(string key) => _shows.ContainsKey(key);

    /// <summary>Whoever is not in the party any more, or whose game it no longer watches, is let go.</summary>
    public void Check()
    {
        foreach (var show in _shows.Values)
        {
            if (!(shows ?? may)(show.Person, show.Key)) { show.Stop.Cancel(); continue; }
            foreach (var w in show.Watchers.Values) if (!may(w.Person, show.Key)) try { w.Stop.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    private static async Task Both(WebSocket socket, Outbox box, CancellationTokenSource stop, Action<byte[]> take)
    {
        var sending = Task.Run(async () =>
        {
            try
            {
                while (await box.Take(stop.Token) is { } m)
                {
                    using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    slow.CancelAfter(10_000);
                    await socket.SendAsync(m, WebSocketMessageType.Binary, true, slow.Token);
                }
            }
            catch (Exception e) when (Over(e)) { stop.Cancel(); }
        }, CancellationToken.None);
        try
        {
            var (buffer, all) = (new byte[1 << 16], new MemoryStream());
            while (true)
            {
                var got = await socket.ReceiveAsync(buffer.AsMemory(), stop.Token);
                if (got.MessageType == WebSocketMessageType.Close) break;
                all.Write(buffer, 0, got.Count);
                if (all.Length > Most) break;
                if (!got.EndOfMessage) continue;
                if (all.Length > 0) take(all.ToArray());
                all.SetLength(0);
            }
        }
        catch (Exception e) when (Over(e)) { }
        stop.Cancel();
        await sending;
        try { using var wait = new CancellationTokenSource(1000); await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, wait.Token); }
        catch (Exception e) when (Over(e) || e is InvalidOperationException) { }
    }

    private static bool Over(Exception e) => e is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException;
}

/// <summary>
/// What waits to be sent to one place. A line that is too slow for the pictures must not fall further and further behind, so those that wait
/// are then left out, up to the next one that stands on its own.
/// </summary>
/// <param name="waits">Nothing can be shown before the first picture that stands on its own.</param>
internal sealed class Outbox(bool waits = false)
{
    /// <summary>Pictures that may wait: a fifth of a second.</summary>
    public const int Pictures = 12;
    private const int Most = 2000;

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _there = new(0);
    private List<byte[]> _all = [];
    private bool _skips = waits;

    /// <summary>Lines it up. True when a picture that stands on its own is needed.</summary>
    public bool Put(byte[] message)
    {
        lock (_gate)
        {
            if (message[0] == Relay.Whole)
            {
                _all.RemoveAll(Picture); // Those before it are of no use now.
                _skips = false;
            }
            else if (message[0] == Relay.Part)
            {
                if (!_skips && _all.Count(Picture) >= Pictures) { _all.RemoveAll(Picture); _skips = true; }
                if (_skips) return true;
            }
            Add(message);
            return false;
        }
        static bool Picture(byte[] m) => m[0] is Relay.Whole or Relay.Part;
    }

    /// <summary>Lines up what must arrive whatever it begins with, such as the number of who sent it, which can look like a picture.</summary>
    public void Pass(byte[] message) { lock (_gate) Add(message); }

    private void Add(byte[] message)
    {
        if (_all.Count >= Most) return; // It takes nothing at all, and is cut off soon.
        _all.Add(message);
        _there.Release();
    }

    public async Task<byte[]?> Take(CancellationToken ct)
    {
        while (true)
        {
            await _there.WaitAsync(ct);
            lock (_gate)
            {
                if (_all.Count == 0) continue; // It was left out meanwhile.
                var first = _all[0];
                _all.RemoveAt(0);
                return first;
            }
        }
    }
}
