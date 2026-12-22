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
    private string? _invite, _problem;
    private DateTime _until;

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
        _tick.Tick += (_, _) => { if (DateTime.UtcNow > _until) { _invite = null; _tick.Stop(); } Explain(); };
        _link.Changed += OnChanged;
        Fill(1);
    }

    private void OnChanged() => Fill(_list.Index);

    private void Fill(int index)
    {
        _ofItem.Clear();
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
            var you = new MenuItem(me.Name, Edit, Then.Open) { Icon = MenuIcons.Person, Value = () => "You", Help = "Change your name, icon and colour. Everybody on the server sees it at once." };
            _ofItem[you] = me;
            yield return you;
        }
        yield return new(_link.Me is null ? "Say who you are" : "Change who this is", () => _shell.Open(new JoinScreen(_shell)), Then.Open) { Icon = MenuIcons.Leave, Help = "Changes who uses this VibeCast: another person on the server, or somebody new." };
        yield return new("Invite somebody", Invite, Then.Stay) { Icon = MenuIcons.Plus, Help = "Shows a code that lets another VibeCast connect to this server. Each works once." };
        var others = _link.State?.People.Where(p => p.Id != _link.Me?.Id).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList() ?? [];
        if (others.Count > 0) yield return MenuItem.Heading("People");
        foreach (var p in others)
        {
            var item = new MenuItem(p.Name, () => Manage(p), Then.Open) { Icon = MenuIcons.Person, Value = () => p.Online ? "Here now" : "Away" };
            _ofItem[item] = p;
            yield return item;
        }
        yield return MenuItem.Heading("This VibeCast");
        yield return new("Disconnect", Leave, Then.Open) { Icon = MenuIcons.Exit, Help = "This VibeCast leaves the server. Your profile stays there, for when you come back." };
    }

    private void Edit()
    {
        if (_link.Me is not { } me) return;
        _shell.Open(new ProfileScreen("Your profile", new(me.Name, me.Face, me.Colour), "Save", async p =>
        {
            var wrong = await _link.Ask(c => c.Change(me.Id, p));
            if (wrong is null) _shell.CloseScreen();
            return wrong;
        }));
    }

    private async void Invite()
    {
        if (_link.Client is not { } c) return;
        try { (_invite, _until) = (await c.Invite() is var i ? i.Code.Length == ServerInvite.Length ? ServerInvite.Show(i.Code) : $"{i.Code[..3]} {i.Code[3..]}" : null, DateTime.UtcNow.AddSeconds(i.Seconds)); _tick.Start(); }
        catch (ServerRefused e) { _problem = e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { _problem = "The server does not answer. Check that it is on."; }
        Explain();
    }

    private void Manage(Person p)
    {
        var owner = _link.Me is { Owner: true };
        if (!owner && !_shell.Together.There) return;
        _shell.ShowMenu(null, () => _shell.Together.ForPerson(p.Id).Concat(owner ? [new($"Remove {p.Name}", () => { }) { Icon = MenuIcons.Trash, Sub = Sure, Help = "Takes them off the server." }] : Array.Empty<MenuItem>()), p.Name);

        IEnumerable<MenuItem> Sure() =>
        [
            new($"Remove {p.Name}", async () => { _problem = await _link.Ask(c => c.Remove(p.Id)); Explain(); }) { Icon = MenuIcons.Trash, Help = "Takes them off the server, with every VibeCast they use. They need a new code to come back." },
            new("Leave it", () => { }) { Icon = MenuIcons.Previous },
        ];
    }

    private void Leave() => _shell.ShowMenu(null, () =>
    [
        new("Disconnect", () => _ = _link.Leave()) { Icon = MenuIcons.Exit, Help = "You need a code to connect again, which somebody else on the server can show." },
        new("Stay connected", () => { }) { Icon = MenuIcons.Check },
    ], _link.Title);

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        var who = _ofItem.GetValueOrDefault(item);
        var code = item.Label == "Invite somebody" ? _invite : null;
        _picture.Child = who is not null ? Faces.Draw(who.Face, who.Colour, 120, who.Name)
            : new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = OptionsPage.Tint, Child = Centred(MenuIcons.Draw(item.Icon ?? SettingsScreen.ServerIcon, 38, Ui.Accent)) };
        _title.Text = item.Label;
        _code.Text = code ?? "";
        _code.FontSize = code?.Length > 10 ? 46 : 84;
        _code.Visibility = code is null ? Visibility.Collapsed : Visibility.Visible;
        _help.Text = _problem ?? (code?.Length > 10 ? "Send it to whoever you invite, wherever they are. On their VibeCast: Settings > Server > Connect to a server > Enter an invitation. It works once, until this time tomorrow."
            : code is not null ? $"On the other VibeCast: Settings > Server > Connect to a server, then this code. It works once, for {Ui.Time((long)(_until - DateTime.UtcNow).TotalMilliseconds)} more."
            : who is null || who.Id == _link.Me?.Id ? item.Help ?? "" : (who.Online ? who.Doing ?? "Here now." : "Not here at the moment.") + (who.Owner ? " Owns this server." : "") + (_shell.Together.There ? InHand.Say(" Press OK to watch together or write to them.") : _link.Me is { Owner: true } ? InHand.Say(" Press OK to remove them.") : ""));
    }

    private static FrameworkElement Centred(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

    public override void OnShown() { _list.Arrive(-40, 40); Fill(_list.Index); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _tick.Stop(); _link.Changed -= OnChanged; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);
}
