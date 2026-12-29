using System.Security.Cryptography;
using System.Text;

namespace VibeCast.Core;

/// <summary>A service people have an account with, by which a server can know them again.</summary>
/// <param name="App">The id under which VibeCast is registered there. It is public, and the same for every server. Empty while there is none, and then the service is not offered.</param>
public sealed record LoginService(string Id, string Name, string App, string Page)
{
    /// <summary>Gives a signed statement about the person. The others give a code, for which the server asks the service itself.</summary>
    public string? Issuer { get; init; }
    public string? Keys { get; init; }
}

/// <summary>
/// Signing in with Google, Discord or Apple. There is one registration of VibeCast at each, for all servers, and none has a secret. So that the owner of one
/// server can't use what somebody signed in with there on another one, everything is made for one server and one try: the VibeCast mixes the certificate it
/// sees into the "nonce" that the service signs, or into the proof without which a code is worth nothing. Another server has another certificate.
/// All services send the browser back to one page of VibeCast's site, which only passes it on: to this PC, or from a phone to the server.
/// </summary>
public static class Logins
{
    public const string Google = "google", Discord = "discord", Apple = "apple";
    public const string Site = "https://channelcat2.github.io/VibeCast/login/", PhoneSite = Site + "phone/";
    /// <summary>In front of what was made for a phone, so that the page for phones takes nothing else.</summary>
    private const string OfPhone = "p.";
    public static readonly TimeSpan Lasts = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The ids that VibeCast got when it was registered. How to register it is in docs/develop.md. A service without one is not offered anywhere.
    /// </summary>
    private const string GoogleApp = "", DiscordApp = "", AppleApp = "";

    /// <summary>A stand-in for all three, for tests and for looking at the pages without an account. Such as http://127.0.0.1:4000.</summary>
    public static string? StandIn { get; set; } = Environment.GetEnvironmentVariable("VIBECAST_LOGIN_STANDIN") is { Length: > 0 } s ? s.TrimEnd('/') : null;

    public static IReadOnlyList<LoginService> All => StandIn is { } s
        ? [new(Google, "Google", "app-google", s + "/google/auth") { Issuer = "https://accounts.google.com", Keys = s + "/google/keys" }, new(Discord, "Discord", "app-discord", s + "/discord/auth"), new(Apple, "Apple", "app-apple", s + "/apple/auth") { Issuer = "https://appleid.apple.com", Keys = s + "/apple/keys" }]
        : [
            new(Google, "Google", GoogleApp, "https://accounts.google.com/o/oauth2/v2/auth") { Issuer = "https://accounts.google.com", Keys = "https://www.googleapis.com/oauth2/v3/certs" },
            new(Discord, "Discord", DiscordApp, "https://discord.com/oauth2/authorize"),
            new(Apple, "Apple", AppleApp, "https://appleid.apple.com/auth/authorize") { Issuer = "https://appleid.apple.com", Keys = "https://appleid.apple.com/auth/keys" },
        ];
    public static LoginService? Of(string? id) => All.FirstOrDefault(s => s.Id == id && s.App.Length > 0);
    public static string NameOf(string id) => All.FirstOrDefault(s => s.Id == id)?.Name ?? id;

    /// <summary>Where the service sends the browser. It has to be written there exactly like this.</summary>
    public static string Back(bool phone) => (StandIn is { } s ? s + "/login/" : Site) + (phone ? "phone/" : "");

    /// <summary>What ties a login to one server and one try of it. Both sides work it out for themselves, from the certificate that each knows.</summary>
    public static string Bound(string pin, string challenge, bool phone) => (phone ? OfPhone : "") + Text(SHA256.HashData(Encoding.UTF8.GetBytes($"vibecast-login|{pin}|{challenge}")));

    /// <summary>The page to open for signing in.</summary>
    /// <param name="state">Comes back with the answer, and says where that goes.</param>
    public static string Address(LoginService s, string bound, string state, bool phone)
    {
        var ask = new Dictionary<string, string> { ["client_id"] = s.App, ["redirect_uri"] = Back(phone), ["state"] = state };
        if (s.Issuer is null) (ask["response_type"], ask["scope"], ask["code_challenge"], ask["code_challenge_method"]) = ("code", "identify", Text(SHA256.HashData(Encoding.ASCII.GetBytes(bound))), "S256");
        else
        {
            // Apple gives no statement without a code beside it. The code is never used.
            (ask["response_type"], ask["response_mode"], ask["nonce"]) = (s.Id == Apple ? "code id_token" : "id_token", "fragment", bound);
            // Apple is asked for nothing about the person. Google wants to hear at least this.
            if (s.Id == Google) (ask["scope"], ask["prompt"]) = ("openid", "select_account");
        }
        return s.Page + "?" + string.Join("&", ask.Select(a => $"{a.Key}={Uri.EscapeDataString(a.Value)}"));
    }

    /// <summary>The answer goes to this port of this PC, and only with these signs.</summary>
    public static string StateHere(int port, string signs) => $"{port}.{signs}";
    /// <summary>The answer goes from the phone to the server. It counts once the number that the phone gets for it was chosen on the screen.</summary>
    public static string StatePhone(string id, string server) => $"{id}.{server}";

    internal static string Text(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record LoginAsk(string Service, bool Phone = false);
/// <param name="Challenge">New for each try, see <see cref="Logins.Bound"/>.</param>
/// <param name="Address">Where a phone reaches the server, such as home.duckdns.org:30053. Null where the VibeCast reaches it.</param>
public sealed record LoginStart(string Id, string Challenge, int Seconds, string? Address);
/// <param name="Proof">What the service gave in the browser of this PC. Null when a phone has brought it.</param>
/// <param name="Number">The one that was chosen, which has to be the one on that phone. 0 for none of them.</param>
public sealed record LoginProof(string? Proof, int? Number = null);
/// <summary>How it goes with a phone. The numbers to choose from are there once one has signed in, and one of them is on that phone.</summary>
public sealed record LoginWait(List<int> Numbers);

/// <summary>An account that is connected to a profile. Neither its name nor its address is known.</summary>
public sealed record LoginAccount(string Service, long Since);
/// <summary>How signing in stands on a server, for whoever uses this VibeCast.</summary>
/// <param name="Offered">The services one can choose from.</param>
/// <param name="Mine">The accounts that are connected to this profile.</param>
/// <param name="Needed">Nothing goes until they have signed in.</param>
public sealed record ServerLogin(bool Required, List<string> Offered, List<LoginAccount> Mine, bool Needed);
