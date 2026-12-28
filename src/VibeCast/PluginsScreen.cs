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
    private readonly LookBorder _detail = new()
    {
        CornerRadius = new CornerRadius(26), Background = Theming.Panel, Padding = new Thickness(34, 32, 34, 32), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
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
        var key = string.Join(",", here.Select(m => m.Id)) + "|" + string.Join(",", more.Select(p => p.Id + p.Server)) + "|" + _all.ListProblem + (_all.Registry is null) + (_all.Waiting.Count > 0) + (_all.Outdated.Count > 0);
        if (key == _shown) { _list.Paint(); if (_list.Selected is { } now) Explain(now); return; }
        _shown = key;
        var was = _list.Selected is { } s ? _ids.GetValueOrDefault(s) : null;
        var label = _list.Selected?.Label;
        _ids.Clear();
        var items = new List<MenuItem> { MenuItem.Heading("Plugins") };
        foreach (var m in here) items.Add(Line(m.Id, m.Name, m.Icon, () => Enter(m.Id), true));
        if (here.Count == 0) items.Add(new("No plugins installed", () => { }, Then.Stay) { Icon = MenuIcons.Plugin });
        items.Add(MenuItem.Heading("Updates"));
        if (_all.Waiting.Count > 0) items.Add(new(Restart, _shell.Restart, Then.Stay) { Icon = MenuIcons.Reload, Value = () => Names(_all.Waiting) });
        if (_all.Outdated.Count > 0) items.Add(new(UpdateAll, _shell.RestartToUpdate, Then.Stay) { Icon = MenuIcons.Update, Value = () => _all.Fetching is null ? Names(_all.Outdated) : "Downloading…" });
        if (_all.Waiting.Count + _all.Outdated.Count > 0) items.Add(new(WhatsNew, _shell.ShowPluginNews, Then.Stay) { Icon = MenuIcons.Episodes });
        if (_all.Outdated.Count == 0) items.Add(new("Check for updates", () => { if (!_looking) Look(); }, Then.Stay)
        {
            Icon = MenuIcons.Check, Value = () => _looking || _all.Registry is null && _all.ListProblem is null ? "Checking…" : _all.ListProblem is not null ? "Can't connect" : _all.Waiting.Count > 0 ? "Downloaded" : "Up to date",
        });
        items.Add(MenuItem.Heading("Available plugins"));
        foreach (var p in more) items.Add(Line(p.Id, p.Name, p.Icon, () => Add(p.Id)));
        if (_all.ListProblem is { } problem && _all.Registry is null) items.Add(new("Try again", () => _ = _all.Refresh(), Then.Stay) { Icon = MenuIcons.Reload, Help = problem });
        else if (more.Count == 0) items.Add(new(_all.Registry is null ? "Checking…" : "All plugins installed", () => _ = _all.Refresh(), Then.Stay) { Icon = MenuIcons.Check });
        _list.Fill(items, Math.Max(1, items.FindIndex(i => was is not null ? _ids.GetValueOrDefault(i) == was : i.Label == label || label == UpdateAll && i.Label == Restart)));
    }

    private const string Restart = "Restart VibeCast", UpdateAll = "Update all", WhatsNew = "What's new";
    private const int MostChanges = 4;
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

    /// <param name="leads">Drawn as one that leads on.</param>
    private MenuItem Line(string id, string name, string? icon, Action act, bool leads = false)
    {
        MenuItem item = new(name, act, Then.Stay) { Icon = icon ?? MenuIcons.Plugin, Sub = leads ? () => [] : null, Value = () => State(id), Progress = () => _all.Fetching is { } f && f.Id == id ? f.Share : null };
        _ids[item] = id;
        return item;
    }

    private string State(string id) => _all.Fetching is { } f && f.Id == id ? $"{f.Share:0%}" : _all.Installed.FirstOrDefault(m => m.Id == id) is not { } m ? "Add"
        : _all.Problem(id) is not null ? "Error" : _all.NewerOf(m) is { } newer ? $"Update to {newer.Version}{Off(id)}"
        : _all.RunsStill(id) is not null ? $"Restart for {m.Version}{Off(id)}" : $"{m.Version}   ·   {(_all.IsOn(id) ? "On" : "Off")}";

    private string Off(string id) => _all.IsOn(id) ? "" : "   ·   Off";

    private async void Add(string id)
    {
        if (_all.Fetching is not null) return;
        _said.Remove(id);
        if (await _all.Add(id) is { } problem) _said[id] = problem;
        else Sounds.Play(Cue.Open);
        Fill();
    }

    /// <summary>The page of one that is here, with the switch that turns it on and off and what it has to set.</summary>
    private void Enter(string id) => _open(_all.NameOf(id));

    /// <summary>Highlights the line of this plugin.</summary>
    public void Go(string id)
    {
        for (var i = 0; i < _list.Count; i++) if (_ids.GetValueOrDefault(_list[i]) == id) { _list.Focus(i, moving: false); return; }
    }

    /// <summary>What is new in a plugin with an update, whether that is here already or not.</summary>
    private News? NewsOf(string id) => _all.Installed.FirstOrDefault(m => m.Id == id) is not { } m ? null
        : _all.NewerOf(m) is { } newer ? _all.NewsOf(m, newer.Version) : _all.RunsStill(id) is not null ? _all.NewsOf(m, m.Version) : null;

    private void Explain(MenuItem item)
    {
        var id = _ids.GetValueOrDefault(item);
        var m = _all.Installed.FirstOrDefault(m => m.Id == id);
        var p = _all.Registry?.Plugins.FirstOrDefault(p => p.Id == id);
        var release = p?.Newest(PluginApi.Oldest, PluginApi.Version);
        var requires = m?.Requires ?? release?.Requires;
        var lines = new List<(string Text, Brush Colour)>();
        if (item.Label == Restart) lines.Add(($"Updates are ready and will be installed when VibeCast restarts: {string.Join(", ", _all.Waiting.Select(w => $"{w.Name} {w.Version}"))}. Press OK to restart. VibeCast reopens automatically.", Theming.Dim));
        else if (item.Label == UpdateAll) lines.Add(($"{string.Join(". ", _all.Outdated.Select(o => $"{o.Name}: {o.Version} to {_all.NewerOf(o)!.Version}"))}. Press OK to update {(_all.Outdated.Count == 1 ? "it" : "them all")}.", Theming.Dim));
        else if (item.Label == WhatsNew)
            foreach (var n in _all.NewsOfAll(false))
            {
                lines.Add(($"{n.Name}   {n.Range}", Theming.Accent));
                foreach (var change in n.Versions.SelectMany(v => v.Items).Take(2)) lines.Add(("•  " + change, Ui.Text));
                if (n.Versions.Sum(v => v.Items.Count) is > 2 and var count) lines.Add(($"And {count - 2} more changes", Theming.Dim));
            }
        else if (item.Label == "Check for updates") lines.Add(($"{_all.ListProblem ?? (_all.Looked is { } at ? $"Last checked at {at:t}." : "")} Updates are {(_shell.Settings.AutoUpdate ? "checked every 15 minutes and downloaded automatically when nothing is playing" : "not downloaded automatically, because automatic updates are off")}.", Theming.Dim));
        else if (id is null) lines.Add((item.Help ?? "Plugins add things to VibeCast. They come from VibeCast's repository on GitHub or from your VibeCast server, and each download is verified before it's used.", Theming.Dim));
        else
        {
            lines.Add((p?.Description is { Length: > 0 } d ? d : m?.Description ?? "", Theming.Dim));
            if (id is not null && _said.GetValueOrDefault(id) is { } said) lines.Add((said, Ui.Danger));
            if (_all.Problem(id!) is { } problem) lines.Add((problem, Ui.Danger));
            if (requires is { Count: > 0 }) lines.Add(($"Requires {string.Join(" and ", requires.Keys.Select(_all.NameOf))}{(m is null ? ", which will also be added" : "")}.", Theming.Dim));
            var newer = m is null ? null : _all.NewerOf(m);
            var still = m is null ? null : _all.RunsStill(m.Id);
            if (newer is not null) lines.Add(($"Version {newer.Version} is available. Press OK for its settings and the update.", Theming.Accent));
            else if (still is not null) lines.Add(($"Version {m!.Version} is ready and will be installed when VibeCast restarts.", Theming.Accent));
            if (NewsOf(id!) is { Versions.Count: > 0 } news)
            {
                var items = news.Versions.SelectMany(v => v.Items).ToList();
                var few = items.Count <= MostChanges + 1 ? items.Count : MostChanges;
                lines.Add(($"What's new since {news.Has}", Ui.Text));
                foreach (var change in items.Take(few)) lines.Add(("•  " + change, Ui.Text));
                if (items.Count > few) lines.Add(($"And {items.Count - few} more changes", Theming.Accent));
            }
            if (m is not null && _all.TooNew(m) is { } later) lines.Add((_all.Coming(m.Id) == later ? $"Version {later} is ready and will be installed with the next VibeCast update."
                : $"Version {later} requires a newer version of VibeCast. Update VibeCast to get it.", Theming.Dim));
            lines.Add((string.Join("   ·   ", new[] { m is not null ? $"Installed version: {still ?? m.Version}" : release is not null ? $"Version {release.Version}" : "", p?.Author is { Length: > 0 } a ? $"By {a}" : "",
                m is null && release is not null ? $"{Math.Max(1, release.Size >> 20)} MB" : "" }.Where(s => s.Length > 0)), Theming.Dim));
            if (_all.ServerOf(id!) is { } server) lines.Add((m is null ? $"Only for people on {server}. It isn't in VibeCast's public list. Like every plugin it has full access to this PC, so add it only if you trust whoever runs the server." : $"Comes from {server}, with its updates.", Theming.Dim));
            if (m is null) lines.Add(("Press OK to add it.", Ui.Text));
            else if (newer is null) lines.Add((_all.IsOn(m.Id) ? "Press OK for its settings." : "It's off. Press OK to turn it on or see its settings.", Ui.Text));
        }
        lines = [.. lines.Select(l => (InHand.Say(l.Text), l.Colour))];
        var key = item.Label + string.Join("\n", lines.Select(l => l.Text));
        if (key == _explained) return;
        _explained = key;
        var icon = MenuIcons.Draw(item.Icon ?? MenuIcons.Plugin, 38, Theming.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new LookBorder { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = Theming.Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left };
        var s = Ui.Stack(badge, Ui.Label(id is null && item.Label is not (Restart or UpdateAll or WhatsNew or "Check for updates") ? "Plugins" : item.Label, 32, bold: true).Margin(0, 22, 0, 0));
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
