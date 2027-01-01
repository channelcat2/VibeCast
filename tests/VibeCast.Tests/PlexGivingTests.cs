using System.Net;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>The owner's VibeCast shares Plex with somebody of the server and takes it back, against a stand-in for plex.tv.</summary>
public sealed class PlexGivingTests : IDisposable
{
    private readonly FakePlex _plex = new() { MachineId = "machine1" };
    private readonly HttpClient _http = new();
    private int _making;
    public void Dispose() { _plex.Dispose(); _http.Dispose(); }

    private PlexSharing As(string token) => new(_http, "test", token, _plex.Url);
    private Task<ConnectDone> Do(bool give, bool ours, string account = FakePlex.GuestName, long[]? libraries = null, bool wanted = true) =>
        PlexGiving.Do(As("account-token"), new("j", Connects.Plex, give, "p", "Bo", account, null, "machine1", [.. libraries ?? [501, 502]], ours), FakePlex.Name, () => { _making++; return Task.FromResult(wanted); });
    private async Task<PlexAccess?> Share(string name = FakePlex.GuestName) => (await As("account-token").PeopleAsync("machine1")).Find(p => p.Name == name);

    [Fact]
    public async Task It_is_given_changed_and_taken_back()
    {
        Assert.Equal(ConnectDone.Done, (await Do(true, false)).Is);
        Assert.Equal(1, _making);
        Assert.True((await Share())!.Libraries.SetEquals([501, 502]));

        // The member takes it, but only from the owner of the server.
        var all = await As(FakePlex.Guest).InvitationsAsync();
        Assert.Null(PlexSharing.From(all, FakePlex.Name, "somebody"));
        Assert.Null(PlexSharing.From(all, FakePlex.Name, null));
        Assert.Null(PlexSharing.From(all, "Another", "alex"));
        await As(FakePlex.Guest).AcceptAsync(PlexSharing.From(all, FakePlex.Name, "Alex")!);
        Assert.True((await Share())!.Accepted);

        Assert.Equal(ConnectDone.Done, (await Do(true, true, libraries: [501])).Is);
        Assert.True((await Share())!.Libraries.SetEquals([501]));
        Assert.Equal(1, _making);
        Assert.Equal(ConnectDone.Done, (await Do(false, true)).Is);
        Assert.Null(await Share());
        Assert.Equal(ConnectDone.Done, (await Do(false, true)).Is); // Gone already.
    }

    [Fact]
    public async Task One_from_before_is_left_alone()
    {
        _plex.Friends.AddRange(FakePlex.Some());
        foreach (var account in new[] { "NORA_K", "june@example.com" }) // Accepted, and still waiting.
        {
            Assert.Equal(ConnectDone.Before, (await Do(true, false, account, [504])).Is);
            await Do(false, false, account);
        }
        Assert.Equal(0, _making);
        Assert.Equal(FakePlex.Some().Select(f => (f.Name, f.Accepted, string.Join(',', f.Libraries))), _plex.Friends.Select(f => (f.Name, f.Accepted, string.Join(',', f.Libraries))));
        Assert.Null(_plex.Shared);
    }

    [Fact]
    public async Task Nothing_is_shared_that_is_no_longer_wanted()
    {
        var how = await Do(true, false, wanted: false);
        Assert.Equal((ConnectDone.Failed, true), (how.Is, how.Nothing));
        Assert.Null(_plex.Shared);
    }

    [Fact]
    public async Task Whoever_does_not_own_it_cannot_share_it()
    {
        var how = await PlexGiving.Do(As(FakePlex.Guest), new("j", Connects.Plex, true, "p", "Bo", "bo", null, "machine1", [501], false), FakePlex.Name, () => Task.FromResult(true));
        Assert.Equal((ConnectDone.Failed, true), (how.Is, how.Nothing));
        Assert.Contains("Only the owner", how.Why);
    }
}
