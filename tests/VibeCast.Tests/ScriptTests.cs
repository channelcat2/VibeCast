using System.Runtime.CompilerServices;
using Acornima;
using Xunit;

namespace VibeCast.Tests;

public class ScriptTests
{
    private static string Here([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src", "VibeCast"));

    public static TheoryData<string> All => [.. Directory.GetFiles(Here(), "*.js").Select(f => Path.GetFileName(f))];

    /// <summary>One wrong quote in a text stops the whole script, and then only the service's own web page is left.</summary>
    [Theory, MemberData(nameof(All))]
    public void EveryScriptOfTheAppsCanBeRead(string name) => new Parser().ParseScript(File.ReadAllText(Path.Combine(Here(), name)), name);

    /// <summary>Put together as WebApps.cs does it, where two files could also get in each other's way.</summary>
    [Theory]
    [InlineData("youtube", "common", "youtube", "watch")]
    [InlineData("crunchyroll", "common", "tv", "shelves", "captions", "crunchyroll")]
    [InlineData("netflix", "common", "tv", "shelves", "netflix")]
    [InlineData("twitch", "common", "tv", "shelves", "twitch")]
    [InlineData("disney", "common", "tv", "shelves", "disney")]
    [InlineData("hulu", "common", "tv", "shelves", "hulu")]
    [InlineData("max", "common", "tv", "shelves", "max")]
    [InlineData("prime", "common", "tv", "shelves", "prime")]
    [InlineData("appletv", "common", "tv", "shelves", "appletv")]
    [InlineData("instagram", "common", "tv", "shelves", "instagram")]
    public void EveryServiceGetsAWholeScript(string service, params string[] files) =>
        new Parser().ParseScript("(() => {\n" + string.Join("\n", files.Select(f => File.ReadAllText(Path.Combine(Here(), f + ".js")))) + "\n})();", service);
}
