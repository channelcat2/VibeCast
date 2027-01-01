using System.Net;
using VibeCast.Core;
using VibeCast.Server;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What the owner shares of Plex and plugins: who gets it, and that it is taken back from whoever may no longer have it.</summary>
public class ServerConnectTests : ServerTestsShared
{
    private static readonly PlexOffer Offer = new(true, "machine1", "Alex's server", "alex", [501, 502]);
    private static readonly WorkAsk All = new(["machine1"], [Queue]);
    private const string Queue = "jukebox.queue", Secret = "very-secret-pass";
    private static readonly AccessShare Jukebox = new(true, "Jukebox", "Add songs to your jukebox.", "Add songs to the jukebox.");
    private static readonly string Key = Seals.New().Key;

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
        await No(mia.AskAccess(Queue, Key));

        // Not even an admin turns it on, gives it to a group, sees who has it or takes the work.
        foreach (var c in new[] { mia, abe })
        {
            await No(c.SharePlex(Offer));
            await No(c.ShareAccess(Queue, Jukebox));
            await No(c.Allow(Permissions.Members, Permissions.Plex, true));
            await No(c.Allow(Permissions.Members, Connects.Permission(Queue), true));
            await No(c.Connected());
            await No(c.LetHave(miaId, Connects.Plex, true));
            await No(c.Work(All));
            await No(c.Worked("x", new(ConnectDone.Done)));
        }

        // On, but for no group yet.
        await owner.SharePlex(Offer);
        await owner.ShareAccess(Queue, Jukebox);
        Assert.Empty((await mia.State()).Connect!.Mine);
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        var line = Assert.Single((await mia.State()).Connect!.Mine);
        Assert.Equal((Connects.Plex, Connects.Offered, "Alex's server", "machine1", "alex"), (line.Kind, line.Is, line.Name, line.Key, line.From));
        await No(mia.AskAccess(Queue, Key));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.SharePlex(Offer with { Libraries = [] })));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(mia.AskPlex("a\nb")));
        // The owner has their own Plex, and can have the plugin connected on another PC.
        Assert.Equal(Queue, Assert.Single((await owner.State()).Connect!.Mine).Kind);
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
        job = Assert.Single(await owner.Work(new(["machine2"], [])));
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
        Assert.Empty(await owner.Work(new(["another"], [])));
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
        await owner.ShareAccess(Queue, Jukebox);
        await owner.Allow(Permissions.Guests, Connects.Permission(Queue), true);
        var (gus, gusId) = await Come(owner, "Gus", Level.Guest);
        var (eve, _) = await Come(owner, "Eve", Level.Guest);
        using var _1 = gus; using var _2 = eve;
        var (mine, key) = Seals.New();
        await gus.AskAccess(Queue, key);
        Assert.Empty(await owner.Work(All)); // Made only while they are there to take it.
        using var line = new LiveSocket(await gus.Open());
        await line.Receive();
        var job = await Job(owner, true, Queue);
        Assert.Equal((gusId, (await gus.State()).Device), (job.Person, job.Device));
        Assert.Equal(key, job.Seal);
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, Secret, Queue) });
        var line_ = (await gus.State()).Connect!.Of(Queue)!;
        Assert.Equal((Jukebox.Name, Jukebox.Ask), (line_.Name, line_.Ask));
        Assert.Equal(Connects.Pass, await Is(gus, Queue));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(eve.TakePass(Queue)));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(owner.TakePass(Queue)));
        // Nobody reads it anywhere else, and it is in no file.
        foreach (var said in new[] { await gus.Send<System.Text.Json.JsonElement>(HttpMethod.Get, "v1/state"), await owner.Send<System.Text.Json.JsonElement>(HttpMethod.Get, "v1/connect"), await eve.Send<System.Text.Json.JsonElement>(HttpMethod.Get, "v1/state") })
            Assert.DoesNotContain(Secret, said.ToString());
        foreach (var file in Directory.GetFiles(_server.Data, "*.json")) Assert.DoesNotContain(Secret, File.ReadAllText(file));
        Assert.Equal(Secret, Seals.Open(mine, await gus.TakePass(Queue), Queue));
        Assert.Equal(HttpStatusCode.NotFound, await Refused(gus.TakePass(Queue)));
        Assert.Equal(Connects.Given, await Is(gus, Queue));

        // A device that is disconnected loses it, and so does one whose person is gone.
        await owner.Disconnect(job.Device!);
        var back = await Job(owner, false, Queue);
        Assert.Equal((gusId, job.Device), (back.Person, back.Device));
    }

    [Fact]
    public async Task Asking_again_makes_what_was_on_its_way_worthless()
    {
        using var owner = await Owner();
        await owner.ShareAccess(Queue, Jukebox);
        await owner.Allow(Permissions.Members, Connects.Permission(Queue), true);
        var (mia, _) = await Come(owner, "Mia", Level.Member);
        using var _1 = mia;
        using var line = new LiveSocket(await mia.Open());
        await line.Receive();
        await mia.AskAccess(Queue, Seals.New().Key);
        var job = await Job(owner, true, Queue);
        await owner.Worked(job.Id, new(ConnectDone.Making));
        var (mine, key) = Seals.New(); // VibeCast was closed meanwhile, and its key is gone.
        await mia.AskAccess(Queue, key);
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, "old", Queue) });
        Assert.Equal(Connects.Waits, await Is(mia, Queue));
        job = await Job(owner, true, Queue);
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, "new", Queue) });
        Assert.Equal("new", Seals.Open(mine, await mia.TakePass(Queue), Queue));
    }

    [Fact]
    public async Task Offers_of_plugins_are_checked_and_only_the_owners()
    {
        using var owner = await Owner();
        foreach (var bad in new[] { "jukebox", "a.b.c", "Jukebox.queue", ".queue", "plex" }.Where(k => k != Connects.Plex)) Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.ShareAccess(bad, Jukebox)));
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(owner.ShareAccess(Queue, Jukebox with { Name = "" })));
        for (var i = 0; i < Connects.MostOffers; i++) await owner.ShareAccess($"many.n{i}", Jukebox);
        Assert.Equal(HttpStatusCode.Conflict, await Refused(owner.ShareAccess(Queue, Jukebox)));
        await owner.ShareAccess("many.n0", Jukebox with { On = false });
        Assert.Contains((await owner.ShareAccess(Queue, Jukebox)).Offers, o => o.Kind == Queue);
        await owner.Allow(Permissions.Members, Connects.Permission(Queue), true);
        var (mia, _) = await Come(owner, "Mia", Level.Member);
        using var _1 = mia;
        Assert.Equal(HttpStatusCode.BadRequest, await Refused(mia.AskAccess(Queue, "not a key")));
        Assert.Equal(Queue, Assert.Single((await mia.State()).Connect!.Mine).Kind);
    }

    [Fact]
    public async Task It_goes_on_after_the_server_starts_again_in_the_middle()
    {
        using var owner = await Owner();
        await owner.SharePlex(Offer);
        await owner.ShareAccess(Queue, Jukebox);
        await owner.Allow(Permissions.Members, Permissions.Plex, true);
        await owner.Allow(Permissions.Members, Connects.Permission(Queue), true);
        var (mia, _) = await Come(owner, "Mia", Level.Member);
        using var _1 = mia;
        async Task Again() { await _server.Stop(); await _server.Start(); }

        // Asked for, and nobody was there to give it.
        await mia.AskPlex("mia_plex");
        await Again();
        var job = await Job(owner, true);
        // Before it began: the answer of the old job counts for nothing, and the next one does it.
        await Again();
        Assert.False((await owner.Worked(job.Id, new(ConnectDone.Making))).On);
        job = await Job(owner, true);
        Assert.False(job.Ours);
        Assert.True((await owner.Worked(job.Id, new(ConnectDone.Making))).On);
        // While it is given: it may be there by now, so it is ours, and is looked at once more.
        await Again();
        await owner.Worked(job.Id, new(ConnectDone.Done));
        job = await Job(owner, true);
        Assert.True(job.Ours);
        await owner.Worked(job.Id, new(ConnectDone.Done));
        Assert.Equal(Connects.Given, await Is(mia, Connects.Plex));

        // A credential that nobody fetched is gone, and asking again makes another one.
        var (mine, key) = Seals.New();
        await mia.AskAccess(Queue, key);
        using (var line = new LiveSocket(await mia.Open())) { await line.Receive(); job = await Job(owner, true, Queue); }
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, Secret, Queue) });
        await Again();
        Assert.Equal(HttpStatusCode.NotFound, await Refused(mia.TakePass(Queue)));
        Assert.Equal(Connects.Given, await Is(mia, Queue)); // The app has nothing of it, so it asks again.
        await mia.AskAccess(Queue, key);
        using (var line = new LiveSocket(await mia.Open())) { await line.Receive(); job = await Job(owner, true, Queue); }
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, Secret, Queue) });
        Assert.Equal(Secret, Seals.Open(mine, await mia.TakePass(Queue), Queue));
    }

    [Fact]
    public async Task Nobody_gets_around_what_the_owner_decided()
    {
        var (owner, mia, id) = await Shared();
        using var _ = owner; using var __ = mia;
        await owner.ShareAccess(Queue, Jukebox);
        await owner.Allow(Permissions.Members, Connects.Permission(Queue), true);
        var (abe, _1) = await Come(owner, "Abe", Level.Admin);
        using var _2 = abe;
        // An admin sets a group back: what only the owner decides stays as it was.
        await abe.Allow(Permissions.Members, Permissions.Invite, true);
        await abe.ResetGroup(Permissions.Members);
        var may = (await owner.Admin()).Groups!.Single(g => g.Id == Permissions.Members).May;
        Assert.Contains(Permissions.Plex, may);
        Assert.Contains(Connects.Permission(Queue), may);
        Assert.Empty(await owner.Work(All));

        // A credential that is ready is worth nothing once they are blocked, also right after.
        var (mine, key) = Seals.New();
        await mia.AskAccess(Queue, key);
        using var line = new LiveSocket(await mia.Open());
        await line.Receive();
        var job = await Job(owner, true, Queue);
        await owner.Worked(job.Id, new(ConnectDone.Done) { Pass = Seals.Close(job.Seal!, Secret, Queue) });
        await owner.Block(id, true);
        Assert.Equal(HttpStatusCode.NotFound, await Refused(mia.TakePass(Queue)));
        await No(mia.AskPlex("mia_plex"));
        await No(mia.AskAccess(Queue, key));
        Assert.Empty((await mia.State()).Connect!.Mine);
        Assert.Equal([(false, Connects.Plex), (false, Queue)], (await owner.Work(All)).Select(j => (j.Give, j.Kind)).OrderBy(j => j.Kind == Queue));
        mine.Dispose();

        await owner.ResetGroup(Permissions.Members);
        Assert.DoesNotContain(Permissions.Plex, (await owner.Admin()).Groups!.Single(g => g.Id == Permissions.Members).May);
    }

    [Fact]
    public void A_credential_lasts_four_minutes_and_work_that_nobody_ends_is_given_out_again()
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-connect").FullName;
        try
        {
            var (store, now) = (new Store(folder), 0L);
            string Device(string name, Level level) => store.Of(store.Admit(name, level)!)!.Id;
            var (one, two) = (Device("One", Level.Owner), Device("Two", Level.Member));
            store.Add(one, new Profile("Ana", "cat", 1));
            store.Add(two, new Profile("Bo", "fox", 2));
            var all = new Connections(folder, store, _ => true, () => now);
            store.Offered = () => all.Offered;
            Assert.Null(all.Share(Queue, Jukebox));
            Assert.Null(store.Allow(Permissions.Members, Connects.Permission(Queue), true));
            Assert.Null(all.Ask(two, Queue, null, Key));
            var job = Assert.Single(all.Work(one, All));
            Assert.Empty(all.Work(one, All));
            now += 91_000; // The owner's VibeCast was closed in the middle of it.
            job = Assert.Single(all.Work(one, All));
            Assert.False(all.Worked(two, job.Id, new(ConnectDone.Done) { Pass = Seals.Close(Key, Secret, Queue) })); // Only from the VibeCast that took it.
            Assert.True(all.Worked(one, job.Id, new(ConnectDone.Done) { Pass = Seals.Close(Key, Secret, Queue) }));
            Assert.Equal(Connects.Pass, all.For(two).Of(Queue)!.Is);
            now += 4 * 60_000 + 1;
            Assert.Null(all.Take(two, Queue));
            Assert.Single(all.Work(one, All)); // Another one is made.
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void What_plugins_offer_stays_hidden_until_they_can_be_installed_from_a_server()
    {
        ConnectState said = new([new(Connects.Plex, Connects.Offered), new(Queue, Connects.Offered)], 2);
        Assert.False(Connects.Plugins);
        var shown = Connects.Shown(said)!;
        Assert.Equal((Connects.Plex, 2), (Assert.Single(shown.Mine).Kind, shown.Work));
        Assert.Null(Connects.Shown(null));
    }

    [Fact]
    public void Only_the_right_key_for_the_right_purpose_opens_a_credential()
    {
        var (mine, key) = Seals.New();
        var pass = Seals.Close(key, "für Mia", "a.b");
        Assert.Equal("für Mia", Seals.Open(mine, pass, "a.b"));
        Assert.Null(Seals.Open(mine, pass, "a.c"));
        Assert.Null(Seals.Open(Seals.New().Mine, pass, "a.b"));
        Assert.Null(Seals.Open(mine, pass with { Data = "AAAA" }, "a.b"));
        Assert.Null(Seals.Open(mine, pass with { Key = "?" }, "a.b"));
        Assert.NotEqual(pass.Data, Seals.Close(key, "für Mia", "a.b").Data);
    }
}
