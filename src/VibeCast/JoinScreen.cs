using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Connects to a VibeCast server. It is found by itself, or set up on this PC. It asks for a code, and then for who is using it.</summary>
public sealed class JoinScreen : StepsScreen
{
    private readonly IShell _shell;
    private readonly ServerLink _link;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<ServerClient> _found = [];

    /// <param name="here">To set one up on this PC.</param>
    /// <param name="code">With an invitation, which says where the server is.</param>
    public JoinScreen(IShell shell, bool here = false, bool code = false)
    {
        (_shell, _link) = (shell, shell.Link);
        if (_link.Joined) Next(); else if (here) SetUp(null); else if (code) Invited(null); else Look();
    }

    // ---- Which server ----

    private async void Look()
    {
        var turn = new ChoicesScreen("Looking for a VibeCast server…", "On your home network and beside your Plex server. This takes a few seconds.");
        turn.Add("Enter invitation code", MenuIcons.Mail, () => Invited(null));
        Show(turn);
        List<(ServerClient Client, ServerHello Hello)> all;
        try { all = await _link.Find(_stop.Token); }
        catch (Exception e) when (ServerLink.IsNetwork(e) || e is System.Net.NetworkInformation.NetworkInformationException) { all = []; }
        _found.AddRange(all.Select(f => f.Client));
        if (_closed || _step != turn) return;
        var next = all.Count > 0
            ? new ChoicesScreen("Connect to a VibeCast server", "Everyone who connects has a profile and can see who else is online.")
            : new ChoicesScreen("No VibeCast server found", "Set one up on this PC, or on a NAS or another PC that is always on: channelcat2.github.io/VibeCast/server-install\n\nWith an invitation you can connect to one in another house.");
        foreach (var (client, hello) in all) next.Add(hello.Title, SettingsScreen.ServerIcon, () => Choose(client, hello));
        if (!ServerHere.Installed || all.Any(f => f.Hello.Setup)) next.Add("Set up on this PC", MenuIcons.Screen, () => SetUp(Look));
        next.Add("Enter invitation code", MenuIcons.Mail, () => Invited(null));
        next.Add("Search again", MenuIcons.Reload, Look);
        next.Add("Enter address", MenuIcons.Wifi, Type);
        Show(next);
    }

    private void Type()
    {
        var status = Ui.Label("Such as 192.168.1.20, or the name of the computer it runs on.", 24, Ui.Dim, maxWidth: 1100);
        var busy = false;
        async void Try(string typed)
        {
            if (busy) return;
            if (HomeNetwork.Address(typed.Trim(), ServerClient.Port) is not { } address) { status.Text = "That isn't a valid address."; return; }
            busy = true;
            status.Text = "Connecting…";
            var there = await ServerLink.Try(address, _stop.Token);
            busy = false;
            if (_closed) { there?.Client.Dispose(); return; }
            if (there is not { } t) { status.Text = $"No VibeCast server found at {address}. Check that it's on, and that the firewall there allows TCP port {address.Split(':')[^1]}."; return; }
            _found.Add(t.Client);
            Choose(t.Client, t.Hello);
        }
        Show(new WriteScreen("Server address", status, new WordPad("Address", "Connect", 100, false, Try) { Keys = KeyField.Host }), Look);
    }

    /// <summary>An invitation says by itself where the server is, unless one was chosen already.</summary>
    private void Invited((ServerClient Client, ServerHello Hello)? chosen)
    {
        var setup = chosen?.Hello.Setup == true;
        var status = Ui.Label(setup ? SetupHelp : "Anyone already connected can create one in Settings > VibeCast > Server > Invite people.", 24, Ui.Dim, maxWidth: 1100);
        var busy = false;
        async void Try(string typed)
        {
            if (busy) return;
            if (ServerInvite.Read(typed) is not { } invite) { status.Text = $"That isn't a valid {(setup ? "setup" : "invitation")} code. It has {ServerInvite.Length} letters and digits. Check it and try again."; return; }
            busy = true;
            status.Text = "Connecting…";
            var there = chosen;
            if (there is null && ServerInvite.Address(invite) is { } at)
            {
                there = await ServerLink.Try($"{at}:{ServerClient.Port}", _stop.Token);
                // From inside its own home, not every router finds the way back in.
                if (there is null) foreach (var f in await _link.Find(_stop.Token)) if (there is null && f.Hello.Open) there = f; else f.Client.Dispose();
                if (there is { } t) _found.Add(t.Client);
            }
            var wrong = there is not { } server ? "The server for this invitation isn't responding. Check that it's on and can be reached from the internet." : await Enter(server.Client, server.Hello, invite);
            busy = false;
            if (wrong is not null) status.Text = wrong;
        }
        Show(new WriteScreen(setup ? $"Setup code for {chosen!.Value.Hello.Title}" : "Enter invitation code", status, new WordPad("XXXXX-XXXXX-XXXXX", "Connect", 24, false, Try) { Keys = KeyField.Code }), Look);
    }

    private void Choose(ServerClient client, ServerHello hello)
    {
        if (hello.Api > ServerClient.Api) { Show(new ChoicesScreen("Update required", "This server needs a newer version of VibeCast. Update in Settings > VibeCast, then connect again.").Add("Back", MenuIcons.Previous, Look), Look); return; }
        if (hello.Open) { Invited((client, hello)); return; }
        if (!hello.Claimed) { First(client, hello); return; }
        if (hello.Setup) { Show(new PinScreen($"Setup code for {hello.Title}", async code => await Enter(client, hello, code), ServerCode.Length, SetupHelp), Look); return; }
        Show(new PinScreen($"Code for {hello.Title}", async code => await Enter(client, hello, code), ServerCode.Length, "To get a code, open Settings > VibeCast > Server > Invite people on a VibeCast that is already connected."), Look);
    }

    private async void First(ServerClient client, ServerHello hello)
    {
        Show(new ChoicesScreen($"Connecting to {hello.Title}…", null));
        if (await Enter(client, hello, null) is { } wrong) Show(new ChoicesScreen("Couldn't connect", wrong).Add("Try again", MenuIcons.Reload, Look), Look);
    }

    private async Task<string?> Enter(ServerClient client, ServerHello hello, string? code)
    {
        try
        {
            await _link.Join(client, code, hello.Title, _stop.Token);
            _found.Remove(client); // It is in use now.
            Next(true);
            return null;
        }
        catch (ServerRefused e) { return e.Message; }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { return "The server stopped responding."; }
    }

    private const string SetupHelp = "Whoever enters it becomes the owner. It's in the server's log, and in setup-code.txt in its data folder.";

    // ---- A server on this PC ----

    private void SetUp(Action? back)
    {
        var ask = new ChoicesScreen("Set up a server on this PC", "It runs in the background and starts with Windows, even when VibeCast is closed. Other devices can connect while this PC is on.\n\nThe download is about 50 MB. Windows asks for permission to install it.");
        ask.Add("Install", MenuIcons.Screen, () => Install(back));
        ask.Add("Cancel", MenuIcons.Previous, back ?? _shell.CloseScreen);
        Show(ask, back);
    }

    private async void Install(Action? back)
    {
        var page = new ChoicesScreen("Setting up the server", "Downloading…");
        Show(page);
        string? wrong;
        try
        {
            (var code, wrong) = await ServerHere.Install((what, share) => page.Dispatcher.Invoke(() => page.Say(share is { } s ? $"{what} {s:0%}" : what)), _stop.Token);
            if (code is not null)
            {
                page.Say("Connecting…");
                var there = await ServerLink.Here(_stop.Token);
                if (there is not { } t) wrong = "The server was installed but isn't responding. Try again in a moment.";
                else
                {
                    _found.Add(t.Client);
                    // One that was here before keeps its owner, and then needs a code like any other.
                    if (!t.Hello.Setup) { if (!_closed) Choose(t.Client, t.Hello); return; }
                    wrong = await Enter(t.Client, t.Hello, code);
                }
            }
        }
        catch (OperationCanceledException) { return; }
        if (wrong is not null) Show(new ChoicesScreen("Couldn't set up the server", wrong).Add("Try again", MenuIcons.Reload, () => Install(back)).Add("Cancel", MenuIcons.Previous, back ?? _shell.CloseScreen), back);
    }

    // ---- With which account ----

    /// <summary>What is missing before somebody can use the server.</summary>
    /// <param name="first">This VibeCast has just been let in. An account is offered then, for it may already belong to somebody there.</param>
    private void Next(bool first = false)
    {
        // Whoever comes first owns the server, and has other things to do now.
        var offers = first && _link.State is { Me: null, People.Count: > 0 };
        if (_link.State?.Login is { Offered.Count: > 0 } login && (login.Needed || offers && login.Mine.Count == 0)) SignIn(login.Needed);
        else if (first && _link.Me is not null) Done();
        else Who();
    }

    private void SignIn(bool needed)
    {
        var ask = new ChoicesScreen($"Sign in to {_link.Title}", (needed ? "Everyone on this server signs in with an account." : "With an account, the server knows you on all your devices. You can also do this later.") + " " + AccountScreen.Kept);
        foreach (var id in _link.State?.Login?.Offered ?? [])
            if (Logins.Of(id) is { } service) ask.Add($"Sign in with {service.Name}", MenuIcons.Person, () => Show(new AccountScreen(_link, service, () => { if (_link.Me is not null && _link.State?.Closed is null) Done(); else Next(); }, () => SignIn(needed)), () => SignIn(needed)));
        if (!needed) ask.Add("Continue without signing in", MenuIcons.Next, Who);
        else
        {
            if (_link.State?.Mine?.Count > 1) ask.Add("Switch profile", MenuIcons.People, Who);
            ask.Add("Not now", MenuIcons.Previous, _shell.CloseScreen);
        }
        Show(ask);
    }

    // ---- Who is using it ----

    private void Who()
    {
        var people = _link.State is { } state ? state.People.Where(p => state.Mine?.Contains(p.Id) != false).ToList() : [];
        if (people.Count == 0) { New(null); return; }
        var ask = new ChoicesScreen("Choose your profile", _link.State?.Mine is null ? $"Profiles on {_link.Title}." : "Profiles on this VibeCast.");
        foreach (var p in people) ask.Add(p.Name, Faces.Of(p, 58), () => Be(p));
        if (_link.May.AddPerson) ask.Add("New profile", MenuIcons.Plus, () => New(Who));
        Show(ask);
    }

    private async void Be(Person who)
    {
        if (await _link.Ask(c => c.Use(who.Id, _stop.Token), true) is { } wrong) Show(new ChoicesScreen("Couldn't connect", wrong).Add("Try again", MenuIcons.Reload, Who), Who);
        else Next(true);
    }

    private void New(Action? back)
    {
        // Somebody who has their name on Plex most likely wants the same one here.
        var name = ServerText.Clean(_shell.PlexAccountName?.Split('@')[0], ServerText.NameLength) ?? "";
        var start = _shell.Settings.Now?.Profile() ?? ProfileSetup.Fresh(_shell, name);
        Show(new ProfileScreen("Create your profile", start, "Done", async p =>
        {
            var wrong = await _link.Ask(c => c.Add(p, _stop.Token), true);
            if (wrong is null) { if (_link.State?.Login?.Needed == true) Next(); else Done(); }
            return wrong;
        }), back);
    }

    private async void Done()
    {
        if (_closed) return;
        Sounds.Play(Cue.Select);
        // What the owner shares comes last, in one question. The list of plugins may not have been read yet, but nobody waits long for it.
        if (_shell is MainWindow { Connecting: var c }) await Task.WhenAny(c.Prepare(), Task.Delay(4000));
        if (_closed) return;
        if (_shell is MainWindow w && ConnectScreen.Ask(w, _shell.CloseScreen) is { } ask) Show(ask); else _shell.CloseScreen();
    }

    public override void Close()
    {
        base.Close();
        _stop.Cancel();
        foreach (var c in _found) c.Dispose();
    }
}

/// <summary>A page that asks one thing after the other, each with a page of its own in its place. Back goes one question back.</summary>
public abstract class StepsScreen : Screen, ITakesSpeech
{
    SpokenBox? ITakesSpeech.Box => SpokenBox.On(_step);
    private protected Screen? _step;
    private Action? _back;
    private protected bool _closed;

    private protected void Show(Screen step, Action? back = null)
    {
        if (_closed) return;
        _step?.Close();
        Children.Clear();
        (_step, _back) = (step, back);
        step.SetActive(true);
        Children.Add(step);
        step.OnShown();
        Ui.Animate(step, OpacityProperty, 1, 240, 0);
    }

    internal bool OnPad(PadButton b) => (_step as ProfileScreen)?.OnPad(b) ?? (_step as WriteScreen)?.OnPad(b) ?? false;
    public override bool Writing => _step?.Writing == true;
    public override void OnLetter(char c) => _step?.OnLetter(c);
    public override bool OnText(string text) => _step?.OnText(text) == true;
    public override bool OnEscape() => _step?.OnEscape() == true;
    public override bool OnKey(System.Windows.Input.Key key, bool down, bool repeat) => _step?.OnKey(key, down, repeat) == true;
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
        _step?.Close();
    }
}

/// <summary>A question in the middle of the page, with its answers below each other.</summary>
internal sealed class ChoicesScreen : Screen
{
    private readonly ChipRow _all = new(true) { Active = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0), HoverFocus = true };

    private readonly TextBlock? _detail;
    public void Say(string detail) { if (_detail is { } d) d.Text = detail; }

    public ChoicesScreen(string title, string? detail)
    {
        var s = Ui.Stack(Ui.Label(title, 46, bold: true, maxWidth: 1300));
        if (detail is not null) s.Children.Add(_detail = Ui.Label(detail, 25, Ui.Dim, maxWidth: 1100).Margin(0, 14, 0, 0));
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
internal sealed class WriteScreen : Screen, ITakesSpeech
{
    public SpokenBox? Box => _pad.Box;
    private readonly WordPad _pad;
    public WriteScreen(string title, TextBlock status, WordPad pad)
    {
        _pad = pad;
        var hint = new Border { Margin = new Thickness(0, 18, 0, 0), Height = 40, HorizontalAlignment = HorizontalAlignment.Left };
        InHand.While(this, () => hint.Child = PadInHand.Style is { } style ? PadHints.Typing(style, true, pad.North) : null);
        var s = Ui.Stack(Ui.Label(title, 46, bold: true).Margin(0, 0, 0, 26), pad, status.Margin(4, 16, 0, 0), hint);
        (s.VerticalAlignment, s.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
        s.Width = 1100; // The keys stay where they are, however long the text gets.
        Children.Add(s);
    }

    internal bool OnPad(PadButton b) => _pad.OnPad(b);
    internal string Describe() => _pad.Describe();
    public override bool Writing => _pad.Real;
    public override void OnLetter(char c) => _pad.OnText(char.ToLowerInvariant(c).ToString());
    public override bool OnText(string text) => _pad.OnText(text);
    public override bool OnKey(System.Windows.Input.Key key, bool down, bool repeat)
    {
        if (key != System.Windows.Input.Key.V || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return false;
        if (down && !repeat) _pad.Paste();
        return true;
    }
    public override bool OnEscape() { _pad.OnEscape(); return false; }
    public override bool OnNav(Nav key) => _pad.OnNav(key) || key is not (Nav.Back or Nav.Menu);
}
