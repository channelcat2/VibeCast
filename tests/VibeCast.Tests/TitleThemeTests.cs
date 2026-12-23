using System.Text.RegularExpressions;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class TitleThemeTests
{
    /// <summary>What the settings offer is what the script can draw. "classic" is the page without a theme.</summary>
    [Fact]
    public void EveryThemeIsDrawn()
    {
        var script = AppScreenTests.Read("looks.js");
        var drawn = Regex.Matches(script[script.IndexOf("const vibecastThemes = {", StringComparison.Ordinal)..], @"^  (\w+): \{ big", RegexOptions.Multiline).Select(m => m.Groups[1].Value);
        Assert.Equal(TitleTheme.All.Select(t => t.Id).Where(i => i != "classic").Order(), drawn.Order());
    }

    [Theory, InlineData(null), InlineData("from-a-newer-version"), InlineData("scene")]
    public void AnUnknownThemeIsTheUsualOne(string? id) => Assert.Equal(TitleTheme.Default, TitleTheme.Of(id).Id);
}
