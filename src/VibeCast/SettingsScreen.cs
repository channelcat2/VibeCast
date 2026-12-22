using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The settings. At the left is the list of sections, and beside it the one that is highlighted there. Right or OK goes into a section, and
/// Left or Back returns to the list. Some sections lead to pages of their own, and Left or Back returns from those first. The page buttons go from section to section.
/// </summary>
public sealed class SettingsScreen : Screen
{
    public const double Side = 70;
    private const double Sections = 270, Between = 46, WayHeight = 40;

    internal const string ServerIcon = "M4 4H20V10H4ZM4 14H20V20H4ZM7.5 7V7.01M7.5 17V17.01M12 7H16.5M12 17H16.5";

    private const string Apps = "Apps", Devices = "Devices", General = "VibeCast", Playback = "Playback", Plugins = "Plugins", Subtitles = "Subtitles";

    /// <summary>A page of the settings. The list at the left has those that are under nothing. The others open from the page they are under, and Back returns there.</summary>
    private sealed record Section(string Name, string Icon, Func<Screen> Make, string? Under = null);

    private readonly IShell _shell;
    private readonly List<Section> _sections;
    private readonly Dictionary<string, Screen> _pages = [];
    private readonly Dictionary<string, RunningPlugin> _ofPlugin = []; // Whose pages were opened.
    private readonly MenuList _side = new(68, 26) { RestOpacity = 0.22, FollowsPointer = false, Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _way = Ui.Label("", 22, Ui.Dim, true); // Over a page that is under another one: where Back goes, and what it is.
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
            new(Apps, MenuIcons.Rows, Options(Apps, OptionsPage.Simple)),
            new("Accounts", MenuIcons.Person, () => OptionsPage.Accounts(shell), Apps),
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

    /// <summary>The section with this name. What a plugin has to set is under the plugins, by the plugin's name.</summary>
    private Section? Find(string name) => _sections.FirstOrDefault(s => s.Name == name)
        ?? (_shell.Plugins.Running.FirstOrDefault(r => r.Manifest.Name == name && HasSection(r)) is { } r ? new(name, r.Manifest.Icon ?? MenuIcons.Plugin, () => { _ofPlugin[name] = r; return OfPlugin(_shell, r); }, Plugins) : null);

    /// <summary>A plugin was turned on or off, or is another version now, so the page of its settings goes.</summary>
    private void OnPlugins()
    {
        foreach (var (name, _) in _ofPlugin.Where(p => !_shell.Plugins.Running.Contains(p.Value)).ToList())
        {
            var page = _pages[name];
            _pages.Remove(name);
            _ofPlugin.Remove(name);
            if (page == _page)
            {
                _page = null;
                Show(Find(name) ?? Find(Plugins)!);
            }
            Children.Remove(page);
            page.Close();
        }
    }

    internal static bool HasSection(RunningPlugin r) => r.Page is not null || r.Options is not null;
    internal static bool HasSection(IShell shell, string plugin) => shell.Plugins.Running.Any(r => r.Manifest.Id == plugin && HasSection(r));

    /// <summary>What a plugin has to set. One that fails at it only loses its section.</summary>
    internal static Screen OfPlugin(IShell shell, RunningPlugin r)
    {
        try
        {
            if (r.Page is { } page) return page();
            if (r.Options?.Invoke().ToList() is { Count: > 0 } options) return new OptionsPage(shell, options);
        }
        catch (Exception e) { r.Log($"its settings failed: {e}"); }
        return new MessageScreen("Nothing to set", $"{r.Manifest.Name} is off now, or its settings could not be shown.");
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
        _way.Text = $"‹  {to.Under}  /  {to.Name}";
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

    /// <summary>From a page to the one it is under. False when it is under none.</summary>
    private bool Up()
    {
        if (_at?.Under is not { } up) return false;
        Show(Find(up)!);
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
internal sealed class AppSettingsScreen : Screen
{
    private readonly Screen _page;

    public AppSettingsScreen(string title, Screen page)
    {
        _page = page;
        Background = Ui.Background;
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
    private readonly Border _detail = new()
    {
        CornerRadius = new CornerRadius(26), Background = Ui.Panel, Padding = new Thickness(34, 32, 34, 32), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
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
        _list.Fill(options.GroupBy(o => o.Group).SelectMany(g => g.Select(Line).Prepend(MenuItem.Heading(g.Key))), 1);
        shell.Updates.Changed += Updated;
        shell.Link.Changed += _list.Refresh;
    }

    /// <summary>While an update arrives this comes several times a second, so the explanation is only drawn again when it changed.</summary>
    private void Updated()
    {
        if (_updateHelp == (_updateHelp = _shell.Updates.Help)) _list.Paint();
        else _list.Refresh();
    }

    private MenuItem Line(Option o)
    {
        MenuItem item = o.Page is not null ? new(o.Name, () => { }, Then.Stay) { Icon = o.Icon, Value = o.Value, Sub = () => [] } // Drawn as one that leads on.
            : o.On is { } on ? new(o.Name, o.Do!, Then.Stay) { Icon = o.Icon, On = on }
            : o.Choices is not null ? new(o.Name, () => { }, Then.Open) { Icon = o.Icon, Value = () => Now(o) }
            : new(o.Name, o.Do!, Then.Stay) { Icon = o.Icon, Value = o.Value, Progress = o.Progress };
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
        var icon = MenuIcons.Draw(o.Icon, 38, Ui.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left };
        var s = Ui.Stack(o.Picture?.Invoke() ?? badge, Ui.Label(o.Name, 32, bold: true).Margin(0, 22, 0, 0), Ui.Label(InHand.Say(o.Help()), 22, Ui.Dim).Margin(0, 10, 0, 0));
        if (o.Choices is { } choices)
        {
            var (all, at) = (choices(), o.At!());
            var box = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
            for (var i = 0; i < Math.Min(all.Count, 7); i++)
            {
                var line = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
                line.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(2), BorderBrush = i == at ? Ui.Accent : Ui.Dim,
                    Background = i == at ? Ui.Accent : Brushes.Transparent, Margin = new Thickness(2, 3, 14, 0),
                });
                var name = Ui.Label(all[i], 21, i == at ? Ui.Text : Ui.Dim, i == at);
                name.TextWrapping = TextWrapping.NoWrap;
                line.Children.Add(name);
                box.Children.Add(line);
            }
            if (all.Count > 7) box.Children.Add(Ui.Label($"and {all.Count - 7} more", 20, Ui.Dim).Margin(30, 4, 0, 0));
            s.Children.Add(box);
        }
        _detail.Child = s;
        if (!fresh) return;
        var move = new TranslateTransform();
        s.RenderTransform = move;
        Ui.Animate(move, TranslateTransform.YProperty, 0, 260, 16);
        Ui.Animate(s, OpacityProperty, 1, 220, 0);
    }
    internal static readonly Brush Tint = new SolidColorBrush(Color.FromArgb(0x26, 0xE5, 0xA0, 0x0D));

    // ---- The page ----

    public override void OnShown() { _list.Arrive(-40, 40); _onShown?.Invoke(); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() { _shell.Updates.Changed -= Updated; _shell.Link.Changed -= _list.Refresh; }
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);

    /// <summary>Highlights the first setting of this group.</summary>
    public void Go(string group)
    {
        for (var i = 0; i < _list.Count; i++) if (_byItem.TryGetValue(_list[i], out var o) && o.Group == group) { _list.Focus(i, moving: false); return; }
    }

    /// <summary>Draws the values again, after something outside the list changed them.</summary>
    public void Refresh() => _list.Refresh();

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

        void Confirm(string name, string detail, Action signOut) => shell.ShowMenu(null, () =>
            [new MenuItem($"Sign out of {name}", signOut) { Icon = MenuIcons.Leave, Help = detail }, new MenuItem("Stay signed in", () => { }) { Icon = MenuIcons.Check }], name);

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
                Do = () => { if (shell.PlexAccountName is not null) Confirm("Plex", "Removes your Plex sign-in from this PC.", () => { shell.SignOut(); page.Refresh(); }); },
            },
            .. WebApp.All.Select(app => new Option(accounts, MenuIcons.Person, app.Name, () => Out(app)
                    ? $"Not signed in to {app.Name} on this PC. Open it from the home page to sign in."
                    : $"Choose this to sign out of {app.Name} on this PC. Its cookies and saved pages are removed, and the other services stay signed in."
                      + (app.Id == "youtube" ? " This also signs the built-in browser out of your Google account." : app.Id == "prime" ? " This also signs the built-in browser out of Amazon." : ""))
            {
                Value = () => State(app),
                Do = () => { if (!checking && !Out(app)) Confirm(app.Name, $"Removes your {app.Name} sign-in from this PC.", () => SignOutOf(app)); },
            }),
            new(accounts, MenuIcons.Mail, "Sign-in email", () => "The address you last signed in with, offered as one button when you sign in to another service. It stays on this PC, encrypted. Passwords are never kept. Choose it to forget the address.")
                { Value = () => Settings.Unprotect(shell.Settings.ProtectedEmail) ?? "None yet", Do = () => { shell.Settings.ProtectedEmail = null; shell.Settings.Save(); shell.SettingsChanged(); } },
        ];
        page = new OptionsPage(shell, all) { _onShown = Check };
        return page;
    }

    private Action? _onShown;

    // ---- The settings themselves ----

    internal const string Simple = "Simple screens", Plex = "plex", PlayingBack = "Playback", Looks = "Subtitles";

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
                + (Displays.GetHdr(display.Device).Supported ? "This display supports HDR." : "This display does not report HDR support, so HDR films are converted to normal colour."),
                () => s.AutoHdr, v => s.AutoHdr = v) with { Of = [Plex] },
            Switch(picture, MenuIcons.Sun, "HDR in YouTube and Netflix", "Turns Windows HDR on while YouTube or Netflix is open, because they only offer HDR films when it is already on. "
                + "The whole screen changes to HDR, so menus and ordinary videos can look a little different.", () => s.StreamingHdr, v => s.StreamingHdr = v) with { Of = ["youtube", "netflix"] },
            Switch(picture, MenuIcons.Film, "Match refresh rate", $"Switches the screen to a rate that shows each film frame evenly. It is at {Displays.CurrentHz(display.Device)} Hz now. "
                + "The screen goes black for a moment when it has to switch. At 120 Hz most films need no switch.", () => s.MatchRefreshRate, v => s.MatchRefreshRate = v) with { Of = [Plex] },
            Switch(picture, MenuIcons.Chip, "Hardware decoding", "Uses the graphics card to decode video. Turn it off only if a film shows picture errors.", () => s.HardwareDecoding, v => s.HardwareDecoding = v),
            Pick(picture, MenuIcons.Screen, "Screen", "Which display VibeCast uses. Takes effect the next time VibeCast starts.",
                displays.Select(d => (d.Device, $"{d.Name} ({d.Width}×{d.Height})")).ToList(), () => Displays.Choose(s.Display).Device, v => s.Display = v),

            Pick(sound, MenuIcons.Surround, "Dolby Atmos and surround", "Sends Dolby and DTS sound untouched to a TV, soundbar or receiver over HDMI. Choose that for Atmos. "
                + "Decode on this PC for headphones, a DAC or PC speakers. While sound goes to a receiver, its own volume counts. Add it under Devices > Receivers to turn it from here.",
                [(false, "Decode on this PC"), (true, "Send to receiver")], () => s.Passthrough, v => s.Passthrough = v),
            Pick(sound, MenuIcons.Sound, "Sound output", "Where the sound goes. For Atmos, choose the HDMI output your TV or receiver is on.",
                devices, () => s.AudioDevice ?? "", v => s.AudioDevice = v.Length > 0 ? v : null),
            Pick(sound, SoundMenu.Icon, "Sound mode for films", "Spreads the sound of Plex films over your surround speakers. The menu of a film changes it while you listen. YouTube, Netflix and the other apps play their own sound, which it can't change.",
                [(SoundMode.Off, "Off"), .. SoundMode.All.Select(m => (m.Id, m.Name))], () => SoundMode.Of(s.FilmSound.Mode)?.Id ?? SoundMode.Off, v => s.FilmSound = s.FilmSound with { Mode = v }) with { Of = [Plex] },
            Pick(sound, SoundMenu.Icon, "Voices in films", "Makes speech stand out from music and effects, with or without a sound mode.",
                [(0, "Normal"), (1, "Clearer"), (2, "Much clearer")], () => Math.Clamp(s.FilmSound.Voices, 0, 2), v => s.FilmSound = s.FilmSound with { Voices = v }) with { Of = [Plex] },
            Switch(sound, SoundMenu.Icon, "Night sound for films", "Loud parts are quieter and quiet ones louder, with less bass for the neighbours.", () => s.FilmSound.Night, v => s.FilmSound = s.FilmSound with { Night = v }) with { Of = [Plex] },
            Switch(sound, SoundMenu.Icon, "Sound modes for Dolby and DTS", MainWindow.DolbyHelp + " Only matters while such sound goes to a receiver.", () => s.ModesForDolby, v => s.ModesForDolby = v),
            Switch(sound, MenuIcons.Surround, "Dolby Atmos in Netflix", "Sets Windows to Dolby Atmos for home theater while Netflix is open, and puts it back afterwards. A website cannot send Dolby untouched, so this is how its Atmos reaches a receiver. "
                + (SpatialSound.Output() is { } output && SpatialSound.Read(output).Supported ? "The sound output Windows uses supports it." : "The sound output Windows uses does not offer it now. It needs a TV or receiver with Atmos on HDMI, and the Dolby Access app."),
                () => s.StreamingAtmos, v => s.StreamingAtmos = v) with { Of = ["netflix"] },
            Switch(sound, MenuIcons.Bell, "Menu sounds", "Plays quiet sounds as you move around the menus, through the sound output Windows uses. Films and websites are not affected.", () => s.Sounds, v => s.Sounds = v),

            Switch(playback, MenuIcons.Next, "Play next episode", "Starts the next episode when one ends.", () => s.AutoplayNext, v => s.AutoplayNext = v),
            Pick(playback, MenuIcons.Skip, "Skip length", "How far Left and Right jump during playback.",
                new[] { 5, 10, 15, 30 }.Select(n => (n, $"{n} seconds")).ToList(), () => s.SkipSeconds, v => s.SkipSeconds = v),
            Switch(playback, MenuIcons.Play, "Previews", "Plays a little of the highlighted film or episode in Plex, without sound. It reads the original file, so turn it off if the connection to your server is slow.",
                () => s.Previews, v => s.Previews = v),
            Pick(playback, MenuIcons.Wifi, "Network buffer", "A larger buffer starts a little slower but rides out a weak Wi-Fi connection.",
                [(1500, "Normal"), (4000, "Large"), (10000, "Very large")], () => s.BufferMs switch { <= 1500 => 1500, <= 4000 => 4000, _ => 10000 }, v => s.BufferMs = v),

            .. SubtitleLooks.Options("Subtitles", () => s.Subtitles, shell.SetSubtitles),

            new(gear, MenuIcons.Remote, "Remotes", () => "Pair the remote of a Chromecast or Google TV, choose what its buttons do, and search by voice. The TV's own remote is here too.")
                { Page = "Remotes", Value = () => Count(shell.Remotes.All.Count) },
            new(gear, MenuIcons.Pad, "Controllers", () => "Which game controllers are connected, what they do in VibeCast, and a picture that lights up as you press their buttons.")
                { Page = "Controllers", Value = () => Count(shell.Controllers.All.Count) },
            new(gear, MenuIcons.Receiver, "Receivers", () => "Turn the volume of an audio receiver from VibeCast, with the buttons of your remote.")
                { Page = "Receivers", Value = () => shell.Receivers.All.Count > 0 ? shell.Receivers.Status : "None yet" },

            new(apps, MenuIcons.Home, "Arrange the home page", () => "Move apps and rows, hide those you don't use, and bring them back.") { Do = shell.ArrangeHome },
            new(apps, MenuIcons.Person, "Accounts", () => "The services VibeCast is signed in to, and signing out of each.") { Page = "Accounts" },
            Switch(Simple, MenuIcons.Rows, "Simple YouTube", "Shows YouTube as rows of large pictures, with a preview of the highlighted video. Off shows YouTube's own website.", () => s.SimpleYouTube, v => s.SimpleYouTube = v),
            Switch(Simple, MenuIcons.Rows, "Simple Netflix", "Shows Netflix as rows of large pictures, with a description of the highlighted title. Off shows Netflix's own website.", () => s.SimpleNetflix, v => s.SimpleNetflix = v),
            Switch(Simple, MenuIcons.Rows, "Simple Crunchyroll", "Shows Crunchyroll as rows of large pictures, with a description of the highlighted series. Off shows Crunchyroll's own website.",
                () => s.SimpleCrunchyroll, v => s.SimpleCrunchyroll = v),
            Switch(Simple, MenuIcons.Rows, "Simple Twitch", "Shows Twitch as rows of large pictures, with a preview of the highlighted stream. Off shows Twitch's own website.", () => s.SimpleTwitch, v => s.SimpleTwitch = v),
            Switch(Simple, MenuIcons.Rows, "Simple Disney+", "Shows Disney+ as rows of large pictures, read from your Disney+ home page. Off shows Disney+'s own website.", () => s.SimpleDisney, v => s.SimpleDisney = v),
            Switch(Simple, MenuIcons.Rows, "Simple Hulu", "Shows Hulu as rows of large pictures, read from your Hulu home page. Off shows Hulu's own website.", () => s.SimpleHulu, v => s.SimpleHulu = v),
            Switch(Simple, MenuIcons.Rows, "Simple HBO Max", "Shows HBO Max as rows of large pictures, read from your HBO Max home page. Off shows HBO Max's own website.", () => s.SimpleMax, v => s.SimpleMax = v),
            Switch(Simple, MenuIcons.Rows, "Simple Prime Video", "Shows Prime Video as rows of large pictures, read from its home page. Off shows Prime Video's own website.", () => s.SimplePrime, v => s.SimplePrime = v),
            Switch(Simple, MenuIcons.Rows, "Simple Apple TV", "Shows Apple TV as rows of large pictures, read from its own pages. Off shows Apple TV's own website.", () => s.SimpleAppleTv, v => s.SimpleAppleTv = v),

            new(general, SettingsScreen.ServerIcon, "Server", () => shell.Link.Joined ? "Who is on your server, inviting others, and what the server allows."
                    : "A VibeCast server connects you with others, to watch and play together and to share games. Connect to one here.")
                { Page = "Server", Value = () => !shell.Link.Joined ? "Not connected" : shell.Link.Online ? shell.Link.Title : "Not answering" },
            Switch(general, MenuIcons.Update, "Automatic updates", "Fetches new versions of VibeCast and of your plugins when nothing is playing, and puts them in when you exit.", () => s.AutoUpdate, v => s.AutoUpdate = v),
            new(general, MenuIcons.Logo, "Version", () => shell.Updates.Help)
                { Value = () => shell.Updates.Status, Progress = () => shell.Updates.Share, Do = () => { if (shell.Updates.Ready) shell.RestartToUpdate(); else shell.Updates.Check(true); } },
            new(general, MenuIcons.Episodes, "What's new", () => "Shows what each version of VibeCast brought, up to the newest one that is out.") { Do = shell.ShowChanges },
        ];

        static string Count(int n) => n > 0 ? $"{n}" : "None yet";

        Action Saved(Action change) => () => { change(); s.Save(); shell.SettingsChanged(); };

        Option Switch(string group, string icon, string name, string help, Func<bool> get, Action<bool> set) => new(group, icon, name, () => help) { On = get, Do = Saved(() => set(!get())) };

        Option Pick<T>(string group, string icon, string name, string help, List<(T Value, string Name)> all, Func<T> get, Action<T> set) => new(group, icon, name, () => help)
        {
            Choices = () => all.Select(a => a.Name).ToList(), At = () => all.FindIndex(a => Equals(a.Value, get())), Pick = i => Saved(() => set(all[Math.Clamp(i, 0, all.Count - 1)].Value))(),
        };
    }
}
