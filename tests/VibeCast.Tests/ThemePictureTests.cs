using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Some themes show pictures that were made ahead of time. A missing one would leave the home page without its theme.</summary>
public class ThemePictureTests
{
    private static string Themes([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/VibeCast/Themes"));
    private static string Code() => File.ReadAllText(Path.Combine(Themes(), "ThemePictures.cs"));

    /// <summary>The parts of each theme, as ThemePictures.cs lists them: the picture, and the one of which a colour goes with it.</summary>
    private static Dictionary<string, List<string>> Worn()
    {
        var listed = Regex.Match(Code(), @"Worn = new\(\)\s*\{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(listed, @"\[""(\w+)""\] = \[(.*?)\],\r?\n").ToDictionary(m => m.Groups[1].Value, m => Regex.Matches(m.Groups[2].Value, @"""([\w-]+)""").Select(p => p.Groups[1].Value).Distinct().ToList());
    }

    [Fact]
    public void Each_day_of_Holiday_town_has_all_its_pictures()
    {
        var listed = Regex.Match(Code(), @"Dressed = new\(\) \{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;
        var days = Regex.Matches(listed, @"= ""(\w+)""").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(13, days.Count); // Nine holidays and four seasons.
        var parts = Worn()["holidays"];
        Assert.Equal(7, parts.Count);
        foreach (var day in days)
            foreach (var part in parts)
                Assert.True(File.Exists(Path.Combine(Themes(), $"town-{day}-{part}.jpg")), $"town-{day}-{part}.jpg is missing");
        // Those that nobody shows would only make VibeCast larger.
        Assert.All(Directory.GetFiles(Themes(), "town-*.jpg"), f => Assert.Contains(Path.GetFileName(f).Split('-')[1], days));
    }

    [Theory]
    [InlineData("fireside")]
    [InlineData("lights")]
    [InlineData("neon")]
    [InlineData("arcade")]
    public void A_theme_has_all_its_pictures(string theme)
    {
        var parts = Worn()[theme];
        Assert.Equal(parts.Order(), Directory.GetFiles(Themes(), theme + "-*.jpg").Select(f => Path.GetFileNameWithoutExtension(f)[(theme.Length + 1)..]).Order());
        // Its program reads them from t1 on, one after the other, and there is room for seven.
        var read = Regex.Matches(File.ReadAllText(Path.Combine(Themes(), theme + ".hlsl")), @"Texture2D<float4> \w+ : register\(t(\d)\)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(Enumerable.Range(1, read.Count), read);
        Assert.InRange(read.Count, 1, 7);
    }
}
