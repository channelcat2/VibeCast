using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Connects to a VibeCast server. It is found by itself, asks for a code unless this is the first VibeCast there, and then for who is using it.</summary>
public sealed class JoinScreen : Screen
{
    private readonly IShell _shell;
    private readonly ServerLink _link;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<ServerClient> _found = [];
    private Screen? _step;
    private Action? _back;
    private bool _closed;

    public JoinScreen(IShell shell)
    {
        (_shell, _link) = (shell, shell.Link);
        if (_link.Joined) Who(); else Look();
    }

    private void Show(Screen step, Action? back = null)
    {
        if (_closed) return;
        _step?.Close();
        Children.Clear();
        (_step, _back) = (step, back);
        step.SetActive(true);
        Children.Add(step);
        Ui.Animate(step, OpacityProperty, 1, 240, 0);
    }

    // ---- Which server ----

    private async void Look()
    {
        var turn = new ChoicesScreen("Looking for a VibeCast server…", "On your home network. This takes a few seconds.");
        turn.Add("Type its address", MenuIcons.Wifi, Type);
        Show(turn);
        List<(ServerClient Client, ServerHello Hello)> all;
        try { all = await _link.Find(_stop.Token); }
        catch (Exception e) when (ServerLink.IsNetwork(e) || e is System.Net.NetworkInformation.NetworkInformationException) { all = []; }
        _found.AddRange(all.Select(f => f.Client));
        if (_closed || _step != turn) return;
        var next = all.Count > 0
            ? new ChoicesScreen("Connect to a VibeCast server", "Everybody who connects to it has a name and an icon there, and sees who else is on.")
            : new ChoicesScreen("No VibeCast server found", "It runs on a NAS or another PC that is always on, and has to be on the same network. How to set one up: channelcat2.github.io/VibeCast/server");
        foreach (var (client, hello) in all) next.Add(hello.Title, SettingsScreen.ServerIcon, () => Choose(client, hello));
        next.Add("Look again", MenuIcons.Reload, Look);
        next.Add("Type its address", MenuIcons.Wifi, Type);
        Show(next);
    }

    private void Type()
    {
        var status = Ui.Label("Such as 192.168.1.20, or the name of the computer it runs on.", 24, Ui.Dim, maxWidth: 1100);
        var busy = false;
        async void Try(string typed)
        {
            if (busy) return;
            if (HomeNetwork.Address(typed.Trim(), ServerClient.Port) is not { } address) { status.Text = "That is not an address."; return; }
            busy = true;
            status.Text = "Asking…";
            var there = await ServerLink.Try(address, _stop.Token);
            busy = false;
            if (_closed) { there?.Client.Dispose(); return; }
            if (there is not { } t) { status.Text = $"No VibeCast server answers at {address}."; return; }
            _found.Add(t.Client);
            Choose(t.Client, t.Hello);
        }
        Show(new WriteScreen("Address of the server", status, new WordPad("Address", "Connect", 100, false, Try)), Look);
    }

    private void Choose(ServerClient client, ServerHello hello)
    {
        if (hello.Api > ServerClient.Api) { Show(new ChoicesScreen("This VibeCast is too old for that server", "Update it under Settings > VibeCast, then connect again.").Add("Back", MenuIcons.Previous, Look), Look); return; }
        if (!hello.Claimed) { First(client, hello); return; }
        Show(new PinScreen($"Code for {hello.Title}", async code => await Enter(client, hello, code), ServerCode.Length, "On a VibeCast that is connected to it: Settings > Server > Invite somebody."), Look);
    }

    private async void First(ServerClient client, ServerHello hello)
    {
        Show(new ChoicesScreen($"Connecting to {hello.Title}…", null));
        if (await Enter(client, hello, null) is { } wrong) Show(new ChoicesScreen("That did not work", wrong).Add("Try again", MenuIcons.Reload, Look), Look);
    }

    private async Task<string?> Enter(ServerClient client, ServerHello hello, string? code)
    {
        try
        {
            await _link.Join(client, code, hello.Title, _stop.Token);
            _found.Remove(client); // It is in use now.
            Who();
            return null;
        }
        catch (ServerRefused e) { return e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { return "The server stopped answering."; }
    }

    // ---- Who is using it ----

    private void Who()
    {
        if (_link.State is not { People.Count: > 0 } state) { New(null); return; }
        var ask = new ChoicesScreen("Who is this?", $"The people on {_link.Title}.");
        foreach (var p in state.People) ask.Add(p.Name, Faces.Draw(p.Face, p.Colour, 58, p.Name), () => Be(p));
        ask.Add("Somebody new", MenuIcons.Plus, () => New(Who));
        Show(ask);
    }

    private async void Be(Person who)
    {
        if (await _link.Ask(c => c.Use(who.Id, _stop.Token)) is { } wrong) Show(new ChoicesScreen("That did not work", wrong).Add("Try again", MenuIcons.Reload, Who), Who);
        else Done();
    }

    private void New(Action? back)
    {
        // Somebody who has their name on Plex most likely wants the same one here.
        var name = ServerText.Clean(_shell.PlexAccountName?.Split('@')[0], ServerText.NameLength) ?? "";
        var used = _link.State?.People.Select(p => p.Face).ToHashSet() ?? [];
        var free = Faces.All.Where(f => !used.Contains(f)).ToList();
        var start = new Profile(name, free.Count > 0 ? free[Random.Shared.Next(free.Count)] : Faces.All[0], Random.Shared.Next(Faces.Colours));
        Show(new ProfileScreen("This is you", start, "Done", async p =>
        {
            var wrong = await _link.Ask(c => c.Add(p, _stop.Token));
            if (wrong is null) Done();
            return wrong;
        }), back);
    }

    private void Done() { if (!_closed) { Sounds.Play(Cue.Select); _shell.CloseScreen(); } }

    // ---- The page ----

    internal bool OnPad(PadButton b) => (_step as ProfileScreen)?.OnPad(b) ?? (_step as WriteScreen)?.OnPad(b) ?? false;
    public override bool Writing => _step?.Writing == true;
    public override void OnLetter(char c) => _step?.OnLetter(c);
    public override bool OnText(string text) => _step?.OnText(text) == true;
    public override bool OnEscape() => _step?.OnEscape() == true;
    public override bool OnNav(Nav key)
    {
        if (_step?.OnNav(key) == true) return true;
        if (key != Nav.Back || _back is null) return false;
        _back();
        return true;
    }

    public override void Close()
    {
        _closed = true;
        _stop.Cancel();
        _step?.Close();
        foreach (var c in _found) c.Dispose();
    }
}

/// <summary>A question in the middle of the page, with its answers below each other.</summary>
internal sealed class ChoicesScreen : Screen
{
    private readonly ChipRow _all = new(true) { Active = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0), HoverFocus = true };

    public ChoicesScreen(string title, string? detail)
    {
        var s = Ui.Stack(Ui.Label(title, 46, bold: true, maxWidth: 1300));
        if (detail is not null) s.Children.Add(Ui.Label(detail, 25, Ui.Dim, maxWidth: 1100).Margin(0, 14, 0, 0));
        foreach (TextBlock t in s.Children) (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
        s.Children.Add(_all);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
    }

    public ChoicesScreen Add(string label, string icon, Action act) { Wide(_all.Add(label, act, 26).Icon(icon)); return this; }
    public ChoicesScreen Add(string label, FrameworkElement picture, Action act) { Wide(_all.Add(label, act, 26).Show(picture)); return this; }
    private static void Wide(Chip c) => c.MinWidth = 460;

    public override bool OnNav(Nav key) => _all.OnNav(key) || key is not (Nav.Back or Nav.Menu);
}

/// <summary>Asks for a line of text.</summary>
internal sealed class WriteScreen : Screen
{
    private readonly WordPad _pad;
    public WriteScreen(string title, TextBlock status, WordPad pad)
    {
        _pad = pad;
        var s = Ui.Stack(Ui.Label(title, 46, bold: true).Margin(0, 0, 0, 26), pad, status.Margin(4, 16, 0, 0));
        (s.VerticalAlignment, s.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
        Children.Add(s);
    }

    internal bool OnPad(PadButton b) => _pad.OnPad(b);
    public override bool Writing => _pad.Real;
    public override void OnLetter(char c) => _pad.OnText(char.ToLowerInvariant(c).ToString());
    public override bool OnText(string text) => _pad.OnText(text);
    public override bool OnEscape() { _pad.OnEscape(); return false; }
    public override bool OnNav(Nav key) => _pad.OnNav(key) || key is not (Nav.Back or Nav.Menu);
}
