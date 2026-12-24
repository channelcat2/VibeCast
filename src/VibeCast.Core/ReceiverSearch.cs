using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

/// <summary>
/// Finds receivers on the home network, in the ways their makers describe: Emotiva's ping, Onkyo's question, and UPnP's search for media renderers,
/// which the others answer with the address of a page about themselves. Only runs when somebody asks for it.
/// </summary>
public static partial class ReceiverSearch
{
    private const int Rounds = 3, RoundMs = 1200;
    private static readonly IPAddress Upnp = IPAddress.Parse("239.255.255.250");

    public sealed record Result(IReadOnlyList<ReceiverInfo> Found, string? Problem);

    /// <summary>Asks everything on the network, or only some addresses. Passes on each receiver as soon as it answers, on any thread.</summary>
    /// <param name="only">With one address, it ends at the first answer.</param>
    public static async Task<Result> Find(Action<ReceiverInfo> found, IReadOnlyList<IPAddress>? only = null, int upnpPort = 1900, int onkyoPort = OnkyoKind.Port, bool onlyEmotiva = false, CancellationToken ct = default)
    {
        var all = new List<ReceiverInfo>();
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Add(ReceiverInfo r)
        {
            lock (all)
            {
                if (end.IsCancellationRequested || all.Any(a => a.Address == r.Address)) return;
                all.Add(r);
                found(r);
                if (only is { Count: 1 }) end.Cancel();
            }
        }
        var broadcast = only ?? Everywhere();
        var emotiva = AskEmotiva(broadcast, Add, end.Token);
        var onkyo = onlyEmotiva ? Task.FromResult(true) : AskOnkyo(broadcast, onkyoPort, Add, end.Token);
        var upnp = onlyEmotiva ? Task.FromResult(true) : AskUpnp(only, upnpPort, Add, emotiva, onkyo, end.Token);
        await Task.WhenAll(emotiva, onkyo, upnp).ConfigureAwait(false);
        lock (all)
            return new([.. all], all.Count > 0 || ct.IsCancellationRequested ? null
                : !onkyo.Result && !upnp.Result ? "This PC is not connected to a network."
                : !emotiva.Result ? "Another program on this PC is using the connection that Emotiva receivers need. If you have one, close that program and try again." : null);
    }

    // ---- The three ways ----

    private static async Task<bool> AskEmotiva(IReadOnlyList<IPAddress> to, Action<ReceiverInfo> found, CancellationToken ct)
    {
        try
        {
            using var s = UdpLink.Bind(Emotiva.AnswerPort, to);
            await Ask(s, Encoding.UTF8.GetBytes(Emotiva.Ping), [.. to.Select(a => new IPEndPoint(a, Emotiva.PingPort))], (bytes, from) =>
            {
                if (Emotiva.ReadFound(Encoding.UTF8.GetString(bytes), from.ToString()) is { } r) found(r);
            }, ct).ConfigureAwait(false);
            return true;
        }
        catch (SocketException) { return false; }
    }

    private static async Task<bool> AskOnkyo(IReadOnlyList<IPAddress> to, int port, Action<ReceiverInfo> found, CancellationToken ct)
    {
        try
        {
            using var s = UdpLink.Bind(0, to);
            var targets = to.Select(a => new IPEndPoint(a, port)).ToList();
            void Heard(byte[] bytes, IPAddress from) { if (ReadOnkyo(Packets.Unpack(bytes), from.ToString()) is { } r) found(r); }
            using var t = UdpLink.Bind(0, to); // Pioneer's answer to a question of their own, and then don't say who they are.
            var sent = await Task.WhenAll(Ask(s, Packets.Pack("!xECNQSTN\r"), targets, Heard, ct),
                Ask(t, Packets.Pack("!pECNQSTN\r"), targets, (bytes, from) => { if (ReadOnkyo(Packets.Unpack(bytes), from.ToString()) is { } r) found(r with { Brand = "Pioneer" }); }, ct)).ConfigureAwait(false);
            return sent.Any(x => x);
        }
        catch (SocketException) { return false; }
    }

    /// <summary>"!1ECNTX-NR609/60128/DX/0009B0123456": the model, its port, where it was sold, and its own number.</summary>
    public static ReceiverInfo? ReadOnkyo(string? message, string address)
    {
        if (message is null || !message.StartsWith("!1ECN")) return null;
        var parts = message[5..].Split('/');
        if (parts.Length < 2 || parts[0].Length == 0 || !int.TryParse(parts[1], out var port) || port is < 1 or > 65535) return null;
        return new(parts[0], "", address, port, IntegraName().IsMatch(parts[0]) ? "Integra" : "Onkyo", "onkyo");
    }

    [GeneratedRegex(@"^(DTR|DRX|DHC|DTC|DTM)", RegexOptions.IgnoreCase)] private static partial Regex IntegraName();

    private static async Task<bool> AskUpnp(IReadOnlyList<IPAddress>? only, int port, Action<ReceiverInfo> found, Task emotiva, Task onkyo, CancellationToken ct)
    {
        var others = new List<ReceiverInfo>(); // They only have the volume that anybody may turn, so whatever is known better goes first.
        void Other(ReceiverInfo r) { lock (others) others.Add(r); }
        var mine = only is null ? Networks().Select(n => n.Address).ToHashSet() : [];
        using var http = WebLink.Web(TimeSpan.FromSeconds(4));
        var seen = new HashSet<string>();
        var reading = new List<Task>();
        void Heard(byte[] bytes, IPAddress from)
        {
            if (Location(Encoding.UTF8.GetString(bytes)) is not { } page || page.Host != from.ToString() || mine.Contains(from)) return; // It may only speak for itself.
            lock (seen) if (seen.Count < 200 && seen.Add(page.ToString())) reading.Add(ReadPage(http, page, from, found, Other, onkyo, ct));
        }
        var question = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: {Upnp}:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n\r\n");
        var sockets = new List<Socket>();
        try
        {
            if (only is not null) sockets.Add(UdpLink.Bind(0, only));
            else
                foreach (var (address, _) in Networks()) // Otherwise Windows only asks on one of them.
                {
                    var s = UdpLink.Bind(0, [Upnp]);
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, address.GetAddressBytes());
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                    sockets.Add(s);
                }
            var sent = await Task.WhenAll(sockets.Select(s => Ask(s, question, only is null ? [new(Upnp, port)] : [.. only.Select(a => new IPEndPoint(a, port))], Heard, ct))).ConfigureAwait(false);
            Task[] rest;
            lock (seen) rest = [.. reading];
            await Task.WhenAll([.. rest, emotiva, onkyo]).ConfigureAwait(false);
            foreach (var o in others) found(o);
            return sent.Any(x => x);
        }
        catch (SocketException) { return false; }
        finally { foreach (var s in sockets) s.Dispose(); }
    }

    /// <summary>Where the page about a device is, in its answer to a search.</summary>
    public static Uri? Location(string answer)
    {
        foreach (var line in answer.Split('\n'))
            if (line.StartsWith("location:", StringComparison.OrdinalIgnoreCase))
                return Uri.TryCreate(line[9..].Trim(), UriKind.Absolute, out var u) && u.Scheme == "http" && u.UserInfo.Length == 0 ? u : null;
        return null;
    }

    private static async Task ReadPage(HttpClient http, Uri page, IPAddress from, Action<ReceiverInfo> found, Action<ReceiverInfo> other, Task onkyo, CancellationToken ct)
    {
        try
        {
            var xml = await http.GetStringAsync(page, ct).ConfigureAwait(false);
            async Task Any()
            {
                if (ReadOther(xml, page) is not { } o) return;
                Task<string?> Fetch(HttpRequestMessage m) => WebLink.Fetch(http, m, ct);
                if (await UpnpVolume.Open(Fetch, page).ConfigureAwait(false) is { } v && await v.Volume(Fetch).ConfigureAwait(false) is not null) other(o); // Turning the volume is optional there.
            }
            if (ReadPage(xml, from.ToString()) is not { } r) { await Any().ConfigureAwait(false); return; }
            if (r.Kind == "pioneer") await onkyo.ConfigureAwait(false); // The newer ones answered there, and are listed by now.
            // Speakers and players of the same brands also answer, and are controlled in another way.
            if (r.Kind is "denon" or "pioneer" && !await Opens(from, r.Port, ct).ConfigureAwait(false)) { await Any().ConfigureAwait(false); return; }
            found(r);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException) { }
    }

    /// <summary>Reads the page about a device. Null when it is not a receiver VibeCast knows.</summary>
    public static ReceiverInfo? ReadPage(string xml, string address)
    {
        if (UpnpVolume.Parse(xml) is not { } root) return null;
        string Text(string name) => root.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";
        var (maker, model, name) = (Text("manufacturer"), Text("modelName").TrimStart('*', ' '), Text("friendlyName"));
        bool By(string brand) => maker.StartsWith(brand, StringComparison.OrdinalIgnoreCase);
        if (model.Length == 0) return null;
        if (By("Yamaha") && Text("X_yxcControlURL").Length > 0)
            return new(model, name, address, Uri.TryCreate(Text("X_URLBase"), UriKind.Absolute, out var u) && u.Host == address ? u.Port : 80, "Yamaha", "yamaha");
        if (By("Denon")) return new(model, name, address, DenonKind.Port, "Denon", "denon");
        if (By("Marantz")) return new(model, name, address, DenonKind.Port, "Marantz", "denon");
        if (By("Pioneer")) return new(model, name, address, PioneerKind.Port, "Pioneer", "pioneer");
        return null;
    }

    /// <summary>A speaker, soundbar or TV of any maker that has its volume in the standard way. "Sonos, Inc." and "LG Electronics" become the brand people know.</summary>
    public static ReceiverInfo? ReadOther(string xml, Uri page)
    {
        if (UpnpVolume.Parse(xml) is not { } root || UpnpVolume.Find(root, page) is null) return null;
        string Text(string name) => root.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim() ?? "";
        var maker = Company().Replace(Text("manufacturer"), "").Trim(' ', ',', '.');
        var (model, name) = (Text("modelName"), Text("roomName") is { Length: > 0 } room ? room : Text("friendlyName"));
        return model.Length + name.Length == 0 || maker.Length == 0 ? null : new(model, name, page.Host, page.Port, maker, "upnp", page.PathAndQuery);
    }

    [GeneratedRegex(@"\b(inc|corp|corporation|co|ltd|gmbh|llc|electronics|company|limited)\b\.?", RegexOptions.IgnoreCase)] private static partial Regex Company();

    private static async Task<bool> Opens(IPAddress at, int port, CancellationToken ct)
    {
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(1500);
        try { await s.ConnectAsync(at, port, wait.Token).ConfigureAwait(false); return true; }
        catch (Exception e) when (e is SocketException or OperationCanceledException) { return false; }
    }

    // ---- The network ----

    /// <summary>Sends a question three times and listens for a while after each. False when it couldn't be sent anywhere.</summary>
    private static async Task<bool> Ask(Socket s, byte[] question, IReadOnlyList<IPEndPoint> to, Action<byte[], IPAddress> heard, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var sent = false;
        for (var round = 0; round < Rounds && !ct.IsCancellationRequested; round++)
        {
            foreach (var t in to)
                try { s.SendTo(question, t); sent = true; }
                catch (SocketException) { } // A network that is not connected.
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(RoundMs);
            try
            {
                while (true)
                {
                    var got = await s.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), wait.Token).ConfigureAwait(false);
                    var from = ((IPEndPoint)got.RemoteEndPoint).Address;
                    if (HomeNetwork.IsHome(from)) heard(buffer[..got.ReceivedBytes], from);
                }
            }
            catch (OperationCanceledException) { }
            catch (SocketException) { }
        }
        return sent;
    }

    private static IEnumerable<(IPAddress Address, IPAddress Mask)> Networks() =>
        from n in NetworkInterface.GetAllNetworkInterfaces()
        where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
        from u in n.GetIPProperties().UnicastAddresses
        where u.Address.AddressFamily == AddressFamily.InterNetwork && u.PrefixLength is > 0 and < 31
        select (u.Address, u.IPv4Mask);

    /// <summary>The address that reaches everybody, on each network of this PC.</summary>
    private static List<IPAddress> Everywhere() =>
        [IPAddress.Broadcast, .. Networks().Select(n => new IPAddress([.. n.Address.GetAddressBytes().Zip(n.Mask.GetAddressBytes(), (a, m) => (byte)(a | ~m))]))];
}
