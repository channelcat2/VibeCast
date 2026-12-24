using System.IO;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What the people of a party vote on: polls, and the queue.</summary>
public sealed class PollTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("polls").FullName;
    private Parties _parties;
    public PollTests()
    {
        _parties = new(_data);
        foreach (var who in new[] { "ben", "cat" }) { Do("ann", new(PartyDo.Invite, who)); Do(who, new(PartyDo.Join, Party.Id)); }
    }
    public void Dispose() => Directory.Delete(_data, true);

    private int? Try(string who, PartyAsk ask) => _parties.Do(who, ask, _ => true, true)?.Status;
    private void Do(string who, PartyAsk ask) => Assert.Null(_parties.Do(who, ask, _ => true, true));
    private Party Party => _parties.For("ann").Mine!;
    private Poll Last => Party.Polls![^1];
    private void Asks(string who, string line) { var (q, o) = Poll.Read(line)!.Value; Do(who, new(PartyDo.Poll) { Text = q, Options = o }); }
    private void Add(string title) => Do("ann", new(PartyDo.Add, Item: new("", "youtube", title, title, null, "")));
    private string Of(string title) => Party.Queue.Single(i => i.Title == title).Id;
    private void Thumb(string who, string title, int at) => Do(who, new(PartyDo.Vote, Of(title), At: at));
    private string Queue => string.Join(' ', Party.Queue.Select(i => i.Title));

    [Theory]
    [InlineData("Who gets voted off? Rob, Sandra, Parvati", "Who gets voted off?", "Rob|Sandra|Parvati")]
    [InlineData("who gets voted off? Rob, Sandra, or Parvati?", "who gets voted off?", "Rob|Sandra|Parvati")]
    [InlineData("Who wins? Rob, Sandra and Parvati.", "Who wins?", "Rob|Sandra|Parvati")]
    [InlineData("Which show? Tom and Jerry or Garfield", "Which show?", "Tom and Jerry|Garfield")]
    [InlineData("Next: pizza / burgers", "Next?", "pizza|burgers")]
    [InlineData("Is he lying", "Is he lying?", "Yes|No")]
    [InlineData("Is he lying?", "Is he lying?", "Yes|No")]
    [InlineData("Who? Rob, rob, Amy", "Who?", "Rob|Amy")]
    public void One_line_is_a_whole_poll(string line, string question, string options)
    {
        var read = Poll.Read(line)!.Value;
        Assert.Equal((question, options), (read.Question, string.Join('|', read.Options)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?")]
    [InlineData("Who? Rob")]
    [InlineData("Who? 1, 2, 3, 4, 5, 6, 7, 8, 9")]
    public void Something_else_is_none(string line) => Assert.Null(Poll.Read(line));

    [Theory]
    [InlineData("Who gets voted off?", true)]
    [InlineData("What's next", true)]
    [InlineData("Who gets voted off? Rob, Amy", false)]
    [InlineData("Is he lying?", false)]
    public void Who_or_what_needs_answers(string line, bool needs) => Assert.Equal(needs, Poll.NeedsAnswers(line));

    [Fact]
    public void Everybody_has_one_vote_until_the_poll_ends()
    {
        Asks("ben", "Who gets voted off? Rob, Sandra, Parvati");
        Do("ann", new(PartyDo.PollVote, Last.Id, At: 0));
        Do("cat", new(PartyDo.PollVote, Last.Id, At: 1));
        Do("ann", new(PartyDo.PollVote, Last.Id, At: 1));
        Assert.Equal((0, 2), (Last.Count(0), Last.Count(1)));
        Assert.Equal([1], Last.Leading());
        Do("cat", new(PartyDo.PollVote, Last.Id, At: -1));
        Assert.Null(Last.VoteOf("cat"));
        Assert.Equal(400, Try("cat", new(PartyDo.PollVote, Last.Id, At: 3)));
        Assert.Equal(404, Try("cat", new(PartyDo.PollVote, "nothing", At: 0)));

        // Only whoever asked and the host end it, or know what was right.
        foreach (var what in new[] { PartyDo.PollEnd, PartyDo.PollRight, PartyDo.PollDrop }) Assert.Equal(403, Try("cat", new(what, Last.Id)));
        Do("ben", new(PartyDo.PollEnd, Last.Id));
        Assert.Equal(409, Try("cat", new(PartyDo.PollVote, Last.Id, At: 0)));
        Assert.Empty(Last.Called);
        Do("ann", new(PartyDo.PollRight, Last.Id, At: 1));
        Assert.Equal(["ann"], Last.Called);
        Do("ann", new(PartyDo.PollRight, Last.Id, At: -1));
        Assert.Null(Last.Right);
        Do("ann", new(PartyDo.PollDrop, Last.Id));
        Assert.Empty(Party.Polls!);
    }

    [Fact]
    public void Asking_again_ends_ones_own_poll_and_nobody_elses()
    {
        Asks("ben", "One?");
        Asks("cat", "Two?");
        Asks("ben", "Three?");
        Assert.Equal([true, false, false], Party.Polls!.Select(p => p.Ended));
        for (var i = 0; i < 30; i++) Asks("cat", $"More {i}?");
        Assert.Equal(20, Party.Polls!.Count);
        Assert.Contains(Party.Polls, p => p.Question == "Three?"); // It is still open.
        Assert.Equal(400, Try("ben", new(PartyDo.Poll) { Text = "Alone?", Options = ["Yes"] }));
        Assert.Equal(409, Try("dan", new(PartyDo.Poll) { Text = "Outside?", Options = ["Yes", "No"] }));
    }

    [Fact]
    public void Whom_the_host_muted_may_vote_but_not_ask()
    {
        Asks("ann", "Who wins? Rob, Amy");
        Do("ann", new(PartyDo.Mute, "ben", On: true));
        Assert.Equal(403, Try("ben", new(PartyDo.Poll) { Text = "Loud?", Options = ["Yes", "No"] }));
        Do("ben", new(PartyDo.PollVote, Last.Id, At: 1));
        Assert.Equal(1, Last.Count(1));
    }

    [Fact]
    public void What_is_liked_rises_and_what_is_not_sinks()
    {
        foreach (var t in new[] { "a", "b", "c", "d" }) Add(t);
        Thumb("ben", "c", 1);
        Assert.Equal("c a b d", Queue);
        Thumb("cat", "d", 1);
        Assert.Equal("c d a b", Queue); // As liked as c, which was there first.
        Thumb("ann", "d", 1);
        Assert.Equal("d c a b", Queue);
        Thumb("ben", "a", -1);
        Assert.Equal("d c b a", Queue);
        Add("e");
        Assert.Equal("d c b e a", Queue);
        Thumb("ann", "d", 0);
        Thumb("cat", "d", -1);
        Assert.Equal("c b e d a", Queue); // As little liked as a, so not behind it.
        Assert.Equal(["cat"], Party.Thumbs(Of("d"), false));
        Assert.Empty(Party.Thumbs(Of("d"), true));
        Assert.Equal((false, null), (Party.ThumbOf(Of("d"), "cat"), Party.ThumbOf(Of("d"), "ann")));
        Do("ann", new(PartyDo.Drop, Of("c")));
        Thumb("ben", "b", 1);
        Assert.Equal(["a", "b", "d"], Party.Votes!.Select(v => Party.Queue.Single(i => i.Id == v.Item).Title).Order());
    }

    [Fact]
    public void Votes_dont_undo_what_the_host_sorted()
    {
        foreach (var t in new[] { "a", "b", "c", "d" }) Add(t);
        Do("ann", new(PartyDo.First, Of("b")));
        foreach (var who in new[] { "ann", "ben", "cat" }) Thumb(who, "d", 1);
        Assert.Equal("b d a c", Queue);
        foreach (var who in new[] { "ben", "cat" }) Thumb(who, "b", -1);
        Assert.Equal("b d a c", Queue);
        Do("ann", new(PartyDo.Move, Of("c"), At: 1));
        Thumb("ben", "a", 1);
        Assert.Equal("b c d a", Queue);
    }

    [Fact]
    public void Both_outlive_a_start_of_the_server_and_thumbs_go_with_who_leaves()
    {
        Add("a"); Add("b");
        Thumb("ben", "b", 1); Thumb("cat", "b", 1);
        Asks("ben", "Who? Rob, Amy");
        Do("ben", new(PartyDo.PollVote, Last.Id, At: 0));
        _parties.Save();
        _parties = new(_data);
        Assert.Equal((2, "Who?", 0), (Party.Votes!.Count, Last.Question, Last.VoteOf("ben")));
        Do("ben", new(PartyDo.Leave));
        Assert.Equal("cat", Assert.Single(Party.Votes!).Person);
        Assert.Equal(0, Last.VoteOf("ben")); // They may still have been right.
    }
}
