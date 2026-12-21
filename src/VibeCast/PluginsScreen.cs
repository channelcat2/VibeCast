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
    private readonly MenuList _list = new(62, 24) { Active = false, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _detail = new()
    {
        CornerRadius = new CornerRadius(26), Background = Ui.Panel, Padding = new Thickness(34, 32, 34, 32), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
    };
    private readonly Dictionary<MenuItem, string> _ids = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, string> _said = [];
    private string _shown = "", _explained = "";

    public PluginsScreen(IShell shell)
    {
        (_shell, _all) = (shell, shell.Plugins);
        _list.Highlighted += Explain;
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
        var key = string.Join(",", here.Select(m => m.Id)) + "|" + string.Join(",", more.Select(p => p.Id)) + "|" + _all.ListProblem + (_all.Registry is null);
        if (key == _shown) { _list.Paint(); if (_list.Selected is { } now) Explain(now); return; }
        _shown = key;
        var was = _list.Selected is { } s ? _ids.GetValueOrDefault(s) : null;
        _ids.Clear();
        var items = new List<MenuItem> { MenuItem.Heading("Plugins") };
        foreach (var m in here) items.Add(Line(m.Id, m.Name, m.Icon, () => Offer(m.Id)));
        if (here.Count == 0) items.Add(new("None yet", () => { }, Then.Stay) { Icon = MenuIcons.Plugin });
        items.Add(MenuItem.Heading("More to add"));
        foreach (var p in more) items.Add(Line(p.Id, p.Name, p.Icon, () => Add(p.Id)));
        if (_all.ListProblem is { } problem && _all.Registry is null) items.Add(new("Try again", () => _ = _all.Refresh(), Then.Stay) { Icon = MenuIcons.Reload, Help = problem });
        else if (more.Count == 0) items.Add(new(_all.Registry is null ? "Looking…" : "You have them all", () => _ = _all.Refresh(), Then.Stay) { Icon = MenuIcons.Check });
        _list.Fill(items, Math.Max(1, items.FindIndex(i => was is not null && _ids.GetValueOrDefault(i) == was)));
    }

    private MenuItem Line(string id, string name, string? icon, Action act)
    {
        MenuItem item = new(name, act, Then.Stay) { Icon = icon ?? MenuIcons.Plugin, Value = () => State(id), Progress = () => _all.Fetching is { } f && f.Id == id ? f.Share : null };
        _ids[item] = id;
        return item;
    }

    private string State(string id) => _all.Fetching is { } f && f.Id == id ? $"{f.Share:0%}" : _all.Installed.FirstOrDefault(m => m.Id == id) is not { } m ? "Add"
        : _all.Problem(id) is not null ? "Has a problem" : !_all.IsOn(id) ? "Off" : _all.Waits(id) ? "Restart to update" : _all.NewerOf(m) is not null ? "Update ready" : "On";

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
        var items = new List<MenuItem>
        {
            new("On", () => _all.Turn(id, !_all.IsOn(id)), Then.Stay)
            {
                Icon = MenuIcons.Exit, On = () => _all.IsOn(id),
                Help = need.Count > 0 ? $"{string.Join(" and ", need)} needs it, and is turned off with it." : m.Requires.Count > 0 ? $"Turning it on also turns on {string.Join(" and ", m.Requires.Keys.Select(_all.NameOf))}." : "Works at once.",
            },
        };
        if (SettingsScreen.HasSection(_shell, id)) items.Add(new("Its settings", () => _shell.ShowSettings(m.Name)) { Icon = MenuIcons.Settings });
        if (_all.NewerOf(m) is { } newer) items.Add(new($"Update to {newer.Version}", () => Add(id)) { Icon = MenuIcons.Update, Help = newer.Changes.Count > 0 ? string.Join(". ", newer.Changes) : "Takes over the next time VibeCast starts." });
        if (_all.Waits(id)) items.Add(new("Restart VibeCast", _shell.Restart, Then.Leave) { Icon = MenuIcons.Reload, Help = "The new version of the plugin takes over then." });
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
        if (id is null) lines.Add((item.Help ?? "Plugins add things to VibeCast. Each one comes from the list in VibeCast's own repository on GitHub, and is checked against it before it is used.", Ui.Dim));
        else
        {
            lines.Add((p?.Description is { Length: > 0 } d ? d : m?.Description ?? "", Ui.Dim));
            if (id is not null && _said.GetValueOrDefault(id) is { } said) lines.Add((said, Ui.Danger));
            if (_all.Problem(id!) is { } problem) lines.Add((problem, Ui.Danger));
            if (requires is { Count: > 0 }) lines.Add(($"Uses {string.Join(" and ", requires.Keys.Select(_all.NameOf))}{(m is null ? ", which comes along" : "")}.", Ui.Dim));
            lines.Add((string.Join("   ·   ", new[] { m is not null ? $"Version {m.Version}" : release is not null ? $"Version {release.Version}" : "", p?.Author is { Length: > 0 } a ? $"By {a}" : "",
                m is null && release is not null ? $"{Math.Max(1, release.Size >> 20)} MB" : "" }.Where(s => s.Length > 0)), Ui.Dim));
            if (m is null) lines.Add(("Press OK to add it.", Ui.Text));
        }
        var key = item.Label + string.Join("\n", lines.Select(l => l.Text));
        if (key == _explained) return;
        _explained = key;
        var icon = MenuIcons.Draw(item.Icon ?? MenuIcons.Plugin, 38, Ui.Accent);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border { Width = 76, Height = 76, CornerRadius = new CornerRadius(22), Background = OptionsPage.Tint, Child = icon, HorizontalAlignment = HorizontalAlignment.Left };
        var s = Ui.Stack(badge, Ui.Label(id is null ? "Plugins" : item.Label, 32, bold: true).Margin(0, 22, 0, 0));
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
