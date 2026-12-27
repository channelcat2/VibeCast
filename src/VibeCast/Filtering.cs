using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The filters of films and videos. What is chosen is for the video that is being watched, unless it is set for its series or the app.</summary>
internal sealed class Filtering(MainWindow window)
{
    private readonly MainWindow _window = window;

    /// <summary>The live preview, with its line at the top of the screen.</summary>
    public FilterTry Trying { get; } = new(window);

    /// <summary>Another page is there, which has not said what it plays.</summary>
    public void Forget() => _webWatched = null;

    /// <summary>What the page of an app plays, asked when the menu opens and as long as it is there. Null until it has said that.</summary>
    private Watched? _webWatched;
    private Watched? FilterFor => _window.Playback.Active ? _window.Playback.Watched : _webWatched is { } w && w.App == _window.Web.App?.Id ? w : null;
    private FilterChoice FilterChosen => FilterFor is { } w ? _window.Settings.VideoFilters.Find(w).Choice : new();

    internal async Task LookFilter()
    {
        if (_window.Playback.Active || _window.Web.App is not { } app || !WebHost.CanFilter(app) || _window.Plugins.Filters.Count == 0) return;
        if (await _window.Web.WatchedNow() is not { } now || now == _webWatched || _window.Web.App != app) return;
        _webWatched = now;
        if (_window.Escape.IsOpen) _window.Escape.Refresh();
    }

    /// <summary>The program of the channel stands still behind commercials, which have neither its filter nor its sound mode. So there is nothing to preview.</summary>
    public bool InCommercials => _window.Playback.Active && _window.Tv.Resting;

    internal string FilterNow() => FilterFor is { } w && _window.Settings.VideoFilters.Find(w) is var (reach, choice) ? $"{reach} {FilterMenu.Describe(_window.Plugins.Filters, choice)} {w}" : "unknown";

    public MenuItem FilterItem(IReadOnlyList<VideoFilter> filters, string help) => new("Filter", () => { })
    {
        Icon = FilterMenu.Icon, Value = () => FilterChosen.Filter is null ? "Off" : FilterProblem ?? FilterMenu.Describe(filters, FilterChosen), Help = help,
        Sub = () => FilterMenu.Build(filters, () => FilterChosen, SetFilter)
            .Prepend(new("Live preview", TryFilters) { Icon = MenuIcons.Play, Help = "Try filters during playback. Up and Down change the filter, Left and Right the preset." })
            .Skip(InCommercials ? 1 : 0)
            .Concat(ReachItems(filters)),
    };

    private IEnumerable<MenuItem> ReachItems(IReadOnlyList<VideoFilter> filters)
    {
        FilterReach Now() => FilterFor is { } w ? _window.Settings.VideoFilters.Find(w).Reach : FilterReach.None;
        yield return new("Applies to", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Film, Value = () => Now() is > FilterReach.None and var r ? ReachName(r) : "–",
            Help = "A new filter applies only to the video you're watching. OK shows how to use it for more.",
            Sub = () => Now() == FilterReach.None ? [MenuItem.Heading("Select a filter first")] : new[] { FilterReach.Video, FilterReach.Series, FilterReach.App }
                .Where(r => r == FilterReach.App || (r == FilterReach.Video ? FilterFor?.Video : FilterFor?.Series) is not null)
                .Select(r => new MenuItem(ReachName(r), () => ReachFilter(r), Then.Stay, r == Now())
                {
                    Radio = true,
                    // The others say what they have, so that it is clear what choosing them replaces.
                    Value = () => r != Now() && FilterFor is { } w && _window.Settings.VideoFilters.At(w, r) is { } its ? FilterMenu.Describe(filters, its) : "",
                    Help = r == FilterReach.App ? "Used for every video without a filter of its own." : r == Now() ? "" : r < Now() ? "Used for each of its videos without a filter of its own." : "Only this. The others stop using it.",
                }),
        };
        yield return new("Reset filter", ResetFilter, Then.Stay)
        {
            Icon = MenuIcons.Restart, Help = "Removes this choice. The filter set for the series, channel or app is used instead, if there is one.",
            Value = () => Now() == FilterReach.None || FilterFor is not { } w ? "–" : _window.Settings.VideoFilters.Wider(w) is var (reach, choice) && choice.Filter is null ? "To Off" : $"To {FilterMenu.Describe(filters, choice)}",
        };
    }

    private string ReachName(FilterReach r) => r switch
    {
        FilterReach.Video => _window.Playback.Active ? _window.Playback.IsEpisode ? "This episode" : "This video" : "This video",
        FilterReach.Series => _window.Playback.Active ? "This series" : "This channel",
        _ => $"All {(_window.Playback.Active ? "Plex" : _window.Web.App?.Name)} videos",
    };

    internal void SetFilter(FilterChoice c) { if (FilterFor is { } w) ChangeFilters(f => f.Choose(w, c)); }
    internal void ReachFilter(FilterReach r) { if (FilterFor is { } w) ChangeFilters(f => f.Reach(w, r)); }
    internal void ResetFilter() { if (FilterFor is { } w) ChangeFilters(f => f.Reset(w)); }
    /// <summary>For checks: the filter of all videos in the apps that can have one.</summary>
    internal void SetWebFilters(FilterChoice c) => ChangeFilters(f => { foreach (var app in VideoFilters.Online) f.Choose(new(app, null, null), c); });

    private void ChangeFilters(Action<VideoFilters> change)
    {
        change(_window.Settings.VideoFilters);
        _filterFailed = null;
        _window.Playback.UseFilter();
        UseWebFilter();
        _window.SaveSoon();
    }

    /// <summary>Why the video in front has no filter although one is chosen, or null.</summary>
    private string? FilterProblem => FilterChosen.Filter is { } chosen && chosen == _filterFailed ? "Not supported on this PC" : _window.Playback.Active ? null : _window.Web.FilterProblem switch
    {
        null => null,
        "protected" => "Not available for this video",
        "films only" => "Only for films and games",
        _ => "Not supported on this PC",
    };

    /// <summary>The pages of apps ask again which filter their video has.</summary>
    public void UseWebFilter()
    {
        _window.Web.HasFilters ??= app => WebHost.CanFilter(app) && _window.Plugins.Filters.Count > 0 && _window.Settings.VideoFilters.Any(app.Id);
        _window.Web.FilterOf ??= w => _window.Settings.VideoFilters.Find(w).Choice is { Filter: { } id } c && id != _filterFailed && _window.Plugins.Filters.FirstOrDefault(f => f.Id == id) is { } filter ? (filter, filter.Values(c)) : null;
        _window.Web.UseFilters();
    }

    /// <summary>Goes through the filters while the film or video plays. It ends with the video, as what is chosen is only for that one.</summary>
    internal void TryFilters()
    {
        if (FilterFor is not { } w || InCommercials) return;
        var film = _window.Playback.Active;
        if (film)
        {
            _window.Playback.Resume();
            _window.Playback.Bare = true;
        }
        else Keyboard.Focus(_window);
        Trying.Open(new(_window.Plugins.Filters, () => _window.Settings.VideoFilters.Find(w).Choice, c => ChangeFilters(f => f.Choose(w, c))), Still,
            () => { if (film) _window.Playback.Bare = false; else if (_window.Web.MayFocus()) _window.Web.FocusPage(); }, f => f is not null && FilterProblem is { } why ? why + "." : null);

        bool Still()
        {
            if (film) return _window.Playback.Active && _window.Playback.Watched == w && !InCommercials;
            _ = LookFilter();
            return FilterFor == w && !_window.Home.Covering;
        }
    }

    /// <summary>The same for the page in front, such as a game.</summary>
    internal void TryFilters(FilterSteps steps, Action? closed)
    {
        var page = _window.Page;
        Trying.Open(steps, () => _window.PagesVisible && _window.Page == page, closed);
    }

    private volatile string? _filterFailed;

    /// <summary>A filter that can't draw is off until the next film. Comes from VLC's thread too.</summary>
    internal void FilterFailed(VideoFilter filter, Exception e)
    {
        PluginManager.Log(filter.Id, $"could not draw: {e}");
        _filterFailed = filter.Id;
    }
}
