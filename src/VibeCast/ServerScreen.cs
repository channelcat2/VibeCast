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
    private readonly Border _picture = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = Ui.Label("", 32, bold: true), _help = Ui.Label("", 22, Ui.Dim), _code = Ui.Label("", 84, Ui.Accent, true);
    private readonly Border _detail = new() { CornerRadius = new CornerRadius(26), Background = Ui.Panel, Padding = new Thickness(34, 32, 34, 34), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Dictionary<MenuItem, Person> _ofItem = new(ReferenceEqualityComparer.Instance);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<MenuItem, Invite> _openItem = new(ReferenceEqualityComparer.Instance);
    private List<Invite> _invites = [];
    private ServerAdmin? _admin;
    private Invite? _made; // Shown beside "Invite somebody" until its time is over.
    private string? _problem;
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
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { }
    }

    private TimeSpan Left(Invite i) => _asked.AddSeconds(i.Seconds) - DateTime.UtcNow;
    private static string Code(Invite i) => i.Code.Length == ServerInvite.Length ? ServerInvite.Show(i.Code) : $"{i.Code[..3]} {i.Code[3..]}";
    private static string Show(Level l) => l switch { Level.None => "", _ => l.ToString() };
    private string For(Invite i) => i.For is { } id ? id == _link.Me?.Id ? "Another VibeCast of yours" : $"Another VibeCast of {Called(id)}" : $"New {i.Level.ToString().ToLowerInvariant()}";
    private string Called(string id) => _link.People.FirstOrDefault(p => p.Id == id)?.Name ?? "somebody";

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
                Help = (_link.Lost is { } lost ? lost + "\n\n" : "") + "A VibeCast server runs on a NAS or another PC at home that is always on. Everybody who connects to it has a name and an icon there, and sees who else is on.\n\nIt is found by itself, so all you may need is a code.",
            };
            yield break;
        }
        yield return MenuItem.Heading(_link.Title + (_link.Online ? "" : " (not answering)"));
        if (_link.Me is { } me)
        {
            var you = new MenuItem(me.Name, Edit, Then.Open) { Icon = MenuIcons.Person, Value = () => me.Level == Level.None ? "You" : $"You, {Show(me.Level).ToLowerInvariant()}", Help = "Change your name, icon and colour. Everybody on the server sees it at once." };
            _ofItem[you] = me;
            yield return you;
        }
        if (_link.Me is null || _link.May.AddPerson || _link.State?.Mine?.Count > 1) yield return new(_link.Me is null ? "Say who you are" : "Change who this is", () => _shell.Open(new JoinScreen(_shell)), Then.Open) { Icon = MenuIcons.Leave, Help = "Changes who uses this VibeCast: somebody else who uses it, or somebody new." };
        // This one is left under "Disconnect".
        if (_link.Me is { } my && _admin?.Devices.Where(d => d.People.Contains(my.Id) && d.Id != _link.State?.Device).ToList() is { Count: > 0 } mine)
            yield return new("Your other VibeCasts", () => _shell.ShowMenu(null, () => mine.Select(Theirs), "Your other VibeCasts"), Then.Open) { Icon = MenuIcons.Screen, Value = () => $"{mine.Count}", Help = "Where you are connected too. Disconnect one that is lost or sold." };
        if (_link.State?.May is null) yield return new("Invite somebody", () => Invite(new(Level.Member)), Then.Stay) { Icon = MenuIcons.Plus, Help = "Shows a code that lets another VibeCast connect to this server. Each works once." };
        else if (_link.May.Invite) yield return new("Invite somebody", Choose, Then.Stay) { Icon = MenuIcons.Plus, Help = "Makes a code that lets another VibeCast connect. You choose whom it is for and what they may do. Each works once." };
        else if (_link.Me is not null) yield return new("Connect your other VibeCast", () => Invite(new(Level.None, true)), Then.Stay) { Icon = MenuIcons.Plus, Help = "Makes a code that lets another VibeCast of yours connect, with your name and saves. It works once." };
        if (_invites.Count > 0) yield return MenuItem.Heading("Open invitations");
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
            var item = new MenuItem(p.Name, () => Manage(p), Then.Open) { Icon = MenuIcons.Person, Value = () => (p.Level == Level.None ? "" : Show(p.Level) + ", ") + (p.Online ? "here now" : "away") };
            _ofItem[item] = p;
            yield return item;
        }
        if (_admin is { } admin && _link.May.Manage)
        {
            var o = admin.Options;
            yield return MenuItem.Heading("The server");
            yield return new("Name", Rename, Then.Open) { Icon = SettingsScreen.ServerIcon, Value = () => o.Title, Help = "What everybody sees it as." };
            yield return new("Members may invite", () => Set(o with { MembersInvite = !o.MembersInvite }), Then.Stay) { Icon = MenuIcons.People, On = () => o.MembersInvite, Help = "On, members invite new members and guests too. Off, only admins do." };
            yield return new("Members may add games", () => Set(o with { MembersAddGames = !o.MembersAddGames }), Then.Stay) { Icon = MenuIcons.Pad, On = () => o.MembersAddGames, Help = "On, members copy retro games of their own to the server. Off, only admins do." };
            yield return new("About the server", () => { }, Then.Stay)
            {
                Icon = MenuIcons.About, Value = () => admin.Version,
                Help = $"It has {(admin.Games == 1 ? "1 game file" : $"{admin.Games:N0} game files")}, {admin.GamesSize / 1e9:0.0} GB, and lets in {(admin.Devices.Count == 1 ? "1 VibeCast" : $"{admin.Devices.Count} VibeCasts")}. New versions come by themselves, when no party is on.",
            };
        }
        yield return MenuItem.Heading("This VibeCast");
        yield return new("Disconnect", Leave, Then.Open) { Icon = MenuIcons.Exit, Help = "This VibeCast leaves the server. Your profile stays there, for when you come back." };
    }

    private void Edit() => Edit(_shell);

    internal static void Edit(IShell shell)
    {
        if (shell.Link.Me is not { } me) return;
        shell.Open(new ProfileScreen("Your profile", new(me.Name, me.Face, me.Colour), "Save", async p =>
        {
            var wrong = await shell.Link.Ask(c => c.Change(me.Id, p));
            if (wrong is null) shell.CloseScreen();
            return wrong;
        }));
    }

    /// <summary>Whom an invitation is for.</summary>
    private void Choose() => _shell.ShowMenu(null, () => new[] { Level.Member, Level.Guest, Level.Admin }.Where(l => l <= Levels.Most(_link.Me?.Level ?? Level.None))
        .Select(l => new MenuItem($"New {l.ToString().ToLowerInvariant()}", () => Invite(new(l))) { Icon = MenuIcons.Person, Help = Levels.About(l) })
        .Append(new("Another VibeCast of yours", () => Invite(new(Level.None, true))) { Icon = MenuIcons.Screen, Help = "It connects as you, with your name and saves. Keep this code to yourself." }), "Invite somebody");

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
        catch (Exception e) when (ServerLink.IsNetwork(e)) { _problem = "The server does not answer. Check that it is on."; }
        Explain();
    }

    private void Manage(Invite i) => _shell.ShowMenu(null, () =>
    [
        new("Take it back", async () =>
        {
            if (_link.Client is not { } c || i.Id is not { } id) return;
            try { (_invites, _asked) = (await c.TakeBack(id), DateTime.UtcNow); if (_made?.Id == id) _made = null; Fill(_list.Index); }
            catch (Exception e) when (ServerLink.IsNetwork(e)) { _problem = e is ServerRefused ? e.Message : "The server does not answer. Check that it is on."; Explain(); }
        }) { Icon = MenuIcons.Trash, Help = "The code lets nobody in any more." },
        new("Leave it", () => { }) { Icon = MenuIcons.Previous },
    ], For(i));

    private async void Do(Func<ServerClient, Task<ServerState>> what) { _problem = await _link.Ask(what); Explain(); }
    private void Set(ServerOptions o) => Do(c => c.Set(o));

    private void Rename()
    {
        if (_admin is not { } a) return;
        var status = Ui.Label("What everybody sees the server as.", 24, Ui.Dim, maxWidth: 1100);
        var pad = new WordPad("Name", "Save", 40, true, async name =>
        {
            if (await _link.Ask(c => c.Set(a.Options with { Title = name })) is { } wrong) status.Text = wrong; else _shell.CloseScreen();
        });
        pad.Set(a.Options.Title);
        _shell.Open(new WriteScreen("Name of the server", status, pad));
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
            yield return MenuItem.Heading("On the server");
            yield return new("What they may do", () => { }) { Icon = MenuIcons.People, Value = () => Show(p.Level), Help = Levels.About(p.Level), Sub = () => Levels.Given.Where(l => l <= Levels.Most(_link.Me?.Level ?? Level.None))
                .Select(l => new MenuItem(l.ToString(), () => Do(c => c.SetLevel(p.Id, l))) { Radio = true, On = () => p.Level == l, Help = Levels.About(l) }) };
            var devices = _admin?.Devices.Where(d => d.People.Contains(p.Id)).ToList() ?? [];
            if (devices.Count > 0) yield return new("Their VibeCasts", () => { }) { Icon = MenuIcons.Screen, Value = () => $"{devices.Count}", Help = "For one that is lost or sold.", Sub = () => devices.Select(Theirs) };
        }
        yield return new($"Remove {p.Name}", () => { }) { Icon = MenuIcons.Trash, Help = "Takes them off the server at once.", Sub = () => Sure($"Remove {p.Name}", "Takes them off the server, with every VibeCast that only they use. They need a new code to come back.", c => c.Remove(p.Id)) };
    }

    private MenuItem Theirs(ServerDevice d) => new(d.Name, () => { })
    {
        Icon = MenuIcons.Screen, Value = () => d.Online ? "Here now" : "Away",
        Sub = () => Sure($"Disconnect {d.Name}", "It needs a new code to come back. Whoever uses it stays on the server.", c => c.Disconnect(d.Id)),
    };

    private IEnumerable<MenuItem> Sure(string what, string help, Func<ServerClient, Task<ServerState>> how) =>
    [
        new(what, () => Do(how)) { Icon = MenuIcons.Trash, Help = help },
        new("Leave it", () => { }) { Icon = MenuIcons.Previous },
    ];

    private void Leave() => _shell.ShowMenu(null, () =>
    [
        new("Disconnect", async () => { _problem = await _link.Leave(); if (!_closed) Explain(); }) { Icon = MenuIcons.Exit, Help = "You need a code to connect again, which somebody else on the server can show." },
        new("Stay connected", () => { }) { Icon = MenuIcons.Check },
    ], _link.Title);

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        var who = _ofItem.GetValueOrDefault(item);
        var invite = _openItem.GetValueOrDefault(item) ?? (item.Icon == MenuIcons.Plus ? _made : null);
        var code = invite is null ? null : Code(invite);
        _picture.Child = who is not null ? Faces.Draw(who.Face, who.Colour, 120, who.Name)
            : new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = OptionsPage.Tint, Child = Centred(MenuIcons.Draw(item.Icon ?? SettingsScreen.ServerIcon, 38, Ui.Accent)) };
        _title.Text = invite is null ? item.Label : For(invite);
        _code.Text = code ?? "";
        _code.FontSize = code?.Length > 10 ? 46 : 84;
        _code.Visibility = code is null ? Visibility.Collapsed : Visibility.Visible;
        _help.Text = _problem ?? (invite is not null ? Explained(invite)
            : who is null || who.Id == _link.Me?.Id ? item.Help ?? "" : (who.Online ? who.Doing ?? "Here now." : "Not here at the moment.") + (who.Owner ? " Owns this server." : "") + (_shell.Together.There ? InHand.Say(Over(who) ? " Press OK to watch together, write to them or change what they may do." : " Press OK to watch together or write to them.") : Over(who) ? InHand.Say(" Press OK to manage them.") : ""));
    }

    private string Explained(Invite i)
    {
        var left = $"It works once, for {Ui.Time((long)Math.Max(0, Left(i).TotalMilliseconds))} more.";
        var how = i.Code.Length == ServerInvite.Length ? "On the other VibeCast: Settings > VibeCast > Server > Connect to a server > Enter an invitation." : "On the other VibeCast: Settings > VibeCast > Server > Connect to a server, then this code.";
        var whom = i.For is not null ? "It connects as you, so keep this code to yourself." : i.Level == Level.None ? "" : $"For a new {i.Level.ToString().ToLowerInvariant()}. {Levels.About(i.Level)}";
        return $"{whom}\n\n{how} {left}".Trim();
    }

    private static FrameworkElement Centred(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

    public override void OnShown() { _list.Arrive(-40, 40); Fill(_list.Index); _ = Look(); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _closed = true; _tick.Stop(); _link.Changed -= OnChanged; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);
}
