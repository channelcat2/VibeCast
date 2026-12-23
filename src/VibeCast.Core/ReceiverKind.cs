using System.Globalization;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>An audio receiver that answered, or one that was added. Those saved before there were others are Emotiva's.</summary>
/// <param name="Kind">How to talk to it: the <see cref="ReceiverKind.Id"/> of its kind. A brand can have two.</param>
/// <param name="Page">Where the page about it is, for those that say there how to control them.</param>
public sealed record ReceiverInfo(string Model, string Name, string Address, int Port, string Brand = "Emotiva", string Kind = "emotiva", string Page = "")
{
    public string Title => Model.Length == 0 ? Name.Length > 0 ? Name : Brand : Model.StartsWith(Brand, StringComparison.OrdinalIgnoreCase) ? Model : $"{Brand} {Model}";
}

/// <summary>What a receiver says about itself. Null where it said nothing.</summary>
/// <param name="Level">In decibels, or in the receiver's own numbers when its kind has no decibels.</param>
public readonly record struct ReceiverState(double? Level, bool? Muted, bool? On)
{
    /// <summary>The loudest its own numbers go.</summary>
    public double? Highest { get; init; }
    /// <summary>The input and the sound mode, as the receiver calls them.</summary>
    public string? Input { get; init; }
    public string? Sound { get; init; }
}

/// <summary>An input or a sound mode: what is sent, and what people read.</summary>
public sealed record ReceiverChoice(string Id, string Name);

/// <summary>
/// The messages of one kind of receiver, from the documents of its maker. One object belongs to one connection, because some receivers
/// say only then what they can do. Volume is always turned by a step and never set, so that a press can't make it jump.
/// </summary>
public abstract class ReceiverKind
{
    public abstract string Id { get; }
    public virtual bool InDecibels => true;
    /// <summary>The smallest step. 0 when it takes any.</summary>
    public virtual double Unit => 0.5;
    /// <summary>A press is always one step of the receiver's own.</summary>
    public virtual bool OwnStep => false;
    public abstract double Lowest { get; }
    /// <summary>The end of the scale while the receiver hasn't said it.</summary>
    public virtual double Highest => 0;
    /// <summary>It tells changes by itself, so there is no need to ask often.</summary>
    public virtual bool Tells => true;

    /// <summary>Asks for the volume, mute and power.</summary>
    public abstract IReadOnlyList<string> Ask { get; }
    /// <summary>What to ask once, after connecting.</summary>
    public virtual IReadOnlyList<string> AskFirst => [];
    /// <summary>Turns the volume by a multiple of <see cref="Unit"/>.</summary>
    public abstract IEnumerable<string> Turn(double by);
    public abstract string Mute(bool on);
    /// <summary>Null when VibeCast doesn't switch this kind on and off.</summary>
    public virtual string? Power(bool on) => null;
    public virtual IReadOnlyList<ReceiverChoice> Inputs => [];
    public virtual IReadOnlyList<ReceiverChoice> Sounds => [];
    public virtual string Input(string id) => "";
    public virtual string Sound(string id) => "";
    /// <summary>Null when the message is about something else.</summary>
    public abstract ReceiverState? Read(string message);

    public virtual string Words(double level, double highest) => $"{(level < 0 ? "−" : level > 0 ? "+" : "")}{Math.Abs(level).ToString("0.0", CultureInfo.InvariantCulture)} dB";

    public static ReceiverKind? Of(string id) => id switch
    {
        "emotiva" => new EmotivaKind(), "denon" => new DenonKind(), "yamaha" => new YamahaKind(), "onkyo" => new OnkyoKind(), "pioneer" => new PioneerKind(), "upnp" => new UpnpKind(), _ => null,
    };

    /// <summary>For when a receiver isn't found by itself.</summary>
    public static readonly IReadOnlyList<ReceiverInfo> ByHand =
    [
        new("", "Denon", "", DenonKind.Port, "Denon", "denon"), new("", "Marantz", "", DenonKind.Port, "Marantz", "denon"), new("", "Yamaha", "", 80, "Yamaha", "yamaha"),
        new("", "Onkyo", "", OnkyoKind.Port, "Onkyo", "onkyo"), new("", "Integra", "", OnkyoKind.Port, "Integra", "onkyo"),
        new("", "Pioneer (2016 and later)", "", OnkyoKind.Port, "Pioneer", "onkyo"), new("", "Pioneer (before 2016)", "", PioneerKind.Port, "Pioneer", "pioneer"),
        new("", "Sonos", "", UpnpKind.SonosPort, "Sonos", "upnp", UpnpKind.SonosPage),
    ];

    protected static IEnumerable<string> Repeat(double by, double unit, string up, string down) => Enumerable.Repeat(by > 0 ? up : down, (int)Math.Round(Math.Abs(by) / unit));
    protected static List<ReceiverChoice> Choices(params string[] all) => [.. all.Select(a => a.Split('=')).Select(a => new ReceiverChoice(a[0], a[^1]))];
}

/// <summary>Emotiva's processors. The messages themselves are in <see cref="Emotiva"/>.</summary>
public sealed class EmotivaKind : ReceiverKind
{
    public override string Id => "emotiva";
    public override double Unit => 0;
    public override double Lowest => -96;
    public override bool Tells => false; // It would, but Windows' firewall drops that.
    public override IReadOnlyList<string> Ask => [Emotiva.Ask];
    public override IEnumerable<string> Turn(double by) => [Emotiva.Control("volume", by)];
    public override string Mute(bool on) => Emotiva.Control(on ? "mute_on" : "mute_off");
    public override ReceiverState? Read(string message) => Emotiva.ReadState(message);
}

/// <summary>
/// Denon and Marantz, after "Denon AVR control protocol" version 06 (AVR-S700 to AVR-X7200): lines of text over TCP port 23, at least 50 ms
/// apart. 80 is 0 dB, and a third digit is half a decibel. A step up or down is half a decibel.
/// </summary>
public sealed class DenonKind : ReceiverKind
{
    public const int Port = 23, GapMs = 60;
    public override string Id => "denon";
    public override double Lowest => -80;
    public override IReadOnlyList<string> Ask => ["PW?", "MV?", "MU?"];
    public override IReadOnlyList<string> AskFirst => ["SI?", "MS?"];
    public override IEnumerable<string> Turn(double by) => Repeat(by, Unit, "MVUP", "MVDOWN");
    public override string Mute(bool on) => on ? "MUON" : "MUOFF";
    public override string Power(bool on) => on ? "PWON" : "PWSTANDBY";
    public override IReadOnlyList<ReceiverChoice> Inputs { get; } = Choices("SAT/CBL=CBL/SAT", "MPLAY=Media Player", "BD=Blu-ray", "DVD", "GAME=Game", "TV=TV Audio", "AUX1=AUX 1", "AUX2=AUX 2", "CD", "PHONO=Phono", "TUNER=Tuner", "NET=Network", "BT=Bluetooth", "USB/IPOD=USB");
    public override IReadOnlyList<ReceiverChoice> Sounds { get; } = Choices("MOVIE=Movie", "MUSIC=Music", "GAME=Game", "AUTO=Auto", "DIRECT=Direct", "PURE DIRECT=Pure Direct", "STEREO=Stereo", "DOLBY DIGITAL=Dolby Digital");
    public override string Input(string id) => "SI" + id;
    public override string Sound(string id) => "MS" + id;

    public override ReceiverState? Read(string message)
    {
        if (message.Length < 3) return null;
        var value = message[2..];
        return message[..2] switch
        {
            "PW" => value is "ON" or "STANDBY" ? new() { On = value == "ON" } : null,
            "MU" => value is "ON" or "OFF" ? new() { Muted = value == "ON" } : null,
            // Other messages begin the same, such as the one about the highest volume.
            "MV" when value.Length is 2 or 3 && value.All(char.IsAsciiDigit) => new() { Level = int.Parse(value) / (value.Length == 3 ? 10.0 : 1) - 80 },
            "SI" => new() { Input = value },
            "MS" => new() { Sound = value },
            _ => null,
        };
    }
}

/// <summary>
/// Onkyo, Integra and the Pioneer receivers made by Onkyo, after "Integra Serial Communication Protocol": short messages in packets over TCP port 60128,
/// at least 50 ms apart. The volume is a number that ends at 50, 80, 100 or 200, and the document has no way to ask which.
/// </summary>
public sealed class OnkyoKind : ReceiverKind
{
    public const int Port = 60128, GapMs = 60;
    public override string Id => "onkyo";
    public override bool InDecibels => false;
    public override double Unit => 1;
    public override bool OwnStep => true;
    public override double Lowest => 0;
    public override double Highest => 80;
    public override IReadOnlyList<string> Ask => ["PWRQSTN", "MVLQSTN", "AMTQSTN"];
    public override IReadOnlyList<string> AskFirst => ["SLIQSTN", "LMDQSTN"];
    public override IEnumerable<string> Turn(double by) => [by > 0 ? "MVLUP" : "MVLDOWN"];
    public override string Mute(bool on) => on ? "AMT01" : "AMT00";
    public override string Power(bool on) => on ? "PWR01" : "PWR00";
    public override IReadOnlyList<ReceiverChoice> Inputs { get; } = Choices("10=BD/DVD", "01=CBL/SAT", "02=Game", "00=VCR/DVR", "03=AUX 1", "04=AUX 2", "05=PC", "20=TV/Tape", "23=CD", "22=Phono", "24=FM", "25=AM", "29=USB");
    public override IReadOnlyList<ReceiverChoice> Sounds { get; } = Choices("00=Stereo", "01=Direct", "11=Pure Audio", "0C=All Channel Stereo", "0D=Theater-Dimensional", "80=Dolby Surround", "82=DTS Neo:6 Cinema", "83=DTS Neo:6 Music", "40=Straight Decode", "08=Orchestra", "09=Unplugged", "0A=Studio Mix", "0B=TV Logic");
    public override string Input(string id) => "SLI" + id;
    public override string Sound(string id) => "LMD" + id;
    public override string Words(double level, double highest) => level.ToString("0", CultureInfo.InvariantCulture);

    public override ReceiverState? Read(string message)
    {
        if (message.Length < 5) return null;
        var value = message[3..];
        return message[..3] switch
        {
            "PWR" => value is "00" or "01" ? new() { On = value == "01" } : null,
            "AMT" => value is "00" or "01" ? new() { Muted = value == "01" } : null,
            "MVL" => value.Length == 2 && int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v) ? new() { Level = v } : null, // "N/A" while it is off.
            "SLI" => new() { Input = value },
            "LMD" => new() { Sound = value },
            _ => null,
        };
    }
}

/// <summary>
/// Pioneer's receivers from before Onkyo made them, after "A/V Receiver Control Commands List" of 2010: lines of text over TCP port 23.
/// 161 is 0 dB in steps of half a decibel. In answers 0 means on.
/// </summary>
public sealed class PioneerKind : ReceiverKind
{
    public const int Port = 23, GapMs = 100;
    public override string Id => "pioneer";
    public override double Lowest => -80;
    public override IReadOnlyList<string> Ask => ["?P", "?V", "?M"];
    public override IReadOnlyList<string> AskFirst => ["?F"];
    public override IEnumerable<string> Turn(double by) => Repeat(by, Unit, "VU", "VD");
    public override string Mute(bool on) => on ? "MO" : "MF";
    public override string Power(bool on) => on ? "PO" : "PF";
    public override IReadOnlyList<ReceiverChoice> Inputs { get; } = Choices("25=BD", "04=DVD", "05=TV/SAT", "15=DVR/BDR", "10=Video 1", "14=Video 2", "19=HDMI 1", "20=HDMI 2", "21=HDMI 3", "22=HDMI 4", "23=HDMI 5", "17=iPod/USB", "01=CD", "02=Tuner", "00=Phono", "26=Home Media Gallery");
    public override string Input(string id) => id + "FN";

    public override ReceiverState? Read(string message)
    {
        if (message.Length < 4) return null;
        if (message.StartsWith("VOL")) return int.TryParse(message[3..], NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v <= 185 ? new() { Level = Math.Max((v - 161) / 2.0, Lowest) } : null;
        return message switch
        {
            "PWR0" or "PWR1" => new() { On = message[3] == '0' },
            "MUT0" or "MUT1" => new() { Muted = message[3] == '0' },
            ['F', 'N', _, _] => new() { Input = message[2..] },
            _ => null,
        };
    }
}

/// <summary>
/// Yamaha's receivers and soundbars with MusicCast, after "Yamaha Extended Control API Specification (Basic)" 1.10: web addresses that answer with JSON.
/// Messages here are what follows /YamahaExtendedControl/v1/.
/// </summary>
public sealed class YamahaKind : ReceiverKind
{
    public const string TurnBy = "main/setVolume?by=", Status = "main/getStatus", Features = "system/getFeatures";
    public override string Id => "yamaha";
    public override bool InDecibels => false;
    public override double Unit => 1;
    public override double Lowest => 0;
    public override double Highest => 161;
    public override bool Tells => false;
    public override IReadOnlyList<string> Ask => [Status];
    public override IReadOnlyList<string> AskFirst => [Features];
    /// <summary>The link turns this into what the receiver's version understands.</summary>
    public override IEnumerable<string> Turn(double by) => [TurnBy + ((int)by).ToString(CultureInfo.InvariantCulture)];
    public override string Mute(bool on) => $"main/setMute?enable={(on ? "true" : "false")}";
    public override string Power(bool on) => $"main/setPower?power={(on ? "on" : "standby")}";
    private List<ReceiverChoice> _inputs = [], _sounds = [];
    public override IReadOnlyList<ReceiverChoice> Inputs => _inputs;
    public override IReadOnlyList<ReceiverChoice> Sounds => _sounds;
    public override string Input(string id) => "main/setInput?input=" + Uri.EscapeDataString(id);
    public override string Sound(string id) => "main/setSoundProgram?program=" + Uri.EscapeDataString(id);
    public override string Words(double level, double highest) => $"{Math.Round(100 * level / Math.Max(1, highest)):0}%";

    public override ReceiverState? Read(string message)
    {
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Number(root, "response_code") != 0) return null;
            if (root.TryGetProperty("zone", out var zones) && zones.ValueKind == JsonValueKind.Array)
            {
                foreach (var z in zones.EnumerateArray().Where(z => z.ValueKind == JsonValueKind.Object && Text(z, "id") == "main"))
                    (_inputs, _sounds) = (List(z, "input_list"), List(z, "sound_program_list"));
                return null;
            }
            if (Text(root, "power") is not { } power) return null;
            return new(Number(root, "volume"), root.TryGetProperty("mute", out var m) && m.ValueKind is JsonValueKind.True or JsonValueKind.False ? m.GetBoolean() : null, power == "on")
            {
                Highest = Number(root, "max_volume") is > 0 and var top ? top : null, Input = Text(root, "input"), Sound = Text(root, "sound_program"),
            };
        }
        catch (JsonException) { return null; }
    }

    internal static double? Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    internal static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static List<ReceiverChoice> List(JsonElement zone, string name) => !zone.TryGetProperty(name, out var l) || l.ValueKind != JsonValueKind.Array ? []
        : [.. l.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).Select(i => new ReceiverChoice(i, Name(i)))];

    /// <summary>"sci-fi" and "hdmi1" as people write them.</summary>
    private static string Name(string id)
    {
        if (id.StartsWith("hdmi") || id.StartsWith("av") && id.Length < 5 || id is "tv" or "cd" or "usb" or "dvd" or "aux" or "bd_dvd")
        {
            var plain = id.Replace('_', '/').ToUpperInvariant();
            return plain.StartsWith("HDMI") && plain.Length > 4 ? $"HDMI {plain[4..]}" : plain;
        }
        var t = id.Replace('_', ' ');
        return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];
    }
}

/// <summary>
/// Speakers, soundbars and TVs that follow the open standard RenderingControl:1 of the UPnP Forum, such as Sonos'. It has volume and mute, and nothing else.
/// The volume goes from 0 to a maximum of the device's own. <see cref="UpnpLink"/> turns these words into the standard's messages.
/// </summary>
public sealed class UpnpKind : ReceiverKind
{
    public const int SonosPort = 1400;
    public const string SonosPage = "/xml/device_description.xml", Status = "status", TurnBy = "by ", MuteTo = "mute ";
    public override string Id => "upnp";
    public override bool InDecibels => false;
    public override double Unit => 1;
    public override double Lowest => 0;
    public override double Highest => 100;
    public override bool Tells => false;
    public override IReadOnlyList<string> Ask => [Status];
    public override IEnumerable<string> Turn(double by) => [TurnBy + ((int)by).ToString(CultureInfo.InvariantCulture)];
    public override string Mute(bool on) => MuteTo + (on ? "1" : "0");
    public override string Words(double level, double highest) => $"{Math.Round(100 * level / Math.Max(1, highest)):0}%";

    /// <summary>What the link found out, such as "volume 12 0 100": the volume, 1 when muted, and the maximum.</summary>
    public override ReceiverState? Read(string message)
    {
        var w = message.Split(' ');
        if (w is not ["volume", var level, var muted, var top] || !int.TryParse(level, out var at) || !int.TryParse(top, out var most)) return null;
        return new(at, muted switch { "1" => true, "0" => false, _ => null }, true) { Highest = most };
    }
}

/// <summary>
/// Follows the volume of a receiver. A press counts at once, without waiting for the receiver, and is sent as a step up or down.
/// So a press that gets lost, or a change made elsewhere, can never make the volume jump.
/// </summary>
public sealed class ReceiverVolume(ReceiverKind? kind = null)
{
    /// <summary>An answer this soon after a press may still be about the time before it.</summary>
    public const int SettleMs = 300;
    private long _sent = long.MinValue / 2;
    private int _way;

    public ReceiverKind Kind { get; } = kind ?? new EmotivaKind();
    /// <summary>Null until the receiver has said it. While muted, what it was before.</summary>
    public double? Level { get; private set; }
    public double Highest { get; private set; } = kind?.Highest ?? 0;
    public bool Muted { get; private set; }
    public bool? On { get; private set; }
    public string? Input { get; private set; }
    public string? Sound { get; private set; }
    /// <summary>The last press up did nothing, because it is as high as it may go.</summary>
    public bool AtLimit { get; private set; }

    public string Words => Level is { } l ? Kind.Words(l, Highest) : "";

    /// <summary>One press up (1) or down (-1), in the scale of its kind. Gives back what to send.</summary>
    public List<string> Turn(int way, double step, double limit, long now)
    {
        var send = new List<string>();
        AtLimit = false;
        if (On == false) return send;
        if (Muted)
        {
            send.Add(Kind.Mute(false));
            (Muted, _sent, _way) = (false, now, 0);
        }
        if (Level is not { } at) return send; // Nobody knows how loud the next step would be.
        var by = Kind.OwnStep ? Kind.Unit : step;
        var room = way > 0 ? Math.Max(0, limit - at) : Math.Max(0, at - Kind.Lowest);
        by = Math.Min(by, room);
        if (Kind.Unit > 0) by = Math.Floor(by / Kind.Unit + 1e-6) * Kind.Unit;
        AtLimit = way > 0 && by == 0;
        if (by == 0) return send;
        send.AddRange(Kind.Turn(way > 0 ? by : -by));
        (Level, _sent, _way) = (at + (way > 0 ? by : -by), now, way);
        return send;
    }

    public List<string> ToggleMute(long now)
    {
        AtLimit = false;
        if (On == false) return [];
        (Muted, _sent, _way) = (!Muted, now, 0);
        return [Kind.Mute(Muted)];
    }

    /// <summary>Takes in what the receiver says. True when that is something new.</summary>
    public bool Read(ReceiverState state, long now)
    {
        var before = (Level, Muted, On, Input, Sound, Highest);
        (Input, Sound, Highest) = (state.Input ?? Input, state.Sound ?? Sound, state.Highest ?? Highest);
        if (now - _sent >= SettleMs) (Level, Muted, On) = (state.Level ?? Level, state.Muted ?? Muted, state.On ?? On);
        else if (_way > 0 && state.Level > Level) Level = state.Level; // Its steps are larger than thought. That has to count at once, or it would go past the limit.
        return before != (Level, Muted, On, Input, Sound, Highest);
    }
}
