using System.Diagnostics;
using System.Net.WebSockets;
using VibeCast.Core;

namespace VibeCast.Mirror;

/// <summary>
/// What goes over the server's relay between the screen of a host and those who look on. The first byte says what it is, and the server knows the
/// first two of them: see its Relay.
/// </summary>
internal static class Word
{
    /// <summary>A picture that stands on its own, and one that needs those before it: its size, when it was seen by the clock of the host, and the video.</summary>
    public const byte Whole = 1, Part = 2;
    /// <summary>There is something on the host's screen that is only for them.</summary>
    public const byte Hidden = 3;
    /// <summary>From a guest: the time of a picture that has arrived.</summary>
    public const byte Got = 4;
    public const byte Server = 255, Came = 1, Left = 2, WantsWhole = 3;
    public const int Head = 9;

    public static byte[] Picture(bool whole, int w, int h, uint at, byte[] video)
    {
        var m = new byte[Head + video.Length];
        m[0] = whole ? Whole : Part;
        BitConverter.TryWriteBytes(m.AsSpan(1), (ushort)w);
        BitConverter.TryWriteBytes(m.AsSpan(3), (ushort)h);
        BitConverter.TryWriteBytes(m.AsSpan(5), at);
        video.CopyTo(m, Head);
        return m;
    }
}

/// <summary>One connection to the relay, which comes back by itself when it broke. Sends in order, on a thread of its own choice.</summary>
internal sealed class Line : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private readonly Queue<byte[]> _out = [];
    private readonly SemaphoreSlim _there = new(0);
    private readonly Action<byte[]> _take;
    private readonly Action<bool> _state;
    private volatile bool _open;

    /// <param name="take">What came, one after the other.</param>
    /// <param name="state">The connection is there, or was lost.</param>
    public Line(IServer server, string path, Action<byte[]> take, Action<bool> state)
    {
        (_take, _state) = (take, state);
        _ = Task.Run(() => Run(server, path));
    }

    public bool Open => _open;
    /// <summary>So much waits to be sent.</summary>
    public int Waiting { get { lock (_gate) return _out.Count; } }

    public void Send(byte[] m)
    {
        if (!_open) return;
        lock (_gate) _out.Enqueue(m);
        _there.Release();
    }

    private async Task Run(IServer server, string path)
    {
        var ct = _stop.Token;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var socket = await server.Open(path, ct).ConfigureAwait(false);
                using var over = CancellationTokenSource.CreateLinkedTokenSource(ct);
                lock (_gate) _out.Clear();
                _open = true;
                _state(true);
                var sends = Sends(socket, over);
                try { await Takes(socket, over.Token).ConfigureAwait(false); }
                finally
                {
                    _open = false;
                    over.Cancel();
                    await sends.ConfigureAwait(false);
                    _state(false);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or System.IO.IOException or System.Net.Http.HttpRequestException or ObjectDisposedException or InvalidOperationException or ServerRefused) { }
            try { await Task.Delay(700, ct).ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
    }

    private async Task Sends(WebSocket socket, CancellationTokenSource over)
    {
        try
        {
            while (true)
            {
                await _there.WaitAsync(over.Token).ConfigureAwait(false);
                byte[] m;
                lock (_gate) if (!_out.TryPeek(out m!)) continue;
                await socket.SendAsync(m, WebSocketMessageType.Binary, true, over.Token).ConfigureAwait(false);
                lock (_gate) if (_out.Count > 0) _out.Dequeue();
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or System.IO.IOException or ObjectDisposedException) { over.Cancel(); }
    }

    private async Task Takes(WebSocket socket, CancellationToken ct)
    {
        var (buffer, all) = (new byte[1 << 16], new System.IO.MemoryStream());
        while (true)
        {
            var got = await socket.ReceiveAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close) return;
            all.Write(buffer, 0, got.Count);
            if (all.Length > 4 << 20) return;
            if (!got.EndOfMessage) continue;
            if (all.Length > 0) _take(all.ToArray());
            all.SetLength(0);
        }
    }

    public void Dispose() => _stop.Cancel();
}
