using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The three ways a party goes, which its host chooses: everybody on their own with one queue, everybody in the same apps and films, or everybody at the
/// host's own screen. An app that is opened is for everybody in the second one, and it is asked first when that would end something.
/// </summary>
public sealed partial class Together
{
    internal const string ModeIcon = "M4 6H11V12H4ZM13 6H20V12H13ZM4 14H11V20H4ZM13 14H20V20H13Z";
    internal static string ModeName(string mode) => mode switch { PartyMode.Lock => "Lock to host", PartyMode.Apart => "Separate", _ => "Shared" };

    private string? _modeAsked, _mode;
    private int _modeAsks;
    /// <summary>What the switch shows: at once what was chosen, and not only when the server has answered.</summary>
    internal string ModeOn => _modeAsked ?? Party?.Mode ?? PartyMode.Shared;

    internal async void SetMode(string mode)
    {
        if (!Host || Party is not { Screens: true } || mode == ModeOn) return;
        var turn = ++_modeAsks;
        _modeAsked = mode;
        Changed?.Invoke();
        var done = await Try(new(PartyDo.Mode, mode));
        // The word that it is so can come a moment after the answer.
        for (var i = 0; done && i < 40 && turn == _modeAsks && Party is { } p && p.Mode != mode; i++) await Task.Delay(50);
        if (turn != _modeAsks) return;
        _modeAsked = null;
        Changed?.Invoke();
    }

    private IEnumerable<MenuItem> ModeItems()
    {
        if (Party is not { } party) yield break;
        if (!Host) yield return MenuItem.Heading($"Only {Name(party.Host)} can change this");
        yield return One(PartyMode.Apart, MenuIcons.Person, "Everyone does what they want. Only the queue is shared, and what it plays can be joined with one press.");
        yield return One(PartyMode.Shared, MenuIcons.People, "Everyone is brought into the same apps, films and games as the host, and looks around on their own.");
        yield return One(PartyMode.Lock, LockIcon, Pictured ? "Everyone sees the host's VibeCast as the host does. Sign-ins, settings and messages stay hidden." : "Everyone stays with the host: what the host selects and plays is what everyone sees.");
        MenuItem One(string mode, string icon, string help) => new(ModeName(mode), () => SetMode(mode), Then.Stay) { Icon = icon, Radio = true, On = () => ModeOn == mode, Help = help };
    }

    /// <summary>Tells everybody that the party goes another way now.</summary>
    private void SayMode()
    {
        var (was, before) = (_was, _mode);
        (_was, _mode) = (Following, Party?.Mode);
        if (Party is not { } p) return;
        if (_mode != before && (before is not null || _mode != PartyMode.Shared))
        {
            var (host, name) = (Host, Name(p.Host));
            if (_mode == PartyMode.Lock) Tell(p.Host, host ? "Locked to host" : $"{name} locked the party", host ? Pictured ? "Everyone sees your VibeCast as you do. Sign-ins, settings and messages stay hidden." : "Everyone stays with what you select and play." : Pictured ? "You see what they see. Open the menu for your own settings at any time." : "You stay with what they select and play. Open the menu for your own settings at any time.");
            else if (_mode == PartyMode.Apart) Tell(p.Host, "Party mode: Separate", "Everyone does what they want. Only the queue is shared.");
            else Tell(p.Host, "Party mode: Shared", host ? "The apps, films and games you open are for everyone." : Following ? $"You still follow {name}. Press Back to stop." : $"You're brought into the apps, films and games that {name} opens.");
        }
        else if (was && !_was) Tell(null, "Stopped following", "Follow the host again at any time under Party in the menu.");
    }

    // ---- Apps for everybody ----

    /// <summary>The app that is opened here for everybody, so that word of it doesn't open it once more.</summary>
    private string? _opened;
    /// <summary>One that opens as soon as the person here has closed what is theirs.</summary>
    private PartyItem? _waitsApp;

    /// <summary>
    /// Somebody chose an app who may choose for everybody. It opens for all of them, and when something is on or in the queue it is asked first. False
    /// when it can open here right away.
    /// </summary>
    internal bool OffersApp(string id, string name, Action open)
    {
        if (!Asks || Party is not { Screens: true, Mode: PartyMode.Shared, Members.Count: > 1 } party || !MaySwitch) return false;
        if (party.Now is null ? party.App?.Key == id : Runs(id)) return false;
        var item = new PartyItem("", PartyItem.Place, id, name, null, "");
        if (party.Now is null && party.Queue.Count == 0)
        {
            _opened = id;
            Ask(new(PartyDo.Play, Item: item));
            return false;
        }
        _window.ShowMenu(null, () => Choices(), name);
        return true;

        IEnumerable<MenuItem> Choices()
        {
            var (on, queue) = (Party?.Now is not null, Party?.Queue.Count > 0);
            yield return new("Open for everyone", async () =>
            {
                _opened = id;
                if (await Try(new(PartyDo.Play, Item: item, On: true))) open(); else _opened = null;
            }, Then.Leave) { Icon = MenuIcons.People, Help = on && queue ? "Ends what's on for everyone and clears the queue." : on ? "Ends what's on for everyone." : "Clears the queue." };
            if (MayAdd && Queued(item) is null) yield return new("Add to queue", () => Add(item)) { Icon = MenuIcons.Plus, Help = "Opens for everyone after everything that is in the queue already." };
            yield return new("Open only for me", open, Then.Leave) { Icon = MenuIcons.Person, Help = "The others continue with what they do." };
            yield return new("Cancel", () => { }) { Icon = MenuIcons.Previous };
        }
    }

    /// <summary>What the server says about the modes and apps is another now.</summary>
    private void ModeChanged(ServerState? old, Party? now)
    {
        if (now is null) { (_opened, _waitsApp) = (null, null); return; }
        var was = old?.Party is { } o && o.Id == now.Id ? o : null;
        // Whoever was on their own is brought to what is on, unless they are in a game.
        if (was is { Apart: true } && !now.Apart && now.Now?.Item is { App: not PartyItem.Game } && !With && !_window.InGame) { _failed = null; _watch.Return(); }
        if (now.App is not { } app || app.Id == was?.App?.Id || old is null) return;
        if (now.Now is null) _wanted = false; // It was for this.
        var mine = _opened == app.Key;
        _opened = null;
        if (mine || Following && now.Locked) return;
        if (now.Apart || _window.InGame) Tell(app.By, $"The party opened {app.Title}", "", new("Open", () => GoTo(app), () => Party?.App?.Id == app.Id));
        else if (Occupied) _waitsApp = app;
        else GoTo(app);
    }

    /// <summary>Opens an app that the party is brought into.</summary>
    private void GoTo(PartyItem place)
    {
        if (_window.AppInFront == place.Key) return;
        var plugin = _window.Plugins.Apps.Concat(_window.DoorApps).FirstOrDefault(a => a.Id == place.Key);
        var web = WebApp.All.FirstOrDefault(a => a.Id == place.Key);
        var planes = place.Key == PlanesScreen.AppId && !ThemeView.Broken;
        if (!planes && plugin is null && web is null && (place.Key != PartyPlaces.Plex || !_window.HasPlex)) { Tell(place.By, $"Can't open {place.Title}", place.Key == PartyPlaces.Plex ? "You aren't connected to Plex." : "It isn't installed in your VibeCast."); return; }
        if (place.By != Me) Tell(place.By, $"{Name(place.By)} opened {place.Title}", "For everyone in the party.");
        Anyway(() => { if (planes) _window.OpenPlanes(); else if (plugin is not null) _window.OpenPlugin(plugin); else _window.SwitchTo(web); });
    }
}
