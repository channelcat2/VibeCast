using System.Globalization;
using System.Text;

namespace VibeCast.Core;

/// <summary>
/// Finds titles of the map by some words, while they are being typed or after they were spoken: the beginning is enough, the order does not matter, accents and
/// signs neither, a year helps, and a word may be a little wrong.
/// </summary>
public sealed class AtlasSearch
{
    private readonly Atlas _atlas;
    private readonly string[][] _words;
    private readonly string[] _whole;
    private readonly int[] _many;
    private static readonly string[] Roman = ["ii", "iii", "iv", "", "vi", "vii", "viii", "ix"];

    public AtlasSearch(Atlas atlas)
    {
        _atlas = atlas;
        _words = [.. atlas.Titles.Select(t => Words(t.Name))];
        _whole = [.. _words.Select(w => string.Concat(w))];
        _many = [.. _words.Select(w => w.Length)];
        // "Part II" is also found as "part 2".
        for (var i = 0; i < _words.Length; i++)
            if (_words[i].Select(w => Array.IndexOf(Roman, w) + 2).Where(n => n > 1).Select(n => $"{n}").ToArray() is { Length: > 0 } numbers) _words[i] = [.. _words[i], .. numbers];
    }

    /// <summary>The best first. Among those that fit as well, the one that more people know.</summary>
    public List<int> Find(string what, int most = 14)
    {
        var asked = Words(what);
        if (asked.Length == 0) return [];
        var whole = string.Concat(asked);
        var found = new List<(int Title, float Fits)>();
        for (var i = 0; i < _words.Length; i++)
            if (Fits(asked, whole, i) is > 0 and var fits) found.Add((i, fits + _atlas.Titles[i].Fame * 1.6f));
        // Only when nothing has these words, one that is nearly the same.
        if (found.Count == 0 && whole.Length >= 4)
            for (var i = 0; i < _words.Length; i++)
                if (Nearly(asked, _words[i]) is > 0 and var fits) found.Add((i, fits + _atlas.Titles[i].Fame * 0.5f));
        return [.. found.OrderByDescending(f => f.Fits).Take(most).Select(f => f.Title)];
    }

    private float Fits(string[] asked, string whole, int i)
    {
        var (words, name) = (_words[i], _whole[i]);
        if (name == whole) return 6;
        // "Spiderman" is "Spider-Man", and "Wall E" is "WALL·E".
        var fits = name.StartsWith(whole, StringComparison.Ordinal) ? 3f : 0;
        var year = _atlas.Titles[i].Year;
        var (at, inOrder, named) = (-1, true, 0);
        foreach (var a in asked)
        {
            var k = Array.FindIndex(words, w => w.StartsWith(a, StringComparison.Ordinal));
            if (k < 0) { if (a.Length == 4 && a == year.ToString(CultureInfo.InvariantCulture)) continue; return fits; }
            named++;
            inOrder &= k > at;
            at = k;
        }
        if (named == 0) return fits; // Only a year, which is no name.
        return Math.Max(fits, (named == _many[i] ? 4 : inOrder ? 2 : 1.6f) + (named < asked.Length ? 1.5f : 0));
    }

    /// <summary>Each word is there with a letter or two wrong. Short ones have to be right.</summary>
    private static float Nearly(string[] asked, string[] words)
    {
        var off = 0;
        foreach (var a in asked)
        {
            var allowed = a.Length >= 8 ? 2 : a.Length >= 4 ? 1 : 0;
            var best = allowed + 1;
            foreach (var w in words)
                if (Math.Abs(w.Length - a.Length) <= allowed || w.Length > a.Length) best = Math.Min(best, Math.Min(Apart(a, w), w.Length > a.Length ? Apart(a, w[..a.Length]) : 99));
            if (best > allowed) return 0;
            off += best;
        }
        return 2f / (1 + off) + 0.5f * asked.Length / Math.Max(asked.Length, words.Length);
    }

    /// <summary>How many letters have to change, come or go, where two that swapped places count once.</summary>
    private static int Apart(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }

    /// <summary>The words of a name in small letters without accents. "The" at the beginning and "and" are left out, as people often do.</summary>
    private static string[] Words(string name)
    {
        var b = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            else if (c is not ('\'' or '’' or '.') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(' ');
        var all = b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var some = all.Where((w, i) => !(w == "and" || i == 0 && w == "the")).ToArray();
        return some.Length > 0 ? some : all;
    }
}
