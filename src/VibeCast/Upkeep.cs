using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Everything that is said and asked about new versions of VibeCast and its plugins: the card when one is ready, the list of what is new, the questions before
/// a restart, and the line in the menu. The window only says when there is room for it.
/// </summary>
internal sealed class Upkeep
{
    private readonly MainWindow _window;

    public Upkeep(MainWindow window, Transform scale)
    {
        _window = window;
        Card = new UpdateNotice(RestartNow, ShowNews) { LayoutTransform = scale };
        List = new ChangesPage { LayoutTransform = scale };
    }

    /// <summary>The small card.</summary>
    public UpdateNotice Card { get; }
    /// <summary>The page with what is new in each version.</summary>
    public ChangesPage List { get; }
    /// <summary>One of the two is there.</summary>
    public bool IsOpen => Card.IsOpen || List.IsOpen;
    /// <summary>It closes to start again as the new version.</summary>
    public bool Restarting { get; private set; }

    /// <summary>Once the window knows what is new.</summary>
    public void Begin()
    {
        _brought = Brought();
        _window.Updates.Changed += () => { if (_window.Updates.Ready) _noticeTimer.Start(); };
        _window.Updates.Changed += TellChanges;
        _window.Updates.Started += ShowArriving;
        _noticeTimer.IsEnabled = _window.Updates.Ready || _brought.Count > 0;
        _noticeTimer.Tick += (_, _) => OfferUpdate();
        _window.Plugins.Changed += () => { if (PluginsToTell is not null) _noticeTimer.Start(); };
    }

    public void Close()
    {
        Card.Close();
        List.Close();
    }

    /// <summary>The menu opens, and nothing in it was pressed yet.</summary>
    public void MenuOpens() => (_updating, _updateAsked) = (false, false);
    /// <summary>What was asked for goes on arriving, and the card offers it.</summary>
    public void MenuGone() => _updating = false;

    private List<News> _brought = []; // What the update that was just put in brought, until it has been shown.
    private readonly System.Windows.Threading.DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _noticed;

    /// <summary>Shows the notice once for each version, when nothing plays and nobody has pressed anything for a moment.</summary>
    private void OfferUpdate()
    {
        var version = _window.Updates.ReadyVersion == _noticed ? null : _window.Updates.ReadyVersion;
        var plugins = _window.Updates.Ready ? null : PluginsToTell; // An update of VibeCast brings them in as well.
        if (version is null && _brought.Count == 0 && _updated.Count == 0 && plugins is null) { _noticeTimer.Stop(); return; }
        if (version is not null && _listedFor != version) { _listedFor = version; _listing = _window.Plugins.Refresh(); } // So that the card can say whether the plugins have an update too.
        if (!_listing.IsCompleted) return;
        if (_updated.Count > 0) BringPlugins();
        if (version is null && _brought.Count == 0 && plugins is null) return;
        if (_window.DrawsItself(false)) return; // Neither over a game room, nor while it is still being built.
        if (_window.Saver.On || _window.Carded || _window.Ends || _window.Opening.Arriving || _window.Playback.Active || _window.Playback.Ending || _window.Web.Active || _window.Home.Covering || _window.Escape.IsOpen || _window.Typing || _window.Page is { Busy: true }
            || _window.WindowState == WindowState.Minimized || Environment.TickCount64 - _window.LastInput < 3000) return;
        _window.Preview.Stop(); // A video window would lie over the card.
        Sounds.Play(Cue.Home);
        _untold = (_noticed, _noticedPlugins, _brought);
        if (_brought.Count > 0)
        {
            Card.Tell(_brought);
            _brought = [];
            if (!_noNotes) _window.Settings.LastPlugins = _window.Plugins.Versions.ToDictionary(p => p.Key, p => _window.Plugins.RunsStill(p.Key) ?? p.Value);
            _window.Settings.Save();
            return;
        }
        if (version is null)
        {
            _noticedPlugins = plugins;
            Card.OfferPlugins(_window.Plugins.Waiting.Select(m => _window.Plugins.NewsOf(m, m.Version)).ToList(), Restart);
            return;
        }
        _noticed = version;
        _window.Home.OfferUpdate(RestartToUpdate);
        var more = NewPlugins;
        var along = _window.Plugins.Waiting.Select(m => $"{m.Name} {m.Version}").ToList();
        Card.Offer(version!, [OwnNews(_window.Updates.ReadyChanges, version), .. _window.Plugins.NewsOfAll(true)], more.Count > 0 ? more.Count == 1 ? "A plugin has an update too." : $"{more.Count} plugins have updates too." : along.Count > 0 ? $"{Listed(along)} will also be installed." : "",
            more.Count > 0 ? () => FetchPlugins(() => { }) : null);
    }

    private (string? Version, string? Plugins, List<News> Brought) _untold; // As it was before the card that is open now.

#if DEBUG
    internal void PretendUpdated() { _brought = [OwnNews([.. ChangesPage.Own.Take(1)], Updates.Version)]; _noticeTimer.Start(); }
#endif

    /// <summary>
    /// A card that such a window has come to lie over can't be seen, and would go on taking every key. So it goes, and comes again when
    /// there is room for it.
    /// </summary>
    public void Uncard()
    {
        if (!Card.IsOpen && !List.IsOpen || !_window.DrawsItself(true)) return;
        _window.Log.Say("A card was open behind the page, and is closed");
        PutAside();
    }

    /// <summary>Takes away the card about updates. It comes again when there is room for it.</summary>
    public void PutAside()
    {
        List.Close();
        if (!Card.IsOpen) return;
        Card.Close();
        (_noticed, _noticedPlugins, _brought) = _untold;
        _noticeTimer.Start();
    }

    private string? _noticedPlugins;
    /// <summary>The plugins that wait for a restart, unless that has been told already.</summary>
    private string? PluginsToTell => _window.Plugins.Waiting is { Count: > 0 } w && string.Join(", ", w.Select(m => $"{m.Name} {m.Version}")) is var names && names != _noticedPlugins ? names : null;

    /// <summary>What is new since the version that ran last. Empty when that was this one, and at the very first start.</summary>
    private List<News> Brought()
    {
        var last = _window.Settings.LastVersion;
        if (last == Updates.Version) return [];
        _window.Settings.LastVersion = Updates.Version;
        if (!_window.Settings.Existed) return []; // Saved with the first real setting, or on exit.
        _window.Settings.Save();
        var now = Version.Parse(Updates.Version);
        // Versions before 0.1.13 did not write down their number.
        var all = Version.TryParse(last, out var before) ? Changes.Between(ChangesPage.Own, before, now) : ChangesPage.Own.Where(v => v.Number == now).ToList();
        return all.Count == 0 ? [] : [new(News.Own, MenuIcons.Logo, last ?? Updates.Version, Updates.Version, all)];
    }

    private List<(PluginManifest Plugin, string From)> _updated = []; // Plugins that were updated since the last start, until their notes are here.
    private bool _noNotes; // They could not be read this time.

    /// <summary>Finds the plugins that run in a newer version than at the last start.</summary>
    public void NotePlugins()
    {
        var had = _window.Settings.LastPlugins;
        if (had is not null)
            _updated = _window.Plugins.Installed.Where(m => _window.Plugins.Runs(m.Id) && _window.Plugins.Versions.ContainsKey(m.Id) && had.TryGetValue(m.Id, out var before) && Core.Plugins.Parse(before) < Core.Plugins.Parse(m.Version)).Select(m => (m, had[m.Id])).ToList();
        if (_updated.Count > 0)
        {
            _listing = _window.Plugins.Refresh(); // The notes come with the list.
            _noticeTimer.Start();
            return;
        }
        if (had is not null && had.Count == _window.Plugins.Versions.Count && !had.Except(_window.Plugins.Versions).Any()) return;
        _window.Settings.LastPlugins = _window.Plugins.Versions; // Saved with the next setting, or on exit.
    }

    /// <summary>Adds what the updated plugins bring to what is told. Without the internet that waits for the next start.</summary>
    private void BringPlugins()
    {
        if (_window.Plugins.Registry is not null)
        {
            var news = _updated.Select(u => _window.Plugins.NewsOf(u.Plugin, u.From, u.Plugin.Version)).Where(n => n.Versions.Count > 0).ToList();
            _brought = [.. _brought, .. news];
            if (news.Count == 0) _window.Settings.LastPlugins = _window.Plugins.Versions;
        }
        else _noNotes = true;
        _updated = [];
    }

    /// <summary>Every version of VibeCast and its plugins, with what newer ones bring on top. Those are looked up while it is open already.</summary>
    public async void ShowChanges(string? at = null)
    {
        _window.Preview.Stop();
        List.Open(History, ChangesPage.Kind.History, at);
        TellChanges();
        _window.Updates.LookUp();
        if (_window.Plugins.Looked is { } looked && DateTime.Now - looked < TimeSpan.FromMinutes(5)) return;
        await _window.Plugins.Refresh();
        TellChanges();
    }
    private List<News> History => [OwnNews([.. _window.Updates.NewerChanges, .. ChangesPage.Own], null), .. _window.Plugins.Installed.Select(_window.Plugins.HistoryOf).Where(n => n.Versions.Count > 0)];
    private static News OwnNews(IReadOnlyList<VersionChanges> versions, string? gets) => new(News.Own, MenuIcons.Logo, Updates.Version, gets, versions);

    public void ShowPluginNews() => ShowNews(_window.Plugins.NewsOfAll(false));

    /// <summary>Only these, and all of them.</summary>
    private void ShowNews(IReadOnlyList<News> news)
    {
        if (news.Count == 0) return;
        _window.Preview.Stop();
        List.Open(news, ChangesPage.Kind.Given);
    }

    /// <summary>What the update brings that was just asked for, while it arrives. Not over a film, or anything else opened since.</summary>
    private void ShowArriving()
    {
        if (_window.Ends || _window.Playback.Active || _window.Playback.Ending || _window.Web.Active || _window.Escape.IsOpen || _window.Typing || Card.IsOpen || _window.Welcoming || _window.Page is { Busy: true } || _window.DrawsItself(false)) return;
        _window.Preview.Stop();
        List.Open(ArrivingNews, ChangesPage.Kind.Arriving);
        TellChanges();
    }
    private List<News> ArrivingNews => [OwnNews(_window.Updates.NewerChanges, _window.Updates.Newest?.ToString()), .. _window.Plugins.NewsOfAll(true)];

    private void TellChanges()
    {
        if (!List.IsOpen || List.For == ChangesPage.Kind.Given) return;
        var arriving = List.For == ChangesPage.Kind.Arriving;
        List.Fill(arriving ? ArrivingNews : History);
        var ready = arriving && _window.Updates.Ready && !_window.Updates.Busy;
        List.Say(_window.Updates.News, _window.Updates.Share, ready ? RestartToUpdate : null);
        if (!ready || _noticed == _window.Updates.ReadyVersion) return;
        _noticed = _window.Updates.ReadyVersion; // This page has said it, so the card need not.
        _window.Home.OfferUpdate(RestartToUpdate);
    }

    // ---- Plugins that are updated along with VibeCast ----

    private string? _listedFor;
    private Task _listing = Task.CompletedTask;

    private IReadOnlyList<(PluginManifest Plugin, PluginRelease Release)> NewPlugins => _window.Plugins.Updatable(_window.Updates.Ready);
    private static string PluginNames(IEnumerable<(PluginManifest Plugin, PluginRelease Release)> of) => Listed(of.Select(u => $"{u.Plugin.Name} {u.Release.Version}").ToList());
    private static string Listed(IReadOnlyList<string> of) => of.Count < 2 ? string.Concat(of) : $"{string.Join(", ", of.SkipLast(1))} and {of[^1]}";

    /// <summary>Whether the plugins are to be updated too, with what is new in them.</summary>
    private IEnumerable<MenuItem> PluginQuestion()
    {
        var more = NewPlugins;
        if (_window.Updates.Ready)
        {
            if (more.Count > 0) yield return new("Update all", () => FetchPlugins(_window.Escape.Closed), Then.Open) { Icon = MenuIcons.Update, Help = $"Downloads {PluginNames(more)}, then restarts once to install everything." };
            yield return new("Update VibeCast only", RestartNow, Then.Leave) { Icon = MenuIcons.Logo, About = News.Own, Value = () => _window.Updates.ReadyVersion ?? "", Help = "Restarts now. You can update the plugins later." };
        }
        else if (more.Count > 0) yield return new(more.Count == 1 ? "Update" : "Update all", () => FetchPlugins(_window.Escape.Closed), Then.Open) { Icon = MenuIcons.Update, Help = "Downloads the updates, then restarts VibeCast. It reopens automatically." };
        else yield return new("Restart now", Restart, Then.Leave) { Icon = MenuIcons.Reload, Help = "The updates are downloaded and will be installed. VibeCast reopens automatically." };
        yield return new("Not now", () => { }) { Icon = MenuIcons.Check, Help = "You can update later." };
        yield return MenuItem.Heading("What's new in your plugins");
        foreach (var n in _window.Plugins.NewsOfAll(_window.Updates.Ready))
            yield return new(n.Name, () => { }, Then.Stay) { Icon = n.Icon, About = n.Name, Value = () => n.Range, Help = $"{n.Count} since your version." };
    }

    /// <summary>The release notes beside the question: the plugins, and VibeCast when it is updated too.</summary>
    private List<News> QuestionNews => [.. _window.Plugins.NewsOfAll(_window.Updates.Ready), .. _window.Updates.Ready ? new[] { OwnNews(_window.Updates.ReadyChanges, _window.Updates.ReadyVersion) } : []];

    /// <summary>Fetches what is new in the plugins, in sight, and restarts. Closing the list before that calls the restart off.</summary>
    /// <param name="closed">What to do then, such as playing on.</param>
    private async void FetchPlugins(Action closed)
    {
        var all = NewPlugins;
        var (off, open, done) = (false, true, new HashSet<string>());
        var app = _window.Updates.Ready;
        var news = QuestionNews; // Something to read meanwhile.
        _window.Escape.Open(null, () => { open = false; if (!off) closed(); }, () => all.Select(u => new MenuItem(u.Plugin.Name, () => { }, Then.Stay)
        {
            Icon = u.Plugin.Icon ?? MenuIcons.Plugin, About = u.Plugin.Name, Progress = () => _window.Plugins.Fetching is { } f && f.Id == u.Plugin.Id ? f.Share : null, Help = "VibeCast restarts automatically when the downloads finish. Press Back to cancel.",
            Value = () => _window.Plugins.Fetching is { } f && f.Id == u.Plugin.Id ? $"{f.Share:0%}" : done.Contains(u.Plugin.Id) ? "Ready" : u.Release.Version,
        }), "Updating plugins", news: news);
        _window.Plugins.Changed += Paint;
        Dictionary<string, string> problems;
        try { problems = await _window.Plugins.UpdateAll(app); }
        finally { _window.Plugins.Changed -= Paint; }
        if (!open || _window.Ends) return;
        off = true;
        if (problems.Count == 0)
        {
            _window.Escape.Close();
            if (app) RestartNow(); else Restart();
            return;
        }
        _window.Escape.Open(null, closed, () =>
        [
            new("Try again", () => FetchPlugins(closed), Then.Open) { Icon = MenuIcons.Reload, Help = string.Join(" ", problems.Select(p => $"{_window.Plugins.NameOf(p.Key)}: {p.Value}")) },
            .. app ? new MenuItem[] { new("Update VibeCast only", RestartNow, Then.Leave) { Icon = MenuIcons.Logo, Help = "You can update the plugins later." } } : [],
            new("Not now", () => { }) { Icon = MenuIcons.Check, Help = "You can update later." },
        ], "Some plugins couldn't be updated");

        void Paint()
        {
            var left = _window.Plugins.Updatable(app);
            foreach (var u in all) if (left.All(l => l.Plugin.Id != u.Plugin.Id)) done.Add(u.Plugin.Id);
            if (open) _window.Escape.Refresh();
        }
    }

    public async void LookForUpdate()
    {
        if (_window.Updates.Ready) { RestartToUpdate(); return; }
        if (_window.Updates.Busy) { _ = _window.Updates.Check(true); return; } // Shows how far it is.
        await Task.WhenAll(_window.Updates.Check(true), _window.Plugins.Refresh());
        // An update of VibeCast shows itself, and asks about the plugins when it goes in.
        if (_window.Updates.Ready || _window.Updates.Busy || NewPlugins.Count + _window.Plugins.Waiting.Count == 0) return;
        if (_window.Ends || _window.Undisturbed || _window.Escape.IsOpen || _window.Typing || _window.Carded) return;
        _noticedPlugins = PluginsToTell ?? _noticedPlugins; // The card need not say it again.
        _window.Escape.Open(null, () => { }, PluginQuestion, "Update your plugins?", news: QuestionNews);
    }

    // ---- The line of the home page's menu ----

    public const string UpdateHelp = "Downloads the newest version, then restarts VibeCast automatically.";
    /// <summary>It was pressed, and VibeCast restarts as soon as the update is here. Closing the menu before that calls the restart off.</summary>
    private bool _updating;
    /// <summary>It was pressed since the menu came up.</summary>
    private bool _updateAsked;
    public bool Asked => _updateAsked;
    private int _updateTurn;

    public async void UpdateFromMenu()
    {
        if (_updating || _asking) return;
        _updating = _updateAsked = true;
        var turn = ++_updateTurn;
        var plugins = _window.Plugins.Refresh();
        var looked = _window.Updates.CheckToEnd();
        // One that waits already may no longer be the newest. When GitHub doesn't answer, it goes in as it is.
        if (_window.Updates.Ready) await Task.WhenAny(looked, Task.Delay(5000));
        if (!_window.Updates.Ready || _window.Updates.Share is not null) await looked;
        await Task.WhenAny(plugins, Task.Delay(3000));
        if (turn != _updateTurn || !_updating || _window.Ends || !_window.Escape.IsOpen) return;
        _updating = false;
        if (_window.Updates.Ready) RestartToUpdate();
        else if (NewPlugins.Count + _window.Plugins.Waiting.Count > 0) // As in the settings.
        {
            _noticedPlugins = PluginsToTell ?? _noticedPlugins;
            _window.Escape.Open(null, () => { }, PluginQuestion, "Update your plugins?", news: QuestionNews);
        }
    }

#if DEBUG
    /// <summary>For checks: gets what a restart would have been for, and nothing restarts.</summary>
    internal Action<string>? InsteadOfRestart;
#endif

    private bool _asking;

    public async void RestartToUpdate()
    {
        if (_window.Ends || _asking) return;
        var menu = _window.Escape.IsOpen;
        if (_window.Plugins.Looked is not { } at || DateTime.Now - at > TimeSpan.FromHours(1))
        {
            // Without the internet, the update must not have to wait for the list of plugins.
            _asking = true;
            await Task.WhenAny(_window.Plugins.Refresh(), Task.Delay(3000));
            _asking = false;
            if (_window.Ends || menu != _window.Escape.IsOpen) return; // Somebody went on to something else.
        }
        if (NewPlugins.Count > 0) _window.Escape.Open(null, _window.Escape.Closed, PluginQuestion, "Update plugins too?", news: QuestionNews);
        else
        {
            _window.Escape.Drop();
            RestartNow();
        }
    }

    private void RestartNow()
    {
        if (_window.Ends) return;
#if DEBUG
        if (InsteadOfRestart is { } instead) { instead($"VibeCast {_window.Updates.ReadyVersion}"); return; }
#endif
        Restarting = true;
        _window.Close();
    }

    /// <summary>For a plugin whose new version is waiting. An update of VibeCast goes in along the way.</summary>
    public void Restart()
    {
        if (_window.Ends) return;
        if (_window.Updates.Ready) { RestartToUpdate(); return; }
#if DEBUG
        if (InsteadOfRestart is { } instead) { instead("plugins"); return; }
#endif
        Program.StartAgain = true;
        _window.Close();
    }
}
