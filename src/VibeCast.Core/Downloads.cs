using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;

namespace VibeCast.Core;

/// <summary>A film or series of Reelhound, from TMDB through Overseerr, or of Plex's catalog online. Type is "movie" or "tv".</summary>
public sealed class FoundTitle
{
    public string Type { get; set; } = "";
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Year { get; set; } = "";
    public string Overview { get; set; } = "";
    public string? Poster { get; set; }
    public string? Backdrop { get; set; }
    public double Rating { get; set; }
    public List<string> Genres { get; set; } = [];
    /// <summary>"available", "partial", "requested" or "none".</summary>
    public string State { get; set; } = "none";
    /// <summary>Its key in the Plex server that Overseerr knows, when it is there.</summary>
    public string? PlexKey { get; set; }
    // Only in the details of one title.
    public string? Tagline { get; set; }
    public int Minutes { get; set; }
    public int Seasons { get; set; }
    public List<DownloadOption>? Options { get; set; }
    public DownloadProgress? Progress { get; set; }

    // Set for a title of Plex's own catalog online, which needs no Reelhound.
    /// <summary>Its number in Plex's catalog online, such as "5d7768d37a53e9001e6da007".</summary>
    [JsonIgnore] public string? PlexId { get; set; }
    /// <summary>Whole addresses of its pictures, instead of TMDB file names.</summary>
    [JsonIgnore] public string? PosterUrl { get; set; }
    [JsonIgnore] public string? BackdropUrl { get; set; }
    /// <summary>Who rated it, such as "rottentomatoes://image.rating.upright".</summary>
    [JsonIgnore] public string? RatingImage { get; set; }
    /// <summary>Its first day out, such as "2026-12-23".</summary>
    [JsonIgnore] public string? Released { get; set; }
    /// <summary>Not a title but the way to connect Reelhound, in the rows of Discover.</summary>
    [JsonIgnore] public bool IsLink => Type == "link";

    /// <summary>The day it comes out, such as "Dec 23", while that is still to come.</summary>
    [JsonIgnore] public string? Coming => DateTime.TryParseExact(Released, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
        && d.Date > DateTime.Today ? d.ToString(d.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture) : null;

    /// <summary>The line under its name in a row.</summary>
    [JsonIgnore] public string Note => Progress is { } p ? p.Short : State switch
    {
        "available" => "In your Plex", "partial" => "Partly in your Plex", "requested" => "Requested", _ => Coming ?? Year,
    };

    /// <summary>Looks like a title of Plex, so the rows and pages can show it.</summary>
    public PlexItem ToItem() => new()
    {
        RatingKey = PlexId is not null ? $"plex:{PlexId}" : $"tmdb:{Type}:{Id}", Type = Type == "tv" ? "show" : "movie", Title = Title, Year = int.TryParse(Year, out var y) ? y : null,
        Summary = Overview, Thumb = PosterUrl ?? Picture(Poster, "w500"), Art = BackdropUrl ?? Picture(Backdrop, "w1280"), AudienceRating = Rating > 0 ? Rating : null,
        AudienceRatingImage = RatingImage ?? "themoviedb://image.rating", Genre = Genres.Select(g => new PlexTag { Tag = g }).ToList(), Found = this,
    };

    /// <summary>A picture of TMDB. The bot only names the file, so it can never send VibeCast elsewhere.</summary>
    public static string? Picture(string? file, string size) =>
        file is { Length: > 1 and < 100 } && file[0] == '/' && file.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
            ? $"https://image.tmdb.org/t/p/{size}{file}" : null;
}

public sealed record DownloadOption(string Id, string Label);

/// <summary>Where a request stands. Percent is from 0 to 1, Eta in Unix seconds.</summary>
public sealed class DownloadProgress
{
    public string Type { get; set; } = "";
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Year { get; set; } = "";
    public string? Poster { get; set; }
    /// <summary>"pending", "searching", "stalled", "downloading", "importing" or "partial".</summary>
    public string Stage { get; set; } = "";
    public string? Queue { get; set; }
    public double? Percent { get; set; }
    public long? Eta { get; set; }
    public string? Quality { get; set; }

    [JsonIgnore] public string Short => Stage switch
    {
        "downloading" => Queue switch { "paused" => "Paused", "queued" => "Queued", _ => $"Downloading {Percent ?? 0:0%}" },
        "pending" => "Waiting for approval", "searching" => "Looking for a copy", "stalled" => "No copy found yet", "importing" => "Adding to Plex", "partial" => "Partly in your Plex",
        _ => Stage,
    };

    /// <summary>Everything about it in one line.</summary>
    public string Describe(long now)
    {
        var parts = new List<string> { Short };
        if (Stage == "downloading" && Queue is null or "downloading" && Eta is { } eta && eta > now) parts.Add("about " + Left(eta - now) + " left");
        if (!string.IsNullOrEmpty(Quality)) parts.Add(Quality);
        if (Queue == "problem") parts.Add("the download client reports a problem");
        return string.Join("   ·   ", parts);
    }

    private static string Left(long s) => s < 90 ? "a minute" : s < 5400 ? $"{(s + 30) / 60} minutes" : s < 172800 ? $"{(s + 1800) / 3600} hours" : $"{(s + 43200) / 86400} days";

    public PlexItem ToItem() => new FoundTitle { Type = Type, Id = Id, Title = Title, Year = Year, Poster = Poster, State = "requested", Progress = this }.ToItem();
}

public sealed record FoundRow(string Id, string Title, List<FoundTitle> Items);
public sealed record FoundHome(string? PlexServer, List<FoundRow> Rows);
public sealed record FoundList(List<FoundTitle> Items);
public sealed record ProgressList(List<DownloadProgress> Items);
/// <summary>A title that was watched, by its TMDB number, or by its name for another service.</summary>
public sealed record Seed(string? Type, int? Id, string? Title);
public sealed record SeedList(List<Seed> Seeds);
public sealed record Hello(string Name, int Api);
public sealed record PairAsk(string Code, string Name);
public sealed record PairAnswer(string Token);
public sealed record ActAsk(string Option);
public sealed record Problem(string? Error);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(FoundHome))]
[JsonSerializable(typeof(FoundList))]
[JsonSerializable(typeof(FoundTitle))]
[JsonSerializable(typeof(ProgressList))]
[JsonSerializable(typeof(SeedList))]
[JsonSerializable(typeof(Hello))]
[JsonSerializable(typeof(PairAsk))]
[JsonSerializable(typeof(PairAnswer))]
[JsonSerializable(typeof(ActAsk))]
[JsonSerializable(typeof(Problem))]
public sealed partial class DownloadsJson : JsonSerializerContext;

/// <summary>
/// Reelhound, the Discord bot for Overseerr (github.com/channelcat2/overseerr-discord-bot), which finds new films and series and fetches them into Plex.
/// The connection is encrypted, and only goes to the certificate seen when it was paired. The token is only sent there.
/// When its computer gets a new address, it is looked for where Plex is now, and kept only if it shows that same certificate.
/// </summary>
public sealed class Downloads : IDisposable
{
    /// <summary>What the bot is called on the screen.</summary>
    public const string Name = "Reelhound";
    public const int Port = 30052;
    private readonly HttpClient _http;
    private string? _token;

    /// <summary>Such as 192.168.1.20:30052.</summary>
    public string Address { get; private set; }
    /// <summary>Where else the bot may be now, such as where Plex was found. Asked when the address stops answering.</summary>
    public Func<string?>? Elsewhere { get; set; }
    /// <summary>After the bot answered at another address, which is then Address.</summary>
    public event Action? Moved;
    /// <summary>The SHA-256 of the bot's certificate. Taken from the first answer when it was not known yet.</summary>
    public string? Pin { get; private set; }

    public Downloads(string address, string? pin, string? token = null)
    {
        (Address, Pin, _token) = (address, pin, token);
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(4), PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2), AutomaticDecompression = DecompressionMethods.All,
            SslOptions = { RemoteCertificateValidationCallback = (_, certificate, _, _) => Trust(certificate) },
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
    }

    private bool Trust(X509Certificate? certificate)
    {
        if (certificate is null) return false;
        var seen = Convert.ToHexString(certificate.GetCertHash(HashAlgorithmName.SHA256));
        lock (_http)
        {
            Pin ??= seen; // Only before pairing, which is what makes it the one.
            return Pin == seen;
        }
    }

    public void Authorize(string token) => _token = token;

    /// <summary>Where the bot may be first: on the computer that has Plex, which is where both often live.</summary>
    public static List<string> Guess(string? plexAddress) => HostOf(plexAddress) is { } host ? [WithPort(host)] : [];

    /// <summary>
    /// Every computer of the home network that has the bot's port open, so nobody has to type an address: the neighbours of this PC
    /// on each private network it is on, and the private networks it reaches through a tunnel such as WireGuard. At most a few thousand.
    /// </summary>
    public static async Task<List<string>> ScanAsync(CancellationToken ct = default)
    {
        var nets = new List<(uint Net, int Bits)>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var a in n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.Address)))
                nets.Add((Number(a.Address) & 0xFFFFFF00, 24));
        }
        nets.AddRange(Routes().Where(r => r.Bits is >= 22 and <= 24 && IsPrivate(ToAddress(r.Net))));
        var hosts = new List<IPAddress>();
        var own = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).ToHashSet();
        foreach (var (net, bits) in nets.Distinct())
            for (uint i = 1; i < (1u << (32 - bits)) - 1 && hosts.Count < 4096; i++)
                if (ToAddress(net + i) is var h && !own.Contains(h) && !hosts.Contains(h)) hosts.Add(h);
        using var gate = new SemaphoreSlim(256);
        var open = await Task.WhenAll(hosts.Select(async h =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                wait.CancelAfter(TimeSpan.FromMilliseconds(600));
                await s.ConnectAsync(h, Port, wait.Token).ConfigureAwait(false);
                return h.ToString();
            }
            catch (Exception e) when (e is SocketException || e is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
            finally { gate.Release(); }
        })).ConfigureAwait(false);
        return open.OfType<string>().Select(WithPort).ToList();
    }

    private static uint Number(IPAddress a) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(a.GetAddressBytes());
    private static IPAddress ToAddress(uint n)
    {
        var b = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b, n);
        return new IPAddress(b);
    }

    /// <summary>The networks of Windows' routing table, such as 192.168.1.0/24 through a tunnel. Empty elsewhere.</summary>
    private static List<(uint Net, int Bits)> Routes()
    {
        if (!OperatingSystem.IsWindows()) return [];
        var size = 0;
        if (GetIpForwardTable(0, ref size, false) != 122 || size <= 0) return []; // 122: the buffer is too small, which tells its size.
        var table = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
        try
        {
            if (GetIpForwardTable(table, ref size, false) != 0) return [];
            var count = System.Runtime.InteropServices.Marshal.ReadInt32(table);
            var routes = new List<(uint, int)>();
            for (var i = 0; i < count; i++)
            {
                var row = table + 4 + i * 56; // MIB_IPFORWARDROW: 14 numbers of 4 bytes, the first two the network and its mask.
                var net = (uint)IPAddress.NetworkToHostOrder(System.Runtime.InteropServices.Marshal.ReadInt32(row));
                var mask = (uint)IPAddress.NetworkToHostOrder(System.Runtime.InteropServices.Marshal.ReadInt32(row + 4));
                routes.Add((net & mask, System.Numerics.BitOperations.PopCount(mask)));
            }
            return routes;
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(table); }
    }

    [System.Runtime.InteropServices.DllImport("iphlpapi.dll")]
    private static extern int GetIpForwardTable(nint table, ref int size, bool order);

    internal static bool IsPrivate(IPAddress a) => a.GetAddressBytes() switch
    {
        [10, ..] or [192, 168, ..] => true,
        [172, var s, ..] => s is >= 16 and < 32,
        _ => false,
    };

    /// <summary>The address of the Plex server, also from one of plex.direct, such as 192-168-1-20.abc.plex.direct.</summary>
    public static string? HostOf(string? plexAddress)
    {
        if (!Uri.TryCreate(plexAddress, UriKind.Absolute, out var u)) return null;
        var host = u.Host;
        if (host.EndsWith(".plex.direct", StringComparison.OrdinalIgnoreCase) && host.Split('.')[0].Replace('-', '.') is var dotted && IPAddress.TryParse(dotted, out _)) host = dotted;
        return IPAddress.TryParse(host, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? host : null;
    }

    public static string WithPort(string host) => host.Contains(':') ? host : $"{host}:{Port}";

    /// <summary>With its length, not in chunks, which every server reads.</summary>
    private static Func<HttpContent> Body<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value, type);
        return () => new ByteArrayContent(bytes) { Headers = { ContentType = new("application/json") } };
    }

    private Func<string, HttpRequestMessage> Ask(HttpMethod method, string path, Func<HttpContent>? body = null) => address =>
    {
        var r = new HttpRequestMessage(method, new Uri($"https://{address}/{path}")) { Content = body?.Invoke() };
        if (_token is not null) r.Headers.Authorization = new("Bearer", _token);
        return r;
    };

    /// <summary>
    /// Sends to Address, or, when nothing answers there, once to where the bot may be now. The certificate check still
    /// applies there, so the token never goes to anything but the paired bot.
    /// </summary>
    private async Task<HttpResponseMessage> Exchange(Func<string, HttpRequestMessage> make, CancellationToken ct)
    {
        var address = Address;
        try
        {
            using var r = make(address);
            return await _http.SendAsync(r, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && Unreachable(e) && Pin is not null
                                  && Elsewhere?.Invoke() is { } other && WithPort(other) is var moved && moved != address)
        {
            using var r = make(moved);
            var res = await _http.SendAsync(r, ct).ConfigureAwait(false);
            Address = moved;
            Moved?.Invoke();
            return res;
        }
    }

    /// <summary>Nothing answered, as opposed to the wrong thing answering, which is never retried elsewhere.</summary>
    internal static bool Unreachable(Exception e) => e switch
    {
        HttpRequestException { StatusCode: null, InnerException: not System.Security.Authentication.AuthenticationException } => true,
        TaskCanceledException => true, // The client's own timeout.
        _ => false,
    };

    private async Task<T> Send<T>(Func<string, HttpRequestMessage> request, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type, CancellationToken ct)
    {
        using (var res = await Exchange(request, ct).ConfigureAwait(false))
        {
            if (res.StatusCode == HttpStatusCode.Unauthorized) throw new HttpRequestException("Not paired", null, res.StatusCode);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync(type, ct).ConfigureAwait(false) ?? throw new HttpRequestException("Empty answer");
        }
    }

    /// <summary>Checks that the bot is there. Learns its certificate when it is not known yet.</summary>
    public async Task HelloAsync(CancellationToken ct = default)
    {
        var hello = await Send(Ask(HttpMethod.Get, "v1/hello"), DownloadsJson.Default.Hello, ct).ConfigureAwait(false);
        if (hello.Name != "overseerr-discord-bot" || hello.Api < 1) throw new HttpRequestException("Something else answered there");
    }

    /// <summary>The token for this PC, or null when the code is wrong or too old.</summary>
    public async Task<string?> PairAsync(string code, string name, CancellationToken ct = default)
    {
        using var res = await Exchange(Ask(HttpMethod.Post, "v1/pair", Body(new PairAsk(code, name), DownloadsJson.Default.PairAsk)), ct).ConfigureAwait(false);
        if (res.StatusCode == HttpStatusCode.Forbidden) return null;
        res.EnsureSuccessStatusCode();
        var token = (await res.Content.ReadFromJsonAsync(DownloadsJson.Default.PairAnswer, ct).ConfigureAwait(false))?.Token;
        if (token is not null) _token = token;
        return token;
    }

    public Task<FoundHome> HomeAsync(CancellationToken ct = default) => Send(Ask(HttpMethod.Get, "v1/home"), DownloadsJson.Default.FoundHome, ct);

    public async Task<List<FoundTitle>> RecommendAsync(List<Seed> seeds, CancellationToken ct = default) =>
        (await Send(Ask(HttpMethod.Post, "v1/recommend", Body(new SeedList(seeds), DownloadsJson.Default.SeedList)), DownloadsJson.Default.FoundList, ct).ConfigureAwait(false)).Items;

    public async Task<List<DownloadProgress>> ProgressAsync(CancellationToken ct = default) =>
        (await Send(Ask(HttpMethod.Get, "v1/progress"), DownloadsJson.Default.ProgressList, ct).ConfigureAwait(false)).Items;

    public Task<FoundTitle> TitleAsync(string type, int id, CancellationToken ct = default) =>
        Send(Ask(HttpMethod.Get, $"v1/title/{Kind(type)}/{id}"), DownloadsJson.Default.FoundTitle, ct);

    /// <summary>Does one of the title's options. Says why not, or null when it was done.</summary>
    public async Task<string?> ActAsync(string type, int id, string option, CancellationToken ct = default)
    {
        using var res = await Exchange(Ask(HttpMethod.Post, $"v1/title/{Kind(type)}/{id}", Body(new ActAsk(option), DownloadsJson.Default.ActAsk)), ct).ConfigureAwait(false);
        if (res.IsSuccessStatusCode) return null;
        if (res.StatusCode == HttpStatusCode.Conflict) return "That is no longer on offer. Somebody may have asked for it already.";
        if (res.StatusCode == HttpStatusCode.Unauthorized) throw new HttpRequestException("Not paired", null, res.StatusCode);
        try { return (await res.Content.ReadFromJsonAsync(DownloadsJson.Default.Problem, ct).ConfigureAwait(false))?.Error ?? $"{Name} said no."; }
        catch (System.Text.Json.JsonException) { return $"{Name} said no."; }
    }

    private static string Kind(string type) => type is "tv" or "show" ? "tv" : "movie";

    /// <summary>What went wrong, in words for the screen.</summary>
    public static string Why(Exception e) => e switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => $"{Name} no longer knows this PC. Connect it again under Settings > Apps > {Name}.",
        HttpRequestException { InnerException: System.Security.Authentication.AuthenticationException } => $"Something else answered at {Name}'s address, so VibeCast did not trust it.",
        HttpRequestException { StatusCode: HttpStatusCode.BadGateway } => $"{Name} answered, but Overseerr, Sonarr or Radarr did not.",
        _ => $"Can't reach {Name}. Check that the computer it runs on is on.",
    };

    public void Dispose() => _http.Dispose();
}
