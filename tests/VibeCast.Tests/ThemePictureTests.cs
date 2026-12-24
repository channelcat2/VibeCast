using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Holiday town shows pictures that were made ahead of time. A missing one would leave the home page without its theme.</summary>
public class ThemePictureTests
{
    private static string Themes([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/VibeCast/Themes"));

    [Fact]
    public void Each_day_of_Holiday_town_has_all_its_pictures()
    {
        var code = File.ReadAllText(Path.Combine(Themes(), "ThemePictures.cs"));
        var listed = Regex.Match(code, @"Dressed = new\(\) \{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;
        var days = Regex.Matches(listed, @"= ""(\w+)""").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(13, days.Count); // Nine holidays and four seasons.
        foreach (var day in days)
            foreach (var part in new[] { "sky", "warm", "bulbs", "about", "marks", "glow", "shine" })
                Assert.True(File.Exists(Path.Combine(Themes(), $"town-{day}-{part}.jpg")), $"town-{day}-{part}.jpg is missing");
        // Those that nobody shows would only make VibeCast larger.
        Assert.All(Directory.GetFiles(Themes(), "town-*.jpg"), f => Assert.Contains(Path.GetFileName(f).Split('-')[1], days));
    }
}
