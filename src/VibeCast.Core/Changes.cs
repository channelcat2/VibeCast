using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>What is new in one version. <see cref="Number"/> is null for what has not been released yet.</summary>
public sealed record VersionChanges(Version? Number, IReadOnlyList<string> Items);

/// <summary>Reads CHANGES.md, which is in the app and also travels with each update.</summary>
public static partial class Changes
{
    /// <summary>Versions in the order of the text, newest first. Those without a list are left out, and so is any other text.</summary>
    public static List<VersionChanges> Parse(string? markdown)
    {
        var all = new List<VersionChanges>();
        List<string>? items = null;
        foreach (var line in (markdown ?? "").Split('\n').Select(l => l.Trim()))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var name = line[3..].Trim();
                var known = Version.TryParse(name, out var number);
                items = known || name == "Next" ? [] : null;
                if (items is not null) all.Add(new(number, items));
            }
            else if (items is not null && (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal)))
                items.Add(Marks().Replace(line[2..].Trim(), ""));
        }
        all.RemoveAll(v => v.Items.Count == 0);
        return all;
    }

    /// <summary>Everything after one version, up to and including another.</summary>
    public static List<VersionChanges> Between(IEnumerable<VersionChanges> all, Version after, Version last) =>
        all.Where(v => v.Number is { } n && n > after && n <= last).ToList();

    /// <summary>Several texts as one list, newest first and each version once. Every release tells of the ones before it, but only so far back.</summary>
    public static List<VersionChanges> Merge(IEnumerable<string?> texts) =>
        texts.SelectMany(Parse).Where(v => v.Number is not null).DistinctBy(v => v.Number).OrderByDescending(v => v.Number).ToList();

    [GeneratedRegex(@"\*\*|`")] private static partial Regex Marks();
}
