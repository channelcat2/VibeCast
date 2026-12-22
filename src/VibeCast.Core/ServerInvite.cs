using System.Net;
using System.Security.Cryptography;

namespace VibeCast.Core;

/// <summary>
/// An invitation to a server that is reached from anywhere: fifteen letters and digits that hold where it is and a secret. It is all that
/// somebody in another house has to enter. The secret is too long to be tried out, unlike the six digits that do at home, and it is never sent
/// either, see <see cref="ServerCode"/>. The last sign tells a typing mistake.
/// </summary>
public static class ServerInvite
{
    public const int Length = 15;
    public static readonly TimeSpan Lasts = TimeSpan.FromDays(1);
    private const string Signs = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Without I, L, O and U, which look like others.
    private const int Secret = 38;

    /// <param name="at">The public IPv4 address of the server, or null when it doesn't know it.</param>
    public static string Make(IPAddress? at)
    {
        UInt128 all = at is null ? 0 : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(at.MapToIPv4().GetAddressBytes());
        for (var i = 0; i < Secret; i++) all = all << 1 | (uint)RandomNumberGenerator.GetInt32(2);
        var text = "";
        for (var i = 65; i >= 0; i -= 5) text += Signs[(int)(all >> i & 31)];
        return text + Check(text);
    }

    private static char Check(string text) => Signs[SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(text))[0] & 31];

    /// <summary>What somebody typed or pasted, as it was made. Null when it is no invitation.</summary>
    public static string? Read(string? typed)
    {
        var t = new string([.. (typed ?? "").ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).Select(c => c switch { 'O' => '0', 'I' or 'L' => '1', _ => c })]);
        return t.Length == Length && t.All(Signs.Contains) && Check(t[..^1]) == t[^1] ? t : null;
    }

    /// <summary>Where the server is, or null when the invitation doesn't say.</summary>
    public static IPAddress? Address(string invite)
    {
        UInt128 all = 0;
        foreach (var c in invite[..^1]) all = all << 5 | (uint)Signs.IndexOf(c);
        var b = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b, (uint)(all >> Secret));
        return b.All(x => x == 0) ? null : new IPAddress(b);
    }

    /// <summary>In groups of five, for reading it.</summary>
    public static string Show(string invite) => $"{invite[..5]}-{invite[5..10]}-{invite[10..]}";
}
