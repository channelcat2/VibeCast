using VibeCast.Core;

namespace VibeCast;

/// <summary>The party in the quick menu. It is the one place for everything about it.</summary>
public sealed partial class Together
{
    private const int MostNext = 5, MostAsked = 5, FaceSize = 84;

    /// <summary>The party is what one sees now, in the quick menu.</summary>
    internal bool Shown => _window.Escape.Shows(PopupMenu.PartySection);
    private void CloseMenu() { if (_window.Escape.Quick) _window.Escape.Close(); }

    /// <summary>The code for a phone, which has a card of its own.</summary>
    internal PartyPhones Phones { get; private set; } = null!;
    private void StartCard()
    {
        Phones = new(this, _link);
        Phones.Changed += () => _window.Escape.Refresh();
        Heres += () => { if (Shown) _window.Escape.Refresh(); };
    }

    /// <summary>
    /// Its button in the bar. It is there from the first day, for nobody finds out about parties otherwise, but a game that one plays alone stays without it.
    /// </summary>
    internal BarSection? Section(Func<MenuItem, MenuItem> wrap)
    {
        if (_window.InGame && Party is null && Invited is null && !_wanted2) return null;
        var me = There ? Who(Me) : null;
        return new(PopupMenu.PartySection, "Party", MenuIcons.People, () => Now() is var c ? c with { Rows = [.. c.Rows.Select(r => (IReadOnlyList<BarSpot>)[.. r.Select(s => s with { Item = wrap(s.Item) })])] } : c)
        {
            Face = me is null ? null : size => VibeCast.Faces.Of(me, size), FaceKey = $"{me}", News = NewsIcon,
        };
    }

    private BarCard Now()
    {
        if (!_link.Joined && !There) return new("Watch together", "Watch and play in sync with friends.",
        [
            Do("Enter invitation code", MenuIcons.Mail, () => _window.OpenAtHome(() => new JoinScreen(_window, code: true)), null, Then.Leave) with { First = true },
            Do("Set up a server", SettingsScreen.ServerIcon, () => _window.OpenAtHome(() => new JoinScreen(_window)), "Then you can invite others", Then.Leave),
        ]);
        if (_link is { Online: true, State.Closed: { } closed }) return new("Party", closed, [Do(_link.State.Login?.Needed == true ? "Sign in" : "Server settings", SettingsScreen.ServerIcon, () => _window.OpenAtHome(() => _link.State.Login?.Needed == true ? new JoinScreen(_window) : new SettingsScreen(_window).At("Server")), null, Then.Leave) with { First = true }]);
        if (!There) return _link.Online && _link.Me is null
            ? new("Party", "Choose a profile to use parties.", [Do("Choose profile", MenuIcons.Person, () => _window.OpenAtHome(() => new JoinScreen(_window)), null, Then.Leave) with { First = true }])
            : new("Party", "The VibeCast server isn't responding.", [Do("Server settings", SettingsScreen.ServerIcon, () => _window.ShowSettings("Server"), null, Then.Leave) with { First = true }]);
        return Party is { } party ? InParty(party) : Invited is { } call ? Called(call) : Alone_();
    }

    private static BarSpot Do(string label, string icon, Action act, string? note = null, Then then = Then.Stay, string? help = null) => new(new(label, act, then) { Icon = icon, Help = help }, SpotKind.Button) { Note = note };
    private static BarSpot List(string label, string icon, Func<IEnumerable<MenuItem>> items, string? note = null, int count = 0) => new(new(label, () => { }) { Icon = icon, Sub = items }, SpotKind.Button) { Note = note, Count = count };

    private BarCard Called(PartyCall call)
    {
        return new($"{Name(call.From)} invites you", "Watch and play together, each from your own home.",
        [
            Do(JoinLabel(call), MenuIcons.Check, () => Join(call), null, Then.Leave) with { First = true },
            Do("Decline", MenuIcons.Minus, () => Ask(new(PartyDo.Decline, call.Party))),
        ]);
    }

    /// <summary>Nobody is there yet, so it shows whom one could ask.</summary>
    private BarCard Alone_()
    {
        var people = Invitable.ToList();
        var may = _link.May.Host;
        List<BarSpot> some = may ? [.. people.Take(people.Count > MostAsked + 1 ? MostAsked : MostAsked + 1).Select(Person_)] : [];
        if (may && people.Count > MostAsked + 1) some.Add(new(new("More people", () => { }) { Icon = MenuIcons.People, Sub = Asked }));
        List<BarSpot> does = [.. Waits()];
        foreach (var p in Sorted(_link.People).Where(p => p.Entry == VibeCast.Core.Entry.Open).Take(2)) does.Add(Do($"Join {p.Name}'s party", MenuIcons.Check, () => Enter(p.Id), null, Then.Leave));
        if (may && Item() is { } mine) does.Add(Do("Watch together", MenuIcons.Play, () => PlayThis(mine, _here.Player.At), TitleMenus.Short(mine.Title), Then.Close));
        if (MayBegin) does.Add(Do("Start party", MenuIcons.People, () => _window.OpenAtHome(() => new PartyStartScreen(_window)), null, Then.Leave));
        // Where nobody is on the server yet, there is nothing else to begin with.
        if (MayBringIn && people.Count == 0) does.Add(new(BringIn, SpotKind.Button));
        if (Recommended.Count > 0) does.Add(List("Recommended to you", MenuIcons.Film, TipItems, count: Recommended.Count));
        if (_link.People.Count > 1) does.Add(List("People", MenuIcons.People, Everybody));
        does.Add(MayBringIn && people.Count > 0 || may ? List("More", BarCard.Dots, Rarely) : List("Profile", MenuIcons.Person, Mine));
        return new("Party", may ? people.Count > 0 ? "Choose someone to invite." : "Invite someone to watch and play together." : "Invitations appear here.", some, does);
    }

    private MenuItem BringIn => new("Invite someone new", () => _window.ShowSettings("Server"), Then.Leave) { Icon = MenuIcons.Plus, Help = "People who aren't on the server need a code first. Choose Invite people there." };

    /// <summary>What is wanted less often while there is no party.</summary>
    private IEnumerable<MenuItem> Rarely()
    {
        if (MayBringIn && Invitable.Any()) yield return BringIn;
        if (_link.May.Host) yield return new("Phones", OpenPhones, Then.Stay) { Icon = PartyPhones.Icon };
        yield return new("Profile", () => { }) { Icon = MenuIcons.Person, Sub = Mine };
    }

    /// <summary>All on the server, with what there is to do with each.</summary>
    private IEnumerable<MenuItem> Everybody() => Sorted(_link.People.Where(p => p.Id != Me)).Select(p => new MenuItem(p.Name, () => { })
        { Icon = p.Bond == Bond.Asks ? MenuIcons.Bell : MenuIcons.Person, Face = p.Bond == Bond.Asks ? null : size => VibeCast.Faces.Of(p, size), FaceKey = $"{p}", Value = () => p.Bond == Bond.Asks ? "Friend request" : TitleMenus.Short(StatusOf(p)), Help = StatusOf(p) + (p.Bond == Bond.Friend ? ". You're friends." : "."), Sub = () => ForPerson(p.Id) });

    private BarSpot Person_(Person p) => new(new(p.Name, () => Invite(p.Id), Then.Stay) { Help = $"Invites {p.Name} to a party with you." }, SpotKind.Face)
    {
        Draw = () => new System.Windows.Controls.Border { Child = VibeCast.Faces.Of(p, FaceSize), Opacity = p.Online ? 1 : 0.5 }, Key = $"{p}", Note = Party?.Invited.Contains(p.Id) == true ? "Invited" : TitleMenus.Short(StatusOf(p)),
    };

    private IEnumerable<BarSpot> Waits() => Waiting().Select(i => new BarSpot(i, SpotKind.Button) { Note = i.Value?.Invoke() });

    private BarCard InParty(Party party)
    {
        var over = _window.OverGame.HasScreen;
        var count = Crowd().Count;
        // What most would want now, only while there is something like that.
        List<BarSpot> now = [.. Waits()], next = [], does = [];
        foreach (var t in Tiles().Where(t => t.Now))
            now.Add(new(new(t.Label, t.Do, t.Then) { Icon = t.Icon, Sub = t.Sub }, SpotKind.Button) { Note = t.Detail is { } d ? TitleMenus.Short(d) : null, Count = t.Count, First = t.First });
        foreach (var i in party.Queue.Take(party.Queue.Count > MostNext + 1 ? MostNext : MostNext + 1))
            next.Add(new(new(i.Title, () => { }) { Sub = () => QueueItem(i, stays: true), Help = $"Up next, added by {(i.By == Me ? "you" : Name(i.By))}." }, SpotKind.Picture)
            {
                Draw = () => Small(party, i), Key = $"{i.Id} {party.Thumbs(i.Id, true).Count()} {party.Thumbs(i.Id, false).Count()}", Note = i.By == Me ? "Added by you" : $"Added by {Name(i.By)}",
            });
        if (party.Queue.Count > next.Count) next.Add(new(new("All", () => { }) { Sub = QueueItems, Help = "The whole queue." }, SpotKind.Picture)
            {
                Draw = () => new System.Windows.Controls.Border { Width = 204, Height = 114, CornerRadius = new(14), Background = Theming.PanelHigh, Child = QuickBar.Centred(MenuIcons.Episodes, 46, Theming.Dim, 2.1) }, Key = "all", Note = $"{party.Queue.Count} titles",
            });
        if (CanReact && !over)
        {
            // Up from the bar leads to the one that was sent last.
            foreach (var (n, e) in LastSent.Concat(Reaction.First).Distinct().Take(4).Index()) does.Add(new(new($"Send {e}", () => Use(e), Then.Stay), SpotKind.Emoji) { Draw = () => Picture(e, 60), Key = e, Lands = n == 0 });
            does.Add(new(new("More emojis", () => OpenQuick(), Then.Close) { Icon = MenuIcons.Plus }, SpotKind.Emoji));
            does.Add(new(new("Aim and fire", TakeAim, Then.Close), SpotKind.Emoji) { Draw = () => Picture(Shot.Aiming, 60), Key = Shot.Aiming });
        }
        does.Add(List(count == 1 ? "Invite" : "People", count == 1 ? MenuIcons.Plus : MenuIcons.People, count == 1 ? Asked : People) with { First = count == 1 && now.Count == 0 });
        if (CanReact && !over) does.Add(Do("Messages", MenuIcons.Mail, () => Write(null), null, Then.Close) with { Count = Unread });
        does.Add(List("More", BarCard.Dots, More));
        does.Add(new(Leave(party) with { Label = Host && party.Members.Count == 1 ? "End party" : "Leave" }, SpotKind.Button));
        var about = party.Now is { } on ? $"{(on.Paused ? "Paused" : "Now playing")}: {TitleMenus.Short(on.Item.Title)}" : party.Queue.Count > 0 ? "Up next" : Mood();
        return new(count == 1 ? "Party" : $"Party of {count}", about, now, next, does);
    }

    private System.Windows.FrameworkElement Small(Party party, PartyItem i)
    {
        var picture = PartyLook.Thumb(_window, i, 204, 114, 14, CancellationToken.None);
        if (PartyLook.Thumbs(party.Thumbs(i.Id, true).Count(), party.Thumbs(i.Id, false).Count(), 18) is not { } votes) return picture;
        picture.Children.Add(new System.Windows.Controls.Border
        {
            Child = votes, Background = QuickBar.Glass, CornerRadius = new(12), Padding = new(9, 3, 9, 4), Margin = new(7), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
        });
        return picture;
    }

    /// <summary>Somebody else to ask, and then everybody in the party and how it goes for them.</summary>
    private IEnumerable<MenuItem> People()
    {
        if (Party is not { } party) yield break;
        if (Asked().Any()) yield return new("Invite", () => { }) { Icon = MenuIcons.Plus, Sub = Asked, Help = "Ask someone else to join the party." };
        foreach (var p in Crowd())
            yield return new(Numbered(p.Id), () => { }) { Icon = IsGuest(p.Id) ? PartyPhones.Icon : MenuIcons.Person, Face = IsGuest(p.Id) ? null : size => VibeCast.Faces.Of(p, size), FaceKey = $"{p}", Value = () => party.Host == p.Id && StateOf(p.Id) == PartyIs.Nothing ? "Host" : SayOf(p.Id), Sub = () => p.Id == Me ? Mine() : ForPerson(p.Id) };
        foreach (var id in party.Invited.Where(i => !party.Members.Contains(i))) yield return new(Name(id), () => { }) { Icon = MenuIcons.Person, Face = Who(id) is { } who ? size => VibeCast.Faces.Of(who, size) : null, FaceKey = $"{Who(id)}", Value = () => "Invited", Sub = () => ForPerson(id) };
    }

    /// <summary>What is wanted less often: what one can do, what the host decides, and what is only about oneself.</summary>
    private IEnumerable<MenuItem> More()
    {
        if (Party is not { } party) yield break;
        var rest = Tiles().Where(t => !t.Now).ToLookup(t => t.Opens, t => new MenuItem(t.Label, t.Do, t.Then) { Icon = t.Icon, Sub = t.Sub, On = t.On, Value = t.Count > 0 ? () => $"{t.Count}" : t.Detail is { } d ? () => TitleMenus.Short(d) : null });
        foreach (var act in rest[false]) yield return act;
        foreach (var follow in FollowLine()) yield return follow;
        if (party.Now?.Item is { App: not PartyItem.Game } && !With)
            yield return new("Picture-in-picture", () => { if (_noCorner) (_noCorner, _wanted) = (false, false); else _noCorner = true; if (!_noCorner && !_watch.Browsing) _watch.Browse(); _ = Look(); }, Then.Stay)
            {
                Icon = MenuIcons.Screen, On = () => !_noCorner && _watch.Browsing, Help = "Shows what the party is watching in a corner while you browse. It turns on again the next time you leave the film.",
            };
        foreach (var way in rest[true]) yield return way;
        foreach (var stop in StopLine()) yield return stop; // Not beside Pause, where it would be pressed by mistake.
        var rules = ModeLine().Concat(ByHost()).ToList();
        if (rules.Count > 0) yield return MenuItem.Heading(Host ? "Host controls" : "Party");
        foreach (var rule in rules) yield return rule;
        yield return MenuItem.Heading("You");
        yield return new("Display and sounds", () => { }) { Icon = MenuIcons.Screen, Sub = OnScreen, Help = "People on screen, name tags and reaction sounds. Only affects your device." };
        yield return new("Profile", () => { }) { Icon = MenuIcons.Person, Value = () => Who(Me)?.Name ?? "", Help = "Change your character, name or clothes, or switch to someone else.", Sub = Mine };
    }

    // ---- Phones ----

    internal void OpenPhones()
    {
        if (!Shown) OpenPanel();
        if (!Shown) return;
        Phones.Show(false);
        _window.Escape.Push(PhoneCard, Phones.Close);
    }

    private BarCard PhoneCard()
    {
        var party = Party;
        var mine = party?.Phones?.Where(p => Phones.Guest ? p.Of is null : p.Of is not null && p.Of == Me).ToList() ?? [];
        BarSpot Kind(string label, bool guest) => new(new(label, () => { if (Phones.Guest != guest || Phones.Connected) Phones.Show(guest); }, Then.Stay) { Icon = Phones.Guest == guest ? MenuIcons.Check : null }, SpotKind.Button);
        // Everybody sees who is there. A guest's is the host's to disconnect.
        var phones = mine.Select(p => Do(p.Of is null ? p.Name : "Your phone", PartyPhones.Icon, () => { if (p.Of is not null || Host) HangUp(p.Id); }, p.Of is not null || Host ? "Disconnect" : p.Online ? "Connected" : "Asleep")).Take(5).ToList();
        if (Phones.Guest && Host && Phones.Link is not null) phones.Add(Do("Create a new code", MenuIcons.Reload, NewGuestCode, mine.Count > 0 ? "Disconnects all" : null));
        var about = Phones.Connected ? "To connect another one, choose My phone again."
            : Phones.Guest ? "Anyone who scans it joins as a guest with their own name. It works until the party ends."
            : "This phone will act as you. The code works once, so only scan it with your own phone.";
        if (Phones.Link is not null && Phones.Warns) about += " The browser shows a security warning first. Choose to continue to the site.";
        return new("Phones", "Scan the code to react, write messages and add YouTube videos.", [Kind("My phone", false), Kind("Guests", true)], phones)
        {
            Body = () => Phones.Body(about), BodyKey = $"{Phones.Guest} {Phones.Link} {Phones.Wrong} {Phones.Connected} {about}",
        };
    }

    // ---- Friends who are online ----

    /// <summary>Whoever pauses a film while others are there hears a few times that one can watch together, and never again once they did.</summary>
    internal void Suggest()
    {
        var set = _window.Settings;
        if (!There || Party is not null || !_link.May.Host || set.PartyKnown || set.PartyHints >= 3 || Environment.TickCount64 - _suggested < 3_600_000 && _suggested != 0) return;
        var there = _link.People.Where(p => p.Id != Me && p.Online).Select(p => p.Id).ToList();
        if (there.Count == 0) return;
        _suggested = Environment.TickCount64;
        set.PartyHints++;
        set.Save();
        Tell(there[0], $"{Names(there)} {(there.Count == 1 ? "is" : "are")} online", $"{QuickKey} to watch together.");
    }
    private long _suggested;
    /// <summary>How the quick menu opens with what is in somebody's hand.</summary>
    internal static string QuickKey => InHand.With switch
    {
        Core.Hand.Controller => $"Press {InHand.Name(Nav.Escape)}", Core.Hand.Keyboard => "Hold Esc", Core.Hand.Mouse => "Click the round button at the right", _ => InHand.Holds ? "Press Input" : "Press Menu",
    };
}
