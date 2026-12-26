using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The audio receivers that were added, a way to add one, and what the volume buttons do.</summary>
public sealed class ReceiversScreen : Screen, ITakesSpeech
{
    SpokenBox? ITakesSpeech.Box => Padding ? _pad.Box : null;
    private readonly IShell _shell;
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = Ui.Label("", 30, bold: true), _level = Ui.Label("", 64, Theming.Accent, true), _help = Ui.Label("", 22, Theming.Dim);
    private readonly LookBorder _detail = new() { CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 30, 34, 34), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Dictionary<MenuItem, ReceiverInfo> _ofItem = new(ReferenceEqualityComparer.Instance);
    private readonly List<ReceiverInfo> _found = [];
    private readonly AddressPad _pad;
    private CancellationTokenSource? _search; // Of the search that runs.
    private bool _adding, _closed;
    private string? _problem;

    public ReceiversScreen(IShell shell)
    {
        _shell = shell;
        _detail.Child = Ui.Stack(_title, _level.Margin(0, 14, 0, 0), _help.Margin(0, 10, 0, 0));
        _pad = new AddressPad(TryAddress, CloseToList) { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 64, SettingsScreen.Side, 0) };
        Children.Add(_list);
        Children.Add(_detail);
        Children.Add(_pad);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Highlighted += _ => Explain();
        InHand.While(this, Explain);
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item => { item.Do(); if (item.Then == Then.Stay) _list.Refresh(); };
        shell.Receivers.Changed += OnChanged;
        Fill(1);
    }

    private Receivers Receivers => _shell.Receivers;
    private ReceiverKind? _filled; // The steps and limits of another kind are other lines.
    private void OnChanged()
    {
        if (!_adding && _filled?.Id != Receivers.Volume.Kind.Id) Fill();
        else _list.Refresh();
    }

    private void Fill(int? index = null)
    {
        var at = index ?? _list.Index;
        _ofItem.Clear();
        _filled = Receivers.Volume.Kind;
        _list.Fill(_adding ? Found() : Everything(), at);
    }

    // ---- The list ----

    private IEnumerable<MenuItem> Everything()
    {
        var s = _shell.Settings;
        yield return MenuItem.Heading("Your receivers");
        foreach (var r in Receivers.All)
        {
            var item = new MenuItem(Receivers.All.Any(o => o != r && o.Title == r.Title) && r.Name.Length > 0 ? $"{r.Title}, {r.Name}" : r.Title, () => Manage(r), Then.Open) { Icon = MenuIcons.Receiver, Value = () => r == Receivers.Current ? Receivers.Status : "Inactive" };
            _ofItem[item] = r;
            yield return item;
        }
        yield return new("Add receiver", Search, Then.Open)
        {
            Icon = MenuIcons.Plus,
            Help = "For receivers by Denon, Marantz, Yamaha (MusicCast), Onkyo, Integra, Pioneer and Emotiva, and for Sonos and many other soundbars, speakers and TVs. It must be turned on and on the same network as this PC.\n\nThe volume is then shown on screen, and the volume buttons of your remote control the receiver.",
        };
        if (Receivers.All.Count == 0) yield break;
        yield return MenuItem.Heading("Volume");
        yield return Choice("Volume buttons control", MenuIcons.Remote, [(0, "Automatic"), (1, "The receiver"), (2, "VibeCast")], () => !s.ReceiverVolume ? 2 : s.ReceiverAlways ? 1 : 0, v => (s.ReceiverVolume, s.ReceiverAlways) = (v != 2, v == 1),
            "Applies to the volume and mute buttons of a Chromecast remote, and of a keyboard while VibeCast is active. Automatic controls the receiver, or only VibeCast's own volume while sound goes to headphones or PC speakers. "
            + "VibeCast's volume has no effect on Dolby and DTS audio that is sent to the receiver unchanged.");
        const string stepHelp = "How much each press changes the volume. Hold the button to keep changing it.", limitHelp = "VibeCast won't go above this volume. The receiver's own remote still can.";
        if (Receivers.Volume.Kind.InDecibels)
        {
            yield return Choice("Volume step", MenuIcons.Sound, [(0.5, "0.5 dB"), (1.0, "1 dB"), (2.0, "2 dB")], () => s.VolumeStep, v => s.VolumeStep = v, stepHelp);
            yield return Choice("Volume limit", MenuIcons.Surround, [(-20.0, "−20 dB"), (-10.0, "−10 dB"), (0.0, "0 dB"), (99.0, "No limit")], () => s.VolumeLimit, v => s.VolumeLimit = v, limitHelp);
            yield break;
        }
        var own = Receivers.Volume.Kind.OwnStep; // It shows its own numbers, and so does the limit.
        if (!own) yield return Choice("Volume step", MenuIcons.Sound, [(1, "1%"), (2, "2%"), (4, "4%")], () => s.VolumeStepPercent, v => s.VolumeStepPercent = v, stepHelp);
        yield return Choice("Volume limit", MenuIcons.Surround, [.. new[] { 50, 60, 70, 80, 90, 100 }.Select(p => (p, own ? $"{Math.Floor(Receivers.Volume.Highest * p / 100)}" : $"{p}%")), (999, "No limit")],
            () => s.VolumeLimitPercent, v => s.VolumeLimitPercent = v, limitHelp);
    }

    private MenuItem Choice<T>(string name, string icon, List<(T Value, string Name)> all, Func<T> get, Action<T> set, string help) where T : notnull
    {
        int At() => all.FindIndex(a => a.Value.Equals(get()));
        void Set(T value)
        {
            set(value);
            _shell.Settings.Save();
            _shell.SettingsChanged();
            _list.Refresh();
        }
        return new(name, () => _shell.ShowMenu(null, () => all.Select((a, i) => new MenuItem(a.Name, () => Set(a.Value), Current: i == At()) { Radio = true }), name), Then.Open)
        {
            Icon = icon, Value = () => At() is >= 0 and var i ? all[i].Name : "", Help = help,
        };
    }

    /// <summary>What there is to do with one receiver.</summary>
    private void Manage(ReceiverInfo r) => _shell.ShowMenu(null, () => Managing(r), r.Title);

    private IEnumerable<MenuItem> Managing(ReceiverInfo r)
    {
        if (r == Receivers.Current)
        {
            yield return new("Volume up", () => Receivers.Turn(1), Then.Stay) { Icon = MenuIcons.Plus, Value = () => Receivers.Status, Help = "Raises the volume by one step." };
            yield return new("Volume down", () => Receivers.Turn(-1), Then.Stay) { Icon = MenuIcons.Minus, Help = "Lowers the volume by one step." };
            yield return new("Mute", Receivers.ToggleMute, Then.Stay) { Icon = MenuIcons.Sound, On = () => Receivers.Volume.Muted };
            var v = Receivers.Volume;
            if (Receivers.HasPower && Receivers.Answers)
                yield return v.On == false ? new("Turn on", () => Receivers.SetPower(true)) { Icon = MenuIcons.Exit, Help = "Turns the receiver on. This may need network standby to be on in the receiver's own settings." }
                    : new("Turn off", () => Receivers.SetPower(false)) { Icon = MenuIcons.Exit, Help = "Puts the receiver into standby." };
            if (Receivers.Answers && v.On != false && v.Kind.Inputs.Count > 0) yield return Pick("Input", MenuIcons.Screen, v.Kind.Inputs, () => v.Input, Receivers.SetInput, "Changes the input of the receiver. Some may not exist on your model.");
            if (Receivers.Answers && v.On != false && v.Kind.Sounds.Count > 0) yield return Pick("Sound mode", MenuIcons.Surround, v.Kind.Sounds, () => v.Sound, Receivers.SetSound, "Changes the sound mode of the receiver. Which ones are available depends on the model and on what is playing.");
        }
        else yield return new("Use this receiver", () => { Receivers.Use(r); Fill(); }) { Icon = MenuIcons.Check, Help = "The volume buttons will control this receiver." };
        if (r.Kind != "emotiva") yield return new("Report how it works", () => Report(r))
        {
            Icon = MenuIcons.About, Help = "Not yet tried on a real one. Opens a form on GitHub. Nothing is sent until you submit it.",
        };
        yield return new("Remove receiver", () => { Receivers.Remove(r); Fill(1); }) { Icon = MenuIcons.Leave, Help = "Removes it from VibeCast. Nothing changes on the receiver." };
    }

    private static void Report(ReceiverInfo r)
    {
        var (title, text) = ($"Receiver: {r.Title}", $"Model: {r.Title}\nVibeCast: {Updates.Version}\n\nVolume and mute work: \nTurning on and off works: \nInput and sound mode work: \nAnything else: \n");
        try { Process.Start(new ProcessStartInfo($"https://github.com/channelcat2/VibeCast/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(text)}") { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { } // No browser.
    }

    private static MenuItem Pick(string name, string icon, IReadOnlyList<ReceiverChoice> all, Func<string?> now, Action<string> set, string help) =>
        new(name, () => { }, Then.Open) { Icon = icon, Help = help, Value = () => all.FirstOrDefault(c => c.Id == now())?.Name ?? now() ?? "", Sub = () => all.Select(c => new MenuItem(c.Name, () => set(c.Id), Current: c.Id == now()) { Radio = true }) };

    // ---- Adding one ----

    private IEnumerable<MenuItem> Found()
    {
        yield return MenuItem.Heading(_search is not null ? "Looking for receivers…" : _found.Count > 0 ? "Receivers on your network" : "None found");
        foreach (var r in _found)
            yield return new(r.Title, () => Add(r), Then.Open)
            {
                Icon = MenuIcons.Receiver, Value = () => Receivers.All.Any(a => a.Address == r.Address) ? "Added" : "Add", Help = $"{(r.Name.Length > 0 ? $"Name: “{r.Name}”. " : "")}Address: {r.Address}. Press OK to add it.",
            };
        if (_search is null) yield return new("Search again", Search, Then.Open) { Icon = MenuIcons.Reload, Help = NotFound };
        yield return new("Enter address", OpenPad, Then.Open) { Icon = MenuIcons.Wifi, Help = "For a receiver that isn't found automatically. You can find the address in the receiver's menu, such as 192.168.1.50." };
        yield return new("Cancel", CloseToList, Then.Open) { Icon = MenuIcons.Previous };
    }

    private const string NotFound = "Check that the receiver is on, and connected to the same network as this PC. Then search again.";

    private async void Search()
    {
        _search?.Cancel();
        var search = _search = new CancellationTokenSource();
        (_adding, _problem) = (true, null);
        _found.Clear();
        Fill(1);
        var (all, wrong) = await Receivers.Find(r => { if (_search != search) return; _found.Add(r); Fill(1); }, ct: search.Token);
        if (_search != search) return;
        _search = null;
        _found.AddRange(all.Where(r => !_found.Contains(r))); // The last ones may still be on their way here.
        _problem = wrong;
        if (_adding) Fill();
    }

    private void Add(ReceiverInfo r)
    {
        Receivers.Add(r);
        CloseToList();
        for (var i = 0; i < _list.Count; i++) if (_ofItem.TryGetValue(_list[i], out var o) && o == r) { _list.Focus(i); break; }
    }

    private void StopSearch() { _search?.Cancel(); _search = null; }

    private void CloseToList()
    {
        StopSearch();
        (_adding, _problem) = (false, null);
        ShowPad(false);
        Fill(1);
    }

    private void OpenPad()
    {
        StopSearch();
        ShowPad(true);
    }

    private bool Padding => _pad.Visibility == Visibility.Visible;
    private void ShowPad(bool on)
    {
        _pad.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _list.Visibility = _detail.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (on) _pad.Open(Receivers.Current?.Address);
    }

    private async Task<string?> TryAddress(string address)
    {
        var (found, wrong) = await Receivers.Find(_ => { }, address);
        if (_closed || !Padding) return null;
        if (found.Count > 0) { Add(found[0]); return null; }
        // It may not say who it is, and still listen.
        _shell.ShowMenu(null, () => ReceiverKind.ByHand.Select(r => new MenuItem(r.Name, () => Add(r with { Address = address, Name = r.Brand })) { Icon = MenuIcons.Receiver, Help = "Adds the receiver at this address. VibeCast then tries to connect to it." }), "Receiver brand");
        return wrong ?? $"No receiver identified itself at {address}. Choose its brand to try anyway.";
    }

    // ---- The explanation ----

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        _level.Visibility = Visibility.Collapsed;
        if (_adding && _problem is not null) { (_title.Text, _help.Text) = ("Couldn't connect", _problem); return; }
        if (!_ofItem.TryGetValue(item, out var r)) { (_title.Text, _help.Text) = (item.Label, InHand.Say(item.Help ?? "")); return; }
        _title.Text = r.Title;
        if (r != Receivers.Current) { _help.Text = InHand.Say("Added, but the volume buttons control another receiver. Press OK to change this or to remove it."); return; }
        _level.Text = Receivers.Status;
        _level.Visibility = Receivers.Answers ? Visibility.Visible : Visibility.Collapsed;
        _help.Text = Receivers.Blocked ? "Another program on this PC is using the receiver connection. VibeCast will keep trying."
            : !Receivers.Answers ? "The receiver isn't responding. Check that it's on and connected to the network, and that network control is on in its own settings. VibeCast will keep trying."
            : (_shell.Settings.ReceiverVolume ? "The volume buttons of your remote control this receiver." : "The volume buttons control this PC's volume.") + $" Address: {r.Address}. {InHand.Say("Press OK to test or remove it.")}";
    }

    // ---- The page ----

    public override void OnShown() { _list.Arrive(-40, 40); if (Receivers.Status == "Not responding") Receivers.Seek(); }
    public override void OnHidden() { if (_adding) CloseToList(); }
    public override void SetActive(bool active) => _list.Active = _pad.Active = active;
    public override void Close()
    {
        _closed = true;
        StopSearch();
        _shell.Receivers.Changed -= OnChanged;
    }

    public override bool OnText(string text) => Padding && _pad.OnText(text);

    public override bool OnNav(Nav key)
    {
        if (Padding)
        {
            if (key != Nav.Back) return _pad.OnNav(key) || key is Nav.Up or Nav.Down;
            ShowPad(false);
            Fill(1);
            return true;
        }
        if (_adding && key == Nav.Back) { CloseToList(); return true; }
        return key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key); // Those go to the next section.
    }
}

/// <summary>Enters a network address with the arrows, or with the digits of a keyboard.</summary>
public sealed class AddressPad : StackPanel
{
    private readonly TextBlock _typed = Ui.Label("", 64, Theming.Accent, true), _status = Ui.Label("", 24, Theming.Dim);
    private readonly ChipRow _digits = new(), _ends = new();
    private readonly Func<string, Task<string?>> _enter;
    private string _address = "";
    private bool _active, _atEnds, _asking;

    public AddressPad(Func<string, Task<string?>> enter, Action cancel, string title = "Receiver address")
    {
        _enter = enter;
        for (var i = 1; i <= 11; i++)
        {
            var c = i == 11 ? "." : (i % 10).ToString();
            _digits.Add(c, () => OnText(c), 28);
        }
        _ends.Add("Connect", Connect, 26);
        _ends.Add("Delete", () => { if (!_asking && _address.Length > 0) { _address = _address[..^1]; Paint(); } }, 26);
        _ends.Add("Cancel", cancel, 26);
        Children.Add(Ui.Label(title, 34, bold: true));
        Children.Add(_typed.Margin(0, 14, 0, 18));
        Children.Add(_digits);
        Children.Add(_ends.Margin(0, 16, 0, 0));
        Children.Add(_status.Margin(0, 20, 0, 0));
        _digits.Clicked += () => Row(false);
        _ends.Clicked += () => Row(true);
    }

    public bool Active { get => _active; set { _active = value; Row(_atEnds); } }
    private void Row(bool ends) { _atEnds = ends; (_digits.Active, _ends.Active) = (_active && !ends, _active && ends); }

    /// <summary>Starts with the part that everything on the same network shares.</summary>
    public void Open(string? like)
    {
        like ??= NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Count > 0)
            .SelectMany(p => p.UnicastAddresses).FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
        _address = like is null ? "" : like[..(like.LastIndexOf('.') + 1)];
        _status.Text = "";
        _digits.Focus(0);
        _ends.Focus(0);
        Row(false);
        Paint();
    }

    internal SpokenBox Box => new(SpokenField.Address, text =>
    {
        if (_asking) return;
        var address = string.Concat(text.Where(c => char.IsAsciiDigit(c) || c == '.'));
        (_address, _status.Text) = (address[..Math.Min(address.Length, 15)], "");
        _ends.Focus(0);
        Row(true);
        Paint();
    });

    private void Paint() => _typed.Text = _address.Length > 0 ? _address : "…";

    public bool OnText(string text)
    {
        if (text.Length != 1 || !(char.IsAsciiDigit(text[0]) || text == ".")) return false;
        if (_asking || _address.Length >= 15) return true;
        _address += text;
        _status.Text = "";
        Paint();
        return true;
    }

    private async void Connect()
    {
        if (_asking) return;
        if (_address.Count(c => c == '.') != 3 || !IPAddress.TryParse(_address, out _)) { _status.Text = "An address has four numbers, such as 192.168.1.50."; return; }
        _asking = true;
        _status.Text = "Connecting…";
        _status.Text = await _enter(_address) ?? "";
        _asking = false;
    }

    public bool OnNav(Nav key)
    {
        if (key is not (Nav.Down or Nav.Up)) return (_atEnds ? _ends : _digits).OnNav(key);
        if (_atEnds == (key == Nav.Down)) return false;
        Row(key == Nav.Down);
        Sounds.Play(Cue.Move);
        return true;
    }
}
