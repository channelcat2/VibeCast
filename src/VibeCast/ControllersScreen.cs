using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The game controllers: which ones are connected, how they look, and which one is behind an adapter.</summary>
public sealed class ControllersScreen : Screen
{
    private const string Report = "Copy a controller report";
    private readonly IShell _shell;
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _picture = new() { Height = 330, Margin = new Thickness(0, 0, 0, 22) };
    private readonly TextBlock _title = Ui.Label("", 30, bold: true), _help = Ui.Label("", 22, Ui.Dim);
    private readonly Border _detail = new() { CornerRadius = new CornerRadius(26), Background = Ui.Panel, Padding = new Thickness(34, 30, 34, 30), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly DispatcherTimer _tryEnds = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly Dictionary<MenuItem, PadInfo> _byItem = [];
    private PadPicture? _drawn;
    private PadStyle _drawnAs;
    private PadInfo? _shown;
    private uint _tried;
    private uint _before;
    private bool _twice, _closed;

    public ControllersScreen(IShell shell)
    {
        _shell = shell;
        _detail.Child = Ui.Stack(_picture, _title, _help.Margin(0, 10, 0, 0));
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Highlighted += _ => Explain();
        InHand.While(this, Explain);
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item => { item.Do(); if (item.Then == Then.Stay) _list.Refresh(); };
        shell.Controllers.Changed += Fill;
        shell.Controllers.Held += OnHeld;
        PadLooks.Changed += Fill;
        _tryEnds.Tick += (_, _) => Try(false);
        Fill();
    }

    private bool Trying => _shell.Controllers.Trying;

    private void Fill()
    {
        if (_closed) return;
        var at = Math.Max(1, _list.Index);
        var all = _shell.Controllers.All;
        if (Trying && all.Count == 0) Try(false);
        _byItem.Clear();
        List<MenuItem> items = [MenuItem.Heading("Connected")];
        foreach (var p in all)
        {
            var item = new MenuItem(p.Name, () => _shell.AskPad(p), Then.Open) { Icon = MenuIcons.Pad, Value = () => PadPicture.NameOf(p.Style) };
            _byItem[item] = p;
            items.Add(item);
        }
        if (all.Count == 0) items.Add(new("None yet", () => { }, Then.Stay) { Icon = MenuIcons.Pad, Help = "Plug one in with a cable or its adapter, or pair it in the Bluetooth settings of Windows. Xbox, PlayStation, Switch and most others work." });
        else items.Add(new("Try the buttons", () => Try(true), Then.Open) { Icon = MenuIcons.Check, Help = "Press any button and see it light up here. Until you are done, the buttons do nothing else." });
        items.Add(MenuItem.Heading("What they do"));
        var s = _shell.Settings;
        items.Add(new("Move through VibeCast", () => { s.PadsMove = !s.PadsMove; s.Save(); _shell.SettingsChanged(); }, Then.Stay)
        {
            Icon = MenuIcons.Pad, On = () => s.PadsMove,
            Help = (PadInHand.Style is { } pad ? $"{PadNames.Of(pad, PadButton.South)} selects, {PadNames.Of(pad, PadButton.East)} goes back, {PadNames.Of(pad, PadButton.North)} shows options, {PadNames.Of(pad, PadButton.Menu)} opens the menu and the logo button goes home."
                : "The lowest of the four buttons selects, the right one goes back, the upper one shows options, Start opens the menu and the logo button goes home.") + " A game keeps the controller to itself. Once this is off, it takes a remote or keyboard to turn it on again.",
        });
        items.Add(new("Keep the Game Bar and Steam away", () =>
        {
            s.LogoAlone = !s.LogoAlone;
            s.Save();
            if (!GameBar.Keep(s, s.LogoAlone && s.PadsMove)) Tell("Not changed", "Windows did not allow it.");
        }, Then.Stay)
        {
            Icon = MenuIcons.Home, On = () => s.LogoAlone,
            Help = "The button with the logo goes to the home page, and opens the menu while you play. With this on, it doesn't open the Xbox Game Bar or Steam as well. "
                + "While VibeCast is in front, or a game it started runs, it turns off Windows' own setting for the Game Bar, and puts it back afterwards. Nothing in Steam is changed.",
        });
        items.Add(MenuItem.Heading("If something is wrong"));
        items.Add(new(Report, Copy, Then.Stay) { Icon = MenuIcons.About, Help = "Copies what Windows says about your controllers and about 8BitDo adapters, so that you can paste it into a message. Without serial numbers, and nothing is sent." });
        _list.Fill(items, Math.Min(at, items.Count - 1));
        Explain();
    }

    private async void Copy()
    {
        var text = await Task.Run(_shell.Controllers.Report);
        if (_closed) return;
        try { Clipboard.SetText(text); Tell("Copied", "Paste it into a message with Ctrl+V."); }
        catch (System.Runtime.InteropServices.COMException) { Tell("Not copied", "Another program is using the clipboard. Try once more."); }
    }

    // ---- Trying the buttons ----

    private void Try(bool on)
    {
        _shell.Controllers.Trying = on;
        _tryEnds.Stop();
        (_tried, _before, _twice) = (0, 0, false);
        if (on) _tryEnds.Start();
        Explain();
    }

    private void OnHeld(PadInfo pad, uint held)
    {
        if (_closed || Visibility != Visibility.Visible) return;
        if (_shown?.Id != pad.Id && held != 0) Draw(pad); // The one in somebody's hands.
        if (_shown?.Id == pad.Id) _drawn?.Light(held);
        if (!Trying) return;
        _tryEnds.Stop();
        _tryEnds.Start();
        // Only once it is let go, or the same press would leave the page too.
        if (held == 0) { if (_twice) Try(false); return; }
        const uint back = 1u << (int)PadButton.East;
        _tried |= held;
        _twice = held == back && _before == back;
        _before = held;
        Explain();
    }

    // ---- The explanation ----

    private void Tell(string title, string help) => (_title.Text, _help.Text) = (title, help);

    private void Draw(PadInfo? pad)
    {
        _shown = pad;
        _picture.Visibility = pad is null ? Visibility.Collapsed : Visibility.Visible;
        if (pad is null || _drawn is not null && _drawnAs == pad.Style) return;
        _picture.Child = _drawn = new PadPicture(_drawnAs = pad.Style);
    }

    private void Explain()
    {
        var all = _shell.Controllers.All;
        var pad = _list.Selected is { } i && _byItem.TryGetValue(i, out var own) ? own : null;
        Draw((Trying ? null : pad) ?? all.FirstOrDefault(p => p.Id == _shown?.Id) ?? all.FirstOrDefault());
        if (Trying)
        {
            var n = System.Numerics.BitOperations.PopCount(_tried);
            var back = PadNames.Of(_drawnAs, PadButton.East);
            Tell("Try the buttons", $"{(n == 0 ? "Press every button. Each one lights up when it arrives." : $"{n} {(n == 1 ? "button works" : "buttons work")}.")}\n\nPress {back} twice when you are done.");
            return;
        }
        if (_list.Selected is not { } item) return;
        if (pad is null) { Tell(item.Label, item.Help ?? ""); return; }
        var (vendor, product) = PadIds.Of(pad.Kind);
        Tell(PadPicture.NameOf(pad.Style), (PadLooks.Chosen(pad.Kind) ? $"You said so. To Windows it is “{pad.Name}”" : $"To Windows it is “{pad.Name}”") + (vendor == 0 ? "." : $", {vendor:X4}:{product:X4}.")
            + (PadIds.MayBeAdapter(pad.Kind) ? " An 8BitDo adapter doesn't say which controller is paired with it, so choose it here once." : "") + "\n\n" + InHand.Say("Press OK if it is another one."));
    }

    // ---- The page ----

    public override void OnShown() { _shell.Controllers.Shown = true; _list.Arrive(-40, 40); }
    public override void OnHidden() { _shell.Controllers.Shown = false; if (Trying) Try(false); }
    public override void SetActive(bool active) => _list.Active = active;

    public override void Close()
    {
        _closed = true;
        _shell.Controllers.Shown = false;
        Try(false);
        _shell.Controllers.Changed -= Fill;
        _shell.Controllers.Held -= OnHeld;
        PadLooks.Changed -= Fill;
    }

    public override bool OnNav(Nav key)
    {
        if (Trying) { if (key is Nav.Back or Nav.Escape) Try(false); return true; }
        return key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key); // Those go to the next section.
    }
}
