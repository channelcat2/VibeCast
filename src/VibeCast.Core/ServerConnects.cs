using System.Security.Cryptography;
using System.Text;

namespace VibeCast.Core;

/// <summary>
/// What the owner of a server lets its people use of their own: their Plex server, and what their plugins offer. The server only keeps who may have what. The owner's
/// VibeCast gives it and takes it back, with the sign-ins that it has anyway, so the server never has one of them.
/// </summary>
public static class Connects
{
    /// <summary>All others are of plugins: the id of the plugin and of its offer, such as "jukebox.queue".</summary>
    public const string Plex = "plex";
    public const int MostOffers = 20;
    /// <summary>
    /// Whether what plugins offer shows at all, to the owner and to members. Off while a plugin can't be installed from a server, as its step could not be finished then.
    /// To turn it on, change this and its test, and put plugins back into the texts of SharedScreen, ServerScreen and docs/server.md.
    /// </summary>
    public static bool Plugins => false;
    /// <summary>What of these is shown.</summary>
    public static ConnectState? Shown(ConnectState? said) => said is null || Plugins ? said : said with { Mine = [.. said.Mine.Where(l => l.Kind == Plex)] };
    public static bool OfPlugin(string? kind) => kind?.Split('.') is [var plugin, var offer] && Permissions.IsId(plugin) && Permissions.IsId(offer);
    public static string PluginOf(string kind) => kind.Split('.')[0];
    /// <summary>It can't be one of a plugin's own permissions, which admins decide.</summary>
    public static string Permission(string kind) => Permissions.Connect + kind;
    /// <summary>A name at Plex as somebody says it, or null when it can't be one.</summary>
    public static string? Account(string? said) => ServerText.Clean(said, 101) is { Length: <= 100 } s && s == said ? s : null;

    /// <summary>It can be asked for, waits for the owner's VibeCast, is there, or could not be given.</summary>
    public const string Offered = "offered", Waits = "waits", Given = "given", Failed = "failed";
    /// <summary>A credential is ready to be fetched, see <see cref="SealedPass"/>.</summary>
    public const string Pass = "pass";
    /// <summary>It waits to be taken back. Only the owner sees this.</summary>
    public const string Leaving = "leaving";
}

/// <summary>One of them, as whoever may have it sees it.</summary>
public sealed record ConnectLine(string Kind, string Is)
{
    /// <summary>Of the Plex server: its name and id, and what its owner is called at Plex, so that no invitation of somebody else is taken for it.</summary>
    public string? Name { get; init; }
    public string? Key { get; init; }
    public string? From { get; init; }
    public string? Why { get; init; }
    /// <summary>Of a plugin: what it says to whoever is asked.</summary>
    public string? Ask { get; init; }
}
/// <param name="Mine">What this person may have. One that is missing may not be used any more.</param>
/// <param name="Work">How much waits for the owner's VibeCast. Always 0 for everybody else.</param>
public sealed record ConnectState(List<ConnectLine> Mine, int Work)
{
    public ConnectLine? Of(string kind) => Mine.Find(l => l.Kind == kind);
}

public sealed record PlexAsk(string Account);
/// <summary>What the owner shares of Plex. Libraries are the ids that plex.tv knows.</summary>
public sealed record PlexOffer(bool On, string Key, string Name, string? From, List<long> Libraries);
/// <summary>Somebody who has something, or had it taken away by the owner.</summary>
/// <param name="Blocked">The owner took it away from this person alone.</param>
/// <param name="Before">They had it already when they asked, so it is never taken back from here.</param>
public sealed record ConnectPerson(string Kind, string Person, string Name, string? Account, string Is, bool Blocked, bool Before, string? Why);
/// <summary>What only the owner sees.</summary>
public sealed record ConnectAdmin(PlexOffer? Plex, List<AccessOn> Offers, List<ConnectPerson> People);

/// <param name="Plex">The Plex servers that whoever is signed in there owns.</param>
/// <param name="Plugins">What plugins there can give right now, by kind.</param>
public sealed record WorkAsk(List<string> Plex, List<string> Plugins);
/// <param name="Give">Otherwise it is to be taken back.</param>
/// <param name="Ours">What they have of Plex was given by this server, so it may be changed.</param>
public sealed record ConnectJob(string Id, string Kind, bool Give, string Person, string Name, string? Account, string? Device, string? Key, List<long>? Libraries, bool Ours)
{
    /// <summary>What the credential is closed with, see <see cref="AccessAsk"/>.</summary>
    public string? Seal { get; init; }
}
/// <summary>How it went with a job.</summary>
public sealed record ConnectDone(string Is)
{
    /// <summary>It is about to be done. Said before, so that what was given is known even if nothing is heard of it after that.</summary>
    public const string Making = "making", Done = "done", Before = "before", Failed = "failed";
    public string? Why { get; init; }
    /// <summary>With Failed: nothing was given, for certain.</summary>
    public bool Nothing { get; init; }
    public SealedPass? Pass { get; init; }
}

/// <summary>What the owner shares of a plugin. Name, Help and Ask are the words of the plugin there, see AccessOffer in the SDK.</summary>
public sealed record AccessShare(bool On, string Name, string? Help, string? Ask);
public sealed record AccessOn(string Kind, AccessShare Share);
/// <param name="Key">What only the VibeCast that asks can open, see <see cref="Seals"/>.</param>
public sealed record AccessAsk(string Key);

/// <summary>A credential that only one VibeCast can read. The server passes it on without knowing what it says.</summary>
public sealed record SealedPass(string Key, string Data);

/// <summary>Closes a text for whoever has made a key, with a new key of one's own each time.</summary>
public static class Seals
{
    public const int MostText = 4096, MostData = 8192, MostKey = 200;
    private const int Nonce = 12, Tag = 16;

    public static (ECDiffieHellman Mine, string Key) New()
    {
        var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return (key, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    }

    /// <param name="about">What it is for. Opened for anything else, it can't be read.</param>
    public static SealedPass Close(string forKey, string text, string about)
    {
        using var theirs = Read(forKey);
        var (mine, key) = New();
        using (mine)
        {
            var plain = Encoding.UTF8.GetBytes(text);
            if (plain.Length > MostText) throw new InvalidDataException("The credential is too long");
            var all = new byte[Nonce + plain.Length + Tag];
            RandomNumberGenerator.Fill(all.AsSpan(0, Nonce));
            using var aes = new AesGcm(Shared(mine, theirs, about), Tag);
            aes.Encrypt(all.AsSpan(0, Nonce), plain, all.AsSpan(Nonce, plain.Length), all.AsSpan(Nonce + plain.Length));
            return new(key, Convert.ToBase64String(all));
        }
    }

    /// <summary>Null when it wasn't made for this key and this purpose.</summary>
    public static string? Open(ECDiffieHellman mine, SealedPass pass, string about)
    {
        try
        {
            using var theirs = Read(pass.Key);
            var all = Convert.FromBase64String(pass.Data);
            if (all.Length < Nonce + Tag) return null;
            var plain = new byte[all.Length - Nonce - Tag];
            using var aes = new AesGcm(Shared(mine, theirs, about), Tag);
            aes.Decrypt(all.AsSpan(0, Nonce), all.AsSpan(Nonce, plain.Length), all.AsSpan(Nonce + plain.Length), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }

    public static bool IsKey(string? key)
    {
        if (key is not { Length: > 0 and <= MostKey }) return false;
        try { using var _ = Read(key); return true; }
        catch (Exception e) when (e is CryptographicException or FormatException) { return false; }
    }

    private static ECDiffieHellman Read(string key)
    {
        var read = ECDiffieHellman.Create();
        try { read.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _); return read; }
        catch { read.Dispose(); throw; }
    }
    private static byte[] Shared(ECDiffieHellman mine, ECDiffieHellman theirs, string about) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, mine.DeriveRawSecretAgreement(theirs.PublicKey), 32, info: Encoding.UTF8.GetBytes("VibeCast access " + about));
}
