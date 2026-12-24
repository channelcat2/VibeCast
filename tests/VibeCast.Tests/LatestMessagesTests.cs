using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class LatestMessagesTests
{
    private const long Minute = 60_000;
    private static Message Said(string id, long time = 0) => new(id, "ann", null, id, time);
    private static string Ids(IEnumerable<Message> all) => string.Join(",", all.Select(m => m.Id));

    [Fact]
    public void Old_messages_go_and_new_ones_show()
    {
        var latest = new LatestMessages();
        latest.Enter("p");
        latest.Take(Said("a"), 0);
        latest.Take(Said("b"), 2 * Minute);
        Assert.Equal("a,b", Ids(latest.Shown(3 * Minute)));
        Assert.Equal("b", Ids(latest.Shown(4 * Minute)));
        Assert.Empty(latest.Shown(60 * Minute));
        foreach (var (i, id) in new[] { "c", "d", "e", "f" }.Index()) latest.Take(Said(id), 60 * Minute + i);
        Assert.Equal("d,e,f", Ids(latest.Shown(61 * Minute)));
    }

    [Fact]
    public void Nothing_of_another_party_stays()
    {
        var latest = new LatestMessages();
        latest.Enter("p");
        latest.Take(Said("a"), 0);
        latest.Missed(Said("a"));
        latest.Enter("p");
        Assert.Equal((1, "a"), (latest.Unread, Ids(latest.Shown(1))));
        latest.Enter("q");
        Assert.Equal((0, ""), (latest.Unread, Ids(latest.Shown(1))));
    }

    /// <summary>The server says when they were written, by its own clock.</summary>
    [Fact]
    public void What_was_written_before_counts_from_when_it_was_written()
    {
        var latest = new LatestMessages();
        latest.Enter("p");
        const long clock = 1_800_000_000_000;
        latest.Take(Said("c", clock), 500);
        latest.Load([Said("a", clock - 10 * Minute), Said("b", clock - Minute), Said("c", clock)], clock, 1000);
        Assert.Equal("b,c", Ids(latest.Shown(1000)));
        Assert.Equal("c", Ids(latest.Shown(500 + 3 * Minute)));
    }

    /// <summary>An unread one that is too old for the card is still counted, so that it can be found in the window with all of them.</summary>
    [Fact]
    public void What_was_not_shown_stays_unread()
    {
        var latest = new LatestMessages();
        latest.Enter("p");
        foreach (var (m, at) in new[] { (Said("old"), 0L), (Said("new"), 9 * Minute) }) { latest.Take(m, at); latest.Missed(m); }
        latest.Read(latest.Shown(10 * Minute));
        Assert.Equal(1, latest.Unread);
        latest.ReadAll();
        Assert.Equal(0, latest.Unread);
    }
}
