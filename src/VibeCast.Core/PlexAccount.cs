using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;

namespace VibeCast.Core;

/// <summary>plex.tv side: link-code sign-in and finding the servers an account can reach.</summary>
public sealed class PlexAccount(HttpClient http, string clientId, string baseUrl = "https://plex.tv")
{
    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 8,
        ConnectTimeout = TimeSpan.FromSeconds(8),
    }) { Timeout = TimeSpan.FromSeconds(30) };

    internal static HttpRequestMessage Request(HttpMethod method, string url, string clientId, string? token)
    {
        var r = new HttpRequestMessage(method, url);
        r.Headers.Add("Accept", "application/json");
        r.Headers.Add("X-Plex-Client-Identifier", clientId);
        r.Headers.Add("X-Plex-Product", "VibeCast");
        r.Headers.Add("X-Plex-Version", "0.1.0");
        r.Headers.Add("X-Plex-Platform", "Windows");
        r.Headers.Add("X-Plex-Device", "PC");
        r.Headers.Add("X-Plex-Device-Name", "VibeCast");
        if (token is not null) r.Headers.Add("X-Plex-Token", token);
        return r;
    }

    private async Task<T> Send<T>(HttpMethod method, string path, string? token, JsonTypeInfo<T> type, CancellationToken ct)
    {
        using var req = Request(method, baseUrl + path, clientId, token);
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync(type, ct).ConfigureAwait(false)
            ?? throw new HttpRequestException("Empty response from plex.tv");
    }

    /// <summary>A short code the user types at plex.tv/link.</summary>
    public Task<PlexPin> CreatePinAsync(CancellationToken ct = default) =>
        Send(HttpMethod.Post, "/api/v2/pins", null, PlexJson.Default.PlexPin, ct);

    /// <summary>Polls until the code is claimed. Returns null when the code expires.</summary>
    public async Task<string?> WaitForTokenAsync(PlexPin pin, TimeSpan pollEvery, CancellationToken ct = default)
    {
        var expires = DateTime.UtcNow.AddSeconds(pin.ExpiresIn);
        while (DateTime.UtcNow < expires)
        {
            await Task.Delay(pollEvery, ct).ConfigureAwait(false);
            try
            {
                var now = await Send(HttpMethod.Get, $"/api/v2/pins/{pin.Id}", null, PlexJson.Default.PlexPin, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(now.AuthToken)) return now.AuthToken;
            }
            catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { return null; }
            catch (HttpRequestException) { /* a brief network drop should not cancel sign-in */ }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested) { }
        }
        return null;
    }

    /// <summary>Who this sign-in belongs to.</summary>
    public Task<PlexUser> GetUserAsync(string token, CancellationToken ct = default) =>
        Send(HttpMethod.Get, "/api/v2/user", token, PlexJson.Default.PlexUser, ct);

    /// <summary>Everyone in the Plex Home. An account without one has nobody else.</summary>
    public async Task<List<PlexUser>> GetHomeUsersAsync(string token, CancellationToken ct = default) =>
        (await Send(HttpMethod.Get, "/api/v2/home/users", token, PlexJson.Default.PlexHome, ct).ConfigureAwait(false)).Users;

    /// <summary>The sign-in of another person in the Plex Home. Null when Plex refuses, which a wrong PIN does.</summary>
    public async Task<string?> SwitchUserAsync(string token, PlexUser user, string? pin, CancellationToken ct = default)
    {
        try
        {
            var to = await Send(HttpMethod.Post, $"/api/v2/home/users/{Uri.EscapeDataString(user.Uuid)}/switch{(pin is null ? "" : "?pin=" + Uri.EscapeDataString(pin))}",
                token, PlexJson.Default.PlexUser, ct).ConfigureAwait(false);
            return string.IsNullOrEmpty(to.AuthToken) ? null : to.AuthToken;
        }
        catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.UnprocessableEntity or System.Net.HttpStatusCode.BadRequest) { return null; }
    }

    public async Task<List<PlexResource>> GetServersAsync(string token, CancellationToken ct = default)
    {
        var all = await Send(HttpMethod.Get, "/api/v2/resources?includeHttps=1&includeRelay=1&includeIPv6=1",
            token, PlexJson.Default.ListPlexResource, ct).ConfigureAwait(false);
        return all.Where(r => r.IsServer && r.AccessToken is not null)
            .OrderByDescending(r => r.Owned).ThenByDescending(r => r.Presence).ThenBy(r => r.Name).ToList();
    }

    /// <summary>
    /// Candidate addresses, best first: the local network over TLS, the local network over plain HTTP
    /// (some routers block the plex.direct names TLS needs), a direct remote address, then Plex's slow relay.
    /// </summary>
    public static List<string> RankConnections(PlexResource server)
    {
        var ranked = new List<(int Rank, string Uri)>();
        foreach (var c in server.Connections)
        {
            if (c.Uri.Length == 0) continue;
            var https = c.Uri.StartsWith("https:", StringComparison.OrdinalIgnoreCase);
            if (c.Local)
            {
                ranked.Add((https ? 0 : 1, c.Uri));
                if (https && c.Address.Length > 0)
                    ranked.Add((1, $"http://{(c.Address.Contains(':') ? $"[{c.Address}]" : c.Address)}:{c.Port}"));
            }
            else if (https) ranked.Add((c.Relay ? 3 : 2, c.Uri));
        }
        return ranked.OrderBy(r => r.Rank).Select(r => r.Uri.TrimEnd('/')).Distinct().ToList();
    }

    /// <summary>Probes every address at once and returns the best-ranked one that really is this server.</summary>
    public async Task<string?> FindConnectionAsync(PlexResource server, TimeSpan timeout, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var uris = RankConnections(server);
        var probes = uris.Select(u => ProbeAsync(u, server.ClientIdentifier, cts.Token)).ToList();
        string? found = null;
        for (var i = 0; i < probes.Count && found is null; i++)
            if (await probes[i].ConfigureAwait(false)) found = uris[i];
        cts.Cancel();
        ct.ThrowIfCancellationRequested();
        return found;
    }

    /// <summary>Uses /identity, which needs no token, so a token never goes to an address that is not the server.</summary>
    public async Task<bool> ProbeAsync(string uri, string machineId, CancellationToken ct)
    {
        try
        {
            using var req = Request(HttpMethod.Get, uri + "/identity", clientId, null);
            using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return false;
            var body = await res.Content.ReadFromJsonAsync(PlexJson.Default.PlexResponse, ct).ConfigureAwait(false);
            return body?.MediaContainer?.MachineIdentifier == machineId;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException or UriFormatException)
        {
            return false;
        }
    }
}
