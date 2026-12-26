using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class SpokenChangeTests
{
    [Theory]
    [InlineData("Never mind.")]
    [InlineData("Nevermind")]
    [InlineData("Oh, never mind, thanks.")]
    [InlineData("Cancel that")]
    [InlineData("Cancel, please.")]
    [InlineData("Forget it.")]
    [InlineData("Actually, no.")]
    [InlineData("No, wait, stop.")]
    [InlineData("Don't bother")]
    [InlineData("Put together a pack of actually nevermind")]
    [InlineData("Put together a pack of... Actually, never mind.")]
    [InlineData("A pack of comedies, actually no.")]
    [InlineData("Search for the, um, you know what, forget it.")]
    [InlineData("Something funny for tonight. Oh wait, cancel that.")]
    [InlineData("Show me some horror, no wait, never mind.")]
    [InlineData("Find a, on second thought, never mind")]
    [InlineData("Hey Claude, never mind.")]
    public void ItIsTakenBack(string heard) => Assert.Equal(TakenBack.Yes, SpokenChange.Read(heard));

    [Theory]
    [InlineData("Something funny, never mind.")]
    [InlineData("Play Nirvana, Nevermind")]
    public void ItMayBeTakenBack(string heard) => Assert.Equal(TakenBack.Perhaps, SpokenChange.Read(heard));

    [Theory]
    [InlineData("Play Nevermind by Nirvana")]
    [InlineData("Play Nevermind")]
    [InlineData("Nirvana Nevermind full album")]
    [InlineData("Find the film called Cancel")]
    [InlineData("Don't Stop")]
    [InlineData("Play Don't Stop by Fleetwood Mac")]
    [InlineData("Never Mind the Buzzcocks")]
    [InlineData("Forget Paris")]
    [InlineData("Say No")]
    [InlineData("Cancel culture documentaries")]
    [InlineData("No Country for Old Men")]
    [InlineData("Stop")]
    [InlineData("No")]
    [InlineData("")]
    public void ItIsMeant(string heard) => Assert.Equal(TakenBack.No, SpokenChange.Read(heard));

    /// <summary>Whoever asks for a title gets it, whatever it is called.</summary>
    [Fact]
    public void NoTitleTakesItselfBack()
    {
        foreach (var t in Atlas.Shipped.Titles)
        {
            Assert.False(SpokenChange.Read($"Play {t.Name}") == TakenBack.Yes, t.Name);
            Assert.Equal($"Play {t.Name}", SpokenChange.Last($"Play {t.Name}"));
        }
    }

    [Theory]
    [InlineData("A pack of comedies, actually no, horror.", "horror.")]
    [InlineData("Comedies, no wait, westerns", "westerns")]
    [InlineData("Some comedies... scratch that, war films", "war films")]
    [InlineData("Comedies, actually make it horror", "horror")]
    [InlineData("Heat, no, I mean Ronin", "Ronin")]
    [InlineData("Comedies, actually no, horror, no wait, anime", "anime")]
    [InlineData("pause, actually no, play", "play")]
    [InlineData("What do I mean by that", "What do I mean by that")]
    [InlineData("Wait, No Country for Old Men", "Wait, No Country for Old Men")]
    [InlineData("Make it rain", "Make it rain")]
    public void TheLastWishCounts(string heard, string meant) => Assert.Equal(meant, SpokenChange.Last(heard));
}
