using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The settings. At the left is the list of sections, and beside it the one that is highlighted there. Right or OK goes into a section, and
/// Left or Back returns to the list. Some sections lead to pages of their own, and Left or Back returns from those first. The page buttons go from section to section.
/// </summary>
public sealed class SettingsScreen : Screen, ITakesSpeech
{
    SpokenBox? ITakesSpeech.Box => _inside ? SpokenBox.On(_page) : null;
    public const double Side = 70;
    private const double Sections = 270, Between = 46, WayHeight = 40;

    internal const string ServerIcon = "M4 4H20V10H4ZM4 14H20V20H4ZM7.5 7V7.01M7.5 17V17.01M12 7H16.5M12 17H16.5";
    internal const string RatingsIcon = "M12 3.5L14.6 9L20.5 9.8L16.2 13.9L17.3 19.8L12 16.9L6.7 19.8L7.8 13.9L3.5 9.8L9.4 9Z";

    private const string Apps = "Apps", Devices = "Devices", General = "VibeCast", Playback = "Playback", Plugins = "Plugins", Subtitles = "Subtitles";

    /// <summary>A page of the settings. The list at the left has those that are under nothing. The others open from the page they are under, and Back returns there.</summary>
    private sealed record Section(string Name, string Icon, Func<Screen> Make, string? Under = null);

    private readonly IShell _shell;
    private readonly List<Section> _sections;
    private readonly Dictionary<string, Screen> _pages = [];
    private readonly Dictionary<string, string> _ofPlugin = []; // The plugins whose pages were opened, by name, with their ids.
    private readonly MenuList _side = new(68, 26) { RestOpacity = 0.22, FollowsPointer = false, Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _way = Ui.Label("", 22, Theming.Dim, true); // Over a page that is under another one: where Back goes, and what it is.
    private Section? _at;
    private Screen? _page;
    private bool _active, _inside;

    public SettingsScreen(IShell shell)
    {
        _shell = shell;
        var all = OptionsPage.Build(shell);
        Func<Screen> Options(params string[] groups) => () => new OptionsPage(shell, all.Where(o => groups.Contains(o.Group)).ToList(), Open);
        _sections =
        [
            new("Picture", MenuIcons.Sun, Options("Picture")),
            new("Sound", MenuIcons.Sound, Options("Sound")),
            new(Playback, MenuIcons.Play, Options(Playback, Subtitles)),
            new(Devices, MenuIcons.Remote, Options(Devices)),
            new("Remotes", MenuIcons.Remote, () => new RemotesScreen(shell), Devices),
            new("Controllers", MenuIcons.Pad, () => new ControllersScreen(shell), Devices),
            new("Receivers", MenuIcons.Receiver, () => new ReceiversScreen(shell), Devices),
            new(Apps, MenuIcons.Rows, Options(Apps)),
            new("Accounts", MenuIcons.Person, () => OptionsPage.Accounts(shell), Apps),
            new("Profiles", MenuIcons.People, () => new ProfilesScreen((MainWindow)shell), General),
            new(Plugins, MenuIcons.Plugin, () => new PluginsScreen(shell, Open)),
            new(General, MenuIcons.Logo, Options(General)),
            new("Server", ServerIcon, () => new ServerScreen(shell), General),
        ];
        _side.Highlighted += item => Show(Find(item.Label)!);
        _side.Chosen += _ => { shell.FocusContent(); Enter(true); };
        _side.Margin = new Thickness(Side, 64, 0, 24);
        Children.Add(_side);
        (_way.HorizontalAlignment, _way.VerticalAlignment, _way.Cursor, _way.Background) = (HorizontalAlignment.Left, VerticalAlignment.Top, System.Windows.Input.Cursors.Hand, Brushes.Transparent);
        _way.Visibility = Visibility.Collapsed;
        _way.MouseLeftButtonUp += (_, e) => { e.Handled = true; shell.FocusContent(); Enter(true); Up(); };
        Children.Add(_way);
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        _side.Fill(_sections.Where(s => s.Under is null).Select(s => new MenuItem(s.Name, () => { }, Then.Stay) { Icon = s.Icon }), 0);
        shell.Plugins.Changed += OnPlugins;
    }

    /// <summary>The section with this name. Each plugin that is here has one under the plugins, by its name, also while it is off.</summary>
    private Section? Find(string name) => _sections.FirstOrDefault(s => s.Name == name)
        ?? (_shell.Plugins.Installed.FirstOrDefault(m => m.Name == name) is { } m ? new(name, m.Icon ?? MenuIcons.Plugin, () => { _ofPlugin[name] = m.Id; return new PluginPage(_shell, m.Id); }, Plugins) : null);

    /// <summary>A plugin was turned on or off, which the line over its page says, or removed, and then its page goes.</summary>
    private void OnPlugins()
    {
        var here = _shell.Plugins.Installed;
        foreach (var (name, id) in _ofPlugin.Where(p => here.All(m => m.Id != p.Value)).ToList())
        {
            var page = _pages[name];
            _pages.Remove(name);
            _ofPlugin.Remove(name);
            if (page == _page)
            {
                _page = null;
                Show(Find(Plugins)!);
                (_page as PluginsScreen)?.Go(id);
            }
            Children.Remove(page);
            page.Close();
        }
        SayWay();
    }

    internal static bool HasSection(RunningPlugin r) => r.Page is not null || r.Options is not null;

    /// <summary>The list of what a plugin has to set, or null when it has none or fails at it.</summary>
    internal static List<Option>? OptionsOf(RunningPlugin r)
    {
        try { return r.Options?.Invoke().ToList(); }
        catch (Exception e) { r.Log($"its settings failed: {e}"); return null; }
    }

    /// <summary>What a plugin has to set, over its own app. It can't be turned off there, for its app is open. One that fails at it only loses its section.</summary>
    internal static Screen OfPlugin(IShell shell, RunningPlugin r)
    {
        try
        {
            if (r.Page is { } page) return page();
            if (OptionsOf(r) is { Count: > 0 } options) return new OptionsPage(shell, options);
        }
        catch (Exception e) { r.Log($"its settings failed: {e}"); }
        return new MessageScreen("No settings available", $"{r.Manifest.Name} is turned off, or its settings couldn't be loaded.");
    }

    /// <summary>Starts in this section, also when it is under another one.</summary>
    public SettingsScreen At(string section)
    {
        var to = Find(section == Subtitles ? Playback : section) ?? _sections[0];
        _side.Focus(Enumerable.Range(0, _side.Count).First(i => _side[i].Label == (to.Under ?? to.Name)), moving: false);
        Show(to);
        if (section == Subtitles) (_page as OptionsPage)?.Go(section);
        Enter(true);
        return this;
    }

    /// <summary>Goes from a section to one that is under it.</summary>
    private void Open(string section)
    {
        if (Find(section) is not { } to) return;
        Show(to);
        (_page as PluginPage)?.ToTop();
        Enter(true);
    }

    private void Arrange(double width)
    {
        _side.Width = width < 1500 ? 230 : Sections;
        var left = Side + _side.Width + Between;
        foreach (var (name, p) in _pages) p.Margin = new Thickness(left, Find(name) is { Under: null } ? 0 : WayHeight, 0, 0);
        _way.Margin = new Thickness(left + 18, 14, 0, 0);
    }

    /// <summary>Puts a list and its explanation beside each other, in what is left of the page.</summary>
    internal static void Split(MenuList list, FrameworkElement detail, Size size)
    {
        list.Width = Math.Max(360, Math.Min(760, (size.Width - Side - Between) * 0.54));
        list.Margin = new Thickness(0, 10, 0, 24);
        detail.Margin = new Thickness(list.Width + Between, 64, 0, 0);
        detail.Width = Math.Clamp(size.Width - detail.Margin.Left - Side, 200, 760);
    }

    private void Show(Section to)
    {
        if (!_pages.TryGetValue(to.Name, out var page))
        {
            _pages[to.Name] = page = to.Make();
            page.Visibility = Visibility.Collapsed;
            page.PreviewMouseMove += (_, _) => { if (!_inside && !Pointer.Hidden) Enter(true); };
            page.PreviewMouseWheel += (_, e) => { if (!_inside) { Enter(true); e.Handled = PageWheel.Long(page) is null; } }; // Going in is the first step.
            Children.Add(page);
            if (ActualWidth > 0) Arrange(ActualWidth);
        }
        if (page == _page) return;
        var (from, deeper) = (0.0, to.Under is not null || _at?.Under == to.Name);
        if (_page is { } before)
        {
            from = deeper ? to.Under is not null ? 40 : -40 : _sections.IndexOf(_at!) < _sections.IndexOf(to) ? 26 : -26; // The way the highlight goes, or in and out.
            before.Visibility = Visibility.Collapsed;
            before.SetActive(false);
            before.OnHidden();
        }
        (_at, _page) = (to, page);
        _way.Visibility = to.Under is null ? Visibility.Collapsed : Visibility.Visible;
        SayWay();
        page.Visibility = Visibility.Visible;
        page.SetActive(_active && _inside);
        Ui.Animate(page, OpacityProperty, 1, 200, 0);
        if (from != 0)
        {
            var slide = new TranslateTransform();
            page.RenderTransform = slide;
            Ui.Animate(slide, deeper ? TranslateTransform.XProperty : TranslateTransform.YProperty, 0, 280, from);
        }
        page.OnShown();
    }

    private void SayWay()
    {
        if (_at is { Under: { } up } at) _way.Text = $"‹  {up}  /  {at.Name}{(_ofPlugin.TryGetValue(at.Name, out var id) && !_shell.Plugins.IsOn(id) ? "  (off)" : "")}";
    }

    /// <summary>From a page to the one it is under. False when it is under none.</summary>
    private bool Up()
    {
        if (_at is not { Under: { } up } at) return false;
        Show(Find(up)!);
        if (_ofPlugin.TryGetValue(at.Name, out var id)) (_page as PluginsScreen)?.Go(id); // Its page may have been opened from elsewhere.
        Sounds.Play(Cue.Move);
        return true;
    }

    /// <summary>Moves the focus into the section, or back to the list of them.</summary>
    private void Enter(bool inside)
    {
        _inside = inside;
        _side.Active = _active && !inside;
        _page?.SetActive(_active && inside);
    }

    public override void SetActive(bool active) { _active = active; Enter(_inside); }
    public override void OnShown() { _side.Arrive(-40, 0); _page?.OnShown(); }
    public override bool OnText(string text) => _inside && _page?.OnText(text) == true;
    public override void Close() { _shell.Plugins.Changed -= OnPlugins; foreach (var p in _pages.Values) p.Close(); }

    public override bool OnNav(Nav key)
    {
        if (_inside)
        {
            if (_page!.OnNav(key)) return true;
            if (key is Nav.Left or Nav.Back)
            {
                if (!Up()) { Enter(false); Sounds.Play(Cue.Move); }
                return true;
            }
            if (key is Nav.Right) return true;
        }
        else if (key == Nav.Right) { Enter(true); Sounds.Play(Cue.Move); return true; }
        if (key is Nav.PageUp or Nav.PageDown) { _side.OnNav(key == Nav.PageUp ? Nav.Up : Nav.Down); return true; }
        return !_inside && _side.OnNav(key);
    }
}

/// <summary>The settings of one app alone, over its page. Back returns to the app.</summary>
internal sealed class AppSettingsScreen : Screen, ITakesSpeech
{
    public SpokenBox? Box => SpokenBox.On(_page);
    private readonly Screen _page;

    public AppSettingsScreen(string title, Screen page)
    {
        _page = page;
        Background = Theming.Ground;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        Children.Add(Ui.Label(title, 50, bold: true).Margin(SettingsScreen.Side, 54, 0, 10));
        SetRow(page, 1);
        page.Margin = new Thickness(SettingsScreen.Side, 0, 0, 0);
        Children.Add(page);
    }

    public override void SetActive(bool active) => _page.SetActive(active);
    public override void OnShown() => _page.OnShown();
    public override void OnHidden() => _page.OnHidden();
    public override bool OnText(string text) => _page.OnText(text);
    public override bool OnNav(Nav key) => _page.OnNav(key);
    public override void Close() => _page.Close();
}

/// <summary>The settings of one section, with an explanation of the highlighted one beside them. OK turns a switch, or shows all the choices.</summary>
internal sealed class OptionsPage : Screen
{
    private readonly IShell _shell;
    private readonly Dictionary<MenuItem, Option> _byItem = new(ReferenceEqualityComparer.Instance);
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly LookBorder _detail = new()
    {
        CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 32, 34, 32), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private Option? _shown;
    private string? _updateHelp;

    public OptionsPage(IShell shell, List<Option> options, Action<string>? open = null)
    {
        _shell = shell;
        _list.Highlighted += item => { if (_byItem.TryGetValue(item, out var o)) Explain(o); };
        InHand.While(this, () => { if (_shown is { } o) Explain(o); });
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item =>
        {
            if (_byItem[item].Page is { } page) { open?.Invoke(page); return; }
            if (item.Then == Then.Open) { Offer(_byItem[item]); return; }
            item.Do();
            _list.Refresh();
        };
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        Fill(options);
        shell.Updates.Changed += Updated;
        shell.Link.Changed += _list.Refresh;
        shell.MenuClosed += _list.Refresh;
        shell.CastingChanged += _list.Refresh;
    }

    /// <summary>Shows these settings, and stays on the one with the same name.</summary>
    /// <param name="now">What a setting is called now, by what it was called.</param>
    public void Fill(List<Option> options, Func<string, string>? now = null)
    {
        var was = _list.Selected?.Label;
        if (was is not null && now is not null && options.All(o => o.Name != was)) was = now(was);
        _byItem.Clear();
        var lines = options.GroupBy(o => o.Group).SelectMany(g => g.Select(Line).Prepend(MenuItem.Heading(g.Key))).ToList();
        if (_shown is { } shown && options.FirstOrDefault(o => o.Name == shown.Name) is { } same) _shown = same; // It doesn't come in anew.
        _list.Fill(lines, Math.Max(1, lines.FindIndex(l => !l.IsHeading && l.Label == was)));
    }

    /// <summary>While an update arrives this comes several times a second, so the explanation is only drawn again when it changed.</summary>
    private void Updated()
    {
        if (_updateHelp == (_updateHelp = _shell.Updates.Help)) _list.Paint();
        else _list.Refresh();
    }

    private MenuItem Line(Option o)
    {
        var act = o.Do ?? (() => { }); // A line may only have something to say.
        MenuItem item = o.Page is not null ? new(o.Name, () => { }, Then.Stay) { Icon = o.Icon, Value = o.Value, Sub = () => [] } // Drawn as one that leads on.
            : o.On is { } on ? new(o.Name, act, Then.Stay) { Icon = o.Icon, On = on }
            : o.Choices is not null ? new(o.Name, () => { }, Then.Open) { Icon = o.Icon, Value = () => Now(o) }
            : new(o.Name, act, Then.Stay) { Icon = o.Icon, Value = o.Value, Progress = o.Progress };
        if (o.Faint) item = item with { Faint = true };
        _byItem[item] = o;
        return item;
    }

    private static string Now(Option o) => o.Choices!() is var all && o.At!() is var at && at >= 0 && at < all.Count ? all[at] : "Not connected";

    /// <summary>All the choices at once, in a menu.</summary>
    private void Offer(Option o) => _shell.ShowMenu(null, () => o.Choices!().Select((name, i) => new MenuItem(name, () =>
    {
        o.Pick!(i);
        _list.Refresh();
    }, Current: i == o.At!()) { Radio = true, Help = o.Help() }), o.Name);

    // ---- The explanation ----

    private void Explain(Option o)
    {
        var fresh = o != _shown;
        _shown = o;
        var icon = MenuIcons.Draw(o.Icon, 38, Theming.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new LookBorder { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Theming.Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left };
        var s = Ui.Stack(o.Picture?.Invoke() ?? badge, Ui.Label(o.Name, 32, bold: true).Margin(0, 22, 0, 0), Ui.Label(InHand.Say(o.Help()), 22, Theming.Dim).Margin(0, 10, 0, 0));
        if (o.Choices is { } choices)
        {
            var (all, at) = (choices(), o.At!());
            var box = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
            for (var i = 0; i < Math.Min(all.Count, 7); i++)
            {
                var line = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
                line.Children.Add(new LookBorder
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(2), BorderBrush = i == at ? Theming.Accent : Theming.Dim,
                    Background = i == at ? Theming.Accent : Brushes.Transparent, Margin = new Thickness(2, 3, 14, 0),
                });
                var name = Ui.Label(all[i], 21, i == at ? Ui.Text : Theming.Dim, i == at);
                name.TextWrapping = TextWrapping.NoWrap;
                line.Children.Add(name);
                box.Children.Add(line);
            }
            if (all.Count > 7) box.Children.Add(Ui.Label($"and {all.Count - 7} more", 20, Theming.Dim).Margin(30, 4, 0, 0));
            s.Children.Add(box);
        }
        _detail.Child = s;
        if (!fresh) return;
        var move = new TranslateTransform();
        s.RenderTransform = move;
        Ui.Animate(move, TranslateTransform.YProperty, 0, 260, 16);
        Ui.Animate(s, OpacityProperty, 1, 220, 0);
    }

    // ---- The page ----

    public override void OnShown() { _list.Arrive(-40, 40); _onShown?.Invoke(); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _shell.Updates.Changed -= Updated; _shell.Link.Changed -= _list.Refresh; _shell.MenuClosed -= _list.Refresh; _shell.CastingChanged -= _list.Refresh; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);

    /// <summary>Highlights the first setting of this group.</summary>
    public void Go(string group)
    {
        for (var i = 0; i < _list.Count; i++) if (_byItem.TryGetValue(_list[i], out var o) && o.Group == group) { _list.Focus(i, moving: false); return; }
    }

    /// <summary>Draws the values again, after something outside the list changed them.</summary>
    public void Refresh() => _list.Refresh();
    /// <summary>Highlights the first setting.</summary>
    public void ToTop() => _list.Focus(1, moving: false);
    /// <summary>Draws only the values again, and not the explanation.</summary>
    public void Paint() => _list.Paint();

    // ---- Accounts ----

    /// <summary>Plex and each streaming service, whether it is signed in, and signing out of each one alone. The services are asked each time the page appears.</summary>
    internal static OptionsPage Accounts(IShell shell)
    {
        const string accounts = "Accounts";
        Dictionary<string, SignInStatus>? web = null;
        var (checking, failed) = (true, false);
        OptionsPage page = null!;

        string Plex() => shell.PlexAccountName switch { null => "Not signed in", "" => "Signed in", var name => name };
        string State(WebApp app) => checking ? "Checking…" : failed || web is null || !web.TryGetValue(app.Id, out var st) ? "Unknown"
            : st.State switch { SignInState.SignedIn => st.Account ?? "Signed in", SignInState.SignedOut => "Not signed in", _ => "Has saved data" };
        bool Out(WebApp app) => !checking && web?.TryGetValue(app.Id, out var st) == true && st.State == SignInState.SignedOut;

        // Signing out of a shared sign-in reaches everybody who uses it.
        string Others(string app) => shell.Settings is { Now: { } now } s && (now.IsFirst || !now.Own.Contains(app))
            && s.Viewers.Where(v => v != now && (v.IsFirst || !v.Own.Contains(app))).Select(v => v.Name).ToList() is { Count: > 0 } them ? $" {(them.Count == 1 ? them[0] : string.Join(", ", them.SkipLast(1)) + " and " + them[^1])} also {(them.Count == 1 ? "uses" : "use")} it." : "";

        void Confirm(string name, string detail, Action signOut) => shell.ShowMenu(null, () =>
            [new MenuItem($"Sign out of {name}", signOut) { Icon = MenuIcons.Leave, Help = detail }, new MenuItem("Cancel", () => { }) { Icon = MenuIcons.Check }], name);

        async void Check()
        {
            checking = true;
            page.Refresh();
            web = await shell.WebSignIns();
            (checking, failed) = (false, web is null);
            page.Refresh();
        }

        async void SignOutOf(WebApp app)
        {
            checking = true;
            page.Refresh();
            var done = await shell.SignOut(app);
            Sounds.Play(done ? Cue.Select : Cue.Back);
            Check();
        }

        List<Option> all =
        [
            new(accounts, MenuIcons.Person, "Plex", () => shell.PlexAccountName is null
                    ? "Not signed in. Open Plex from the home page to sign in with a code from plex.tv/link."
                    : $"Signed in{(shell.PlexAccountName is { Length: > 0 } n ? $" as {n}" : "")}. Choose this to sign out of Plex on this PC. Plex asks for a code from plex.tv/link the next time you open it.")
            {
                Value = Plex,
                Do = () => { if (shell.PlexAccountName is not null) Confirm("Plex", "Removes your Plex sign-in from this PC." + Others("plex"), () => { shell.SignOut(); page.Refresh(); }); },
            },
            .. WebApp.All.Select(app => new Option(accounts, MenuIcons.Person, app.Name, () => Out(app)
                    ? $"Not signed in to {app.Name} on this PC. Open it from the home page to sign in."
                    : $"Choose this to sign out of {app.Name} on this PC. This removes its cookies and saved pages. Other services stay signed in."
                      + (app.Id == "youtube" ? " This also signs the built-in browser out of your Google account." : app.Id == "prime" ? " This also signs the built-in browser out of Amazon." : "")
                      + ((shell as MainWindow)?.Seen.ReadingWords(app.Id, app.Name, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) is { } reading ? " " + reading : ""))
            {
                Value = () => State(app),
                Do = () => { if (!checking && !Out(app)) Confirm(app.Name, $"Removes your {app.Name} sign-in from this PC." + Others(app.Id), () => SignOutOf(app)); },
            }),
            new(accounts, MenuIcons.Mail, "Sign-in email", () => "The email address you last signed in with, suggested when you sign in to another service. It's stored encrypted on this PC. Passwords are never saved. Press OK to delete it.")
                { Value = () => Settings.Unprotect(shell.Settings.ProtectedEmail) ?? "None", Do = () => { shell.Settings.ProtectedEmail = null; shell.Settings.Save(); shell.SettingsChanged(); } },
        ];
        page = new OptionsPage(shell, all) { _onShown = Check };
        return page;
    }

    private Action? _onShown;

    // ---- The settings themselves ----

    private const string SaverIcon = "M20 14.5A8.5 8.5 0 1 1 9.5 4A6.8 6.8 0 0 0 20 14.5Z"; // A moon.
    internal const string Plex = "plex", PlayingBack = "Playback", Looks = "Subtitles";

    /// <summary>What Plex has to set: the ones of the settings that are about its films, and of what downloads for it.</summary>
    internal static List<Option> OfPlex(IShell shell)
    {
        var all = Build(shell);
        return
        [
            .. all.Where(o => o.Group is PlayingBack or Looks), .. all.Where(o => o.Of.Contains(Plex)),
            all.First(o => o.Page == "Accounts") with { Group = "Account" },
            .. shell.Plugins.Running.Where(r => r.Downloads is not null && r.Options is not null).SelectMany(r => r.Options!()),
        ];
    }

    /// <summary>The same setting as a line of a menu, with the first sentence of its explanation, since a menu has little room.</summary>
    internal static MenuItem InMenu(Option o)
    {
        var help = o.Help();
        if (help.IndexOf(". ", StringComparison.Ordinal) is > 0 and var end) help = help[..(end + 1)];
        if (o.On is { } on) return new(o.Name, o.Do!, Then.Stay) { Icon = o.Icon, On = on, Help = help };
        if (o.Choices is not { } choices) return new(o.Name, o.Do!) { Icon = o.Icon, Value = o.Value, Help = help };
        return new(o.Name, () => { }) { Icon = o.Icon, Value = () => Now(o), Help = help, Sub = () => choices().Select((name, i) => new MenuItem(name, () => o.Pick!(i), Then.Stay, i == o.At!()) { Radio = true, Help = help }) };
    }

    internal static List<Option> Build(IShell shell)
    {
        var s = shell.Settings;
        var devices = shell.AudioDevices();
        devices.Insert(0, ("", "Windows default"));
        var displays = Displays.All();
        var display = Displays.Choose(s.Display);
        const string picture = "Picture", sound = "Sound", playback = "Playback", gear = "Devices", apps = "Apps", general = "VibeCast";

        return
        [
            Switch(picture, MenuIcons.Sun, "Automatic HDR", "Turns Windows HDR on for HDR films and off again afterwards. "
                + (Displays.GetHdr(display.Device).Supported ? "This display supports HDR." : "This display doesn't support HDR, so HDR films are converted to SDR."),
                () => s.AutoHdr, v => s.AutoHdr = v) with { Of = [Plex] },
            Pick(picture, MenuIcons.Sun, "SDR film brightness", "How bright Plex films without HDR are while the screen is in HDR. Original is how they were made, for a dark room. The brighter ones keep the same contrast. "
                + "Same as Windows follows Windows' SDR content brightness setting and can make dark scenes look washed out. HDR films stay as they are. Applies from the next film.",
                [.. FilmLight.Whites.Select(n => (n, n == FilmLight.WhiteNits ? $"Original ({n} nits)" : n == FilmLight.Whites[^1] ? $"Brightest ({n} nits)" : $"Brighter ({n} nits)")), (FilmLight.Windows, "Same as Windows")],
                () => FilmLight.White(s.FilmNits, s.FilmLight), v => s.FilmNits = v) with { Of = [Plex] },
            Switch(picture, MenuIcons.Sun, "HDR in YouTube and Netflix", "Turns Windows HDR on while YouTube or Netflix is open, because they only offer HDR films when it is already on. "
                + "The whole screen changes to HDR, so menus and ordinary videos can look a little different.", () => s.StreamingHdr, v => s.StreamingHdr = v) with { Of = ["youtube", "netflix"] },
            Switch(picture, MenuIcons.Film, "Match refresh rate", $"Switches the screen to a rate that shows each film frame evenly. It is at {Displays.CurrentHz(display.Device)} Hz now. "
                + "The screen goes black for a moment when it has to switch. At 120 Hz most films need no switch.", () => s.MatchRefreshRate, v => s.MatchRefreshRate = v) with { Of = [Plex] },
            Switch(picture, MenuIcons.Screen, "Crop black bars", "On ultrawide screens, widescreen films fill the screen even when the file has black bars above and below the picture. Nothing is cut off the picture. "
                + "Has no effect on 16:9 screens.", () => s.CropBars, v => s.CropBars = v) with { Of = [Plex] },
            Switch(picture, MenuIcons.Chip, "Hardware decoding", "Uses the graphics card to decode video. Only turn this off if you see picture errors.", () => s.HardwareDecoding, v => s.HardwareDecoding = v),
            Pick(picture, MenuIcons.Screen, "Screen", "Which display VibeCast uses. Takes effect the next time VibeCast starts.",
                displays.Select(d => (d.Device, $"{d.Name} ({d.Width}×{d.Height})")).ToList(), () => Displays.Choose(s.Display).Device, v => s.Display = v),
            new(picture, MenuIcons.Full, "Full screen", () => "When off, VibeCast runs in a window. Keyboard shortcut: F11.") { On = () => ((MainWindow)shell).Fullscreen, Do = () => ((MainWindow)shell).ToggleFullscreen() },

            Pick(sound, MenuIcons.Surround, "Dolby Atmos and surround", "Sends Dolby and DTS audio unchanged to a TV, soundbar or receiver over HDMI. Required for Atmos. "
                + "For headphones, a DAC or PC speakers, choose Decode on this PC. When audio is sent to a receiver, use the receiver's volume, because VibeCast's own has no effect on it. To control it from VibeCast, add it in Devices > Receivers.",
                [(false, "Decode on this PC"), (true, "Send to receiver")], () => s.Passthrough, v => s.Passthrough = v),
            Pick(sound, MenuIcons.Sound, "Sound output", "The device that plays the sound. For Atmos, choose the HDMI output your TV or receiver is connected to.",
                devices, () => s.AudioDevice ?? "", v => s.AudioDevice = v.Length > 0 ? v : null),
            Switch(sound, MenuIcons.Surround, "Automatic surround output", "Sets Windows to 7.1 or 5.1 while a sound mode, a film or a YouTube video with surround sound plays, and restores the previous setting afterwards. "
                + "Requires a TV or receiver that supports it. Sound can pause for a moment when it switches.", () => s.AutoSurround, v => s.AutoSurround = v),
            Pick(sound, SoundMenu.Icon, "Sound mode for films", "Plays Plex films through all your surround speakers. You can also change it in the menu during a film. Doesn't apply to YouTube, Netflix and other apps.",
                [(SoundMode.Off, SoundMode.Standard), .. SoundMode.All.Select(m => (m.Id, m.Name))], () => SoundMode.Of(s.FilmSound.Mode)?.Id ?? SoundMode.Off, v => s.FilmSound = s.FilmSound with { Mode = v }) with { Of = [Plex] },
            Pick(sound, SoundMenu.Icon, "Dialogue boost for films", "Makes speech louder than music and effects. Works with or without a sound mode.",
                [(0, "Off"), (1, "Medium"), (2, "High")], () => Math.Clamp(s.FilmSound.Voices, 0, 2), v => s.FilmSound = s.FilmSound with { Voices = v }) with { Of = [Plex] },
            Switch(sound, SoundMenu.Icon, "Night mode for films", "Evens out loud and quiet scenes and reduces bass.", () => s.FilmSound.Night, v => s.FilmSound = s.FilmSound with { Night = v }) with { Of = [Plex] },
            Switch(sound, SoundMenu.Icon, "Sound modes for Dolby and DTS", MainWindow.DolbyHelp + " Only applies when audio is sent to a receiver.", () => s.ModesForDolby, v => s.ModesForDolby = v),
            Switch(sound, MenuIcons.Surround, "Dolby Atmos in Netflix", "Sets Windows to Dolby Atmos for home theater while Netflix is open, and restores the previous setting afterwards. Websites can't use passthrough, so this is required for Atmos on a receiver. "
                + (SpatialSound.Output() is { } output && SpatialSound.Read(output).Supported ? "Your sound output supports it." : "Your sound output doesn't support it right now. It requires a TV or receiver with Atmos over HDMI, and the Dolby Access app."),
                () => s.StreamingAtmos, v => s.StreamingAtmos = v) with { Of = ["netflix"] },
            Switch(sound, MenuIcons.Bell, "Menu sounds", "Plays sounds when you navigate menus, through the default Windows sound output.", () => s.Sounds, v => s.Sounds = v),

            Switch(playback, MenuIcons.Next, "Play next episode", "Starts the next episode when one ends.", () => s.AutoplayNext, v => s.AutoplayNext = v),
            Pick(playback, MenuIcons.Skip, "Skip length", "How far Left and Right skip during playback.",
                new[] { 5, 10, 15, 30 }.Select(n => (n, $"{n} seconds")).ToList(), () => s.SkipSeconds, v => s.SkipSeconds = v),
            Switch(playback, MenuIcons.Play, "Previews", "Plays a silent preview of the highlighted film or episode in Plex. Turn this off if the connection to your server is slow.",
                () => s.Previews, v => s.Previews = v),
            Pick(playback, MenuIcons.Wifi, "Network buffer", "A larger buffer takes longer to start, but helps with a weak Wi-Fi connection.",
                [(1500, "Normal"), (4000, "Large"), (10000, "Very large")], () => s.BufferMs switch { <= 1500 => 1500, <= 4000 => 4000, _ => 10000 }, v => s.BufferMs = v),

            .. SubtitleLooks.Options("Subtitles", () => s.Subtitles, shell.SetSubtitles),

            new(gear, MenuIcons.Remote, "Remotes", () => "Pair the remote of a Chromecast or Google TV, choose what its buttons do, and search by voice. TV remotes are supported too.")
                { Page = "Remotes", Value = () => Count(shell.Remotes.All.Count) },
            new(gear, MenuIcons.Pad, "Controllers", () => "View connected game controllers, test their buttons and change controller settings.")
                { Page = "Controllers", Value = () => Count(shell.Controllers.All.Count) },
            new(gear, MenuIcons.Receiver, "Receivers", () => "Control the volume of an audio receiver from VibeCast with your remote.")
                { Page = "Receivers", Value = () => shell.Receivers.All.Count > 0 ? shell.Receivers.Status : "None" },

            new(gear, Casting.Icon, "Cast from phones", () => shell.CastingHelp) { On = () => s.Casting, Do = shell.ToggleCasting },

            new(apps, MenuIcons.Home, "Edit home page", () => "Move, show or hide apps and rows.") { Do = shell.ArrangeHome },
            new(apps, HomeTheme.Icon, "Theme", () => "Choose the background of the home page.") { Value = () => HomeTheme.Of(s.Theme).Name, Do = shell.ChooseTheme },
            Pick(apps, HomeTheme.Icon, "Series, film and game pages", "The theme of series and film pages in Crunchyroll and Netflix, and of the pages of games in Twitch. The page of a title from Search or Discover follows it too. Colors and artwork come from each title. "
                + string.Join(" ", TitleTheme.All.Select(t => $"{t.Name}: {t.Help}")), TitleTheme.All.Select(t => (t.Id, t.Name)).ToList(), () => TitleTheme.Of(s.TitleTheme).Id, v => s.TitleTheme = v) with { Of = ["crunchyroll", "netflix", "twitch"] },
            new(apps, SettingsScreen.RatingsIcon, "Ratings", () => "Shows ratings on films and series in all of VibeCast: Plex, Netflix, Discover, the home page and Cable TV. "
                + (shell.PlexAccountName is null ? "Sign in to Plex to see them in Netflix and Discover. Plex provides the ratings." : "Plex provides the ratings, so titles it can't identify have none."))
                { On = () => s.Ratings, Do = Saved(() => s.Ratings = !s.Ratings), Of = [Plex, DiscoverScreen.AppId, CableScreen.AppId, "netflix"] },
            Pick(apps, SettingsScreen.RatingsIcon, "Rating source", "The rating shown next to the name of a title. Titles without a rating from this source show none. The page of a title shows the ratings of all sources.",
                RatingSource.Choices.Select(c => (c.Id, c.Name)).ToList(), () => RatingSource.Of(s.RatingSource), v => s.RatingSource = v) with { Of = [Plex, DiscoverScreen.AppId, CableScreen.AppId, "netflix"] },
            new(apps, PlaceScreen.Icon, "Location", () => "Used by the Mountain lake and Airplanes themes for live weather and flights. Found automatically, or choose a city. Only the area, to about 10 km, is sent to Open-Meteo, adsb.lol and map services.")
                { Value = () => PlaceScreen.Says(s), Do = () => shell.Open(new PlaceScreen(shell)) },
            new(apps, MenuIcons.Person, "Accounts", () => "Manage sign-ins for all services.") { Page = "Accounts" },

            new(general, MenuIcons.People, "Profiles", () => "Add people who use this VibeCast. Each has their own home page, history, settings and retro games, and can share sign-ins or use their own.")
                { Page = "Profiles", Value = () => shell.Settings.Now?.Name ?? "None" },
            new(general, SettingsScreen.ServerIcon, "Server", () => shell.Link.Joined ? "Manage your server, its people and invitations."
                    : "Connect to a VibeCast server to watch and play together and share games.")
                { Page = "Server", Value = () => !shell.Link.Joined ? "Not connected" : shell.Link.Online ? shell.Link.Title : "Not responding" },
            Pick(general, SaverIcon, "Screensaver", "Shows a dim clock on a black screen when nothing is playing and no button is pressed. VibeCast then uses little memory and processor time, and lets the PC go to sleep, also with a paused film. "
                + "When the PC sleeps is set in Windows. Press any button to return.",
                [(0, "Off"), .. new[] { 5, 10, 15, 30, 60, 120 }.Select(n => (n, n < 60 ? $"After {n} minutes" : n == 60 ? "After 1 hour" : $"After {n / 60} hours"))], () => s.SaverMinutes, v => s.SaverMinutes = v),
            Switch(general, MenuIcons.Update, "Automatic updates", "Downloads updates for VibeCast and your plugins when nothing is playing, and installs them when you exit.", () => s.AutoUpdate, v => s.AutoUpdate = v),
            new(general, MenuIcons.Logo, "Version", () => shell.Updates.Help)
                { Value = () => shell.Updates.Status, Progress = () => shell.Updates.Share, Do = shell.LookForUpdate },
            new(general, MenuIcons.Episodes, "What's new", () => "Release notes for VibeCast and your plugins.") { Do = () => shell.ShowChanges() },
        ];

        static string Count(int n) => n > 0 ? $"{n}" : "None";

        Action Saved(Action change) => () => { change(); s.Save(); shell.SettingsChanged(); };

        Option Switch(string group, string icon, string name, string help, Func<bool> get, Action<bool> set) => new(group, icon, name, () => help) { On = get, Do = Saved(() => set(!get())) };

        Option Pick<T>(string group, string icon, string name, string help, List<(T Value, string Name)> all, Func<T> get, Action<T> set) => new(group, icon, name, () => help)
        {
            Choices = () => all.Select(a => a.Name).ToList(), At = () => all.FindIndex(a => Equals(a.Value, get())), Pick = i => Saved(() => set(all[Math.Clamp(i, 0, all.Count - 1)].Value))(),
        };
    }
}
