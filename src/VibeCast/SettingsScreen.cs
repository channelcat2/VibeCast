using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast;

/// <summary>
/// The settings, in groups, with an explanation of the highlighted one beside them. Left and Right change a setting at once.
/// OK turns a switch, or shows all the choices. The page buttons go from group to group.
/// </summary>
public sealed class SettingsScreen : Screen
{
    private const double Side = 70, Groups = 250, ListWidth = 860, Between = 46;

    /// <summary>One setting. It is a switch, a choice from a list, or a button.</summary>
    private sealed record Option(string Group, string Icon, string Name, Func<string> Help)
    {
        public Func<bool>? On { get; init; }
        public Func<string>? Value { get; init; }
        public Func<List<string>>? Choices { get; init; }
        public Func<int>? At { get; init; }
        public Action<int>? Pick { get; init; }
        /// <summary>What OK does, when there is no choice to make.</summary>
        public Action? Do { get; init; }
        public Func<double?>? Progress { get; init; }
    }

    private readonly IShell _shell;
    private readonly List<Option> _options;
    private readonly Dictionary<MenuItem, Option> _byItem = new(ReferenceEqualityComparer.Instance);
    private readonly MenuList _list = new(62, 24) { Active = false };
    private readonly StackPanel _groups = new() { Width = Groups, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly List<(string Name, int First, TextBlock Text)> _groupNames = [];
    private readonly Border _mark = new() { Width = 5, Height = 30, CornerRadius = new CornerRadius(2.5), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly TranslateTransform _markMove = new();
    private readonly Grid _groupBox;
    private readonly Border _detail = new()
    {
        CornerRadius = new CornerRadius(26), Background = Ui.Panel, Padding = new Thickness(34, 32, 34, 32), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private Option? _shown;
    private string? _updateHelp;

    public SettingsScreen(IShell shell)
    {
        _shell = shell;
        _options = Build(shell);

        var items = new List<MenuItem>();
        foreach (var group in _options.GroupBy(o => o.Group))
        {
            var name = Ui.Label(group.Key, 23, Ui.Dim, true);
            name.Height = 50;
            name.Cursor = Cursors.Hand;
            var first = items.Count;
            name.MouseLeftButtonUp += (_, _) => { shell.FocusContent(); _list.Focus(first); };
            _groupNames.Add((group.Key, first, name));
            _groups.Children.Add(name.Margin(24, 0, 0, 0));
            items.Add(MenuItem.Heading(group.Key));
            foreach (var o in group) items.Add(Line(o));
        }
        _mark.RenderTransform = _markMove;
        _groupBox = new Grid { Children = { _mark, _groups }, Margin = new Thickness(Side, 54, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        _list.HorizontalAlignment = HorizontalAlignment.Left;
        _list.Width = ListWidth;
        _list.Highlighted += item => { if (_byItem.TryGetValue(item, out var o)) Explain(o); };
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item =>
        {
            if (item.Then == Then.Open) { Offer(_byItem[item]); return; }
            item.Do();
            _list.Refresh();
        };
        Children.Add(_groupBox);
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => Arrange(e.NewSize);
        _list.Fill(items, 1);
        shell.Updates.Changed += Updated;
        shell.Remotes.Changed += _list.Refresh;
    }

    /// <summary>While an update arrives this comes several times a second, so the explanation is only drawn again when it changed.</summary>
    private void Updated()
    {
        if (_updateHelp == (_updateHelp = _shell.Updates.Help)) _list.Paint();
        else _list.Refresh();
    }

    /// <summary>Starts at this setting.</summary>
    public SettingsScreen At(string name)
    {
        for (var i = 0; i < _list.Count; i++) if (_list[i].Label == name) _list.Focus(i, moving: false);
        return this;
    }

    /// <summary>On a narrow screen the groups make way, and then the explanation gets smaller.</summary>
    private void Arrange(Size size)
    {
        var groups = size.Width >= 1700;
        _groupBox.Visibility = groups ? Visibility.Visible : Visibility.Collapsed;
        var left = Side + (groups ? Groups : 0);
        var width = Math.Min(ListWidth, size.Width - left - Side - 360 - Between);
        _list.Width = Math.Max(400, width);
        _list.Margin = new Thickness(left, 10, 0, 24);
        _detail.Margin = new Thickness(left + _list.Width + Between, 64, 0, 0);
        _detail.Width = Math.Clamp(size.Width - _detail.Margin.Left - Side, 200, 640);
    }

    private MenuItem Line(Option o)
    {
        MenuItem item;
        if (o.On is { } on) item = new(o.Name, o.Do!, Then.Stay) { Icon = o.Icon, On = on, Adjust = _ => o.Do!() };
        else if (o.Choices is { } choices)
            item = new(o.Name, () => { }, Then.Open) { Icon = o.Icon, Value = () => Now(o), Adjust = by => { var n = choices().Count; o.Pick!((o.At!() + by + n) % n); } };
        else item = new(o.Name, o.Do!, Then.Stay) { Icon = o.Icon, Value = o.Value, Progress = o.Progress };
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
        var group = _groupNames.FindIndex(g => g.Name == o.Group);
        Ui.Animate(_markMove, TranslateTransform.YProperty, group * 50 + 2, 220);
        for (var i = 0; i < _groupNames.Count; i++) _groupNames[i].Text.Foreground = i == group ? Ui.Text : Ui.Dim;

        var fresh = o != _shown;
        _shown = o;
        var icon = MenuIcons.Draw(o.Icon, 38, Ui.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left };
        var s = Ui.Stack(badge, Ui.Label(o.Name, 32, bold: true).Margin(0, 22, 0, 0), Ui.Label(o.Help(), 22, Ui.Dim).Margin(0, 10, 0, 0));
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
    private static readonly Brush Tint = new SolidColorBrush(Color.FromArgb(0x26, 0xE5, 0xA0, 0x0D));

    // ---- The remote ----

    public override void OnShown() => _list.Arrive(-40, 40);
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close()
    {
        _shell.Updates.Changed -= Updated;
        _shell.Remotes.Changed -= _list.Refresh;
    }

    /// <summary>Left and Right never leave the list, so a press too many does nothing.</summary>
    public override bool OnNav(Nav key) => _list.OnNav(key) || key is Nav.Left or Nav.Right;

    // ---- The settings themselves ----

    private static List<Option> Build(IShell shell)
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
                + "Decode on this PC for headphones, a DAC or PC speakers. While sound goes to a receiver, set the volume there.",
                [(false, "Decode on this PC"), (true, "Send to receiver")], () => s.Passthrough, v => s.Passthrough = v),
            Pick(sound, MenuIcons.Sound, "Sound output", "Where the sound goes. For Atmos, choose the HDMI output your TV or receiver is on.",
                devices, () => s.AudioDevice ?? "", v => s.AudioDevice = v.Length > 0 ? v : null),
            Switch(sound, MenuIcons.Bell, "Menu sounds", "Plays quiet sounds as you move around the menus, through the sound output Windows uses. Films and websites are not affected.", () => s.Sounds, v => s.Sounds = v),

            Switch(playback, MenuIcons.Next, "Play next episode", "Starts the next episode when one ends.", () => s.AutoplayNext, v => s.AutoplayNext = v),
            Pick(playback, MenuIcons.Skip, "Skip length", "How far Left and Right jump during playback.",
                new[] { 5, 10, 15, 30 }.Select(n => (n, $"{n} seconds")).ToList(), () => s.SkipSeconds, v => s.SkipSeconds = v),
            Switch(playback, MenuIcons.Play, "Previews", "Plays a little of the highlighted film or episode in Plex, without sound. It reads the original file, so turn it off if the connection to your server is slow.",
                () => s.Previews, v => s.Previews = v),
            Pick(playback, MenuIcons.Wifi, "Network buffer", "A larger buffer starts a little slower but rides out a weak Wi-Fi connection.",
                [(1500, "Normal"), (4000, "Large"), (10000, "Very large")], () => s.BufferMs switch { <= 1500 => 1500, <= 4000 => 4000, _ => 10000 }, v => s.BufferMs = v),

            Switch(apps, MenuIcons.Rows, "Simple YouTube", "Shows YouTube as rows of large pictures, with a preview of the highlighted video. Off shows YouTube's own website.", () => s.SimpleYouTube, v => s.SimpleYouTube = v),
            Switch(apps, MenuIcons.Rows, "Simple Netflix", "Shows Netflix as rows of large pictures, with a description of the highlighted title. Off shows Netflix's own website.", () => s.SimpleNetflix, v => s.SimpleNetflix = v),
            Switch(apps, MenuIcons.Rows, "Simple Crunchyroll", "Shows Crunchyroll as rows of large pictures, with a description of the highlighted series. Off shows Crunchyroll's own website.",
                () => s.SimpleCrunchyroll, v => s.SimpleCrunchyroll = v),
            Switch(apps, MenuIcons.Rows, "Simple Twitch", "Shows Twitch as rows of large pictures, with a preview of the highlighted stream. Off shows Twitch's own website.", () => s.SimpleTwitch, v => s.SimpleTwitch = v),
            new(apps, MenuIcons.Mail, "Sign-in email", () => "The address you last signed in with, offered as one button when you sign in to another service. It stays on this PC, encrypted. Passwords are never kept. Choose it to forget the address.")
                { Value = () => Settings.Unprotect(s.ProtectedEmail) ?? "None yet", Do = Saved(() => s.ProtectedEmail = null) },

            new(general, MenuIcons.Remote, "Remotes", () => "Add the remote of a Chromecast or Google TV, choose what its buttons do, and turn on voice search. The TV's own remote (HDMI-CEC) is there too.")
                { Value = () => shell.Remotes.All switch { [] => "Add one", [var one] => one.Name, var all => $"{all.Count} remotes" }, Do = shell.ShowRemotes },
            Switch(general, MenuIcons.Update, "Automatic updates", "Fetches new versions of VibeCast when nothing is playing, and puts them in when you exit.", () => s.AutoUpdate, v => s.AutoUpdate = v),
            new(general, MenuIcons.Logo, "Version", () => shell.Updates.Help)
                { Value = () => shell.Updates.Status, Progress = () => shell.Updates.Share, Do = () => { if (shell.Updates.Ready) shell.RestartToUpdate(); else shell.Updates.Check(); } },
            new(general, MenuIcons.Episodes, "What's new", () => "Shows what each version of VibeCast brought.") { Do = shell.ShowChanges },
            new(general, MenuIcons.Leave, "Sign out of Plex", () => "Removes your Plex sign-in from this PC.") { Do = shell.SignOut },
        ];

        Action Saved(Action change) => () => { change(); s.Save(); shell.SettingsChanged(); };

        Option Switch(string group, string icon, string name, string help, Func<bool> get, Action<bool> set) => new(group, icon, name, () => help) { On = get, Do = Saved(() => set(!get())) };

        Option Pick<T>(string group, string icon, string name, string help, List<(T Value, string Name)> all, Func<T> get, Action<T> set) => new(group, icon, name, () => help)
        {
            Choices = () => all.Select(a => a.Name).ToList(), At = () => all.FindIndex(a => Equals(a.Value, get())), Pick = i => Saved(() => set(all[Math.Clamp(i, 0, all.Count - 1)].Value))(),
        };
    }
}
