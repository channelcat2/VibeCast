namespace VibeCast.Core;

/// <summary>How well a game fits words that somebody looks for, by its name first, then by its console and kind, then by what it is about.</summary>
public static class GameWords
{
    private static readonly HashSet<string> Small = ["a", "an", "and", "the", "of", "for", "on", "in", "to", "game", "games", "some", "with"];

    /// <summary>0 when it does not fit.</summary>
    public static double Fits(string words, string title, string kind, string about)
    {
        var wanted = Split(words).Where(w => !Small.Contains(w)).Distinct().ToList();
        if (wanted.Count == 0) return 0;
        var (name, sort, text) = (Split(title), Split(kind), Split(about).ToHashSet());
        var fits = 0d;
        foreach (var w in wanted)
        {
            if (name.Contains(w)) fits += 3;
            else if (w.Length > 3 && name.Any(n => n.StartsWith(w, StringComparison.Ordinal))) fits += 2;
            else if (sort.Contains(w) || w.Length > 3 && sort.Any(s => s.StartsWith(w, StringComparison.Ordinal))) fits += 1.5;
            else if (w.Length > 3 && text.Contains(w)) fits += 1;
            else return 0; // Every word counts, or "Mario golf" would bring every Mario.
        }
        // The game itself before those that only have its name in theirs.
        return fits / wanted.Count + 1d / (1 + Math.Max(0, name.Count - wanted.Count));
    }

    private static List<string> Split(string text) => [.. System.Text.RegularExpressions.Regex.Matches(string.Concat(text.Normalize(System.Text.NormalizationForm.FormD).Where(c => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && c is not ('\'' or '’'))).ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value)];
}
