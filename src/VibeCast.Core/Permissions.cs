namespace VibeCast.Core;

/// <summary>
/// Something that a group on a server may do or not. The server knows some of its own, and plugins add theirs, see <see cref="PluginPermission"/>.
/// Whoever is in several groups may do all that any of them may. Admins may do everything.
/// </summary>
/// <param name="Guests">Whether the group of all guests may, as long as no admin has decided. The same for Members. Groups of one's own add nothing until told to.</param>
public sealed record ServerPermission(string Id, string Name, string Help, bool Guests, bool Members)
{
    /// <summary>What it stands under in the settings. Null for the server's own.</summary>
    public string? Of { get; init; }
    /// <summary>Only the owner of the server decides who has it, and not the admins.</summary>
    public bool Owners { get; init; }
}

/// <summary>
/// A permission that a plugin adds to the servers of its users. It gets there with the VibeCast of an admin who has the plugin, and stays until an admin removes
/// it. Its id is for the plugin alone, such as "library", and becomes "retro.library" on the server.
/// </summary>
public sealed record PluginPermission(string Id, string Name, string Help, bool Guests = true, bool Members = true)
{
    /// <summary>What the server refuses without it, from <see cref="Permissions.Areas"/>. With none, only the plugin itself can ask for it, with IServer.Can.</summary>
    public List<string> Covers { get; init; } = [];
}
public sealed record PluginPermissions(string Name, List<PluginPermission> All);

public static class Permissions
{
    public const string Use = "server.use", Invite = "server.invite", Party = "party.start", PartyGuests = "party.guests", AddGames = "games.add", ShareSaves = "saves.share",
        Messages = "social.messages", Friends = "social.friends", Activity = "social.activity",
        Connect = "connect.", Plex = Connect + "plex";
    /// <summary>These are about what belongs to the owner, who alone decides them.</summary>
    public static bool OwnersOnly(string id) => id.StartsWith(Connect, StringComparison.Ordinal);
    /// <summary>The id of a plugin, or of something in it.</summary>
    public static bool IsId(string? id) => id is { Length: > 0 and <= 40 } && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
    /// <summary>The groups that are always there. Everybody is in the one of their role.</summary>
    public const string Guests = "guests", Members = "members";
    public const int MostGroups = 20, NameLength = 30, MostOfPlugin = 10, MostPlugins = 20;

    /// <summary>The parts of the server that a permission of a plugin can cover: everything below v1/ with that name.</summary>
    public static readonly string[] Areas = ["games", "art", "saves", "shared-saves"];

    public static readonly ServerPermission[] Own =
    [
        new(Use, "Use this server", "Connect to the server and see who is on it. Without it, people keep their profile but can't do anything here.", true, true),
        new(Invite, "Invite people", "Create codes that connect new members and guests.", false, false),
        new(Party, "Start parties", "Start a party and invite people to it. Everyone can join a party when invited.", false, true),
        new(PartyGuests, "Bring guests to parties", "Show a code that lets anyone join the party with their phone, without a profile on this server.", false, true),
        new(Messages, "Messages and recommendations", "Send and receive private messages and recommendations. Messages in a party always work.", true, true) { Of = "People" },
        new(Friends, "Friends", "Add friends on this server.", true, true) { Of = "People" },
        new(Activity, "Share activity", "Show others what they're watching or playing. Off for everyone until they turn it on themselves.", true, true) { Of = "People" },
        new(AddGames, "Add games", "Copy their own retro games to the server.", false, true) { Of = "Games" },
        new(ShareSaves, "Use shared saves", "Play with saves that are shared on the server. Without it, people have only their own.", false, true) { Of = "Games" },
        new(Plex, "Use the owner's Plex", "Watch the Plex libraries that the owner chose, with their own Plex account. Only works while the owner shares Plex. Only the owner can change this.", false, false) { Of = "From the owner" },
    ];

    /// <summary>For a plugin that the server itself offers.</summary>
    public static string Offered(string plugin) => "plugin." + plugin;

    /// <summary>What a plugin says, as the server keeps it. Null when it isn't valid.</summary>
    public static List<(ServerPermission Permission, List<string> Covers)>? Read(string plugin, PluginPermissions? said)
    {
        // Those would look like the server's own.
        if (!IsId(plugin) || plugin is "server" or "party" or "social" or "games" or "saves" or "plugin" or "connect" || said?.All is not { Count: <= MostOfPlugin } all || ServerText.Clean(said.Name, NameLength) is not { } of) return null;
        List<(ServerPermission, List<string>)> read = [];
        foreach (var p in all)
        {
            if (p is null || !IsId(p.Id) || ServerText.Clean(p.Name, 40) is not { } name || (p.Covers ?? []).Except(Areas).Any()) return null;
            read.Add((new($"{plugin}.{p.Id}", name, ServerText.Clean(p.Help, 240) ?? "", p.Guests, p.Members) { Of = of }, [.. (p.Covers ?? []).Distinct()]));
        }
        return read.DistinctBy(r => r.Item1.Id).Count() == read.Count ? read : null;
    }
}

/// <summary>A group as admins see it, with what it may do right now.</summary>
public sealed record ServerGroup(string Id, string Name, List<string> May)
{
    /// <summary>It can't be renamed or deleted.</summary>
    public bool Fixed { get; init; }
    /// <summary>An admin has changed what it may do.</summary>
    public bool Changed { get; init; }
}
public sealed record GroupAsk(string Name);
public sealed record PermissionAsk(string Id, bool On);
public sealed record GroupsAsk(List<string> Groups);
public sealed record SwitchAsk(bool On);
/// <summary>What is null stays as it is.</summary>
public sealed record LoginRules(bool? Required = null, List<string>? Off = null);
