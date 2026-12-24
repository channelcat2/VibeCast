using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.RegularExpressions;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The free name on the internet by which phones reach this server, with a certificate that they trust. An admin gives the name and the token of DuckDNS
/// once, and then both stay up to date by themselves. VibeCasts don't use it: they know the server by the certificate it made itself.
/// </summary>
internal sealed partial class WebName : IDisposable
{
    public const string LetsEncrypt = "https://acme-v02.api.letsencrypt.org/directory", Duck = ".duckdns.org";
    private const string NoDuck = "DuckDNS isn't responding. Try again later.";
    private sealed record Kept(string Name, string Token);

    private readonly string _file, _certificate, _account, _acme;
    private readonly Func<IPAddress?> _ip;
    private readonly Func<string, string, CancellationToken, Task<bool>> _meets;
    private readonly HttpClient _http;
    /// <summary>How long the DNS gets to show what was put into it, how long lies between two looks, and how long after the first failure it is tried again.</summary>
    private readonly TimeSpan _shows, _between, _again;
    private readonly SemaphoreSlim _news = new(0);
    private readonly Lock _gate = new();
    private Kept? _kept;
    private SslStreamCertificateContext? _context;
    private DateTime _until, _from, _next;
    private IPAddress? _told;
    private string? _why;
    private int _failed;

    private volatile bool _atHome;

    /// <summary>Where phones find this server by its name. Null while that doesn't work: many routers let nobody in who comes from inside, and then phones at home need the address there.</summary>
    public string? Link(bool home, int port) => Host is { } host && (_atHome || !home) ? $"https://{host}:{port}" : null;

    /// <param name="meets">Whether this server is reached from here by the name, showing the certificate with this fingerprint.</param>
    public WebName(string folder, Func<IPAddress?> ip, Func<string, string, CancellationToken, Task<bool>> meets, HttpMessageHandler? net = null, string acme = LetsEncrypt, TimeSpan? pace = null)
    {
        (_file, _certificate, _account, _acme, _ip, _meets) = (Path.Combine(folder, "web-name.json"), Path.Combine(folder, "web-name.pfx"), Path.Combine(folder, "web-name.key"), acme, ip, meets);
        _http = new(net ?? new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 200_000 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("VibeCast-Server/1.0"); // Let's Encrypt wants one.
        (_shows, _between, _again) = pace is { } p ? (p, p, p) : (TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(3), TimeSpan.FromMinutes(15));
        try
        {
            if (File.Exists(_file)) _kept = JsonSerializer.Deserialize<Kept>(File.ReadAllBytes(_file));
            if (_kept is not null && File.Exists(_certificate)) Take();
        }
        catch (Exception e) when (e is JsonException or CryptographicException or IOException) { } // It is got again.
    }

    /// <summary>What admins see. The token is never given out again.</summary>
    public WebNameState? State
    {
        get
        {
            lock (_gate) return _kept is not { } k ? null : new(k.Name + Duck, Good ? WebNameState.Ready : _why is null ? WebNameState.Working : WebNameState.Failed, Good ? null : _why);
        }
    }
    private bool Good => _context is not null && _until > DateTime.UtcNow;
    /// <summary>The whole name, once phones can use it.</summary>
    public string? Host { get { lock (_gate) return _kept is { } k && Good ? k.Name + Duck : null; } }

    /// <summary>Whether a VibeCast that uses this address for the server is in the same home. Where it comes from doesn't say so: in a container everybody can seem to come from inside.</summary>
    public static bool Inside(string address) => IPAddress.TryParse(address, out var ip) && HomeNetwork.IsHome(ip);

    /// <summary>The certificate for whoever asks for that name, or null for everybody else.</summary>
    public SslStreamCertificateContext? For(string? asked) { lock (_gate) return _kept is { } k && Good && string.Equals(asked, k.Name + Duck, StringComparison.OrdinalIgnoreCase) ? _context : null; }

    /// <summary>The name alone, from however it was typed. Null when it can't be one.</summary>
    public static string? Clean(string? name)
    {
        name = name?.Trim().ToLowerInvariant() ?? "";
        if (name.StartsWith("https://")) name = name[8..]; else if (name.StartsWith("http://")) name = name[7..];
        name = name.TrimEnd('/');
        if (name.EndsWith(Duck)) name = name[..^Duck.Length];
        return Name().IsMatch(name) ? name : null;
    }

    /// <summary>Says what is wrong, or null when DuckDNS knows both. The certificate then comes in a minute or two.</summary>
    public async Task<string?> Set(string? name, string? token, CancellationToken stop)
    {
        if (Clean(name) is not { } good) return "That isn't a DuckDNS name. It has only letters, digits and hyphens.";
        if (!Guid.TryParseExact(token?.Trim(), "D", out var id)) return "That isn't a DuckDNS token. Copy it from the top of duckdns.org.";
        var next = new Kept(good, id.ToString("D"));
        try { if (!await Tell(next, $"&ip={_ip()}", stop)) return "DuckDNS doesn't know this name with this token. Check both on duckdns.org."; }
        catch (WebNameTrouble e) { return e.Message; }
        lock (_gate)
        {
            if (_kept?.Name != next.Name) { (_context, _until) = (null, default); File.Delete(_certificate); }
            (_kept, _why, _next, _told, _failed) = (next, null, default, _ip(), 0);
            Write(_file, JsonSerializer.SerializeToUtf8Bytes(next));
        }
        _news.Release();
        return null;
    }

    public void Clear()
    {
        lock (_gate)
        {
            (_kept, _context, _why, _until) = (null, null, null, default);
            foreach (var f in new[] { _file, _certificate, _account }) File.Delete(f);
        }
    }

    /// <summary>Keeps the address and the certificate up to date.</summary>
    public async Task Run(CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await Look(stop);
                await _news.WaitAsync(TimeSpan.FromMinutes(5), stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    internal async Task Look(CancellationToken stop)
    {
        Kept? kept;
        lock (_gate) kept = _kept;
        if (kept is null) return;
        try
        {
            if (_ip() is { } ip && !ip.Equals(_told) && await Tell(kept, $"&ip={ip}", stop)) _told = ip;
            // With a third of its time left. They last 90 days now, and will be shorter.
            if (DateTime.UtcNow >= _next && !(Good && _until - DateTime.UtcNow > (_until - _from) / 3)) await Fetch(kept, stop);
        }
        catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)
        {
            // Only words of our own are kept and shown. What an exception says could hold the address with the token.
            lock (_gate) if (_kept == kept) (_why, _next) = (e is WebNameTrouble t ? t.Message : "The certificate couldn't be created. VibeCast tries again later.", DateTime.UtcNow + _again * Math.Min(24, 1 << Math.Min(_failed++, 5)));
        }
        string? print;
        lock (_gate) print = Good ? _context!.TargetCertificate.Thumbprint : null;
        _atHome = print is not null && await _meets(kept.Name + Duck, print, stop);
    }

    private async Task Fetch(Kept kept, CancellationToken stop)
    {
        using var account = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (File.Exists(_account)) account.ImportPkcs8PrivateKey(File.ReadAllBytes(_account), out _); else Write(_account, account.ExportPkcs8PrivateKey());
        string chain;
        ECDsa key;
        try
        {
            (chain, key) = await new Acme(_http, _acme, account).Order(kept.Name + Duck, async text =>
            {
                if (!await Tell(kept, $"&txt={text}", stop)) throw new WebNameTrouble("DuckDNS doesn't know this name with this token any more. Enter them again.");
                await Task.Delay(_shows, stop);
            }, _between, stop);
        }
        catch (HttpRequestException) { throw new WebNameTrouble("Let's Encrypt isn't responding. VibeCast tries again later."); }
        using (key)
        {
            var all = new X509Certificate2Collection();
            all.ImportFromPem(chain);
            var own = all.First(c => c.MatchesHostname(kept.Name + Duck, true, false));
            all.Remove(own);
            using var whole = own.CopyWithPrivateKey(key);
            all.Insert(0, whole);
            lock (_gate)
            {
                if (_kept != kept) return; // Another name was set meanwhile.
                Write(_certificate, all.Export(X509ContentType.Pkcs12)!);
                Take();
                (_why, _failed) = (null, 0);
            }
        }
        try { await Tell(kept, "&txt=&clear=true", stop); } catch (WebNameTrouble) { } // What was in the DNS has done its work.
    }

    private void Take()
    {
        var all = X509CertificateLoader.LoadPkcs12CollectionFromFile(_certificate, null);
        var own = all.First(c => c.HasPrivateKey);
        all.Remove(own);
        _context = SslStreamCertificateContext.Create(own, all, offline: true);
        (_from, _until) = (own.NotBefore.ToUniversalTime(), own.NotAfter.ToUniversalTime());
    }

    /// <summary>False when DuckDNS doesn't know the name with that token.</summary>
    private async Task<bool> Tell(Kept k, string what, CancellationToken stop)
    {
        try
        {
            using var r = await _http.GetAsync($"https://www.duckdns.org/update?domains={k.Name}&token={k.Token}{what}", stop);
            if (!r.IsSuccessStatusCode) throw new WebNameTrouble(NoDuck);
            return (await r.Content.ReadAsStringAsync(stop)).StartsWith("OK", StringComparison.Ordinal);
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !stop.IsCancellationRequested) { throw new WebNameTrouble(NoDuck); }
    }

    /// <summary>Goes out to the name and looks whether this server answers.</summary>
    public static async Task<bool> Meets(string host, int port, string print, CancellationToken stop)
    {
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
        enough.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var line = new TcpClient();
            await line.ConnectAsync(host, port, enough.Token);
            await using var safe = new SslStream(line.GetStream());
            var same = false;
            await safe.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host, RemoteCertificateValidationCallback = (_, c, _, _) => same = c?.GetCertHashString() == print }, enough.Token);
            return same;
        }
        catch (Exception e) when (e is SocketException or IOException or AuthenticationException || e is OperationCanceledException && !stop.IsCancellationRequested) { return false; }
    }

    /// <summary>For the server alone.</summary>
    private static void Write(string path, byte[] bytes)
    {
        if (!OperatingSystem.IsWindows())
            using (var f = new FileStream(path + ".new", new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite })) { }
        Store.WriteWhole(path, bytes);
    }

    public void Dispose() { _http.Dispose(); _news.Dispose(); }

    [GeneratedRegex(@"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\z")] private static partial Regex Name();
}
