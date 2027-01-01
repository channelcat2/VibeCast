using System.Net;
using System.Net.Http.Json;
using System.Xml;
using System.Xml.Linq;

namespace VibeCast.Core;

/// <summary>A library as plex.tv knows it. Its id there is another one than on the server.</summary>
public sealed record PlexShelf(long Id, string Title, string Type)
{
    public bool IsVideo => Type is "movie" or "show";
}

/// <summary>Somebody a server is shared with.</summary>
/// <param name="Accepted">False while the invitation waits for them.</param>
public sealed record PlexGuest(string Username, bool Accepted);

/// <summary>Somebody with access to a server, and what they see of it.</summary>
/// <param name="Id">Of this share, not of the person.</param>
/// <param name="Accepted">False while the invitation waits for them.</param>
/// <param name="All">Every library, also those that are added later.</param>
public sealed record PlexAccess(string Id, string Name, string Email, bool Accepted, bool All, HashSet<long> Libraries);

/// <summary>An invitation that the owner sent and that waits for an answer.</summary>
public sealed record PlexSent(string Id, string To, string Email, bool Friend, bool Home, bool Server);

/// <summary>An invitation to somebody else's server that waits for an answer.</summary>
/// <param name="Home">It would also make them a member of that Plex Home, which is more than watching together needs.</param>
public sealed record PlexInvitation(string Id, string From, bool Friend, bool Home, List<string> Servers)
{
    /// <summary>What they are called at Plex. Nobody else can have that, unlike the name in From.</summary>
    public string? Username { get; init; }
}

/// <summary>
/// Sharing a Plex server with somebody, and answering an invitation to one, as the settings of Plex do it. Only the owner of a server can share it.
/// Nothing in here happens without a press of whoever it is about.
/// </summary>
public sealed class PlexSharing(HttpClient http, string clientId, string token, string baseUrl = "https://plex.tv")
{
    private async Task<XElement?> Ask(HttpMethod how, string path, object? body, CancellationToken ct)
    {
        using var req = PlexAccount.Request(how, baseUrl + path, clientId, token);
        req.Headers.Accept.Clear();
        req.Headers.Add("Accept", "application/xml"); // This older part of Plex only knows that.
        if (body is not null) req.Content = JsonContent.Create(body, body.GetType());
        using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
        res.EnsureSuccessStatusCode();
        if (how != HttpMethod.Get) return null;
        try
        {
            using var text = XmlReader.Create(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), new() { Async = true, DtdProcessing = DtdProcessing.Prohibit });
            return (await XDocument.LoadAsync(text, LoadOptions.None, ct).ConfigureAwait(false)).Root;
        }
        catch (XmlException e) { throw new HttpRequestException("plex.tv answered something else", e); }
    }

    private static string Of(XElement e, string name) => e.Attribute(name)?.Value ?? "";
    private static bool Yes(XElement e, string name) => Of(e, name) is "1" or "true";
    private static string Server(string id) => PartyNeed.IsServer(id) ? id : throw new ArgumentException("That is no Plex server", nameof(id));

    public async Task<List<PlexShelf>> LibrariesAsync(string server, CancellationToken ct = default) =>
        (await Ask(HttpMethod.Get, $"/api/servers/{Server(server)}", null, ct).ConfigureAwait(false))!.Descendants("Section")
            .Where(s => long.TryParse(Of(s, "id"), out _)).Select(s => new PlexShelf(long.Parse(Of(s, "id")), Of(s, "title"), Of(s, "type"))).ToList();

    /// <summary>Whom the server is shared with already. The answer also holds secrets of theirs, which stay in here.</summary>
    public async Task<List<PlexGuest>> GuestsAsync(string server, CancellationToken ct = default) =>
        (await Ask(HttpMethod.Get, $"/api/servers/{Server(server)}/shared_servers", null, ct).ConfigureAwait(false))!.Descendants("SharedServer")
            .Select(s => new PlexGuest(Of(s, "username"), Of(s, "acceptedAt") is not ("" or "0"))).ToList();

    /// <summary>Sends the invitation. They see these libraries and nothing else, and may not download or upload.</summary>
    public async Task ShareAsync(string server, string account, IReadOnlyCollection<long> libraries, CancellationToken ct = default)
    {
        if (account.Length == 0) throw new ArgumentException("Whom?", nameof(account));
        if (libraries.Count == 0) throw new ArgumentException("An empty list would share everything", nameof(libraries));
        if (PlexServer.ReadOnly) throw new InvalidOperationException("A test run shares nothing");
        await Ask(HttpMethod.Post, $"/api/servers/{Server(server)}/shared_servers", new
        {
            server_id = server,
            shared_server = new { library_section_ids = libraries, invited_email = account }, // Plex takes the name of an account here too.
            sharing_settings = new { allowSync = "0", allowCameraUpload = "0", allowChannels = "0", filterMovies = "", filterTelevision = "", filterMusic = "" },
        }, ct).ConfigureAwait(false);
    }

    // ---- Managing it, for the owner ----

    /// <summary>Everyone the server is shared with, and what they see. The answer also holds secrets of theirs, which stay in here.</summary>
    public async Task<List<PlexAccess>> PeopleAsync(string server, CancellationToken ct = default) =>
        (await Ask(HttpMethod.Get, $"/api/servers/{Server(server)}/shared_servers", null, ct).ConfigureAwait(false))!.Descendants("SharedServer").Where(s => Number(Of(s, "id")))
            .Select(s => new PlexAccess(Of(s, "id"), First(Of(s, "username"), Of(s, "name"), Of(s, "email")), Of(s, "email"), Of(s, "acceptedAt") is not ("" or "0"), Yes(s, "allLibraries"),
                [.. s.Elements("Section").Where(l => Yes(l, "shared") && long.TryParse(Of(l, "id"), out _)).Select(l => long.Parse(Of(l, "id")))])).ToList();

    /// <summary>The invitations to this server that nobody has answered yet.</summary>
    public async Task<List<PlexSent>> SentAsync(string serverName, CancellationToken ct = default) =>
        (await Ask(HttpMethod.Get, "/api/invites/requested", null, ct).ConfigureAwait(false))!.Descendants("Invite")
            .Where(i => Of(i, "id").Length > 0 && i.Descendants("Server").Any(s => Of(s, "name") == serverName))
            .Select(i => new PlexSent(Of(i, "id"), First(Of(i, "username"), Of(i, "friendlyName"), Of(i, "email")), Of(i, "email"), Yes(i, "friend"), Yes(i, "home"), Yes(i, "server"))).ToList();

    /// <summary>They see these libraries from now on, and no others.</summary>
    public Task ChangeAsync(string server, PlexAccess who, IReadOnlyCollection<long> libraries, CancellationToken ct = default)
    {
        if (libraries.Count == 0) throw new ArgumentException("An empty list would share everything", nameof(libraries));
        return Manage(HttpMethod.Put, Share(server, who), new { server_id = server, shared_server = new { library_section_ids = libraries } }, ct);
    }

    /// <summary>They no longer see the server. They stay a friend on Plex.</summary>
    public Task RemoveAsync(string server, PlexAccess who, CancellationToken ct = default) => Manage(HttpMethod.Delete, Share(server, who), null, ct);

    public Task CancelAsync(PlexSent i, CancellationToken ct = default) =>
        Manage(HttpMethod.Delete, $"/api/invites/requested/{Uri.EscapeDataString(i.Id)}?friend={(i.Friend ? 1 : 0)}&home={(i.Home ? 1 : 0)}&server={(i.Server ? 1 : 0)}", null, ct);

    private Task Manage(HttpMethod how, string path, object? body, CancellationToken ct) => PlexServer.ReadOnly ? throw new InvalidOperationException("A test run changes nothing") : Ask(how, path, body, ct);
    private static string Share(string server, PlexAccess who) => Number(who.Id) ? $"/api/servers/{Server(server)}/shared_servers/{who.Id}" : throw new ArgumentException("That is no share", nameof(who)); // Without a number it would be all of them.
    private static bool Number(string id) => id.Length > 0 && id.All(char.IsAsciiDigit);
    private static string First(params string[] names) => names.FirstOrDefault(n => n.Length > 0) ?? "Unknown";

    /// <summary>The invitations that wait for whoever is signed in.</summary>
    public async Task<List<PlexInvitation>> InvitationsAsync(CancellationToken ct = default) =>
        (await Ask(HttpMethod.Get, "/api/invites/requests", null, ct).ConfigureAwait(false))!.Descendants("Invite")
            .Where(i => Of(i, "id").Length > 0)
            .Select(i => new PlexInvitation(Of(i, "id"), new[] { Of(i, "friendlyName"), Of(i, "username") }.FirstOrDefault(n => n.Length > 0) ?? "", Yes(i, "friend"), Yes(i, "home"),
                [.. i.Descendants("Server").Select(s => Of(s, "name"))]) { Username = Of(i, "username") }).ToList();

    public Task AcceptAsync(PlexInvitation i, CancellationToken ct = default)
    {
        if (PlexServer.ReadOnly) throw new InvalidOperationException("A test run accepts nothing");
        if (i.Home) throw new InvalidOperationException("Joining a Plex Home is decided on plex.tv");
        return Ask(HttpMethod.Put, $"/api/invites/requests/{Uri.EscapeDataString(i.Id)}?friend={(i.Friend ? 1 : 0)}&home=0&server=1", null, ct);
    }

    /// <summary>The one to this server, by its name. One to a Plex Home doesn't count.</summary>
    public static PlexInvitation? For(IEnumerable<PlexInvitation> all, string serverName) => all.FirstOrDefault(i => !i.Home && i.Servers.Contains(serverName));

    /// <summary>The one to this server from this account at Plex. Without the account nobody can say whose it is, so there is none.</summary>
    public static PlexInvitation? From(IEnumerable<PlexInvitation> all, string serverName, string? account) =>
        account is not { Length: > 0 } ? null : all.FirstOrDefault(i => !i.Home && i.Servers.Contains(serverName) && string.Equals(i.Username, account, StringComparison.OrdinalIgnoreCase));

    /// <summary>What went wrong when sharing, for people.</summary>
    public static string Why(HttpStatusCode? status) => status switch
    {
        null => "Plex isn't responding. Check the internet connection.",
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Plex didn't allow it. Only the owner of the server can share it.",
        HttpStatusCode.NotFound => "Plex can't find that account or server.",
        _ => "Plex didn't accept it. Try again later, or share the library at app.plex.tv under Manage Library Access.",
    };
}
