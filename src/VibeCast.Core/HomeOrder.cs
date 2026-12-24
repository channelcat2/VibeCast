namespace VibeCast.Core;

/// <summary>
/// The order somebody gave the apps and rows of the home page. What is not there now, such as a row without titles or a plugin that was taken out,
/// keeps its place in the saved list for when it comes back.
/// </summary>
public static class HomeOrder
{
    /// <summary>The apps that are for games, by their ids. A new plugin for games needs a line here.</summary>
    private static readonly HashSet<string> Games = ["retro/retro", "steam/steam", "xbox/xbox"];
    public static bool IsGames(string id) => Games.Contains(id);
    /// <summary>What comes with VibeCast and stands beside the games when there are any.</summary>
    private const string Beside = "vibecast/planes";

    /// <summary>Rows that the Discover app shows too. They stand on the home page only for those who ask for them under Edit home page.</summary>
    private static readonly HashSet<string> InDiscover = ["Trending", "New films", "New series", "Coming soon", "Most watchlisted this week"];
    public static bool Hides(string row, IReadOnlyList<string> hidden, IReadOnlyList<string> shown) => hidden.Contains(row) || InDiscover.Contains(row) && !shown.Contains(row);
    /// <summary>Writes down that somebody shows or hides a row.</summary>
    public static void Show(string row, bool on, List<string> hidden, List<string> shown)
    {
        hidden.Remove(row);
        shown.Remove(row);
        if (!on) hidden.Add(row);
        else if (InDiscover.Contains(row)) shown.Add(row);
    }

    /// <summary>The apps and, when games have a row of their own, those for games. That row is empty when there would be nothing above it.</summary>
    public static (List<T> Apps, List<T> Games) Lines<T>(IReadOnlyList<T> items, Func<T, string> id, bool apart)
    {
        var games = items.Any(i => IsGames(id(i))) ? items.Where(i => apart && (IsGames(id(i)) || id(i) == Beside)).ToList() : [];
        return games.Count == items.Count ? ([.. items], []) : ([.. items.Except(games)], games);
    }

    /// <summary>The saved order with everything in it that it does not know yet: at the end, or else right after what it follows by default.</summary>
    /// <param name="ids">All there is now, in the order it has by default.</param>
    public static List<string> Complete(IEnumerable<string> ids, IReadOnlyList<string> saved, bool newAtEnd)
    {
        var all = saved.Distinct().ToList();
        string? before = null;
        foreach (var id in ids.Distinct())
        {
            if (!all.Contains(id)) all.Insert(newAtEnd ? all.Count : before is null ? 0 : all.IndexOf(before) + 1, id);
            before = id;
        }
        return all;
    }

    public static List<T> Sort<T>(IReadOnlyList<T> items, Func<T, string> id, IReadOnlyList<string> saved, bool newAtEnd)
    {
        var all = Complete(items.Select(id), saved, newAtEnd);
        return [.. items.OrderBy(i => all.IndexOf(id(i)))];
    }

    /// <summary>The new order after one step, or null when there is nowhere to go.</summary>
    /// <param name="all">What <see cref="Complete"/> gave.</param>
    /// <param name="seen">Those that somebody sees while moving it, in the order they are in. It steps over the others.</param>
    /// <param name="by">-1 or 1.</param>
    public static List<string>? Move(IReadOnlyList<string> all, IReadOnlyList<string> seen, string id, int by)
    {
        var at = seen.ToList().IndexOf(id);
        if (at < 0 || at + by < 0 || at + by >= seen.Count) return null;
        var order = all.Where(i => i != id).ToList();
        var next = order.IndexOf(seen[at + by]);
        if (next < 0) return null;
        order.Insert(by > 0 ? next + 1 : next, id);
        return order;
    }
}
