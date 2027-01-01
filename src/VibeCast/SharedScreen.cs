using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What the owner of the server shares of their Plex and plugins: for them, with who has it, and for everybody else what of it they use. See <see cref="Connecting"/>.
/// </summary>
internal sealed class SharedScreen : Screen
{
    private readonly MainWindow _window;
    private readonly ServerLink _link;
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly LookBorder _picture = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = Ui.Label("", 32, bold: true), _help = Ui.Label("", 22, Theming.Dim);
    private readonly LookBorder _detail = new() { CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 32, 34, 34), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private ServerAdmin? _admin;
    private bool _closed;
    private int _turn;

    public SharedScreen(MainWindow window)
    {
        (_window, _link) = (window, window.Link);
        _detail.Child = Ui.Stack(_picture, _title.Margin(0, 20, 0, 0), _help.Margin(0, 10, 0, 0));
        Background = Theming.Ground;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        Children.Add(Ui.Label("Sharing", 50, bold: true).Margin(SettingsScreen.Side, 54, SettingsScreen.Side, 10));
        var page = new Grid { Margin = new Thickness(SettingsScreen.Side, 0, 0, 0) };
        page.Children.Add(_list);
        page.Children.Add(_detail);
        SetRow(page, 1);
        Children.Add(page);
        page.SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Highlighted += _ => Explain();
        _list.Pointed += () => { if (!_list.Active) window.FocusContent(); };
        _list.Chosen += item => item.Do();
        _link.Changed += Look;
        window.Connecting.Changed += Refill;
        Fill(1);
        if (window.Connecting.Shares) _ = LoadShelves();
#if DEBUG
        Dev.Lines = _list;
#endif
    }

    private async void Look()
    {
        var turn = ++_turn;
        if (_window.Connecting.Shares)
        {
            ConnectAdmin? connects = null;
            ServerAdmin? admin = null;
            if (await Tried(async c => { connects = await c.Connected(); admin = await c.Admin(); }) is null && turn == _turn) (_connects, _admin) = (connects, admin);
        }
        if (turn == _turn) Refill();
    }

    private void Refill() { if (_closed) return; Fill(_list.Index); _window.Together.Refresh(); }
    private void Fill(int index) { _list.Fill((_window.Connecting.Shares ? Shared() : Mine()).ToList(), index); Explain(); }

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        var icon = MenuIcons.Draw(item.Icon ?? MenuIcons.Film, 38, Theming.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        _picture.Child = new LookBorder { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Theming.Tint, Child = icon };
        (_title.Text, _help.Text) = (item.Label, item.Help ?? "");
    }

    private void Menu(string title, Func<IEnumerable<MenuItem>> items) => _window.ShowMenu(null, items, title);

    public override void OnShown() { _list.Arrive(-40, 40); Look(); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _closed = true; _link.Changed -= Look; _window.Connecting.Changed -= Refill; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);

    private ConnectAdmin? _connects;
    private (PlexResource Server, string? Account, List<PlexShelf> Shelves, HashSet<string> Known)? _plex;
    private string? _noPlex; // Why it can't be shared from here.

    /// <summary>What there is to share, from the account that is signed in to Plex here.</summary>
    private async Task LoadShelves()
    {
        if (_plex is not null) return;
        var w = _window;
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
        Refill();
    }

    private async void Gives(Func<ServerClient, Task<ConnectAdmin>> what)
    {
        var wrong = await Tried(async c => _connects = await what(c));
        Refill();
        if (wrong is not null) _window.Together.Say("Sharing", wrong);
    }

    /// <summary>Says what went wrong, or null.</summary>
    private async Task<string?> Tried(Func<ServerClient, Task> what)
    {
        if (_link.Client is not { } c) return "The server isn't responding.";
        try { await what(c); return null; }
        catch (ServerRefused e) { return e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { return "The server isn't responding. Check that it's on."; }
    }

    private async void SharePlex()
    {
        if (_connects?.Plex is { On: true } on) { Gives(c => c.SharePlex(on with { On = false })); return; }
        await LoadShelves();
        if (_plex is not { } p) { _window.Together.Say("Can't share Plex", _noPlex ?? "Try again in a moment."); return; }
        if (p.Account is not { Length: > 0 } account) { _window.Together.Say("Can't share Plex", "Your Plex account has no username. Choose one at plex.tv first."); return; }
        // What was chosen before, as far as it is still there. Personal videos are only shared when the owner turns them on.
        var before = _connects?.Plex is { } b && b.Key == p.Server.ClientIdentifier ? p.Shelves.Where(l => b.Libraries.Contains(l.Id)).Select(l => l.Id).ToList() : [];
        Gives(c => c.SharePlex(new(true, p.Server.ClientIdentifier, p.Server.Name, account, before.Count > 0 ? before : [.. p.Shelves.Where(l => p.Known.Contains(l.Title)).Select(l => l.Id)])));
    }

    private void ShareShelf(long id)
    {
        if (_connects?.Plex is not { } o) return;
        List<long> now = o.Libraries.Contains(id) ? [.. o.Libraries.Where(l => l != id)] : [.. o.Libraries, id];
        if (now.Count == 0) { _window.Together.Say("Share at least one library", "To share none, turn off Share Plex."); return; }
        Gives(c => c.SharePlex(o with { Libraries = now }));
    }

    private async void ShareAccess(string kind)
    {
        if (_connects is not { } now) return;
        if (Shares(kind) && now.Offers.Find(o => o.Kind == kind) is { } was) { Gives(c => c.ShareAccess(kind, was.Share with { On = false })); return; }
        if (_window.Connecting.Access(kind) is not { Offer: var offer } access) return;
        string? wrong;
        try { wrong = await access.WhyNotAsync(); }
        catch (Exception e) { InputLog.Note($"Sharing: {kind} failed: {e.GetType().Name}"); wrong = $"{_window.Connecting.PluginName(kind)} isn't responding."; } // The plugin's own, which can be any.
        if (wrong is not null) { _window.Together.Say($"Can't share {offer.Name}", wrong); return; }
        Gives(c => c.ShareAccess(kind, new(true, offer.Name, offer.Help, offer.Ask)));
    }

    private IEnumerable<MenuItem> Shared()
    {
        if (_connects is not { } now) yield break;
        yield return MenuItem.Heading("Plex");
        var on = now.Plex is { On: true };
        yield return new("Share Plex", SharePlex, Then.Stay) { Icon = MenuIcons.Film, On = () => _connects?.Plex is { On: true }, Help = "When on, people in the groups you choose can connect to your Plex server. Each gets their own invitation to their own Plex account, without downloads, and you see their Plex username. Your sign-in is never shared.\n\nWhen you turn this off, everyone loses the access they got here." + (_noPlex is { } no ? "\n\n" + no : "") };
        if (on)
        {
            yield return new("Libraries", () => Menu("Libraries", Shelves), Then.Open) { Icon = MenuIcons.Folder, Value = () => _connects?.Plex?.Libraries.Count is 1 ? "1 library" : $"{_connects?.Plex?.Libraries.Count} libraries", Help = $"Choose what people see of {now.Plex!.Name}." };
            yield return Who(Permissions.Plex, "Who can use Plex");
        }
        // What plugins here offer, and what was shared with one that is gone, which can still be turned off.
        foreach (var kind in _window.Connecting.Offers.Union(now.Offers.Where(o => Connects.Plugins && o.Share.On).Select(o => o.Kind)).ToList())
        {
            var name = NameOf(kind);
            yield return MenuItem.Heading(name);
            yield return new($"Share {name}", () => ShareAccess(kind), Then.Stay) { Icon = MenuIcons.Plugin, On = () => Shares(kind), Help = $"{_window.Connecting.Access(kind)?.Offer.Help ?? $"The {_window.Connecting.PluginName(kind)} plugin isn't on here, so nobody new gets access."}\n\nWhen on, people in the groups you choose can connect to it, each device with its own access. When you turn this off, everyone loses the access they got here." };
            if (Shares(kind)) yield return Who(Connects.Permission(kind), $"Who can use {name}");
        }
        var people = now.People.Where(p => Connects.Plugins || p.Kind == Connects.Plex).ToList();
        if (people.Count > 0) yield return MenuItem.Heading("People");
        foreach (var p in people.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(p => p.Kind))
            yield return new(p.Name, () => Menu($"{p.Name}: {NameOf(p.Kind)}", () => Theirs(p)), Then.Open) { Icon = MenuIcons.Person, Value = () => $"{NameOf(p.Kind)}: {Stands(p)}", Help = About(p) };
        if (on || Connects.Plugins && now.Offers.Exists(o => o.Share.On)) yield return new("How it works", () => { }, Then.Stay) { Icon = MenuIcons.About, Help = $"Access is given and removed while VibeCast is open here{(on ? ", signed in to your Plex" : "")}{(Connects.Plugins && now.Offers.Exists(o => o.Share.On) ? ", with the plugins you share connected" : "")}. If it's closed, this happens the next time you open it.\n\nAdmins can use everything you share. They can also invite people and change who is in a group, so they decide with you who gets access." };
        // The owner can use on this PC what is connected on another one of theirs.
        if (!Kinds.Any(k => _window.Connecting.Access(k) is not { Own: true })) yield break;
        yield return MenuItem.Heading("On this VibeCast");
        foreach (var item in Mine()) yield return item;
    }

    private IEnumerable<MenuItem> Shelves() => _plex is { } p && p.Server.ClientIdentifier == _connects?.Plex?.Key
        ? p.Shelves.Select(l => new MenuItem(l.Title, () => ShareShelf(l.Id), Then.Stay) { Icon = MenuIcons.Film, On = () => _connects?.Plex?.Libraries.Contains(l.Id) == true, Help = p.Known.Contains(l.Title) ? null : "Personal videos." })
        : [new("Not available", () => { }, Then.Stay) { Icon = MenuIcons.About, Help = _noPlex ?? "This Plex server isn't the one in use here." }];

    private MenuItem Who(string permission, string label) => new(label, () => Menu(label, () => Groups(permission)), Then.Open)
    {
        Icon = MenuIcons.People, Help = "Choose the groups. Admins always can.",
        Value = () => _admin?.Groups?.Where(g => g.May.Contains(permission)).Select(g => g.Name).ToList() is { Count: > 0 } names ? TitleMenus.Short(string.Join(", ", names)) : "Admins only",
    };
    private IEnumerable<MenuItem> Groups(string permission) => (_admin?.Groups ?? []).Select(g => new MenuItem(g.Name, () => Allow(g.Id, permission), Then.Stay)
        { Icon = MenuIcons.People, On = () => May(g.Id, permission), Help = g.Id switch { Permissions.Guests => "Everyone with the role Guest, but nobody who joins a party with a phone.", Permissions.Members => "Everyone with the role Member.", _ => "People in this group." } });
    private bool May(string group, string permission) => _admin?.Groups?.Find(g => g.Id == group)?.May.Contains(permission) == true;
    private async void Allow(string group, string permission)
    {
        if (await Tried(async c => _admin = await c.Allow(group, permission, !May(group, permission))) is { } wrong) _window.Together.Say("Sharing", wrong);
        Look();
    }

    private static string Stands(ConnectPerson p) => p switch { { Blocked: true } => "removed", { Is: Connects.Given } => "connected", { Is: Connects.Waits } => "connecting", { Is: Connects.Failed } => "not connected yet", { Is: Connects.Leaving } => "being removed", _ => "no access" };
    private static string About(ConnectPerson p) => string.Join("\n\n", new[]
    {
        p.Account is { } a ? $"Plex username: {a}" : null, p.Why,
        p.Before ? "Already had access to your Plex. It isn't changed or removed from here. You can do that on the Plex server page." : null,
        p.Is == Connects.Leaving ? "Removed while VibeCast is open here." : null,
    }.OfType<string>());

    private bool Shares(string kind) => _connects?.Offers.Exists(o => o.Kind == kind && o.Share.On) == true;
    private string NameOf(string kind) => kind == Connects.Plex ? "Plex" : _connects?.Offers.Find(o => o.Kind == kind)?.Share.Name ?? _window.Connecting.NameOf(kind);
    private IEnumerable<string> Kinds => _window.Connecting.Mine;

    private IEnumerable<MenuItem> Theirs(ConnectPerson p) => p.Blocked
        ? [new("Allow again", () => Gives(c => c.LetHave(p.Person, p.Kind, true))) { Icon = MenuIcons.Check, Help = $"{p.Name} connects again by themselves, if their group can use it." }, new("Cancel", () => { }) { Icon = MenuIcons.Previous }]
        : [new("Remove access", () => Gives(c => c.LetHave(p.Person, p.Kind, false))) { Icon = MenuIcons.Trash, Help = p.Before ? $"{p.Name} keeps the access you gave them in Plex yourself." : $"{p.Name} can no longer use your {NameOf(p.Kind)}, whatever their groups allow." }, new("Cancel", () => { }) { Icon = MenuIcons.Previous }];

    /// <summary>What whoever is here gets from the owner.</summary>
    private IEnumerable<MenuItem> Mine()
    {
        var c = _window.Connecting;
        foreach (var kind in Kinds.ToList())
            yield return new(c.Line(kind)?.Name ?? NameOf(kind), () => Menu(NameOf(kind), () => For(kind)), Then.Open) { Icon = kind == Connects.Plex ? MenuIcons.Film : MenuIcons.Plugin, Value = () => c.Short(kind), Help = c.Detail(kind) };
    }

    private IEnumerable<MenuItem> For(string kind)
    {
        var c = _window.Connecting;
        if (c.Line(kind) is not { } line) yield break;
        if (!c.Wants(kind)) yield return new("Connect", () => c.Answer([kind], true)) { Icon = MenuIcons.Check, Help = kind == Connects.Plex ? "You need a Plex account, a free one is enough. The owner sees your Plex username." : c.Installs(kind) ?? "The owner sees that you use it." };
        else if (kind == Connects.Plex && c.Short(kind) == "Ready") yield return new($"Use {line.Name}", () => c.UsePlex(true), Then.Close) { Icon = MenuIcons.Film, Help = "Shows this Plex server on the home page instead of yours." };
        else if (kind == Connects.Plex && c.CanGoBack) yield return new("Use your own Plex server", () => c.UsePlex(false), Then.Close) { Icon = MenuIcons.Film };
        if (c.Wants(kind)) yield return new("Disconnect", () => c.GiveUp(kind)) { Icon = MenuIcons.Exit, Help = $"Your access ends as soon as VibeCast is open at {c.Owner}'s. You can connect again at any time." };
        yield return new("Cancel", () => { }) { Icon = MenuIcons.Previous };
    }
}
