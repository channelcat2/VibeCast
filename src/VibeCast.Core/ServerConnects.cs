namespace VibeCast.Core;

/// <summary>
/// What the owner of a server lets its people use of their own: their Plex server, and the downloader. The server only keeps who may have what. The owner's
/// VibeCast gives it and takes it back, with the sign-ins that it has anyway, so the server never has one of them.
/// </summary>
public static class Connects
{
    public const string Plex = "plex", Downloads = "downloads";
    public static readonly string[] All = [Plex, Downloads];
    public static string Permission(string kind) => kind == Plex ? Permissions.Plex : Permissions.Downloads;
    /// <summary>A name at Plex as somebody says it, or null when it can't be one.</summary>
    public static string? Account(string? said) => ServerText.Clean(said, 101) is { Length: <= 100 } s && s == said ? s : null;

    /// <summary>It can be asked for, waits for the owner's VibeCast, is there, or could not be given.</summary>
    public const string Offered = "offered", Waits = "waits", Given = "given", Failed = "failed";
    /// <summary>A pass for the downloader is ready to be fetched, see <see cref="DownloadPass"/>.</summary>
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
public sealed record ConnectAdmin(PlexOffer? Plex, bool Downloads, List<ConnectPerson> People);

/// <param name="Plex">The Plex servers that whoever is signed in there owns.</param>
/// <param name="Downloads">The downloader is connected there and lets others in.</param>
public sealed record WorkAsk(List<string> Plex, bool Downloads);
/// <param name="Give">Otherwise it is to be taken back.</param>
/// <param name="Ours">What they have of Plex was given by this server, so it may be changed.</param>
public sealed record ConnectJob(string Id, string Kind, bool Give, string Person, string Name, string? Account, string? Device, string? Key, List<long>? Libraries, bool Ours);
/// <summary>How it went with a job.</summary>
public sealed record ConnectDone(string Is)
{
    /// <summary>It is about to be done. Said before, so that what was given is known even if nothing is heard of it after that.</summary>
    public const string Making = "making", Done = "done", Before = "before", Failed = "failed";
    public string? Why { get; init; }
    /// <summary>With Failed: nothing was given, for certain.</summary>
    public bool Nothing { get; init; }
    public DownloadPass? Pass { get; init; }
}

/// <summary>Lets one device into the downloader once. A secret, so nothing may write it down or show it.</summary>
/// <param name="Pin">The SHA-256 of its certificate.</param>
public sealed record DownloadPass(string Pass, string Pin, List<string> Addresses)
{
    public override string ToString() => "DownloadPass";
}
