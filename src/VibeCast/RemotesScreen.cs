using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The remotes that are paired, a way to add one, what their buttons do, and a drawing that lights up as they are pressed.</summary>
public sealed class RemotesScreen : Screen
{
    private readonly IShell _shell;
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly RemoteDrawing _drawing = new();
    private readonly TextBlock _title = Ui.Label("", 30, bold: true), _help = Ui.Label("", 22, Theming.Dim);
    private readonly LookBorder _detail = new() { CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 30, 34, 30), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly DispatcherTimer _tryEnds = new() { Interval = TimeSpan.FromSeconds(45) };
    private readonly HashSet<RemoteButton> _tried = [];
    private readonly DispatcherTimer _learnEnds = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool _adding, _pairing, _learning, _works;
    private int _learnAt;
    private string? _problem;
    private RemoteButton? _before;
    private bool _twice;
    private long _pressed;

    public RemotesScreen(IShell shell)
    {
        _shell = shell;
        var text = Ui.Stack(_title, _help.Margin(0, 10, 0, 0)).Margin(36, 6, 0, 0);
        DockPanel.SetDock(_drawing, Dock.Left);
        _detail.Child = new DockPanel { Children = { _drawing, text } };
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Highlighted += _ => Explain();
        InHand.While(this, Explain);
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item => { item.Do(); if (item.Then == Then.Stay) _list.Refresh(); };
        shell.Remotes.Changed += OnChanged;
        shell.Remotes.Helper.Changed += _list.Refresh;
        shell.RemoteActions.Seen += OnButton;
        shell.Voice.Level += OnLevel;
        shell.Speech.Changed += _list.Refresh;
        shell.OtherRemotes.Caught += OnCaught;
        shell.OtherRemotes.Works += OnWorks;
        shell.OtherRemotes.Cancelled += StopLearning;
        _learnEnds.Tick += (_, _) => StopLearning();
        _tryEnds.Tick += (_, _) => Try(false);
        Fill(1);
    }

    // ---- The list ----

    private void Fill(int? index = null)
    {
        var at = index ?? _list.Index;
        _list.Fill(_adding ? Found() : _learning ? Awaited() : Everything(), at);
    }

    private IEnumerable<MenuItem> Everything()
    {
        var s = _shell.Settings;
        yield return MenuItem.Heading("Your remotes");
        foreach (var r in _shell.Remotes.All)
            yield return new(r.Name, () => Manage(r), Then.Open)
            {
                Icon = MenuIcons.Remote, Value = () => r.Status,
                Help = $"{Heard(r)} {(r.HasVoice == false ? "It has no microphone VibeCast can use." : "")} Press OK to repair or remove it.",
            };
        yield return new("Add remote", Add, Then.Open) { Icon = MenuIcons.Plus, Help = "For Chromecast, Google TV and similar remotes. Takes about ten seconds. Pair other Bluetooth remotes in Windows: Settings, Bluetooth & devices." };
        if (_shell.Remotes.All.Count > 0)
        {
            yield return new("Test buttons", () => Try(true), Then.Open) { Icon = MenuIcons.Check, Help = "Press any button and it lights up here. The buttons don't control VibeCast during the test." };
            yield return new(AllButtons, AskHelper, Then.Open) { Icon = MenuIcons.Chip, Value = () => Helper.Status, Help = AboutHelper() };
            if (_shell.Remotes.HasReport)
                yield return new(CopyReport, Copy, Then.Open) { Icon = MenuIcons.About, Help = "For when some buttons don't work. Copies the signals received from the remote during the test, so you can paste them into a message. It doesn't include audio or anything you typed." };
            yield return MenuItem.Heading("Button actions");
            yield return Choice("YouTube button", MenuIcons.Play, () => s.YouTubeButton, v => s.YouTubeButton = v);
            yield return Choice("Netflix button", MenuIcons.Film, () => s.NetflixButton, v => s.NetflixButton = v);
            yield return Choice("Input button", MenuIcons.Screen, () => s.InputButton, v => s.InputButton = v);
            yield return Choice("Power button", MenuIcons.Exit, () => s.PowerButton, v => s.PowerButton = v);
            yield return MenuItem.Heading("When VibeCast is closed");
            yield return new("Home opens VibeCast", () => { s.HomeStarts = !s.HomeStarts; Save(); }, Then.Stay)
            {
                Icon = MenuIcons.Home, On = () => s.HomeStarts, Value = NeedsHelper,
                Help = "Press Home on the remote and VibeCast starts. The helper listens for the remote while VibeCast is closed, and only for this button. " + HelperFirst,
            };
            yield return new(Waking, () => { s.RemoteWakes = !s.RemoteWakes; Save(); }, Then.Stay)
            {
                Icon = MenuIcons.Remote, On = () => s.RemoteWakes, Value = NeedsHelper,
                Help = "Any button wakes the PC from sleep, if its Bluetooth adapter has power then. It can't wake a PC that is shut down or hibernating. " + HelperFirst,
            };
            yield return MenuItem.Heading("Microphone");
            yield return new("Voice search", () => SetVoice(!s.VoiceSearch), Then.Stay)
            {
                Icon = MenuIcons.Microphone, On = () => s.VoiceSearch, Value = () => s.VoiceSearch && !_shell.Speech.Ready ? _shell.Speech.Status : "",
                Help = "Hold the microphone button and say a title, or “open Netflix”, “pause”, “cats on YouTube”. Speech is processed on this PC and never sent anywhere. "
                    + "Turning it on downloads 190 MB once. It understands English.",
            };
        }
        yield return MenuItem.Heading("Other remotes");
        if (Remotes.HasFlirc())
            yield return new("FLIRC", () => { }, Then.Stay) { Icon = MenuIcons.Remote, Value = () => "Connected", Help = "It works without any setup. If a button does nothing, choose Assign a button." };
        yield return new(AssignOne, Learn, Then.Open) { Icon = MenuIcons.Plus, Help = "For a remote button that does nothing yet. Press it, then choose what it does. Works with infrared, USB, Bluetooth and air mouse remotes." };
        foreach (var b in s.RemoteButtons)
            yield return new(OtherRemotes.Name(b.Id), () => Choose(b.Id), Then.Open) { Icon = MenuIcons.Remote, Value = () => NameOf((ButtonAction)b.Action), Help = "Press OK to choose something else, or to remove it." };
        yield return MenuItem.Heading("TV remote");
        (int Input, string Name)[] inputs = [(Cec.Automatic, "Automatic"), (1, "HDMI 1"), (2, "HDMI 2"), (3, "HDMI 3"), (4, "HDMI 4"), (Cec.Off, "Off")];
        yield return Pick("TV remote (HDMI-CEC)", MenuIcons.Remote, [.. inputs.Select(i => (i.Input, i.Name))], () => s.CecInput < 0 ? Cec.Off : s.CecInput, v => s.CecInput = v,
            "Uses the TV's own remote. If the adapter is on a different TV input than the picture, choose the input that shows VibeCast.");
    }

    private static string Heard(Remote r) => r.Pressed ? "The buttons are working." : r.Connected
        ? "No button press has been received yet. If nothing changes here when you press one, turn on “Enable all buttons”." : "It wakes up when you press a button.";

    private MenuItem Choice(string name, string icon, Func<ButtonAction> get, Action<ButtonAction> set) => Pick(name, icon, RemoteActions.Choices, get, set,
        "Press OK to choose what it does.");

    private MenuItem Pick<T>(string name, string icon, List<(T Value, string Name)> all, Func<T> get, Action<T> set, string help) where T : notnull
    {
        int At() => all.FindIndex(a => a.Value.Equals(get()));
        void Set(int i) { set(all[i].Value); Save(); }
        return new(name, () => _shell.ShowMenu(null, () => all.Select((a, i) => new MenuItem(a.Name, () => { Set(i); _list.Refresh(); }, Current: i == At()) { Radio = true }), name), Then.Open)
        {
            Icon = icon, Value = () => At() is >= 0 and var i ? all[i].Name : "", Help = help,
        };
    }

    private void Save() { _shell.Settings.Save(); _shell.SettingsChanged(); }

    private void SetVoice(bool on)
    {
        _shell.Settings.VoiceSearch = on;
        Save();
        if (on) _shell.Speech.Fetch();
    }

    // ---- Buttons of other remotes ----

    private const string AssignOne = "Assign a button";
    private static string NameOf(ButtonAction a) => RemoteActions.AllChoices.FirstOrDefault(c => c.Do == a).Name ?? "";

    private IEnumerable<MenuItem> Awaited()
    {
        yield return MenuItem.Heading(AssignOne);
        yield return new("Cancel", StopLearning, Then.Open) { Icon = MenuIcons.Previous };
    }

    private void Learn()
    {
        (_learning, _works, _learnAt) = (true, false, _list.Index);
        _shell.OtherRemotes.Learning = true;
        _learnEnds.Stop();
        _learnEnds.Start();
        Fill(1);
        Explain();
    }

    private void StopLearning()
    {
        if (!_learning) return;
        _learning = false;
        _learnEnds.Stop();
        _shell.OtherRemotes.Learning = false;
        if (!_closed) { Fill(_learnAt); Explain(); }
    }

    private void OnWorks()
    {
        _works = true;
        _learnEnds.Stop();
        _learnEnds.Start();
        Explain();
    }

    private void OnCaught(string id) { StopLearning(); if (!_closed) Choose(id); }

    private void Choose(string id)
    {
        var now = _shell.Settings.RemoteButtons.FirstOrDefault(b => b.Id == id);
        void Set(ButtonAction? a) { _shell.OtherRemotes.Assign(id, a); Fill(); }
        _shell.ShowMenu(null, () =>
        [
            .. RemoteActions.AllChoices.Select(c => new MenuItem(c.Name, () => Set(c.Do), Current: now?.Action == (int)c.Do) { Radio = true }),
            .. now is null ? Array.Empty<MenuItem>() : [new("Remove", () => Set(null)) { Icon = MenuIcons.Leave, Help = "The button does what it did before." }],
        ], OtherRemotes.Name(id));
    }

    // ---- The helper ----

    private const string Waking = "Remote wakes the PC", HelperFirst = "Requires “Enable all buttons” to be on and up to date.";
    private string NeedsHelper() => !Helper.Installed ? "Helper required" : Helper.Old ? "Update helper" : "";
    private const string AllButtons = "Enable all buttons";
    private RemoteHelper Helper => _shell.Remotes.Helper;
    private const string Replug = "Unplug the PC's Bluetooth adapter and plug it back in. If it is built in, restart the PC: choose Restart, not Shut down.";

    private string AboutHelper() => !Helper.Installed
        ? "Windows ignores the buttons of many Chromecast remotes, although the microphone works. A small helper can read them. Only turn it on if your buttons don't work.\n\n"
            + "It adds a Windows service and makes Windows show the content of Bluetooth messages in its internal log. While it is on, other programs that run as administrator could read this data, "
            + "including what you type on a Bluetooth keyboard. VibeCast only uses the remote's button presses and saves nothing. It also opens VibeCast when you press Home, and lets the remote wake the PC. For this, it keeps running while VibeCast is closed, unless you turn off “Home opens VibeCast”. Turning the helper off undoes all of it."
        : Helper.Old ? "This version of VibeCast includes an updated helper. With it, Home opens VibeCast when it's closed, and the remote can wake the PC from sleep. For this, it keeps running while VibeCast is closed. Press OK to update it. Windows asks for your permission."
        : Helper.NeedsRestart ? Replug + " Then test the buttons."
        : "The helper reads the button presses that Windows ignores. Press OK to turn it off.";

    private void AskHelper()
    {
        if (!Helper.Installed || Helper.Old)
            _shell.ShowMenu(null, () =>
            [
                new("Cancel", () => { }) { Icon = MenuIcons.Previous, Help = "Makes no changes." },
                new(Helper.Old ? "Update helper" : "Turn on", () => ChangeHelper(true)) { Icon = MenuIcons.Check, Help = "Programs running as administrator can then read Bluetooth keyboard input. Windows asks for your permission." },
            ], AllButtons);
        else
            _shell.ShowMenu(null, () =>
            [
                new("Cancel", () => { }) { Icon = MenuIcons.Check, Help = Helper.NeedsRestart ? Replug : "Makes no changes." },
                new("Turn off", () => ChangeHelper(false)) { Icon = MenuIcons.Leave, Help = "Removes the service and restores the Windows settings. Windows asks for your permission." },
            ], AllButtons);
    }

    private async void ChangeHelper(bool on)
    {
        (_shell.Settings.HelperAsked, var asked) = (RemoteHelper.Newest, _shell.Settings.HelperAsked); // Decided here, so nobody is asked again. See HelperOffer.
        if (asked != RemoteHelper.Newest) _shell.Settings.Save();
        var wrong = on ? await Helper.TurnOn() : await Helper.TurnOff();
        if (_closed) return;
        Fill();
        if (wrong is not null) Tell(on ? "Couldn't turn on the helper" : "Couldn't remove the helper", wrong);
        else if (on && !Helper.NeedsRestart) Tell("Helper updated", "You don't need to unplug anything.");
        else if (on) Tell("Action needed", Replug + "\n\nThen come back and test the buttons.");
        else Tell("Helper turned off", "The helper has been removed. To make Windows hide Bluetooth messages again right away: " + Replug);
    }

    /// <summary>What there is to do with one remote.</summary>
    private void Manage(Remote r) => _shell.ShowMenu(null, () =>
    [
        new("Cancel", () => { }) { Icon = MenuIcons.Check, Help = "Makes no changes." },
        new("Repair pairing", () => Repair(r), Then.Open) { Icon = MenuIcons.Reload, Help = "Removes the old Windows pairing, then looks for the remote again. Hold Back and Home when asked." },
        new("Remove remote", () => Forget(r)) { Icon = MenuIcons.Leave, Help = "Unpairs it from this PC. You can add it again at any time." },
    ], r.Name);

    private async void Forget(Remote r)
    {
        if (!await _shell.Remotes.Forget(r)) Tell("Couldn't remove the remote", "Remove it in Windows: Settings, Bluetooth & devices.");
        else Fill(1);
    }

    // ---- Adding one ----

    private IEnumerable<MenuItem> Found()
    {
        yield return MenuItem.Heading(_pairing ? "Connecting…" : _shell.Remotes.Scanning ? "Looking for remotes…" : "Add remote");
        if (!_pairing)
        {
            foreach (var n in _shell.Remotes.Nearby)
                yield return new(n.Name, () => Pair(n), Then.Open)
                {
                    Icon = MenuIcons.Remote,
                    Value = () => n.Action == RemotePairingAction.Repair ? "Repair pairing" : "Connect",
                    Help = n.Action == RemotePairingAction.Repair ? "Windows already knows this remote, but it is disconnected. Press OK to remove the pairing and connect again." : "",
                };
            if (!_shell.Remotes.Scanning) yield return new("Search again", Add, Then.Open) { Icon = MenuIcons.Reload };
        }
        yield return new("Cancel", StopAdding, Then.Open) { Icon = MenuIcons.Previous };
    }

    private async void Add()
    {
        (_adding, _pairing, _problem) = (true, false, null);
        _drawing.Show(RemoteButton.Back, RemoteButton.Home);
        Fill(1);
        var wrong = await _shell.Remotes.Scan();
        if (!_adding) { _shell.Remotes.StopScan(); return; }
        _problem = wrong;
        Fill(1);
    }

    private void StopAdding()
    {
        _adding = _pairing = false;
        _shell.Remotes.StopScan();
        _drawing.Show();
        Fill(1);
    }

    private async void Pair(NearbyRemote found)
    {
        if (_pairing) return;
        if (found.Action == RemotePairingAction.Repair)
        {
            if (_shell.Remotes.All.FirstOrDefault(r => r.Address == found.Address) is { } old) Repair(old);
            else Add();
            return;
        }
        _pairing = true;
        Fill(1);
        var wrong = await _shell.Remotes.Pair(found);
        if (!_pairing) return; // Cancelled, or the page is gone.
        _pairing = false;
        if (wrong is not null) { _problem = wrong; Fill(1); return; }
        StopAdding();
        // Straight on to the buttons, which is the only way to know that they arrive.
        for (var i = 0; i < 50 && _shell.Remotes.All.All(r => r.Address != found.Address) && !_closed; i++) await Task.Delay(100);
        if (!_closed) Try(true);
    }

    /// <summary>Only a choice of Repair pairing removes a bond. Start a new scan afterwards, as the old advertisement may no longer be valid.</summary>
    private async void Repair(Remote remote)
    {
        if (_pairing || _closed) return;
        (_adding, _pairing, _problem) = (true, true, null);
        _shell.Remotes.StopScan();
        _drawing.Show(RemoteButton.Back, RemoteButton.Home);
        Fill(1);
        var removed = await _shell.Remotes.Forget(remote);
        if (!_pairing || _closed) return;
        _pairing = false;
        if (!removed)
        {
            _problem = "Windows couldn't remove the old pairing. Remove the remote in Windows: Settings, Bluetooth & devices, then search again.";
            Fill(1);
            return;
        }
        Add();
    }

    // ---- Trying the buttons ----

    private const string CopyReport = "Copy button report";

    private void Copy()
    {
        try { Clipboard.SetText(_shell.Remotes.Report()); Tell("Copied", "Paste it into a message with Ctrl+V."); }
        catch (System.Runtime.InteropServices.COMException) { Tell("Not copied", "Another program is using the clipboard. Try again."); }
    }

    private void Try(bool on)
    {
        var was = Trying;
        _shell.RemoteActions.Trying = on;
        _shell.Remotes.Examine(on);
        _tryEnds.Stop();
        (_before, _problem, _twice) = (null, null, false);
        if (was && !on && Environment.TickCount64 - _tryBegan > TestMs) _shell.Remotes.Tested(_tried.Count > 0 || _spoke);
        if (on) { _tried.Clear(); _spoke = false; _tryBegan = Environment.TickCount64; _tryEnds.Start(); }
        _drawing.Show();
        if (was && !on && !_closed) Fill(); // With the report.
        Explain();
    }

    private const int TestMs = 10000; // Shorter ones say nothing about the remote.
    private long _tryBegan;
    private bool _spoke;
    private bool Trying => _shell.RemoteActions.Trying;

    private void OnButton(RemoteButton b, bool down)
    {
        _drawing.Light(b, down);
        if (!Trying) return;
        // Only once it is let go, so that Windows' own message about the same press doesn't leave the page.
        if (!down) { if (_twice && b == RemoteButton.Back) Try(false); return; }
        _tryEnds.Stop();
        _tryEnds.Start();
        _tried.Add(b);
        _pressed = Environment.TickCount64;
        _twice = b == RemoteButton.Back && _before == RemoteButton.Back;
        _before = b;
        Explain();
    }

    private void OnLevel(double level) { if (!Trying) return; _spoke = true; _drawing.Loud(level); }

    private void OnChanged()
    {
        // The only remote in sight that is surely a Chromecast's is the one somebody is holding.
        if (_adding && !_pairing && _shell.Remotes.Scanning && _shell.Remotes.Nearby.Where(n => n.Known).ToList() is [var one] && RemotePairing.Automatic(one.Action, one.Known, one.Signal)) { Pair(one); return; }
        Fill();
    }

    // ---- The explanation ----

    private void Tell(string title, string help) => (_title.Text, _help.Text) = (title, help);

    private void Explain()
    {
        // The drawing is of Google's remote, and says nothing about another one.
        _drawing.Visibility = _learning || !_adding && !Trying && (_list.Selected?.Label is { } l && (l is AssignOne or "FLIRC" || l.StartsWith("TV remote") || _shell.Settings.RemoteButtons.Any(b => OtherRemotes.Name(b.Id) == l))) ? Visibility.Collapsed : Visibility.Visible;
        if (Trying)
        {
            Tell("Test buttons", _tried.Count == 0 ? "Press every button, and talk into the microphone. Each one lights up when it's detected.\n\nPress Back twice when you are done, or Esc on a keyboard."
                : $"{_tried.Count} {(_tried.Count == 1 ? "button works" : "buttons work")}.\n\nPress Back twice when you are done, or Esc on a keyboard.");
            return;
        }
        if (_learning)
        {
            Tell("Press the button", (_works ? "That button already works. Press another one." : "Press the button on your remote that you want to assign.")
                + "\n\nIf nothing happens, Windows doesn't receive the button.\n\nPress Esc on a keyboard to cancel. Otherwise this ends after 30 seconds.");
            return;
        }
        if (_adding)
        {
            if (_problem is not null) Tell("Couldn't connect", _problem);
            else if (_pairing) Tell("Connecting…", "Keep the remote near the PC.");
            else Tell("Hold Back and Home", "Hold both buttons together until the light on the remote blinks. VibeCast then connects automatically.\n\nIf the remote is paired with a Chromecast, it will be disconnected from it. To use it there again, pair it with the Chromecast again.");
            return;
        }
        if (_list.Selected is not { } item) return;
        Tell(item.Label, item.Label.StartsWith("TV remote") ? item.Help + " " + _shell.CecStatus : item.Label == AllButtons ? InHand.Say(AboutHelper())
            : item.Label == Waking && Helper.Wakers == 0 ? "Windows says that this remote can't wake this PC. Another Bluetooth adapter may be able to." : InHand.Say(item.Help ?? ""));
        _drawing.Show(item.Label switch
        {
            "YouTube button" => [RemoteButton.YouTube], "Netflix button" => [RemoteButton.Netflix], "Input button" => [RemoteButton.Input], "Power button" => [RemoteButton.Power],
            "Voice search" => [RemoteButton.Voice], "Home opens VibeCast" => [RemoteButton.Home], _ => [],
        });
    }

    // ---- The page ----

    public override void OnShown() => _list.Arrive(-40, 40);
    public override void OnHidden() { StopLearning(); if (_adding) StopAdding(); if (Trying) Try(false); }
    public override void SetActive(bool active) => _list.Active = active;

    private bool _closed;
    public override void Close()
    {
        _closed = true;
        StopLearning();
        _shell.OtherRemotes.Caught -= OnCaught;
        _shell.OtherRemotes.Works -= OnWorks;
        _shell.OtherRemotes.Cancelled -= StopLearning;
        _adding = _pairing = false;
        _shell.Remotes.StopScan();
        Try(false);
        _shell.Remotes.Changed -= OnChanged;
        _shell.Remotes.Helper.Changed -= _list.Refresh;
        _shell.RemoteActions.Seen -= OnButton;
        _shell.Voice.Level -= OnLevel;
        _shell.Speech.Changed -= _list.Refresh;
    }

    public override bool OnNav(Nav key)
    {
        // A button Windows passes on by itself comes right with the press that was counted already. Anything else is a keyboard.
        if (Trying) { if (key is Nav.Back or Nav.Escape && Environment.TickCount64 - _pressed > 600) Try(false); return true; }
        if (_learning) { if (key is Nav.Back or Nav.Escape) StopLearning(); return true; }
        if (_adding && key == Nav.Back) { StopAdding(); return true; }
        return key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key); // Those go to the next section.
    }
}

/// <summary>A drawing of Google's remote. Its buttons glow when they are pressed, or to point them out.</summary>
public sealed class RemoteDrawing : Viewbox
{
    private static readonly Brush Body = Frozen(Color.FromRgb(0xE9, 0xEA, 0xEC)), Key = Frozen(Color.FromRgb(0xCF, 0xD2, 0xD7)), Ink = Frozen(Color.FromRgb(0x4A, 0x4F, 0x58));
    private readonly Canvas _canvas = new() { Width = 170, Height = 560 };
    private readonly Dictionary<RemoteButton, Shape> _keys = [];
    private readonly HashSet<RemoteButton> _down = [], _seen = [];
    private RemoteButton[] _shown = [];
    private readonly Ellipse _loud = new() { Width = 46, Height = 46, Stroke = Theming.Accent, StrokeThickness = 4, Opacity = 0 };

    public RemoteDrawing()
    {
        (Height, VerticalAlignment, Child) = (560, VerticalAlignment.Top, _canvas);
        Put(new Rectangle { Width = 150, Height = 556, RadiusX = 75, RadiusY = 75, Fill = Body }, 10, 2);
        // The ring is four arcs around OK.
        Put(new Ellipse { Width = 128, Height = 128, Fill = Key }, 21, 22);
        Arc(RemoteButton.Up, 225); Arc(RemoteButton.Right, 315); Arc(RemoteButton.Down, 45); Arc(RemoteButton.Left, 135);
        Round(RemoteButton.Ok, 85, 86, 66, "");
        Round(RemoteButton.Back, 53, 200, 46, "M13 6L7 12 13 18M7.5 12H18");
        Round(RemoteButton.Voice, 117, 200, 46, MenuIcons.Microphone);
        Round(RemoteButton.Home, 53, 262, 46, MenuIcons.Home);
        Round(RemoteButton.Mute, 117, 262, 46, "M4 9.5V14.5H8L13 19V5L8 9.5ZM16.5 9.5L21 14.5M21 9.5L16.5 14.5");
        Pill(RemoteButton.YouTube, 53, 324, "YouTube");
        Pill(RemoteButton.Netflix, 117, 324, "Netflix");
        Round(RemoteButton.Power, 53, 386, 46, MenuIcons.Exit);
        Round(RemoteButton.Input, 117, 386, 46, "M3 5H21V19H3ZM8 12H16M13 9L16 12 13 15");
        // On the side of the real one.
        Add(RemoteButton.VolumeUp, new Rectangle { Width = 10, Height = 44, RadiusX = 5, RadiusY = 5 }, 160, 150);
        Add(RemoteButton.VolumeDown, new Rectangle { Width = 10, Height = 44, RadiusX = 5, RadiusY = 5 }, 160, 200);
        Put(_loud, 94, 177);
        Paint();
    }

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private void Put(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); _canvas.Children.Add(e); }
    private void Add(RemoteButton b, Shape s, double x, double y) { _keys[b] = s; Put(s, x, y); }

    private void Round(RemoteButton b, double x, double y, double size, string icon)
    {
        Add(b, new Ellipse { Width = size, Height = size }, x - size / 2, y - size / 2);
        if (icon.Length > 0) Put(MenuIcons.Draw(icon, 22, Ink), x - 11, y - 11);
    }

    private void Pill(RemoteButton b, double x, double y, string name)
    {
        Add(b, new Rectangle { Width = 58, Height = 34, RadiusX = 17, RadiusY = 17 }, x - 29, y - 17);
        var t = Ui.Label(name, 12.5, Ink, true);
        (t.Width, t.TextAlignment, t.TextTrimming) = (58, TextAlignment.Center, TextTrimming.None);
        Put(t, x - 29, y - 9.5);
    }

    private void Arc(RemoteButton b, double from)
    {
        Point At(double angle, double r) => new(85 + r * Math.Cos(angle * Math.PI / 180), 86 + r * Math.Sin(angle * Math.PI / 180));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(At(from + 2, 64), true, true);
            c.ArcTo(At(from + 88, 64), new Size(64, 64), 0, false, SweepDirection.Clockwise, true, false);
            c.LineTo(At(from + 86, 37), true, false);
            c.ArcTo(At(from + 4, 37), new Size(37, 37), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        Add(b, new Path { Data = g }, 0, 0);
    }

    /// <summary>Points out these buttons, and forgets which ones were pressed.</summary>
    public void Show(params RemoteButton[] buttons) { _shown = buttons; _seen.Clear(); Paint(); }

    public void Light(RemoteButton b, bool down)
    {
        if (down) { _down.Add(b); _seen.Add(b); _lit[b] = Environment.TickCount64; }
        else if (_lit.GetValueOrDefault(b) is var since && Environment.TickCount64 - since is >= 0 and < ShortestMs and var lit) { Dim(b, since, (int)(ShortestMs - lit)); return; }
        else _down.Remove(b);
        Paint();
    }

    private const int ShortestMs = 250;
    private readonly Dictionary<RemoteButton, long> _lit = [];
    /// <summary>Some buttons, such as Back, say that they were let go in the same moment, too short to see.</summary>
    private async void Dim(RemoteButton b, long since, int ms)
    {
        await Task.Delay(ms);
        if (_lit.GetValueOrDefault(b) != since) return; // Pressed again.
        _down.Remove(b);
        Paint();
    }

    public void Loud(double level)
    {
        _loud.Opacity = level > 0 ? 0.9 : 0;
        _loud.StrokeThickness = 3 + level * 9;
    }

    private void Paint()
    {
        foreach (var (b, s) in _keys)
        {
            s.Fill = _down.Contains(b) || _shown.Contains(b) ? Theming.Accent : b == RemoteButton.Ok ? Body : Key;
            (s.Stroke, s.StrokeThickness) = (_seen.Contains(b) ? Theming.Accent : null, 3); // Worked before.
        }
    }
}
