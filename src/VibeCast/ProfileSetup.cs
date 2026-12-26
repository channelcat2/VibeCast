using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Adds a profile: who it is for, how they sign in to the apps, and who they are on Plex. Then everybody is there to choose from.</summary>
public sealed class ProfileSetup : StepsScreen
{
    private readonly MainWindow _window;
    private readonly Viewer _new = new() { Id = Viewer.NewId(), Kept = [] };

    public ProfileSetup(MainWindow window)
    {
        _window = window;
        Who();
    }

    /// <summary>A character nobody here has yet.</summary>
    internal static Profile Fresh(IShell shell, string name)
    {
        var used = (shell.Link.State?.People.Select(p => Avatar.IdOf(p.Avatar, p.Face)) ?? []).Concat(shell.Settings.Viewers.Select(v => Avatar.IdOf(v.Avatar, ""))).ToHashSet();
        var free = Avatar.All.Select(a => a.Id).Where(a => !used.Contains(a)).ToList();
        var one = free.Count > 0 ? free[Random.Shared.Next(free.Count)] : Avatar.All[0].Id;
        return new(ServerText.Clean(name, ServerText.NameLength) ?? "", Faces.Near(one), Random.Shared.Next(Faces.Colours)) { Avatar = one };
    }

    // ---- Who it is ----

    private void Who()
    {
        // People of this VibeCast that the server knows from before there were profiles.
        var taken = _window.Settings.Viewers.Where(v => v.PersonOn == _window.Link.Id).Select(v => v.Person).Append(_window.Link.Me?.Id).ToHashSet();
        var known = _window.Link.State is { Mine: { } mine } state ? state.People.Where(p => mine.Contains(p.Id) && !taken.Contains(p.Id)).ToList() : [];
        if (known.Count == 0) { Look(null); return; }
        var ask = new ChoicesScreen("Who is the new profile for?", $"These people already have a profile on {_window.Link.Title}. They keep their friends and saves.");
        foreach (var p in known) ask.Add(p.Name, Faces.Of(p, 58), () =>
        {
            _new.Look(new(p.Name, p.Face, p.Colour) { Avatar = p.Avatar });
            (_new.Person, _new.PersonOn) = (p.Id, _window.Link.Id);
            SignIns(Who);
        });
        ask.Add("Someone else", MenuIcons.Plus, () => { (_new.Person, _new.PersonOn, _new.Name) = (null, null, ""); Look(Who); });
        Show(ask);
    }

    private void Look(Action? back) => Show(new ProfileScreen("Add profile", _new.Name == "" ? Fresh(_window, "") : _new.Profile(), "Next", p =>
    {
        _new.Look(p);
        SignIns(() => Look(back));
        return Task.FromResult<string?>(null);
    }, "What's their name?"), back);

    // ---- How they sign in ----

    private void SignIns(Action back)
    {
        var first = _window.Settings.Viewers.Find(v => v.IsFirst)?.Name;
        var whose = first is null ? "the same sign-ins as you" : $"{first}'s sign-ins";
        Show(new ChoicesScreen($"How does {_new.Name} sign in to apps?",
                $"With shared sign-ins, {_new.Name} uses {whose}, and can still have their own profile in Netflix, Crunchyroll and other apps. You can change this later for each app.")
            .Add("Share sign-ins", MenuIcons.People, () => { _new.Own.Clear(); Plex(() => SignIns(back)); })
            .Add("Use separate sign-ins", MenuIcons.Person, () => { _new.Own = [.. SignInApps.All.Select(a => a.Id)]; Done(); })
            .Add("Choose for each app", MenuIcons.Rows, () => Each(() => SignIns(back))), back);
    }

    private void Each(Action back) => Show(new SignInApps(_window, _new, (app, share) => { if (share) _new.Own.Remove(app); else _new.Own.Add(app); }, () => Plex(() => Each(back))), back);

    // ---- Who they are on Plex ----

    private void Plex(Action back)
    {
        if (!_new.Shares("plex")) { Done(); return; }
        _new.Kept = [];
        foreach (var (name, value) in _window.PlexOf(_window.FirstViewer())) _new.Kept[name] = value?.DeepClone();
        // The others of the Plex home are only known here for whoever is signed in now.
        if (_window.PlexHome.Count < 2) { Done(); return; }
        var ask = new ChoicesScreen($"Who is {_new.Name} on Plex?", "Each Plex user has their own watch history and recommendations.");
        foreach (var p in _window.PlexHome)
            ask.Add(p.Name, MenuIcons.Person, async () =>
            {
                if (p.Protected) { Show(new PinScreen($"PIN for {p.Name}", async pin => { var wrong = await _window.PlexAs(_new, p, pin); if (wrong is null) Done(); return wrong; }), () => Plex(back)); return; }
                if (await _window.PlexAs(_new, p, null) is { } wrong) Show(new ChoicesScreen($"Can't use {p.Name}", wrong).Add("Back", MenuIcons.Previous, () => Plex(back)), () => Plex(back));
                else Done();
            });
        Show(ask, back);
    }

    private bool _done;
    private void Done()
    {
        if (_closed || _done) return;
        _done = true;
        _window.FirstViewer();
        _window.Settings.Viewers.Add(_new);
        _window.Settings.Save();
        _window.Home.BuildChips();
        _window.CloseScreen();
        _window.AskWho(_new);
    }
}

/// <summary>Each app, and whether a profile shares its sign-in.</summary>
internal sealed class SignInApps : Screen
{
    /// <summary>Everything that can be signed in to.</summary>
    public static IReadOnlyList<(string Id, string Name)> All { get; } = [("plex", "Plex"), .. WebApp.All.Select(a => (a.Id, a.Name))];

    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Center, Width = 760 };

    public SignInApps(MainWindow window, Viewer who, Action<string, bool> share, Action done)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        var title = Ui.Label($"{who.Name}'s sign-ins", 46, bold: true);
        var help = Ui.Label("Turn an app off to give it a separate sign-in for this profile.", 24, Theming.Dim);
        title.HorizontalAlignment = help.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(Ui.Stack(title, help.Margin(0, 10, 0, 0)).Margin(0, 70, 0, 20));
        SetRow(_list, 1);
        Children.Add(_list);
        _list.Pointed += () => { if (!_list.Active) window.FocusContent(); };
        _list.Chosen += item => { item.Do(); _list.Refresh(); };
        _list.Fill(Lines(who, share).Append(new MenuItem("Done", done) { Icon = MenuIcons.Check }), 0);
    }

    /// <summary>A switch for each app: on when the sign-in is shared.</summary>
    public static IEnumerable<MenuItem> Lines(Viewer who, Action<string, bool> share) => All.Select(a =>
        new MenuItem($"Share {a.Name}", () => share(a.Id, !who.Shares(a.Id)), Then.Stay)
        {
            Icon = AppIcon(a.Id), On = () => who.Shares(a.Id), Help = $"When off, {who.Name} signs in to {a.Name} separately.",
        });

    private static string AppIcon(string app) => app == "plex" ? MenuIcons.Play : MenuIcons.Person;

    public override void SetActive(bool active) => _list.Active = active;
    public override bool OnNav(Nav key) => _list.OnNav(key);
}

/// <summary>The settings of the profiles: who there is, how they sign in, and whether VibeCast asks who is watching.</summary>
internal sealed class ProfilesScreen : Screen
{
    private readonly MainWindow _window;
    private readonly MenuList _list = new(68, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly LookBorder _detail = new() { CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 32, 34, 34), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Dictionary<MenuItem, Viewer> _of = new(ReferenceEqualityComparer.Instance);
    private Viewer? _shown;

    public ProfilesScreen(MainWindow window)
    {
        _window = window;
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _list.Highlighted += _ => Explain();
        _list.Pointed += () => { if (!_list.Active) window.FocusContent(); };
        _list.Chosen += item => { item.Do(); _list.Refresh(); };
        ((IShell)window).MenuClosed += Again;
        Fill(1);
    }

    private void Again() => Fill(_list.Index);
    private void Fill(int index) { _of.Clear(); _shown = null; _list.Fill(Items().ToList(), index); Explain(); }

    private IEnumerable<MenuItem> Items()
    {
        var s = _window.Settings;
        yield return MenuItem.Heading("Profiles");
        foreach (var v in s.Viewers)
        {
            var item = new MenuItem(v.Name, () => Manage(v), Then.Open) { Icon = MenuIcons.Person, Value = () => v == s.Now ? "Watching now" : "" };
            _of[item] = v;
            yield return item;
        }
        if (s.Viewers.Count < ViewerLooks.Most)
            yield return new("Add profile", _window.AddViewer, Then.Open) { Icon = MenuIcons.Plus, Help = "For someone else who uses VibeCast. They get their own home page, history, settings and retro games, and can share sign-ins or use their own." };
        if (s.Viewers.Count < 2) yield break;
        yield return MenuItem.Heading("When VibeCast starts");
        yield return new("Ask who's watching", () => { s.AskWho = !s.AskWho; s.Save(); }, Then.Stay) { Icon = MenuIcons.People, On = () => s.AskWho, Help = "When off, VibeCast starts with the last profile. You can still switch from the menu." };
    }

    private void Manage(Viewer v) => _window.ShowMenu(null, () => Lines(v), v.Name);

    private IEnumerable<MenuItem> Lines(Viewer v)
    {
        if (v != _window.Settings.Now) yield return new("Switch to this profile", () => _window.AskWho(v), Then.Leave) { Icon = MenuIcons.Leave };
        yield return new("Edit profile", () => Edit(_window, v), Then.Leave) { Icon = MenuIcons.Settings, Help = "Change the name, character and colour." };
        if (v.IsFirst) yield break;
        yield return new("Sign-ins", () => { }) { Icon = MenuIcons.Person, Value = () => Shared(v), Help = "Choose the apps that use a shared sign-in.", Sub = () => SignInApps.Lines(v, (app, share) => _window.Share(v, app, share)) };
        yield return new("Delete profile", () => { })
        {
            Icon = MenuIcons.Trash, Help = $"Removes {v.Name} from this PC.", Sub = () =>
            [
                new($"Delete {v.Name}", async () => { await _window.RemoveViewer(v); Fill(1); }) { Icon = MenuIcons.Trash, Help = "Deletes their settings, history and separate sign-ins. Game saves are kept. This can't be undone." },
                new("Cancel", () => { }) { Icon = MenuIcons.Previous },
            ],
        };
    }

    private static string Shared(Viewer v) => v.Own.Count == 0 ? "All shared" : v.Own.Count >= SignInApps.All.Count ? "All separate" : $"{SignInApps.All.Count - v.Own.Count} shared";

    internal static void Edit(MainWindow window, Viewer v) => window.Open(new ProfileScreen("Edit profile", v.Profile(), "Save", p =>
    {
        v.Look(p);
        v.Edited = v.Person is not null;
        window.Settings.Save();
        if (v == window.Settings.Now) window.Link.Rebind();
        window.Home.BuildChips();
        window.CloseScreen();
        return Task.FromResult<string?>(null);
    }));

    private void Explain()
    {
        if (_list.Selected is not { } item) return;
        if (_of.GetValueOrDefault(item) is { } v)
        {
            if (_shown == v) return;
            _shown = v;
            var picture = new AvatarView(v.Avatar, v.Colour, 300, 340) { HorizontalAlignment = HorizontalAlignment.Left };
            _detail.Child = Ui.Stack(picture, Ui.Label(v.Name, 32, bold: true).Margin(0, 12, 0, 0),
                Ui.Label(v.IsFirst ? "The main profile. Other profiles can share its sign-ins." : v.Own.Count == 0 ? "Uses shared sign-ins." : v.Own.Count >= SignInApps.All.Count ? "Uses separate sign-ins."
                    : $"Separate sign-ins for {string.Join(", ", SignInApps.All.Where(a => v.Own.Contains(a.Id)).Select(a => a.Name))}.", 22, Theming.Dim).Margin(0, 10, 0, 0));
            return;
        }
        _shown = null;
        var icon = MenuIcons.Draw(item.Icon ?? MenuIcons.Person, 38, Theming.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        _detail.Child = Ui.Stack(new LookBorder { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Theming.Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left },
            Ui.Label(item.Label, 32, bold: true).Margin(0, 20, 0, 0), Ui.Label(item.Help ?? "", 22, Theming.Dim).Margin(0, 10, 0, 0));
    }

    public override void OnShown() { _list.Arrive(-40, 40); Fill(_list.Index); }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() => ((IShell)_window).MenuClosed -= Again;
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);
}
