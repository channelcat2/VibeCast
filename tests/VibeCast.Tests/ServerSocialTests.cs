using System.Net;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Three people on a server, and what each may know of the others. What counts is what the server gives out.</summary>
public abstract class SocialTestsShared : ServerTestsShared
{
    protected static async Task No(Task asked) => Assert.Equal(HttpStatusCode.Forbidden, await Refused(asked));
    protected static readonly PartyItem Video = new("", "youtube", "dQw4w9WgXcQ", "A video", null, "");

    protected async Task<(ServerClient Ann, ServerClient Ben, ServerClient Cat, string A, string B, string C)> Three(Level cat = Level.Member)
    {
        var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        var (ben, b) = await Come(ann, "Ben", Level.Member);
        var (c, id) = await Come(ann, "Cat", cat);
        return (ann, ben, c, a, b, id);
    }
    protected static async Task Friends(ServerClient one, string a, ServerClient other, string b) { await one.Befriend(b); await other.Befriend(a); }
    protected static async Task<Person> Sees(ServerClient by, string whom) => (await by.State()).People.Single(p => p.Id == whom);

    protected static async Task Say(LiveSocket live, ServerClient by, string whom, Activity? what, Func<Person, bool> until)
    {
        await live.Send(new Live(Activity.Kind) { Data = what is null ? null : JsonSerializer.SerializeToElement(what, ServerClient.Json) });
        await Until(async () => until(await Sees(by, whom)));
    }
    protected static async Task Until(Func<Task<bool>> so)
    {
        for (var began = Environment.TickCount64; !await so(); await Task.Delay(20)) if (Environment.TickCount64 - began > 60_000) throw new TimeoutException("It never came to that.");
    }
}

public class ServerFriendTests : SocialTestsShared
{
    [Fact]
    public async Task Friends_agree_on_it_and_blocking_ends_it()
    {
        var (ann, ben, cat, a, b, c) = await Three();
        using var _ = ann; using var __ = ben; using var ___ = cat;
        Assert.Equal(new SocialPrefs(), (await ben.State()).Social);

        await ben.Befriend(c);
        Assert.Equal(Bond.Asked, (await Sees(ben, c)).Bond);
        Assert.Equal(Bond.Asks, (await Sees(cat, b)).Bond);
        Assert.Equal(Bond.None, (await Sees(ann, b)).Bond); // Nobody else hears of it.
        await cat.Unfriend(b); // No.
        Assert.Equal((Bond.None, Bond.None), ((await Sees(ben, c)).Bond, (await Sees(cat, b)).Bond));
        await Friends(ben, b, cat, c);
        Assert.Equal((Bond.Friend, Bond.Friend), ((await Sees(ben, c)).Bond, (await Sees(cat, b)).Bond));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(ben.Befriend(b)));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(ben.Befriend("nobody")));

        // It outlives a restart, and is gone with the person.
        await _server.Stop();
        await _server.Start();
        Assert.Equal(Bond.Friend, (await Sees(ben, c)).Bond);

        await ben.Say(new(c, "Hi"));
        await ben.Recommend(new([c], Video, " Look\n "));
        Assert.Equal(1, (await cat.State()).Recommended);
        await cat.Block(b, true);
        Assert.Equal(Bond.Blocked, (await Sees(cat, b)).Bond);
        var seen = await Sees(ben, c);
        Assert.Equal((Bond.None, false, true, true), (seen.Bond, seen.Online, seen.NoMessages, seen.NoInvites)); // Not that they are blocked.
        Assert.Equal(0, (await cat.State()).Recommended);
        await No(ben.Say(new(c, "Hi")));
        await No(cat.Say(new(b, "Hi")));
        await No(ben.Recommend(new([c], Video)));
        await No(ben.Befriend(c));
        await No(ben.Party(new(PartyDo.Invite, c)));
        Assert.Equal(HttpStatusCode.Conflict, await Refused(cat.Befriend(b)));
        // Nor does it help to be nobody for a moment.
        using (var wait = new CancellationTokenSource(60_000))
        using (new LiveSocket(await cat.Open(wait.Token)))
        {
            await Until(async () => (await Sees(ann, c)).Online);
            await ben.Use(null);
            Assert.False((await Sees(ben, c)).Online);
            await ben.Use(b);
        }
        await cat.Block(b, false);
        Assert.Equal(Bond.None, (await Sees(cat, b)).Bond);
        await ben.Say(new(c, "Hi"));

        await Friends(ben, b, cat, c);
        await ann.Remove(c);
        Assert.DoesNotContain(c, await File.ReadAllTextAsync(Path.Combine(_server.Data, "server.json")));
    }

    [Fact]
    public async Task Groups_can_go_without()
    {
        var (ann, ben, kid, a, b, k) = await Three(Level.Guest);
        using var _ = ann; using var __ = ben; using var ___ = kid;
        await Friends(ben, b, kid, k);
        await ben.SetSocial(new() { Messages = Audience.Friends });
        await kid.Say(new(b, "Hi"));

        // Without friends, those from before count for nothing, and nobody is told that somebody is one.
        await ann.Allow(Permissions.Guests, Permissions.Friends, false);
        Assert.Equal((Bond.None, Bond.None), ((await Sees(ben, k)).Bond, (await Sees(kid, b)).Bond));
        await No(kid.Say(new(b, "Hi")));
        await No(kid.Befriend(a));
        await No(ann.Befriend(k));
        await ann.Allow(Permissions.Guests, Permissions.Friends, true);
        Assert.Equal(Bond.Friend, (await Sees(ben, k)).Bond);

        // Without messages, none reach them either, also not from the owner. A party still has its own.
        await ann.Allow(Permissions.Guests, Permissions.Messages, false);
        await No(kid.Say(new(b, "Hi")));
        await No(ann.Say(new(k, "Hi")));
        await No(ann.Recommend(new([k], Video)));
        Assert.True((await Sees(ann, k)).NoMessages);
        await ann.Party(new(PartyDo.Invite, k));
        await kid.Party(new(PartyDo.Join, (await kid.State()).Calls!.Single().Party));
        await kid.Say(new(null, "Hello all"));

        await kid.SetSocial(new() { Activity = Audience.Everyone });
        using var live = new LiveSocket(await kid.Open());
        await Say(live, ann, k, new("Plex", "Dune", false), p => p.Doing == "Watching Dune on Plex");
        await ann.Allow(Permissions.Guests, Permissions.Activity, false);
        Assert.Null((await Sees(ann, k)).Doing);
    }

    [Fact]
    public async Task Recommendations_wait_until_somebody_takes_them_away()
    {
        var (ann, ben, cat, a, b, c) = await Three();
        using var _ = ann; using var __ = ben; using var ___ = cat;
        await cat.SetSocial(new() { Messages = Audience.Nobody });
        Assert.Equal([b], await ann.Recommend(new([b, b, c, a, "x"], Video, " Look\n "))); // Only those who take it.
        var show = new PartyItem("", "plex", "plex://show/5d9c086c46115600200aa2fe", "A series", "http://192.168.1.2/x", "");
        await cat.Recommend(new([b], show));
        await ann.Recommend(new([b], Video, "Again"));
        var all = await ben.Recommended();
        Assert.Equal([("Again", a, "A video"), (null, c, "A series")], all.Select(r => (r.Note, r.From, r.Item.Title)));
        Assert.Null(all[1].Item.Picture);
        foreach (var bad in new[] { Video with { Key = "x" }, Video with { App = "elsewhere" }, show with { Key = "https://example.com" }, Video with { Title = " " } })
            Assert.Equal(HttpStatusCode.BadRequest, await Refused(ann.Recommend(new([b], bad))));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(ann.Recommend(new([], Video))));

        // A picture of somebody's choice would tell them where the others are.
        await ann.Recommend(new([b], Video with { Picture = "https://example.com/who.png" }, "Again"));
        Assert.Equal("https://i.ytimg.com/vi/dQw4w9WgXcQ/hq720.jpg", (all = await ben.Recommended())[0].Item.Picture);

        await ann.Dismiss(all[0].Id); // It isn't theirs.
        Assert.Equal(2, (await ben.State()).Recommended);
        Assert.Equal([all[1].Id], (await ben.Dismiss(all[0].Id)).Select(r => r.Id));
        await _server.Stop();
        await _server.Start();
        Assert.Single(await ben.Recommended());
        await ann.Remove(c);
        Assert.Empty(await ben.Recommended());

        // Each brings up a note, so there is an end to it.
        var quick = 0;
        for (var i = 0; i < 40 && quick == 0; i++) try { await ann.Recommend(new([b], Video)); } catch (ServerRefused e) when ((int)e.Status == 429) { quick++; }
        Assert.Equal(1, quick);
    }
}

public class ServerPresenceTests : SocialTestsShared
{
    [Fact]
    public async Task What_somebody_watches_is_theirs_until_they_share_it()
    {
        var (ann, ben, cat, a, b, c) = await Three();
        using var _ = ann; using var __ = ben; using var ___ = cat;
        await Friends(ben, b, cat, c);
        using var live = new LiveSocket(await ben.Open());
        await Until(async () => (await Sees(ann, b)).Online);
        var dune = new Activity("Plex", "Dune", false);
        await live.Send(new Live(Activity.Kind) { Data = JsonSerializer.SerializeToElement(dune, ServerClient.Json) });
        await live.Send(new Live("ping") { Text = "1" });
        while ((await live.Receive())?.Kind != "pong") { } // What came before it was heard.
        Assert.Null((await Sees(cat, b)).Doing);
        Assert.Null((await Sees(ann, b)).Doing);
        // What was said before it was shared was not kept.
        await ben.SetSocial(new() { Activity = Audience.Friends });
        Assert.Null((await Sees(cat, b)).Doing);

        await Say(live, cat, b, dune, p => p.Doing == "Watching Dune on Plex");
        Assert.Null((await Sees(ann, b)).Doing); // Not a friend, and being the owner changes nothing.
        await ben.SetSocial(new() { Activity = Audience.Everyone, Titles = false });
        Assert.Equal(("Watching Plex", "Watching Plex"), ((await Sees(cat, b)).Doing, (await Sees(ann, b)).Doing));
        await Say(live, cat, b, new("Retro games", "A game", true), p => p.Doing == "Playing Retro games");
        await ben.SetSocial(new() { Activity = Audience.Everyone, Presence = Presence.Busy });
        Assert.True((await Sees(cat, b)).Busy);

        // Hidden from everybody, and nowhere else either.
        await ben.SetSocial(new() { Activity = Audience.Everyone, Presence = Presence.Hidden });
        foreach (var by in new[] { ann, cat })
        {
            var p = await Sees(by, b);
            Assert.Equal((false, null, false), (p.Online, p.Doing, p.Busy));
        }
        Assert.True((await Sees(ben, b)).Online);
        Assert.False((await ann.Admin()).Devices.Single(d => d.People.Contains(b)).Online);
        // Those in a party with them have to know, and nobody else.
        await ann.Party(new(PartyDo.Invite, b));
        await ben.Party(new(PartyDo.Join, (await ben.State()).Calls!.Single().Party));
        Assert.True((await Sees(ann, b)).Online);
        Assert.False((await Sees(cat, b)).Online);
        Assert.True((await ann.Admin()).Devices.Single(d => d.People.Contains(b)).Online);

        // A choice that this version doesn't know shares nothing.
        await ben.Send<ServerState>(HttpMethod.Put, "v1/social", new { activity = 9, presence = 9, join = -1 });
        Assert.Equal(new SocialPrefs { Presence = Presence.Hidden }, (await ben.State()).Social);
    }

    [Fact]
    public async Task Parties_are_open_to_whom_their_host_lets_in()
    {
        var (ann, ben, cat, a, b, c) = await Three();
        using var _ = ann; using var __ = ben; using var ___ = cat;
        using var ears = new LiveSocket(await ann.Open());
        await ann.Party(new(PartyDo.Play, Item: Video));
        // That somebody is in a party is nobody's business either.
        Assert.Equal(Entry.None, (await Sees(ben, a)).Entry);
        await No(ben.Party(new(PartyDo.Enter, a)));
        await No(ben.Party(new(PartyDo.Wish, a)));

        await ann.SetSocial(new() { Activity = Audience.Everyone });
        Assert.Equal(Entry.Ask, (await Sees(ben, a)).Entry);
        await No(ben.Party(new(PartyDo.Enter, a)));
        // Whoever asks can be let in, also when they take no invitations otherwise.
        await ben.SetSocial(new() { Invites = Audience.Nobody });
        Assert.True((await Sees(ann, b)).NoInvites);
        await No(ann.Party(new(PartyDo.Invite, b)));
        await ben.Party(new(PartyDo.Wish, a));
        Live? heard;
        do heard = await ears.Receive(); while (heard!.Kind != JoinWish.Kind);
        Assert.Equal(new JoinWish(b), heard.Data!.Value.Deserialize<JoinWish>(ServerClient.Json));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Refused(ben.Party(new(PartyDo.Wish, a))));
        await ann.Party(new(PartyDo.Invite, b));
        await ben.Party(new(PartyDo.Join, (await ben.State()).Calls!.Single().Party));

        // Open for friends.
        await ann.SetSocial(new() { Join = Audience.Friends });
        Assert.Equal(Entry.None, (await Sees(cat, a)).Entry);
        await Friends(ann, a, cat, c);
        Assert.Equal(Entry.Open, (await Sees(cat, a)).Entry);
        await cat.Party(new(PartyDo.Enter, a));
        Assert.Equal(3, (await cat.State()).Party!.Members.Count);
        Assert.Equal(Entry.None, (await Sees(cat, a)).Entry); // They are in it.
        // Who was put out stays out, until they are invited.
        await ann.Party(new(PartyDo.Remove, c));
        await No(cat.Party(new(PartyDo.Enter, a)));
        await No(ben.Party(new(PartyDo.Invite, c)));
        await ann.Party(new(PartyDo.Invite, c));
        await cat.Party(new(PartyDo.Enter, a));

        // In one party with somebody they blocked, they hear nothing from them.
        await cat.Block(b, true);
        await ben.Say(new(null, "Boo"));
        Assert.Empty(await cat.Messages(null));
        Assert.Single(await ann.Messages(null));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(ben.Party(new(PartyDo.Enter, "nobody"))));
    }
}
