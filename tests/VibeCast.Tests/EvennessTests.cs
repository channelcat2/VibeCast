using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class EvennessTests
{
    private static Evenness After(double programme, double commercials, int moments = 100)
    {
        var e = new Evenness();
        for (var i = 0; i < moments; i++) e.Programme(programme);
        e.Begins();
        for (var i = 0; i < moments; i++) e.Break(commercials * e.Level / 100);
        return e;
    }

    [Theory]
    [InlineData(0.2, 0.8, 25)]
    [InlineData(0.3, 0.6, 50)]
    [InlineData(0.5, 0.5, 100)]
    public void Commercials_get_as_loud_as_the_programme(double programme, double commercials, int level) => Assert.InRange(After(programme, commercials).Level, level - 3, level + 3);

    [Fact]
    public void It_never_gets_silent_nor_louder_than_it_can() { Assert.Equal(Evenness.Least, After(0.01, 1).Level); Assert.Equal(Evenness.Most, After(0.9, 0.1).Level); }

    [Fact]
    public void Without_a_programme_or_a_sound_it_stays()
    {
        Assert.Equal(Evenness.Usual, After(0, 0.8).Level);
        Assert.Equal(Evenness.Usual, After(0.3, 0).Level);
        Assert.Equal(Evenness.Usual, After(0.3, 0.8, 10).Level); // Too short to say.
    }

    [Fact]
    public void It_turns_softly_and_keeps_what_it_learned()
    {
        var e = After(0.4, 0.4);
        var before = e.Level;
        e.Begins();
        for (var i = 0; i < 3; i++) e.Break(1);
        Assert.Equal(before, e.Level);
        e.Break(1);
        Assert.InRange(e.Level, before * 0.9, before);
    }

    [Fact]
    public void What_the_host_has_ready_reaches_the_others()
    {
        const string spot = "abcdefghijk@120@1766790000000@1766790120000";
        Assert.Equal(spot, new Browsing("cable") { Soon = spot }.Clean("me", 1)!.Soon);
        Assert.Null(new Browsing("cable") { Soon = "<script>" }.Clean("me", 1)!.Soon);
    }
}
