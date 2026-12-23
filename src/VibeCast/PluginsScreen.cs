using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The plugins, in the settings: those that are here, and under them those that can be added. What the highlighted one is stands beside the list.</summary>
internal sealed class PluginsScreen : Screen
{
    private readonly IShell _shell;
    private readonly PluginManager _all;
    private readonly Action<string> _open;
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _detail = new()
    {
        CornerRadius = new CornerRadius(26), Background = Ui.Panel, Padding = new Thickness(34, 32, 34, 32), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly Dictionary<MenuItem, string> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, string> _said = [];
    private string _shown = "", _explained = "";

    public PluginsScreen(IShell shell, Action<string> open)
    {
        (_shell, _all, _open) = (shell, shell.Plugins, open);
        _list.Highlighted += Explain;
        InHand.While(this, () => { if (_list.Selected is { } i) Explain(i); });
        _list.Pointed += () => { if (!_list.Active) shell.FocusContent(); };
        _list.Chosen += item => item.Do();
        Children.Add(_list);
        Children.Add(_detail);
        SizeChanged += (_, e) => SettingsScreen.Split(_list, _detail, e.NewSize);
        _all.Changed += Fill;
        Fill();
    }

    private void Fill()
    {
        var here = _all.Installed;
        var more = _all.Registry?.Plugins.Where(p => here.All(m => m.Id != p.Id) && p.Newest(PluginApi.Oldest, PluginApi.Version) is not null).ToList() ?? [];
        // Built again only when the list is another one. Otherwise only the values are drawn, several times a second while something is fetched.
        var key = string.Join(",", here.Select(m => m.Id)) + "|" + string.Join(",", more.Select(p => p.Id)) + "|" + _all.ListProblem + (_all.Registry is null) + (_all.Waiting.Count > 0) + (_all.Outdated.Count > 0);
        if (key == _shown) { _list.Paint(); if (_list.Selected is { } now) Explain(now); return; }
        _shown = key;
        var was = _list.Selected is { } s ? _ids.GetValueOrDefault(s) : null;
        var label = _list.Selected?.Label;
        _ids.Clear();
        var items = new List<MenuItem> { MenuItem.Heading("Plugins") };
        foreach (var m in here) items.Add(Line(m.Id, m.Name, m.Icon, () => Offer(m.Id)));
        if (here.Count == 0) items.Add(new("None yet", () => { }, Then.Stay) { Icon = MenuIcons.Plugin });
        items.Add(MenuItem.Heading("Updates"));
        if (_all.Waiting.Count > 0) items.Add(new(Restart, _shell.Restart, Then.Stay) { Icon = MenuIcons.Reload, Value = () => Names(_all.Waiting) });
        if (_all.Outdated.Count > 0) items.Add(new(UpdateAll, () => Update(), Then.Stay) { Icon = MenuIcons.Update, Value = () => _all.Fetching is null ? Names(_all.Outdated) : "Fetching…" });
        else items.Add(new("Check for updates", () => { if (!_looking) Look(); }, Then.Stay)
        {
            Icon = MenuIcons.Check, Value = () => _looking || _all.Registry is null && _all.ListProblem is null ? "Looking…" : _all.ListProblem is not null ? "Can't be reached" : _all.Waiting.Count > 0 ? "All fetched" : "All up to date",
        });
        items.Add(MenuItem.Heading("More to add"));
        foreach (var p in more) items.Add(Line(p.Id, p.Name, p.Icon, () => Add(p.Id)));
        if (_all.ListProblem is { } problem && _all.Registry is null) items.Add(new("Try again", () => _ = _all.Refresh(), Then.Stay) { Icon = MenuIcons.Reload, Help = problem });
        else if (more.Count == 0) items.Add(new(_all.Registry is null ? "Looking…" : "You have them all", () => _ = _all.Refresh(), Then.Stay) { Icon = MenuIcons.Check });
        _list.Fill(items, Math.Max(1, items.FindIndex(i => was is not null ? _ids.GetValueOrDefault(i) == was : i.Label == label || label == UpdateAll && i.Label == Restart)));
    }

    private const string Restart = "Restart VibeCast", UpdateAll = "Update all";
    private bool _looking;
    private static string Names(IReadOnlyList<PluginManifest> of) => of.Count == 1 ? of[0].Name : $"{of.Count} plugins";

    private async void Look()
    {
        _looking = true;
        _list.Paint();
        await Task.WhenAll(_all.Refresh(), Task.Delay(500)); // Long enough to see that it looked.
        _looking = false;
        Fill();
    }

    private async void Update()
    {
        if (_all.Fetching is not null) return;
        _said.Clear();
        foreach (var (id, problem) in await _all.UpdateAll()) _said[id] = problem;
        if (_said.Count == 0) Sounds.Play(Cue.Open);
        Fill();
    }

    private MenuItem Line(string id, string name, string? icon, Action act)
    {
        MenuItem item = new(name, act, Then.Stay) { Icon = icon ?? MenuIcons.Plugin, Value = () => State(id), Progress = () => _all.Fetching is { } f && f.Id == id ? f.Share : null };
        _ids[item] = id;
        return item;
    }

    private string State(string id) => _all.Fetching is { } f && f.Id == id ? $"{f.Share:0%}" : _all.Installed.FirstOrDefault(m => m.Id == id) is not { } m ? "Add"
        : _all.Problem(id) is not null ? "Has a problem" : _all.NewerOf(m) is { } newer ? $"Update to {newer.Version}"
        : _all.RunsStill(id) is not null ? $"Restart for {m.Version}" : $"{m.Version}   ·   {(_all.IsOn(id) ? "On" : "Off")}";

    private async void Add(string id)
    {
        if (_all.Fetching is not null) return;
        _said.Remove(id);
        if (await _all.Add(id) is { } problem) _said[id] = problem;
        else Sounds.Play(Cue.Open);
        Fill();
    }

    /// <summary>What can be done with one that is here.</summary>
    private void Offer(string id) => _shell.ShowMenu(null, () =>
    {
        if (_all.Installed.FirstOrDefault(m => m.Id == id) is not { } m) return [];
        var need = _all.NeedIt(id);
        var items = new List<MenuItem>();
        // First, so that OK twice on a plugin with an update fetches it.
        if (_all.NewerOf(m) is { } newer) items.Add(new($"Update to {newer.Version}", () => Add(id)) { Icon = MenuIcons.Update, Help = $"You have {m.Version}. It is fetched now, and takes over when VibeCast restarts." });
        if (_all.RunsStill(id) is not null) items.Add(new("Restart VibeCast", _shell.Restart, Then.Leave) { Icon = MenuIcons.Reload, Help = $"Version {m.Version} takes over then." });
        if (SettingsScreen.HasSection(_shell, id)) items.Add(new("Its settings", () => _open(m.Name)) { Icon = MenuIcons.Settings });
        items.Add(
            new("On", () => _all.Turn(id, !_all.IsOn(id)), Then.Stay)
            {
                Icon = MenuIcons.Exit, On = () => _all.IsOn(id),
                Help = need.Count > 0 ? $"{string.Join(" and ", need)} needs it, and is turned off with it." : m.Requires.Count > 0 ? $"Turning it on also turns on {string.Join(" and ", m.Requires.Keys.Select(_all.NameOf))}." : "Works at once.",
            });
        items.Add(new("Remove", () => { })
        {
            Icon = MenuIcons.Trash, Help = "Takes it off this PC. It can be added again.",
            Sub = () =>
            [
                new("Remove, keep what it saved", () => _all.Remove(id, false)) { Icon = MenuIcons.Trash, Help = "Its settings and saved files are there again if you add it later." },
                new("Remove everything", () => _all.Remove(id, true)) { Icon = MenuIcons.Trash, Help = "Also deletes its settings and everything it saved. That can't be undone." },
                new("Keep it", () => { }) { Icon = MenuIcons.Check },
            ],
        });
        return items;
    }, _all.NameOf(id));

    private void Explain(MenuItem item)
    {
        var id = _ids.GetValueOrDefault(item);
        var m = _all.Installed.FirstOrDefault(m => m.Id == id);
        var p = _all.Registry?.Plugins.FirstOrDefault(p => p.Id == id);
        var release = p?.Newest(PluginApi.Oldest, PluginApi.Version);
        var requires = m?.Requires ?? release?.Requires;
        var lines = new List<(string Text, Brush Colour)>();
        if (item.Label == Restart) lines.Add(($"New versions are here, and take over when VibeCast restarts: {string.Join(", ", _all.Waiting.Select(w => $"{w.Name} {w.Version}"))}. Press OK to restart. It comes back by itself.", Ui.Dim));
        else if (item.Label == UpdateAll) lines.Add(($"{string.Join(". ", _all.Outdated.Select(o => $"{o.Name}: {o.Version} to {_all.NewerOf(o)!.Version}"))}. Press OK to fetch {(_all.Outdated.Count == 1 ? "it" : "them all")}.", Ui.Dim));
        else if (item.Label == "Check for updates") lines.Add(($"{_all.ListProblem ?? (_all.Looked is { } at ? $"Last looked at {at:t}." : "")} New versions are {(_shell.Settings.AutoUpdate ? "looked for every hour and fetched by themselves when nothing is playing" : "only fetched when you say so, because automatic updates are off")}.", Ui.Dim));
        else if (id is null) lines.Add((item.Help ?? "Plugins add things to VibeCast. Each one comes from the list in VibeCast's own repository on GitHub, and is checked against it before it is used.", Ui.Dim));
        else
        {
            lines.Add((p?.Description is { Length: > 0 } d ? d : m?.Description ?? "", Ui.Dim));
            if (id is not null && _said.GetValueOrDefault(id) is { } said) lines.Add((said, Ui.Danger));
            if (_all.Problem(id!) is { } problem) lines.Add((problem, Ui.Danger));
            if (requires is { Count: > 0 }) lines.Add(($"Uses {string.Join(" and ", requires.Keys.Select(_all.NameOf))}{(m is null ? ", which comes along" : "")}.", Ui.Dim));
            var newer = m is null ? null : _all.NewerOf(m);
            var still = m is null ? null : _all.RunsStill(m.Id);
            if (newer is not null) lines.Add(($"Version {newer.Version} is out. Press OK to update.", Ui.Accent));
            else if (still is not null) lines.Add(($"Version {m!.Version} is here, and takes over when VibeCast restarts.", Ui.Accent));
            if (m is not null && (newer is not null || still is not null))
                foreach (var change in _all.Brings(m.Id, still ?? m.Version, newer?.Version ?? m.Version).Take(5)) lines.Add(("•  " + change, Ui.Text));
            if (m is not null && _all.TooNew(m) is { } later) lines.Add((_all.Coming(m.Id) == later ? $"Version {later} is here, and takes over together with the next VibeCast."
                : $"Version {later} needs a newer VibeCast. It is offered together with the update of VibeCast.", Ui.Dim));
            lines.Add((string.Join("   ·   ", new[] { m is not null ? $"Version {still ?? m.Version} runs now" : release is not null ? $"Version {release.Version}" : "", p?.Author is { Length: > 0 } a ? $"By {a}" : "",
                m is null && release is not null ? $"{Math.Max(1, release.Size >> 20)} MB" : "" }.Where(s => s.Length > 0)), Ui.Dim));
            if (m is null) lines.Add(("Press OK to add it.", Ui.Text));
            else if (newer is null && SettingsScreen.HasSection(_shell, m.Id)) lines.Add(("Press OK for its settings.", Ui.Text));
        }
        lines = [.. lines.Select(l => (InHand.Say(l.Text), l.Colour))];
        var key = item.Label + string.Join("\n", lines.Select(l => l.Text));
        if (key == _explained) return;
        _explained = key;
        var icon = MenuIcons.Draw(item.Icon ?? MenuIcons.Plugin, 38, Ui.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = OptionsPage.Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left };
        var s = Ui.Stack(badge, Ui.Label(id is null && item.Label is not (Restart or UpdateAll or "Check for updates") ? "Plugins" : item.Label, 32, bold: true).Margin(0, 22, 0, 0));
        foreach (var (text, colour) in lines.Where(l => l.Text.Length > 0)) s.Children.Add(Ui.Label(text, 22, colour).Margin(0, 12, 0, 0));
        _detail.Child = s;
    }

    public override void OnShown()
    {
        _list.Arrive(-40, 40);
        if (_all.Fetching is null) _ = _all.Refresh();
    }
    public override void SetActive(bool active) => _list.Active = active;
    public override void Close() => _all.Changed -= Fill;
    public override bool OnNav(Nav key) => key is not (Nav.PageUp or Nav.PageDown) && _list.OnNav(key);
}
