namespace VibeCast.Core;

/// <summary>Something that the host wants everybody in the party to have, so that all can watch and play along.</summary>
/// <param name="App">Such as "plex", "netflix" or "retro".</param>
/// <param name="Name">What it is called. For Plex it is the name of the host's server.</param>
public sealed record PartyNeed(string App, string Name)
{
    public const int Most = 12;
    /// <summary>For Plex: which server, by the id that it has everywhere.</summary>
    public string? Key { get; init; }

    /// <summary>What can be asked for. YouTube and Twitch play for everybody without an account.</summary>
    public static readonly string[] Apps = [PartyPlaces.Plex, "netflix", "crunchyroll", "disney", "hulu", "max", "prime", "appletv", PartyItem.Game];

    /// <summary>As the others may get it, or null when it is nothing that can be asked for.</summary>
    public PartyNeed? Clean() => !Apps.Contains(App) || ServerText.Clean(Name, 60) is not { } name ? null
        : new(App, name) { Key = App == PartyPlaces.Plex && IsServer(Key) ? Key : null };

    /// <summary>It may be the id of a Plex server. It goes into addresses, so nothing else gets there.</summary>
    public static bool IsServer(string? key) => key is { Length: > 0 and <= 64 } && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}

/// <summary>How it stands with one of those for somebody. Their own VibeCast says it, and never more than this: no sign-in leaves their PC.</summary>
/// <param name="Is">One of <see cref="HasIs"/>. A newer VibeCast may say others.</param>
public sealed record PartyHas(string App, string Is)
{
    /// <summary>What they are called at Plex, for the host to add them there. Nobody else in the party gets it.</summary>
    public string? Account { get; init; }

    public PartyHas? Clean() => !PartyNeed.Apps.Contains(App) || ServerText.Clean(Is, 20) is not { } how ? null
        : new(App, how) { Account = App == PartyPlaces.Plex ? ServerText.Clean(Account, 100) : null };
}

/// <summary>All that somebody in the party said about it.</summary>
public sealed record PartyKit(string Who, List<PartyHas> Has);

public static class HasIs
{
    public const string
        Ready = "ready",
        SignIn = "signin",
        /// <summary>The service doesn't let VibeCast see whether somebody is signed in.</summary>
        Unsure = "unsure",
        /// <summary>They are on Plex, but the host's server isn't shared with them.</summary>
        Access = "access",
        /// <summary>The host's invitation waits for them.</summary>
        Accept = "accept",
        /// <summary>They have access, and their VibeCast uses another Plex server right now.</summary>
        Switch = "switch",
        /// <summary>The plugin is not there.</summary>
        Missing = "missing",
        /// <summary>The plugin is too old, or turned off.</summary>
        Update = "update", Off = "off",
        /// <summary>It couldn't be found out, or their VibeCast is too old to say.</summary>
        Unknown = "";

    /// <summary>Something has to be done before they can take part.</summary>
    public static bool Lacks(string how) => how is SignIn or Access or Accept or Switch or Missing or Update or Off;

    /// <summary>In words that fit under a logo.</summary>
    public static string Say(string how) => how switch
    {
        Ready => "Ready", SignIn => "Not signed in", Unsure => "Check sign-in", Access => "No access", Accept => "Invited", Switch => "Other server", Missing => "Not installed", Update => "Needs update", Off => "Turned off", _ => "Not known",
    };

    /// <summary>How it stands with this for somebody in the party.</summary>
    public static string Of(Party party, string who, string app) => party.Kits?.Find(k => k.Who == who)?.Has.Find(h => h.App == app)?.Is ?? Unknown;

    /// <summary>What somebody still lacks, in the order of the host.</summary>
    public static List<PartyNeed> Lacking(Party party, string who) => party.Needs?.Where(n => Lacks(Of(party, who, n.App))).ToList() ?? [];

    /// <summary>Everything is known to be there.</summary>
    public static bool Complete(Party party, string who) => party.Needs?.All(n => Of(party, who, n.App) == Ready) == true;

    /// <summary>What to call a need among others.</summary>
    public static string Short(PartyNeed need) => need.App == PartyPlaces.Plex ? "Plex" : need.Name;

    /// <summary>Several names in one line, such as "Plex and Netflix" or "Plex and 2 more".</summary>
    public static string List(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "", 1 => names[0], 2 => $"{names[0]} and {names[1]}", _ => $"{names[0]} and {names.Count - 1} more",
    };

    /// <summary>How it stands with the whole party in one line, for whoever reads it. Empty when nothing was asked for.</summary>
    /// <param name="name">What to call somebody.</param>
    public static string Summary(Party party, string me, Func<string, string> name)
    {
        if (party.Needs is not { Count: > 0 }) return "";
        if (Lacking(party, me) is { Count: > 0 } mine) return $"You still need {List([.. mine.Select(Short)])}.";
        var others = party.Members.Where(m => m != me).Select(m => (Who: m, Lacks: Lacking(party, m))).Where(m => m.Lacks.Count > 0).ToList();
        if (others.Count == 1) return $"{name(others[0].Who)} still needs {List([.. others[0].Lacks.Select(Short)])}.";
        if (others.Count > 1) return $"{List([.. others.Select(o => name(o.Who))])} still need something.";
        if (party.Members.Count > 1 && party.Members.All(m => Complete(party, m))) return "Everyone has what they need.";
        return "";
    }
}
