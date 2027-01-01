using System.Net;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What the owner shares of Plex and the downloader: who gets it, and that it is taken back from whoever may no longer have it.</summary>
public class ServerConnectTests : ServerTestsShared
{
    private static readonly PlexOffer Offer = new(true, "machine1", "Alex's server", "alex", [501, 502]);
    private static readonly WorkAsk All = new(["machine1"], true);
    private static readonly DownloadPass Secret = new("very-secret-pass", new string('A', 64), ["192.168.1.9:30052"]);

    private async Task<ServerClient> Owner()
    {
        var c = new ServerClient(_server.Address);
        await c.Join("One", await _server.Setup());
        await c.Add(new("Ann", "fox", 0));
        return c;
    }
    private static async Task No(Task asked) => Assert.Equal(HttpStatusCode.Forbidden, await Refused(asked));
    private static async Task<string?> Is(ServerClient c, string kind) => (await c.State()).Connect!.Of(kind)?.Is;
    private static async Task<ConnectJob> Job(ServerClient owner, bool give, string kind = Connects.Plex)
    {
        var job = Assert.Single(await owner.Work(All));
        Assert.Equal((give, kind), (job.Give, job.Kind));
        return job;
    }
    private static async Task Give(ServerClient owner)
    {
        var job = await Job(owner, true);
        Assert.True((await owner.Worked(job.Id, new(ConnectDone.Making))).On);
        Assert.True((await owner.Worked(job.Id, new(ConnectDone.Done))).On);
    }
    /// <summary>An owner who shares Plex with members, and a member who has it.</summary>
    private async Task<(ServerClient Owner, ServerClient Mia, string Id)> Shared()
    {
        var owner = await Owner();
        await owner.SharePlex(Offer);
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        var (mia, id) = await Come(owner, "Mia", Level.Member);
        await mia.AskPlex("mia_plex");
        await Give(owner);
        Assert.Equal(Connects.Given, await Is(mia, Connects.Plex));
        return (owner, mia, id);
    }

    [Fact]
    public async Task Nothing_is_shared_until_the_owner_says_so_and_only_the_owner_can()
    {
        using var owner = await Owner();
        var (mia, miaId) = await Come(owner, "Mia", Level.Member);
        var (abe, _) = await Come(owner, "Abe", Level.Admin);
        using var _1 = mia; using var _2 = abe;
        Assert.Empty((await mia.State()).Connect!.Mine);
        Assert.Empty((await abe.State()).Connect!.Mine);
        await No(mia.AskPlex("mia_plex"));
        await No(mia.AskDownloads());

        // Not even an admin turns it on, gives it to a group, sees who has it or takes the work.
        foreach (var c in new[] { mia, abe })
        {
            await No(c.SharePlex(Offer));
            await No(c.ShareDownloads(true));
            await No(c.Allow(Permissions.Members, Permissions.Plex, true));
            await No(c.Allow(Permissions.Members, Permissions.Downloads, true));
            await No(c.Connected());
            await No(c.LetHave(miaId, Connects.Plex, true));
            await No(c.Work(All));
            await No(c.Worked("x", new(ConnectDone.Done)));
        }

        // On, but for no group yet.
        await owner.SharePlex(Offer);
        await owner.ShareDownloads(true);
        Assert.Empty((await mia.State()).Connect!.Mine);
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        var line = Assert.Single((await mia.State()).Connect!.Mine);
        Assert.Equal((Connects.Plex, Connects.Offered, "Alex's server", "machine1", "alex"), (line.Kind, line.Is, line.Name, line.Key, line.From));
        await No(mia.AskDownloads());
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.SharePlex(Offer with { Libraries = [] })));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(mia.AskPlex("a\nb")));
        // The owner has their own Plex, and can have the downloader on another PC.
        Assert.Equal(Connects.Downloads, Assert.Single((await owner.State()).Connect!.Mine).Kind);
    }

    [Fact]
    public async Task Each_way_of_losing_it_takes_it_back()
    {
        var (owner, mia, id) = await Shared();
        using var _ = owner; using var __ = mia;
        Assert.Equal(0, (await owner.State()).Connect!.Work);
        Assert.Equal(0, (await mia.State()).Connect!.Work);

        async Task Lost(Func<Task> how, Func<Task> back)
        {
            await how();
            Assert.Equal(1, (await owner.State()).Connect!.Work);
            var job = await Job(owner, false);
            Assert.Equal(("mia_plex", "machine1"), (job.Account, job.Key));
            Assert.True((await owner.Worked(job.Id, new(ConnectDone.Done))).On);
            Assert.Equal(0, (await owner.State()).Connect!.Work);
            await back();
            await Give(owner); // By itself: they asked for it once.
            Assert.Equal(Connects.Given, await Is(mia, Connects.Plex));
        }
        await Lost(() => owner.Allow(Permissions.Members, Permissions.Plex, false), () => owner.Allow(Permissions.Members, Permissions.Plex, true));
        await Lost(() => owner.Allow(Permissions.Members, Permissions.Use, false), () => owner.Allow(Permissions.Members, Permissions.Use, true));
        await Lost(() => owner.SetLevel(id, Level.Guest), () => owner.SetLevel(id, Level.Member));
        await Lost(() => owner.Block(id, true), () => owner.Block(id, false));
        await Lost(() => owner.LetHave(id, Connects.Plex, false), () => owner.LetHave(id, Connects.Plex, true));
        await Lost(() => owner.SharePlex(Offer with { On = false }), () => owner.SharePlex(Offer));

        // Also when the server starts again before anybody did it, and when the person is gone.
        await owner.Remove(id);
        await _server.Stop();
        await _server.Start();
        var left = await Job(owner, false);
        Assert.Equal(("mia_plex", "Mia"), (left.Account, left.Name));
        await owner.Worked(left.Id, new(ConnectDone.Done));
        Assert.Empty((await owner.Connected()).People);
    }

    [Fact]
    public async Task What_somebody_had_before_is_never_changed_or_taken()
    {
        using var owner = await Owner();
        await owner.SharePlex(Offer);
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        var (mia, id) = await Come(owner, "Mia", Level.Member);
        using var _ = mia;
        await mia.AskPlex("mia_plex");
        var job = await Job(owner, true);
        Assert.False(job.Ours);
        await owner.Worked(job.Id, new(ConnectDone.Before));
        Assert.Equal(Connects.Given, await Is(mia, Connects.Plex));
        Assert.True(Assert.Single((await owner.Connected()).People).Before);
        await owner.SharePlex(Offer with { Libraries = [501] });
        Assert.Empty(await owner.Work(All));
        await owner.Allow(Permissions.Members, Permissions.Plex, false);
        Assert.Empty(await owner.Work(All));
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        await owner.Worked((await Job(owner, true)).Id, new(ConnectDone.Before));
        // Another Plex server of the owner is another question.
        await owner.SharePlex(Offer with { Key = "machine2" });
        job = Assert.Single(await owner.Work(new(["machine2"], false)));
        Assert.Equal((true, false, "machine2"), (job.Give, job.Ours, job.Key));
        await owner.Worked(job.Id, new(ConnectDone.Before));
        await owner.Remove(id);
        Assert.Empty(await owner.Work(All));
    }

    [Fact]
    public async Task Changes_while_it_is_being_given_are_not_lost()
    {
        using var owner = await Owner();
        await owner.SharePlex(Offer);
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        var (mia, _) = await Come(owner, "Mia", Level.Member);
        using var _1 = mia;
        await mia.AskPlex("mia_plex");

        // No longer wanted before it began, and after it began.
        var job = await Job(owner, true);
        Assert.Empty(await owner.Work(All)); // Only one VibeCast does it.
        await owner.Allow(Permissions.Members, Permissions.Plex, false);
        Assert.False((await owner.Worked(job.Id, new(ConnectDone.Making))).On);
        await owner.Worked(job.Id, new(ConnectDone.Failed) { Nothing = true });
        Assert.Empty(await owner.Work(All));
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        await mia.AskPlex("mia_plex");
        job = await Job(owner, true);
        await owner.Worked(job.Id, new(ConnectDone.Making));
        await owner.Allow(Permissions.Members, Permissions.Plex, false);
        Assert.False((await owner.Worked(job.Id, new(ConnectDone.Done))).On);
        await owner.Worked((await Job(owner, false)).Id, new(ConnectDone.Done));
        await owner.Allow(Permissions.Members, Permissions.Plex, true);

        // Other libraries meanwhile: it is changed once more, as one of ours.
        job = await Job(owner, true);
        await owner.Worked(job.Id, new(ConnectDone.Making));
        await owner.SharePlex(Offer with { Libraries = [501] });
        await owner.Worked(job.Id, new(ConnectDone.Done));
        job = await Job(owner, true);
        Assert.True(job.Ours);
        Assert.Equal([501], job.Libraries!);
        await owner.Worked(job.Id, new(ConnectDone.Done));

        // Another account at Plex: the old one loses it.
        await mia.AskPlex("mia_new");
        var jobs = await owner.Work(All);
        Assert.Equal([(false, "mia_plex"), (true, "mia_new")], jobs.Select(j => (j.Give, j.Account!)).Order());
        // A VibeCast that can do neither gets nothing.
        Assert.Empty(await owner.Work(new(["another"], false)));
    }

    [Fact]
    public async Task An_account_of_two_people_stays_while_one_of_them_may_have_it()
    {
        var (owner, mia, id) = await Shared();
        using var _ = owner; using var __ = mia;
        var (ben, _1) = await Come(owner, "Ben", Level.Member);
        using var _2 = ben;
        await ben.AskPlex("MIA_plex");
        await owner.Remove(id);
        // Nothing is taken. At most it is looked at once more, as one of ours.
        foreach (var job in await owner.Work(All)) { Assert.True(job is { Give: true, Ours: true }); await owner.Worked(job.Id, new(ConnectDone.Done)); }
        await owner.Allow(Permissions.Members, Permissions.Plex, false);
        await Job(owner, false);
    }

    [Fact]
    public async Task A_pass_is_for_one_device_and_taken_once()
    {
        using var owner = await Owner();
        await owner.ShareDownloads(true);
        await owner.Allow(Permissions.Guests, Permissions.Downloads, true);
        var (gus, gusId) = await Come(owner, "Gus", Level.Guest);
        var (eve, _) = await Come(owner, "Eve", Level.Guest);
        using var _1 = gus; using var _2 = eve;
        await gus.AskDownloads();
        Assert.Empty(await owner.Work(All)); // Made only while they are there to take it.
        using var line = new LiveSocket(await gus.Open());
        await line.Receive();
        var job = await Job(owner, true, Connects.Downloads);
        Assert.Equal((gusId, (await gus.State()).Device), (job.Person, job.Device));
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Secret });
        Assert.Equal(Connects.Pass, await Is(gus, Connects.Downloads));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(eve.TakePass()));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(owner.TakePass()));
        // Nobody reads it anywhere else, and it is in no file.
        foreach (var said in new[] { await gus.Send<System.Text.Json.JsonElement>(HttpMethod.Get, "v1/state"), await owner.Send<System.Text.Json.JsonElement>(HttpMethod.Get, "v1/connect"), await eve.Send<System.Text.Json.JsonElement>(HttpMethod.Get, "v1/state") })
            Assert.DoesNotContain(Secret.Pass, said.ToString());
        foreach (var file in Directory.GetFiles(_server.Data, "*.json")) Assert.DoesNotContain(Secret.Pass, File.ReadAllText(file));
        Assert.DoesNotContain(Secret.Pass, $"{Secret} {new ConnectDone(ConnectDone.Done) { Pass = Secret }}");
        Assert.Equal(Secret.Pass, (await gus.TakePass()).Pass);
        Assert.Equal(HttpStatusCode.NotFound, await Refused(gus.TakePass()));
        Assert.Equal(Connects.Given, await Is(gus, Connects.Downloads));

        // A device that is disconnected loses it, and so does one whose person is gone.
        await owner.Disconnect(job.Device!);
        var back = await Job(owner, false, Connects.Downloads);
        Assert.Equal((gusId, job.Device), (back.Person, back.Device));
    }
}
