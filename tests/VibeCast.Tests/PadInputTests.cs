using Xunit;
using VibeCast.Core;

namespace VibeCast.Tests;

public class PadInputTests
{
    private static uint Bit(PadButton b) => 1u << (int)b;

    [Fact]
    public void A_button_presses_once_and_a_direction_repeats()
    {
        var p = new PadPresses();
        Assert.Equal([PadButton.South], p.Next(new(Bit(PadButton.South)), 1000));
        Assert.Empty(p.Next(new(Bit(PadButton.South)), 9000));
        Assert.Empty(p.Next(new(0), 9010));
        Assert.Equal([PadButton.South], p.Next(new(Bit(PadButton.South)), 9020));

        p = new();
        var times = Enumerable.Range(0, 60).Select(i => 1000L + i * 10).Where(t => p.Next(new(Bit(PadButton.Down)), t).Count > 0).ToList();
        Assert.Equal([1000, 1380, 1480, 1580], times);
    }

    [Fact]
    public void What_was_held_in_a_game_only_counts_once_it_was_let_go()
    {
        var p = new PadPresses();
        Assert.Empty(p.Next(new(Bit(PadButton.Down)), 1000, wanted: false));
        Assert.Empty(p.Next(new(Bit(PadButton.Down)), 5000));
        p.Next(new(0), 5010);
        Assert.Equal([PadButton.Down], p.Next(new(Bit(PadButton.Down)), 5020));
    }

    [Fact]
    public void The_stick_is_one_direction_at_a_time_and_does_not_tremble()
    {
        var p = new PadPresses();
        Assert.Empty(p.Next(new(0, 0.5f, 0.1f), 1000));
        Assert.Equal([PadButton.Right], p.Next(new(0, 0.7f, 0.5f), 1010));
        Assert.Empty(p.Next(new(0, 0.5f, 0.1f), 1020)); // Still leaning.
        Assert.Empty(p.Next(new(0, 0.65f, 0.7f), 1030)); // Hardly past the diagonal.
        Assert.Equal([PadButton.Down], p.Next(new(0, 0.3f, 0.9f), 1040));
        Assert.Empty(p.Next(new(0, 0, 0), 1050));
        Assert.Equal([PadButton.Up], p.Next(new(0, 0, -1), 1060));
    }

    [Fact]
    public void A_stick_held_to_one_side_and_not_quite_straight_stays_with_it()
    {
        var p = new PadPresses();
        Assert.Equal([PadButton.Right], p.Next(new(0, 0.8f, 0.3f), 1000));
        for (var t = 1010; t < 1370; t += 10) Assert.Empty(p.Next(new(0, 0.55f, 0.45f + (t % 30) / 100f), t));
        Assert.Equal([PadButton.Right], p.Next(new(0, 0.55f, 0.75f), 1390));
    }

    [Fact]
    public void The_stick_and_the_cross_together_press_once()
    {
        var p = new PadPresses();
        Assert.Equal([PadButton.Left], p.Next(new(Bit(PadButton.Left), -1), 1000));
        Assert.Empty(p.Next(new(0, -1), 1010));
    }

    [Theory]
    [InlineData(PadStyle.PlayStation5, "Press ✕ to add it.")]
    [InlineData(PadStyle.Xbox, "Press A to add it.")]
    [InlineData(PadStyle.Switch, "Press B to add it.")]
    public void Sentences_name_the_button_of_the_controller(PadStyle style, string said) => Assert.Equal(said, PadNames.Say(style, "Press OK to add it."));

    [Fact]
    public void Only_the_button_Back_is_renamed()
    {
        Assert.Equal("Press ○ and try again.", PadNames.Say(PadStyle.PlayStation4, "Press Back and try again."));
        Assert.Equal("✕: keep it   ○: as it was", PadNames.Say(PadStyle.PlayStation4, "OK: keep it   Back: as it was"));
        Assert.Equal("Back to Netflix, where you left it.", PadNames.Say(PadStyle.PlayStation5, "Back to Netflix, where you left it."));
        Assert.Equal("Press OK", PadNames.Say(null, "Press OK"));
    }

    [Theory]
    [InlineData(Hand.Keyboard, false, "Press Enter to add it. Hold Enter: more   Esc: return")]
    [InlineData(Hand.Mouse, false, "Click to add it. Right-click: more   Esc: return")]
    [InlineData(Hand.Remote, false, "Press OK to add it. Hold OK: more   Back: return")]
    [InlineData(Hand.Remote, true, "Press OK to add it. Hold OK: more   Back: return")]
    [InlineData(Hand.Controller, false, "Press A to add it. Y: more   B: return")]
    public void Sentences_fit_what_is_used(Hand hand, bool holds, string said) =>
        Assert.Equal(said, ButtonNames.Say(hand, PadStyle.Xbox, holds, "Press OK to add it. Menu: more   Back: return"));

    [Fact]
    public void A_click_is_only_named_where_it_does_the_same()
    {
        const string text = "Press OK to restart now, or Back to go on.";
        Assert.Equal("Press Enter to restart now, or Esc to go on.", ButtonNames.Say(Hand.Mouse, PadStyle.Other, false, text, clicks: false));
        Assert.Equal("Press ✕ to restart now, or ○ to go on.", ButtonNames.Say(Hand.Controller, PadStyle.PlayStation5, false, text));
    }

    [Fact]
    public void A_keyboard_is_only_told_of_keys_that_all_have()
    {
        foreach (var b in (PadButton[])[PadButton.South, PadButton.East, PadButton.North, PadButton.Menu]) Assert.Contains(ButtonNames.Of(Hand.Keyboard, PadStyle.Other, false, b)!, (string[])["Enter", "Esc", "Hold Enter", "Hold Esc"]);
        Assert.Null(ButtonNames.Of(Hand.Keyboard, PadStyle.Other, false, PadButton.West));
    }

    [Fact]
    public void Nothing_repeats_while_the_page_has_not_come_to_the_last_press()
    {
        var p = new PadPresses();
        Assert.Single(p.Next(new(Bit(PadButton.Down)), 1000, behind: true)); // The press itself is never lost.
        Assert.Empty(p.Next(new(Bit(PadButton.Down)), 1700, behind: true));
        Assert.Single(p.Next(new(Bit(PadButton.Down)), 1710)); // One, not all that the page missed.
        Assert.Empty(p.Next(new(Bit(PadButton.Down)), 1720));
    }

    [Fact]
    public void What_only_Windows_hears_counts_instead()
    {
        var (ear, a) = (new SecondEar(), Bit(PadButton.South));
        Assert.Equal(0u, ear.Next(0, 0, 1000));
        Assert.Equal(0u, ear.Next(0, a, 1010)); // SDL gets a moment.
        Assert.Equal(0u, ear.Next(0, 0, 1070)); // A tap, let go of already.
        Assert.Equal(a, ear.Next(0, 0, 1160)); // It is made up for once.
        Assert.True(ear.Deaf);
        Assert.Equal(0u, ear.Next(0, 0, 1172));
        Assert.Equal(a, ear.Next(0, a, 2000)); // From then on at once.
        Assert.Equal(0u, ear.Next(a, a, 2010)); // SDL is back, so nothing comes twice.
        Assert.False(ear.Deaf);
    }

    [Fact]
    public void As_long_as_SDL_hears_anything_Windows_is_not_asked()
    {
        var (ear, a, b) = (new SecondEar(), Bit(PadButton.South), Bit(PadButton.East));
        ear.Next(0, 0, 1000);
        Assert.Equal(0u, ear.Next(0, a, 1010));
        Assert.Equal(0u, ear.Next(b, a, 1020)); // By another name, as on a Switch controller.
        Assert.Equal(0u, ear.Next(b, a, 9000));
        Assert.Equal(0u, ear.Next(0, 0, 9010));
        ear.Skip(a); // Held from a game that was in front.
        Assert.Equal(0u, ear.Next(0, a, 9020));
        Assert.Equal(0u, ear.Next(0, a, 9900));
        Assert.False(ear.Deaf);
    }
}
