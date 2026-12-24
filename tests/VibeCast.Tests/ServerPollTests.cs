using System.Net;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public partial class ServerPhoneTests
{
    [Fact]
    public async Task Phones_vote_on_the_queue_and_in_polls_like_everybody_else()
    {
        var (ann, id, ben, benId) = await Party();
        using var a = ann; using var b = ben;
        using Browser cy = new(_server.Address), bens = new(_server.Address);
        Assert.Equal(HttpStatusCode.OK, await cy.Join((await ann.Phone(true)).Code, "Cy"));
        Assert.Equal(HttpStatusCode.OK, await bens.Join((await ben.Phone(false)).Code));
        await ann.Party(new(PartyDo.Add, Item: new("", "youtube", "aqz-KE-bpKQ", "One", null, "")));
        await ann.Party(new(PartyDo.Add, Item: new("", "youtube", "YE7VzlLtp-4", "Two", null, "")));
        async Task<Party> Now() => (await ann.State()).Party!;
        var two = (await Now()).Queue[1].Id;

        // A thumb of the phone is the one of its owner, and there is one for each person.
        Assert.Equal(HttpStatusCode.OK, await cy.Do(PartyDo.Vote, two, at: 1));
        Assert.Equal(["Two", "One"], (await Now()).Queue.Select(i => i.Title));
        Assert.Equal(HttpStatusCode.OK, await bens.Do(PartyDo.Vote, two, at: 1));
        await ben.Party(new(PartyDo.Vote, two, At: -1));
        var cys = (await Now()).Phones!.Single(p => p.Of is null).Id;
        Assert.Equal([new QueueVote(two, cys, true), new QueueVote(two, benId, false)], (await Now()).Votes!);
        Assert.Equal(HttpStatusCode.OK, await cy.Do(PartyDo.Vote, two, at: -1));
        Assert.Equal(["One", "Two"], (await Now()).Queue.Select(i => i.Title));

        // A guest asks, everybody answers, and the host may end what others asked.
        Assert.Equal(HttpStatusCode.BadRequest, await cy.Status("do", new { Do = PartyDo.Poll, Text = "Who?", Options = new[] { "Rob" } }));
        Assert.Equal(HttpStatusCode.OK, await cy.Status("do", new { Do = PartyDo.Poll, Text = " Who gets <b>voted</b> off? ", Options = new[] { "Rob", "Amy", "rob" } }));
        var poll = Assert.Single((await Now()).Polls!);
        Assert.Equal((cys, "Rob|Amy"), (poll.By, string.Join('|', poll.Options)));
        Assert.Equal(HttpStatusCode.OK, await bens.Do(PartyDo.PollVote, poll.Id, at: 1));
        Assert.Equal(HttpStatusCode.OK, await cy.Do(PartyDo.PollVote, poll.Id, at: 0));
        Assert.Equal(HttpStatusCode.OK, await cy.Do(PartyDo.PollVote, poll.Id, at: -1));
        Assert.Equal([new PollVote(benId, 1)], (await Now()).Polls![0].Votes);
        Assert.Equal(HttpStatusCode.Forbidden, await bens.Do(PartyDo.PollRight, poll.Id, at: 1));

        using var stream = await bens.Get("/phone/api/live");
        await using var live = await stream.Content.ReadAsStreamAsync();
        var seen = (await bens.Hear(live, m => Is(m, "state"))).GetProperty("polls")[0];
        Assert.Equal(("Cy", 1, false, "You"), (seen.GetProperty("by").GetString(), seen.GetProperty("mine").GetInt32(), seen.GetProperty("may").GetBoolean(), seen.GetProperty("votes")[0].GetProperty("name").GetString()));
        await ann.Party(new(PartyDo.PollRight, poll.Id, At: 1));
        await bens.Hear(live, m => Is(m, "state") && m.GetProperty("polls")[0].GetProperty("right") is { ValueKind: JsonValueKind.Number } right && right.GetInt32() == 1);
        Assert.Equal(HttpStatusCode.Conflict, await cy.Do(PartyDo.PollVote, poll.Id, at: 0));

        // A guest who goes takes their thumbs along.
        await ann.Party(new(PartyDo.NoGuests));
        Assert.Equal([benId], (await Now()).Votes!.Select(v => v.Person));
    }
}
