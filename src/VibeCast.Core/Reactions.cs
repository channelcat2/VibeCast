namespace VibeCast.Core;

/// <summary>Something somebody in the party felt just now. It is shown for a moment and kept nowhere.</summary>
/// <param name="To">Whom it is for, when it isn't for everybody. An older server or VibeCast leaves that out.</param>
public sealed record Reaction(string From, string What, string? To = null)
{
    /// <summary>The kind of the message that carries it, in both directions.</summary>
    public const string Kind = "react";
    /// <summary>Those that come first, and that the numbers of a keyboard send.</summary>
    public static IReadOnlyList<string> First { get; } = ["\u2764", "\U0001F602", "\U0001F44D", "\U0001F62E", "\U0001F525", "\U0001F44F", "\U0001F622", "\U0001F389"];
    /// <summary>
    /// All of them in the order in which they are shown, each a single sign. A server and a VibeCast pass on only what is in here, so older ones leave
    /// out what is new. Add new ones at the end.
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
    [
        .. First, "\U0001F923", "\U0001F60D", "\U0001F92F", "\U0001F480",
        "\U0001F631", "\U0001F914", "\U0001F634", "\U0001F60E", "\U0001F971", "\U0001F621", "\U0001F92E", "\U0001F644", "\U0001F973", "\U0001F929", "\U0001F62D", "\U0001FAE1",
        "\U0001F37F", "\U0001F440", "\U0001F648", "\U0001F4A9", "\U0001F44E", "\U0001F921", "\U0001F47B", "\U0001F926", "\U0001F4AF", "\u2B50", "\U0001F918", "\U0001F64F",
        "\U0001F986", "\U0001F414", "\U0001F355", "\U0001F37A", "\U0001F680", "\U0001F308", "\U0001F4B8", "\U0001F3B8", "\U0001F451", "\U0001F9E8", "\U0001FAE0", "\U0001F483",
        EmojiAct.Can, EmojiAct.Pour, EmojiAct.Champagne, EmojiAct.Coffee, EmojiAct.Tomato, EmojiAct.Pie, EmojiAct.Rose, EmojiAct.Mic, EmojiAct.Trumpet, EmojiAct.Drum, EmojiAct.Megaphone, EmojiAct.Extinguisher,
    ];
    /// <summary>The character pulls out a toy gun and fires it into the air. It has a button of its own and is not among the others.</summary>
    public const string Gun = "\U0001F52B";
    /// <summary>What somebody sent before, the last one first, as far as it can be shown. It has a place of its own, and all of them stay where they are below.</summary>
    /// <param name="also">What else than an emoji may be among those that were sent before. Anything else is left out, so an older VibeCast copes with what is new.</param>
    public static IReadOnlyList<string> Last(IEnumerable<string> recent, Func<string, bool>? also = null) =>
        [.. recent.Where(e => All.Contains(e) || also?.Invoke(e) == true).Distinct().Take(Recent)];
    /// <summary>These were sent before, the last one first, and now this one.</summary>
    public static List<string> Remember(IEnumerable<string> recent, string what, Func<string, bool>? also = null) =>
        what == Gun ? [.. recent] : [what, .. recent.Where(e => e != what && (All.Contains(e) || also?.Invoke(e) == true)).Take(Recent - 1)];
    /// <summary>So many are remembered. Fewer are seen, for some can't be used while somebody is away.</summary>
    public const int Recent = 12;
    /// <summary>What a message says about whom it is for. Null for everybody.</summary>
    public static string? For(System.Text.Json.JsonElement? data) =>
        data is { ValueKind: System.Text.Json.JsonValueKind.Object } d && d.TryGetProperty("to", out var to) && to.ValueKind == System.Text.Json.JsonValueKind.String && to.GetString() is { Length: > 0 and <= 60 } id ? id : null;
    public static bool Is(string what) => what == Gun || All.Contains(what);
}

/// <summary>A shot at the picture, which makes a hole there for a moment. It is kept nowhere either.</summary>
/// <param name="X">Where it hit: 0 is the left edge of the picture and 1 the right one.</param>
/// <param name="Y">The same from top to bottom, for a picture of 16:9 around the middle of what is on. So everybody sees it at the same place of the film, however wide their screen is.</param>
public sealed record Shot(string From, double X, double Y)
{
    /// <summary>The kind of the message that carries it, in both directions. Whoever doesn't know it leaves it alone.</summary>
    public const string Kind = "shot";
    /// <summary>The kind that says where somebody aims, without firing, so that their character points there for everybody. Servers before 0.1.173 leave it alone.</summary>
    public const string Aiming = "aim";
    /// <summary>It goes out this often while the crosshair moves, and this often while it stands still.</summary>
    public const int AimMs = 160, StillMs = 400;
    /// <summary>So many shots go out at once, and then one after so many milliseconds. A finger is hardly faster.</summary>
    public const int Most = 10, EveryMs = 110;

    /// <summary>What somebody sent, or null when it is none. A little beside the picture is still on a wider screen.</summary>
    public static Shot? Read(System.Text.Json.JsonElement data)
    {
        Shot? s;
        try { s = System.Text.Json.JsonSerializer.Deserialize<Shot>(data, ServerClient.Json); }
        catch (System.Text.Json.JsonException) { return null; }
        return s is not null && s.X is >= -0.5 and <= 1.5 && s.Y is >= -0.5 and <= 1.5 ? s with { From = s.From ?? "" } : null;
    }
}

/// <summary>Where somebody's laser pointer shines, for as long as they hold the button. Kept nowhere.</summary>
/// <param name="X">As in <see cref="Shot"/>, so everybody sees it at the same place of the film.</param>
/// <param name="On">False once it goes out.</param>
public sealed record Laser(string From, double X, double Y, bool On)
{
    /// <summary>The kind of the message that carries it, in both directions. Whoever doesn't know it leaves it alone.</summary>
    public const string Kind = "laser";
    /// <summary>It goes out this often while it moves, and this often while it stands still.</summary>
    public const int MoveMs = 50, StillMs = 300;
    /// <summary>Nothing was heard for so long, so whoever held it is gone and it goes out.</summary>
    public const int LostMs = 1200;

    /// <summary>What somebody sent, or null when it is none.</summary>
    public static Laser? Read(System.Text.Json.JsonElement data)
    {
        Laser? l;
        try { l = System.Text.Json.JsonSerializer.Deserialize<Laser>(data, ServerClient.Json); }
        catch (System.Text.Json.JsonException) { return null; }
        return l is not null && l.X is >= -0.5 and <= 1.5 && l.Y is >= -0.5 and <= 1.5 ? l with { From = l.From ?? "" } : null;
    }
}

/// <summary>Lets a few through at once, and then only as many as are fun for the others.</summary>
public sealed class Patience(int most, int everyMs)
{
    private readonly Lock _gate = new();
    private double _left = most;
    private long _last;

    public bool Take(long now)
    {
        lock (_gate)
        {
            _left = Math.Min(most, _left + Math.Max(0, now - _last) / (double)everyMs);
            _last = now;
            if (_left < 1) return false;
            _left--;
            return true;
        }
    }
}
