using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Tickets that somebody made for themselves belong to the sources they were made for.</summary>
public class FairTicketTests
{
    private static string For(string from, bool titles = false, bool videos = false, string games = "", bool mine = false) =>
        string.Join('+', PrizeSources.Of(from.Split('+'), mine, titles, videos, games.Split('+', StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public void A_new_ticket_belongs_to_what_was_found_for_it()
    {
        Assert.Equal("retro", For("retro", games: "retro+retro"));
        Assert.Equal("retro", For("everything", games: "retro"));
        Assert.Equal("youtube", For("everything", videos: true));
        Assert.Equal("youtube", For("video", videos: true));
        Assert.Equal("video", For("everything", titles: true, videos: true));
        Assert.Equal("netflix+max", For("netflix+max+retro", titles: true));
        Assert.Equal("netflix+youtube", For("netflix+youtube", titles: true, videos: true));
        Assert.Equal("games", For("games", games: "retro+steam"));
        Assert.Equal("retro+steam", For("retro+steam+plex", games: "retro+steam"));
        Assert.Equal("everything", For("everything", titles: true, games: "retro"));
        // Somebody who had chosen Netflix and asked for something else got that.
        Assert.Equal("retro", For("netflix", games: "retro"));
        Assert.Equal("youtube", For("netflix", videos: true));
        Assert.Equal("plex", For("netflix", titles: true, mine: true));
        Assert.Equal("video", For("retro", titles: true));
        Assert.Equal("max", For("max"));
    }

    [Theory]
    [InlineData("retro", "retro", true), InlineData("games", "retro", true), InlineData("everything", "retro", true), InlineData("youtube", "retro", false), InlineData("video", "retro", false), InlineData("steam", "retro", false)]
    [InlineData("youtube", "youtube", true), InlineData("youtube+netflix", "youtube", true), InlineData("video", "youtube", true), InlineData("retro", "youtube", false), InlineData("games", "youtube", false)]
    [InlineData("youtube", "youtube+netflix", false), InlineData("youtube", "video", false), InlineData("video", "video", true), InlineData("everything", "video", true), InlineData("video", "everything", false), InlineData("games", "games", true)]
    public void It_shows_only_with_its_own_sources(string chosen, string ticket, bool shows) => Assert.Equal(shows, PrizeSources.Covers(chosen.Split('+'), ticket.Split('+')));

    [Fact]
    public void The_same_words_for_another_source_are_another_ticket_and_both_can_be_read_back()
    {
        var wish = PrizeWish.Read("space battles ~ loud", Atlas.Shipped, _ => -1);
        var (any, retro, two) = (PackKind.Of(wish), PackKind.Of(wish, "Stars", ["retro"]), PackKind.Of(wish, "", ["netflix", "youtube"]));
        Assert.Equal(3, new[] { any.Id, retro.Id, two.Id }.Distinct().Count());
        Assert.Equal((any.One, any.Pattern), (retro.One, retro.Pattern));
        Assert.Equal(("space battles ~ loud", ""), (PackKind.Asks(any.Id).Asked, string.Join('+', PackKind.Asks(any.Id).From)));
        Assert.Equal(("space battles ~ loud", "retro"), (PackKind.Asks(retro.Id).Asked, string.Join('+', PackKind.Asks(retro.Id).From)));
        Assert.Equal(("space battles ~ loud", "netflix+youtube"), (PackKind.Asks(two.Id).Asked, string.Join('+', PackKind.Asks(two.Id).From)));
        Assert.Empty(PackKind.Asks(PackKind.Mix.Id).From);
    }
}
