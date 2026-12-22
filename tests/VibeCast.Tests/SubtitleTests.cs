using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SubtitleTests
{
    private static readonly string[] Apps = ["youtube", "netflix", "crunchyroll", "twitch", "disney", "hulu", "max", "prime", "appletv"];

    [Fact]
    public void Every_app_gets_the_look()
    {
        foreach (var app in Apps) Assert.Contains("Segoe UI Semibold", new SubtitleStyle().Css(app));
    }

    [Fact]
    public void Turned_off_the_apps_keep_their_own()
    {
        foreach (var app in Apps) Assert.Equal("", new SubtitleStyle { Apps = false, Size = "large" }.Css(app));
        Assert.Equal("", new SubtitleStyle().Css("unknown"));
    }

    [Fact]
    public void White_never_paints_over_a_colour_of_its_own()
    {
        foreach (var app in Apps) Assert.DoesNotContain("fill:", new SubtitleStyle().Css(app).Replace("[style*=\"fill:", ""));
        Assert.Contains("[style*=\"fill: rgb(255, 255, 255)\"]) { color: #FFE14D", new SubtitleStyle { Colour = "yellow" }.Css("youtube"));
    }

    [Fact]
    public void Sizes_are_left_to_players_that_have_them()
    {
        var large = new SubtitleStyle { Size = "large" };
        Assert.Contains("scale: 1.25;", large.Css("netflix"));
        Assert.DoesNotContain("scale:", large.Css("youtube"));
        Assert.DoesNotContain("scale:", new SubtitleStyle().Css("netflix"));
    }

    /// <summary>captions.js draws Crunchyroll's subtitles, so these names are the same in both.</summary>
    [Fact]
    public void Lines_drawn_by_VibeCast_get_the_look_too()
    {
        var css = new SubtitleStyle { Size = "large", Colour = "yellow" }.Css("crunchyroll");
        Assert.Contains(".vibecast-caption,", css);
        Assert.Contains(":is(.vibecast-caption-box,", css);
    }

    [Fact]
    public void Only_YouTube_lines_fade_in_and_none_when_its_look_is_left_alone()
    {
        foreach (var app in Apps) Assert.Equal(app == "youtube", new SubtitleStyle().Css(app).Contains("animation:"));
        Assert.Equal("", new SubtitleStyle { Apps = false }.Css("youtube"));
    }

    [Fact]
    public void Steps_go_round_and_unknown_names_are_the_default()
    {
        Assert.Equal("large", SubtitleStyle.Step(SubtitleStyle.Sizes, "normal", 1));
        Assert.Equal("small", SubtitleStyle.Step(SubtitleStyle.Sizes, "larger", 1));
        Assert.Equal("larger", SubtitleStyle.Step(SubtitleStyle.Sizes, "small", -1));
        Assert.Equal("Normal", SubtitleStyle.Of(SubtitleStyle.Sizes, "gone").Name);
        Assert.Equal("White", SubtitleStyle.Of(SubtitleStyle.Colours, "gone").Name);
    }

    [Fact]
    public void Is_saved_whole()
    {
        var style = new SubtitleStyle { Size = "large", Font = "serif", Colour = "soft", Edge = "none", Back = "glass", Apps = false };
        Assert.Equal(style, JsonSerializer.Deserialize<SubtitleStyle>(JsonSerializer.Serialize(style)));
    }
}
