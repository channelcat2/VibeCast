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
    public void PicturesThatKeepMissingAFastScreenComeEvenlyInstead()
    {
        // The card is quick, but something else holds up every fifth one.
        var pace = new ThemePace();
        double now = 0, shown = 0; var pauses = new List<double>();
        for (var i = 1; i < 120 * 20; i++)
        {
            now += 1 / 120.0; pace.Beat(1 / 120.0);
            if (!pace.Due(now - shown, true) || i % 5 == 0) continue;
            pace.Shown(now - shown, 1); pace.High(1440, true);
            if (i > 120 * 10) pauses.Add(now - shown);
            shown = now;
        }
        Assert.True(pauses.Average() > 0.0160); // One for every second picture of the screen, not one for each.
        Assert.Contains("1440 lines", pace.Describe()); // With all pixels.
    }

    [Fact]
    public void APageThatComesLateItselfDoesNotSlowTheThemeDown()
    {
        // Every fifth picture of the page is left out, so there could not be one of the theme either.
        var pace = new ThemePace();
        for (var i = 1; i < 120 * 20; i++)
        {
            var gone = i % 5 == 0 ? 2 / 120.0 : 1 / 120.0;
            pace.Beat(gone);
            if (pace.Due(gone, true)) { pace.Shown(gone, 1); pace.High(1440, true); }
        }
        var said = pace.Said();
        Assert.Contains("for each one 100 % of the time", said);
        Assert.Contains("0 changes of size", said);
        Assert.Contains("by drawing 0, otherwise 0", said);
    }

    [Fact]
    public void AfterUnevenPicturesItGoesBackToTheSizeItHad()
    {
        var pace = new ThemePace();
        double now = 0, shown = 0; var sizes = new HashSet<double>(); var last = 0.0;
        for (var i = 1; i < 120 * 60; i++)
        {
            now += 1 / 120.0; pace.Beat(1 / 120.0);
            if (!pace.Due(now - shown, true) || i < 120 * 15 && i % 5 == 0) continue; // Something holds them up only at first.
            pace.Shown(last = now - shown, 1); sizes.Add(pace.High(1440, true)); shown = now;
        }
        Assert.Equal([1440], sizes);
        Assert.InRange(last, 0.008, 0.009); // One for each picture of the screen again.
    }

    [Fact]
    public void WhatMovesWaitsAfterALatePictureAndDoesNotLeap()
    {
        var pace = new ThemePace();
        double now = 0, shown = 0;
        for (var i = 1; i < 120 * 20; i++)
        {
            now += 1 / 120.0; pace.Beat(1 / 120.0);
            if (i % 120 == 0 || !pace.Due(now - shown, true)) continue; // One a second is lost.
            pace.Shown(now - shown, 1); pace.High(1440, true); shown = now;
            if (i > 60) Assert.InRange(pace.Step, 0.0082, 0.0086); // It learns first how fast the screen is.
        }
    }

    [Fact]
    public void PicturesThatAlwaysComeSlowerAreNoSlowMotion()
    {
        var pace = new ThemePace();
        for (var i = 1; i < 60 * 20; i++) { pace.Beat(1 / 60.0); if (i % 2 == 0) pace.Shown(1 / 30.0, 1); }
        Assert.InRange(pace.Step, 0.029, 0.034);
    }

    [Fact]
    public void ACardThatIsMuchTooSlowGetsItsSizeAtOnceAndNoSlowMotion()
    {
        var pace = new ThemePace();
        double now = 0, shown = 0, content = 0, begins = 0;
        for (var i = 1; i < 60 * 6; i++)
        {
            now += 1 / 60.0; pace.Beat(1 / 60.0); pace.High(2160, false);
            // At 1440 lines one takes 120 ms.
            var took = 0.120 * Math.Pow(pace.High(2160, false) / 1440, 2);
            if (now - shown < took || !pace.Due(now - shown, false)) continue;
            if (i > 60 && begins == 0) begins = now;
            pace.Shown(now - shown, took * 1000); shown = now;
            if (begins > 0) content += pace.Step;
        }
        Assert.InRange(pace.High(2160, false), 570, 580); // The smallest.
        Assert.InRange(content / (now - begins), 0.85, 1.1);
    }

    [Fact]
    public void ASecondWithTooFewPicturesGoesIntoTheLog()
    {
        var pace = new ThemePace();
        for (var i = 0; i < 180; i++) pace.Beat(1 / 60.0);
        var said = new List<string>();
        for (var i = 0; i < 240; i++)
        {
            var bad = i >= 120 && i % 4 != 0;
            if (bad) pace.Waited(ThemePace.Wait.Reading); else pace.Goes(i >= 120 ? 4 / 60.0 : 1 / 60.0);
            if (pace.Second(1 / 60.0, !bad) is { } line) said.Add(line);
        }
        Assert.InRange(said.Count, 1, 3);
        Assert.All(said, l => Assert.Contains("for Windows to read the last one", l));
    }

    [Theory, InlineData(60, 1), InlineData(100, 2), InlineData(120, 2), InlineData(144, 2), InlineData(240, 4)]
    public void CalmThemesStayForAsManyPicturesOfTheScreenEachTime(int hertz, int each)
    {
        var pace = new ThemePace();
        double now = 0, shown = 0; var pauses = new HashSet<int>();
        for (var i = 1; i < hertz * 10; i++)
        {
            now += 1.0 / hertz; pace.Beat(1.0 / hertz);
            if (!pace.Due(now - shown, false)) continue;
            if (i > hertz) pauses.Add((int)Math.Round((now - shown) * hertz)); // It learns first how fast the screen is.
            pace.Shown(now - shown, 1); shown = now;
        }
        Assert.Equal([each], pauses);
    }

    [Fact]
    public void TheLogSaysWhatTheCardItselfNeeds()
    {
        var pace = new ThemePace();
        for (var i = 0; i < 300; i++) { pace.Beat(1 / 60.0); pace.Shown(1 / 60.0, 3); }
        pace.Card(1, 210); pace.Card(2, 0); pace.Card(3, 840);
        Assert.Contains("(the card 2.0, at most 3.0, at 210 to 840 MHz)", pace.Said());
        for (var i = 0; i < 300; i++) pace.Shown(1 / 60.0, 3);
        Assert.DoesNotContain("the card", pace.Said());
    }

    [Fact]
    public void AScreenWithSixtyGetsSixty()
    {
        var (many, _) = Run(new(), 60, 1080, 30, _ => 2);
        Assert.InRange(many, 59, 61);
    }

    /// <summary>Beats of the page, every so many of them twice as long.</summary>
    private static ThemePace Page(ThemeUse use, int beats, int lateEach, double took = 9, double late = 2 / 60.0)
    {
        var pace = new ThemePace();
        for (var i = 0; i < 60; i++) pace.Shown(1 / 60.0, took);
        for (var i = 1; i <= beats; i++) pace.Beat(lateEach > 0 && i % lateEach == 0 ? late : 1 / 60.0, use);
        return pace;
    }

    [Fact]
    public void AThemeGivesWayWhenThePageMovesUnevenly()
    {
        Assert.True(Page(ThemeUse.Moving, 300, 5).Strained);
        Assert.False(Page(ThemeUse.Moving, 300, 0).Strained);
        Assert.False(Page(ThemeUse.Moving, 300, 15).Strained); // One now and then is nothing.
        Assert.False(Page(ThemeUse.Moving, 300, 5, took: 3).Strained); // It takes so little that holding still would not help.
        Assert.False(Page(ThemeUse.Moving, 300, 5, late: 0.2).Strained); // The page made something new.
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
        Assert.Contains("menu open: 1 pictures, 1 late, the worst 100 ms, its thread busy for 0 of those, 0 right after a new one", said);
        Assert.Null(pace.Said()); // Each is counted once.
    }
}
