using System.Net;
using System.Text.Json;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

public class PlexManageTests : IDisposable
{
    private readonly FakePlex _plex = new();
    private readonly HttpClient _http = PlexAccount.CreateHttpClient();
    private PlexServer Server => new(_http, "one", _plex.Url, "server-token");
    private PlexSharing Owner => new(_http, "one", "owner", _plex.Url);
    public void Dispose() { _http.Dispose(); _plex.Dispose(); }

    [Fact]
    public async Task The_server_says_how_it_is()
    {
        var about = await Server.GetAboutAsync();
        Assert.Equal((FakePlex.Name, "Linux", true), (about.FriendlyName, about.Platform, about.MyPlexSubscription));
        var (newer, looked) = await Server.GetUpdateAsync(true);
        Assert.StartsWith("1.43.3", newer!.Version);
        Assert.True(looked > 0);
        Assert.Contains("PUT /updater/check?download=0", _plex.Requests); // It never downloads one by itself.
        Assert.Equal("Available", (await Server.GetReachAsync())!.Words);
        Assert.Empty(await Server.GetActivitiesAsync());
        await Server.ScanAsync(new() { Key = "1", Type = "movie" });
        Assert.Equal(42, (await Server.GetActivitiesAsync()).Single().Progress);
    }

    [Theory]
    [InlineData("mapped", "", true, "Checking")]
    [InlineData("mapped", "", false, "Available")]
    [InlineData("mapped", "doublenat", false, "Not reachable")]
    [InlineData("unknown", "", false, "Off or not available")]
    public void Remote_access_only_counts_once_it_is_confirmed(string state, string error, bool pending, string words) =>
        Assert.Equal(words, new PlexReach { MappingState = state, MappingError = error, ReachabilityPending = pending }.Words);

    [Fact]
    public async Task It_says_who_is_watching_and_stops_one()
    {
        var all = await Server.GetPlayingAsync();
        Assert.Equal(("nora_k", "Transcode", "1080p H264"), (all[0].User!.Title, all[0].How, all[0].Quality.Split("  ·  ")[0]));
        Assert.Equal(("The Long Signal", "S1 E2  ·  Part 2", "Direct Play", true), (all[1].Name, all[1].Detail, all[1].How, all[1].Player!.Local));
        Assert.StartsWith("4K HEVC", all[1].Quality);
        Assert.Equal(("5000", "show"), (all[1].ToItem()!.RatingKey, all[1].ToItem()!.Type));
        await Server.StopAsync("s1", "Dinner & more");
        Assert.Contains(_plex.Requests, r => r.StartsWith("POST /status/sessions/terminate?sessionId=s1&reason=Dinner%20%26%20more"));
        Assert.Equal("Alex", (await Server.GetPlayingAsync()).Single().User!.Title);
    }

    [Fact]
    public async Task Libraries_are_counted_and_scanned()
    {
        var all = await Server.GetAllLibrariesAsync();
        Assert.Equal(["Films", "TV Shows", "Music"], all.Select(l => l.Title));
        Assert.Equal([$"{2500:N0} films", "1 series, 30 episodes", $"214 artists, {1306:N0} albums"], await Task.WhenAll(all.Select(l => Server.CountAsync(l))));
        await Server.ScanAsync(all[1]);
        await Server.ScanAsync(all[0], true);
        Assert.Contains("POST /library/sections/2/refresh", _plex.Requests);
        Assert.Contains("POST /library/sections/1/refresh?force=1", _plex.Requests);
        _plex.OldOrders = true;
        await Server.ScanAsync(all[2]);
        Assert.Contains("GET /library/sections/3/refresh", _plex.Requests);
        await Server.RefreshAsync(new() { RatingKey = "7" });
        Assert.Contains("PUT /library/metadata/7/refresh", _plex.Requests);
    }

    [Fact]
    public async Task History_names_who_watched()
    {
        var h = await Server.GetHistoryAsync(3);
        Assert.Equal(3, h.Seen.Count);
        Assert.Equal(["Alex", "nora_k", "Alex"], h.Seen.Select(s => h.Names[s.AccountId!]));
        Assert.Equal(("show", "5000"), (h.Seen[1].ToItem()!.Type, h.Seen[1].ToItem()!.RatingKey)); // Only its address was there.
    }

    [Fact]
    public async Task Playlists_and_collections_have_their_titles()
    {
        var list = Assert.Single(await Server.GetPlaylistsAsync());
        Assert.Equal(("Friday films", "3 titles", "/library/metadata/5/thumb/1"), (list.Title, list.DisplaySubtitle, list.Thumb));
        Assert.Equal(["5", "6102", "8"], (await Server.GetGatheredAsync(list)).Select(i => i.RatingKey));
        var some = await Server.GetCollectionsAsync(new() { Key = "1", Type = "movie" });
        Assert.Equal(["By the sea", "Winter nights"], some.Select(c => c.Title));
        Assert.Equal(4, (await Server.GetGatheredAsync(some[0])).Count);
        Assert.Empty(await Server.GetCollectionsAsync(new() { Key = "2", Type = "show" }));
    }

    [Fact]
    public async Task Access_is_given_changed_and_taken_away()
    {
        _plex.Friends.AddRange(FakePlex.Some());
        var people = await Owner.PeopleAsync(_plex.MachineId);
        Assert.Equal(["nora_k", "Theo", "june@example.com"], people.Select(p => p.Name));
        Assert.Equal([501, 502], people[0].Libraries.Order());
        Assert.True(people[1].All);
        Assert.False(people[2].Accepted);

        await Assert.ThrowsAsync<ArgumentException>(() => Owner.ChangeAsync(_plex.MachineId, people[0], [])); // Plex would share all of it.
        await Owner.ChangeAsync(_plex.MachineId, people[0], [502, 503]);
        Assert.Equal([502, 503], JsonDocument.Parse(_plex.Shared!).RootElement.GetProperty("shared_server").GetProperty("library_section_ids").EnumerateArray().Select(i => i.GetInt64()));
        Assert.Equal([502, 503], (await Owner.PeopleAsync(_plex.MachineId))[0].Libraries.Order());

        await Owner.RemoveAsync(_plex.MachineId, people[1]);
        Assert.Equal(["nora_k", "june@example.com"], (await Owner.PeopleAsync(_plex.MachineId)).Select(p => p.Name));
        await Assert.ThrowsAsync<ArgumentException>(() => Owner.RemoveAsync(_plex.MachineId, people[1] with { Id = "" })); // Without a number it would be everyone.

        await Owner.ShareAsync(_plex.MachineId, "sol", [501]);
        var sent = await Owner.SentAsync(FakePlex.Name);
        Assert.Equal(["june@example.com", "sol"], sent.Select(s => s.To));
        Assert.Empty(await Owner.SentAsync("Another server"));
        await Owner.CancelAsync(sent[0]);
        Assert.Contains($"DELETE /api/invites/requested/{sent[0].Id}?friend=1&home=0&server=1", _plex.Requests);
        Assert.Equal(["sol"], (await Owner.SentAsync(FakePlex.Name)).Select(s => s.To));

        var guest = await Assert.ThrowsAsync<HttpRequestException>(() => new PlexSharing(_http, "two", FakePlex.Guest, _plex.Url).PeopleAsync(_plex.MachineId));
        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
    }
}
