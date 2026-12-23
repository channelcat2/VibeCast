namespace VibeCast.Core;

/// <summary>
/// The buttons of remotes that Windows takes for a keyboard or a media remote. A button is written down as what arrives when it is pressed:
/// "key:C+S+80" for a key with Ctrl and Shift, "app:17" for a command of Windows, and "hid:FFBC:46" for one that Windows passes on to nobody.
/// </summary>
public static class OtherButtons
{
    /// <summary>The page of Microsoft's own buttons, and the collection it is in. From "Using Remote Control Input Outside of Windows Media Center".</summary>
    public const int ConsumerPage = 0x0C, MediaCenterPage = 0xFFBC, MediaCenterCollection = 0x88;

    public static string Key(int code, bool ctrl, bool shift, bool alt, bool win) => $"key:{(ctrl ? "C+" : "")}{(shift ? "S+" : "")}{(alt ? "A+" : "")}{(win ? "W+" : "")}{code:X2}";
    public static string App(int command) => $"app:{command}";
    public static string Hid(int page, int usage) => $"hid:{page:X}:{usage:X}";

    /// <summary>Buttons that Windows does nothing with. The others come again as a key or a command, and must not count twice.</summary>
    public static RemoteButton? Silent(int page, int usage) => (page, usage) switch
    {
        (ConsumerPage, >= 0x40 and <= 0x45) => RemoteButtons.FromUsage(usage),
        (ConsumerPage, 0x46) => RemoteButton.Back, // Menu Escape.
        (ConsumerPage, 0x209) => RemoteButton.Menu, // Details.
        (ConsumerPage, 0x8D) => RemoteButton.Input, // Guide.
        (MediaCenterPage, 0x24) => RemoteButton.Menu, // DVD menu.
        _ => null,
    };

    /// <summary>The keyboard shortcuts of Windows Media Center, which many remotes send. Microsoft lists them beside the buttons.</summary>
    public static RemoteButton? Shortcut(int code, bool ctrl, bool shift, bool alt, bool win) => ((char)code, ctrl, shift, alt, win) switch
    {
        ('P', true, true, false, false) => RemoteButton.Play,
        ('P', true, false, false, false) => RemoteButton.Pause,
        ('S', true, false, false, false) => RemoteButton.Stop,
        ('F', true, false, false, false) => RemoteButton.Next,
        ('B', true, false, false, false) => RemoteButton.Previous,
        ('F', true, true, false, false) => RemoteButton.Forward,
        ('B', true, true, false, false) => RemoteButton.Rewind,
        _ => null,
    };

    /// <summary>The green button of a Media Center remote: Windows logo key, Alt and Enter.</summary>
    public static bool IsStart(int code, bool ctrl, bool shift, bool alt, bool win) => (code, ctrl, shift, alt, win) == (0x0D, false, false, true, true);

    /// <summary>A key that writes something, so it stays a letter while somebody writes.</summary>
    public static bool Writes(int code, bool ctrl, bool alt, bool win) => !ctrl && !alt && !win && code is 0x20 or (>= 0x30 and <= 0x5A) or (>= 0x60 and <= 0x6F) or (>= 0xBA and <= 0xE2);

    /// <summary>Of several messages about one press, the one that says the most.</summary>
    public static string Best(IEnumerable<string> ids) => ids.OrderBy(i => i.StartsWith("key:") ? 0 : i.StartsWith("app:") ? 1 : 2).First();

    /// <summary>What to call it in a list. <paramref name="keyName"/> gives the name of a key.</summary>
    public static string Name(string id, Func<int, string> keyName)
    {
        var parts = id.Split(':');
        if (parts is ["key", var combo])
        {
            var keys = combo.Split('+');
            if (!int.TryParse(keys[^1], System.Globalization.NumberStyles.HexNumber, null, out var code)) return "Button";
            return string.Join("+", keys[..^1].Select(k => k switch { "C" => "Ctrl", "S" => "Shift", "A" => "Alt", _ => "Win" }).Append(keyName(code)));
        }
        if (parts is ["app", var n]) return n switch { "5" => "Search button", "6" => "Favorites button", "15" => "Mail button", "16" => "Media button", "17" => "App button 1", "18" => "App button 2", "48" => "Record button", _ => $"Button {n}" };
        if (parts is ["hid", var page, var usage])
            return (page, usage) switch
            {
                ("FFBC", "46") => "TV button", ("FFBC", "47") => "Music button", ("FFBC", "48") => "Recorded TV button", ("FFBC", "49") => "Pictures button", ("FFBC", "4A") => "Videos button",
                ("FFBC", "4B") => "Angle button", ("FFBC", "4C") => "Audio button", ("FFBC", "4D") => "Subtitle button", ("FFBC", "24") => "DVD menu button", ("FFBC", "25") => "Live TV button",
                ("C", "69") => "Red button", ("C", "6A") => "Green button", ("C", "6B") => "Blue button", ("C", "6C") => "Yellow button",
                ("C", "8D") => "Guide button", ("C", "209") => "Info button", ("C", "30") => "Power button",
                _ => $"Button {usage}",
            };
        return "Button";
    }
}

/// <summary>What one button of a remote was set to do. The number is that of the action.</summary>
public sealed record AssignedButton(string Id, int Action);
