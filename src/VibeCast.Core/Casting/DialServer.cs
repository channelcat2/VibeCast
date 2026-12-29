using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Text;

namespace VibeCast.Core;

/// <summary>One network of this PC: its own address there, and how long the part is that all its devices share.</summary>
public sealed record DialPlace(IPAddress Address, int Prefix)
{
    public bool Has(IPAddress other)
    {
        if (other.IsIPv4MappedToIPv6) other = other.MapToIPv4();
        if (other.AddressFamily != AddressFamily.InterNetwork) return false;
        var mask = Prefix <= 0 ? 0 : uint.MaxValue << (32 - Math.Min(Prefix, 32));
        return (Number(Address) & mask) == (Number(other) & mask);
    }
    private static uint Number(IPAddress a) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(a.GetAddressBytes());
}

/// <summary>
/// Lets phones at home find this screen in their list, and tells it when one chose it: "DIscovery And Launch" of dial-multiscreen.org. It answers the
/// question for such screens, has a page with the name of this one, and an address that a phone sends its code to. It does nothing else, and only for
/// devices of the same network.
/// </summary>
/// <param name="name">As it is in the list of the phones.</param>
/// <param name="device">Stays the same from one start to the next, so that phones know it again.</param>
/// <param name="launch">A phone chose it: its code, and whether it is YouTube Music.</param>
/// <param name="running">Whether phones are connected already.</param>
public sealed class DialServer(string name, string device, Func<string, bool, Task<bool>> launch, Func<bool> running, Action<string> log) : IAsyncDisposable
{
    public const int Port = 56790, SearchPort = 1900;
    private const string Service = "urn:dial-multiscreen-org:service:dial:1", App = "/apps/YouTube", About = "/device.xml";
    private const int MostHead = 8192, MostBody = 4096, MostAtOnce = 16, MostAnswers = 20, AliveEveryMs = 600_000;
    private static readonly IPAddress Everybody = IPAddress.Parse("239.255.255.250");

    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _room = new(MostAtOnce);
    private readonly List<(DialPlace Place, TcpListener Pages, Socket? Search)> _all = [];
    private readonly List<Task> _tasks = [];
    private readonly Queue<long> _answers = [], _launches = [];

    /// <summary>Where its pages are, for each network.</summary>
    public IReadOnlyList<IPEndPoint> At => [.. _all.Select(a => (IPEndPoint)a.Pages.LocalEndpoint)];

    /// <summary>Listens on these networks. Throws when it can do so on none of them.</summary>
    /// <param name="port">Another one is taken when somebody else has it. 0 for any.</param>
    /// <param name="searchPort">Where phones ask. Another one only for tests.</param>
    public void Start(IEnumerable<DialPlace> places, int port = Port, int searchPort = SearchPort)
    {
        SocketException? wrong = null;
        foreach (var place in places)
        {
            TcpListener? pages = null;
            Socket? search = null;
            try
            {
                pages = Listen(place.Address, port);
                search = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                search.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); // Windows itself listens there as well.
                if (OperatingSystem.IsWindows()) search.IOControl(unchecked((int)0x9800000C), [0], null); // A phone that is gone must not break the socket.
                search.Bind(new IPEndPoint(place.Address, searchPort));
                if (!IPAddress.IsLoopback(place.Address))
                {
                    search.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(Everybody, place.Address));
                    search.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, place.Address.GetAddressBytes());
                    search.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                }
            }
            catch (SocketException e)
            {
                wrong = e;
                log($"casting: can't listen on one of the networks. {e.Message}");
                pages?.Stop();
                search?.Dispose();
                continue;
            }
            _all.Add((place, pages, search));
            _tasks.Add(Task.Run(() => Serve(place, pages)));
            _tasks.Add(Task.Run(() => Answer(place, pages, search)));
            if (!IPAddress.IsLoopback(place.Address)) _tasks.Add(Task.Run(() => Greet(pages, search)));
        }
        if (_all.Count == 0 && wrong is not null) throw wrong;
    }

    private static TcpListener Listen(IPAddress address, int port)
    {
        while (true)
        {
            var l = new TcpListener(address, port) { ExclusiveAddressUse = true };
            try { l.Start(MostAtOnce); return l; }
            catch (SocketException) when (port != 0) { l.Stop(); port = 0; }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        foreach (var (place, pages, search) in _all)
        {
            if (search is not null && !IPAddress.IsLoopback(place.Address)) Notify(pages, search, "ssdp:byebye");
            pages.Stop();
            search?.Dispose();
        }
        await Task.WhenAll(_tasks).ConfigureAwait(false);
    }

    // ---- Being found ----

    private async Task Answer(DialPlace place, TcpListener pages, Socket search)
    {
        var buffer = new byte[65536]; // As much as one can hold, for a longer one than this counts as an error.
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var got = await search.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), _stop.Token).ConfigureAwait(false);
                var from = (IPEndPoint)got.RemoteEndPoint;
                if (!place.Has(from.Address) || Asked(Encoding.ASCII.GetString(buffer, 0, got.ReceivedBytes)) is not { } what || !May(_answers, MostAnswers, 1000)) continue;
                try { await search.SendToAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=1800\r\nEXT:\r\nLOCATION: http://{pages.LocalEndpoint}{About}\r\nSERVER: Windows/10.0 UPnP/1.1 VibeCast/1.0\r\n"
                    + $"ST: {what}\r\nUSN: uuid:{device}::{Service}\r\nBOOTID.UPNP.ORG: 1\r\nCONFIGID.UPNP.ORG: 1\r\n\r\n"), SocketFlags.None, from, _stop.Token).ConfigureAwait(false); }
                catch (SocketException) { } // Nobody can be there, such as at the address for everybody. The next one counts.
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException) { try { await Task.Delay(500, _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { return; } }
        }
    }

    /// <summary>What a search looks for, when this is one. Null for anything else.</summary>
    internal static string? Asked(string text)
    {
        var lines = text.Split("\r\n");
        if (!lines[0].StartsWith("M-SEARCH * HTTP/1.", StringComparison.Ordinal)) return null;
        string Of(string key) => lines.Skip(1).FirstOrDefault(l => l.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..].Trim() ?? "";
        return Of("MAN").Trim('"') == "ssdp:discover" && Of("ST") is Service or "ssdp:all" ? Service : null;
    }

    /// <summary>Phones that are looking already hear of it at once.</summary>
    private async Task Greet(TcpListener pages, Socket search)
    {
        try
        {
            for (var i = 0; ; i++)
            {
                Notify(pages, search, "ssdp:alive");
                await Task.Delay(i == 0 ? 1000 : AliveEveryMs, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Notify(TcpListener pages, Socket search, string what)
    {
        try
        {
            search.SendTo(Encoding.ASCII.GetBytes($"NOTIFY * HTTP/1.1\r\nHOST: {Everybody}:{SearchPort}\r\nCACHE-CONTROL: max-age=1800\r\nLOCATION: http://{pages.LocalEndpoint}{About}\r\nNT: {Service}\r\nNTS: {what}\r\n"
                + $"SERVER: Windows/10.0 UPnP/1.1 VibeCast/1.0\r\nUSN: uuid:{device}::{Service}\r\nBOOTID.UPNP.ORG: 1\r\nCONFIGID.UPNP.ORG: 1\r\n\r\n"), new IPEndPoint(Everybody, SearchPort));
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { } // The network has just gone.
    }

    /// <summary>Not more than so many within a time.</summary>
    private static bool May(Queue<long> when, int most, int withinMs)
    {
        lock (when)
        {
            var now = Environment.TickCount64;
            while (when.TryPeek(out var t) && now - t > withinMs) when.Dequeue();
            if (when.Count >= most) return false;
            when.Enqueue(now);
            return true;
        }
    }

    // ---- Its pages ----

    private async Task Serve(DialPlace place, TcpListener pages)
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                client = await pages.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                if (client.Client.RemoteEndPoint is not IPEndPoint from || !place.Has(from.Address) || !_room.Wait(0)) { client.Dispose(); continue; }
                var caller = client;
                _ = Task.Run(async () => { try { await Talk(caller, $"{pages.LocalEndpoint}").ConfigureAwait(false); } finally { caller.Dispose(); _room.Release(); } });
            }
            catch (OperationCanceledException) { return; }
            // A caller that is gone at once must not end it for everybody else.
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { client?.Dispose(); try { await Task.Delay(200, _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { return; } }
        }
    }

    private async Task Talk(TcpClient client, string own)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        end.CancelAfter(5000);
        try
        {
            var stream = client.GetStream();
            var (status, more, body) = await Reply(stream, own, end).ConfigureAwait(false);
            var bytes = Encoding.UTF8.GetBytes(body);
            end.CancelAfter(5000);
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{more}{(bytes.Length > 0 ? "Content-Type: text/xml; charset=\"utf-8\"\r\n" : "")}Content-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"), end.Token).ConfigureAwait(false);
            await stream.WriteAsync(bytes, end.Token).ConfigureAwait(false);
            client.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    private async Task<(string Status, string More, string Body)> Reply(NetworkStream stream, string own, CancellationTokenSource end)
    {
        var (got, length, head) = (new byte[MostHead], 0, -1);
        while (head < 0)
        {
            if (length == got.Length) return ("431 Request Header Fields Too Large", "", "");
            var n = await stream.ReadAsync(got.AsMemory(length), end.Token).ConfigureAwait(false);
            if (n == 0) return ("400 Bad Request", "", "");
            length += n;
            head = got.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
        }
        var lines = Encoding.ASCII.GetString(got, 0, head).Split("\r\n");
        if (lines[0].Split(' ') is not [var method, var target, "HTTP/1.1" or "HTTP/1.0"]) return ("400 Bad Request", "", "");
        string? Of(string key) => lines.Skip(1).FirstOrDefault(l => l.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..].Trim();
        // A website must not get here: neither by a name of its own that leads to this PC, nor openly.
        if (Of("Host") != own) return ("403 Forbidden", "", "");
        if (Of("Origin") is { } origin && (origin == "null" || origin.StartsWith("http", StringComparison.OrdinalIgnoreCase) || origin.StartsWith("file", StringComparison.OrdinalIgnoreCase))) return ("403 Forbidden", "", "");

        var path = target.Split('?')[0];
        switch (method, path)
        {
            case ("GET", About):
                return ("200 OK", $"Application-URL: http://{own}/apps\r\n", $"""
                    <?xml version="1.0"?>
                    <root xmlns="urn:schemas-upnp-org:device-1-0"><specVersion><major>1</major><minor>0</minor></specVersion><device><deviceType>urn:schemas-upnp-org:device:tvdevice:1</deviceType>
                    <friendlyName>{SecurityElement.Escape(name)}</friendlyName><manufacturer>VibeCast</manufacturer><modelName>VibeCast</modelName><UDN>uuid:{device}</UDN></device></root>
                    """);
            case ("GET", App):
                return ("200 OK", "", $"""
                    <?xml version="1.0" encoding="UTF-8"?>
                    <service xmlns="urn:dial-multiscreen-org:schemas:dial" dialVer="2.1"><name>YouTube</name><options allowStop="false"/><state>{(running() ? "running" : "stopped")}</state>{(running() ? "<link rel=\"run\" href=\"run\"/>" : "")}</service>
                    """);
            case ("POST", App): break;
            case (_, About or App or App + "/run"): return ("405 Method Not Allowed", "", "");
            default: return ("404 Not Found", "", "");
        }

        if (Of("Transfer-Encoding") is not null || !int.TryParse(Of("Content-Length") ?? "0", System.Globalization.NumberStyles.None, null, out var size)) return ("411 Length Required", "", "");
        if (size > MostBody) return ("413 Content Too Large", "", "");
        if (Of("Expect") is not null) await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), end.Token).ConfigureAwait(false);
        var body = new byte[size];
        var there = Math.Min(size, length - head - 4);
        got.AsSpan(head + 4, there).CopyTo(body);
        await stream.ReadExactlyAsync(body.AsMemory(there), end.Token).ConfigureAwait(false);
        if (Read(Encoding.UTF8.GetString(body)) is not { } asked) return ("400 Bad Request", "", "");
        if (!May(_launches, 10, 60_000)) return ("503 Service Unavailable", "", "");
        var was = running();
        end.CancelAfter(60_000); // YouTube has to answer first.
        if (!await launch(asked.Code, asked.Music).ConfigureAwait(false)) return ("503 Service Unavailable", "", "");
        return (was ? "200 OK" : "201 Created", $"LOCATION: http://{own}{App}/run\r\n", "");
    }

    /// <summary>The code of a phone, and whether it is one of YouTube Music. Null when there is none.</summary>
    internal static (string Code, bool Music)? Read(string form)
    {
        var fields = new Dictionary<string, string>();
        foreach (var f in form.Split('&'))
            if (f.Split('=', 2) is [var key, var value]) fields[key] = Uri.UnescapeDataString(value.Replace('+', ' '));
        return fields.TryGetValue("pairingCode", out var code) && code.Length is > 0 and <= 200 && code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? (code, fields.GetValueOrDefault("theme") == "m" || fields.GetValueOrDefault("topic") == "music") : null;
    }
}
