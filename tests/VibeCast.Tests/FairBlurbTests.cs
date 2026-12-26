using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public sealed class FairBlurbTests
{
    [Fact]
    public void Says_what_one_does_and_not_who_sold_it()
    {
        const string text = "Lost Harbor is a 1996 racing video game developed by Example Games Inc. and published by Someone for the Nintendo 64. It was released in Japan in May 1997. The player steers a small boat past J. R. Penguin. Each harbor is larger than the one before. It was ported to the PlayStation.";
        Assert.Equal("The player steers a small boat past J. R. Penguin. Each harbor is larger than the one before.", GameBlurb.Of(text));
    }

    [Fact]
    public void Takes_the_first_sentence_when_nothing_better_is_known()
    {
        Assert.Equal("A racing game by Someone, from 1996.", GameBlurb.Of("A racing game by Someone, from 1996."));
        Assert.Equal("", GameBlurb.Of("  "));
    }

    [Fact]
    public void Never_takes_more_room_than_there_is_and_cuts_between_words()
    {
        var said = GameBlurb.Of("The player " + string.Join(' ', Enumerable.Repeat("explores", 80)) + ".", 100);
        Assert.InRange(said.Length, 60, 101);
        Assert.EndsWith("explores…", said);
    }
}
