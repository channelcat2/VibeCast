using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace VibeCast.Tests;

/// <summary>A film with a name of its own, for the pictures of the site. The last one in the list is the series.</summary>
public sealed record Film(string Title, int Year, string[] Genres, string Tagline, string Summary, double Imdb, double Tomatoes, string Rated);

/// <summary>A small stand-in for Plex, so the client and the app can be tested without an account.</summary>
public sealed class FakePlex : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string? _media;
    private readonly Func<string, byte[]?>? _image;
    private readonly Film[]? _films;
    public int Movies { get; }
    public string Url { get; }
    public ConcurrentQueue<string> Requests { get; } = new();
    public int PinPollsBeforeToken { get; set; } = 2;
    public string MachineId { get; set; } = "machine-1";

    public FakePlex(int port = 0, int movies = 2500, string? media = null, Func<string, byte[]?>? image = null, Film[]? films = null)
    {
        if (port == 0)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
        }
        (Movies, _media, _image, _films) = (films?.Length - 1 ?? movies, media, image, films);
        Url = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _ = Loop();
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
            case "/api/v2/pins": Json(c, new { id = 42, code = "AB12", expiresIn = 900, authToken = (string?)null }); return;
            case "/api/v2/pins/42": Json(c, new { id = 42, code = "AB12", expiresIn = 900, authToken = PinPollsBeforeToken-- > 0 ? null : "account-token" }); return;
            case "/api/v2/user": Json(c, User(token!.StartsWith("switched-") ? token[9..] : "u1")); return;
            case "/api/v2/home/users": Json(c, new { id = 1, name = "Home", users = new[] { User("u1"), User("u2"), User("u3") } }); return;
            case "/api/v2/home/users/u1/switch" or "/api/v2/home/users/u2/switch" or "/api/v2/home/users/u3/switch":
                var id = path.Split('/')[5];
                if (c.Request.HttpMethod != "POST" || (id == "u3" && q["pin"] != "1234")) { c.Response.StatusCode = 401; c.Response.Close(); return; }
                Json(c, User(id, "switched-" + id));
                return;
            case "/identity": Container(c, new { size = 0, machineIdentifier = MachineId }); return;
            case "/library/sections":
                Container(c, new { size = 3, Directory = new object[] {
                    new { key = "1", type = "movie", title = "Films" }, new { key = "2", type = "show", title = "TV Shows" }, new { key = "3", type = "artist", title = "Music" } } });
                return;
            case "/hubs":
                Container(c, new { size = 4, Hub = new object[] {
                    new { title = "Continue Watching", hubIdentifier = "home.continue", Metadata = new[] { Movie(3, 1_500_000), Episode(1, 2, 600_000), Movie(7, 3_000_000) } },
                    new { title = "Recently Added Films", hubIdentifier = "home.movies.recent", Metadata = Enumerable.Range(10, _films is null ? 24 : Movies).Select(i => Movie(i)).ToArray() },
                    new { title = "Recently Added TV", hubIdentifier = "home.television.recent", Metadata = new object[] { Show(), Season(2) } },
                    new { title = "Playlists", hubIdentifier = "home.playlists", Metadata = new object[] { new { ratingKey = "900", type = "playlist", title = "Mix" } } } } });
                return;
            case "/hubs/search":
                Container(c, new { size = 3, Hub = q["query"] == "nothing" ? [] : new object[] {
                    new { title = "Movies", hubIdentifier = "movie", Metadata = q["query"]!.Contains("dune") ? [Dune()] : Enumerable.Range(20, 5).Select(i => Movie(i)).ToArray() },
                    new { title = "Actors", hubIdentifier = "actor", Directory = new[] { new { key = "/x", title = "Somebody" } } },
                    new { title = "Shows", hubIdentifier = "show", Metadata = new[] { Show() } } } });
                return;
            case "/library/sections/1/all":
                int start = int.Parse(q["X-Plex-Container-Start"]!), size = int.Parse(q["X-Plex-Container-Size"]!);
                Container(c, new { totalSize = Movies, Metadata = Enumerable.Range(start, Math.Max(0, Math.Min(size, Movies - start))).Select(i => Movie(i)).ToArray() });
                return;
            case "/library/sections/2/all": Container(c, new { totalSize = 1, Metadata = new[] { Show() } }); return;
            case "/library/sections/1/firstCharacter":
                Container(c, new { Directory = new object[] { new { key = "A", title = "A", size = 1000 }, new { key = "B", title = "B", size = "1500" } } });
                return;
            case "/library/metadata/5000": Container(c, new { Metadata = new[] { Show() } }); return;
            case "/library/metadata/5000/allLeaves":
                Container(c, new { Metadata = (from s in Enumerable.Range(1, 3) from e in Enumerable.Range(1, 10) select Episode(s, e)).ToArray() });
                return;
            case "/photo/:/transcode":
                if (_image?.Invoke(q["url"] + "|" + q["width"] + "|" + q["height"]) is { } img) Bytes(c, img, "image/jpeg");
                else { c.Response.StatusCode = 404; c.Response.Close(); }
                return;
            case "/library/streams/14":
                Bytes(c, Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:01:30,000\nExternal subtitle\n"), "text/plain");
                return;
            case "/:/timeline" or "/:/scrobble" or "/:/unscrobble": c.Response.Close(); return;
        }
        if (path.StartsWith("/library/parts/"))
        {
            if (c.Request.HttpMethod == "PUT") { c.Response.Close(); return; }
            if (_media is not null) { File_(c, _media); return; }
        }
        if (path.EndsWith("/related"))
        {
            var self = int.Parse(path.Split('/')[3]);
            Container(c, new { Hub = new object[] { new { title = "More Like This", Metadata = Enumerable.Range(40, _films is null ? 18 : Movies).Select(i => Movie(i)).Append(Movie(self)).ToArray() } } });
            return;
        }
        if (path.StartsWith("/library/metadata/") && int.TryParse(path[18..], out var key))
        {
            Container(c, new { Metadata = new[] { key >= 6000 ? Episode((key - 6000) / 100, (key - 6000) % 100) : Movie(key) } });
            return;
        }
        c.Response.StatusCode = 404;
        c.Response.Close();
    }

    private static object User(string id, string? token = null) =>
        new { id = id[1] - '0', uuid = id, title = id == "u1" ? "Alex" : id == "u2" ? "Sam" : "Robin", thumb = "", @protected = id == "u3", admin = id == "u1", authToken = token };

    /// <summary>A film that is also in the catalogue of the services, as the search of the home page finds it.</summary>
    private static object Dune() => new
    {
        ratingKey = "20", key = "/library/metadata/20", type = "movie", title = "Dune", year = 2021, thumb = "/library/metadata/20/thumb/1", art = "/library/metadata/20/art/1",
        duration = 9_300_000, Guid = new[] { new { id = "tmdb://438631" } },
    };

    private object Movie(int i, long offset = 0) => _films is null ? Numbered(i, offset) : Named(i % Movies, offset);

    private object Named(int i, long offset) => new
    {
        ratingKey = i.ToString(), key = $"/library/metadata/{i}", type = "movie", title = _films![i].Title, year = _films[i].Year, summary = _films[i].Summary, tagline = _films[i].Tagline,
        thumb = $"/library/metadata/{i}/thumb/1", art = $"/library/metadata/{i}/art/1", duration = 6_480_000 + i * 263_000, viewOffset = offset, contentRating = _films[i].Rated,
        audienceRating = _films[i].Imdb, audienceRatingImage = "imdb://image.rating", rating = _films[i].Tomatoes, ratingImage = "rottentomatoes://image.rating.ripe",
        Genre = _films[i].Genres.Select(g => new { tag = g }).ToArray(), Media = Media(true), guid = $"plex://movie/{i}",
        Director = new[] { new { tag = "Ines Moreau" } },
        Role = new[] { new { tag = "Clara Vance", role = "Edith" }, new { tag = "Tom Okafor", role = "The harbour master" }, new { tag = "June Park", role = "Nell" } },
    };

    private static object Numbered(int i, long offset) => new
    {
        ratingKey = i.ToString(), key = $"/library/metadata/{i}", type = "movie", title = $"{(i < 1000 ? "A" : "B")} Film Number {i}", year = 1950 + i % 75,
        summary = "A quiet harbour town wakes to find every clock stopped at the same minute. Two sisters set out along the coast to learn why, and who else noticed.",
        thumb = $"/library/metadata/{i}/thumb/1", art = $"/library/metadata/{i}/art/1", duration = 60_000, viewOffset = offset / 100,
        viewCount = i % 5 == 0 ? 1 : 0, contentRating = "PG-13", audienceRating = 5 + i * 7 % 50 / 10.0, audienceRatingImage = "imdb://image.rating",
        rating = i % 3 == 0 ? 9.3 : (double?)null, ratingImage = "rottentomatoes://image.rating.ripe",
        Genre = new[] { new { tag = i % 2 == 0 ? "Drama" : "Comedy" }, new { tag = "Mystery" } }, Media = Media(), tagline = "Every clock tells the same lie.",
        guid = $"plex://movie/{i}", Guid = new[] { new { id = $"imdb://tt{i}" }, new { id = $"tmdb://{i}" } },
        Director = new[] { new { tag = "Ines Moreau" } },
        Role = new[] { new { tag = "Clara Vance", role = "Edith" }, new { tag = "Tom Okafor", role = "The harbour master" }, new { tag = "June Park", role = "Nell" } },
    };

    private static object[] Media(bool english = false) =>
    [
        new { videoResolution = "1080", width = 1920, height = 1080, bitrate = 8000, videoCodec = "h264", audioCodec = "aac", audioChannels = 2,
            Part = new[] { new { id = 1, key = "/library/parts/1/0/low.mkv" } } },
        new { videoResolution = "4k", width = 3840, height = 2160, bitrate = "60000", videoCodec = "hevc", audioCodec = "truehd", audioChannels = 8,
            Part = new[] { new { id = 2, key = "/library/parts/2/0/file.mkv", Stream = new object[] {
                new { id = 10, streamType = 1, index = 0, codec = "hevc", colorTrc = "smpte2084", DOVIPresent = "1", DOVIProfile = 8, frameRate = 23.976, selected = true },
                new { id = 11, streamType = 2, index = 1, codec = "truehd", channels = 8, displayTitle = "English (TRUEHD 7.1)", extendedDisplayTitle = "TrueHD Atmos 7.1 (English)", selected = english },
                new { id = 12, streamType = 2, index = 2, codec = "ac3", channels = 6, displayTitle = "French (AC3 5.1)", selected = !english },
                new { id = 13, streamType = 3, index = 3, codec = "srt", displayTitle = "English (SRT)" },
                new { id = 14, streamType = 3, codec = "srt", key = "/library/streams/14", displayTitle = "German (SRT External)" } } } } },
    ];

    private static object Show() => new
    {
        ratingKey = "5000", key = "/library/metadata/5000/children", type = "show", title = "The Long Signal", Guid = new[] { new { id = "tmdb://1399" } }, leafCount = 30, viewedLeafCount = 11, audienceRating = "8.4", audienceRatingImage = "themoviedb://image.rating",
        thumb = "/library/metadata/5000/thumb/1", art = "/library/metadata/5000/art/1", summary = "A radio crew follows a message that has been repeating since 1962.",
    };

    private static object Season(int n) => new
    {
        ratingKey = $"{5000 + n}", key = $"/library/metadata/{5000 + n}/children", type = "season", title = $"Season {n}", index = n,
        parentRatingKey = "5000", parentTitle = "The Long Signal", thumb = "/library/metadata/5000/thumb/1", leafCount = 10, viewedLeafCount = 1,
    };

    private static object Episode(int s, int e, long offset = 0) => new
    {
        ratingKey = $"{6000 + s * 100 + e}", key = $"/library/metadata/{6000 + s * 100 + e}", type = "episode", title = $"Part {e}", index = e, parentIndex = s,
        parentTitle = $"Season {s}", grandparentTitle = "The Long Signal", grandparentRatingKey = "5000", parentRatingKey = $"{5000 + s}",
        thumb = $"/library/metadata/{6000 + s * 100 + e}/thumb/1", grandparentThumb = "/library/metadata/5000/thumb/1",
        art = "/library/metadata/5000/art/1", summary = "The crew follows the signal inland, and finds a station that was never on any map.",
        Marker = new[] { new { type = "intro", startTimeOffset = 4_000, endTimeOffset = 20_000 }, new { type = "credits", startTimeOffset = 50_000, endTimeOffset = 60_000 } },
        duration = 60_000, viewOffset = offset / 100, viewCount = s * 10 + e <= 21 ? 1 : 0, Media = Media(),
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

    private static void File_(HttpListenerContext c, string file)
    {
        using var f = File.OpenRead(file);
        long from = 0, to = f.Length - 1;
        if (c.Request.Headers["Range"] is { } range)
        {
            var p = range["bytes=".Length..].Split('-');
            from = long.Parse(p[0]);
            if (p[1].Length > 0) to = long.Parse(p[1]);
            c.Response.StatusCode = 206;
            c.Response.AddHeader("Content-Range", $"bytes {from}-{to}/{f.Length}");
        }
        c.Response.AddHeader("Accept-Ranges", "bytes");
        c.Response.ContentType = "video/x-matroska";
        c.Response.ContentLength64 = to - from + 1;
        f.Position = from;
        var buffer = new byte[1 << 16];
        for (var left = to - from + 1; left > 0;)
        {
            var n = f.Read(buffer, 0, (int)Math.Min(left, buffer.Length));
            c.Response.OutputStream.Write(buffer, 0, n);
            left -= n;
        }
        c.Response.Close();
    }

    public void Dispose() => _listener.Close();
}
