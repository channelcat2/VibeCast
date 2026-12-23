using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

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
            else if (name == "volume" && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var db) && double.IsFinite(db)) state = state with { Level = db, Muted = false };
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
