using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>Out of a long description of a game the few sentences that help to choose it: what one does in it, and not who sold it when and where.</summary>
public static partial class GameBlurb
{
    /// <param name="most">How many letters there is room for.</param>
    public static string Of(string text, int most = 230)
    {
        text = Blank().Replace(text, " ").Trim();
        if (text.Length == 0) return "";
        var all = Sentences(text);
        var from = all.FindIndex(s => Plays().IsMatch(s) && !Sells().IsMatch(s));
        if (from < 0) from = all.FindIndex(s => Plays().IsMatch(s));
        if (from < 0) from = 0;
        var said = Short(all[from], most);
        for (var i = from + 1; i < all.Count && said.Length + 1 + all[i].Length <= most && !Sells().IsMatch(all[i]); i++) said += " " + all[i];
        return said;
    }

    private static List<string> Sentences(string text)
    {
        var all = new List<string>();
        var from = 0;
        foreach (Match m in Ends().Matches(text))
        {
            var end = m.Index + m.Length;
            if (Abbreviated().IsMatch(text[from..end].TrimEnd())) continue;
            all.Add(text[from..end].Trim());
            from = end;
        }
        if (from < text.Length) all.Add(text[from..].Trim());
        return all;
    }

    private static string Short(string s, int most)
    {
        if (s.Length <= most) return s;
        var cut = s.LastIndexOf(' ', most - 1);
        return s[..(cut > most / 2 ? cut : most - 1)].TrimEnd(' ', ',', ';', ':', '-', '–') + "…";
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Blank();
    [GeneratedRegex(@"[.!?][""”’')\]]*\s+(?=[""“‘'(]?[\p{Lu}\d])")] private static partial Regex Ends();
    /// <summary>A dot that ends no sentence, as in "Midway Games Inc." or "J. R. R.".</summary>
    [GeneratedRegex(@"(?:\b(?:Inc|Ltd|Co|Corp|Mr|Mrs|Ms|Dr|St|Jr|Sr|vs|No|Vol|Bros|approx|feat|e\.g|i\.e)|\b\p{Lu})\.$")] private static partial Regex Abbreviated();
    [GeneratedRegex(@"\b(?:players?|plays as|follows|story|plot|set in|takes place|must|controls?|assumes?|hero(?:es|ine)?|features?|gameplay|races?|fights?|battles?|solve|explore|objective|goal|levels|protagonist)\b", RegexOptions.IgnoreCase)] private static partial Regex Plays();
    [GeneratedRegex(@"\b(?:released?|re-released?|ported|ports?|published|publisher|developed|developer|sold|sales|sequel|remake|remastered|remaster|licen[sc]ed|versions?|compilation|critics|reviews?)\b", RegexOptions.IgnoreCase)] private static partial Regex Sells();
}
