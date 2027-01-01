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
        Card = new UpdateNotice(() => Open(true), ShowNews) { LayoutTransform = scale };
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
    /// <summary>It closes to start again with new versions of plugins only.</summary>
    public bool Renewing { get; private set; }
    /// <summary>The plugins that go in with this restart, for the update screen.</summary>
    public string Along { get; private set; } = "";

    /// <summary>Once the window knows what is new.</summary>
    public void Begin()
    {
        _brought = Brought();
        _story = WentBack();
        _window.Updates.Changed += () => { if (_window.Updates.Ready) _noticeTimer.Start(); };
        _window.Updates.Changed += TellChanges;
        _noticeTimer.IsEnabled = _window.Updates.Ready || _brought.Count > 0 || _story is not null;
        _noticeTimer.Tick += (_, _) => OfferUpdate();
        _window.Plugins.Changed += () => { if (PluginsToTell is not null) _noticeTimer.Start(); };
    }

    public void Close()
    {
        Card.Close();
        List.Close();
    }

    private (string Title, string Text)? _story;
    private static string WentBackFile => System.IO.Path.Combine(Settings.Folder, "went-back.txt");

    /// <summary>What to tell when a new version did not open here and this one came back, see <see cref="LastGood"/>.</summary>
    private static (string, string)? WentBack()
    {
        try
        {
            if (!System.IO.File.Exists(WentBackFile) || System.IO.File.ReadAllLines(WentBackFile) is not [var to, var from, ..]) return null;
            return from != Updates.Version ? null : ($"Version {to} didn't open on this PC", $"So version {from} is back, with your settings and sign-ins. VibeCast skips {to} and updates again with the next version.");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Says it once, in the same way as everything else that could not be done.</summary>
    private void Tell((string Title, string Text) story)
    {
        _window.Preview.Stop();
        _window.Home.ShowMessage(story.Title, story.Text);
        _story = null;
        try { System.IO.File.Delete(WentBackFile); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
    }

    private List<News> _brought = []; // What the update that was just put in brought, until it has been shown.
    private readonly System.Windows.Threading.DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _noticed;

    /// <summary>Something may be asked now: nothing plays, nothing else is open, and nobody has pressed anything for a moment.</summary>
    internal bool Room => !_window.DrawsItself(false) // Neither over a game room, nor while it is still being built.
        && !(_window.Saver.On || _window.Carded || _window.Ends || _window.Opening.Arriving || _window.Playback.Active || _window.Playback.Ending || _window.Web.Active || _window.Home.Covering || _window.Escape.IsOpen || _window.Over.IsOpen || _window.Typing || _window.Page is { Busy: true }
            || _window.WindowState == WindowState.Minimized || Environment.TickCount64 - _window.LastInput < 3000);

    /// <summary>Shows the notice once for each version, when nothing plays and nobody has pressed anything for a moment.</summary>
    private void OfferUpdate()
    {
        var version = _window.Updates.ReadyVersion == _noticed ? null : _window.Updates.ReadyVersion;
        var plugins = _window.Updates.Ready ? null : PluginsToTell; // An update of VibeCast brings them in as well.
        if (_story is { } story) { if (Room) Tell(story); return; }
        if (version is null && _brought.Count == 0 && _updated.Count == 0 && plugins is null) { _noticeTimer.Stop(); return; }
        // Everything is offered at once. So whatever is ready first waits until it is known what else there is, and that is here too.
        if ((version ?? plugins) is { } found && _listedFor != found)
        {
            if (_window.Undisturbed) return;
            _listedFor = found;
            _listing = BringRest(version is null);
        }
        if (!_listing.IsCompleted) return;
        if (_updated.Count > 0) BringPlugins();
        if (version is null && _brought.Count == 0 && plugins is null) return;
        if (!Room) return;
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
            Card.OfferPlugins(_window.Plugins.NewsOfAll(false));
            _window.Home.OfferUpdate(RestartToUpdate);
            return;
        }
        _noticed = version;
        _window.Home.OfferUpdate(RestartToUpdate);
        Card.Offer([OwnNews(_window.Updates.ReadyChanges, version), .. _window.Plugins.NewsOfAll(true)]);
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
        if (!Card.AboutUpdates) return; // Whoever asked comes again by itself.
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
        if (_story is null && _window.Plugins.LeftOut is { } left)
        {
            _story = left.Contains(',') ? ("Some plugins are turned off", $"VibeCast didn't open with these plugins, so they are off now: {left}. You can turn them on again in Settings > Plugins.")
                : ($"{left} is turned off", $"VibeCast didn't open with this plugin. You can turn it on again in Settings > Plugins.");
            _noticeTimer.Start();
        }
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

    private void TellChanges()
    {
        if (!List.IsOpen || List.For == ChangesPage.Kind.Given) return;
        List.Fill(History);
        List.Say(_window.Updates.News, _window.Updates.Share);
    }

    // ---- Everything in one go ----

    private string? _listedFor;
    private Task _listing = Task.CompletedTask;

    /// <summary>Looks for the updates that could go in with the one that is ready, and fetches them, unless updates are only fetched when asked for.</summary>
    /// <param name="app">Only plugins are ready, so VibeCast itself is looked for too.</param>
    private async Task BringRest(bool app)
    {
        var looks = _window.Settings.AutoUpdate;
        await Task.WhenAll(_window.Plugins.Refresh(), app && looks ? _window.Updates.Check() : Task.CompletedTask);
        if (looks && !_window.Undisturbed) await _window.Plugins.UpdateAll(_window.Updates.Ready);
    }

    public const string UpdateHelp = "Updates VibeCast and your plugins in one go, then restarts once.";
    /// <summary>What is known to be new, for the line in the menu.</summary>
    public string Brief
    {
        get
        {
            var own = _window.Updates.Possible ? _window.Updates.Newest : null;
            var n = _window.Plugins.NewsOfAll(own is not null).Count;
            var plugins = n == 0 ? null : n == 1 ? "1 plugin" : $"{n} plugins";
            return own is null ? plugins ?? "" : plugins is null ? $"Version {own}" : $"{own} and {plugins}";
        }
    }
    /// <summary>There is something to update, or VibeCast can look for it.</summary>
    public bool Possible => _window.Updates.Possible || _window.Plugins.Installed.Count > 0;

    /// <summary>Opens the page with every update there is.</summary>
    /// <param name="go">Also fetches and installs all of it, without another press.</param>
    private void Open(bool go)
    {
        if (_window.Ends || _window.Over.Page is UpdateScreen) return;
        var after = _window.Escape.IsOpen ? _window.Escape.Closed : () => { }; // What the menu came up over goes on only once this page is gone.
        var on = _window.Together.Party is null ? _window.HoldAll() : null; // Whoever watches in a party doesn't stop it for the others.
        _window.Escape.Drop();
        List.Close();
        Card.Close();
        _window.Preview.Stop(); // A video window would lie over it.
        _noticed = _window.Updates.ReadyVersion ?? _noticed; // The card need not say it again.
        _noticedPlugins = PluginsToTell ?? _noticedPlugins;
        _window.Over.Open(new UpdateScreen(_window, go, _ => Install()), () => { if (Restarting || Renewing) return; after(); on?.Invoke(); });
    }

    /// <summary>Shows what there is to update.</summary>
    public void LookForUpdate() => Open(false);
    /// <summary>One press for everything: looks, downloads and restarts.</summary>
    public void UpdateFromMenu() => Open(true);
    public void RestartToUpdate() => Open(true);

#if DEBUG
    /// <summary>For checks: gets what a restart would have been for, and nothing restarts.</summary>
    internal Action<string>? InsteadOfRestart;
#endif

    /// <summary>All that is here goes in now.</summary>
    private void Install()
    {
        var own = _window.Updates.Ready;
        var names = _window.Plugins.Waiting.Select(m => m.Name).Concat(own ? _window.Plugins.Installed.Where(m => _window.Plugins.Coming(m.Id) is not null).Select(m => m.Name) : []).Distinct().ToList();
        Along = names.Count > 2 ? $"{names.Count} plugins" : string.Join(" and ", names);
        if (own) RestartNow(); else Again(true);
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

    /// <summary>Closes and opens again. Plugins whose new version is waiting take over with that.</summary>
    public void Restart() => Again(_window.Plugins.Waiting.Count > 0);

    /// <param name="screen">With the update screen in between.</param>
    private void Again(bool screen)
    {
        if (_window.Ends) return;
        if (_window.Updates.Ready) { RestartToUpdate(); return; }
#if DEBUG
        if (InsteadOfRestart is { } instead) { instead("plugins"); return; }
#endif
        Renewing = screen;
        if (Along == "") Along = _window.Plugins.Waiting is [var one] ? one.Name : "your plugins";
        Program.StartAgain = true;
        _window.Close();
    }
}
