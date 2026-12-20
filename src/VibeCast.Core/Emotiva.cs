using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

/// <summary>An audio receiver that answered, or one that was added.</summary>
public sealed record ReceiverInfo(string Model, string Name, string Address, int Port)
{
    public string Title => Model.Length > 0 ? $"Emotiva {Model}" : Name;
}

/// <summary>What a receiver says about itself. Null where it said nothing.</summary>
public readonly record struct ReceiverState(double? Db, bool? Muted, bool? On);

/// <summary>
/// The messages of Emotiva's processors, such as the XMC-2: small pieces of XML over UDP. They answer to a fixed port, the same one they
/// listen on, whatever port the question came from. Muted is not a property of its own: the volume then reads "Mute".
/// </summary>
public static class Emotiva
{
    public const int PingPort = 7000, AnswerPort = 7001;
    private const string Head = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";
    public const string Ping = Head + "<emotivaPing protocol=\"3.0\"/>";
    public const string Ask = Head + "<emotivaUpdate protocol=\"3.0\"><power /><volume /></emotivaUpdate>";

    public static string Control(string command, double value = 0) =>
        $"{Head}<emotivaControl><{command} value=\"{value.ToString("0.#", CultureInfo.InvariantCulture)}\" ack=\"no\" /></emotivaControl>";

    /// <summary>Reads the answer to a ping.</summary>
    public static ReceiverInfo? ReadFound(string message, string address)
    {
        if (Parse(message) is not { Name.LocalName: "emotivaTransponder" } root) return null;
        string Text(XElement? e) => e?.Value.Trim() ?? "";
        var port = int.TryParse(Text(root.Element("control")?.Element("controlPort")), out var p) && p is > 0 and < 65536 ? p : 7002;
        var (model, name) = (Text(root.Element("model")), Text(root.Element("name")));
        return model.Length + name.Length == 0 ? null : new(model, name, address, port);
    }

    /// <summary>Reads the answer to <see cref="Ask"/>. Null when it is some other message.</summary>
    public static ReceiverState? ReadState(string message)
    {
        if (Parse(message) is not { Name.LocalName: "emotivaUpdate" or "emotivaNotify" or "emotivaSubscription" } root) return null;
        var state = new ReceiverState();
        foreach (var e in root.Elements())
        {
            // Some versions name the property in an attribute instead.
            var name = e.Name.LocalName == "property" ? (string?)e.Attribute("name") : e.Name.LocalName;
            if ((string?)e.Attribute("status") == "nak" || (string?)e.Attribute("value") is not { } value) continue;
            value = value.Replace("dB", "").Replace(" ", "");
            if (name == "power") state = state with { On = value.Equals("On", StringComparison.OrdinalIgnoreCase) };
            else if (name == "volume" && value.StartsWith("Mute", StringComparison.OrdinalIgnoreCase)) state = state with { Muted = true };
            else if (name == "volume" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var db) && double.IsFinite(db)) state = state with { Db = db, Muted = false };
        }
        return state;
    }

    private static XElement? Parse(string message)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(message.Trim('\0', ' ', '\r', '\n', '\uFEFF')), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            return XElement.Load(reader);
        }
        catch (XmlException) { return null; }
    }
}

/// <summary>
/// Follows the volume of a receiver. A press counts at once, without waiting for the receiver, and is sent as a step up or down.
/// So a press that gets lost, or a change made elsewhere, can never make the volume jump.
/// </summary>
public sealed class ReceiverVolume
{
    public const double Lowest = -96;
    /// <summary>An answer this soon after a press may still be about the time before it.</summary>
    public const int SettleMs = 300;
    private long _sent = long.MinValue / 2;

    /// <summary>Null until the receiver has said it. While muted, what it was before.</summary>
    public double? Db { get; private set; }
    public bool Muted { get; private set; }
    public bool? On { get; private set; }
    /// <summary>The last press up did nothing, because it is as high as it may go.</summary>
    public bool AtLimit { get; private set; }

    /// <summary>One press up (1) or down (-1). Gives back what to send.</summary>
    public List<string> Turn(int way, double step, double limit, long now)
    {
        var send = new List<string>();
        AtLimit = false;
        if (On == false) return send;
        if (Muted)
        {
            send.Add(Emotiva.Control("mute_off"));
            (Muted, _sent) = (false, now);
        }
        if (Db is not { } db) return send; // Nobody knows how loud the next step would be.
        var to = way > 0 ? Math.Max(db, Math.Min(db + step, limit)) : Math.Max(db - step, Lowest);
        AtLimit = way > 0 && to == db;
        if (to == db) return send;
        send.Add(Emotiva.Control("volume", to - db));
        (Db, _sent) = (to, now);
        return send;
    }

    public List<string> ToggleMute(long now)
    {
        AtLimit = false;
        if (On == false) return [];
        (Muted, _sent) = (!Muted, now);
        return [Emotiva.Control(Muted ? "mute_on" : "mute_off")];
    }

    /// <summary>Takes in what the receiver says. True when that is something new.</summary>
    public bool Read(ReceiverState state, long now)
    {
        if (now - _sent < SettleMs) return false;
        var before = (Db, Muted, On);
        (Db, Muted, On) = (state.Db ?? Db, state.Muted ?? Muted, state.On ?? On);
        return before != (Db, Muted, On);
    }
}
