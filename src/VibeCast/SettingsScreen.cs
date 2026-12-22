using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The settings. At the left is the list of sections, and beside it the one that is highlighted there. Right or OK goes into a section, and
/// Left or Back returns to the list. The page buttons go from section to section.
/// </summary>
public sealed class SettingsScreen : Screen
{
    public const double Side = 70;
    private const double Sections = 270, Between = 46;

    internal const string ServerIcon = "M4 4H20V10H4ZM4 14H20V20H4ZM7.5 7V7.01M7.5 17V17.01M12 7H16.5M12 17H16.5";

    private readonly IShell _shell;
    private readonly List<(string Name, string Icon, Func<Screen> Make)> _sections;
    private readonly Dictionary<int, Screen> _pages = [];
    private readonly MenuList _side = new(62, 24) { RestOpacity = 0.22, FollowsPointer = false, Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private Screen? _page;
    private bool _active, _inside;

    public SettingsScreen(IShell shell)
    {
        _shell = shell;
        var all = OptionsPage.Build(shell);
        Func<Screen> Options(string group) => () => new OptionsPage(shell, all.Where(o => o.Group == group).ToList());
        _sections =
        [
            ("Picture", MenuIcons.Sun, Options("Picture")), ("Sound", MenuIcons.Sound, Options("Sound")), ("Receivers", MenuIcons.Receiver, () => new ReceiversScreen(shell)),
            ("Remotes", MenuIcons.Remote, () => new RemotesScreen(shell)), ("Controllers", MenuIcons.Pad, () => new ControllersScreen(shell)), ("Playback", MenuIcons.Play, Options("Playback")), ("Subtitles", MenuIcons.Subtitles, Options("Subtitles")), ("Apps", MenuIcons.Rows, Options("Apps")), ("Accounts", MenuIcons.Person, () => OptionsPage.Accounts(shell)),
            ("Server", ServerIcon, () => new ServerScreen(shell)),
            ("Plugins", MenuIcons.Plugin, () => new PluginsScreen(shell)),
            .. OfPlugins(),
            ("VibeCast", MenuIcons.Logo, Options("VibeCast")),
        ];
        _side.Highlighted += _ => Show(_side.Index);
        _side.Chosen += _ => { shell.FocusContent(); Enter(true); };
        _side.Margin = new Thickness(Side, 64, 0, 24);
        Children.Add(_side);
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        List(0);
        shell.Plugins.Changed += OnPlugins;
    }

    private void List(int index) => _side.Fill(_sections.Select(s => new MenuItem(s.Name, () => { }, Then.Stay) { Icon = s.Icon }), index);

    private List<(string, string, Func<Screen>)> OfPlugins()
    {
        _running = _shell.Plugins.Running.Where(HasSection).ToList();
        return [.. _running.Select(r => (r.Manifest.Name, r.Manifest.Icon ?? MenuIcons.Plugin, (Func<Screen>)(() => Section(_shell, r))))];
    }
    private List<RunningPlugin> _running = [];

    /// <summary>A plugin was turned on or off, so its section comes or goes.</summary>
    private void OnPlugins()
    {
        if (_shell.Plugins.Running.Where(HasSection).SequenceEqual(_running)) return;
        var first = _sections.FindIndex(s => s.Name == "Plugins") + 1;
        var (name, was) = (_sections[_side.Index].Name, _running.Count);
        _sections.RemoveRange(first, was);
        _sections.InsertRange(first, OfPlugins());
        foreach (var i in _pages.Keys.Where(i => i >= first).ToList())
        {
            if (_pages[i] == _page) _page = null;
            Children.Remove(_pages[i]);
            _pages[i].Close();
            _pages.Remove(i);
        }
        List(Math.Max(0, _sections.FindIndex(s => s.Name == name)));
        Enter(_inside);
    }

    private static bool HasSection(RunningPlugin r) => r.Page is not null || r.Options is not null;
    internal static bool HasSection(IShell shell, string plugin) => shell.Plugins.Running.Any(r => r.Manifest.Id == plugin && HasSection(r));

    /// <summary>What a plugin has to set. One that fails at it only loses its section.</summary>
    private static Screen Section(IShell shell, RunningPlugin r)
    {
        try
        {
            if (r.Page is { } page) return page();
            if (r.Options?.Invoke().ToList() is { Count: > 0 } options) return new OptionsPage(shell, options);
        }
        catch (Exception e) { r.Log($"its settings failed: {e}"); }
        return new MessageScreen("Nothing to set", $"{r.Manifest.Name} is off now, or its settings could not be shown.");
    }

    /// <summary>Starts in this section.</summary>
    public SettingsScreen At(string section)
    {
        _side.Focus(Math.Max(0, _sections.FindIndex(s => s.Name == section)), moving: false);
        Enter(true);
        return this;
    }

    private void Arrange(double width)
    {
        _side.Width = width < 1500 ? 220 : Sections;
        foreach (var p in _pages.Values) p.Margin = new Thickness(Side + _side.Width + Between, 0, 0, 0);
    }

    /// <summary>Puts a list and its explanation beside each other, in what is left of the page.</summary>
    internal static void Split(MenuList list, FrameworkElement detail, Size size)
    {
        list.Width = Math.Max(360, Math.Min(760, (size.Width - Side - Between) * 0.54));
        list.Margin = new Thickness(0, 10, 0, 24);
        detail.Margin = new Thickness(list.Width + Between, 64, 0, 0);
        detail.Width = Math.Clamp(size.Width - detail.Margin.Left - Side, 200, 760);
    }

    private void Show(int index)
    {
        if (!_pages.TryGetValue(index, out var page))
        {
            _pages[index] = page = _sections[index].Make();
            page.Visibility = Visibility.Collapsed;
            page.PreviewMouseMove += (_, _) => { if (!_inside && !Pointer.Hidden) Enter(true); };
            Children.Add(page);
            if (ActualWidth > 0) Arrange(ActualWidth);
        }
        if (page == _page) return;
        var from = 0.0;
        if (_page is { } before)
        {
            from = _pages.First(p => p.Value == before).Key < index ? 26 : -26; // The way the highlight goes.
            before.Visibility = Visibility.Collapsed;
            before.SetActive(false);
            before.OnHidden();
        }
        _page = page;
        page.Visibility = Visibility.Visible;
        page.SetActive(_active && _inside);
        Ui.Animate(page, OpacityProperty, 1, 200, 0);
        if (from != 0)
        {
            var slide = new TranslateTransform();
            page.RenderTransform = slide;
            Ui.Animate(slide, TranslateTransform.YProperty, 0, 280, from);
        }
        page.OnShown();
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
            if (key is Nav.Left or Nav.Back) { Enter(false); Sounds.Play(Cue.Move); return true; }
            if (key is Nav.Right) return true;
        }
        else if (key == Nav.Right) { Enter(true); Sounds.Play(Cue.Move); return true; }
        if (key is Nav.PageUp or Nav.PageDown) { _side.OnNav(key == Nav.PageUp ? Nav.Up : Nav.Down); return true; }
        return !_inside && _side.OnNav(key);
    }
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

    public OptionsPage(IShell shell, List<Option> options)
    {
        _shell = shell;
        _list.Highlighted += item => { if (_byItem.TryGetValue(item, out var o)) Explain(o); };
        InHand.While(this, () => { if (_shown is { } o) Explain(o); });
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item =>
        {
            if (item.Then == Then.Open) { Offer(_byItem[item]); return; }
            item.Do();
            _list.Refresh();
        };
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Fill([MenuItem.Heading(options[0].Group), .. options.Select(Line)], 1);
        shell.Updates.Changed += Updated;
    }

    /// <summary>While an update arrives this comes several times a second, so the explanation is only drawn again when it changed.</summary>
    private void Updated()
    {
        if (_updateHelp == (_updateHelp = _shell.Updates.Help)) _list.Paint();
        else _list.Refresh();
    }

    private MenuItem Line(Option o)
    {
        MenuItem item = o.On is { } on ? new(o.Name, o.Do!, Then.Stay) { Icon = o.Icon, On = on }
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
    public override void Close() => _shell.Updates.Changed -= Updated;
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);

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

    internal static List<Option> Build(IShell shell)
    {
        var s = shell.Settings;
        var devices = shell.AudioDevices();
        devices.Insert(0, ("", "Windows default"));
        var displays = Displays.All();
        var display = Displays.Choose(s.Display);
        const string picture = "Picture", sound = "Sound", playback = "Playback", apps = "Apps", general = "VibeCast";

        return
        [
            Switch(picture, MenuIcons.Sun, "Automatic HDR", "Turns Windows HDR on for HDR films and off again afterwards. "
                + (Displays.GetHdr(display.Device).Supported ? "This display supports HDR." : "This display does not report HDR support, so HDR films are converted to normal colour."),
                () => s.AutoHdr, v => s.AutoHdr = v),
            Switch(picture, MenuIcons.Sun, "HDR in YouTube and Netflix", "Turns Windows HDR on while YouTube or Netflix is open, because they only offer HDR films when it is already on. "
                + "The whole screen changes to HDR, so menus and ordinary videos can look a little different.", () => s.StreamingHdr, v => s.StreamingHdr = v),
            Switch(picture, MenuIcons.Film, "Match refresh rate", $"Switches the screen to a rate that shows each film frame evenly. It is at {Displays.CurrentHz(display.Device)} Hz now. "
                + "The screen goes black for a moment when it has to switch. At 120 Hz most films need no switch.", () => s.MatchRefreshRate, v => s.MatchRefreshRate = v),
            Switch(picture, MenuIcons.Chip, "Hardware decoding", "Uses the graphics card to decode video. Turn it off only if a film shows picture errors.", () => s.HardwareDecoding, v => s.HardwareDecoding = v),
            Pick(picture, MenuIcons.Screen, "Screen", "Which display VibeCast uses. Takes effect the next time VibeCast starts.",
                displays.Select(d => (d.Device, $"{d.Name} ({d.Width}×{d.Height})")).ToList(), () => Displays.Choose(s.Display).Device, v => s.Display = v),

            Pick(sound, MenuIcons.Surround, "Dolby Atmos and surround", "Sends Dolby and DTS sound untouched to a TV, soundbar or receiver over HDMI. Choose that for Atmos. "
                + "Decode on this PC for headphones, a DAC or PC speakers. While sound goes to a receiver, its own volume counts. Add it under Receivers to turn it from here.",
                [(false, "Decode on this PC"), (true, "Send to receiver")], () => s.Passthrough, v => s.Passthrough = v),
            Pick(sound, MenuIcons.Sound, "Sound output", "Where the sound goes. For Atmos, choose the HDMI output your TV or receiver is on.",
                devices, () => s.AudioDevice ?? "", v => s.AudioDevice = v.Length > 0 ? v : null),
            Pick(sound, SoundMenu.Icon, "Sound mode for films", "Spreads the sound of Plex films over your surround speakers. The menu of a film changes it while you listen. YouTube, Netflix and the other apps play their own sound, which it can't change.",
                [(SoundMode.Off, "Off"), .. SoundMode.All.Select(m => (m.Id, m.Name))], () => SoundMode.Of(s.FilmSound.Mode)?.Id ?? SoundMode.Off, v => s.FilmSound = s.FilmSound with { Mode = v }),
            Pick(sound, SoundMenu.Icon, "Voices in films", "Makes speech stand out from music and effects, with or without a sound mode.",
                [(0, "Normal"), (1, "Clearer"), (2, "Much clearer")], () => Math.Clamp(s.FilmSound.Voices, 0, 2), v => s.FilmSound = s.FilmSound with { Voices = v }),
            Switch(sound, SoundMenu.Icon, "Night sound for films", "Loud parts are quieter and quiet ones louder, with less bass for the neighbours.", () => s.FilmSound.Night, v => s.FilmSound = s.FilmSound with { Night = v }),
            Switch(sound, SoundMenu.Icon, "Sound modes for Dolby and DTS", MainWindow.DolbyHelp + " Only matters while such sound goes to a receiver.", () => s.ModesForDolby, v => s.ModesForDolby = v),
            Switch(sound, MenuIcons.Surround, "Dolby Atmos in Netflix", "Sets Windows to Dolby Atmos for home theater while Netflix is open, and puts it back afterwards. A website cannot send Dolby untouched, so this is how its Atmos reaches a receiver. "
                + (SpatialSound.Output() is { } output && SpatialSound.Read(output).Supported ? "The sound output Windows uses supports it." : "The sound output Windows uses does not offer it now. It needs a TV or receiver with Atmos on HDMI, and the Dolby Access app."),
                () => s.StreamingAtmos, v => s.StreamingAtmos = v),
            Switch(sound, MenuIcons.Bell, "Menu sounds", "Plays quiet sounds as you move around the menus, through the sound output Windows uses. Films and websites are not affected.", () => s.Sounds, v => s.Sounds = v),

            Switch(playback, MenuIcons.Next, "Play next episode", "Starts the next episode when one ends.", () => s.AutoplayNext, v => s.AutoplayNext = v),
            Pick(playback, MenuIcons.Skip, "Skip length", "How far Left and Right jump during playback.",
                new[] { 5, 10, 15, 30 }.Select(n => (n, $"{n} seconds")).ToList(), () => s.SkipSeconds, v => s.SkipSeconds = v),
            Switch(playback, MenuIcons.Play, "Previews", "Plays a little of the highlighted film or episode in Plex, without sound. It reads the original file, so turn it off if the connection to your server is slow.",
                () => s.Previews, v => s.Previews = v),
            Pick(playback, MenuIcons.Wifi, "Network buffer", "A larger buffer starts a little slower but rides out a weak Wi-Fi connection.",
                [(1500, "Normal"), (4000, "Large"), (10000, "Very large")], () => s.BufferMs switch { <= 1500 => 1500, <= 4000 => 4000, _ => 10000 }, v => s.BufferMs = v),

            .. SubtitleLooks.Options("Subtitles", () => s.Subtitles, shell.SetSubtitles),

            new(apps, MenuIcons.Home, "Arrange the home page", () => "Move apps and rows, hide those you don't use, and bring them back.") { Do = shell.ArrangeHome },
            Switch(apps, MenuIcons.Rows, "Simple YouTube", "Shows YouTube as rows of large pictures, with a preview of the highlighted video. Off shows YouTube's own website.", () => s.SimpleYouTube, v => s.SimpleYouTube = v),
            Switch(apps, MenuIcons.Rows, "Simple Netflix", "Shows Netflix as rows of large pictures, with a description of the highlighted title. Off shows Netflix's own website.", () => s.SimpleNetflix, v => s.SimpleNetflix = v),
            Switch(apps, MenuIcons.Rows, "Simple Crunchyroll", "Shows Crunchyroll as rows of large pictures, with a description of the highlighted series. Off shows Crunchyroll's own website.",
                () => s.SimpleCrunchyroll, v => s.SimpleCrunchyroll = v),
            Switch(apps, MenuIcons.Rows, "Simple Twitch", "Shows Twitch as rows of large pictures, with a preview of the highlighted stream. Off shows Twitch's own website.", () => s.SimpleTwitch, v => s.SimpleTwitch = v),
            Switch(apps, MenuIcons.Rows, "Simple Disney+", "Shows Disney+ as rows of large pictures, read from your Disney+ home page. Off shows Disney+'s own website.", () => s.SimpleDisney, v => s.SimpleDisney = v),
            Switch(apps, MenuIcons.Rows, "Simple Hulu", "Shows Hulu as rows of large pictures, read from your Hulu home page. Off shows Hulu's own website.", () => s.SimpleHulu, v => s.SimpleHulu = v),
            Switch(apps, MenuIcons.Rows, "Simple HBO Max", "Shows HBO Max as rows of large pictures, read from your HBO Max home page. Off shows HBO Max's own website.", () => s.SimpleMax, v => s.SimpleMax = v),
            Switch(apps, MenuIcons.Rows, "Simple Prime Video", "Shows Prime Video as rows of large pictures, read from its home page. Off shows Prime Video's own website.", () => s.SimplePrime, v => s.SimplePrime = v),
            Switch(apps, MenuIcons.Rows, "Simple Apple TV", "Shows Apple TV as rows of large pictures, read from its own pages. Off shows Apple TV's own website.", () => s.SimpleAppleTv, v => s.SimpleAppleTv = v),

            Switch(general, MenuIcons.Update, "Automatic updates", "Fetches new versions of VibeCast and of your plugins when nothing is playing, and puts them in when you exit.", () => s.AutoUpdate, v => s.AutoUpdate = v),
            new(general, MenuIcons.Logo, "Version", () => shell.Updates.Help)
                { Value = () => shell.Updates.Status, Progress = () => shell.Updates.Share, Do = () => { if (shell.Updates.Ready) shell.RestartToUpdate(); else shell.Updates.Check(true); } },
            new(general, MenuIcons.Episodes, "What's new", () => "Shows what each version of VibeCast brought, up to the newest one that is out.") { Do = shell.ShowChanges },
        ];

        Action Saved(Action change) => () => { change(); s.Save(); shell.SettingsChanged(); };

        Option Switch(string group, string icon, string name, string help, Func<bool> get, Action<bool> set) => new(group, icon, name, () => help) { On = get, Do = Saved(() => set(!get())) };

        Option Pick<T>(string group, string icon, string name, string help, List<(T Value, string Name)> all, Func<T> get, Action<T> set) => new(group, icon, name, () => help)
        {
            Choices = () => all.Select(a => a.Name).ToList(), At = () => all.FindIndex(a => Equals(a.Value, get())), Pick = i => Saved(() => set(all[Math.Clamp(i, 0, all.Count - 1)].Value))(),
        };
    }
}
