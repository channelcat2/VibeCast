using System.Windows.Media;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Whatever theme somebody chooses, the menus have to be read from the sofa.</summary>
public class MenuLookTests
{
    private static readonly string[] Ids = [.. MenuLooks.Each.Select(l => l.Id)];
    public static TheoryData<string> Looks => [.. Ids];
    private static MenuLook Of(string id) => MenuLooks.Each.Single(l => l.Id == id);

    private static double Light(Color c)
    {
        static double Part(byte v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }
    private static double Contrast(Color a, Color b) => (Math.Max(Light(a), Light(b)) + 0.05) / (Math.Min(Light(a), Light(b)) + 0.05);

    [Theory, MemberData(nameof(Looks))]
    public void Everything_can_be_read(string id)
    {
        var l = Of(id);
        // Plugins paint words with the colours of the classic look, on whatever ground there is.
        var classic = MenuLook.Classic;
        foreach (var (name, ground) in new[] { ("high", l.High), ("low", l.Low), ("ground", l.GroundHigh), ("ground's end", l.GroundLow), ("panel", l.Panel) })
        {
            // The panel lets a little of a white film through.
            var under = name is "high" or "low" ? MenuLook.Mix(ground, Colors.White, name == "high" ? 0x0B / 255.0 : 0x08 / 255.0) : ground;
            foreach (var (ink, colour, least) in new[] { ("text", l.Text, 7.0), ("dim", l.Dim, 4.5), ("accent", l.Accent, 4.5), ("a plugin's text", classic.Text, 7), ("a plugin's dim", classic.Dim, 4.0) })
                Assert.True(Contrast(colour, under) >= least, $"{id}: {ink} on {name} has {Contrast(colour, under):0.0}, and needs {least}");
        }
        foreach (var (name, ground) in new[] { ("lit high", l.LitHigh), ("lit low", l.LitLow), ("gleam", l.Gleam), ("accent", l.Accent) })
            Assert.True(Contrast(l.OnAccent, ground) >= 7, $"{id}: words on {name} have {Contrast(l.OnAccent, ground):0.0}, and need 7");
        Assert.True(Contrast(l.LitLow, l.High) >= 3, $"{id}: the highlight doesn't stand out, {Contrast(l.LitLow, l.High):0.0}");
    }

    [Fact]
    public void Every_theme_but_the_classic_one_has_a_look_of_its_own()
    {
        Assert.Equal(Ids.Length, Ids.Distinct().Count());
        foreach (var theme in HomeTheme.All)
            for (var day = new DateTime(2026, 1, 1); day.Year == 2026; day = day.AddDays(1))
            {
                var look = MenuLooks.Of(theme, day, american: true);
                Assert.Equal(theme.Id == "classic", look.Id == "classic");
                Assert.Contains(look.Id, Ids);
            }
        HomeTheme town = HomeTheme.Of("holidays"), valley = HomeTheme.Of("valley");
        Assert.Equal("christmas", MenuLooks.Of(town, new(2026, 12, 24)).Id);
        Assert.Equal("townsummer", MenuLooks.Of(town, new(2026, 8, 1)).Id);
        Assert.Equal("valley1", MenuLooks.Of(valley, new(2026, 8, 1)).Id);
        Assert.Equal("valley3", MenuLooks.Of(valley, new(2026, 8, 1), south: true).Id);
    }
}
