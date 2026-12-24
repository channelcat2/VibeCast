namespace VibeCast.Core;

/// <summary>An emoji that a character acts out with a real thing in its hands, instead of only making a face.</summary>
/// <param name="Seconds">How long that takes. Sent again meanwhile, it doesn't begin anew.</param>
/// <param name="Cues">What happens when, in seconds from the start: sounds, and things that fly over the screen.</param>
public sealed record EmojiAct(string Emoji, string Name, double Seconds, IReadOnlyList<(double At, string What)> Cues)
{
    public const string Beer = "\U0001F37A", Can = "\U0001F96B", Pour = "\U0001FAD7", Champagne = "\U0001F37E", Coffee = "\u2615", Tomato = "\U0001F345", Pie = "\U0001F967", Rose = "\U0001F339", Mic = "\U0001F3A4",
        Trumpet = "\U0001F3BA", Drum = "\U0001F941", Megaphone = "\U0001F4E3", Cash = "\U0001F4B8", Popper = "\U0001F389", Pizza = "\U0001F355", Guitar = "\U0001F3B8", Crown = "\U0001F451", Cracker = "\U0001F9E8", Extinguisher = "\U0001F9EF";

    /// <summary>The same again and again, from one moment to another.</summary>
    private static IEnumerable<(double, string)> Every(double from, double to, double step, string what) { for (var t = from; t <= to; t += step) yield return (Math.Round(t, 3), what); }

    private static EmojiAct Make(string emoji, string name, double seconds, params IEnumerable<(double, string)>[] cues) => new(emoji, name, seconds, [.. cues.SelectMany(c => c).OrderBy(c => c.Item1)]);

    public static IReadOnlyDictionary<string, EmojiAct> All { get; } = new[]
    {
        Make(Beer, "Beer", 4.6, [(0.45, "clink"), (3.45, "burp")], Every(1.1, 2.9, 0.42, "gulp")),
        Make(Can, "Can", 5.4, [(0.75, "crack"), (0.77, "mist"), (3.15, "crunch"), (4.0, "chuck"), (4.0, "can"), (4.95, "clank")], Every(1.4, 2.8, 0.34, "gulp")),
        Make(Pour, "Pour one out", 5.2, [(0.95, "pour"), (3.9, "sniff")], Every(1.0, 3.3, 0.05, "drop")),
        Make(Champagne, "Champagne", 4.6, [(0.2, "shake"), (1.4, "cork"), (1.42, "spray")], Every(1.42, 3.4, 0.045, "foam")),
        Make(Coffee, "Spit-take", 3.8, [(0.55, "slurp"), (1.75, "spit"), (2.6, "cough")], Every(1.76, 2.1, 0.03, "spat")),
        Make(Tomato, "Tomato", 2.6, [(0.8, "whoosh"), (0.82, "tomato"), (1.24, "splat")]),
        Make(Pie, "Pie", 4.2, [(1.1, "splat"), (1.12, "cream"), (3.0, "yum")]),
        Make(Rose, "Roses", 3.2, [(0.6, "whoosh"), (0.62, "rose"), (1.2, "whoosh"), (1.22, "rose"), (1.8, "whoosh"), (1.82, "rose")]),
        Make(Mic, "Mic drop", 3.8, [(1.0, "mic"), (1.28, "thunk")]),
        Make(Trumpet, "Sad trumpet", 3.8, [(0.4, "womp")], Every(0.45, 2.9, 0.5, "sigh")),
        Make(Drum, "Drums", 2.8, [(0.35, "rimshot"), (1.04, "ting")]),
        Make(Megaphone, "Megaphone", 3.0, [(0.5, "shout")], Every(0.55, 1.6, 0.17, "wave")),
        Make(Cash, "Cash", 3.8, [(0.2, "kaching")], Every(0.45, 3.1, 0.085, "bill"), Every(0.45, 3.1, 0.255, "flick")),
        Make(Popper, "Party popper", 3.2, [(0.75, "bang"), (0.76, "confetti")]),
        Make(Pizza, "Pizza", 4.0, [(0.8, "munch"), (1.7, "munch"), (2.6, "munch"), (0.85, "crumbs"), (1.75, "crumbs"), (2.65, "crumbs")]),
        Make(Guitar, "Guitar", 3.8, [(0.35, "riff")], Every(0.5, 2.9, 0.4, "note")),
        Make(Crown, "Crown", 3.6, [(0.5, "ding"), (0.75, "fanfare")]),
        Make(Cracker, "Firecracker", 4.0, [(0.2, "fuse"), (1.9, "boom"), (1.9, "blast")], Every(0.3, 1.8, 0.09, "spark")),
        Make(Extinguisher, "Fire extinguisher", 3.6, [(0.6, "spray")], Every(0.62, 2.6, 0.04, "cloud")),
    }.ToDictionary(a => a.Emoji);
}
