using Xunit;
using System.Net;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Tests;

public class PartyNeedsTests : ServerTestsShared
{
    private static PartyNeed Plex => new("plex", "Ann's server") { Key = "machine-1" };

    [Fact]
    public async Task The_host_says_what_everybody_should_have_and_each_says_what_is_there()
    {
        using var ann = new ServerClient(_server.Address);
        await ann.Join("One", await _server.Setup());
        var a = (await ann.Add(new("Ann", "fox", 0))).Me!;
        using var ben = new ServerClient(_server.Address);
        await ben.Join("Two", (await ann.Invite()).Code);
        var b = (await ben.Add(new("Ben", "bear", 1))).Me!;
        using var cat = new ServerClient(_server.Address);
        await cat.Join("Three", (await ann.Invite()).Code);
        var c = (await cat.Add(new("Cat", "cat", 2))).Me!;

        Assert.True((await ann.State()).Prepares);
        // It starts a party, and takes nothing it doesn't know, nothing twice and no address in the place of a server.
        var party = (await ann.Party(new(PartyDo.Needs) { Needs = [Plex, new("netflix", "Netflix"), new("netflix", "Again"), new("bank", "Bank"), new("hulu", "Hulu") { Key = "x" }] })).Party!;
        Assert.Equal([Plex, new("netflix", "Netflix"), new("hulu", "Hulu")], party.Needs!);
        Assert.Null((await ann.Party(new(PartyDo.Needs) { Needs = [Plex with { Key = "../../x" }] })).Party!.Needs![0].Key);
        await ann.Party(new(PartyDo.Needs) { Needs = [Plex, new("netflix", "Netflix")] });

        await ann.Party(new(PartyDo.Invite, b));
        await ann.Party(new(PartyDo.Invite, c));
        await ben.Party(new(PartyDo.Join, party.Id));
        await cat.Party(new(PartyDo.Join, party.Id));
        Assert.Equal(HttpStatusCode.Forbidden, await Refused(ben.Party(new(PartyDo.Needs) { Needs = [] })));

        await ben.Party(new(PartyDo.Has) { Has = [new("plex", HasIs.Access) { Account = "ben_plex" }, new("netflix", HasIs.Ready) { Account = "not wanted" }] });
        PartyHas Of(ServerState s, string app) => s.Party!.Kits!.Find(k => k.Who == b)!.Has.Find(h => h.App == app)!;
        // Only the host and Ben get what he is called at Plex.
        Assert.Equal("ben_plex", Of(await ann.State(), "plex").Account);
        Assert.Equal("ben_plex", Of(await ben.State(), "plex").Account);
        Assert.Null(Of(await cat.State(), "plex").Account);
        Assert.Null(Of(await ann.State(), "netflix").Account);
        Assert.Equal(["plex"], HasIs.Lacking((await cat.State()).Party!, b).Select(n => n.App));

        Assert.Equal(HttpStatusCode.Forbidden, await Refused(cat.Party(new(PartyDo.Shared, b))));
        Assert.Equal([b], (await ann.Party(new(PartyDo.Shared, b))).Party!.Shared!);
        await ben.Party(new(PartyDo.Has) { Has = [new("plex", HasIs.Ready), new("netflix", HasIs.Ready)] });
        var now = (await ann.State()).Party!;
        Assert.Empty(now.Shared!);
        Assert.True(HasIs.Complete(now, b));

        // Whoever leaves takes it along.
        await ben.Party(new(PartyDo.Leave));
        Assert.DoesNotContain((await ann.State()).Party!.Kits!, k => k.Who == b);
        Assert.Equal(a, (await ann.State()).Party!.Host);
    }

    [Fact]
    public void One_line_says_how_it_stands()
    {
        Party With(params PartyKit[] kits) => new("p", "a", ["a", "b", "c"], [], [], null, true) { Needs = [Plex, new("netflix", "Netflix")], Kits = [.. kits] };
        PartyKit Kit(string who, string plex, string netflix) => new(who, [new("plex", plex), new("netflix", netflix)]);
        string Say(Party p) => HasIs.Summary(p, "a", w => w.ToUpperInvariant());
        Assert.Equal("", Say(With()));
        Assert.Equal("", Say(With(Kit("a", HasIs.Ready, HasIs.Ready), Kit("b", HasIs.Ready, HasIs.Ready))));
        Assert.Equal("You still need Plex and Netflix.", Say(With(Kit("a", HasIs.SignIn, HasIs.SignIn), Kit("b", HasIs.Access, HasIs.Ready))));
        Assert.Equal("B still needs Plex.", Say(With(Kit("a", HasIs.Ready, HasIs.Ready), Kit("b", HasIs.Access, HasIs.Ready))));
        Assert.Equal("B and C still need something.", Say(With(Kit("a", HasIs.Ready, HasIs.Ready), Kit("b", HasIs.Access, HasIs.Ready), Kit("c", HasIs.Ready, HasIs.SignIn))));
        Assert.Equal("Everyone has what they need.", Say(With(Kit("a", HasIs.Ready, HasIs.Ready), Kit("b", HasIs.Ready, HasIs.Ready), Kit("c", HasIs.Ready, HasIs.Ready))));
        Assert.DoesNotContain("Everyone", Say(With(Kit("a", HasIs.Ready, HasIs.Ready), Kit("b", HasIs.Ready, HasIs.Unsure), Kit("c", HasIs.Ready, HasIs.Ready))));
    }

    [Fact]
    public async Task A_server_is_shared_and_the_invitation_accepted()
    {
        using var plex = new FakePlex();
        using var http = PlexAccount.CreateHttpClient();
        PlexSharing owner = new(http, "one", "owner", plex.Url), guest = new(http, "two", FakePlex.Guest, plex.Url);
        var account = new PlexAccount(http, "two", plex.Url);

        var shelves = await owner.LibrariesAsync(plex.MachineId);
        Assert.Equal([501, 502, 504], shelves.Where(s => s.IsVideo).Select(s => s.Id));
        Assert.Empty(await owner.GuestsAsync(plex.MachineId));
        Assert.Empty(await guest.InvitationsAsync());
        Assert.Empty(await account.GetServersAsync(FakePlex.Guest));
        await Assert.ThrowsAsync<HttpRequestException>(() => guest.ShareAsync(plex.MachineId, "somebody", [501]));
        await Assert.ThrowsAsync<ArgumentException>(() => owner.ShareAsync(plex.MachineId, FakePlex.GuestName, [])); // Plex would share all of it.
        Assert.Null(plex.Shared);

        await owner.ShareAsync(plex.MachineId, FakePlex.GuestName, [501, 502]);
        var sent = JsonDocument.Parse(plex.Shared!).RootElement;
        Assert.Equal(FakePlex.GuestName, sent.GetProperty("shared_server").GetProperty("invited_email").GetString());
        Assert.Equal([501, 502], sent.GetProperty("shared_server").GetProperty("library_section_ids").EnumerateArray().Select(i => i.GetInt64()));
        Assert.Equal("0", sent.GetProperty("sharing_settings").GetProperty("allowSync").GetString());
        Assert.Equal([new PlexGuest(FakePlex.GuestName, false)], await owner.GuestsAsync(plex.MachineId));

        var call = PlexSharing.For(await guest.InvitationsAsync(), FakePlex.Name)!;
        Assert.Equal("Alex", call.From);
        await guest.AcceptAsync(call);
        Assert.Contains($"PUT /api/invites/requests/77?friend=1&home=0&server=1", plex.Requests);
        Assert.Equal([new PlexGuest(FakePlex.GuestName, true)], await owner.GuestsAsync(plex.MachineId));
        Assert.False((await account.GetServersAsync(FakePlex.Guest)).Single().Owned);
    }

    [Fact]
    public async Task An_invitation_to_a_home_is_never_accepted()
    {
        using var http = PlexAccount.CreateHttpClient();
        var call = new PlexInvitation("1", "Alex", true, true, ["S"]);
        Assert.Null(PlexSharing.For([call], "S"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PlexSharing(http, "one", "t", "http://127.0.0.1:1").AcceptAsync(call));
        await Assert.ThrowsAsync<ArgumentException>(() => new PlexSharing(http, "one", "t", "http://127.0.0.1:1").LibrariesAsync("../x"));
    }
}
