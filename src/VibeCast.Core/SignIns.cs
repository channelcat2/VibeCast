namespace VibeCast.Core;

/// <summary>Whether a streaming service is signed in on this PC, as far as its cookies tell.</summary>
public enum SignInState { Unknown, SignedIn, SignedOut }

/// <summary>What VibeCast knows about one service's sign-in: its state, and the account name when a cookie carries it.</summary>
public sealed record SignInStatus(SignInState State, string? Account = null);

/// <summary>
/// Where each streaming service keeps its sign-in in the shared browser. All services share one browser profile, so signing out of one
/// removes only the cookies and stored data of its own sites, and leaves the others signed in.
/// </summary>
public sealed record SignInSites(string App, string[] Domains, string[] Markers, string? NameCookie = null)
{
    public static readonly SignInSites[] All =
    [
        // YouTube signs in with a Google account, so Google's own cookies go too.
        new("youtube", ["youtube.com", "google.com"], ["SID", "__Secure-3PSID", "LOGIN_INFO"]),
        new("netflix", ["netflix.com"], ["NetflixId", "SecureNetflixId"]),
        new("crunchyroll", ["crunchyroll.com"], ["etp_rt"]),
        new("twitch", ["twitch.tv"], ["auth-token"], NameCookie: "login"),
        new("disney", ["disneyplus.com", "disney.com", "go.com", "bamgrid.com", "disney-plus.net"], []),
        new("hulu", ["hulu.com"], ["_hulu_session", "_hulu_uid"]),
        new("max", ["max.com", "hbomax.com"], ["st"]),
        new("prime", ["primevideo.com", "amazon.com"], ["at-main", "sess-at-main", "x-main", "at-main-av", "sess-at-main-av"]),
        // The Apple Account's cookies are on apple.com itself, which nothing else in this browser uses.
        new("appletv", ["apple.com"], []),
        new("instagram", ["instagram.com"], ["sessionid"]),
    ];

    public static SignInSites? Of(string app) => All.FirstOrDefault(s => s.App == app);

    /// <summary>The cookie's domain is one of this service's sites, or below one.</summary>
    public bool Owns(string cookieDomain)
    {
        var host = cookieDomain.TrimStart('.').ToLowerInvariant();
        return Domains.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
    }

    /// <summary>
    /// Reads the state from the cookies of the whole profile. A service without a known sign-in cookie is only known to be signed out when
    /// it keeps nothing at all, because it may keep its sign-in in the page's own storage.
    /// </summary>
    public SignInStatus Read(IEnumerable<(string Domain, string Name, string Value)> cookies)
    {
        var own = cookies.Where(c => Owns(c.Domain)).ToList();
        if (Markers.Length == 0) return new(own.Count == 0 ? SignInState.SignedOut : SignInState.Unknown);
        if (!own.Any(c => Markers.Contains(c.Name, StringComparer.Ordinal) && c.Value.Length > 0)) return new(SignInState.SignedOut);
        var name = NameCookie is null ? null : own.FirstOrDefault(c => c.Name == NameCookie).Value;
        name = name is null ? null : Uri.UnescapeDataString(name).Trim();
        return new(SignInState.SignedIn, name is { Length: > 0 and <= 60 } ? name : null);
    }

    /// <summary>The pages whose stored data (local storage, databases, caches) is cleared on signing out, besides the cookies.</summary>
    public IEnumerable<string> Origins(string home)
    {
        var all = Domains.SelectMany(d => new[] { $"https://{d}", $"https://www.{d}" }).ToList();
        if (Uri.TryCreate(home, UriKind.Absolute, out var h)) all.Add($"https://{h.Host}");
        if (App == "youtube") all.AddRange(["https://m.youtube.com", "https://accounts.google.com", "https://accounts.youtube.com"]);
        if (App == "crunchyroll") all.Add("https://sso.crunchyroll.com");
        if (App == "max") all.AddRange(["https://play.max.com", "https://play.hbomax.com", "https://auth.max.com"]);
        if (App == "prime") all.Add("https://www.amazon.com");
        if (App == "disney") all.Add("https://registerdisney.go.com");
        if (App == "appletv") all.AddRange(["https://tv.apple.com", "https://idmsa.apple.com", "https://appleid.apple.com"]);
        return all.Distinct();
    }
}
