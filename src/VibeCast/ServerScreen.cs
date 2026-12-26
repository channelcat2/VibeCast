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
        Fill(1);
    }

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
            if (_closed || turn != _turn) return;
            (_invites, _asked, _admin) = (invites, asked, admin);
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
        if (_link.Me is { } me)
        {
            var you = new MenuItem(me.Name, Edit, Then.Open) { Icon = MenuIcons.Person, Value = () => me.Level == Level.None ? "You" : $"You, {Show(me.Level).ToLowerInvariant()}", Help = "Change your name, character, clothes and colour. Everyone on the server sees the change." };
            _ofItem[you] = me;
            yield return you;
        }
        if (_link.Me is null || _link.May.AddPerson || _link.State?.Mine?.Count > 1) yield return new(_link.Me is null ? "Choose profile" : "Switch profile", () => { if (_link.Me is not null && _shell is MainWindow { Settings.Viewers.Count: > 1 } w) w.AskWho(); else _shell.Open(new JoinScreen(_shell)); }, Then.Open) { Icon = MenuIcons.Leave, Help = "Switch to another profile on this VibeCast, or create a new one." };
        // This one is left under "Disconnect".
        if (_link.Me is { } my && _admin?.Devices.Where(d => d.People.Contains(my.Id) && d.Id != _link.State?.Device).ToList() is { Count: > 0 } mine)
            yield return new("Your other devices", () => _shell.ShowMenu(null, () => mine.Select(Theirs), "Your other devices"), Then.Open) { Icon = MenuIcons.Screen, Value = () => $"{mine.Count}", Help = "Other devices connected with your profile. Disconnect any you no longer use." };
        if (_link.State?.May is null) yield return new("Invite people", () => Invite(new(Level.Member)), Then.Stay) { Icon = MenuIcons.Plus, Help = "Creates a code to connect another VibeCast to this server. Each code works once." };
        else if (_link.May.Invite) yield return new("Invite people", Choose, Then.Stay) { Icon = MenuIcons.Plus, Help = "Creates a code to connect another VibeCast. You choose who it's for and their permissions. Each code works once." };
        else if (_link.Me is not null) yield return new("Connect another device", () => Invite(new(Level.None, true)), Then.Stay) { Icon = MenuIcons.Plus, Help = "Creates a code to connect another of your devices with your profile and saves. The code works once." };
        if (_invites.Count > 0) yield return MenuItem.Heading("Pending invitations");
        foreach (var i in _invites)
        {
            var item = new MenuItem(For(i), () => Manage(i), Then.Open) { Icon = MenuIcons.Mail, Value = () => $"{Ui.Time((long)Math.Max(0, Left(i).TotalMilliseconds))} left" };
            _openItem[item] = i;
            yield return item;
        }
        var others = _link.State?.People.Where(p => p.Id != _link.Me?.Id).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList() ?? [];
        if (others.Count > 0) yield return MenuItem.Heading("People");
        foreach (var p in others)
        {
            var item = new MenuItem(p.Name, () => Manage(p), Then.Open) { Icon = MenuIcons.Person, Value = () => (p.Level == Level.None ? "" : Show(p.Level) + ", ") + (p.Online ? "online" : "offline") };
            _ofItem[item] = p;
            yield return item;
        }
        if (_admin is { } admin && _link.May.Manage)
        {
            var o = admin.Options;
            yield return MenuItem.Heading("Server settings");
            yield return new("Name", Rename, Then.Open) { Icon = SettingsScreen.ServerIcon, Value = () => o.Title, Help = "The name shown to everyone." };
            yield return new("Members can invite people", () => Set(o with { MembersInvite = !o.MembersInvite }), Then.Stay) { Icon = MenuIcons.People, On = () => o.MembersInvite, Help = "When on, members can invite new members and guests. When off, only admins can." };
            yield return new("Members can add games", () => Set(o with { MembersAddGames = !o.MembersAddGames }), Then.Stay) { Icon = MenuIcons.Pad, On = () => o.MembersAddGames, Help = "When on, members can copy their own retro games to the server. When off, only admins can." };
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
    private void Choose() => _shell.ShowMenu(null, () => new[] { Level.Member, Level.Guest, Level.Admin }.Where(l => l <= Levels.Most(_link.Me?.Level ?? Level.None))
        .Select(l => new MenuItem($"New {l.ToString().ToLowerInvariant()}", () => Invite(new(l))) { Icon = MenuIcons.Person, Help = Levels.About(l) })
        .Append(new("Your other device", () => Invite(new(Level.None, true))) { Icon = MenuIcons.Screen, Help = "Connects with your profile and saves. Don't share this code." }), "Invite people");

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
            yield return new("Role", () => { }) { Icon = MenuIcons.People, Value = () => Show(p.Level), Help = Levels.About(p.Level), Sub = () => Levels.Given.Where(l => l <= Levels.Most(_link.Me?.Level ?? Level.None))
                .Select(l => new MenuItem(l.ToString(), () => Do(c => c.SetLevel(p.Id, l))) { Radio = true, On = () => p.Level == l, Help = Levels.About(l) }) };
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

    private IEnumerable<MenuItem> Sure(string what, string help, Func<ServerClient, Task<ServerState>> how) =>
    [
        new(what, () => Do(how)) { Icon = MenuIcons.Trash, Help = help },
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
            : who is null || who.Id == _link.Me?.Id ? item.Help ?? "" : (who.Online ? who.Doing ?? "Online." : "Offline.") + (who.Owner ? " Owns this server." : "") + (_shell.Together.There ? InHand.Say(Over(who) ? " Press OK to watch together, send a message or change their role." : " Press OK to watch together or send a message.") : Over(who) ? InHand.Say(" Press OK to manage them.") : ""));
    }

    private string Explained(Invite i)
    {
        var left = $"Works once. Expires in {Ui.Time((long)Math.Max(0, Left(i).TotalMilliseconds))}.";
        var how = i.Code.Length == ServerInvite.Length ? "On the other VibeCast: Settings > VibeCast > Server > Connect to a server > Enter invitation code." : "On the other VibeCast: Settings > VibeCast > Server > Connect to a server, then enter this code.";
        var whom = i.For is not null ? "It connects with your profile, so don't share this code." : i.Level == Level.None ? "" : $"For a new {i.Level.ToString().ToLowerInvariant()}. {Levels.About(i.Level)}";
        return $"{whom}\n\n{how} {left}".Trim();
    }

    private static FrameworkElement Centred(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

    public override void OnShown() { _list.Arrive(-40, 40); Fill(_list.Index); _ = Look(); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _closed = true; _tick.Stop(); _link.Changed -= OnChanged; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);
}
