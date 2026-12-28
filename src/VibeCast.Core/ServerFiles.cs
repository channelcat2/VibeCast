namespace VibeCast.Core;

/// <summary>
/// The plugins that a VibeCast server offers its own people. They lie in the folder "plugins" of its data, with registry.json as their list, and each has
/// a folder there with its id, for its packages and whatever else it fetches from the server. Only whoever has the server's disk can put something there:
/// a plugin runs with all rights on the PCs of others, so nothing on the network can add one.
/// </summary>
public static class ServerFiles
{
    public const string List = "v1/plugins", Folder = "plugins", Registry = "registry.json";
    public static string File(string path) => "v1/plugins/file?path=" + Uri.EscapeDataString(path);

    /// <summary>A path of plain names with "/" between them. None begins with a dot, so nothing hidden and nothing above is ever meant.</summary>
    public static bool IsPath(string? path) => path is { Length: > 0 and <= 400 } && path.Split('/') is { Length: <= 12 } parts
        && parts.All(p => p.Length > 0 && p[0] != '.' && p[^1] is not (' ' or '.') && p.All(c => char.IsAsciiLetterOrDigit(c) || " ._-+()".Contains(c)));

    /// <summary>A file in the folder of this plugin.</summary>
    public static bool Below(string id, string? path) => IsPath(path) && path!.StartsWith(id + "/", StringComparison.Ordinal);
}
