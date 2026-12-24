using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace VibeCast.Core;

/// <summary>
/// The connection to one receiver. Connects by itself, and again when it is lost. What it hears comes on any thread.
/// Presses go before questions, and never pile up: while <see cref="Busy"/>, the caller drops them, so that nothing goes on turning after the button is let go.
/// </summary>
public abstract class ReceiverLink : IDisposable
{
    public event Action<string>? Heard;
    protected void Hear(string message) => Heard?.Invoke(message);
    public virtual bool Busy => false;
    /// <summary>A press.</summary>
    public abstract void Send(IEnumerable<string> messages);
    /// <summary>A question. Left out when the last ones are still waiting.</summary>
    public abstract void Ask(IEnumerable<string> messages);
    public abstract void Dispose();

    /// <summary>Throws a SocketException when another program is in the way.</summary>
    public static ReceiverLink Open(ReceiverInfo r, ReceiverKind kind, Action<string> heard)
    {
        var to = IPAddress.Parse(r.Address);
        ReceiverLink link = kind switch
        {
            DenonKind => new TcpLink(to, r.Port, new Lines("\r"), DenonKind.GapMs, kind.AskFirst),
            PioneerKind => new TcpLink(to, r.Port, new Lines("\r"), PioneerKind.GapMs, ["", .. kind.AskFirst]), // The first one only wakes it up.
            OnkyoKind => new TcpLink(to, r.Port, new Packets(), OnkyoKind.GapMs, kind.AskFirst),
            YamahaKind => new YamahaLink(to, r.Port, kind.AskFirst),
            UpnpKind => new UpnpLink(to, r.Port, r.Page),
            _ => new UdpLink(to, r.Port),
        };
        link.Heard += heard;
        link.Start();
        return link;
    }

    protected virtual void Start() { }
}

/// <summary>Emotiva's: single messages, answered to the port they were sent to.</summary>
public sealed class UdpLink : ReceiverLink
{
    private readonly Socket _socket;
    private readonly IPEndPoint _to;
    private volatile bool _closed;

    public UdpLink(IPAddress to, int port) => (_to, _socket) = (new(to, port), Bind(port, [to]));

    /// <param name="to">Who will be asked. When they are all pretended on this PC, nobody else can answer either: Windows would ask the person about the firewall, once for each copy of VibeCast.</param>
    public static Socket Bind(int port, IEnumerable<IPAddress> to)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        try
        {
            if (OperatingSystem.IsWindows()) s.IOControl(unchecked((int)0x9800000C), [0], null); // A receiver that is gone must not break the socket.
            s.Bind(new IPEndPoint(to.All(IPAddress.IsLoopback) ? IPAddress.Loopback : IPAddress.Any, port));
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    protected override void Start() => _ = Task.Run(async () =>
    {
        var buffer = new byte[4096];
        while (!_closed)
        {
            try
            {
                var got = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0)).ConfigureAwait(false);
                if (((IPEndPoint)got.RemoteEndPoint).Address.Equals(_to.Address)) Hear(Encoding.UTF8.GetString(buffer, 0, got.ReceivedBytes));
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { if (_closed) return; await Task.Delay(500).ConfigureAwait(false); }
        }
    });

    public override void Send(IEnumerable<string> messages)
    {
        foreach (var m in messages)
            try { _socket.SendTo(Encoding.UTF8.GetBytes(m), _to); }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { } // No network. It shows as not answering.
    }
    public override void Ask(IEnumerable<string> messages) => Send(messages);
    public override void Dispose() { _closed = true; _socket.Dispose(); }
}

/// <summary>How messages are put into a stream, and found in it again.</summary>
public abstract class Framing
{
    public const int Longest = 1 << 16;
    public abstract byte[] Wrap(string message);
    /// <summary>The next whole message, and how many bytes it and what lies before it took. 0 bytes when more has to come.</summary>
    public abstract (string? Message, int Bytes) Next(ReadOnlySpan<byte> got);
}

/// <summary>A message is a line.</summary>
public sealed class Lines(string end) : Framing
{
    public override byte[] Wrap(string message) => Encoding.ASCII.GetBytes(message + end);
    public override (string? Message, int Bytes) Next(ReadOnlySpan<byte> got)
    {
        var at = got.IndexOfAny((byte)'\r', (byte)'\n');
        return at < 0 ? (null, 0) : (at == 0 ? null : Encoding.ASCII.GetString(got[..at]), at + 1);
    }
}

/// <summary>Onkyo's packets: "ISCP", the size of the header and of the message, a version, and then "!1", the message and its end.</summary>
public sealed class Packets : Framing
{
    private const int Header = 16;
    public override byte[] Wrap(string message) => Pack("!1" + message + "\r");

    public static byte[] Pack(string text)
    {
        var all = new byte[Header + text.Length];
        "ISCP"u8.CopyTo(all);
        BinaryPrimitives.WriteInt32BigEndian(all.AsSpan(4), Header);
        BinaryPrimitives.WriteInt32BigEndian(all.AsSpan(8), text.Length);
        all[12] = 1;
        Encoding.ASCII.GetBytes(text, all.AsSpan(Header));
        return all;
    }

    /// <summary>The text of a packet, without its end.</summary>
    public static string? Unpack(ReadOnlySpan<byte> packet) => Size(packet) is var (head, size) && packet.Length >= head + size ? Text(packet.Slice(head, size)) : null;
    private static string Text(ReadOnlySpan<byte> b) => Encoding.ASCII.GetString(b).TrimEnd('\r', '\n', '\x1a', '\0');

    private static (int Head, int Size)? Size(ReadOnlySpan<byte> b)
    {
        if (b.Length < 12 || !b.StartsWith("ISCP"u8)) return null;
        var (head, size) = (BinaryPrimitives.ReadInt32BigEndian(b[4..]), BinaryPrimitives.ReadInt32BigEndian(b[8..]));
        return head is >= 12 and <= 256 && size is >= 0 and <= Longest ? (head, size) : null;
    }

    public override (string? Message, int Bytes) Next(ReadOnlySpan<byte> got)
    {
        var at = got.IndexOf("ISCP"u8);
        if (at < 0) return (null, Math.Max(0, got.Length - 3)); // The name may have come in two parts.
        var b = got[at..];
        if (b.Length < 12) return (null, at);
        if (Size(b) is not var (head, size)) return (null, at + 4);
        if (b.Length < head + size) return (null, at);
        var text = Text(b.Slice(head, size));
        return (text.StartsWith("!1") ? text[2..] : null, at + head + size);
    }
}

/// <summary>One lasting connection, over which the receiver also tells what changes by itself.</summary>
public sealed class TcpLink(IPAddress to, int port, Framing framing, int gapMs, IReadOnlyList<string> first) : ReceiverLink
{
    private const int AgainMs = 5000;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _lock = new();
    private readonly Queue<string> _presses = new(), _questions = new();
    private readonly SemaphoreSlim _more = new(0);
    private bool _open;

    protected override void Start() => _ = Task.Run(Run);
    public override bool Busy { get { lock (_lock) return _presses.Count > 0; } }

    public override void Send(IEnumerable<string> messages) => Put(_presses, messages);
    public override void Ask(IEnumerable<string> messages) { lock (_lock) if (_questions.Count > 0) return; Put(_questions, messages); }

    private void Put(Queue<string> to, IEnumerable<string> messages)
    {
        lock (_lock)
        {
            if (!_open) return; // A press from before must not arrive once it is back.
            foreach (var m in messages) { to.Enqueue(m); _more.Release(); }
        }
    }

    private async Task Run()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                using (var wait = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
                {
                    wait.CancelAfter(4000);
                    await socket.ConnectAsync(to, port, wait.Token).ConfigureAwait(false);
                }
                // In one go: somebody may ask at any moment, and what comes first has to go first. An older Pioneer loses the message that wakes it.
                lock (_lock) { _presses.Clear(); _questions.Clear(); while (_more.Wait(0)) { } _open = true; Put(_questions, first); }
                using var end = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                var write = Write(socket, end.Token);
                try { await Read(socket, end.Token).ConfigureAwait(false); }
                finally
                {
                    lock (_lock) _open = false;
                    end.Cancel();
                    try { await write.ConfigureAwait(false); } catch (Exception e) when (e is SocketException or OperationCanceledException) { }
                }
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException) { }
            try { await Task.Delay(AgainMs, _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
    }

    private async Task Read(Socket socket, CancellationToken ct)
    {
        var buffer = new byte[Framing.Longest + 512];
        var filled = 0;
        while (true)
        {
            var n = await socket.ReceiveAsync(buffer.AsMemory(filled), SocketFlags.None, ct).ConfigureAwait(false);
            if (n == 0) return;
            filled += n;
            var used = 0;
            while (used < filled)
            {
                var (message, bytes) = framing.Next(buffer.AsSpan(used, filled - used));
                if (bytes == 0) break;
                used += bytes;
                if (message is { Length: > 0 }) Hear(message);
            }
            buffer.AsSpan(used, filled - used).CopyTo(buffer);
            filled -= used;
            if (filled == buffer.Length) return; // Whatever this is, it isn't a receiver.
        }
    }

    private async Task Write(Socket socket, CancellationToken ct)
    {
        while (true)
        {
            await _more.WaitAsync(ct).ConfigureAwait(false);
            string? m;
            lock (_lock) if (!_presses.TryPeek(out m)) _questions.TryPeek(out m);
            if (m is null) continue;
            await socket.SendAsync(framing.Wrap(m), SocketFlags.None, ct).ConfigureAwait(false);
            await Task.Delay(gapMs, ct).ConfigureAwait(false);
            lock (_lock) { var from = _presses.TryPeek(out var p) && ReferenceEquals(p, m) ? _presses : _questions; from.TryDequeue(out _); } // Only now, so that it is busy until the next may go.
        }
    }

    public override void Dispose() => _stop.Cancel();
}

/// <summary>Over HTTP, one message after the other.</summary>
public abstract class WebLink : ReceiverLink
{
    private readonly HttpClient _http = Web(TimeSpan.FromSeconds(4));
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<string> _queue = Channel.CreateUnbounded<string>();
    private int _presses, _questions;

    /// <summary>Goes nowhere but to the address asked for.</summary>
    internal static HttpClient Web(TimeSpan patience) => new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3) }) { Timeout = patience, MaxResponseContentBufferSize = 1 << 20 };

    protected override void Start() => _ = Task.Run(Run);
    public override bool Busy => Volatile.Read(ref _presses) > 0;
    public override void Send(IEnumerable<string> messages) { foreach (var m in messages) { Interlocked.Increment(ref _presses); _queue.Writer.TryWrite("!" + m); } }
    public override void Ask(IEnumerable<string> messages)
    {
        if (Volatile.Read(ref _questions) > 0) return;
        foreach (var m in messages) { Interlocked.Increment(ref _questions); _queue.Writer.TryWrite(m); }
    }

    private async Task Run()
    {
        try
        {
            await foreach (var m in _queue.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
            {
                var press = m[0] == '!';
                try { await (press ? Press(m[1..]) : Question(m)).ConfigureAwait(false); }
                finally { Interlocked.Decrement(ref press ? ref _presses : ref _questions); }
            }
        }
        catch (OperationCanceledException) { }
        finally { _http.Dispose(); }
    }

    protected abstract Task Question(string m);
    protected abstract Task Press(string m);

    /// <summary>The answer, or null when there was none or it was an error.</summary>
    protected async Task<string?> Fetch(HttpRequestMessage what) => await Fetch(_http, what, _stop.Token).ConfigureAwait(false);

    internal static async Task<string?> Fetch(HttpClient http, HttpRequestMessage what, CancellationToken ct)
    {
        using (what)
            try
            {
                using var answer = await http.SendAsync(what, ct).ConfigureAwait(false);
                return answer.IsSuccessStatusCode ? await answer.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : null;
            }
            catch (Exception e) when (e is HttpRequestException or InvalidOperationException || e is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }

    public override void Dispose() => _stop.Cancel();
}

/// <summary>Yamaha's: every message is a web request of its own.</summary>
public sealed class YamahaLink(IPAddress to, int port, IReadOnlyList<string> first) : WebLink
{
    /// <summary>From this version on the receiver turns the volume by a step itself.</summary>
    private static readonly Version Steps = new(1, 17);
    private Version? _version;
    private readonly HashSet<string> _known = [];

    protected override async Task Question(string m)
    {
        if (await Get(m).ConfigureAwait(false) is { } answer) Hear(answer);
        foreach (var f in first) if (!_known.Contains(f) && await Get(f).ConfigureAwait(false) is { } features) { _known.Add(f); Hear(features); }
    }

    protected override async Task Press(string m)
    {
        if (!m.StartsWith(YamahaKind.TurnBy)) { await Get(m).ConfigureAwait(false); return; }
        var by = int.Parse(m[YamahaKind.TurnBy.Length..]);
        _version ??= await ApiVersion().ConfigureAwait(false);
        if (_version is null) return;
        if (_version >= Steps) { await Get($"main/setVolume?volume={(by > 0 ? "up" : "down")}&step={Math.Abs(by)}").ConfigureAwait(false); return; }
        // An older one has to be told a number, so it is asked where it is right before.
        if (await Get(YamahaKind.Status).ConfigureAwait(false) is not { } status || new YamahaKind().Read(status) is not { Level: { } at } s) return;
        await Get($"main/setVolume?volume={(int)Math.Clamp(at + by, 0, s.Highest ?? at)}").ConfigureAwait(false);
    }

    /// <summary>It is sent as a number, but 1.9 comes before 1.17.</summary>
    private async Task<Version?> ApiVersion()
    {
        if (await Get("system/getDeviceInfo").ConfigureAwait(false) is not { } text) return null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("api_version", out var v)) return null;
            var t = v.ToString();
            return Version.TryParse(t.Contains('.') ? t : t + ".0", out var version) ? version : null;
        }
        catch (JsonException) { return null; }
    }

    private Task<string?> Get(string what) => Fetch(new(HttpMethod.Get, $"http://{to}:{port}/YamahaExtendedControl/v1/{what}"));
}
