using System.Net;
using System.Net.Sockets;
using System.Text;
using VibeCast.Core;

namespace DemoReceivers;

/// <summary>
/// Receivers that are not there, on addresses of this PC alone. They follow the documents of the makers, not VibeCast's own code, so that a
/// mistake in one is not repeated in the other. Used by the tests, and by DemoReceivers to try the app.
/// </summary>
public abstract class FakeReceiver : IDisposable
{
    protected readonly CancellationTokenSource Stop = new();
    protected readonly Lock Lock = new();
    public bool On = true, Muted;
    /// <summary>In the receiver's own numbers.</summary>
    public int Volume;
    public string Input = "", Sound = "";
    /// <summary>Everything that arrived, with the time.</summary>
    public List<(long At, string Text)> Heard { get; } = [];
    public string[] Texts { get { lock (Lock) return [.. Heard.Select(h => h.Text)]; } }
    protected void Note(string text) { lock (Lock) Heard.Add((Environment.TickCount64, text)); }
    public virtual void Dispose() => Stop.Cancel();
}

/// <summary>One that keeps a connection over TCP.</summary>
public abstract class FakeTcp : FakeReceiver
{
    private readonly TcpListener _listener;
    private readonly List<NetworkStream> _open = [];
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    protected FakeTcp(IPAddress at, int port)
    {
        _listener = new(at, port);
        _listener.Start();
        _ = Accept();
    }

    private async Task Accept()
    {
        try
        {
            while (true)
            {
                var c = await _listener.AcceptTcpClientAsync(Stop.Token);
                lock (Lock) _open.Add(c.GetStream());
                _ = Serve(c);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
    }

    private async Task Serve(TcpClient c)
    {
        var s = c.GetStream();
        try { await Talk(s); }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        lock (Lock) _open.Remove(s);
        c.Dispose();
    }

    protected abstract Task Talk(NetworkStream s);
    protected abstract byte[] Pack(string text);
    /// <summary>Tells everybody who is connected, as when somebody turns the knob.</summary>
    public void Tell(string text) { lock (Lock) foreach (var s in _open.ToList()) try { s.Write(Pack(text)); } catch (IOException) { } }
    public void Drop() { lock (Lock) foreach (var s in _open.ToList()) s.Dispose(); }
    public override void Dispose() { base.Dispose(); _listener.Stop(); Drop(); }
}

public sealed class FakeDenon : FakeTcp
{
    /// <summary>Twice the number on its display: 161 is 80.5.</summary>
    public FakeDenon(IPAddress at, int port = 0) : base(at, port) => (Volume, Input, Sound) = (100, "BD", "STEREO");
    protected override byte[] Pack(string text) => Encoding.ASCII.GetBytes(text + "\r");
    public string Says => Volume % 2 == 0 ? $"MV{Volume / 2:00}" : $"MV{Volume / 2:00}5";
    public void Knob(int volume) { Volume = volume; Tell(Says); }

    protected override async Task Talk(NetworkStream s)
    {
        using var lines = new StreamReader(s, Encoding.ASCII);
        var line = new StringBuilder();
        var one = new char[1];
        while (await lines.ReadAsync(one, Stop.Token) == 1)
        {
            if (one[0] != '\r') { line.Append(one[0]); continue; }
            var c = line.ToString();
            line.Clear();
            Note(c);
            switch (c)
            {
                case "PW?": Tell(On ? "PWON" : "PWSTANDBY"); break;
                case "PWON" or "PWSTANDBY": On = c == "PWON"; Tell(c); break;
                case "MV?": Tell(Says); Tell("MVMAX 98"); break;
                case "MVUP" when On: Knob(Math.Min(196, Volume + 1)); break;
                case "MVDOWN" when On: Knob(Math.Max(0, Volume - 1)); break;
                case "MU?": Tell(Muted ? "MUON" : "MUOFF"); break;
                case "MUON" or "MUOFF" when On: Muted = c == "MUON"; Tell(c); break;
                case "SI?": Tell("SI" + Input); break;
                case "MS?": Tell("MS" + Sound); break;
                default:
                    if (c.StartsWith("SI") && On) { Input = c[2..]; Tell(c); }
                    else if (c.StartsWith("MS") && On) { Sound = c[2..]; Tell(c); }
                    break;
            }
        }
    }
}

public sealed class FakePioneer : FakeTcp
{
    public FakePioneer(IPAddress at, int port = 0) : base(at, port) => (Volume, Input) = (81, "19");
    protected override byte[] Pack(string text) => Encoding.ASCII.GetBytes(text + "\r\n");

    protected override async Task Talk(NetworkStream s)
    {
        using var lines = new StreamReader(s, Encoding.ASCII);
        var line = new StringBuilder();
        var one = new char[1];
        while (await lines.ReadAsync(one, Stop.Token) == 1)
        {
            if (one[0] != '\r') { line.Append(one[0]); continue; }
            var c = line.ToString();
            line.Clear();
            Note(c);
            switch (c)
            {
                case "": break;
                case "?P": Tell(On ? "PWR0" : "PWR1"); break;
                case "PO": On = true; Tell("PWR0"); break;
                case "PF": On = false; Tell("PWR1"); break;
                case "?V": Tell($"VOL{Volume:000}"); break;
                case "VU": Tell($"VOL{++Volume:000}"); break;
                case "VD": Tell($"VOL{--Volume:000}"); break;
                case "?M": Tell(Muted ? "MUT0" : "MUT1"); break;
                case "MO": Muted = true; Tell("MUT0"); break;
                case "MF": Muted = false; Tell("MUT1"); break;
                case "?F": Tell("FN" + Input); break;
                default: if (c.EndsWith("FN")) { Input = c[..2]; Tell("FN" + Input); } else Tell("E04"); break;
            }
        }
    }
}

public sealed class FakeOnkyo : FakeTcp
{
    private readonly UdpClient _udp;
    public int AskPort => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    /// <summary>How far MVLUP goes.</summary>
    public int Step = 1;

    public FakeOnkyo(IPAddress at, int port = 0, int askPort = 0, string model = "TX-NR609", char hears = 'x') : base(at, port)
    {
        (Volume, Input, Sound) = (40, "10", "00");
        _udp = new(new IPEndPoint(at, askPort));
        _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var got = await _udp.ReceiveAsync(Stop.Token);
                    if (got.Buffer.Length > 16 && Encoding.ASCII.GetString(got.Buffer, 16, got.Buffer.Length - 16).StartsWith($"!{hears}ECNQSTN"))
                        await _udp.SendAsync(Packet($"!1ECN{model}/{Port:00000}/DX/0009B0123456\x19\r\n"), got.RemoteEndPoint, Stop.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { }
        });
    }

    protected override byte[] Pack(string text) => Packet("!1" + text + "\x1a\r\n");
    private static byte[] Packet(string text) => [.. "ISCP"u8, 0, 0, 0, 16, 0, 0, (byte)(text.Length >> 8), (byte)text.Length, 1, 0, 0, 0, .. Encoding.ASCII.GetBytes(text)];

    protected override async Task Talk(NetworkStream s)
    {
        var head = new byte[16];
        while (true)
        {
            await s.ReadExactlyAsync(head, Stop.Token);
            var body = new byte[head[10] << 8 | head[11]];
            await s.ReadExactlyAsync(body, Stop.Token);
            var c = Encoding.ASCII.GetString(body).TrimEnd('\r', '\n');
            if (!c.StartsWith("!1") || Encoding.ASCII.GetString(head, 0, 4) != "ISCP") throw new IOException("Not a packet.");
            c = c[2..];
            Note(c);
            var (what, value) = (c[..3], c[3..]);
            switch (what)
            {
                case "PWR": if (value != "QSTN") On = value == "01"; Tell(On ? "PWR01" : "PWR00"); break;
                case "MVL":
                    if (On && value == "UP") Volume += Step; else if (On && value == "DOWN") Volume -= Step;
                    Tell(On ? $"MVL{Volume:X2}" : "MVLN/A");
                    break;
                case "AMT": if (value != "QSTN") Muted = value == "01"; Tell(Muted ? "AMT01" : "AMT00"); break;
                case "SLI": if (value != "QSTN") Input = value; Tell("SLI" + Input); break;
                case "LMD": if (value != "QSTN") Sound = value; Tell("LMD" + Sound); break;
            }
        }
    }

    public override void Dispose() { base.Dispose(); _udp.Dispose(); }
}

/// <summary>Answers web requests. The rest of a device is up to the function.</summary>
public sealed class FakeWeb : IDisposable
{
    private readonly TcpListener _listener;
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public FakeWeb(IPAddress at, int port, Func<string, string?> answer) : this(at, port, (path, _, _) => answer(path)) { }
    /// <summary>With the path, the header SOAPACTION and the body of what was asked.</summary>
    public FakeWeb(IPAddress at, int port, Func<string, string, string, string?> answer)
    {
        _listener = new(at, port);
        _listener.Start();
        _ = Task.Run(async () =>
        {
            try { while (true) _ = Serve(await _listener.AcceptTcpClientAsync(), answer); }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        });
    }

    private static async Task Serve(TcpClient c, Func<string, string, string, string?> answer)
    {
        try
        {
            using (c)
            {
                var s = c.GetStream();
                using var r = new StreamReader(s, Encoding.ASCII);
                var first = await r.ReadLineAsync() ?? "";
                var (action, length) = ("", 0);
                while (await r.ReadLineAsync() is { Length: > 0 } line)
                    if (line.StartsWith("SOAPACTION:", StringComparison.OrdinalIgnoreCase)) action = line[11..].Trim();
                    else if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line[15..]);
                var sent = new char[length];
                if (length > 0) await r.ReadBlockAsync(sent, 0, length); // With nothing to come, it would wait for ever.
                var body = answer(first.Split(' ') is { Length: > 1 } p ? p[1] : "", action, new string(sent));
                var bytes = Encoding.UTF8.GetBytes(body ?? "");
                await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(body is null ? "404 Not Found" : "200 OK")}\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"));
                await s.WriteAsync(bytes);
            }
        }
        catch (IOException) { }
    }

    public void Dispose() => _listener.Stop();
}

public sealed class FakeYamaha : FakeReceiver
{
    private readonly FakeWeb _web;
    public int Port => _web.Port;
    public int Highest = 161;
    public string Version = "1.17";

    public FakeYamaha(IPAddress at, int port = 0)
    {
        (Volume, Input, Sound) = (60, "hdmi1", "straight");
        _web = new(at, port, Answer);
    }

    private string? Answer(string path)
    {
        const string root = "/YamahaExtendedControl/v1/";
        if (!path.StartsWith(root)) return null;
        var c = path[root.Length..];
        Note(c);
        string? Value(string name) => c.Split('?', '&').FirstOrDefault(p => p.StartsWith(name + "="))?[(name.Length + 1)..];
        const string ok = "{\"response_code\":0}", wrong = "{\"response_code\":4}";
        switch (c.Split('?')[0])
        {
            case "main/getStatus": return $$"""{"response_code":0,"power":"{{(On ? "on" : "standby")}}","sleep":0,"volume":{{Volume}},"mute":{{(Muted ? "true" : "false")}},"max_volume":{{Highest}},"input":"{{Input}}","distribution_enable":true,"sound_program":"{{Sound}}","disable_flags":0}""";
            case "system/getDeviceInfo": return $$"""{"response_code":0,"model_name":"RX-V479","destination":"U","device_id":"00A0DED3FD57","system_version":1.7,"api_version":{{Version}}}""";
            case "system/getFeatures": return """{"response_code":0,"system":{"func_list":["wired_lan"],"zone_num":2},"zone":[{"id":"main","input_list":["hdmi1","hdmi2","bluetooth","net_radio"],"sound_program_list":["munich","sci-fi","straight"]},{"id":"zone2","input_list":["tuner"]}]}""";
            case "main/setMute": Muted = Value("enable") == "true"; return ok;
            case "main/setPower": On = Value("power") == "on"; return ok;
            case "main/setInput": Input = Value("input")!; return ok;
            case "main/setSoundProgram": Sound = Value("program")!; return ok;
            case "main/setVolume":
                var step = int.Parse(Value("step") ?? "1");
                var words = Value("volume") is "up" or "down";
                if (words && Version is "1.0" or "1.9") return wrong;
                var to = Value("volume") switch { "up" => Volume + step, "down" => Volume - step, var v => int.Parse(v!) };
                if (to < 0 || to > Highest) return wrong;
                Volume = to;
                return ok;
        }
        return "{\"response_code\":3}";
    }

    public override void Dispose() { base.Dispose(); _web.Dispose(); }
}

/// <summary>Answers a search for media renderers with the address of a page about itself.</summary>
public sealed class FakeUpnp : IDisposable
{
    private readonly UdpClient _udp;
    private readonly FakeWeb _web;
    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    public FakeUpnp(IPAddress at, string maker, string model, string name, string more = "", int port = 0, string? elsewhere = null)
    {
        _web = new(at, 0, path => path != "/desc.xml" ? null : $"""
            <?xml version="1.0" encoding="utf-8"?>
            <root xmlns="urn:schemas-upnp-org:device-1-0" xmlns:yamaha="urn:schemas-yamaha-com:device-1-0"><specVersion><major>1</major><minor>0</minor></specVersion>
            <device><deviceType>urn:schemas-upnp-org:device:MediaRenderer:1</deviceType><friendlyName>{name}</friendlyName><manufacturer>{maker}</manufacturer><modelName>{model}</modelName></device>{more}</root>
            """);
        _udp = new(new IPEndPoint(at, port));
        _ = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var got = await _udp.ReceiveAsync();
                    if (Encoding.ASCII.GetString(got.Buffer).StartsWith("M-SEARCH * HTTP/1.1\r\n"))
                        await _udp.SendAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=1800\r\nLOCATION: {elsewhere ?? $"http://{at}:{_web.Port}/desc.xml"}\r\nST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n\r\n"), got.RemoteEndPoint);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        });
    }

    public static string Yamaha(IPAddress at, int port) => $"<yamaha:X_device><yamaha:X_URLBase>http://{at}:{port}/</yamaha:X_URLBase><yamaha:X_serviceList><yamaha:X_service><yamaha:X_yxcControlURL>/YamahaExtendedControl/v1/</yamaha:X_yxcControlURL></yamaha:X_service></yamaha:X_serviceList></yamaha:X_device>";
    public void Dispose() { _udp.Dispose(); _web.Dispose(); }
}

/// <summary>A speaker that follows RenderingControl:1. With steps it also knows SetRelativeVolume, as Sonos does.</summary>
public sealed class FakeSpeaker : FakeReceiver
{
    private readonly FakeWeb _web;
    public int Port => _web.Port;
    public string Page { get; }
    public string Path = "/xml/device_description.xml";
    public int Highest = 100;
    /// <summary>Volume is optional in the standard.</summary>
    public bool HasVolume = true;

    public FakeSpeaker(IPAddress at, string maker, string model, string room, bool steps, int port = 0)
    {
        Volume = 30;
        const string service = "urn:schemas-upnp-org:service:RenderingControl:1";
        _web = new(at, port, (path, action, body) =>
        {
            if (path == Path) return $"""
                <?xml version="1.0"?><root xmlns="urn:schemas-upnp-org:device-1-0"><device><friendlyName>10.0.0.5 - {model}</friendlyName><manufacturer>{maker}</manufacturer><modelName>{model}</modelName>{(room.Length > 0 ? $"<roomName>{room}</roomName>" : "")}
                <deviceList><device><deviceType>urn:schemas-upnp-org:device:MediaRenderer:1</deviceType><serviceList><service><serviceType>{service}</serviceType><controlURL>/MediaRenderer/RenderingControl/Control</controlURL><SCPDURL>/xml/RenderingControl1.xml</SCPDURL></service></serviceList></device></deviceList></device></root>
                """;
            if (path == "/xml/RenderingControl1.xml") return $"""
                <?xml version="1.0"?><scpd xmlns="urn:schemas-upnp-org:service-1-0"><actionList><action><name>GetVolume</name></action>{(steps ? "<action><name>SetRelativeVolume</name></action>" : "")}</actionList>
                <serviceStateTable><stateVariable><name>Volume</name><dataType>ui2</dataType><allowedValueRange><minimum>0</minimum><maximum>{Highest}</maximum><step>1</step></allowedValueRange></stateVariable></serviceStateTable></scpd>
                """;
            if (path != "/MediaRenderer/RenderingControl/Control" || !action.StartsWith($"\"{service}#") || !HasVolume) return null;
            var name = action.Trim('"').Split('#')[1];
            var x = System.Xml.Linq.XElement.Parse(body).Descendants().First(e => e.Name.LocalName == name);
            string Of(string n) => x.Elements().First(e => e.Name.LocalName == n).Value;
            if (x.Name.NamespaceName != service || Of("InstanceID") != "0" || Of("Channel") != "Master") return null;
            Note(name + string.Concat(x.Elements().Skip(2).Select(e => $" {e.Value}")));
            string? Answer(string more = "") => $"<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\"><s:Body><u:{name}Response xmlns:u=\"{service}\">{more}</u:{name}Response></s:Body></s:Envelope>";
            switch (name)
            {
                case "GetVolume": return Answer($"<CurrentVolume>{Volume}</CurrentVolume>");
                case "GetMute": return Answer($"<CurrentMute>{(Muted ? 1 : 0)}</CurrentMute>");
                case "SetMute": Muted = Of("DesiredMute") == "1"; return Answer();
                case "SetVolume" when int.Parse(Of("DesiredVolume")) is var v && v >= 0 && v <= Highest: Volume = v; return Answer();
                case "SetRelativeVolume" when steps: Volume = Math.Clamp(Volume + int.Parse(Of("Adjustment")), 0, Highest); return Answer($"<NewVolume>{Volume}</NewVolume>");
            }
            return null;
        });
        Page = $"http://{at}:{Port}{Path}";
    }

    public override void Dispose() { base.Dispose(); _web.Dispose(); }
}
