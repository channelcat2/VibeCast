using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The people on the server beside the parties: friends, who may know and do what, what somebody watches, and what people recommend to each other.</summary>
public sealed partial class Together
{
    /// <summary>What the person here decided about others. Null without a server, and with one that knows no friends yet.</summary>
    internal SocialPrefs? Social => There ? _link.State?.Social : null;
    /// <summary>Nothing about others shows over what they do. It waits in the menu.</summary>
    private bool Quiet => Social?.Presence == Presence.Busy;
    private const string OnHome = "Settings > VibeCast > Server";

    // ---- What is on here, for those who may see it ----

    private readonly DispatcherTimer _activity = new() { Interval = TimeSpan.FromSeconds(5) };
    private Activity? _shares;
    private bool _asksActivity;
    private SocialPrefs? _sharedWith;

    private void StartSocial() => _activity.Tick += (_, _) => Share();

    private void SocialChanged(ServerState? old, ServerState? now)
    {
        var shares = now?.Social is { Activity: not Audience.Nobody } && _link.May.Has(Permissions.Activity);
        // A connection that was lost begins without it, and so does somebody else here.
        if (old is null || now is null || !shares || old.Me != now.Me || now.Social != _sharedWith) _shares = null;
        _sharedWith = now?.Social;
        _activity.IsEnabled = shares;
        if (shares && _shares is null) Share();
        if (now is null) { _tips = null; return; }
        if (old is not null && old.Me == now.Me)
            foreach (var p in now.People)
            {
                var was = old.People.Find(o => o.Id == p.Id)?.Bond;
                if (p.Bond == Bond.Asks && was != Bond.Asks && !Quiet) Tell(p.Id, $"{p.Name} wants to be friends", "", new("Accept", () => Befriend(p.Id), () => Who(p.Id)?.Bond == Bond.Asks));
                if (p.Bond == Bond.Friend && was == Bond.Asked && !Quiet) Tell(p.Id, $"You and {p.Name} are friends now", "");
            }
        if (old?.Me != now.Me || now.Recommended != (_tips?.Count ?? -1)) LoadTips();
    }

    private async void Share()
    {
        if (_asksActivity || !There) return;
        _asksActivity = true;
        try
        {
            var now = await OnHere();
            if (!_activity.IsEnabled || Social is not { } prefs) return; // They stopped sharing meanwhile.
            if (now is not null && !prefs.Titles) now = now with { Title = null }; // It doesn't leave this PC.
            if (now == _shares) return;
            if (await _link.Send(new Live(Activity.Kind) { Data = now is null ? null : JsonSerializer.SerializeToElement(now, ServerClient.Json) })) _shares = now;
        }
        finally { _asksActivity = false; }
    }

    private async Task<Activity?> OnHere()
    {
        // A video that Plex can't match is most likely one of their own, and what it is called is nobody's business.
        if (_window.Playback is { Active: true, Item: { } i }) return new("Plex", KnownTitles.Is(i) ? i.Type == "episode" ? i.GrandparentTitle ?? i.Title : i.Title : null, false);
        if (_window.OverGame.Game is { } game) return new(game.Title, game.Title, true);
        if (_window.InGame) return _window.AppOfPlugin is { } plays ? new(plays.Look.Name, null, true) : null;
        if (_window.Web.App is not { } app || !_window.Web.Active) return null;
        if (await _window.Web.FilmHere() is { } film) return new(app.Name, film.Title, false);
        return await _window.Web.Plays() ? new(app.Name, null, false) : null;
    }

    /// <summary>For other pages that have something to say for a moment.</summary>
    internal void Say(string title, string text) => Tell(null, title, text);
    /// <summary>What an open menu shows is something else now.</summary>
    internal void Refresh() => Changed?.Invoke();

    // ---- The people ----

    /// <summary>What somebody does, in a few words.</summary>
    internal static string StatusOf(Person p) => p.Bond == Bond.Blocked ? "Blocked" : !p.Online ? "Offline" : p.Busy ? "Do not disturb" : p.Doing ?? "Online";
    /// <summary>Those who are there come first, and friends before others.</summary>
    internal static IEnumerable<Person> Sorted(IEnumerable<Person> people) => people.OrderBy(p => p.Bond == Bond.Blocked).ThenByDescending(p => p.Online).ThenByDescending(p => p.Bond is Bond.Friend or Bond.Asks).ThenBy(p => p.Name);
    /// <summary>Whom one can ask to come along.</summary>
    internal IEnumerable<Person> Invitable => Sorted(_link.People.Where(p => p.Id != Me && !p.NoInvites && p.Bond != Bond.Blocked));

    private async void Do(Func<ServerClient, Task<ServerState>> what) { if (await _link.Ask(what) is { } wrong) Tell(null, "Something went wrong", wrong); }
    internal void Befriend(string id) => Do(c => c.Befriend(id));

    private async void Enter(string id) { (_wanted, _leaves) = (true, true); _watch.Return(); if (!await Try(new(PartyDo.Enter, id))) _leaves = false; }
    private async void Wish(string id) { if (await Try(new(PartyDo.Wish, id))) Tell(id, "Request sent", "You'll be notified when you're invited."); }

    private void Wished(Live live)
    {
        JoinWish? wish;
        try { wish = live.Data?.Deserialize<JoinWish>(ServerClient.Json); }
        catch (JsonException) { return; }
        if (wish is null || Who(wish.From) is not { } who || Party is null || Silenced(who.Id) || Quiet) return;
        Tell(who.Id, $"{who.Name} wants to join your party", "", new("Invite", () => Invite(who.Id), () => Party is { } p && !p.Members.Contains(who.Id)));
    }

    /// <summary>To get into the party that somebody is in.</summary>
    private IEnumerable<MenuItem> IntoPartyOf(Person p)
    {
        if (p.Entry == VibeCast.Core.Entry.Open) yield return new("Join party", () => Enter(p.Id), Then.Leave) { Icon = MenuIcons.Check, Help = Party is null ? $"Joins the party {p.Name} is in." : $"Leaves your party and joins the one {p.Name} is in." };
        if (p.Entry == VibeCast.Core.Entry.Ask) yield return new("Ask to join party", () => Wish(p.Id)) { Icon = MenuIcons.Bell, Help = $"Asks the host of the party {p.Name} is in to invite you." };
    }

    /// <summary>What one is to somebody.</summary>
    private IEnumerable<MenuItem> BondWith(Person p)
    {
        if (Social is null) yield break;
        var may = _link.May.Has(Permissions.Friends);
        switch (p.Bond)
        {
            case Bond.Asks:
                yield return new("Accept friend request", () => Befriend(p.Id)) { Icon = MenuIcons.Check, Help = $"You and {p.Name} become friends." };
                yield return new("Decline friend request", () => Do(c => c.Unfriend(p.Id))) { Icon = MenuIcons.Minus, Help = $"{p.Name} isn't notified." };
                break;
            case Bond.None when may: yield return new("Add friend", () => Befriend(p.Id)) { Icon = MenuIcons.Plus, Help = $"Sends {p.Name} a friend request. Friends can see and do what you allow under Friends and privacy." }; break;
            case Bond.Asked: yield return new("Cancel friend request", () => Do(c => c.Unfriend(p.Id))) { Icon = MenuIcons.Minus, Help = $"{p.Name} hasn't answered yet." }; break;
            case Bond.Friend: yield return new("Remove friend", () => Do(c => c.Unfriend(p.Id))) { Icon = MenuIcons.Minus, Help = $"{p.Name} isn't notified, and no longer sees what you share with friends." }; break;
        }
        if (p.Bond == Bond.Blocked) yield return new("Unblock", () => Do(c => c.Block(p.Id, false))) { Icon = MenuIcons.Check, Help = $"{p.Name} can contact you again, as far as you allow it." };
        else yield return new("Block", () => { })
        {
            Icon = MenuIcons.Muted, Help = $"{p.Name} can't contact or invite you, and always sees you as offline.",
            Sub = () =>
            [
                new($"Block {p.Name}", () => Do(c => c.Block(p.Id, true))) { Icon = MenuIcons.Muted, Help = $"{p.Name} isn't notified. In a party with both of you, they still see that you're there. You can unblock them at any time." },
                new("Cancel", () => { }) { Icon = MenuIcons.Previous },
            ],
        };
    }

    // ---- What one decides ----

    private static string Say(Audience a, string nobody = "No one") => a switch { Audience.Everyone => "Everyone", Audience.Friends => "Friends", _ => nobody };
    private static string Say(Presence p) => p switch { Presence.Busy => "Do not disturb", Presence.Hidden => "Appear offline", _ => "Online" };
    private void Set(Func<SocialPrefs, SocialPrefs> how) { if (Social is { } s) Do(c => c.SetSocial(how(s))); }

    internal MenuItem StatusItem() => new("Status", () => { })
    {
        Icon = MenuIcons.Person, Value = () => Say(Social?.Presence ?? default), Help = "How others on the server see you.",
        Sub = () => new[] { (Presence.Online, "Others see that you're online."), (Presence.Busy, "Messages and invitations don't appear on the screen. They wait in the menu."), (Presence.Hidden, "Others see you as offline. People in a party with you still see that you're there.") }
            .Select(o => new MenuItem(Say(o.Item1), () => Set(s => s with { Presence = o.Item1 }), Then.Stay) { Radio = true, On = () => Social?.Presence == o.Item1, Help = o.Item2 }),
    };

    /// <summary>Everything about who may know and do what.</summary>
    internal IEnumerable<MenuItem> Privacy()
    {
        if (Social is null) yield break;
        yield return StatusItem();
        MenuItem Choice(string label, string icon, string help, Func<SocialPrefs, Audience> of, Func<SocialPrefs, Audience, SocialPrefs> with, string nobody = "No one") => new(label, () => { })
        {
            Icon = icon, Help = help, Value = () => Say(Social is { } s ? of(s) : default, nobody),
            Sub = () => new[] { Audience.Nobody, Audience.Friends, Audience.Everyone }.Select(a => new MenuItem(Say(a, nobody), () => Set(s => with(s, a)), Then.Stay) { Radio = true, On = () => Social is { } s && of(s) == a, Help = help }),
        };
        if (_link.May.Has(Permissions.Activity))
        {
            yield return Choice("Share what you watch and play", MenuIcons.Film, "Shows it beside your name while it's on. The server doesn't keep a history of it.", s => s.Activity, (s, a) => s with { Activity = a });
            yield return new("Include titles", () => Set(s => s with { Titles = !s.Titles }), Then.Stay) { Icon = MenuIcons.About, On = () => Social?.Titles == true, Faint = Social.Activity == Audience.Nobody, Help = "When off, others only see the app, such as “Watching Netflix”." };
        }
        yield return Choice("Who can invite you to parties", MenuIcons.People, "Parties that you ask to join can always invite you.", s => s.Invites, (s, a) => s with { Invites = a });
        yield return Choice("Who can join your parties", MenuIcons.Plus, "They can join a party you host without an invitation. Everyone else needs one.", s => s.Join, (s, a) => s with { Join = a }, "Only invited people");
        if (_link.May.Has(Permissions.Messages)) yield return Choice("Who can message you", MenuIcons.Mail, "Also applies to recommendations. Messages in a party always work.", s => s.Messages, (s, a) => s with { Messages = a });
        if (_link.People.Where(p => p.Bond == Bond.Blocked).ToList() is { Count: > 0 } blocked)
            yield return new("Blocked people", () => { }) { Icon = MenuIcons.Muted, Value = () => $"{blocked.Count}", Sub = () => blocked.Select(p => new MenuItem(p.Name, () => { }) { Icon = MenuIcons.Person, Sub = () => BondWith(p) }) };
    }

    // ---- Recommendations ----

    /// <summary>Those that wait, the newest first. Null while they are not known.</summary>
    private List<Recommendation>? _tips;
    private bool _loadsTips;
    internal IReadOnlyList<Recommendation> Recommended => There ? _tips ?? [] : [];

    private async void LoadTips()
    {
        if (_link.State is { Social: null } or { Recommended: 0 }) { _tips = []; return; }
        if (_loadsTips || _link.Client is not { } c) return;
        _loadsTips = true;
        var me = Me;
        try { var all = await c.Recommended(); if (me == Me) { _tips = all; Changed?.Invoke(); } }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { }
        finally { _loadsTips = false; }
    }

    private void Tipped(Live live)
    {
        if (live.Text is { } gone) { if (_tips?.RemoveAll(t => t.Id == gone) > 0) Changed?.Invoke(); return; }
        Recommendation? tip;
        try { tip = live.Data?.Deserialize<Recommendation>(ServerClient.Json); }
        catch (JsonException) { return; }
        if (tip is null) return;
        _tips = [tip, .. (_tips ?? []).Where(t => t.Id != tip.Id && !(t.From == tip.From && t.Item.Key == tip.Item.Key))];
        Changed?.Invoke();
        if (!Quiet && !Silenced(tip.From)) Tell(tip.From, $"{Name(tip.From)} recommends", tip.Item.Title + (tip.Note is { } n ? $"\n“{n}”" : ""), new("Open", () => Open(tip), () => _tips?.Contains(tip) == true));
    }

    /// <summary>The line that leads to them. None while nothing waits.</summary>
    internal IEnumerable<MenuItem> Tips()
    {
        if (Recommended.Count > 0) yield return new("Recommended to you", () => { }) { Icon = MenuIcons.Film, Value = () => $"{Recommended.Count}", Help = "Films, series and videos from people on your server.", Sub = TipItems };
    }
    internal IEnumerable<MenuItem> TipItems() => Recommended.Select(t => new MenuItem(t.Item.Title, () => { })
    {
        Icon = MenuIcons.Film, Value = () => Name(t.From), Help = $"{AppOf(t.Item)}, from {Name(t.From)}.{(t.Note is { } n ? $" “{n}”" : "")}",
        Sub = () =>
        [
            new("Open", () => Open(t), Then.Leave) { Icon = MenuIcons.Play },
            new("Remove", () => Dismiss(t)) { Icon = MenuIcons.Trash, Help = $"{Name(t.From)} isn't notified." },
        ],
    });
    private static string AppOf(PartyItem i) => WebApp.All.FirstOrDefault(a => a.Id == i.App)?.Name ?? "Plex";

    private async void Dismiss(Recommendation t)
    {
        try { if (_link.Client is { } c) { _tips = await c.Dismiss(t.Id); Changed?.Invoke(); } }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { Tell(null, "Something went wrong", e is ServerRefused ? e.Message : "The server isn't responding. Check that it's on."); }
    }

    private async void Open(Recommendation t)
    {
        CloseMenu();
        var i = t.Item;
        if (i.App == PartyPlaces.Plex)
        {
            PlexItem? found = null;
            var why = "It isn't in your Plex library.";
            if (!_window.HasPlex) why = "This VibeCast isn't connected to Plex.";
            else if (PartyPlaces.IsTitle(i.App, i.Key))
                try { found = await _window.FindForParty(i.Key); }
                catch (Exception e) when (Errors.IsNetwork(e)) { why = "Plex isn't responding."; }
            if (found is null) Tell(null, $"Can't open {i.Title}", why); else Details.Open(_window, found);
            return;
        }
        if (WebApp.All.FirstOrDefault(a => a.Id == i.App) is not { } app || PartyPlaces.Address(i.App, i.Key) is not { } url) { Tell(null, $"Can't open {i.Title}", "This VibeCast may need an update for it."); return; }
        if (i.App is "youtube" or "netflix") _window.SwitchTo(app, new WebPlace(i.App, i.Key, i.Title, "", i.Picture, 0, 0, 0)); else _window.SwitchTo(app, null, url);
    }

    /// <summary>The line to recommend something of a streaming app.</summary>
    internal IEnumerable<MenuItem> Recommend(PartyItem? item) => item is null || !PartyPlaces.IsTitle(item.App, item.Key) ? [] : RecommendWith(() => Task.FromResult<PartyItem?>(item), item.Title);
    /// <summary>The same for Plex, where whole series can be recommended too.</summary>
    internal IEnumerable<MenuItem> Recommend(PlexItem title) => title.Type is not ("movie" or "episode" or "show") || title.GuidUri is not null && Tip(title) is null ? [] : RecommendWith(async () => Tip(await Whole(title)), title.Type == "episode" ? title.DisplayTitle : title.Title);
    private PartyItem? Tip(PlexItem title) => title.Type != "show" ? Of(title) : title.GuidUri is { } g && PartyPlaces.IsSeries(g) ? new("", PartyPlaces.Plex, g, title.Title, null, "") : null;

    private IEnumerable<MenuItem> RecommendWith(Func<Task<PartyItem?>> what, string title)
    {
        if (Social is null || !_link.May.Has(Permissions.Messages)) yield break;
        List<Person> Takers() => [.. Sorted(_link.People.Where(p => p.Id != Me && !p.NoMessages && p.Bond != Bond.Blocked)).OrderByDescending(p => p.Bond == Bond.Friend)];
        if (Takers().Count == 0) yield break;
        yield return new("Recommend", () => { })
        {
            Icon = MenuIcons.Mail, Help = "Sends this title to someone on your server.",
            Sub = () => Takers().Select(p => new MenuItem(p.Name, async () =>
            {
                try
                {
                    if (await what() is not { } item) { Tell(null, $"Can't recommend {title}", "Plex can't identify this title."); return; }
                    if (_link.Client is not { } c) return;
                    await c.Recommend(new([p.Id], item));
                    Tell(p.Id, $"Recommended to {p.Name}", title);
                }
                catch (Exception e) when (ServerLink.IsNetwork(e) || e is HttpRequestException) { Tell(null, "Something went wrong", e is ServerRefused ? e.Message : "The server isn't responding. Check that it's on."); }
            }) { Icon = MenuIcons.Person, Value = () => p.Bond == Bond.Friend ? "Friend" : "", Help = $"Sends {title} to {p.Name}." }),
        };
    }

#if DEBUG
    internal string DescribeSocial() => $"social {Social} shares={_shares?.Text ?? "nothing"} tips={string.Join(",", Recommended.Select(t => $"{t.Item.Title} from {Name(t.From)}"))} people={string.Join(", ", _link.People.Where(p => p.Id != Me).Select(p => $"{p.Name}: {StatusOf(p)} {p.Bond} {p.Entry}"))} note={_note.Said}";
#endif
}
