using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The settings of the VibeCast server: connecting to one, your own profile, who else is there, and letting others in.</summary>
public sealed class ServerScreen : Screen
{
    private readonly IShell _shell;
    private readonly ServerLink _link;
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly LookBorder _picture = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = Ui.Label("", 32, bold: true), _help = Ui.Label("", 22, Theming.Dim), _code = Ui.Label("", 84, Theming.Accent, true);
    private readonly LookBorder _detail = new() { CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 32, 34, 34), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Dictionary<MenuItem, Person> _ofItem = new(ReferenceEqualityComparer.Instance);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<MenuItem, Invite> _openItem = new(ReferenceEqualityComparer.Instance);
    private List<Invite> _invites = [];
    private ServerAdmin? _admin;
    private Invite? _made; // Shown beside "Invite people" until its time is over.
    private string? _problem, _face; // The second is whose character is beside the list.
    private DateTime _asked;
    private int _turn;
    private bool _closed;

    public ServerScreen(IShell shell)
    {
        (_shell, _link) = (shell, shell.Link);
        _detail.Child = Ui.Stack(_picture, _title.Margin(0, 20, 0, 0), _code, _help.Margin(0, 10, 0, 0));
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Highlighted += _ => { _problem = null; Explain(); };
        InHand.While(this, Explain);
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item => item.Do();
        _tick.Tick += (_, _) => { if (_made is { } m && Left(m) <= TimeSpan.Zero) { _made = null; _tick.Stop(); } Explain(); };
        _link.Changed += OnChanged;
        if (Connecting is { } connecting) connecting.Changed += Refill;
        Fill(1);
    }

    private Connecting? Connecting => (_shell as MainWindow)?.Connecting;
    private void Refill() { if (_closed) return; Fill(_list.Index); _shell.Together.Refresh(); }

    private void OnChanged() { Fill(_list.Index); _ = Look(); }

    /// <summary>Asks for what the server tells only those who may know: the open invitations, and what admins see.</summary>
    private async Task Look()
    {
        if (_link.Client is not { } c || _link.State is not { May: { } may, Me: not null }) return;
        var turn = ++_turn;
        try
        {
            var (invites, asked) = (await c.Invites(), DateTime.UtcNow);
            var admin = may.Manage ? await c.Admin() : null;
            var connects = Shares ? await c.Connected() : null;
            if (_closed || turn != _turn) return;
            (_invites, _asked, _admin, _connects) = (invites, asked, admin, connects);
            if (_made is { } m && _invites.All(i => i.Id != m.Id)) _made = null;
            Fill(_list.Index);
            if (admin?.WebName?.Is != WebNameState.Working) return;
            await Task.Delay(5000); // The certificate takes a minute or two.
            if (!_closed && turn == _turn) _ = Look();
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { }
    }

    private TimeSpan Left(Invite i) => _asked.AddSeconds(i.Seconds) - DateTime.UtcNow;
    private static string Code(Invite i) => i.Code.Length == ServerInvite.Length ? ServerInvite.Show(i.Code) : $"{i.Code[..3]} {i.Code[3..]}";
    private static string Show(Level l) => l switch { Level.None => "", _ => l.ToString() };
    private string For(Invite i) => i.For is { } id ? id == _link.Me?.Id ? "Your other device" : $"Another device of {Called(id)}" : $"New {i.Level.ToString().ToLowerInvariant()}";
    private string Called(string id) => _link.People.FirstOrDefault(p => p.Id == id)?.Name ?? "someone";

    private void Fill(int index)
    {
        _ofItem.Clear();
        _openItem.Clear();
        _list.Fill(Items().ToList(), index);
        Explain();
    }

    private IEnumerable<MenuItem> Items()
    {
        if (!_link.Joined)
        {
            yield return MenuItem.Heading("VibeCast server");
            yield return new("Connect to a server", () => _shell.Open(new JoinScreen(_shell)), Then.Open)
            {
                Icon = SettingsScreen.ServerIcon,
                Help = (_link.Lost is { } lost ? lost + "\n\n" : "") + "A VibeCast server brings your devices, friends and family together: watch parties, shared games and saves, and phones that join in. Everyone who connects has a profile.\n\nServers on your home network are found automatically. You need a code to connect.",
            };
            if (!ServerHere.Installed) yield return new("Set up a server on this PC", () => _shell.Open(new JoinScreen(_shell, true)), Then.Open)
            {
                Icon = MenuIcons.Screen, Help = "Installs a server that runs in the background, and connects to it. Best on a PC that is always on.\n\nFor a NAS, Docker or Linux, see channelcat2.github.io/VibeCast/server-install",
            };
            yield break;
        }
        yield return MenuItem.Heading(_link.Title + (_link.Online ? "" : " (not responding)"));
        if (_link.State is { Closed: { } closed } state)
            yield return state.Login?.Needed == true ? new("Sign in", () => _shell.Open(new JoinScreen(_shell)), Then.Open) { Icon = MenuIcons.Bell, Value = () => "Required", Help = "Everyone on this server signs in with an account. Until you do, parties, friends and shared games are unavailable.\n\n" + AccountScreen.Kept }
                : new("No access", () => { }, Then.Stay) { Icon = MenuIcons.Bell, Help = closed };
        if (_link.Me is { } me)
        {
            var you = new MenuItem(me.Name, Edit, Then.Open) { Icon = MenuIcons.Person, Value = () => me.Level == Level.None ? "You" : $"You, {Show(me.Level).ToLowerInvariant()}", Help = "Change your name, character, clothes and colour. Everyone on the server sees the change." };
            _ofItem[you] = me;
            yield return you;
        }
        if (_link is { Me: not null, State.Login: { Offered.Count: > 0, Needed: false } or { Mine.Count: > 0, Needed: false } })
            yield return new("Sign-in", () => _shell.ShowMenu(null, Accounts, "Sign-in"), Then.Open) { Icon = MenuIcons.Leave, Value = () => _link.State?.Login?.Mine is { Count: > 0 } all ? string.Join(", ", all.Select(a => Logins.NameOf(a.Service))) : "Not signed in", Help = "With an account, the server knows you on all your devices. " + AccountScreen.Kept };
        if (_shell.Together.Social is not null)
        {
            yield return new("Friends and privacy", () => _shell.ShowMenu(null, _shell.Together.Privacy, "Friends and privacy"), Then.Open) { Icon = MenuIcons.People, Value = () => _shell.Together.Social?.Presence switch { Presence.Busy => "Do not disturb", Presence.Hidden => "Appear offline", _ => "" }, Help = "Choose who can see what you're watching, message you and invite you. What you watch and play is never shared unless you turn it on." };
            if (_shell.Together.Recommended.Count > 0) yield return new("Recommended to you", () => _shell.ShowMenu(null, _shell.Together.TipItems, "Recommended to you"), Then.Open) { Icon = MenuIcons.Film, Value = () => $"{_shell.Together.Recommended.Count}", Help = "Films, series and videos from people on your server." };
        }
        if (_link.Me is null || _link.May.AddPerson || _link.State?.Mine?.Count > 1) yield return new(_link.Me is null ? "Choose profile" : "Switch profile", () => { if (_link.Me is not null && _shell is MainWindow { Settings.Viewers.Count: > 1 } w) w.AskWho(); else _shell.Open(new JoinScreen(_shell)); }, Then.Open) { Icon = MenuIcons.Leave, Help = "Switch to another profile on this VibeCast, or create a new one." };
        // This one is left under "Disconnect".
        if (_link.Me is { } my && _admin?.Devices.Where(d => d.People.Contains(my.Id) && d.Id != _link.State?.Device).ToList() is { Count: > 0 } mine)
            yield return new("Your other devices", () => _shell.ShowMenu(null, () => mine.Select(Theirs), "Your other devices"), Then.Open) { Icon = MenuIcons.Screen, Value = () => $"{mine.Count}", Help = "Other devices connected with your profile. Disconnect any you no longer use." };
        if (_link.State?.May is null) yield return new("Invite people", () => Invite(new(Level.Member)), Then.Stay) { Icon = MenuIcons.Plus, Help = "Creates a code to connect another VibeCast to this server. Each code works once." };
        else if (_link.May.Invite) yield return new("Invite people", Choose, Then.Stay) { Icon = MenuIcons.Plus, Help = "Creates a code to connect another VibeCast. You choose who it's for and their permissions. Each code works once." };
        else if (_link.Me is not null) yield return new("Connect another device", () => Invite(new(Level.None, true)), Then.Stay) { Icon = MenuIcons.Plus, Help = "Creates a code to connect another of your devices with your profile and saves. The code works once." };
        if (Shares && _connects is { } gives) yield return new("Plex and downloads", () => { _ = LoadShelves(); _shell.ShowMenu(null, Shared, "Plex and downloads"); }, Then.Open)
        {
            Icon = MenuIcons.Film, Value = () => (gives.Plex?.On, gives.Downloads) switch { (true, true) => "Shared", (true, _) => "Plex shared", (_, true) => "Downloads shared", _ => "Off" },
            Help = "Let people on this server watch your Plex and use your Reelhound. You choose which groups. They connect with one press, and you can remove anyone's access.",
        };
        else if (Connecting is { Any: true } connecting) yield return new("Plex and downloads", () => _shell.ShowMenu(null, Mine, "Plex and downloads"), Then.Open)
            { Icon = MenuIcons.Film, Value = () => string.Join(", ", Kinds.Where(k => connecting.Line(k) is not null).Select(k => $"{Connecting.NameOf(k)}: {connecting.Short(k).ToLowerInvariant()}")), Help = "What the owner of this server shares with you." };
        if (_invites.Count > 0) yield return MenuItem.Heading("Pending invitations");
        foreach (var i in _invites)
        {
            var item = new MenuItem(For(i), () => Manage(i), Then.Open) { Icon = MenuIcons.Mail, Value = () => $"{Ui.Time((long)Math.Max(0, Left(i).TotalMilliseconds))} left" };
            _openItem[item] = i;
            yield return item;
        }
        var others = Together.Sorted(_link.People.Where(p => p.Id != _link.Me?.Id)).ToList();
        if (others.Count > 0) yield return MenuItem.Heading("People");
        foreach (var p in others)
        {
            var item = new MenuItem(p.Name, () => Manage(p), Then.Open) { Icon = p.Bond == Bond.Asks ? MenuIcons.Bell : MenuIcons.Person, Value = () => p.Bond == Bond.Asks ? "Friend request" : (p.Level == Level.None ? "" : Show(p.Level) + ", ") + (p.Bond == Bond.Friend ? "friend, " : "") + (p.Bond == Bond.Blocked ? "blocked" : p.Online ? "online" : "offline") };
            _ofItem[item] = p;
            yield return item;
        }
        if (_admin is { } admin && _link.May.Manage)
        {
            var o = admin.Options;
            yield return MenuItem.Heading("Server settings");
            yield return new("Name", Rename, Then.Open) { Icon = SettingsScreen.ServerIcon, Value = () => o.Title, Help = "The name shown to everyone." };
            if (admin.Groups is not null) foreach (var item in Rules(admin)) yield return item;
            else yield return new("Members can invite people", () => Set(o with { MembersInvite = !o.MembersInvite }), Then.Stay) { Icon = MenuIcons.People, On = () => o.MembersInvite, Help = "When on, members can invite new members and guests. When off, only admins can." };
            if (admin.Groups is null) yield return new("Members can add games", () => Set(o with { MembersAddGames = !o.MembersAddGames }), Then.Stay) { Icon = MenuIcons.Pad, On = () => o.MembersAddGames, Help = "When on, members can copy their own retro games to the server. When off, only admins can." };
            if (admin.Remote is { } remote)
            {
                const string about = "Lets people in other houses connect, without a VPN. They always need an invitation.";
                if (_link.Me is { Owner: true }) yield return new("Remote access", () => Remote(!remote), Then.Stay) { Icon = MenuIcons.Wifi, On = () => remote, Help = _reach ?? about + (remote ? "" : " Your router has to forward TCP port 30053 to the server. After you turn this on, VibeCast checks the connection.") };
                else yield return new("Remote access", () => { }, Then.Stay) { Icon = MenuIcons.Wifi, Value = () => remote ? "On" : "Off", Help = about + " Only the server owner can change this." };
                if (remote) yield return new("Check connection", Check, Then.Stay) { Icon = MenuIcons.Reload, Help = _reach ?? "Checks whether the server can be reached from the internet. The website ifconfig.co is asked to try it." };
            }
            if (admin.MayWebName) yield return new("Web name for phones", WebName, Then.Open)
            {
                Icon = MenuIcons.Screen,
                Value = () => admin.WebName is not { } n ? "Not set" : n.Is switch { WebNameState.Ready => n.Name, WebNameState.Working => "Setting up", _ => "Not working" },
                Help = admin.WebName switch
                {
                    null => "Phones open the party page without a security warning. You need a free name from duckdns.org. It takes about two minutes.",
                    { Is: WebNameState.Ready } n => $"Phones open the party page at {n.Name} without a security warning. The certificate renews automatically.",
                    { Is: WebNameState.Working } n => $"Creating a certificate for {n.Name}. This takes a minute or two.",
                    var n => $"{n.Name}\n\n{n.Why}",
                },
            };
            yield return new("About this server", () => { }, Then.Stay)
            {
                Icon = MenuIcons.About, Value = () => admin.Version,
                Help = $"{(admin.Games == 1 ? "1 game file" : $"{admin.Games:N0} game files")}, {admin.GamesSize / 1e9:0.0} GB, {(admin.Devices.Count == 1 ? "1 device" : $"{admin.Devices.Count} devices")}. The server updates automatically when no party is active.",
            };
        }
        yield return MenuItem.Heading("This VibeCast");
        yield return new("Disconnect", Leave, Then.Open) { Icon = MenuIcons.Exit, Help = "Disconnects this VibeCast from the server. Your profile stays on the server in case you reconnect." };
    }

    // ---- Signing in, groups and permissions ----

    private IEnumerable<MenuItem> Accounts()
    {
        var login = _link.State?.Login;
        foreach (var a in login?.Mine ?? [])
            yield return new(Logins.NameOf(a.Service), () => { })
            {
                Icon = MenuIcons.Check, Value = () => "Signed in", Help = $"Since {DateTimeOffset.FromUnixTimeMilliseconds(a.Since).LocalDateTime:d MMMM yyyy}.",
                Sub = () => Sure($"Remove {Logins.NameOf(a.Service)}", "The server forgets this account. Your profile stays.", c => c.SignOut(a.Service)),
            };
        foreach (var id in login?.Offered ?? [])
            if (Logins.Of(id) is { } service && login!.Mine.All(m => m.Service != id))
                yield return new($"Sign in with {service.Name}", () => _shell.Open(new AccountScreen(_link, service, _shell.CloseScreen, _shell.CloseScreen)), Then.Leave) { Icon = MenuIcons.Person, Help = AccountScreen.Kept };
    }

    /// <summary>Who may do what on the server, for admins.</summary>
    private IEnumerable<MenuItem> Rules(ServerAdmin admin)
    {
        yield return new("Groups and permissions", () => _shell.ShowMenu(null, Groups, "Groups and permissions"), Then.Open) { Icon = MenuIcons.People, Value = () => $"{admin.Groups!.Count}", Help = "Choose what guests and members can do. With your own groups, you can give some people more. Admins can do everything." };
        yield return new("Guests at parties", () => Do(c => c.PartyGuests(!admin.PartyGuests)), Then.Stay) { Icon = MenuIcons.Screen, On = () => admin.PartyGuests, Help = "When on, people can bring guests to a party, who join with their phone and don't need a profile on this server. You choose who can do that under Groups and permissions." };
        if (admin.Logins is not { Count: > 0 } services) yield break;
        yield return new("Require sign-in", () => Do(c => c.SetLogin(new LoginRules(!admin.LoginRequired))), Then.Stay) { Icon = MenuIcons.Leave, On = () => admin.LoginRequired, Help = $"When on, everyone needs to sign in with {Or([.. services.Except(admin.LoginsOff ?? []).Select(Logins.NameOf)])} to use this server. Sign in yourself first. Guests who join a party with their phone don't need to." };
        yield return new("Sign-in services", () => _shell.ShowMenu(null, () => services.Select(s => new MenuItem(Logins.NameOf(s), () => Do(c => c.SetLogin(new LoginRules(Off: _admin?.LoginsOff?.Contains(s) == true ? [.. _admin.LoginsOff.Where(o => o != s)] : [.. _admin?.LoginsOff ?? [], s]))), Then.Stay)
            { Icon = MenuIcons.Person, On = () => _admin?.LoginsOff?.Contains(s) != true, Help = $"When off, people can't use {Logins.NameOf(s)} for new sign-ins on this server." }), "Sign-in services"), Then.Open) { Icon = MenuIcons.Settings, Value = () => $"{services.Except(admin.LoginsOff ?? []).Count()} of {services.Count}", Help = "Choose which accounts people can sign in with." };
    }
    private static string Or(List<string> all) => all.Count < 2 ? string.Concat(all) : string.Join(", ", all[..^1]) + " or " + all[^1];

    private IEnumerable<MenuItem> Groups()
    {
        foreach (var g in _admin?.Groups ?? [])
            yield return new(g.Name, () => { }) { Icon = MenuIcons.People, Value = () => g.Fixed ? "" : _link.People.Count(p => p.Groups?.Contains(g.Id) == true) is 1 ? "1 person" : $"{_link.People.Count(p => p.Groups?.Contains(g.Id) == true)} people",
                Help = g.Id switch { Permissions.Guests => "Everyone with the role Guest.", Permissions.Members => "Everyone with the role Member.", _ => "People in this group can do everything their role allows, and what you turn on here." }, Sub = () => Group(g.Id) };
        if (_admin?.Groups?.Count < Permissions.MostGroups) yield return new("New group", () => NameGroup(null), Then.Leave) { Icon = MenuIcons.Plus, Help = "Such as Family or Friends. Then choose what the group can do, and add people to it under People." };
    }

    private IEnumerable<MenuItem> Group(string id)
    {
        ServerGroup? Now() => _admin?.Groups?.Find(g => g.Id == id);
        if (Now() is not { } group) yield break;
        string? of = "";
        foreach (var p in _admin?.Permissions ?? [])
        {
            if (p.Of != of) yield return MenuItem.Heading(p.Of ?? (group.Fixed ? "Server" : "Server, on top of their role"));
            of = p.Of;
            if (Permissions.OwnersOnly(p.Id) && _link.Me is not { Owner: true }) { yield return new(p.Name, () => { }, Then.Stay) { Icon = MenuIcons.Film, Value = () => Now()?.May.Contains(p.Id) == true ? "On" : "Off", Help = p.Help }; continue; }
            yield return new(p.Name, () => Do(c => c.Allow(id, p.Id, Now()?.May.Contains(p.Id) != true)), Then.Stay) { Icon = p.Of switch { null => SettingsScreen.ServerIcon, "People" => MenuIcons.People, "Games" => MenuIcons.Pad, "From the owner" => MenuIcons.Film, _ => MenuIcons.Settings }, On = () => Now()?.May.Contains(p.Id) == true, Help = p.Help };
        }
        yield return MenuItem.Heading("Group");
        if (group.Changed) yield return new("Reset permissions", () => { }) { Icon = MenuIcons.Reload, Help = group.Fixed ? "Sets all permissions of this group back to how they were at first." : "Turns off all permissions of this group.", Sub = () => Sure("Reset permissions", "What you changed for this group is undone.", c => c.ResetGroup(id)) };
        if (group.Fixed) yield break;
        yield return new("Rename", () => NameGroup(group), Then.Leave) { Icon = MenuIcons.About };
        yield return new($"Delete {group.Name}", () => { }) { Icon = MenuIcons.Trash, Help = "People in it stay on the server, with what their role allows.", Sub = () => Sure($"Delete {group.Name}", "People in it stay on the server, with what their role allows.", c => c.DeleteGroup(id)) };
    }

    // ---- What the owner shares ----

    private static readonly string[] Kinds = Connects.All;
    private ConnectAdmin? _connects;
    private (PlexResource Server, string? Account, List<PlexShelf> Shelves, HashSet<string> Known)? _plex;
    private string? _noPlex; // Why it can't be shared from here.
    /// <summary>Whoever is here owns the server, which knows of this.</summary>
    private bool Shares => _link is { Me.Owner: true, State: { Closed: null, Connect: not null } };

    /// <summary>What there is to share, from the account that is signed in to Plex here.</summary>
    private async Task LoadShelves()
    {
        if (_plex is not null || _shell is not MainWindow w) return;
        try
        {
            if (!w.PlexSignedIn) _noPlex = "Sign in to Plex on this VibeCast first.";
            else if (await w.OwnPlexAsync() is not { } server) _noPlex = "Only the owner of a Plex server can share it. Sign in to Plex with that account on this VibeCast.";
            else if (w.Sharing() is not { } sharing) _noPlex = "Test copies never share a real server.";
            else
            {
                var shelves = (await sharing.LibrariesAsync(server.ClientIdentifier)).Where(l => l.IsVideo).ToList();
                var known = (await w.Server.GetLibrariesAsync()).Where(KnownTitles.Has).Select(l => l.Title).ToHashSet();
                (_plex, _noPlex) = ((server, await w.PlexNameAsync(default), shelves, known), null);
            }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _noPlex = PlexSharing.Why((e as System.Net.Http.HttpRequestException)?.StatusCode); }
        if (!_closed) _shell.Together.Refresh();
    }

    private async void Gives(Func<ServerClient, Task<ConnectAdmin>> what)
    {
        string? wrong = null;
        try { if (_link.Client is { } c) _connects = await what(c); else wrong = "The server isn't responding."; }
        catch (ServerRefused e) { wrong = e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { wrong = "The server isn't responding. Check that it's on."; }
        if (_closed) return;
        Refill();
        if (wrong is not null) _shell.Together.Say("Plex and downloads", wrong);
    }

    private async void SharePlex()
    {
        if (_connects?.Plex is { On: true } on) { Gives(c => c.SharePlex(on with { On = false })); return; }
        await LoadShelves();
        if (_plex is not { } p) { _shell.Together.Say("Can't share Plex", _noPlex ?? "Try again in a moment."); return; }
        if (p.Account is not { Length: > 0 } account) { _shell.Together.Say("Can't share Plex", "Your Plex account has no username. Choose one at plex.tv first."); return; }
        // What was chosen before, as far as it is still there. Personal videos are only shared when the owner turns them on.
        var before = _connects?.Plex is { } b && b.Key == p.Server.ClientIdentifier ? p.Shelves.Where(l => b.Libraries.Contains(l.Id)).Select(l => l.Id).ToList() : [];
        Gives(c => c.SharePlex(new(true, p.Server.ClientIdentifier, p.Server.Name, account, before.Count > 0 ? before : [.. p.Shelves.Where(l => p.Known.Contains(l.Title)).Select(l => l.Id)])));
    }

    private void ShareShelf(long id)
    {
        if (_connects?.Plex is not { } o) return;
        List<long> now = o.Libraries.Contains(id) ? [.. o.Libraries.Where(l => l != id)] : [.. o.Libraries, id];
        if (now.Count == 0) { _shell.Together.Say("Share at least one library", "To share none, turn off Share Plex."); return; }
        Gives(c => c.SharePlex(o with { Libraries = now }));
    }

    private async void ShareDownloads()
    {
        if (_connects is not { } now) return;
        if (!now.Downloads)
        {
            var wrong = _shell.Plugins.Downloads switch
            {
                null => "Add the Reelhound plugin in Settings > Plugins and connect it first.",
                ISharedDownloads s => await s.WhyNotAsync(),
                _ => "Update the Reelhound plugin in Settings > Plugins first.",
            };
            if (wrong is not null) { _shell.Together.Say("Can't share downloads", wrong); return; }
        }
        Gives(c => c.ShareDownloads(!now.Downloads));
    }

    private IEnumerable<MenuItem> Shared()
    {
        if (_connects is not { } now) yield break;
        yield return MenuItem.Heading("Plex");
        var on = now.Plex is { On: true };
        yield return new("Share Plex", SharePlex, Then.Stay) { Icon = MenuIcons.Film, On = () => _connects?.Plex is { On: true }, Help = "When on, people in the groups you choose can connect to your Plex server. Each gets their own invitation to their own Plex account, without downloads, and you see their Plex username. Your sign-in is never shared.\n\nWhen you turn this off, everyone loses the access they got here." + (_noPlex is { } no ? "\n\n" + no : "") };
        if (on)
        {
            yield return new("Libraries", () => { }) { Icon = MenuIcons.Folder, Value = () => _connects?.Plex?.Libraries.Count is 1 ? "1 library" : $"{_connects?.Plex?.Libraries.Count} libraries", Help = $"Choose what people see of {now.Plex!.Name}.",
                Sub = () => _plex is { } p && p.Server.ClientIdentifier == _connects?.Plex?.Key ? p.Shelves.Select(l => new MenuItem(l.Title, () => ShareShelf(l.Id), Then.Stay) { Icon = MenuIcons.Film, On = () => _connects?.Plex?.Libraries.Contains(l.Id) == true, Help = p.Known.Contains(l.Title) ? null : "Personal videos." })
                    : [new("Not available", () => { }, Then.Stay) { Icon = MenuIcons.About, Help = _noPlex ?? "This Plex server isn't the one in use here." }] };
            yield return Who(Permissions.Plex, "Who can use Plex");
        }
        yield return MenuItem.Heading("Downloads");
        yield return new("Share downloads", ShareDownloads, Then.Stay) { Icon = MenuIcons.Update, On = () => _connects?.Downloads == true, Help = "When on, people in the groups you choose can download films and series to your Plex with your Reelhound. Each device gets its own connection, without a code.\n\nWhen you turn this off, everyone loses the access they got here." };
        if (now.Downloads) yield return Who(Permissions.Downloads, "Who can download");
        if (now.People.Count > 0) yield return MenuItem.Heading("People");
        foreach (var p in now.People.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(p => p.Kind))
            yield return new(p.Name, () => { }) { Icon = MenuIcons.Person, Value = () => $"{Connecting.NameOf(p.Kind)}: {Stands(p)}", Help = About(p), Sub = () => Theirs(p) };
        if (on || now.Downloads) yield return new("How it works", () => { }, Then.Stay) { Icon = MenuIcons.About, Help = "Access is given and removed while VibeCast is open here, signed in to your Plex and connected to your Reelhound. If it's closed, this happens the next time you open it.\n\nAdmins can use everything you share." };
        if (Connecting?.Line(Connects.Downloads) is null || _shell.Plugins.Downloads is ISharedDownloads { Own: true }) yield break;
        yield return MenuItem.Heading("On this VibeCast");
        foreach (var item in Mine()) yield return item;
    }

    private MenuItem Who(string permission, string label) => new(label, () => { })
    {
        Icon = MenuIcons.People, Help = "Choose the groups. Admins always can.",
        Value = () => _admin?.Groups?.Where(g => g.May.Contains(permission)).Select(g => g.Name).ToList() is { Count: > 0 } names ? TitleMenus.Short(string.Join(", ", names)) : "Admins only",
        Sub = () => (_admin?.Groups ?? []).Select(g => new MenuItem(g.Name, () => Do(c => c.Allow(g.Id, permission, _admin?.Groups?.Find(n => n.Id == g.Id)?.May.Contains(permission) != true)), Then.Stay)
            { Icon = MenuIcons.People, On = () => _admin?.Groups?.Find(n => n.Id == g.Id)?.May.Contains(permission) == true, Help = g.Id switch { Permissions.Guests => "Everyone with the role Guest. People who join a party with their phone never get it.", Permissions.Members => "Everyone with the role Member.", _ => "People in this group." } }),
    };

    private static string Stands(ConnectPerson p) => p switch { { Blocked: true } => "removed", { Is: Connects.Given } => "connected", { Is: Connects.Waits } => "connecting", { Is: Connects.Failed } => "not connected yet", { Is: Connects.Leaving } => "being removed", _ => "no access" };
    private static string About(ConnectPerson p) => string.Join("\n\n", new[]
    {
        p.Account is { } a ? $"Plex username: {a}" : null, p.Why,
        p.Before ? "Already had access to your Plex. It isn't changed or removed from here. You can do that on the Plex server page." : null,
        p.Is == Connects.Leaving ? "Removed while VibeCast is open here." : null,
    }.OfType<string>());

    private IEnumerable<MenuItem> Theirs(ConnectPerson p) => p.Blocked
        ? [new("Allow again", () => Gives(c => c.LetHave(p.Person, p.Kind, true))) { Icon = MenuIcons.Check, Help = $"{p.Name} connects again by themselves, if their group can use it." }, new("Cancel", () => { }) { Icon = MenuIcons.Previous }]
        : Sure("Remove access", p.Before ? $"{p.Name} keeps the access you gave them in Plex yourself." : $"{p.Name} can no longer use your {(p.Kind == Connects.Plex ? "Plex" : "Reelhound")}, whatever their groups allow.", () => Gives(c => c.LetHave(p.Person, p.Kind, false)));

    /// <summary>What whoever is here gets from the owner.</summary>
    private IEnumerable<MenuItem> Mine()
    {
        if (Connecting is not { } c) yield break;
        foreach (var kind in Kinds.Where(k => c.Line(k) is not null))
            yield return new(c.Line(kind)?.Name ?? Connecting.NameOf(kind), () => { }) { Icon = kind == Connects.Plex ? MenuIcons.Film : MenuIcons.Update, Value = () => c.Short(kind), Help = c.Detail(kind), Sub = () => For(kind) };
    }

    private IEnumerable<MenuItem> For(string kind)
    {
        if (Connecting is not { } c || c.Line(kind) is not { } line) yield break;
        if (!c.Wants(kind)) yield return new("Connect", () => c.Answer([kind], true), Then.Leave) { Icon = MenuIcons.Check, Help = kind == Connects.Plex ? "You need a Plex account, a free one is enough. The owner sees your Plex username." : "You don't need a code." };
        else if (kind == Connects.Plex && c.Short(kind) == "Ready") yield return new($"Use {line.Name}", () => c.UsePlex(true), Then.Leave) { Icon = MenuIcons.Film, Help = "Shows this Plex server on the home page instead of yours." };
        else if (kind == Connects.Plex && c.CanGoBack) yield return new("Use your own Plex server", () => c.UsePlex(false), Then.Leave) { Icon = MenuIcons.Film };
        if (c.Wants(kind)) yield return new("Disconnect", () => c.GiveUp(kind)) { Icon = MenuIcons.Exit, Help = "You can connect again at any time." };
        yield return new("Cancel", () => { }) { Icon = MenuIcons.Previous };
    }

    private void NameGroup(ServerGroup? group)
    {
        var status = Ui.Label("Only admins see it.", 24, Theming.Dim, maxWidth: 1100);
        var busy = false;
        var pad = new WordPad("Name", "Save", Permissions.NameLength, true, async name =>
        {
            if (busy) return;
            busy = true;
            var wrong = await Tried(c => group is null ? c.AddGroup(name) : c.RenameGroup(group.Id, name));
            busy = false;
            if (wrong is not null) status.Text = wrong; else if (status.IsVisible) _shell.CloseScreen();
        });
        if (group is not null) pad.Set(group.Name);
        _shell.Open(new WriteScreen(group is null ? "New group" : "Group name", status, pad));
    }

    /// <summary>Changes something that only admins see. Says what is wrong, or null.</summary>
    private async Task<string?> Tried(Func<ServerClient, Task<ServerAdmin>> what)
    {
        if (_link.Client is not { } c) return "The server isn't responding.";
        try { _admin = await what(c); if (!_closed) { Fill(_list.Index); _shell.Together.Refresh(); } return null; }
        catch (ServerRefused e) { return e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { return "The server isn't responding. Check that it's on."; }
    }
    private async void Do(Func<ServerClient, Task<ServerAdmin>> what)
    {
        _problem = await Tried(what);
        if (_problem is not { } wrong || _closed) return;
        Explain();
        _shell.Together.Say("Server settings", wrong); // A menu may lie over the page.
    }

    private void Edit() => Edit(_shell);

    internal static void Edit(IShell shell, WearOn? at = null)
    {
        if (shell.Link.Me is not { } me) return;
        shell.Open(new ProfileScreen("Your profile", new(me.Name, me.Face, me.Colour) { Avatar = me.Avatar }, "Save", async p =>
        {
            var wrong = await shell.Link.Ask(c => c.Change(me.Id, p));
            if (wrong is null) shell.CloseScreen();
            return wrong;
        }, at: at));
    }

    /// <summary>Whom an invitation is for.</summary>
    private void Choose() { _into.Clear(); _shell.ShowMenu(null, () => new[] { Level.Member, Level.Guest, Level.Admin }.Where(l => l <= Levels.Most(_link.Me?.Level ?? Level.None))
        .Select(l => new MenuItem($"New {l.ToString().ToLowerInvariant()}", () => Invite(new(l))) { Icon = MenuIcons.Person, Help = About(l), Sub = l < Level.Admin && Own.Any() ? () => InviteInto(l) : null })
        .Append(new("Your other device", () => Invite(new(Level.None, true))) { Icon = MenuIcons.Screen, Help = "Connects with your profile and saves. Don't share this code." }), "Invite people"); }

    /// <summary>What a role allows. With groups that is up to the admins, so nothing is promised about it.</summary>
    private string About(Level l) => _admin?.Groups is null || l >= Level.Admin ? Levels.About(l) : $"Can do what the group {(l == Level.Guest ? "Guests" : "Members")} allows on this server.";
    private IEnumerable<ServerGroup> Own => _link.May.Manage ? _admin?.Groups?.Where(g => !g.Fixed) ?? [] : [];
    private readonly HashSet<string> _into = []; // The groups of the invitation that is being made.
    private IEnumerable<MenuItem> InviteInto(Level l)
    {
        List<MenuItem> all = [new("Create code", () => Invite(new(l) { Groups = [.. _into] })) { Icon = MenuIcons.Plus, Help = About(l) }, MenuItem.Heading("Also add them to")];
        all.AddRange(Own.Select(g => new MenuItem(g.Name, () => { if (!_into.Remove(g.Id)) _into.Add(g.Id); }, Then.Stay) { Icon = MenuIcons.People, On = () => _into.Contains(g.Id) }));
        return all;
    }

    private async void Invite(InviteAsk ask)
    {
        if (_link.Client is not { } c) return;
        _problem = null;
        try
        {
            (_made, _asked) = (await c.Invite(ask), DateTime.UtcNow);
            _tick.Start();
            _ = Look();
        }
        catch (ServerRefused e) { _problem = e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { _problem = "The server isn't responding. Check that it's on."; }
        Explain();
    }

    private void Manage(Invite i) => _shell.ShowMenu(null, () =>
    [
        new("Cancel invitation", async () =>
        {
            if (_link.Client is not { } c || i.Id is not { } id) return;
            try { (_invites, _asked) = (await c.TakeBack(id), DateTime.UtcNow); if (_made?.Id == id) _made = null; Fill(_list.Index); }
            catch (Exception e) when (ServerLink.IsNetwork(e)) { _problem = e is ServerRefused ? e.Message : "The server isn't responding. Check that it's on."; Explain(); }
        }) { Icon = MenuIcons.Trash, Help = "The code will no longer work." },
        new("Close", () => { }) { Icon = MenuIcons.Previous },
    ], For(i));

    private async void Do(Func<ServerClient, Task<ServerState>> what) { _problem = await _link.Ask(what); Explain(); }
    private void Set(ServerOptions o) => Do(c => c.Set(o));

    private string? _reach; // What the last check of the connection said.

    private async void Remote(bool on)
    {
        if (_link.Client is not { } c) return;
        _problem = null;
        try
        {
            _admin = await c.Remote(on);
            _reach = null;
            if (_closed) return;
            Fill(_list.Index);
            if (on) Check();
        }
        catch (ServerRefused e) { _problem = e.Message; Explain(); }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { _problem = "The server isn't responding. Check that it's on."; Explain(); }
    }

    private async void Check()
    {
        if (_link.Client is not { } c) return;
        _reach = "Checking the connection…";
        Fill(_list.Index);
        try { _reach = (await c.Reach()).Text; }
        catch (ServerRefused e) { _reach = e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { _reach = "The server isn't responding. Check that it's on."; }
        if (!_closed) Fill(_list.Index);
    }

    private void Rename()
    {
        if (_admin is not { } a) return;
        var status = Ui.Label("The name shown to everyone.", 24, Theming.Dim, maxWidth: 1100);
        var pad = new WordPad("Name", "Save", 40, true, async name =>
        {
            if (await _link.Ask(c => c.Set(a.Options with { Title = name })) is { } wrong) status.Text = wrong; else _shell.CloseScreen();
        });
        pad.Set(a.Options.Title);
        _shell.Open(new WriteScreen("Server name", status, pad));
    }

    private void WebName()
    {
        if (_admin?.WebName is not { } n) { AskWebName(null); return; }
        _shell.ShowMenu(null, () =>
        [
            new("Change name or token", () => AskWebName(n.Name)) { Icon = SettingsScreen.ServerIcon },
            new("Remove", async () => await Give(null)) { Icon = MenuIcons.Trash, Help = "Phones show a security warning again. The name stays yours on duckdns.org." },
            new("Cancel", () => { }) { Icon = MenuIcons.Previous },
        ], n.Name);
    }

    /// <summary>The name first and then the token, each on a page of its own.</summary>
    private void AskWebName(string? now)
    {
        var pad = new WordPad("yourname.duckdns.org", "Next", 80, false, name =>
        {
            var status = Ui.Label("Copy the token from the top of duckdns.org and paste it with Ctrl+V. It's stored only on your server. By choosing Save, you accept the terms of Let's Encrypt, which issues the certificate.", 24, Theming.Dim, maxWidth: 1100);
            var busy = false;
            var token = new WordPad("Token", "Save", 60, false, async t =>
            {
                if (busy) return;
                (busy, status.Text) = (true, "Checking…");
                var wrong = await Give(new(name, t));
                busy = false;
                if (wrong is not null) { status.Text = wrong; return; }
                if (!status.IsVisible) return; // Somebody went on already.
                _shell.CloseScreen();
                _shell.CloseScreen();
            }) { Keys = KeyField.Token };
            _shell.Open(new WriteScreen("DuckDNS token", status, token));
        }) { Keys = KeyField.Host, Quick = [".duckdns.org"] };
        if (now is not null) pad.Set(now);
        _shell.Open(new WriteScreen("DuckDNS name", Ui.Label("Sign in at duckdns.org on any device, type a name of your choice there and choose \"add domain\". Then enter the same name here.", 24, Theming.Dim, maxWidth: 1100), pad));
    }

    /// <summary>Says what is wrong. The token goes to the server and is kept nowhere here.</summary>
    private async Task<string?> Give(WebNameAsk? ask)
    {
        string? wrong = null;
        try
        {
            if (_link.Client is not { } c) return "The server isn't responding.";
            _admin = await c.WebName(ask);
            if (!_closed) { Fill(_list.Index); _ = Look(); }
        }
        catch (ServerRefused e) { wrong = e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { wrong = "The server isn't responding. Check that it's on."; }
        if (wrong is not null && ask is null && !_closed) { _problem = wrong; Explain(); }
        return wrong;
    }

    private bool Over(Person p) => _link.State?.May is null ? _link.Me is { Owner: true } : _link.Me is { } me && Levels.Over(me.Level, p.Level);

    private void Manage(Person p)
    {
        if (!Over(p) && !_shell.Together.There) return;
        _shell.ShowMenu(null, () => _shell.Together.ForPerson(p.Id).Concat(Over(p) ? Theirs(p) : []), p.Name);
    }

    private IEnumerable<MenuItem> Theirs(Person p)
    {
        if (p.Level != Level.None)
        {
            yield return MenuItem.Heading("Permissions");
            yield return new("Role", () => { }) { Icon = MenuIcons.People, Value = () => Show(p.Level), Help = About(p.Level), Sub = () => Levels.Given.Where(l => l <= Levels.Most(_link.Me?.Level ?? Level.None))
                .Select(l => new MenuItem(l.ToString(), () => Do(c => c.SetLevel(p.Id, l))) { Radio = true, On = () => p.Level == l, Help = About(l) }) };
            List<string> In() => _link.People.FirstOrDefault(o => o.Id == p.Id)?.Groups ?? [];
            if (p.Level < Level.Admin && Own.Any()) yield return new("Groups", () => { }) { Icon = MenuIcons.People, Value = () => Own.Where(g => In().Contains(g.Id)).Select(g => g.Name).ToList() is { Count: > 0 } names ? TitleMenus.Short(string.Join(", ", names)) : "None", Help = "Groups give people more permissions than their role.",
                Sub = () => Own.Select(g => new MenuItem(g.Name, () => Do(c => c.SetGroups(p.Id, In().Contains(g.Id) ? [.. In().Where(i => i != g.Id)] : [.. In(), g.Id])), Then.Stay) { Icon = MenuIcons.People, On = () => In().Contains(g.Id) }) };
            if (p.Logins is { } with && _admin?.Logins is { Count: > 0 }) yield return new("Sign-in", () => { }, Then.Stay) { Icon = MenuIcons.Leave, Value = () => with.Count > 0 ? string.Join(", ", with.Select(Logins.NameOf)) : "Not signed in", Help = "The accounts this person signs in with. The server doesn't know the name or email of any account." };
            var devices = _admin?.Devices.Where(d => d.People.Contains(p.Id)).ToList() ?? [];
            if (devices.Count > 0) yield return new("Their devices", () => { }) { Icon = MenuIcons.Screen, Value = () => $"{devices.Count}", Help = "Disconnect devices that are no longer used.", Sub = () => devices.Select(Theirs) };
        }
        yield return new($"Remove {p.Name}", () => { }) { Icon = MenuIcons.Trash, Help = "Removes them from the server immediately.", Sub = () => Sure($"Remove {p.Name}", "Removes them and any devices only they use from the server. They need a new code to reconnect.", c => c.Remove(p.Id)) };
    }

    private MenuItem Theirs(ServerDevice d) => new(d.Name, () => { })
    {
        Icon = MenuIcons.Screen, Value = () => d.Online ? "Online" : "Offline",
        Sub = () => Sure($"Disconnect {d.Name}", "It needs a new code to reconnect. Its profiles stay on the server.", c => c.Disconnect(d.Id)),
    };

    private IEnumerable<MenuItem> Sure(string what, string help, Func<ServerClient, Task<ServerState>> how) => Sure(what, help, () => Do(how));
    private IEnumerable<MenuItem> Sure(string what, string help, Func<ServerClient, Task<ServerAdmin>> how) => Sure(what, help, () => Do(how));
    private static IEnumerable<MenuItem> Sure(string what, string help, Action how) =>
    [
        new(what, how) { Icon = MenuIcons.Trash, Help = help },
        new("Cancel", () => { }) { Icon = MenuIcons.Previous },
    ];

    private void Leave() => _shell.ShowMenu(null, () =>
    [
        new("Disconnect", async () => { _problem = await _link.Leave(); if (!_closed) Explain(); }) { Icon = MenuIcons.Exit, Help = "To reconnect, you need a new code from someone else on the server." },
        new("Cancel", () => { }) { Icon = MenuIcons.Check },
    ], _link.Title);

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        var who = _ofItem.GetValueOrDefault(item);
        var invite = _openItem.GetValueOrDefault(item) ?? (item.Icon == MenuIcons.Plus ? _made : null);
        var code = invite is null ? null : Code(invite);
        // This comes again with all that anybody on the server does, and each second while an invitation is open. The character goes on meanwhile.
        var face = who is null ? null : $"{who.Id} {who.Avatar} {who.Face} {who.Colour}";
        if (face is null || face != _face) _picture.Child = who is not null ? Faces.Of(who, 120)
            : new LookBorder { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Theming.Tint, Child = Centred(MenuIcons.Draw(item.Icon ?? SettingsScreen.ServerIcon, 38, Theming.Accent)) };
        _face = face;
        _title.Text = invite is null ? item.Label : For(invite);
        _code.Text = code ?? "";
        _code.FontSize = code?.Length > 10 ? 46 : 84;
        _code.Visibility = code is null ? Visibility.Collapsed : Visibility.Visible;
        _help.Text = _problem ?? (invite is not null ? Explained(invite)
            : who is null || who.Id == _link.Me?.Id ? item.Help ?? "" : Together.StatusOf(who) + "." + (who.Owner ? " Owns this server." : "") + (_shell.Together.There ? InHand.Say(Over(who) ? " Press OK for everything you can do together, and to change their role." : " Press OK for everything you can do together.") : Over(who) ? InHand.Say(" Press OK to manage them.") : ""));
    }

    private string Explained(Invite i)
    {
        var left = $"Works once. Expires in {Ui.Time((long)Math.Max(0, Left(i).TotalMilliseconds))}.";
        var how = i.Code.Length == ServerInvite.Length ? "On the other VibeCast: Settings > VibeCast > Server > Connect to a server > Enter invitation code." : "On the other VibeCast: Settings > VibeCast > Server > Connect to a server, then enter this code.";
        var whom = i.For is not null ? "It connects with your profile, so don't share this code." : i.Level == Level.None ? "" : $"For a new {i.Level.ToString().ToLowerInvariant()}. {About(i.Level)}";
        return $"{whom}\n\n{how} {left}".Trim();
    }

    private static FrameworkElement Centred(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

    public override void OnShown() { _list.Arrive(-40, 40); Fill(_list.Index); _ = Look(); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _closed = true; _tick.Stop(); _link.Changed -= OnChanged; if (Connecting is { } connecting) connecting.Changed -= Refill; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);
}
