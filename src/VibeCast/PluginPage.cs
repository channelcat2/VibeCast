using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Everything about one plugin that is here: at the top the switch that turns it on and off, then an update when there is one, what it has to set, and at
/// the end its version, its release notes and removing it. While it is off, what it has to set stays there, faint and without effect.
/// </summary>
internal sealed class PluginPage : Screen
{
    private const string Restart = "Restart VibeCast";
    private readonly IShell _shell;
    private readonly PluginManager _all;
    private readonly string _id;
    private readonly OptionsPage _page;
    private (RunningPlugin?, bool, string?, string?, string?, string?, string?, int) _shown;
    private string? _said; // What went wrong with the update.

    public PluginPage(IShell shell, string id)
    {
        (_shell, _all, _id) = (shell, shell.Plugins, id);
        _shown = Now();
        Children.Add(_page = new OptionsPage(shell, Lines()));
        _all.Changed += OnChanged;
    }

    private PluginManifest? Mine => _all.Installed.FirstOrDefault(m => m.Id == _id);

    /// <summary>What decides which lines there are and what they say. While something is fetched only values change, several times a second.</summary>
    private (RunningPlugin?, bool, string?, string?, string?, string?, string?, int) Now() =>
        (_all.Running.FirstOrDefault(r => r.Manifest.Id == _id), _all.IsOn(_id), _all.Problem(_id), Mine is { } m ? _all.NewerOf(m)?.Version : null, _all.RunsStill(_id), _said, _all.MovedToServer(_id)?.Version, _all.NeedIt(_id).Count);

    private void OnChanged()
    {
        if (Mine is null) return; // Removed. The settings leave this page.
        if (_shown == (_shown = Now())) { _page.Paint(); return; }
        _page.Fill(Lines(), was => was.StartsWith("Update to ") ? Restart : was);
    }

    private List<Option> Lines()
    {
        if (Mine is not { } m) return [];
        var (on, name) = (_all.IsOn(_id), m.Name);
        var run = _all.Running.FirstOrDefault(r => r.Manifest.Id == _id);
        List<Option> all = [new(name, MenuIcons.Exit, $"Use {name}", () => SwitchHelp(m)) { On = () => _all.IsOn(_id), Do = () => _all.Turn(_id, !_all.IsOn(_id)) }];
        if (_all.NewerOf(m) is { } newer)
            all.Add(new(name, MenuIcons.Update, $"Update to {newer.Version}", () => (_said is null ? "" : _said + "\n\n") + $"You have {m.Version}. The update downloads now and is installed when VibeCast restarts." + WhatsNew(_all.NewsOf(m, newer.Version)))
            {
                Do = Update, Value = () => _all.Fetching is { } f && f.Id == _id ? $"{f.Share:0%}" : "", Progress = () => _all.Fetching is { } f && f.Id == _id ? f.Share : null,
            });
        if (_all.RunsStill(_id) is not null)
            all.Add(new(name, MenuIcons.Reload, Restart, () => $"Installs version {m.Version}. VibeCast reopens automatically." + WhatsNew(_all.NewsOf(m, m.Version))) { Do = _shell.Restart });

        if (run?.Page is not null) all.Add(new(name, MenuIcons.Settings, "Settings", () => $"Settings for {name}.") { Do = () => _shell.Open(new AppSettingsScreen($"{name} settings", SettingsScreen.OfPlugin(_shell, run))) });
        else if (run is not null) all.AddRange(SettingsScreen.OptionsOf(run) ?? []);
        else all.AddRange(_all.Kept(_id));

        const string about = "About this plugin";
        all.Add(new(about, m.Icon ?? MenuIcons.Plugin, "Version", () => About(m)) { Value = () => _all.RunsStill(_id) ?? m.Version, Do = () => { } });
        all.Add(new(about, MenuIcons.Episodes, "Release notes", () => "What's new in every version.") { Do = () => _shell.ShowChanges(name) });
        if (_all.MovedToServer(_id) is { } moved && _shell.Link.Id is { } server)
            all.Add(new(about, MenuIcons.Plugin, $"Get updates from {ServerName}", () => (_said is null ? "" : _said + "\n\n") + $"{name} is no longer in VibeCast's public list, but {ServerName} has version {moved.Version}. Press OK to replace the copy on this PC with that one. Its settings and saved files stay.") 
            {
                Do = () => AskMove(name, server), Value = () => _all.Fetching is { } f && f.Id == _id ? $"{f.Share:0%}" : "", Progress = () => _all.Fetching is { } f && f.Id == _id ? f.Share : null,
            });
        all.Add(new(about, MenuIcons.Trash, "Remove", () => "Removes it from this PC. You can add it again later." + (_all.NeedIt(_id) is { Count: > 0 } need ? $" {string.Join(" and ", need)} requires it and will be turned off." : "")) { Do = () => AskRemove(name) });
        return all;
    }

    private string SwitchHelp(PluginManifest m)
    {
        var said = _all.Problem(_id) is { } problem ? problem + "\n\n" : "";
        if (_all.IsOn(_id))
            return said + (_all.NeedIt(_id) is { Count: > 0 } need ? $"On. {string.Join(" and ", need)} requires it and will also be turned off if you turn it off." : "On. Turning it off takes effect immediately and keeps its settings.");
        return said + $"{m.Name} is off. Turn it on to use it and change its settings." + (m.Requires.Count > 0 ? $" This also turns on {string.Join(" and ", m.Requires.Keys.Select(_all.NameOf))}." : "");
    }

    private string About(PluginManifest m)
    {
        var entry = _all.Registry?.Plugins.FirstOrDefault(p => p.Id == _id);
        var lines = new List<string> { entry?.Description is { Length: > 0 } d ? d : m.Description };
        if (m.Requires.Count > 0) lines.Add($"Requires {string.Join(" and ", m.Requires.Keys.Select(_all.NameOf))}.");
        if (_all.TooNew(m) is { } later) lines.Add(_all.Coming(_id) == later ? $"Version {later} is ready and will be installed with the next VibeCast update." : $"Version {later} requires a newer version of VibeCast. Update VibeCast to get it.");
        if (_all.ServerOf(_id) is { } server) lines.Add($"Comes from {server}, with its updates. It isn't in VibeCast's public list.");
        if (entry?.Author is { Length: > 0 } author) lines.Add($"By {author}");
        return string.Join("\n\n", lines.Where(l => l.Length > 0));
    }

    private static string WhatsNew(News news)
    {
        var items = news.Versions.SelectMany(v => v.Items).ToList();
        return items.Count == 0 ? "" : $"\n\nWhat's new since {news.Has}:\n" + string.Join("\n", items.Take(5).Select(i => "•  " + i)) + (items.Count > 5 ? $"\nAnd {items.Count - 5} more changes, in Release notes." : "");
    }

    private async void Update()
    {
        if (_all.Fetching is not null) return;
        _said = null;
        _said = await _all.Add(_id);
        if (_said is null) Sounds.Play(Cue.Open);
        OnChanged();
    }

    private string ServerName => _shell.Link.Title is { Length: > 0 } title ? title : "your VibeCast server";

    private void AskMove(string name, string server) => _shell.ShowMenu(null, () =>
    [
        new("Replace and keep data", async () =>
        {
            _said = null;
            _said = await _all.AddServed(_id, server, replacePublic: true);
            if (_said is null) Sounds.Play(Cue.Open);
            OnChanged();
        }) { Icon = MenuIcons.Plugin, Help = $"From then on, updates come from {ServerName}. Like every plugin it has full access to this PC, so only do this if you trust whoever runs the server." },
        new("Cancel", () => { }) { Icon = MenuIcons.Previous },
    ], $"Get {name} from {ServerName}");

    private void AskRemove(string name) => _shell.ShowMenu(null, () =>
    [
        new("Remove and keep data", () => _all.Remove(_id, false)) { Icon = MenuIcons.Trash, Help = "Keeps its settings and saved files in case you add it again." },
        new("Remove and delete data", () => _all.Remove(_id, true)) { Icon = MenuIcons.Trash, Help = "Also deletes its settings and saved files. This can't be undone." },
        new("Cancel", () => { }) { Icon = MenuIcons.Check },
    ], $"Remove {name}");

    /// <summary>Highlights the switch.</summary>
    public void ToTop() => _page.ToTop();

    public override void OnShown() => _page.OnShown();
    public override void SetActive(bool active) => _page.SetActive(active);
    public override bool OnNav(Nav key) => _page.OnNav(key);
    public override void Close() { _all.Changed -= OnChanged; _page.Close(); }
}
