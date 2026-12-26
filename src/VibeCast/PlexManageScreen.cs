using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The Plex server itself: how it is, who is watching, who has access, its libraries and what was watched. At the left are the parts, as in the settings,
/// and beside it the one that is highlighted. Only the owner sees who is watching and who has access. Nothing is sent or taken away without a press that says so.
/// </summary>
public sealed class PlexManageScreen : Screen
{
    internal const string Server = "Server", Playing = "Now playing", People = "People", Libraries = "Libraries", History = "Watch history";
    private const int Again = 5, Most = 100;

    private readonly MainWindow _window;
    private readonly PlexServer _plex;
    private readonly bool _owner;
    private readonly MenuList _side = new(68, 26) { RestOpacity = 0.22, FollowsPointer = false, HorizontalAlignment = HorizontalAlignment.Left, Width = 270, Margin = new Thickness(SettingsScreen.Side, 10, 0, 24) };
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _right = new() { Margin = new Thickness(SettingsScreen.Side + 270 + 46, 0, 0, 0) };
    private readonly LookBorder _detail = new() { CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 32, 34, 34), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly LookBorder _icon = new() { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Theming.Tint, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly System.Windows.Shapes.Rectangle _picture = new() { RadiusX = 14, RadiusY = 14, Height = 250, Visibility = Visibility.Collapsed };
    private readonly TextBlock _title = Ui.Label("", 32, bold: true), _help = Ui.Label("", 22, Theming.Dim), _name = Ui.Label("Plex server", 50, bold: true);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(Again) };
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<MenuItem, string?> _art = new(ReferenceEqualityComparer.Instance);

    private const string Waits = "Loading…";
    private string _at;
    private bool _active, _inside, _shown, _busy;
    private string _lines = "", _drawn = "";
    // Each part keeps what it knew, so that it is there at once when one comes back to it. Null means not asked yet.
    private readonly Dictionary<string, string> _failed = [];
    private readonly HashSet<string> _asking = [];
    private ManageContainer? _about;
    private (PlexRelease? Newer, long CheckedAt)? _update;
    private PlexReach? _reach;
    private List<PlexActivity> _doing = [];
    private List<PlexSeen>? _playing;
    private List<PlexDirectory>? _shelves;
    private readonly Dictionary<string, string> _counts = [];
    private PlexHistory? _history;
    private string? _whose;
    private List<PlexAccess>? _people;
    private List<PlexSent> _sent = [];
    private List<PlexShelf> _shared = [];
    private PlexResource? _resource;

    public PlexManageScreen(MainWindow window, string section = Server)
    {
        (_window, _plex, _owner, _at) = (window, window.Server, window.OwnsPlex, section);
        Background = Theming.Ground;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        Children.Add(_name.Margin(SettingsScreen.Side, 54, SettingsScreen.Side, 10));
        _name.TextWrapping = TextWrapping.NoWrap;
        _detail.Child = Ui.Stack(_picture, _icon, _title.Margin(0, 20, 0, 0), _help.Margin(0, 10, 0, 0));
        _right.Children.Add(_list);
        _right.Children.Add(_detail);
        SetRow(_side, 1);
        SetRow(_right, 1);
        Children.Add(_side);
        Children.Add(_right);
        _right.SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _side.Highlighted += i => Show(i.Label);
        _side.Chosen += _ => { window.FocusContent(); Enter(true); };
        _list.Highlighted += _ => Explain();
        _list.Pointed += () => { if (!_inside || !_active) { window.FocusContent(); Enter(true); } };
        _list.Chosen += i => i.Do();
        _tick.Tick += (_, _) => { if (_at is Server or Playing) Load(_at); };
        InHand.While(this, Explain);
        string[] parts = _owner ? [Server, Playing, People, Libraries, History] : [Server, Libraries, History];
        if (!parts.Contains(_at)) _at = Server;
        _side.Fill(parts.Select(p => new MenuItem(p, () => { }, Then.Stay) { Icon = p switch { Playing => MenuIcons.Play, People => MenuIcons.People, Libraries => MenuIcons.Film, History => MenuIcons.Clock, _ => SettingsScreen.ServerIcon } }), Array.IndexOf(parts, _at));
        _inside = section != Server;
        Fill(true);
    }

    // ---- Going through it ----

    private void Show(string part)
    {
        if (part == _at) return;
        _at = part;
        Fill(true);
        Ui.Animate(_right, OpacityProperty, 1, 200, 0);
        Load(part);
    }

    private void Enter(bool inside)
    {
        _inside = inside;
        (_side.Active, _list.Active) = (_active && !inside, _active && inside);
    }

    public override void SetActive(bool active) { _active = active; Enter(_inside); }
    public override void OnShown() { _shown = true; _tick.Start(); Load(_at); }
    public override void OnHidden() { _shown = false; _tick.Stop(); }
    public override void Close() { _shown = false; _tick.Stop(); _cts.Cancel(); }

    public override bool OnNav(Nav key)
    {
        if (!_inside)
        {
            if (key is not (Nav.Right or Nav.Select)) return _side.OnNav(key);
            Enter(true);
            Sounds.Play(Cue.Move);
            return true;
        }
        if (_list.OnNav(key)) return true;
        if (key is not (Nav.Left or Nav.Back)) return false;
        Enter(false);
        Sounds.Play(Cue.Move);
        return true;
    }

    // ---- What the server says ----

    private async void Load(string part)
    {
        if (!_asking.Add(part)) return;
        try
        {
            _about ??= await _plex.GetAboutAsync(_cts.Token); // Its name stands over every part.
            switch (part)
            {
                case Server: await LoadServer(); break;
                case Playing: _playing = await _plex.GetPlayingAsync(_cts.Token); break;
                case People: await LoadPeople(); break;
                case Libraries: await LoadLibraries(); break;
                case History: _history = await _plex.GetHistoryAsync(Most, _cts.Token); break;
            }
            _failed.Remove(part);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _failed[part] = Why(e); }
        finally { _asking.Remove(part); }
        if (!_cts.IsCancellationRequested) Fill();
    }

    private static string Why(Exception e) => (e as System.Net.Http.HttpRequestException)?.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
        ? "Only the owner of the server can see this." : "The Plex server isn't responding. Check that it's on.";

    private async Task LoadServer()
    {
        if (!_owner) return;
        if (_update is null)
        {
            Fill(); // The rest may take a moment.
            _reach = await Maybe(() => _plex.GetReachAsync(_cts.Token));
            _update = await Maybe<(PlexRelease?, long)?>(async () => await _plex.GetUpdateAsync(false, _cts.Token)) ?? (null, 0);
        }
        _doing = await _plex.GetActivitiesAsync(_cts.Token);
    }

    /// <summary>An older server doesn't know every question, and the rest is still worth showing.</summary>
    private static async Task<T?> Maybe<T>(Func<Task<T?>> ask)
    {
        try { return await ask(); }
        catch (System.Net.Http.HttpRequestException e) when (e.StatusCode is not null) { return default; }
    }

    private async Task LoadLibraries()
    {
        _shelves = await _plex.GetAllLibrariesAsync(_cts.Token);
        Fill();
        foreach (var l in _shelves)
        {
            if (await Maybe(async () => (string?)await _plex.CountAsync(l, _cts.Token)) is not { } count) continue;
            _counts[l.Key] = count;
            Fill();
        }
    }

    private async Task LoadPeople()
    {
        _resource ??= await _window.OwnPlexAsync(_cts.Token);
        if (_resource is not { } server) throw new System.Net.Http.HttpRequestException("Plex didn't answer");
        if (_window.Sharing() is not { } sharing) return;
        var (people, sent, shared) = (sharing.PeopleAsync(server.ClientIdentifier, _cts.Token), sharing.SentAsync(server.Name, _cts.Token), sharing.LibrariesAsync(server.ClientIdentifier, _cts.Token));
        await Task.WhenAll(people, sent, shared);
        (_people, _sent, _shared) = (people.Result, sent.Result, shared.Result);
    }

    // ---- What stands there ----

    private void Fill(bool fresh = false)
    {
        var called = _about?.FriendlyName is { Length: > 0 } name ? name : "Plex server";
        if (called != _name.Text)
        {
            _name.Text = called;
            if (_shown) Ui.Animate(_name, OpacityProperty, 1, 260, 0);
        }
        _art.Clear();
        var items = (_at switch { Playing => NowItems(), People => PeopleItems(), Libraries => LibraryItems(), History => HistoryItems(), _ => ServerItems() }).ToList();
        // It is asked again and again, and the lines only change when there is something new.
        var lines = _at + string.Join('\n', items.Select(i => $"{i.Label}|{i.Value?.Invoke()}|{i.Help}|{_art.GetValueOrDefault(i)}"));
        if (lines == _lines && !fresh) return;
        _lines = lines;
        var was = _list.Selected?.Label;
        var at = _list.Index;
        _list.Fill(items, 0);
        if (!fresh && was is not null) _list.Focus(at < items.Count && items[at].Label == was ? at : _list.IndexOf(was) is >= 0 and var there ? there : Math.Min(at, items.Count - 1), moving: false);
        if ((fresh || was == Waits) && _shown) _list.Arrive(26, 0); // What was asked for comes in like the part itself.
        Explain();
    }

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        // Another line fades in. News about the same one, such as how far a film is, just changes.
        if (_title.Text != item.Label && _shown)
            foreach (var part in new UIElement[] { _title, _help, _icon }) Ui.Animate(part, OpacityProperty, 1, 180, 0);
        _title.Text = item.Label;
        _help.Text = item.Help ?? "";
        var art = _art.GetValueOrDefault(item);
        var drawn = art ?? item.Icon ?? SettingsScreen.ServerIcon;
        if (drawn == _drawn) return;
        _drawn = drawn;
        (_picture.Visibility, _icon.Visibility, _picture.Fill) = (art is null ? Visibility.Collapsed : Visibility.Visible, art is null ? Visibility.Visible : Visibility.Collapsed, Theming.PanelHigh);
        if (art is not null) { ShowPicture(art); return; }
        var mark = MenuIcons.Draw(drawn, 38, Theming.Accent);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        _icon.Child = mark;
    }

    private async void ShowPicture(string art)
    {
        await Task.Delay(110); // Running along the list costs nothing.
        if (_drawn != art) return;
        if (await _window.Images.LoadAsync(PlexServer.ImagePath(art, 960, 540), 960, _cts.Token) is not { } image || _drawn != art) return;
        _picture.Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        Ui.Animate(_picture, OpacityProperty, 1, 200, 0);
    }

    private static MenuItem Line(string label, string icon, string? help = null, string? value = null) => new(label, () => { }, Then.Stay) { Icon = icon, Help = help, Value = value is null ? null : () => value };

    /// <summary>What stands there while there is nothing else to show.</summary>
    private MenuItem Empty(bool known, string none, string help) => _failed.TryGetValue(_at, out var why)
        ? new("Try again", () => Load(_at), Then.Stay) { Icon = MenuIcons.Reload, Help = why } : known ? Line(none, MenuIcons.About, help) : Line(Waits, MenuIcons.Clock);

    private static string Many(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n:N0} {many}";
    private void Tell(string title, string text) => _window.Together.Note.Show(null, title, text);

    /// <summary>Does something on the server, one thing at a time, and says how it went.</summary>
    private async void Do(Func<Task> what, string done, string about, string failed, string? then = null)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await what();
            Tell(done, about);
        }
        catch (InvalidOperationException) { Tell(failed, "Test copies never change a real server."); }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (_cts.IsCancellationRequested) return;
            Tell(failed, _at == People ? PlexSharing.Why((e as System.Net.Http.HttpRequestException)?.StatusCode) : Why(e));
        }
        finally { _busy = false; }
        if (then is not null && !_cts.IsCancellationRequested) Load(then);
    }

    // ---- Server ----

    private IEnumerable<MenuItem> ServerItems()
    {
        if (_about is not { } about) { yield return Empty(false, "", ""); yield break; }
        yield return Line("Status", MenuIcons.Check, _failed.GetValueOrDefault(Server) ?? $"Connected at {new Uri(_plex.BaseUri).Host}.", _failed.ContainsKey(Server) ? "Not responding" : _plex.IsNear ? "Home network" : "Remote");
        var version = about.Version?.Split('-')[0] ?? "Unknown";
        yield return Line("Version", MenuIcons.About, $"Plex Media Server {about.Version}" + (about.Platform is { Length: > 0 } on ? $"\n{on} {about.PlatformVersion}" : ""), version);
        if (!_owner) yield break;
        if (_update is { } update)
        {
            var newer = update.Newer is { } n && n.Version != about.Version ? n.Version.Split('-')[0] : null;
            var looked = update.CheckedAt > 0 ? $" Last checked {When(update.CheckedAt)}." : "";
            yield return new("Check for updates", () => Do(async () => _update = await _plex.GetUpdateAsync(true, _cts.Token), "Checked for updates", "The result is under Server.", "Couldn't check for updates", Server), Then.Stay)
            {
                Icon = MenuIcons.Update, Value = () => newer is null ? "Up to date" : $"{newer} available",
                Help = (newer is null ? "Plex Media Server is up to date." : $"Version {newer} is available. Install it on the computer that runs Plex, or in its app store or container.") + looked,
            };
        }
        if (_reach is { } reach) yield return Line("Remote access", MenuIcons.Wifi, "Whether people outside your home can connect directly. Change it in Plex under Settings > Remote Access.", reach.Words);
        yield return Line("Plex Pass", MenuIcons.Heart, "The subscription of the server's owner. Stopping someone's playback needs it.", about.MyPlexSubscription ? "Active" : "No");
        yield return MenuItem.Heading("Activity");
        if (_doing.Count == 0) yield return Line("Nothing in progress", MenuIcons.Clock, "Scans and other background tasks appear here.");
        foreach (var a in _doing)
            yield return new(a.Title is { Length: > 0 } t ? t : "Background task", () => { }, Then.Stay) { Icon = MenuIcons.Reload, Value = () => a.Progress >= 0 ? $"{a.Progress:0}%" : "In progress", Help = a.Subtitle };
    }

    private static string When(long unix)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
        return at.Date == DateTime.Today ? $"today at {at:t}" : at.Date == DateTime.Today.AddDays(-1) ? $"yesterday at {at:t}" : at.ToString("d");
    }

    // ---- Now playing ----

    private IEnumerable<MenuItem> NowItems()
    {
        if (_playing is not { Count: > 0 } playing) { yield return Empty(_playing is not null, "No one is watching", "Everything that plays from this server appears here."); yield break; }
        foreach (var s in playing)
        {
            var who = s.User?.Title ?? "Someone";
            var state = s.Player?.State switch { "paused" => "Paused", "buffering" => "Buffering", _ => "Playing" };
            var item = new MenuItem($"{who}: {s.Name}", () => Watcher(s, who), Then.Open)
            {
                Icon = MenuIcons.Person, Value = () => s.How,
                Help = string.Join("\n", new[]
                {
                    s.Detail, $"{state}, {Ui.Time(s.ViewOffset)} of {Ui.Time(s.Duration)}",
                    string.Join("  ·  ", new[] { s.Player?.Title, s.Player?.Product, s.Player is null ? null : s.Player.Local ? "Home network" : "Remote" }.Where(x => x is { Length: > 0 })),
                    $"{s.How}  ·  {s.Quality}".TrimEnd(' ', '·'),
                }.Where(x => x.Length > 0)),
            };
            _art[item] = s.Art ?? s.Thumb;
            yield return item;
        }
    }

    private void Watcher(PlexSeen s, string who) => _window.ShowMenu(null, () =>
    {
        var lines = new List<MenuItem>();
        if (s.ToItem() is { } title) lines.Add(new(title.Type == "show" ? "Go to series" : "Go to film", () => Details.Open(_window, title), Then.Leave) { Icon = MenuIcons.Film });
        if (s.Session is { Id.Length: > 0 } session && _about?.MyPlexSubscription != false)
            lines.Add(new("Stop playback", () => { })
            {
                Icon = MenuIcons.Stop, Help = $"Stops it on {who}'s device.",
                Sub = () => Sure($"Stop playback for {who}", "They see a message that the owner of the server stopped it. They can start it again.",
                    () => Do(() => _plex.StopAsync(session.Id, "The owner of the server stopped playback."), "Playback stopped", $"{who}: {s.Name}", "Couldn't stop playback", Playing)),
            });
        lines.Add(new("Close", () => { }) { Icon = MenuIcons.Previous });
        return lines;
    }, who);

    private static IEnumerable<MenuItem> Sure(string what, string help, Action how) => [new("Cancel", () => { }) { Icon = MenuIcons.Previous }, new(what, how) { Icon = MenuIcons.Trash, Help = help }];

    // ---- People ----

    private IEnumerable<MenuItem> PeopleItems()
    {
        if (_people is not { } people)
        {
            yield return _resource is not null && _window.Sharing() is null ? Line("Not available in a test copy", MenuIcons.About, "Test copies never read or change who has access to a real server.") : Empty(false, "", "");
            yield break;
        }
        yield return new("Invite someone", Invite, Then.Open) { Icon = MenuIcons.Plus, Help = "Share libraries with a friend. You need their Plex username or email address, and choose what they can see before anything is sent." };
        // Until it is accepted Plex has both an invitation and the libraries that come with it.
        var pending = people.Where(p => !p.Accepted && !_sent.Any(s => Same(s, p))).ToList();
        if (_sent.Count + pending.Count > 0) yield return MenuItem.Heading("Pending invitations");
        foreach (var s in _sent) yield return new(s.To, () => Withdraw(s.To, c => c.CancelAsync(s)), Then.Open) { Icon = MenuIcons.Mail, Value = () => "Invited", Help = InHand.Say("They haven't accepted yet. Press OK to cancel the invitation.") };
        foreach (var p in pending) yield return new(p.Name, () => Withdraw(p.Name, c => c.RemoveAsync(_resource!.ClientIdentifier, p)), Then.Open) { Icon = MenuIcons.Mail, Value = () => Seen(p), Help = InHand.Say("They haven't accepted yet. Press OK to cancel the invitation.") };
        yield return MenuItem.Heading("Has access");
        var there = people.Where(p => p.Accepted).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (there.Count == 0) yield return Line("Only you", MenuIcons.Person, "This server isn't shared with anyone yet.");
        foreach (var p in there)
            yield return new(p.Name, () => Manage(p), Then.Open)
            {
                Icon = MenuIcons.Person, Value = () => Seen(p),
                Help = (p.All ? "Sees every library, also new ones." : p.Libraries.Count == 0 ? "Sees no library." : "Sees " + string.Join(", ", _shared.Where(l => p.Libraries.Contains(l.Id)).Select(l => l.Title)) + ".") + "\n\n" + InHand.Say("Press OK to change or remove access."),
            };
    }

    private static bool Same(PlexSent s, PlexAccess p) => s.Email.Length > 0 && string.Equals(s.Email, p.Email, StringComparison.OrdinalIgnoreCase) || string.Equals(s.To, p.Name, StringComparison.OrdinalIgnoreCase);
    private static string Seen(PlexAccess p) => p.All ? "All libraries" : Many(p.Libraries.Count, "library", "libraries");

    private void Withdraw(string who, Func<PlexSharing, Task> how) => _window.ShowMenu(null, () =>
        Sure("Cancel invitation", $"{who} can no longer accept it.", () => { if (_window.Sharing() is { } s) Do(() => how(s), "Invitation canceled", who, "Couldn't cancel the invitation", People); }).Select(i => i.Label == "Cancel" ? i with { Label = "Close" } : i), who);

    private void Invite()
    {
        if (_people is null || _resource is null) return;
        var status = Ui.Label("The username or email address of their Plex account. Next, you choose what to share.", 24, Theming.Dim, maxWidth: 1100);
        _window.Open(new WriteScreen("Invite to Plex", status, new WordPad("Username or email", "Next", 100, false, text =>
        {
            var to = text.Trim();
            if (to.Length == 0 || to.Any(char.IsWhiteSpace)) { status.Text = "Enter a Plex username or an email address, without spaces."; return; }
            bool Is(string name) => string.Equals(name, to, StringComparison.OrdinalIgnoreCase);
            if (_people.Find(p => Is(p.Name) || Is(p.Email)) is { } known) { status.Text = known.Accepted ? $"{known.Name} already has access. Choose their name in the list to change it." : $"{known.Name} is already invited."; return; }
            if (_sent.Any(s => Is(s.To) || Is(s.Email))) { status.Text = $"{to} is already invited."; return; }
            _window.CloseScreen();
            Choose(to);
        }) { Keys = KeyField.Email }));
    }

    private async void Choose(string to)
    {
        // Personal videos and what VibeCast doesn't know are only shared when the owner turns them on.
        HashSet<string> known;
        try { known = (await _plex.GetLibrariesAsync(_cts.Token)).Where(KnownTitles.Has).Select(l => l.Title).ToHashSet(); }
        catch (Exception e) when (Errors.IsNetwork(e)) { known = []; }
        if (_cts.IsCancellationRequested) return;
        var chosen = _shared.Where(l => l.IsVideo && known.Contains(l.Title)).Select(l => l.Id).ToHashSet();
        _window.ShowMenu(null, () => Switches(chosen, to).Append(MenuItem.Heading("Invitation")).Append(new("Send invitation", () => Send(to, chosen))
        {
            Icon = MenuIcons.Mail, Value = () => Many(chosen.Count, "library", "libraries"), Help = $"Plex sends {to} an invitation. They can watch what is on above, without downloads.",
        }).Append(new("Cancel", () => { }) { Icon = MenuIcons.Previous }), $"Invite {to}");
    }

    private void Send(string to, HashSet<long> chosen)
    {
        if (_window.Sharing() is not { } s || _resource is not { } server) return;
        if (chosen.Count == 0) { Tell("Invitation not sent", "Turn on at least one library."); return; }
        Do(() => s.ShareAsync(server.ClientIdentifier, to, [.. chosen]), "Invitation sent", to, "Couldn't send the invitation", People);
    }

    private IEnumerable<MenuItem> Switches(HashSet<long> chosen, string who) => _shared.Select(l => new MenuItem(l.Title, () => { if (!chosen.Remove(l.Id)) chosen.Add(l.Id); }, Then.Stay)
    {
        Icon = l.Type == "artist" ? MenuIcons.Sound : MenuIcons.Film, On = () => chosen.Contains(l.Id), Help = $"When on, {who} can see everything in this library.",
    }).Prepend(MenuItem.Heading("Libraries"));

    private void Manage(PlexAccess p)
    {
        var chosen = p.All ? _shared.Select(l => l.Id).ToHashSet() : [.. p.Libraries];
        _window.ShowMenu(null, () => Switches(chosen, p.Name).Concat(
        [
            MenuItem.Heading("Access"),
            new("Save changes", () => Save(p, chosen)) { Icon = MenuIcons.Save, Value = () => Many(chosen.Count, "library", "libraries"), Help = "The change applies immediately." + (p.All ? " Libraries you add later are then no longer shared automatically." : "") },
            new("Remove access", () => { })
            {
                Icon = MenuIcons.Trash, Help = $"{p.Name} can no longer use this server.",
                Sub = () => Sure($"Remove {p.Name}", "They lose access to every library on this server immediately, and need a new invitation to come back. They stay your friend on Plex.",
                    () => { if (_window.Sharing() is { } s) Do(() => s.RemoveAsync(_resource!.ClientIdentifier, p), "Access removed", p.Name, "Couldn't remove access", People); }),
            },
            new("Cancel", () => { }) { Icon = MenuIcons.Previous },
        ]), p.Name);
    }

    private void Save(PlexAccess p, HashSet<long> chosen)
    {
        if (_window.Sharing() is not { } s || _resource is not { } server) return;
        if (chosen.Count == 0) { Tell("Nothing changed", "Turn on at least one library, or choose Remove access."); return; }
        if (chosen.SetEquals(p.All ? _shared.Select(l => l.Id) : p.Libraries)) return;
        Do(() => s.ChangeAsync(server.ClientIdentifier, p, [.. chosen]), "Access changed", $"{p.Name}: {Many(chosen.Count, "library", "libraries")}", "Couldn't change access", People);
    }

    // ---- Libraries ----

    private IEnumerable<MenuItem> LibraryItems()
    {
        if (_shelves is not { Count: > 0 } shelves) { yield return Empty(_shelves is not null, "No libraries", "This server has no libraries yet. Add them in Plex."); yield break; }
        foreach (var l in shelves)
            yield return new(l.Title, () => { if (_owner) ShelfMenu(l); }, _owner ? Then.Open : Then.Stay)
            {
                Icon = l.Type switch { "artist" => MenuIcons.Sound, "show" => MenuIcons.Screen, "photo" => MenuIcons.Sun, _ => MenuIcons.Film }, Value = () => _counts.GetValueOrDefault(l.Key, "").Split(',')[0],
                Help = (_counts.TryGetValue(l.Key, out var c) ? c + "." : "") + (_owner ? "\n\n" + InHand.Say("Press OK to scan it for new files or refresh its metadata.") : ""),
            };
        if (!_owner) yield break;
        yield return MenuItem.Heading("All libraries");
        yield return new("Scan all libraries", () => Do(async () => { foreach (var l in shelves) await _plex.ScanAsync(l); }, "Scan started", "New titles appear when it's done.", "Couldn't start the scan"), Then.Stay) { Icon = MenuIcons.Reload, Help = "Looks for new files in every library. The progress is under Server." };
    }

    private void ShelfMenu(PlexDirectory l) => _window.ShowMenu(null, () =>
    [
        new("Scan library", () => Do(() => _plex.ScanAsync(l), "Scan started", l.Title, "Couldn't start the scan")) { Icon = MenuIcons.Reload, Help = "Looks for new files. The progress is under Server." },
        new("Refresh all metadata", () => { })
        {
            Icon = MenuIcons.Update, Help = "Downloads all descriptions and pictures again.",
            Sub = () => [new("Cancel", () => { }) { Icon = MenuIcons.Previous }, new("Refresh all metadata", () => Do(() => _plex.ScanAsync(l, true), "Refresh started", l.Title, "Couldn't start the refresh")) { Icon = MenuIcons.Update, Help = "This can take hours for a large library and keeps the server busy." }],
        },
        new("Close", () => { }) { Icon = MenuIcons.Previous },
    ], l.Title);

    // ---- Watch history ----

    private IEnumerable<MenuItem> HistoryItems()
    {
        if (_history is not { Seen.Count: > 0 } history) { yield return Empty(_history is not null, "Nothing watched yet", "What was watched on this server appears here."); yield break; }
        var viewers = history.Seen.Select(s => s.AccountId).OfType<string>().Distinct().Where(history.Names.ContainsKey).ToList();
        if (viewers.Count > 1)
            yield return new("Show", () => _window.ShowMenu(null, () => viewers.Select(v => new MenuItem(history.Names[v], () => { _whose = v; Fill(); }, Current: _whose == v) { Radio = true })
                .Prepend(new("Everyone", () => { _whose = null; Fill(); }, Current: _whose is null) { Radio = true }), "Watch history"), Then.Open)
            { Icon = MenuIcons.People, Value = () => _whose is null ? "Everyone" : history.Names.GetValueOrDefault(_whose, "Everyone"), Help = "Choose whose history to show." };
        var day = "";
        foreach (var s in history.Seen.Where(s => _whose is null || s.AccountId == _whose))
        {
            var at = DateTimeOffset.FromUnixTimeSeconds(s.ViewedAt).LocalDateTime;
            var on = at.Date == DateTime.Today ? "Today" : at.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : at.ToString("D");
            if (on != day) yield return MenuItem.Heading(day = on);
            var who = s.AccountId is { } id ? history.Names.GetValueOrDefault(id) : null;
            var title = s.ToItem();
            var item = new MenuItem(s.Name, () => { if (title is not null) Details.Open(_window, title); }, Then.Stay)
            {
                Icon = s.Type == "episode" ? MenuIcons.Screen : MenuIcons.Film, Value = () => who ?? at.ToString("t"),
                Help = $"{s.Detail}\n{(who is null ? "Watched" : $"Watched by {who}")} at {at:t}".TrimStart('\n'),
            };
            _art[item] = s.Art ?? s.GrandparentThumb ?? s.Thumb;
            yield return item;
        }
    }

    internal string Describe() => $"plex page at={_at} inside={_inside} owner={_owner} index={_list.Index} name={_name.Text} help={_help.Text.Replace('\n', '/')} lines={string.Join(" | ", Enumerable.Range(0, _list.Count).Select(i => _list[i]).Select(i => $"{i.Label}{(i.Value?.Invoke() is { Length: > 0 } v ? $" = {v}" : "")}"))}";
}
