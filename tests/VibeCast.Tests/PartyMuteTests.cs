using System.Net;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What the people in a party do to each other, and how the host makes somebody quiet.</summary>
public class PartyMuteTests : ServerTestsShared
{
    private static Live Touch(string to, string what) => new(Poke.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new Poke("", to, what), ServerClient.Json) };

    [Fact]
    public async Task Whoever_the_host_muted_reaches_nobody()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        var (ben, b) = await Come(ann, "Ben", Level.Member);
        var (cat, c) = await Come(ann, "Cat", Level.Member);
        using var _ = ben; using var __ = cat;
        await ann.Party(new(PartyDo.Invite, b));
        await ben.Party(new(PartyDo.Join, (await ben.State()).Calls!.Single().Party));
        using var wait = new CancellationTokenSource(60_000);
        using var one = new LiveSocket(await ann.Open(wait.Token));
        using var two = new LiveSocket(await ben.Open(wait.Token));
        async Task<Live> Next(LiveSocket at) { while (await at.Receive(wait.Token) is { } m) if (m.Kind is Shot.Kind or Reaction.Kind or Shot.Aiming or Poke.Kind or "message") return m; throw new IOException("It ended."); }
        static Poke Said(Live m) => Poke.Read(m.Data!.Value)!;

        // Both see it, and it is the one who sent it, whatever they say. Not oneself, nor somebody who isn't in the party.
        await two.Send(Touch(c, Pokes.Slap), wait.Token);
        await two.Send(Touch(b, Pokes.Slap), wait.Token);
        await two.Send(new(Poke.Kind), wait.Token);
        await two.Send(Touch(a, Pokes.Slap), wait.Token);
        foreach (var at in new[] { one, two }) Assert.Equal(new Poke(b, a, Pokes.Slap), Said(await Next(at)));

        // Only the host mutes, and never themself.
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Mute, a, On: true))));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(ann.Party(new(PartyDo.Mute, a, On: true))));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(ann.Party(new(PartyDo.Mute, c, On: true))));
        Assert.Equal([b], (await ann.Party(new(PartyDo.Mute, b, On: true))).Party!.Muted!);
        Assert.Equal([b], (await ben.State()).Party!.Muted!);

        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Say(new(null, "Hello"))));
        var shot = System.Text.Json.JsonSerializer.SerializeToElement(new Shot("", 0.5, 0.5), ServerClient.Json);
        foreach (var m in new[] { new(Reaction.Kind) { Text = Reaction.All[0] }, new(Reaction.Kind) { Text = Reaction.Gun }, new(Shot.Kind) { Data = shot }, new(Shot.Aiming) { Data = shot }, Touch(a, Pokes.Hug) }) await two.Send(m, wait.Token);
        // What the others do still reaches them.
        await two.Send(new("ping") { Text = "all of that was read" }, wait.Token);
        while ((await two.Receive(wait.Token))!.Kind != "pong") { }
        await one.Send(Touch(b, Pokes.Pie), wait.Token);
        foreach (var at in new[] { one, two }) Assert.Equal(new Poke(a, b, Pokes.Pie), Said(await Next(at)));

        // A popcorn fight is quick, but no flood.
        for (var i = 0; i < 100; i++) await one.Send(Touch(b, Pokes.Popcorn), wait.Token);
        await one.Send(new(Reaction.Kind) { Text = Reaction.All[0] }, wait.Token);
        var thrown = 0;
        while ((await Next(two)).Kind != Reaction.Kind) thrown++;
        Assert.InRange(thrown, Poke.MostThrown - 1, 60); // The pie was one of them.
        while ((await Next(one)).Kind != Reaction.Kind) { }

        // Going out and in again changes nothing.
        await ben.Party(new(PartyDo.Leave));
        Assert.Empty((await ann.State()).Party!.Muted!);
        await ann.Party(new(PartyDo.Invite, b));
        await ben.Party(new(PartyDo.Join, (await ben.State()).Calls!.Single().Party));
        Assert.Equal([b], (await ann.State()).Party!.Muted!);
        await ann.Party(new(PartyDo.Mute, b));
        await ben.Say(new(null, "Back"));
        Assert.Equal("message", (await Next(one)).Kind);

        // Whoever becomes the host can speak.
        await ann.Party(new(PartyDo.Mute, b, On: true));
        Assert.Empty((await ann.Party(new(PartyDo.Host, b))).Party!.Muted!);
    }

    [Fact]
    public void The_host_leaving_and_a_restart()
    {
        var data = Directory.CreateTempSubdirectory("vibecast-mute").FullName;
        try
        {
            var parties = new Parties(data);
            (int, string)? Do(string who, PartyAsk ask) => parties.Do(who, ask, _ => true, true);
            Do("a", new(PartyDo.Invite, "b")); Do("a", new(PartyDo.Invite, "c"));
            var id = parties.For("a").Mine!.Id;
            Do("b", new(PartyDo.Join, id)); Do("c", new(PartyDo.Join, id));
            Do("a", new(PartyDo.Mute, "b", On: true)); Do("a", new(PartyDo.Mute, "c", On: true));
            parties.Save();
            parties = new Parties(data);
            Assert.Equal(["b", "c"], parties.For("a").Mine!.Muted!);
            Assert.True(parties.Muted("b") && !parties.Muted("a") && !parties.Reaches("b", "a") && parties.Reaches("a", "b"));
            Do("a", new(PartyDo.Leave));
            Assert.Equal(["c"], parties.For("b").Mine!.Muted!);
        }
        finally { Directory.Delete(data, true); }
    }

    [Fact]
    public void Every_kind_can_be_told()
    {
        Assert.Equal(Pokes.All.Count, Pokes.All.Select(p => p.Id).Distinct().Count());
        Assert.All(Pokes.All, p => Assert.True(p.Hits < p.Seconds && p.Id.Length <= 20 && p.Name.Length > 0));
        Assert.Null(Poke.Read(System.Text.Json.JsonSerializer.SerializeToElement(new { From = "a", What = "slap" }, ServerClient.Json)));
    }
}
