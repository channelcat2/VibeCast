namespace VibeCast.Core;

/// <summary>One page of the menu with the emojis.</summary>
/// <param name="Sign">The one that stands for it.</param>
public sealed record EmojiGroup(string Name, string Sign, IReadOnlyList<string> Emojis)
{
    /// <summary>So many beside each other, and so many of those lines. A group is never more than what is seen at once.</summary>
    public const int Across = 5, Down = 4, Most = Across * Down;

    /// <summary>Every emoji of <see cref="Reaction.All"/> is in one of these. What can be done to somebody comes after them, on a page of its own.</summary>
    public static IReadOnlyList<EmojiGroup> All { get; } =
    [
        new("Faces", "\U0001F602", ["\U0001F602", "\U0001F923", "\U0001F60D", "\U0001F929", "\U0001F973", "\U0001F60E", "\U0001F62E", "\U0001F631", "\U0001F92F", "\U0001FAE0",
            "\U0001F622", "\U0001F62D", "\U0001F621", "\U0001F92E", "\U0001F644", "\U0001F914", "\U0001F971", "\U0001F634", "\U0001FAE1", "\U0001F926"]),
        new("Reactions", "\u2764", ["\u2764", "\U0001F44D", "\U0001F44E", "\U0001F44F", "\U0001F64F", "\U0001F525", "\U0001F4AF", "\u2B50", "\U0001F918", "\U0001F680",
            "\U0001F480", "\U0001F47B", "\U0001F4A9", "\U0001F921", "\U0001F440", "\U0001F648", "\U0001F414", "\U0001F986", "\U0001F483", "\U0001F308"]),
        new("Props", EmojiAct.Mic, [EmojiAct.Beer, EmojiAct.Can, EmojiAct.Champagne, EmojiAct.Pour, EmojiAct.Coffee, EmojiAct.Mic, EmojiAct.Drum, EmojiAct.Trumpet, EmojiAct.Guitar, EmojiAct.Megaphone,
            EmojiAct.Cash, EmojiAct.Popper, EmojiAct.Cracker, EmojiAct.Extinguisher, EmojiAct.Crown, EmojiAct.Tomato, EmojiAct.Pie, EmojiAct.Rose, EmojiAct.Pizza, "\U0001F37F"]),
    ];

    private static readonly Dictionary<string, string> Names = new()
    {
        ["\U0001F602"] = "Tears of joy", ["\U0001F923"] = "Rolling with laughter", ["\U0001F60D"] = "In love", ["\U0001F929"] = "Starstruck", ["\U0001F973"] = "Party", ["\U0001F60E"] = "Cool",
        ["\U0001F62E"] = "Wow", ["\U0001F631"] = "Scream", ["\U0001F92F"] = "Mind blown", ["\U0001FAE0"] = "Melting", ["\U0001F622"] = "Sad", ["\U0001F62D"] = "Crying", ["\U0001F621"] = "Angry",
        ["\U0001F92E"] = "Gross", ["\U0001F644"] = "Eye roll", ["\U0001F914"] = "Thinking", ["\U0001F971"] = "Yawn", ["\U0001F634"] = "Asleep", ["\U0001FAE1"] = "Salute", ["\U0001F926"] = "Facepalm",
        ["\u2764"] = "Heart", ["\U0001F44D"] = "Thumbs up", ["\U0001F44E"] = "Thumbs down", ["\U0001F44F"] = "Applause", ["\U0001F64F"] = "Please", ["\U0001F525"] = "Fire", ["\U0001F4AF"] = "100",
        ["\u2B50"] = "Star", ["\U0001F918"] = "Rock on", ["\U0001F680"] = "Rocket", ["\U0001F480"] = "Dead", ["\U0001F47B"] = "Ghost", ["\U0001F4A9"] = "Poop", ["\U0001F921"] = "Clown", ["\U0001F440"] = "Eyes",
        ["\U0001F648"] = "Can't look", ["\U0001F414"] = "Chicken", ["\U0001F986"] = "Duck", ["\U0001F483"] = "Dance", ["\U0001F308"] = "Rainbow", ["\U0001F37F"] = "Popcorn", [Reaction.Gun] = "Fire the blaster",
    };
    /// <summary>What it is called in the menu.</summary>
    public static string NameOf(string emoji) => EmojiAct.All.TryGetValue(emoji, out var act) ? act.Name : Names.GetValueOrDefault(emoji, "");
}
