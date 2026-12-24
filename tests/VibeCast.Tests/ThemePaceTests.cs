using Xunit;

namespace VibeCast.Tests;

/// <summary>A pretended screen and graphics card: no clock of this PC is asked.</summary>
public class ThemePaceTests
{
    /// <summary>Shows pictures for so many seconds. The card needs so long for one of a million pixels, in milliseconds.</summary>
    private static (double PerSecond, double Lines) Run(ThemePace pace, double hertz, double page, double seconds, Func<double, double> perMillion, bool fluent = true)
    {
        double beat = 1 / hertz, shown = -1, asked = 0, took = 0, lines = 0;
        var many = 0;
        var half = seconds / 2;
        for (var i = 1; i * beat < seconds; i++)
        {
            var now = i * beat;
            pace.Beat(beat);
            if (!pace.Due(now - shown, fluent)) continue;
            if (took > 0)
            {
                if (now - asked < took / 1000) continue; // Still drawing.
                pace.Shown(now - shown, took);
                if (now > half) many++;
            }
            shown = now;
            lines = pace.High(page, fluent);
            took = perMillion(now) * lines * lines * 16 / 9 / 1e6;
            asked = now;
        }
        return (many / (seconds - half), lines);
    }

    [Fact]
    public void EveryPictureOfAFastScreenGetsANewOne()
    {
        var (many, lines) = Run(new(), 120, 2160, 60, _ => 0.4);
        Assert.InRange(many, 118, 121);
        Assert.Equal(2160, lines); // There is time for all pixels.
    }

    [Fact]
    public void AThemeOfTheHomePageStaysCalm()
    {
        var (many, lines) = Run(new(), 120, 2160, 60, _ => 0.4, false);
        Assert.InRange(many, 59, 61);
        Assert.Equal(1440, lines);
    }

    [Fact]
    public void ACardThatSleepsAtFirstDoesNotCostPixels()
    {
        // It needs a second to come up to speed.
        var (many, lines) = Run(new(), 120, 1440, 30, now => now < 1 ? 3 : 0.9);
        Assert.InRange(many, 118, 121);
        Assert.Equal(1440, lines);
    }

    [Theory, InlineData(3), InlineData(6), InlineData(12)]
    public void ASlowCardDrawsEvenlyWithFewerPixels(double perMillion)
    {
        var (many, lines) = Run(new(), 120, 2160, 90, _ => perMillion);
        Assert.InRange(many, 57, 121);
        Assert.True(lines < 1440 || many < 61);
    }

    [Fact]
    public void AScreenWithSixtyGetsSixty()
    {
        var (many, _) = Run(new(), 60, 1080, 30, _ => 2);
        Assert.InRange(many, 59, 61);
    }

    /// <summary>Beats of the page, every so many of them twice as long.</summary>
    private static ThemePace Page(ThemeUse use, int beats, int lateEach)
    {
        var pace = new ThemePace();
        for (var i = 1; i <= beats; i++) pace.Beat(lateEach > 0 && i % lateEach == 0 ? 2 / 60.0 : 1 / 60.0, use);
        return pace;
    }

    [Fact]
    public void AThemeGivesWayWhenThePageMovesUnevenly()
    {
        Assert.True(Page(ThemeUse.Moving, 300, 5).Strained);
        Assert.False(Page(ThemeUse.Moving, 300, 0).Strained);
        Assert.False(Page(ThemeUse.Moving, 300, 60).Strained); // One now and then is nothing.
        Assert.False(Page(ThemeUse.Rest, 300, 5).Strained); // Nothing moves that somebody would see jerk.
    }

    [Fact]
    public void LatePicturesAreCountedForWhatThePageDid()
    {
        var pace = Page(ThemeUse.Rest, 240, 0);
        for (var i = 0; i < 30; i++) pace.Beat(1 / 60.0, ThemeUse.Moving);
        pace.Beat(0.1, ThemeUse.Menu);
        var said = pace.Said();
        Assert.Contains("page at rest: 240 pictures, 0 late", said);
        Assert.Contains("page moving: 30 pictures, 0 late", said);
        Assert.Contains("menu open: 1 pictures, 1 late, the worst 100 ms", said);
        Assert.Null(pace.Said()); // Each is counted once.
    }
}
