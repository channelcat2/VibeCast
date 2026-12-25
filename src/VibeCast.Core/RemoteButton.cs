namespace VibeCast.Core;

/// <summary>The buttons of Google's remotes: the one for Chromecast and Google TV, and those other makers build to the same design.</summary>
public enum RemoteButton
{
    Up, Down, Left, Right, Ok, Back, Home, Voice, Mute, VolumeUp, VolumeDown, YouTube, Netflix, Power, Input,
    PlayPause, Play, Pause, Stop, Next, Previous, Forward, Rewind, Menu, ChannelUp, ChannelDown,
}

public static class RemoteButtons
{
    /// <summary>Where the service of the buttons begins and ends among all services of a remote. Zeros when it is not there.</summary>
    public static (int First, int Last) Place(IEnumerable<(Guid Service, int At)> services)
    {
        var all = services.ToList();
        var first = all.FirstOrDefault(s => s.Service == Buttons).At;
        return first == 0 ? (0, 0) : (first, all.Where(s => s.At > first).Select(s => s.At - 1).DefaultIfEmpty(0xFFFF).Min());
    }
    private static readonly Guid Buttons = new("00001812-0000-1000-8000-00805f9b34fb"); // Human interface device.

    /// <summary>The number each button has in the remote's short reports, which are a list of buttons held down.</summary>
    private static readonly RemoteButton?[] ByIndex =
    [
        null, RemoteButton.Power, RemoteButton.PlayPause, RemoteButton.Up, RemoteButton.Down, RemoteButton.Left, RemoteButton.Right, RemoteButton.Ok, RemoteButton.Mute,
        RemoteButton.Menu, RemoteButton.Home, RemoteButton.Back, RemoteButton.VolumeUp, RemoteButton.VolumeDown, RemoteButton.YouTube, RemoteButton.Netflix, null, RemoteButton.Input,
    ];

    /// <summary>A usage from the HID consumer page, as these remotes use them.</summary>
    public static RemoteButton? FromUsage(int usage) => usage switch
    {
        0x42 => RemoteButton.Up, 0x43 => RemoteButton.Down, 0x44 => RemoteButton.Left, 0x45 => RemoteButton.Right, 0x41 => RemoteButton.Ok,
        0x224 => RemoteButton.Back, 0x223 => RemoteButton.Home, 0x221 => RemoteButton.Voice,
        0xE2 => RemoteButton.Mute, 0xE9 => RemoteButton.VolumeUp, 0xEA => RemoteButton.VolumeDown,
        0x77 => RemoteButton.YouTube, 0x78 => RemoteButton.Netflix,
        0x30 or 0x19E => RemoteButton.Power, 0x89 or 0x189 or 0x1BB => RemoteButton.Input,
        0xCD => RemoteButton.PlayPause, 0xB0 => RemoteButton.Play, 0xB1 => RemoteButton.Pause, 0xB7 => RemoteButton.Stop,
        0xB5 => RemoteButton.Next, 0xB6 => RemoteButton.Previous, 0xB3 => RemoteButton.Forward, 0xB4 => RemoteButton.Rewind,
        0x40 or 0x96 => RemoteButton.Menu, 0x9C => RemoteButton.ChannelUp, 0x9D => RemoteButton.ChannelDown,
        _ => null,
    };

    /// <summary>
    /// Reads a report as the remote sent it. Versions of the remote differ: some send the numbers of the buttons held, padded to 1, 2 or 8 bytes,
    /// others one HID usage, low byte first. The two cannot be confused, because no usage ends in a byte as low as a button number.
    /// False when it is neither. True without a button means everything was let go.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> report, out RemoteButton? button)
    {
        button = null;
        if (report.Length is not (1 or 2 or 3 or 8)) return false;
        if (report.IndexOfAnyExcept((byte)0) < 0) return true;
        if (report[0] < ByIndex.Length)
        {
            if (report.Length > 2 && report[2..].IndexOfAnyExcept((byte)0) >= 0) return false;
            button = ByIndex[report[0]];
        }
        else if (report.Length == 2 || (report.Length == 3 && report[2] == 0)) button = FromUsage(report[0] | report[1] << 8);
        return button is not null;
    }

    /// <summary>The second button in a report that lists those held, when two are down at once. Null for one, and for remotes that only know one.</summary>
    public static RemoteButton? Second(ReadOnlySpan<byte> report) =>
        report.Length is 2 or 8 && report[0] is not 0 && report[0] < ByIndex.Length && report[1] < ByIndex.Length && report[1] != report[0] && TryRead(report, out _) ? ByIndex[report[1]] : null;

    /// <summary>
    /// Reads a message of Google's own key service. A remote that was set up to control a TV sends its volume, mute, power and input buttons only there:
    /// 0 for down or 1 for up, a zero, and Android's number for the key.
    /// </summary>
    public static bool TryReadTvKey(ReadOnlySpan<byte> message, out RemoteButton? button)
    {
        button = null;
        if (message.Length != 3 || message[0] > 1 || message[1] != 0) return false;
        RemoteButton? key = message[2] switch
        {
            0x18 => RemoteButton.VolumeUp, 0x19 => RemoteButton.VolumeDown, 0x1A => RemoteButton.Power, 0xA4 => RemoteButton.Mute, 0xB2 => RemoteButton.Input, _ => null,
        };
        if (key is null) return false;
        if (message[0] == 0) button = key;
        return true;
    }
}
