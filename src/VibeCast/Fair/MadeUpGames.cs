#if DEBUG
namespace VibeCast;

/// <summary>Games that nobody has made, for test runs with the stand-in server.</summary>
internal static class MadeUpGames
{
    private static readonly string[] First = ["Turbo", "Crystal", "Midnight", "Super", "Lost", "Iron", "Neon", "Pixel"], Second = ["Racer", "Kingdom", "Harbor", "Penguin", "Garden", "Knights"];
    private static readonly (string Name, int Year)[] Consoles = [("Super Nintendo", 1993), ("Genesis", 1992), ("Nintendo 64", 1998), ("PlayStation", 1999), ("PlayStation 2", 2003), ("DOS PC", 1994)];
    public static readonly (string Name, string On, int Year, string Genre)[] All =
        [.. First.SelectMany((a, i) => Second.Select((b, k) => ($"{a} {b}", Consoles[(i + k) % 6].Name, Consoles[(i + k) % 6].Year, new[] { "Racing", "Adventure", "Puzzle", "Action" }[(i * 3 + k) % 4])))];
}
#endif
