using System.Text.Json;

namespace VibeCast.Core;

/// <summary>How the party's film or game goes for one of its people, as their own VibeCast says it.</summary>
/// <param name="Who">Filled in by the server.</param>
/// <param name="Is">One of <see cref="PartyIs"/>. A newer VibeCast may say others.</param>
public sealed record PartyHere(string Who, string Is)
{
    /// <summary>The kind of the message that carries it, in both directions.</summary>
    public const string Kind = "here";
    /// <summary>The id of the party's item it is about.</summary>
    public string? Item { get; init; }
    /// <summary>How many milliseconds they are behind the party, or ahead when it is below 0.</summary>
    public long Off { get; init; }
    /// <summary>What the host is about to put on.</summary>
    public string? Title { get; init; }
    /// <summary>A few words about it: why it can't be opened there, or how a game runs, such as "Netplay".</summary>
    public string? Note { get; init; }

    public static PartyHere? Read(JsonElement data)
    {
        try { return data.Deserialize<PartyHere>(ServerClient.Json) is { Is: not null } h ? h : null; }
        catch (JsonException) { return null; }
    }

    /// <summary>As the others may get it, whatever was sent.</summary>
    public PartyHere Clean(string who) => new(who, ServerText.Clean(Is, 20) ?? "")
    {
        Item = Item is { Length: <= 40 } ? Item : null, Off = Math.Clamp(Off, -36_000_000, 36_000_000), Title = ServerText.Clean(Title, 200), Note = ServerText.Clean(Note, 120),
    };
}

public static class PartyIs
{
    public const string
        /// <summary>The host is about to put something else on.</summary>
        Opening = "opening",
        Loading = "loading",
        /// <summary>It was on already, and loads again or shows an advertisement.</summary>
        Buffering = "buffering",
        Sync = "sync",
        /// <summary>Behind the others or ahead of them.</summary>
        Off = "off",
        /// <summary>They look around, and see it small.</summary>
        Small = "small",
        /// <summary>They look around or do something else.</summary>
        Away = "away",
        /// <summary>It can't be opened there.</summary>
        Failed = "failed",
        // The rest is never sent. Whoever looks at it finds out.
        Offline = "offline",
        /// <summary>Nothing is on, or their VibeCast is too old to say.</summary>
        Nothing = "";

    /// <summary>How somebody in the party is, as the others should see it now.</summary>
    public static string Of(Party party, string who, PartyHere? here, bool online)
    {
        if (!online) return Offline;
        if (here is { Is: Opening } && party.Host == who) return Opening;
        if (party.Now is not { } now || here is null) return Nothing;
        return here.Item == now.Item.Id ? here.Is : Loading; // It was only just put on, and they haven't said anything about it yet.
    }

    /// <summary>In words that fit under a face.</summary>
    public static string Say(string how, PartyHere? here, PartyPlay? now) => how switch
    {
        Opening => "Changing title", Loading => "Loading", Buffering => "Buffering", Small => "Picture-in-picture", Away => "Browsing", Failed => "Can't open it", Offline => "Offline",
        Sync => now?.Item.App == PartyItem.Game ? here?.Note ?? "Playing" : now?.Paused == true ? "Ready" : "In sync",
        Off => $"{Seconds(here!.Off)} {(here.Off > 0 ? "behind" : "ahead")}",
        _ => "",
    };
    private static string Seconds(long ms) => Math.Abs(ms) / 1000 is var s && s < 60 ? $"{Math.Max(1, s)} s" : $"{s / 60} min";

    /// <summary>They have it on and it runs, or waits, where the others are.</summary>
    public static bool Settled(string how) => how is not (Loading or Buffering or Opening);
}

/// <summary>Finds out how the party's film goes here, for the others to see. It says something else only once that has lasted, so that nobody's state flickers.</summary>
public sealed class PartyMirror
{
    private const long Slack = 1500, Near = 1000, Lasts = 1500, Waits = 900, MostOpening = 20_000;
    private string _is = "", _item = "";
    private string _next = "";
    private long _since, _opening;
    private bool _was;

    /// <param name="opening">What the host here is about to put on, or null.</param>
    /// <param name="small">The small picture shows it.</param>
    /// <param name="failed">Why it can't be opened here, or null.</param>
    public PartyHere Look(Party party, string me, Seen here, PartyWatch watch, long clock, string? opening, bool small, string? failed)
    {
        if (opening is null) _opening = 0;
        else if (_opening == 0) _opening = clock;
        if (opening is not null && clock - _opening < MostOpening) return Keep(PartyIs.Opening, party.Now?.Item.Id, 0) with { Title = opening };
        if (party.Now is not { } now) { (_is, _item) = ("", ""); return new(me, PartyIs.Nothing); }
        if (now.Item.Id != _item) (_is, _next, _item, _was) = (PartyIs.Loading, "", now.Item.Id, false);
        var off = now.Where(clock) - here.Player.At;
        var how = watch.With ? !here.Is(now.Item) ? PartyIs.Loading : !here.Player.Ready ? PartyIs.Sync // Something live has no place to be at.
                : here.Player.Busy ? _was ? PartyIs.Buffering : PartyIs.Loading
                : Math.Abs(off) > (_is == PartyIs.Off ? Near : Slack) ? PartyIs.Off : PartyIs.Sync
            : watch.Aside ? failed is not null ? PartyIs.Failed : small ? PartyIs.Small : PartyIs.Away : PartyIs.Loading;
        // One that has only just begun is moved to its place, which is still loading for whoever looks on.
        if (how == PartyIs.Off && _is == PartyIs.Loading && !Lasted(how, 6000)) how = PartyIs.Loading;
        else if (how != _is && how is PartyIs.Off or PartyIs.Buffering && _is is PartyIs.Sync or PartyIs.Off && !Lasted(how, how == PartyIs.Off ? Lasts : Waits)) how = _is;
        _was |= how == PartyIs.Sync;
        return Keep(how, now.Item.Id, how == PartyIs.Off ? off / 1000 * 1000 : 0) with { Note = how == PartyIs.Failed ? failed : null };

        bool Lasted(string what, long ms)
        {
            if (_next != what) (_next, _since) = (what, clock);
            return clock - _since >= ms;
        }
        PartyHere Keep(string what, string? item, long by)
        {
            if (what != _is && _next == what || what is PartyIs.Sync) _next = "";
            _is = what;
            return new(me, what) { Item = item, Off = by };
        }
    }
}
