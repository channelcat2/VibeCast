using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Opens the page of a title of Discover.</summary>
public static class Discover
{
    public static void Open(IShell shell, PlexItem item, bool samePlex)
    {
        if (item.Found is not { } f) return;
        if (f.IsLink) { if (shell.Plugins.Downloads is { } d) shell.Open(d.Connect()); }
        else shell.Open(new FoundScreen(shell, f.Type, f.Id, f.PlexId, item, samePlex));
    }

    /// <summary>For a title of Plex: what can still be fetched for it, such as a better copy or missing episodes.</summary>
    /// <param name="upgrade">Its upgrade to 4K has the focus.</param>
    public static void OpenFor(IShell shell, PlexItem plex, bool upgrade = false)
    {
        if (plex.TmdbId is { } id) shell.Open(new FoundScreen(shell, plex.Type == "show" ? "tv" : "movie", id, null, plex, false) { ToUpgrade = upgrade });
    }

    /// <summary>The way to connect the plugin that downloads, as one more title in the rows of Discover.</summary>
    public static PlexItem ConnectTile(IDownloadSource source) => new FoundTitle { Type = "link", Title = $"Connect {source.Name}", Year = "For downloads", Overview = source.About }.ToItem();
}

/// <summary>
/// New, trending and recommended films and series, as rows for the home page. From Plex's catalog online, which needs nothing more
/// than the Plex sign-in, or from the plugin that downloads once it is connected, which can also fetch them and shows what it is fetching now.
/// </summary>
public sealed class DiscoverFeed
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    private readonly IShell _shell;
    private readonly Func<bool> _shown;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private List<PlexItem> _downloading = [], _finished = [], _recommended = [];
    private List<(string Title, List<PlexItem> Items)> _rows = [];
    private string? _plexServer, _progressSeen;
    private IDownloadSource? _from;
    private DateTime _loaded;
    private int _turn;

    /// <summary>Something new to show.</summary>
    public event Action? Changed;

    /// <summary>shown: whether the rows can be seen now. Downloads are followed only then.</summary>
    public DiscoverFeed(IShell shell, Func<bool> shown)
    {
        (_shell, _shown) = (shell, shown);
        _timer.Tick += async (_, _) =>
        {
            if (_shell.Downloads is null) _timer.Stop();
            else if (_shown()) await LoadProgress();
        };
    }

    /// <summary>Why the plugin's rows are missing, when it is connected but did not answer.</summary>
    public string? Problem { get; private set; }

    /// <summary>The downloads go to the Plex server that VibeCast shows, so a title it has can be opened there.</summary>
    public bool SamePlex => _plexServer is not null && _plexServer == _shell.Settings.ServerId && _shell.Server is not null;

    public List<(string Title, List<PlexItem> Items)> Rows
    {
        get
        {
            var rows = new List<(string Title, List<PlexItem> Items)>();
            if (_downloading.Count > 0) rows.Add(("Downloading", _downloading));
            if (_finished.Count > 0) rows.Add(("Recently downloaded", _finished));
            if (_recommended.Count > 0) rows.Add(("Recommended for you", _recommended));
            rows.AddRange(_rows);
            if (_shell.Downloads is null && rows.Count > 0 && _shell.Plugins.Downloads is { } source) rows.Add(("Downloads", [Discover.ConnectTile(source)]));
            return rows;
        }
    }

    /// <summary>Somebody else watches, so what was recommended is not for them.</summary>
    public void Forget()
    {
        _turn++;
        (_downloading, _finished, _recommended, _rows, _progressSeen, _from, _loaded) = ([], [], [], [], null, null, default);
    }

    /// <summary>Loads the rows, unless they are fresh. The progress of downloads follows while they are shown.</summary>
    public async void Start()
    {
        // What follows an await only comes back to the thread of the interface if it began there.
        if (!_timer.Dispatcher.CheckAccess() || SynchronizationContext.Current is null) { _ = _timer.Dispatcher.BeginInvoke(Start); return; }
        if (_shell.Downloads is not null && !_timer.IsEnabled) _timer.Start();
        if (_shell.Downloads == _from && DateTime.UtcNow - _loaded < Fresh)
        {
            await LoadProgress();
            return;
        }
        if (_shell.Downloads != _from) (_downloading, _finished, _recommended, _rows, _progressSeen) = ([], [], [], [], null);
        (_from, _loaded) = (_shell.Downloads, DateTime.UtcNow);
        var turn = ++_turn;
        if (_shell.Downloads is { } d && await LoadSource(d, turn)) return;
        await LoadPlex(turn);
    }

    private void Say()
    {
        if (_timer.Dispatcher.CheckAccess()) Changed?.Invoke();
        else _ = _timer.Dispatcher.BeginInvoke(() => Changed?.Invoke());
    }

    /// <summary>The rows of the plugin. False when it can't be reached, so Plex's own rows take their place.</summary>
    private async Task<bool> LoadSource(IDownloadSource d, int turn)
    {
        var progress = LoadProgress();
        try
        {
            var home = await d.HomeAsync();
            if (turn != _turn) return true;
            (_plexServer, Problem) = (home.PlexServer, null);
            _rows = home.Rows.Where(r => r.Items.Count > 0).Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (turn == _turn) Problem = d.Why(e);
            _loaded = default; // Try again next time.
            return false;
        }
        await progress;
        try
        {
            var seeds = await Seeds();
            if (seeds.Count == 0 || turn != _turn) return true;
            var found = await d.RecommendAsync(seeds);
            if (turn != _turn) return true;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // The other rows are still worth having.
        return true;
    }

    /// <summary>Plex's catalog online, and titles like the ones that were watched in Plex lately.</summary>
    private async Task LoadPlex(int turn)
    {
        try
        {
            var rows = await _shell.Online.RowsAsync();
            if (turn != _turn) return;
            _rows = rows.Select(r => (r.Title, r.Items.Select(i => i.ToItem()).ToList())).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _loaded = default;
            return;
        }
        try
        {
            if (_shell.Server is not { } plex) return;
            var found = await _shell.Online.RecommendAsync(await plex.GetLatelyWatchedAsync(12));
            if (turn != _turn) return;
            _recommended = found.Select(i => i.ToItem()).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    /// <summary>What was watched lately: in Plex by its TMDB number, and on Netflix by its name.</summary>
    private async Task<List<Seed>> Seeds()
    {
        var seeds = new List<Seed>();
        if (_shell.Server is { } plex)
        {
            try { seeds.AddRange((await plex.GetLatelyWatchedAsync(12)).Where(i => i.TmdbId is not null).Select(i => new Seed(i.Type == "show" ? "tv" : "movie", i.TmdbId, null))); }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
        }
        seeds.AddRange(_shell.Shelf.Places.Where(p => p.App == "netflix").Take(6).Select(p => new Seed(null, null, p.Title)));
        return seeds;
    }

    private async Task LoadProgress()
    {
        if (_shell.Downloads is not { } d) return;
        try
        {
            var list = await d.ProgressAsync();
            if (_shell.Downloads != d) return;
            var (items, recent) = (list.Items, list.Recent ?? []);
            // Drawn again only when something shows a difference.
            var seen = string.Join(";", items.Concat(recent).Select(i => $"{i.Type}{i.Id}:{i.Stage}:{i.Queue}:{(int)((i.Percent ?? 0) * 100)}"));
            if (seen == _progressSeen) return;
            _progressSeen = seen;
            _downloading = items.Select(i => i.ToItem()).ToList();
            _finished = recent.Select(i => i.ToItem()).ToList();
            Say();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }
}
