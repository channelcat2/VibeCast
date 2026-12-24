using System.Net;
using System.Security.Cryptography;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// What whoever runs the computer of the server can ask it for, without a VibeCast: "dotnet VibeCast.Server.dll invite". The running server
/// answers it because of a key that is new at each start, in a file that only those can read who can read everything else it keeps.
/// </summary>
internal static class Desk
{
    private const string File_ = "console.key";

    public static string Key(string data)
    {
        var (key, path) = (Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), Path.Combine(data, File_));
        File.Delete(path);
        var how = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) how.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var f = new StreamWriter(path, how);
        f.Write(key);
        return key;
    }

    /// <summary>Only from the computer itself.</summary>
    public static bool Is(HttpContext c, string token, string key) => c.Connection.RemoteIpAddress is { } from && IPAddress.IsLoopback(from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from) && ServerCode.Same(token, key);

    public static async Task<int> Invite(string data, int port, string level)
    {
        var mine = level == "owner";
        if (!Enum.TryParse<Level>(level, true, out var l) || !mine && !Levels.Given.Contains(l)) { Console.Error.WriteLine("Enter one of: guest, member, admin, or owner for another VibeCast of the owner."); return 1; }
        try
        {
            var pin = Certificate.Load(data).GetCertHashString(HashAlgorithmName.SHA256);
            using var server = new ServerClient($"127.0.0.1:{port}", pin, await File.ReadAllTextAsync(Path.Combine(data, File_)));
            var made = await server.Invite(new InviteAsk(l, mine));
            if (made is { Level: Level.Owner, Seconds: 0 }) { Console.WriteLine($"{Door.Show(made.Code)}\nThis is the setup code. Whoever enters it owns the server. In VibeCast: Settings > VibeCast > Server > Connect to a server."); return 0; }
            Console.WriteLine($"{(made.Code.Length == ServerInvite.Length ? ServerInvite.Show(made.Code) : made.Code)}\nIt lets in one VibeCast, {(mine ? "of the owner" : $"with a new {level.ToLowerInvariant()}")}, until {DateTime.Now.AddSeconds(made.Seconds):yyyy-MM-dd HH:mm}. There: Settings > VibeCast > Server > Connect to a server.");
            return 0;
        }
        catch (ServerRefused e) { Console.Error.WriteLine(e.Message); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"The server isn't responding. Is it running? {e.Message}"); }
        return 1;
    }
}
