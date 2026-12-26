using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>Whether somebody took back what they were saying. Perhaps is for words that could still be the name of something.</summary>
public enum TakenBack { No, Perhaps, Yes }

/// <summary>
/// Notices when somebody changes their mind while they speak: "a pack of, actually, never mind" is nothing to do, and "comedies, actually no, horror" is a wish
/// for horror. Asking for "Nevermind" by Nirvana or for "Don't Stop" is neither.
/// </summary>
public static partial class SpokenChange
{
    // What people say around it. The strong ones are hardly ever right before the name of something.
    private const string Strong = @"actually|oh|oops|no|nope|nah|wait|hold on|hang on|um|uh|er|hmm|sorry|you know what|on second thoughts?|i changed my mind", Soft = @"ok|okay|well|just|hey|please|thanks|thank you|then|so|and|but|claude|chat ?gpt|gemini|grok|assistant",
        Mind = @"never ?mind(?: (?:it|that|about (?:it|that)))?", Off = @"forget (?:about )?(?:it|that)|cancel(?: (?:it|that|this))?|scratch that|i changed my mind|(?:do not|don ?t) (?:bother|do (?:it|that|anything))",
        Not = @"actually no|no actually|no wait|wait no|on second thoughts? no";

    /// <summary>Only the words count, so commas and full stops become a bar where a pause was.</summary>
    private static string Plain(string heard)
    {
        var s = SpokenRequest.Noise().Replace(heard, " ").ToLowerInvariant().Replace("’", "").Replace("'", "");
        s = Pause().Replace(s, " | ");
        return Gaps().Replace(Others().Replace(s, " "), " ").Trim(' ', '|');
    }

    public static TakenBack Read(string? heard)
    {
        var text = Plain(heard ?? "");
        var words = Gaps().Replace(text.Replace("|", " "), " ").Trim();
        if (Alone().IsMatch(words)) return TakenBack.Yes;
        if (After().IsMatch(words)) return TakenBack.Yes;
        return Late().IsMatch(text) ? TakenBack.Perhaps : TakenBack.No;
    }

    /// <summary>The last wish, when somebody corrected themselves. Otherwise all of it, as it was said.</summary>
    public static string Last(string heard)
    {
        var m = Corrects().Match(heard);
        return m.Success && m.Groups[1].Value.Any(char.IsLetterOrDigit) ? m.Groups[1].Value.Trim() : heard;
    }

    [GeneratedRegex(@"\.{2,}|[,.;:!?…]+|\s[-–—]+\s|—")] private static partial Regex Pause();
    [GeneratedRegex(@"[^\p{L}\p{N}| ]+")] private static partial Regex Others();
    [GeneratedRegex(@"\s+")] private static partial Regex Gaps();
    /// <summary>Nothing else was said.</summary>
    [GeneratedRegex($@"^(?:(?:{Strong}|{Soft}) )*(?:{Mind}|{Off}|{Not}|(?:actually|wait|no) stop)(?: (?:{Strong}|{Soft}|{Mind}|{Off}|stop))*$")] private static partial Regex Alone();
    /// <summary>At the end, after a word that says so.</summary>
    [GeneratedRegex($@" (?:(?:{Strong}) (?:(?:{Strong}|{Soft}) )*(?:{Mind}|{Off})|{Not}|(?:actually|wait|you know what) stop)(?: (?:{Strong}|{Soft}|{Mind}|{Off}))*$")] private static partial Regex After();
    /// <summary>At the end, after a pause. "Nirvana, Nevermind" sounds the same.</summary>
    [GeneratedRegex($@"\| (?:(?:{Soft}) )*(?:{Mind}|{Off})(?: \|)?(?: (?:{Soft}))*$")] private static partial Regex Late();
    /// <summary>What comes after the last correction.</summary>
    [GeneratedRegex(@"^.*\w.*?(?:[\s,.;…–-]+(?:actually,?\s+no|no,?\s+actually|no,?\s+wait|wait,?\s+no|scratch\s+that|on\s+second\s+thoughts?)[\s,.;…–-]+|[,.;…–]\s*(?:(?:no|actually|oh|wait|or\s+rather|i\s+mean)[\s,.;…–-]+)+(?=make\s+(?:it|that)\s)|[,.;…–]\s*(?:or\s+rather|(?:no|oh|wait|sorry),?\s+i\s+mean)[\s,.;…–-]+)(?:(?:make\s+(?:it|that)|i\s+mean|let'?s\s+do)\s+)?(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Corrects();
}
