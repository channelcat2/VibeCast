using System.Text.RegularExpressions;

namespace VibeCast;

/// <summary>What is being watched, for the filter it has. Video is null while nothing plays, and Series when it belongs to none, or that isn't known.</summary>
internal sealed partial record Watched(string App, string? Video, string? Series)
{
    /// <summary>What a page said about itself. Any script on it could have said it, so only short, plain names count.</summary>
    public static Watched FromPage(string app, string? video, string? series) => new(app, Plain(video), Plain(video) is null ? null : Plain(series));
    private static string? Plain(string? s) => s is not null && Name().IsMatch(s) ? s : null;

    [GeneratedRegex(@"\A[\w./~-]{1,80}\z", RegexOptions.ECMAScript)] private static partial Regex Name();
}

/// <summary>How widely a filter is set. The narrowest one there is counts.</summary>
internal enum FilterReach { None, App, Series, Video }

public sealed class KeptFilter
{
    public string Of { get; set; } = "";
    public FilterChoice Choice { get; set; } = new();
}

/// <summary>
/// The filters of videos: each video can have its own, and so can a series and a whole app. A choice is for the video that is being watched, until
/// somebody says that it is for more. Having no filter is a choice too, where the series or the app has one.
/// </summary>
public sealed class VideoFilters
{
    /// <summary>The ones that were chosen longest ago go first, so that the settings stay small.</summary>
    internal const int Most = 400;

    /// <summary>The apps besides Plex whose videos can have one.</summary>
    internal static readonly string[] Online = ["youtube", "twitch", "instagram"];

    public Dictionary<string, FilterChoice> Apps { get; set; } = [];
    /// <summary>The latest choice is the last one.</summary>
    public List<KeptFilter> Series { get; set; } = [];
    public List<KeptFilter> Videos { get; set; } = [];

    internal (FilterReach Reach, FilterChoice Choice) Find(Watched w) => Find(w, FilterReach.Video);

    private (FilterReach Reach, FilterChoice Choice) Find(Watched w, FilterReach widest)
    {
        if (widest >= FilterReach.Video && w.Video is { } v && In(Videos, w.App, v) is { } own) return (FilterReach.Video, own.Choice);
        if (widest >= FilterReach.Series && w.Series is { } s && In(Series, w.App, s) is { } its) return (FilterReach.Series, its.Choice);
        return widest >= FilterReach.App && Apps.TryGetValue(w.App, out var all) ? (FilterReach.App, all) : (FilterReach.None, new());
    }

    /// <summary>What is set for exactly so much. Null when nothing is.</summary>
    internal FilterChoice? At(Watched w, FilterReach reach) => Find(w, reach) is var (found, choice) && found == reach && reach != FilterReach.None ? choice : null;

    /// <summary>What it would have without the choice that counts now.</summary>
    internal (FilterReach Reach, FilterChoice Choice) Wider(Watched w) => Find(w, (FilterReach)Math.Max(0, (int)Find(w).Reach - 1));

    /// <summary>For the video that is being watched, or for the app while there is none.</summary>
    internal void Choose(Watched w, FilterChoice choice) => Put(w, w.Video is null ? FilterReach.App : FilterReach.Video, choice.Copy());

    /// <summary>What is chosen now is for so much from here on. When that is less than before, the others don't have it any more.</summary>
    internal void Reach(Watched w, FilterReach to)
    {
        if (to == FilterReach.Series && w.Series is null || to == FilterReach.Video && w.Video is null) return;
        var (from, choice) = Find(w);
        for (var r = from; r > FilterReach.None; r--)
            if (r != to && (r > to || r == from)) Remove(w, r);
        Put(w, to, choice.Copy());
    }

    /// <summary>Takes away the choice that counts now, so that the next wider one does.</summary>
    internal void Reset(Watched w) => Remove(w, Find(w).Reach);

    /// <summary>Whether any video of the app may have one.</summary>
    internal bool Any(string app) => Apps.TryGetValue(app, out var all) && all.Filter is not null || Series.Concat(Videos).Any(k => k.Choice.Filter is not null && k.Of.StartsWith(app + ":", StringComparison.Ordinal));

    /// <summary>There used to be one filter for all films and one for all online videos. Those become the ones of the apps.</summary>
    internal void TakeOver(FilterChoice? films, FilterChoice? online)
    {
        if (films?.Filter is not null) Apps.TryAdd("plex", films);
        if (online?.Filter is not null) foreach (var app in Online) Apps.TryAdd(app, online.Copy());
    }

    private void Put(Watched w, FilterReach at, FilterChoice choice)
    {
        Remove(w, at);
        // The same as it has anyway needs no choice of its own.
        if (Same(Find(w, at).Choice, choice)) return;
        if (at == FilterReach.App) { Apps[w.App] = choice; return; }
        var (all, id) = at == FilterReach.Series ? (Series, w.Series) : (Videos, w.Video);
        if (id is null) return;
        all.Add(new() { Of = $"{w.App}:{id}", Choice = choice });
        if (all.Count > Most) all.RemoveRange(0, all.Count - Most);
    }

    private void Remove(Watched w, FilterReach at)
    {
        if (at == FilterReach.App) Apps.Remove(w.App);
        else if (at == FilterReach.Series) Series.RemoveAll(k => k.Of == $"{w.App}:{w.Series}");
        else if (at == FilterReach.Video) Videos.RemoveAll(k => k.Of == $"{w.App}:{w.Video}");
    }

    private static KeptFilter? In(List<KeptFilter> all, string app, string id) => all.FindLast(k => k.Of == $"{app}:{id}");

    internal static bool Same(FilterChoice a, FilterChoice b) => a.Filter == b.Filter && (a.Filter is null
        || a.Preset == b.Preset && a.Own == b.Own && a.Adjusted == b.Adjusted && a.Values.Count == b.Values.Count && a.Values.All(v => b.Values.TryGetValue(v.Key, out var n) && n == v.Value));
}
