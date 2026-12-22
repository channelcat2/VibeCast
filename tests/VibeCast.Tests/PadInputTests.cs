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
}
