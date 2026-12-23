using System.Globalization;
using System.Net;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

/// <summary>How to reach the volume of a device, from the page about itself. See "RenderingControl:1" and the "UPnP Device Architecture" of the UPnP Forum.</summary>
/// <param name="Highest">The end of its scale.</param>
/// <param name="Steps">It can turn the volume by a step itself. Not in the standard, but Sonos has it.</param>
public sealed record UpnpVolume(Uri Control, string Service, int Highest, bool Steps)
{
    public static XElement? Parse(string xml)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml.Trim('\0', ' ', '\r', '\n', '\uFEFF')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            return XElement.Load(reader);
        }
        catch (XmlException) { return null; }
    }

    private static string Text(XElement e, string name) => e.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value.Trim() ?? "";

    /// <summary>The service that has the volume, with the addresses of its messages and its description. Null without one, or when they are on another device.</summary>
    public static (Uri Control, Uri About, string Service)? Find(XElement root, Uri page)
    {
        foreach (var s in root.Descendants().Where(e => e.Name.LocalName == "service"))
        {
            var type = Text(s, "serviceType");
            if (!type.StartsWith("urn:schemas-upnp-org:service:RenderingControl:", StringComparison.Ordinal)) continue;
            var from = Uri.TryCreate(Text(root, "URLBase"), UriKind.Absolute, out var b) && Same(b, page) ? b : page;
            if (Uri.TryCreate(from, Text(s, "controlURL"), out var control) && Uri.TryCreate(from, Text(s, "SCPDURL"), out var about) && Same(control, page) && Same(about, page)) return (control, about, type);
        }
        return null;
    }
    private static bool Same(Uri a, Uri b) => a.Scheme == "http" && a.Host == b.Host;

    /// <summary>The largest volume and whether it knows steps, from the description of the service.</summary>
    public static (int Highest, bool Steps) Read(XElement about)
    {
        var steps = about.Descendants().Any(e => e.Name.LocalName == "action" && Text(e, "name") == "SetRelativeVolume");
        var volume = about.Descendants().FirstOrDefault(e => e.Name.LocalName == "stateVariable" && Text(e, "name") == "Volume");
        var top = volume?.Descendants().FirstOrDefault(e => e.Name.LocalName == "maximum")?.Value.Trim();
        return (int.TryParse(top, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and <= 65535 ? n : 100, steps);
    }

    public static async Task<UpnpVolume?> Open(Func<HttpRequestMessage, Task<string?>> fetch, Uri page)
    {
        if (await fetch(new(HttpMethod.Get, page)).ConfigureAwait(false) is not { } text || Parse(text) is not { } root || Find(root, page) is not { } s) return null;
        var (highest, steps) = await fetch(new(HttpMethod.Get, s.About)).ConfigureAwait(false) is { } about && Parse(about) is { } d ? Read(d) : (100, false);
        return new(s.Control, s.Service, highest, steps);
    }

    /// <summary>A message, for the first instance and the main channel.</summary>
    public HttpRequestMessage Message(string action, string? name = null, int value = 0)
    {
        var more = name is null ? "" : $"<{name}>{value.ToString(CultureInfo.InvariantCulture)}</{name}>";
        var type = SecurityElement.Escape(Service);
        var body = $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>"
            + $"<u:{action} xmlns:u=\"{type}\"><InstanceID>0</InstanceID><Channel>Master</Channel>{more}</u:{action}></s:Body></s:Envelope>";
        var m = new HttpRequestMessage(HttpMethod.Post, Control) { Content = new StringContent(body, Encoding.UTF8) };
        m.Content.Headers.Remove("Content-Type");
        m.Content.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
        m.Headers.TryAddWithoutValidation("SOAPACTION", $"\"{Service}#{action}\"");
        return m;
    }

    /// <summary>One value of an answer.</summary>
    public static string? Value(string? answer, string name) => answer is null ? null : Parse(answer)?.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim();

    public async Task<int?> Volume(Func<HttpRequestMessage, Task<string?>> fetch) =>
        int.TryParse(Value(await fetch(Message("GetVolume")).ConfigureAwait(false), "CurrentVolume"), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
}

/// <summary>Talks to one device. Reads its page again after it was gone, because some have another port or address for their messages each time they start.</summary>
public sealed class UpnpLink(IPAddress to, int port, string page) : WebLink
{
    private UpnpVolume? _it;

    private async Task<UpnpVolume?> It() => _it ??= Uri.TryCreate($"http://{to}:{port}{(page.StartsWith('/') ? page : "/" + page)}", UriKind.Absolute, out var at) ? await UpnpVolume.Open(Fetch, at).ConfigureAwait(false) : null;

    protected override async Task Question(string m)
    {
        if (await It().ConfigureAwait(false) is not { } it) return;
        if (await it.Volume(Fetch).ConfigureAwait(false) is not { } at) { _it = null; return; }
        var muted = UpnpVolume.Value(await Fetch(it.Message("GetMute")).ConfigureAwait(false), "CurrentMute");
        Hear($"volume {at} {muted?.ToLowerInvariant() switch { "1" or "true" or "yes" => "1", "0" or "false" or "no" => "0", _ => "?" }} {it.Highest}");
    }

    protected override async Task Press(string m)
    {
        if (await It().ConfigureAwait(false) is not { } it) return;
        if (m.StartsWith(UpnpKind.MuteTo)) { await Fetch(it.Message("SetMute", "DesiredMute", int.Parse(m[UpnpKind.MuteTo.Length..]))).ConfigureAwait(false); return; }
        var by = int.Parse(m[UpnpKind.TurnBy.Length..], CultureInfo.InvariantCulture);
        if (it.Steps) { await Fetch(it.Message("SetRelativeVolume", "Adjustment", by)).ConfigureAwait(false); return; }
        // The standard only knows a number, so it is asked where it is right before.
        if (await it.Volume(Fetch).ConfigureAwait(false) is { } at) await Fetch(it.Message("SetVolume", "DesiredVolume", Math.Clamp(at + by, 0, it.Highest))).ConfigureAwait(false);
    }
}
