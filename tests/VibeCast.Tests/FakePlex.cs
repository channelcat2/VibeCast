using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace VibeCast.Tests;

/// <summary>A film with a name of its own, for the pictures of the site. The last one in the list is the series.</summary>
public sealed record Film(string Title, int Year, string[] Genres, string Tagline, string Summary, double Imdb, double Tomatoes, string Rated, bool Unmatched = false);

/// <summary>A small stand-in for Plex, so the client and the app can be tested without an account.</summary>
public sealed class FakePlex : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string? _media;
    private readonly Func<string, byte[]?>? _image;
    private readonly Film[]? _films;
    public int Movies { get; }
    /// <summary>FAKE_SERIES=800 makes the second library a large one.</summary>
    private static readonly int Series = int.TryParse(Environment.GetEnvironmentVariable("FAKE_SERIES"), out var n) ? n : 0;
    public string Url { get; }
    /// <summary>The subtitles inside its films are pictures, and are read from this file. See Pages/pictures.py.</summary>
    public string? Pictures { get; init; }
    public ConcurrentQueue<string> Requests { get; } = new();
    public int PinPollsBeforeToken { get; set; } = 2;
    /// <summary>The code from which on somebody enters it. The page of Plex behind the home page shows the first.</summary>
    public int ApprovedCode { get; init; }
    private int _codes;
    public string MachineId { get; set; } = "machine-1";
    /// <summary>It also has a library of home movies, one among the films, and one that somebody is in the middle of. FAKE_HOME=1 does that too.</summary>
    public bool HomeMovies { get; set; } = Environment.GetEnvironmentVariable("FAKE_HOME") == "1";
    /// <summary>As Plex's catalog online it knows of episodes of the series that are not out yet. FAKE_COMING=1 does that too.</summary>
    public bool Coming { get; init; } = Environment.GetEnvironmentVariable("FAKE_COMING") == "1";
    private static object HomeMovie(int i, string guid) => new
    {
        ratingKey = $"{80_000 + i}", key = $"/library/metadata/{80_000 + i}", type = "movie", title = $"Home movie {i}", year = 2026, originallyAvailableAt = $"2026-12-{20 + i:00}", summary = "At the beach.",
        thumb = $"/library/metadata/{80_000 + i}/thumb/1", duration = 60_000, audienceRating = 10.0, guid, Media = Media(),
    };

    public FakePlex(int port = 0, int movies = 2500, string? media = null, Func<string, byte[]?>? image = null, Film[]? films = null)
    {
        (Movies, _media, _image, _films) = (films?.Length - 1 ?? movies, media, image, films);
        for (var tries = 0; ; tries++)
        {
            Url = $"http://127.0.0.1:{(port == 0 ? Free() : port)}";
            _listener = new();
            _listener.Prefixes.Add(Url + "/");
            // Another program can take the free port before this does.
            try { _listener.Start(); break; }
            catch (HttpListenerException) when (port == 0 && tries < 5) { }
        }
        _ = Loop();
    }

    private static int Free()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task Loop()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext c;
            try { c = await _listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            _ = Task.Run(() =>
            {
                try { Handle(c); }
                catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException) { }
            });
        }
    }

    private void Handle(HttpListenerContext c)
    {
        (t_sdr, t_pictures) = (Sdr, Pictures is not null);
        var path = c.Request.Url!.AbsolutePath;
        var q = c.Request.QueryString;
        Requests.Enqueue($"{c.Request.HttpMethod} {c.Request.Url.PathAndQuery}");

        // Only these may be asked without a token. /identity must never receive one.
        var open = path is "/identity" || path.StartsWith("/api/v2/pins");
        var token = c.Request.Headers["X-Plex-Token"] ?? q["X-Plex-Token"];
        if (!open && token is null) { c.Response.StatusCode = 401; c.Response.Close(); return; }
        if (path == "/identity" && token is not null) { c.Response.StatusCode = 400; c.Response.Close(); return; }

        switch (path)
        {
            case "/api/v2/pins": _codes++; Json(c, new { id = 42, code = "AB12", expiresIn = 900, authToken = (string?)null }); return;
            case "/api/v2/pins/42": Json(c, new { id = 42, code = "AB12", expiresIn = 900, authToken = _codes < ApprovedCode || PinPollsBeforeToken-- > 0 ? null : PinToken }); return;
            case "/api/v2/user" when token == Guest: Json(c, new { id = 9, uuid = "g9", title = "Bo", username = GuestName, email = "bo@example.com" }); return;
            case "/api/v2/resources": Json(c, (object[])[.. token != Guest || _access == Access.Accepted ? new[] { Resource(token != Guest) } : [], .. token == Guest && Own is { } own ? new[] { Resource(true, own, "machine-2", "Bo's server") } : []]); return;
            case "/api/invites/requests": Xml(c, token == Guest && _access == Access.Invited ? $"<MediaContainer size=\"1\"><Invite id=\"77\" friend=\"1\" home=\"0\" server=\"1\" username=\"alex\" friendlyName=\"Alex\" email=\"alex@example.com\"><Server name=\"{Name}\" numLibraries=\"2\"/></Invite></MediaContainer>" : "<MediaContainer size=\"0\"/>"); return;
            case "/api/invites/requests/77":
                if (c.Request.HttpMethod != "PUT" || token != Guest || _access != Access.Invited) { c.Response.StatusCode = 404; c.Response.Close(); return; }
                _access = Access.Accepted;
                c.Response.Close();
                return;
            case var sharing when sharing.StartsWith("/api/servers/"): Share(c, sharing[13..], token!); return;
            case "/api/v2/user": Json(c, User(token!.StartsWith("switched-") ? token[9..] : "u1")); return;
            case "/api/v2/home/users": Json(c, new { id = 1, name = "Home", users = new[] { User("u1"), User("u2"), User("u3") } }); return;
            case "/api/v2/home/users/u1/switch" or "/api/v2/home/users/u2/switch" or "/api/v2/home/users/u3/switch":
                var id = path.Split('/')[5];
                if (c.Request.HttpMethod != "POST" || (id == "u3" && q["pin"] != "1234")) { c.Response.StatusCode = 401; c.Response.Close(); return; }
                Json(c, User(id, "switched-" + id));
                return;
            case "/api/invites/requested": Xml(c, $"<MediaContainer>{string.Concat(Friends.Where(f => !f.Accepted).Select(f => $"<Invite id=\"{f.Id + 900}\" friend=\"1\" home=\"0\" server=\"1\" username=\"{f.Name}\" email=\"{f.Email}\"><Server name=\"{Name}\" numLibraries=\"{f.Libraries.Count}\"/></Invite>"))}</MediaContainer>"); return;
            case var sent when sent.StartsWith("/api/invites/requested/"):
                lock (Friends) c.Response.StatusCode = c.Request.HttpMethod == "DELETE" && token != Guest && Friends.RemoveAll(f => $"{f.Id + 900}" == sent[23..]) > 0 ? 200 : 404;
                c.Response.Close();
                return;
            case "/" or "/updater/check" or "/updater/status" or "/myplex/account" or "/activities" or "/accounts" or "/playlists" or "/status/sessions" or "/status/sessions/terminate" or "/status/sessions/history/all": Manage(c, path); return;
            case "/library/sections/1/refresh" or "/library/sections/2/refresh" or "/library/sections/3/refresh":
                c.Response.StatusCode = c.Request.HttpMethod == (OldOrders ? "GET" : "POST") ? 200 : 404;
                _scans = 1;
                c.Response.Close();
                return;
            case "/library/sections/1/collections": Container(c, new { Metadata = new[] { new { ratingKey = "70001", type = "collection", title = "By the sea", childCount = 4, thumb = "/library/metadata/4/thumb/1", art = "/library/metadata/4/art/1" }, new { ratingKey = "70002", type = "collection", title = "Winter nights", childCount = 3, thumb = "/library/metadata/6/thumb/1", art = "/library/metadata/6/art/1" } } }); return;
            case "/library/sections/2/collections": Container(c, new { size = 0 }); return;
            case "/library/collections/70001/items" or "/library/collections/70002/items": Container(c, new { totalSize = 4, Metadata = Enumerable.Range(2, 4).Select(i => Movie(i)).ToArray() }); return;
            case "/playlists/900/items": Container(c, new { totalSize = 3, Metadata = new object[] { Movie(5), Episode(1, 2), Movie(8) } }); return;
            case "/library/sections/3/all": Container(c, new { totalSize = q["type"] == "8" ? 214 : 1306 }); return;
            case "/identity": Container(c, new { size = 0, machineIdentifier = MachineId }); return;
            case "/library/sections":
                Container(c, new { size = 3, Directory = (object[])[
                    new { key = "1", type = "movie", title = "Films", agent = "tv.plex.agents.movie" }, new { key = "2", type = "show", title = "TV Shows", agent = "tv.plex.agents.series" }, new { key = "3", type = "artist", title = "Music" },
                    .. HomeMovies ? new object[] { new { key = "4", type = "movie", title = "Family videos", agent = "com.plexapp.agents.none" } } : []] });
                return;
            case "/library/sections/4/all" when HomeMovies: Container(c, new { totalSize = 2, Metadata = new[] { HomeMovie(1, "com.plexapp.agents.none://a1?lang=xn"), HomeMovie(2, "local://80002") } }); return;
            case "/hubs":
                Container(c, new { size = 4, Hub = new object[] {
                    new { title = "Continue Watching", hubIdentifier = "home.continue", Metadata = _going.Select(g => g.Key >= 6000 ? Episode((g.Key - 6000) / 100, (g.Key - 6000) % 100, g.At) : Movie(g.Key, g.At)).Concat(HomeMovies ? [HomeMovie(4, "local://80004")] : []).ToArray() },
                    new { title = "Recently Added Films", hubIdentifier = "home.movies.recent", Metadata = Enumerable.Range(10, _films is null ? 24 : Movies).Select(i => Movie(i)).ToArray() },
                    new { title = "Recently Added TV", hubIdentifier = "home.television.recent", Metadata = new object[] { Show(), Season(2) } },
                    new { title = "Playlists", hubIdentifier = "home.playlists", Metadata = new object[] { new { ratingKey = "900", type = "playlist", title = "Mix" } } } } });
                return;
            case "/hubs/search":
                Container(c, new { size = 3, Hub = q["query"] == "nothing" ? [] : new object[] {
                    new { title = "Movies", hubIdentifier = "movie", Metadata = q["query"]!.Contains("dune") ? [Dune()] : Enumerable.Range(20, 5).Select(i => Movie(i)).ToArray() },
                    new { title = "Actors", hubIdentifier = "actor", Directory = new[] { new { key = "/x", title = "Somebody", tag = "Somebody", id = 501, filter = "actor=501", librarySectionID = 1 } } },
                    new { title = "Shows", hubIdentifier = "show", Metadata = new[] { Show() } } } });
                return;
            case "/library/sections/1/all" when q["X-Plex-Container-Size"] == "0": Container(c, new { totalSize = Movies }); return;
            case "/library/sections/2/all" when q["type"] == "4": Container(c, new { totalSize = 30 }); return;
            case "/library/sections/1/all":
                if ((q["actor"] ?? q["director"]) is not null) { Container(c, new { totalSize = 5, Metadata = Enumerable.Range(2, OnlyHd ? 11 : 5).Select(i => Movie(i)).ToArray() }); return; }
                int start = int.Parse(q["X-Plex-Container-Start"]!), size = int.Parse(q["X-Plex-Container-Size"]!);
                // Every other film is new, and every third of a genre. Any order but the one by title is backwards.
                var all = Enumerable.Range(0, Movies).Where(i => (q["unwatched"] is null || i % 2 == 0) && (q["genre"] is null || i % 3 == 0)).ToList();
                if (_films is not null) all = [.. all.OrderBy(i => _films[i].Title.Replace("The ", ""))];
                if (q["sort"] is { } sort && sort != "titleSort") all.Reverse();
                Container(c, new { totalSize = all.Count, Metadata = all.Skip(start).Take(size).Select(i => Movie(i)).Concat(HomeMovies && start == 0 ? [HomeMovie(3, "local://80003")] : []).ToArray() });
                return;
            // How a party finds the same film in each one's own library.
            case "/library/all" when q["guid"]?.StartsWith("plex://movie/") == true && int.TryParse(q["guid"]![13..], out var same):
                Container(c, new { Metadata = _films is null || same < Movies ? new[] { Movie(same) } : [] });
                return;
            case "/library/sections/2/all" when Networks: Container(c, new { totalSize = OnNetworks.Length, Metadata = Enumerable.Range(0, OnNetworks.Length).Select(Network).ToArray() }); return;
            case var leaves when Networks && leaves.StartsWith("/library/metadata/7000") && leaves.EndsWith("/allLeaves"):
                var show = int.Parse(leaves.Split('/')[3]) - 700_000;
                Container(c, new { Metadata = Enumerable.Range(0, 40).Select(e => NetworkEpisode(show, e)).ToArray() });
                return;
            case "/library/sections/2/all" when Series > 0:
                int first = int.Parse(q["X-Plex-Container-Start"] ?? "0"), many = int.Parse(q["X-Plex-Container-Size"] ?? "50");
                Container(c, new { totalSize = Series, Metadata = Enumerable.Range(3000, Series).Skip(first).Take(many).Select(i => Numbered(i, 0)).ToArray() });
                return;
            case "/library/metadata/5000/children" when Coming:
                Container(c, new { totalSize = Seasons + 1, Metadata = Enumerable.Range(1, Seasons + 1).Select(s => (object)new { ratingKey = $"c{s}", guid = $"plex://season/c{s}", type = "season", title = $"Season {s}", index = s }).ToArray() });
                return;
            case var season when Coming && season.StartsWith("/library/metadata/c") && season.EndsWith("/children"):
                // The last season goes on every week, beginning with one that is in the library, and the next one has two days and one episode without any.
                var number = int.Parse(season.Split('/')[3][1..]);
                Container(c, new { Metadata = (number <= Seasons ? new[] { (LastSeason, 0), (LastSeason + 1, 0), (LastSeason + 2, 5), (LastSeason + 3, 12) } : [(1, 75), (2, 82), (3, -1)]).Select(e => (object)new
                {
                    ratingKey = $"n{number}x{e.Item1}", guid = $"plex://episode/n{number}x{e.Item1}", type = "episode", title = number <= Seasons ? $"Part {e.Item1}" : new[] { "The new crew", "Low water", "Untitled" }[e.Item1 - 1], index = e.Item1, parentIndex = number,
                    originallyAvailableAt = e.Item2 < 0 ? null : DateTime.Today.AddDays(e.Item2).ToString("yyyy-MM-dd"), summary = "The signal changes for the first time in sixty years.",
                }).ToArray() });
                return;
            case "/library/sections/2/all": Container(c, new { totalSize = 1, Metadata = new[] { Show() } }); return;
            case "/library/sections/1/genre" or "/library/sections/2/genre":
                Container(c, new { Directory = new object[] { new { key = "71", title = "Adventure" }, new { key = "72", title = "Drama" }, new { key = "73", title = "Mystery" } } });
                return;
            case "/actions/removeFromContinueWatching": c.Response.StatusCode = c.Request.HttpMethod == "PUT" ? 200 : 405; c.Response.Close(); return;
            case "/library/sections/1/firstCharacter":
                if (_films is not null)
                {
                    Container(c, new { Directory = _films.Take(Movies).GroupBy(f => f.Title.Replace("The ", "")[0]).OrderBy(g => g.Key).Select(g => new { key = g.Key.ToString(), title = g.Key.ToString(), size = g.Count() }).ToArray() });
                    return;
                }
                Container(c, new { Directory = new object[] { new { key = "A", title = "A", size = 1000 }, new { key = "B", title = "B", size = "1500" } } });
                return;
            case "/library/metadata/5000": Container(c, new { Metadata = new[] { Show() } }); return;
            case "/library/metadata/5000/allLeaves":
                Container(c, new { Metadata = (from s in Enumerable.Range(1, Seasons) from e in Enumerable.Range(1, s == Seasons ? LastSeason : 10) select Episode(s, e, Left(6000 + s * 100 + e))).ToArray() });
                return;
            case "/photo/:/transcode":
                if (_image?.Invoke(q["url"] + "|" + q["width"] + "|" + q["height"]) is { } img) Bytes(c, img, "image/jpeg");
                else { c.Response.StatusCode = 404; c.Response.Close(); }
                return;
            case "/library/streams/14":
                Bytes(c, Environment.GetEnvironmentVariable("VIBECAST_FAKE_SRT") is { } lines ? File.ReadAllBytes(lines) : Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:01:30,000\nExternal subtitle\n"), "text/plain");
                return;
            case var file when file.StartsWith("/library/streams/2"): // Those of film 7. A line each second, so that a change shows at once.
                Bytes(c, Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, 58).Select(s => $"{s}\n00:00:{s:00},000 --> 00:00:{s:00},990\nThis is file {file[^2..]}\n\n"))), "text/plain");
                return;
            case "/:/timeline" when q["state"] == "stopped" && int.TryParse(q["ratingKey"], out var left) && long.TryParse(q["time"], out var time):
                // What was watched last comes first, as in Plex. The numbered films give their places divided by 100.
                lock (_going) if (_going.Any(g => g.Key == left)) _going = [(left, _films is null ? time * 100 : time), .. _going.Where(g => g.Key != left)];
                c.Response.Close();
                return;
            case "/:/scrobble" or "/:/unscrobble" when int.TryParse(c.Request.QueryString["key"], out var marked):
                lock (_going)
                {
                    _going = [.. _going.Where(g => g.Key != marked)];
                    _seen[marked] = c.Request.Url!.AbsolutePath == "/:/scrobble";
                }
                c.Response.Close();
                return;
            case "/:/timeline" or "/:/scrobble" or "/:/unscrobble": c.Response.Close(); return;
        }
        if (path.StartsWith("/library/parts/"))
        {
            if (c.Request.HttpMethod == "PUT") { c.Response.Close(); return; }
            if (path.Contains("/indexes/sd/"))
            {
                if (_image?.Invoke(path) is { } small) Bytes(c, small, "image/jpeg");
                else { c.Response.StatusCode = 404; c.Response.Close(); }
                return;
            }
            // A player asks with the key in the address, and whoever reads the subtitles inside with it in a header.
            if (Pictures is not null && c.Request.QueryString["X-Plex-Token"] is null && path.Contains("/parts/2/")) { File_(c, Pictures); return; }
            if (_media is not null) { File_(c, _media); return; }
        }
        if (path.EndsWith("/related"))
        {
            var self = int.Parse(path.Split('/')[3]);
            Container(c, new { Hub = new object[] { new { title = "More Like This", Metadata = Enumerable.Range(40, _films is null ? 18 : Movies).Select(i => Movie(i)).Append(Movie(self)).ToArray() } } });
            return;
        }
        if (path.EndsWith("/refresh") && c.Request.HttpMethod == "PUT") { c.Response.Close(); return; }
        if (path.StartsWith("/library/metadata/") && int.TryParse(path[18..], out var key))
        {
            Container(c, new { Metadata = new[] { key >= 8_000_000 ? NetworkEpisode((key - 8_000_000) / 100, (key - 8_000_000) % 100) : key >= 700_000 ? Network(key - 700_000) : key >= 90_000 ? Clip(key - 90_000, "trailer", "Official trailer") : key >= 6000 ? Episode((key - 6000) / 100, (key - 6000) % 100, Left(key)) : Movie(key, _films is null ? Left(key) : Begun) } });
            return;
        }
        c.Response.StatusCode = 404;
        c.Response.Close();
    }

    // ---- plex.tv: an owner, and one guest who has nothing at first ----

    /// <summary>The sign-in of the guest. Every other one is the owner's.</summary>
    public const string Guest = "guest-token", GuestName = "bo_plex", Name = "Alex's server";
    /// <summary>Who a code signs in. FAKE_GUEST=1 makes it the guest.</summary>
    public string PinToken { get; set; } = Environment.GetEnvironmentVariable("FAKE_GUEST") == "1" ? Guest : "account-token";
    /// <summary>What the last invitation asked for.</summary>
    public string? Shared { get; private set; }
    /// <summary>The libraries that the guest gets.</summary>
    public List<long> GuestSees { get; private set; } = [];
    /// <summary>The guest was invited or is in.</summary>
    public bool GuestHas => _access != Access.None;
    private enum Access { None, Invited, Accepted }
    private volatile Access _access;

    /// <summary>Where the guest has a server of their own, called machine-2. FAKE_OWN names it.</summary>
    public string? Own { get; set; } = Environment.GetEnvironmentVariable("FAKE_OWN");

    private object Resource(bool owned) => Resource(owned, Url, MachineId, Name);
    private static object Resource(bool owned, string Url, string MachineId, string Name) => new
    {
        name = Name, provides = "server", clientIdentifier = MachineId, accessToken = owned ? "server-token" : "guest-server-token", owned, presence = true,
        connections = new[] { new { protocol = "http", address = "127.0.0.1", port = new Uri(Url).Port, uri = Url, local = true, relay = false } },
    };

    /// <summary>The older part of plex.tv, which speaks XML and lets nobody but the owner in.</summary>
    private void Share(HttpListenerContext c, string path, string token)
    {
        if (token == Guest) { c.Response.StatusCode = 401; c.Response.Close(); return; }
        if (path == MachineId)
        {
            Xml(c, $"<MediaContainer size=\"1\"><Server name=\"{Name}\"><Section id=\"501\" key=\"1\" type=\"movie\" title=\"Films\"/><Section id=\"502\" key=\"2\" type=\"show\" title=\"TV Shows\"/><Section id=\"503\" key=\"3\" type=\"artist\" title=\"Music\"/><Section id=\"504\" key=\"4\" type=\"movie\" title=\"Family videos\"/></Server></MediaContainer>");
            return;
        }
        if (path.StartsWith(MachineId + "/shared_servers/"))
        {
            // One share: other libraries, or none of it any more.
            lock (Friends)
            {
                if (path.EndsWith("/5") && _access != Access.None && c.Request.HttpMethod is ("DELETE" or "PUT"))
                {
                    if (c.Request.HttpMethod == "DELETE") _access = Access.None;
                    else { using var r = new StreamReader(c.Request.InputStream); GuestSees = Chosen(Shared = r.ReadToEnd()); }
                    c.Response.Close();
                    return;
                }
                if (Friends.Find(f => $"{f.Id}" == path[(MachineId.Length + 16)..]) is not { } friend) { c.Response.StatusCode = 404; c.Response.Close(); return; }
                if (c.Request.HttpMethod == "DELETE") Friends.Remove(friend);
                else if (c.Request.HttpMethod == "PUT")
                {
                    using var r = new StreamReader(c.Request.InputStream);
                    Friends[Friends.IndexOf(friend)] = friend with { All = false, Libraries = Chosen(Shared = r.ReadToEnd()) };
                }
                else c.Response.StatusCode = 405;
            }
            c.Response.Close();
            return;
        }
        if (path != MachineId + "/shared_servers") { c.Response.StatusCode = 404; c.Response.Close(); return; }
        if (c.Request.HttpMethod == "POST")
        {
            using var r = new StreamReader(c.Request.InputStream);
            Shared = r.ReadToEnd();
            var whom = JsonDocument.Parse(Shared).RootElement.GetProperty("shared_server").GetProperty("invited_email").GetString()!;
            if (whom != GuestName && Friends.Count > 0)
            {
                lock (Friends) Friends.Add(new(20 + Friends.Count, whom.Contains('@') ? "" : whom, whom.Contains('@') ? whom : "", false, false, Chosen(Shared)));
                Xml(c, "<MediaContainer/>");
                return;
            }
            if (_access != Access.None) { c.Response.StatusCode = 422; c.Response.Close(); return; }
            (_access, GuestSees) = (Access.Invited, Chosen(Shared));
        }
        Xml(c, $"<MediaContainer size=\"1\">{(_access == Access.None ? "" : $"<SharedServer id=\"5\" username=\"{GuestName}\" email=\"bo@example.com\" accessToken=\"secret\" acceptedAt=\"{(_access == Access.Accepted ? "1700000000" : "")}\">{Sections(GuestSees)}</SharedServer>")}{string.Concat(Friends.Select(Say))}</MediaContainer>");

        static string Say(Friend f) => $"<SharedServer id=\"{f.Id}\" username=\"{f.Name}\" email=\"{f.Email}\" accessToken=\"secret\" acceptedAt=\"{(f.Accepted ? "1700000000" : "0")}\" allLibraries=\"{(f.All ? 1 : 0)}\">{Sections(f.All ? [501, 502, 503, 504] : f.Libraries)}</SharedServer>";
        static string Sections(List<long> seen) => string.Concat(new[] { 501L, 502, 503, 504 }.Select(l => $"<Section id=\"{l}\" key=\"{l - 500}\" shared=\"{(seen.Contains(l) ? 1 : 0)}\"/>"));
        static List<long> Chosen(string body) => [.. JsonDocument.Parse(body).RootElement.GetProperty("shared_server").GetProperty("library_section_ids").EnumerateArray().Select(i => i.GetInt64())];
    }

    /// <summary>Others the server is shared with. FAKE_PEOPLE=1 has some from the start.</summary>
    public sealed record Friend(int Id, string Name, string Email, bool Accepted, bool All, List<long> Libraries);
    public List<Friend> Friends { get; } = Environment.GetEnvironmentVariable("FAKE_PEOPLE") == "1" ? Some() : [];
    public static List<Friend> Some() => [new(11, "nora_k", "nora@example.com", true, false, [501, 502]), new(12, "Theo", "theo@example.com", true, true, []), new(13, "", "june@example.com", false, false, [501])];

    /// <summary>A server from before scans were asked for with POST.</summary>
    public bool OldOrders { get; set; }
    /// <summary>What plays now, by the number of its session.</summary>
    public List<int> Watching { get; } = [1, 2];
    private int _scans;

    /// <summary>What the server says about itself and those who watch.</summary>
    private void Manage(HttpListenerContext c, string path)
    {
        var q = c.Request.QueryString;
        switch (path)
        {
            case "/": Container(c, new { friendlyName = Name, version = "1.43.2.10000-abcdef123", platform = "Linux", platformVersion = "6.6", myPlexSubscription = true, machineIdentifier = MachineId }); return;
            case "/updater/check": c.Response.StatusCode = c.Request.HttpMethod == "PUT" ? 200 : 405; c.Response.Close(); return;
            case "/updater/status": Container(c, new { size = 1, canInstall = false, checkedAt = DateTimeOffset.UtcNow.AddHours(-3).ToUnixTimeSeconds(), status = 0, Release = new[] { new { key = "/x", version = "1.43.3.10100-0123456aa", state = "notify" } } }); return;
            case "/myplex/account": Json(c, new { MyPlex = new { username = "alex", mappingState = "mapped", mappingError = "", reachabilityPending = false } }); return;
            case "/activities": Container(c, new { size = _scans, Activity = _scans == 0 ? [] : new[] { new { uuid = "a1", type = "library.update.section", cancellable = false, title = "Scanning Films", subtitle = "Low Tide", progress = 42.0 } } }); return;
            case "/accounts": Container(c, new { Account = new[] { new { id = 0, name = "" }, new { id = 1, name = "Alex" }, new { id = 11, name = "nora_k" } } }); return;
            case "/playlists": Container(c, new { Metadata = new[] { new { ratingKey = "900", type = "playlist", title = "Friday films", leafCount = 3, composite = "/library/metadata/5/thumb/1", playlistType = "video" } } }); return;
            case "/status/sessions/terminate":
                lock (Watching) c.Response.StatusCode = c.Request.HttpMethod == "POST" && int.TryParse(q["sessionId"]?.TrimStart('s'), out var n) && Watching.Remove(n) ? 200 : 404;
                c.Response.Close();
                return;
            case "/status/sessions":
                lock (Watching) Container(c, new { Metadata = Watching.Select(n => n == 1 ? (object)new
                {
                    ratingKey = "4", type = "movie", title = _films is null ? "A Film Number 4" : _films[4].Title, year = 1954, duration = 6_480_000, viewOffset = 2_400_000, art = "/library/metadata/4/art/1", thumb = "/library/metadata/4/thumb/1",
                    User = new { id = "11", title = "nora_k" }, Player = new { title = "Living room", product = "Plex for Apple TV", state = "playing", local = false }, Session = new { id = "s1", bandwidth = 8200, location = "wan" },
                    TranscodeSession = new { videoDecision = "transcode", audioDecision = "copy" }, Media = new[] { new { videoResolution = "1080", videoCodec = "h264" } },
                } : new
                {
                    ratingKey = "6102", type = "episode", title = "Part 2", grandparentTitle = "The Long Signal", grandparentRatingKey = "5000", parentIndex = 1, index = 2, duration = "2820000", viewOffset = 600_000, art = "/library/metadata/5000/art/1",
                    User = new { id = 1, title = "Alex" }, Player = new { title = "Chromecast", product = "Plex", state = "paused", local = "1" }, Session = new { id = "s2", bandwidth = "61000" }, Media = new[] { new { videoResolution = "4k", videoCodec = "hevc" } },
                }).ToArray() });
                return;
            case "/status/sessions/history/all":
                var now = DateTimeOffset.Now;
                Container(c, new { totalSize = 5, Metadata = Enumerable.Range(0, 5).Select(i => (object)new
                {
                    ratingKey = $"{i + 2}", type = i == 1 ? "episode" : "movie", title = i == 1 ? "Part 1" : _films is null ? $"A Film Number {i + 2}" : _films[(i + 2) % Movies].Title, grandparentTitle = i == 1 ? "The Long Signal" : null, grandparentKey = i == 1 ? "/library/metadata/5000" : null,
                    parentIndex = i == 1 ? 1 : (int?)null, index = i == 1 ? 1 : (int?)null, thumb = $"/library/metadata/{i + 2}/thumb/1", viewedAt = now.AddHours(-11 * i).ToUnixTimeSeconds(), accountID = i % 2 == 0 ? 1 : 11,
                }).ToArray() });
                return;
        }
    }

    private static void Xml(HttpListenerContext c, string text) => Bytes(c, Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + text), "application/xml");

    private static object User(string id, string? token = null) =>
        new { id = id[1] - '0', uuid = id, title = id == "u1" ? "Alex" : id == "u2" ? "Sam" : "Robin", username = id == "u1" ? "alex" : null, thumb = "", @protected = id == "u3", admin = id == "u1", authToken = token };

    /// <summary>A film that is also in the catalogue of the services, as the search of the home page finds it.</summary>
    private static object Dune() => new
    {
        ratingKey = "20", key = "/library/metadata/20", type = "movie", title = "Dune", year = 2021, thumb = "/library/metadata/20/thumb/1", art = "/library/metadata/20/art/1",
        duration = 9_300_000, Guid = new[] { new { id = "tmdb://438631" } },
    };

    /// <summary>Where the titles of Continue Watching were left. The film of the invented ones is shorter than they say.</summary>
    private readonly Dictionary<int, bool> _seen = []; // What was marked while it runs.
    /// <summary>FAKE_LAST=99 gives the last season so many episodes.</summary>
    private static readonly int LastSeason = int.TryParse(Environment.GetEnvironmentVariable("FAKE_LAST"), out var n) ? Math.Min(n, 99) : 10;
    /// <summary>FAKE_SEASONS=14 gives the series so many seasons.</summary>
    private static readonly int Seasons = int.TryParse(Environment.GetEnvironmentVariable("FAKE_SEASONS"), out var n) ? Math.Clamp(n, 1, 30) : 3;
    /// <summary>FAKE_DV5=1 has every film only with a Dolby Vision picture that VLC cannot decode. FAKE_LEFT=1500000 has every named film watched that far on its page, in milliseconds.</summary>
    private static readonly long Begun = long.TryParse(Environment.GetEnvironmentVariable("FAKE_LEFT"), out var n) ? n : 0;
    private long Left(int key) => _going.FirstOrDefault(g => g.Key == key).At;
    private List<(int Key, long At)> _going = [(3, 1_500_000), (6102, 600_000), (7, 3_000_000)];

    private object Movie(int i, long offset = 0) => _films is null ? Numbered(i, offset) : Named(i % Movies, offset);

    private object Named(int i, long offset) => new
    {
        ratingKey = i.ToString(), key = $"/library/metadata/{i}", type = "movie", title = _films![i].Title, year = _films[i].Year, summary = _films[i].Summary, tagline = _films[i].Tagline,
        thumb = $"/library/metadata/{i}/thumb/1", originallyAvailableAt = $"{_films[i].Year}-{i % 12 + 1:00}-{i % 28 + 1:00}", art = $"/library/metadata/{i}/art/1", duration = 6_480_000 + i * 263_000 % 3_900_000, viewOffset = offset, contentRating = _films[i].Rated,
        Image = Lettering(i), Chapter = Chapters(60_000), Extras = Trailer(i),
        audienceRating = _films[i].Imdb, audienceRatingImage = "imdb://image.rating", rating = _films[i].Tomatoes, ratingImage = "rottentomatoes://image.rating.ripe",
        Genre = _films[i].Genres.Select(g => new { tag = g }).ToArray(), Media = OnlyHd && i % 4 != 0 ? Hd(i) : Media(true), guid = _films[i].Unmatched ? $"local://{i}" : $"plex://movie/{i}", Guid = OnlyHd ? new[] { new { id = $"tmdb://{9_000_000 + i}" } } : [],
        Director = new[] { new { id = 500, tag = "Ines Moreau" } },
        Role = Cast(),
    };

    private static object Numbered(int i, long offset) => new
    {
        ratingKey = i.ToString(), key = $"/library/metadata/{i}", type = "movie", title = $"{(i < 1000 ? "A" : "B")} Film Number {i}", year = 1950 + i % 75,
        summary = "A quiet harbour town wakes to find every clock stopped at the same minute. Two sisters set out along the coast to learn why, and who else noticed.",
        thumb = $"/library/metadata/{i}/thumb/1", art = $"/library/metadata/{i}/art/1", duration = Networks ? 4_800_000 + i * 263_000 % 3_900_000 : 60_000, viewOffset = offset / 100,
        viewCount = i % 5 == 0 ? 1 : 0, contentRating = "PG-13", audienceRating = 5 + i * 7 % 50 / 10.0, audienceRatingImage = "imdb://image.rating",
        rating = i % 3 == 0 ? 9.3 : (double?)null, ratingImage = "rottentomatoes://image.rating.ripe",
        Genre = new[] { new { tag = i % 2 == 0 ? "Drama" : "Comedy" }, new { tag = "Mystery" } }, Media = i == Dubbed ? InItalian : Media(files: i == 7 ? 7 : 0), Country = i == Dubbed ? new[] { new { tag = "United States of America" } } : null, tagline = "Every clock tells the same lie.",
        Image = Lettering(i), Chapter = Chapters(60_000), Extras = Trailer(i),
        guid = $"plex://movie/{i}", Guid = new[] { new { id = $"imdb://tt{i}" }, new { id = $"tmdb://{i}" } },
        Director = new[] { new { id = 500, tag = "Ines Moreau" } },
        Role = Cast(),
    };

    /// <summary>FAKE_HD=1 has most of the named films only in 1080p, and gives them numbers that something can download them by.</summary>
    private static readonly bool OnlyHd = Environment.GetEnvironmentVariable("FAKE_HD") == "1";
    /// <summary>The first season of the series then, as people's old ones are: a few episodes better than the others.</summary>
    private static object[] Low(int e) => [new { videoResolution = e < 9 ? "480" : "720", width = e < 9 ? 720 : 1280, height = e < 9 ? 404 : 720, bitrate = 1500, videoCodec = "h264", audioCodec = "aac", audioChannels = 2, Part = new[] { new { id = 1, key = "/library/parts/1/0/low.mkv" } } }];
    private static object[] Hd(int i) => [new { videoResolution = i % 3 == 0 ? "720" : "1080", width = 1920, height = 1080, bitrate = 8000, videoCodec = "h264", audioCodec = "aac", audioChannels = 2, Part = new[] { new { id = 1, key = "/library/parts/1/0/low.mkv", size = 4_000_000_000L + i * 900_000_000L } } }];

    /// <param name="files">So many more subtitles beside the film, from 20 on. 23 is the chosen one.</param>
    /// <summary>Its films have no HDR. FAKE_SDR=1 does that too.</summary>
    public bool Sdr { get; init; } = Environment.GetEnvironmentVariable("FAKE_SDR") == "1";
    [ThreadStatic] private static bool t_sdr; // Of the one that answers now.
    [ThreadStatic] private static bool t_pictures; // Of the one that answers now.
    private static bool Plain => t_sdr;
    /// <summary>FAKE_NO_CURVE=8 is a film without HDR whose file has 8 bits and says nothing of its colours.</summary>
    private static readonly string? NoCurve = Environment.GetEnvironmentVariable("FAKE_NO_CURVE");

    private static object[] Media(bool english = false, int files = 0) =>
    [
        new { videoResolution = "1080", width = 1920, height = 1080, bitrate = 8000, videoCodec = "h264", audioCodec = "aac", audioChannels = 2,
            Part = new[] { new { id = 1, key = "/library/parts/1/0/low.mkv" } } },
        new { videoResolution = "4k", width = 3840, height = 2160, bitrate = "60000", videoCodec = "hevc", audioCodec = "truehd", audioChannels = 8,
            Part = new[] { new { id = 2, key = "/library/parts/2/0/file.mkv", indexes = "sd", Stream = (object[])[
                new { id = 10, streamType = 1, index = 0, codec = "hevc", bitDepth = t_sdr && NoCurve is { } bits ? int.Parse(bits) : 10, colorTrc = Plain ? NoCurve is null ? "bt709" : null : "smpte2084", DOVIPresent = Plain ? "0" : "1", DOVIProfile = Environment.GetEnvironmentVariable("FAKE_DV5") == "1" ? 5 : 8, frameRate = 23.976, selected = true },
                new { id = 11, streamType = 2, index = 1, codec = "truehd", channels = 8, displayTitle = "English (TRUEHD 7.1)", extendedDisplayTitle = "TrueHD Atmos 7.1 (English)", selected = english },
                new { id = 12, streamType = 2, index = 2, codec = "ac3", channels = 6, displayTitle = "French (AC3 5.1)", selected = !english },
                new { id = 13, streamType = 3, index = 3, codec = t_pictures ? "pgs" : "srt", languageCode = "eng", displayTitle = t_pictures ? "English (PGS)" : "English (SRT)" },
                new { id = 14, streamType = 3, codec = "srt", key = "/library/streams/14", displayTitle = "German (SRT External)" },
                .. Enumerable.Range(20, files).Select(n => (object)new { id = n, streamType = 3, codec = "srt", key = $"/library/streams/{n}", displayTitle = $"File {n}", selected = n == 23 })] } } },
    ];

    /// <summary>The number of a film whose file begins in Italian, and has English behind it.</summary>
    public const int Dubbed = 58;
    private static object[] InItalian =>
    [
        new { videoResolution = "4k", width = 3840, height = 2160, bitrate = "60000", videoCodec = "hevc", audioCodec = "eac3", audioChannels = 6, Part = new[] { new { id = 3, key = "/library/parts/3/0/file.mkv", Stream = (object[])[
            new { id = 30, streamType = 1, index = 0, codec = "hevc", colorTrc = Plain ? "bt709" : "smpte2084", frameRate = 23.976, selected = true },
            new { id = 31, streamType = 2, index = 1, codec = "eac3", channels = 6, language = "Italiano", languageTag = "it", languageCode = "ita", displayTitle = "Italiano (EAC3 5.1)", selected = true },
            new { id = 32, streamType = 2, index = 2, codec = "eac3", channels = 6, language = "English", languageTag = "en", languageCode = "eng", displayTitle = "English (EAC3 5.1)" }] } } },
    ];

    private static object[] Lettering(int i) => [new { type = "coverPoster", url = $"/library/metadata/{i}/thumb/1" }, new { type = "clearLogo", url = $"/library/metadata/{i}/clearLogo/1" }];

    private static object[] Chapters(long length) =>
        Enumerable.Range(0, 6).Select(i => (object)(i == 0 ? new { index = 1, tag = "Low tide", startTimeOffset = 0L, endTimeOffset = length / 6 } : new { index = i + 1, startTimeOffset = length * i / 6, endTimeOffset = length * (i + 1) / 6 })).ToArray();

    private static object Trailer(int i) => new { size = 2, Metadata = new[] { Clip(i, "trailer", "Official trailer"), Clip(i, "behindTheScenes", "Making the sea") } };

    private static object Clip(int i, string kind, string name) => new
    {
        ratingKey = $"{90_000 + i}", key = $"/library/metadata/{90_000 + i}", type = "clip", subtype = kind, title = name, duration = 137_000, thumb = $"/library/metadata/{i}/art/1",
        Media = new[] { new { width = 1920, height = 1080, Part = new[] { new { id = 7, key = "/library/parts/7/0/trailer.mkv" } } } },
    };

    private static object[] Cast() =>
    [
        new { id = 501, tag = "Clara Vance", role = "Edith" }, new { id = 502, tag = "Tom Okafor", role = "The harbour master" }, new { id = 503, tag = "June Park", role = "Nell" },
        new { id = 504, tag = "Idris Hale", role = "The ferryman" }, new { id = 505, tag = "Mara Lindqvist", role = "Aunt Sigrid" }, new { id = 506, tag = "Owen Achebe", role = "Pilot" }, new { id = 507, tag = "Rosa Delmar", role = "The painter" },
    ];

    private static object Show() => new
    {
        Image = Lettering(5000), Role = Cast(), Extras = Trailer(5000), Genre = new[] { new { tag = "Mystery" }, new { tag = "Drama" } },
        ratingKey = "5000", key = "/library/metadata/5000/children", type = "show", title = "The Long Signal", guid = "plex://show/5000", Guid = new[] { new { id = "tmdb://1399" } }, leafCount = 30, viewedLeafCount = 11, audienceRating = "8.4", audienceRatingImage = "themoviedb://image.rating",
        thumb = "/library/metadata/5000/thumb/1", art = "/library/metadata/5000/art/1", summary = "A radio crew follows a message that has been repeating since 1962.",
    };

    /// <summary>FAKE_NETWORKS=1 has series that once were on networks, by their names only, for the providers of cable TV. Their episodes last 22 minutes.</summary>
    private static readonly bool Networks = Environment.GetEnvironmentVariable("FAKE_NETWORKS") == "1";
    private static readonly (string Title, int Year, string Studio, string Rated, string Genre)[] OnNetworks =
    [
        ("Rugrats", 1991, "Nickelodeon", "TV-Y", "Animation"), ("Doug", 1991, "Nickelodeon", "TV-Y", "Animation"), ("Hey Arnold!", 1996, "Nickelodeon", "TV-Y7", "Animation"), ("SpongeBob SquarePants", 1999, "Nickelodeon", "TV-Y7", "Animation"),
        ("I Love Lucy", 1951, "CBS", "TV-G", "Comedy"), ("Bewitched", 1964, "ABC", "TV-G", "Comedy"), ("Seinfeld", 1989, "NBC", "TV-PG", "Comedy"), ("Friends", 1994, "NBC", "TV-14", "Comedy"), ("Frasier", 1993, "NBC", "TV-PG", "Comedy"),
        ("The X-Files", 1993, "FOX", "TV-14", "Science Fiction"), ("The Simpsons", 1989, "FOX", "TV-PG", "Animation"), ("Everybody Loves Raymond", 1996, "CBS", "TV-PG", "Comedy"), ("Home Improvement", 1991, "ABC", "TV-PG", "Comedy"), ("Dexter's Laboratory", 1996, "Cartoon Network", "TV-Y7", "Animation"),
        ("South Park", 1997, "Comedy Central", "TV-MA", "Animation"), ("Buffy the Vampire Slayer", 1997, "The WB", "TV-14", "Fantasy"), ("The Office (US)", 2005, "NBC", "TV-14", "Comedy"), ("House", 2004, "FOX", "TV-14", "Drama"), ("Lost", 2004, "ABC", "TV-14", "Drama"), ("Kim Possible", 2002, "Disney Channel", "TV-Y7", "Animation"),
        ("Dallas", 1978, "CBS", "TV-PG", "Drama"), ("Cheers", 1982, "NBC", "TV-PG", "Comedy"), ("Happy Days", 1974, "ABC", "TV-G", "Comedy"), ("The A-Team", 1983, "NBC", "TV-PG", "Action"), ("Star Trek", 1966, "NBC", "TV-PG", "Science Fiction"),
    ];
    private static object Network(int i) => new
    {
        ratingKey = $"{700_000 + i}", key = $"/library/metadata/{700_000 + i}/children", type = "show", title = OnNetworks[i].Title, year = OnNetworks[i].Year, studio = OnNetworks[i].Studio, contentRating = OnNetworks[i].Rated, guid = $"plex://show/{700_000 + i}",
        leafCount = 40, thumb = $"/library/metadata/{i}/thumb/1", art = $"/library/metadata/{i}/art/1", summary = "A stand-in for a series.", Genre = new[] { new { tag = OnNetworks[i].Genre } },
    };
    private static object NetworkEpisode(int i, int e) => new
    {
        ratingKey = $"{8_000_000 + i * 100 + e}", key = $"/library/metadata/{8_000_000 + i * 100 + e}", type = "episode", title = $"Part {e + 1}", guid = $"plex://episode/{8_000_000 + i * 100 + e}", index = e % 10 + 1, parentIndex = e / 10 + 1, year = OnNetworks[i].Year,
        parentTitle = $"Season {e / 10 + 1}", grandparentTitle = OnNetworks[i].Title, grandparentRatingKey = $"{700_000 + i}", art = $"/library/metadata/{i}/art/1", thumb = $"/library/metadata/{i}/thumb/1", summary = "A stand-in for an episode.",
        Chapter = Chapters(1_320_000), duration = 1_320_000, Media = Media(),
    };

    private static object Season(int n) => new
    {
        ratingKey = $"{5000 + n}", key = $"/library/metadata/{5000 + n}/children", type = "season", title = $"Season {n}", index = n,
        parentRatingKey = "5000", parentTitle = "The Long Signal", thumb = "/library/metadata/5000/thumb/1", leafCount = 10, viewedLeafCount = 1,
    };

    private object Episode(int s, int e, long offset = 0) => new
    {
        ratingKey = $"{6000 + s * 100 + e}", key = $"/library/metadata/{6000 + s * 100 + e}", type = "episode", title = $"Part {e}", guid = $"plex://episode/{6000 + s * 100 + e}", index = e, parentIndex = s,
        parentTitle = $"Season {s}", grandparentTitle = "The Long Signal", grandparentRatingKey = "5000", parentRatingKey = $"{5000 + s}",
        thumb = $"/library/metadata/{6000 + s * 100 + e}/thumb/1", grandparentThumb = "/library/metadata/5000/thumb/1",
        art = "/library/metadata/5000/art/1", summary = "The crew follows the signal inland, and finds a station that was never on any map.",
        Image = Lettering(5000), Chapter = Chapters(60_000),
        Marker = new[] { new { type = "intro", startTimeOffset = 4_000, endTimeOffset = 20_000 }, new { type = "credits", startTimeOffset = 50_000, endTimeOffset = 60_000 } },
        duration = _films is null ? 60_000 : 2_820_000, viewOffset = offset / 100, viewCount = _seen.TryGetValue(6000 + s * 100 + e, out var seen) ? seen ? 1 : 0 : s * 10 + e <= 21 ? 1 : 0, Media = OnlyHd && s == 1 ? Low(e) : Media(),
    };

    private static void Container(HttpListenerContext c, object o) => Json(c, new { MediaContainer = o });
    private static void Json(HttpListenerContext c, object o) => Bytes(c, JsonSerializer.SerializeToUtf8Bytes(o), "application/json");

    private static void Bytes(HttpListenerContext c, byte[] b, string type)
    {
        c.Response.ContentType = type;
        c.Response.ContentLength64 = b.Length;
        c.Response.OutputStream.Write(b);
        c.Response.Close();
    }

    /// <summary>FAKE_SLOW=900 lets only so many kilobytes of a film through in a second, for all who watch it together, as a slow line does.</summary>
    private static readonly int Slow = int.TryParse(Environment.GetEnvironmentVariable("FAKE_SLOW"), out var kb) ? kb : 0;
    private static readonly Lock Line = new();
    private static double _free;
    private static void Wait(int bytes)
    {
        if (Slow == 0) return;
        double until;
        lock (Line) until = _free = Math.Max(_free, Environment.TickCount64) + bytes / (Slow * 1.024);
        if (until - Environment.TickCount64 is > 1 and var ms) Thread.Sleep((int)ms);
    }

    private static void File_(HttpListenerContext c, string file)
    {
        using var f = File.OpenRead(file);
        long from = 0, to = f.Length - 1;
        if (c.Request.Headers["Range"] is { } range)
        {
            var p = range["bytes=".Length..].Split('-');
            from = long.Parse(p[0]);
            if (p[1].Length > 0) to = Math.Min(to, long.Parse(p[1]));
            c.Response.StatusCode = 206;
            c.Response.AddHeader("Content-Range", $"bytes {from}-{to}/{f.Length}");
        }
        c.Response.AddHeader("Accept-Ranges", "bytes");
        c.Response.ContentType = "video/x-matroska";
        c.Response.ContentLength64 = to - from + 1;
        f.Position = from;
        var buffer = new byte[Slow > 0 ? 1 << 14 : 1 << 16];
        for (var left = to - from + 1; left > 0;)
        {
            var n = f.Read(buffer, 0, (int)Math.Min(left, buffer.Length));
            Wait(n);
            c.Response.OutputStream.Write(buffer, 0, n);
            left -= n;
        }
        c.Response.Close();
    }

    public void Dispose() => _listener.Close();
}
