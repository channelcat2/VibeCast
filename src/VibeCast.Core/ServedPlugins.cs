namespace VibeCast.Core;

/// <summary>A fresh list whenever the person or their access changes. A late reply can only fill the old list.</summary>
public sealed class ServerPluginList(string server, ServerState state)
{
    public string Server { get; } = server;
    public PluginRegistry List { get; set; } = new([]);
    private readonly string? _person = state.Me;
    private readonly Level? _level = LevelOf(state);
    private readonly HashSet<string> _access = [.. Access(state)];

    private static Level? LevelOf(ServerState s) => s.People.Find(p => p.Id == s.Me)?.Level;
    private static IEnumerable<string> Access(ServerState s) =>
        (s.May?.All ?? []).Where(p => p.StartsWith("plugin.", StringComparison.Ordinal))
            .Concat((s.Connect?.Mine ?? []).Select(l => Connects.Permission(l.Kind)));

    public bool Matches(string id, ServerState s) => Server == id && _person == s.Me && _level == LevelOf(s) && _access.SetEquals(Access(s));
}

/// <summary>
/// Adds a plugin from a VibeCast server because somebody asked for it there, see <see cref="ServerFiles"/>. Everything comes from that one server. All files are
/// fetched, checked and in place before anything is put to use, so when something goes wrong, what was here stays just as it was.
/// </summary>
public static class ServedPlugins
{
    /// <summary>Whether adding it from a server would take the place of a plugin of the public list, which somebody has to be told before.</summary>
    /// <param name="listed">The public list, or null when it isn't known.</param>
    public static bool IsPublic(PluginStates here, PluginRegistry? listed, string id) =>
        here.Plugins.TryGetValue(id, out var had) ? had.Server is null : listed?.Plugins.Exists(p => p.Id == id) == true;

    /// <summary>What has to be fetched, or why not.</summary>
    /// <param name="replacePublic">Whoever asks was told that the copy from the public list is replaced. Without it, no server gets to use the name of one.</param>
    public static (List<(PluginEntry Plugin, PluginRelease Release)> Fetch, string? Problem) Plan(PluginStates here, PluginRegistry served, PluginRegistry? listed, string id, string server, bool replacePublic, int oldestApi, int api)
    {
        if (served.Plugins.Find(p => p.Id == id) is not { } entry || entry.Server != server) return ([], "This server doesn't have the plugin for you. Ask its owner.");
        var had = here.Plugins.GetValueOrDefault(id);
        if (had is { Server: { } from } && from != server) return ([], $"{entry.Name} is already installed from another VibeCast server. Remove it and keep its data, then try again.");
        if (!replacePublic && had is null && listed is null) return ([], "Can't reach GitHub to check the list of plugins. Try again in a moment.");
        var swap = IsPublic(here, listed, id);
        if (swap && !replacePublic) return ([], had is null ? $"{entry.Name} is in VibeCast's public list. Add it under Settings > Plugins." : $"{entry.Name} is already installed from VibeCast's public list.");
        // An older one may not understand what the newer one saved, and the files of the same one are in use.
        if (swap && had is not null && entry.Newest(oldestApi, api) is { } newest && Plugins.Parse(newest.Version) <= Plugins.Parse(had.Version))
            return ([], $"The server has {entry.Name} {newest.Version}, but {had.Version} is installed. It needs a newer version on the server.");

        var (fetch, problem) = Plugins.Plan(served, here.Plugins.ToDictionary(p => p.Key, p => p.Value.Version), id, oldestApi, api);
        if (problem is not null) return ([], problem);
        // They agreed to this one plugin, not to those it needs.
        if (fetch.Find(f => f.Plugin.Id != id && (here.Plugins.TryGetValue(f.Plugin.Id, out var own) ? own.Server != server : IsPublic(here, listed, f.Plugin.Id))) is { Plugin: { } other })
            return ([], $"{entry.Name} requires {other.Name}. Install or update that under Settings > Plugins first.");
        return (fetch, null);
    }

    /// <summary>Does it. Gives why not, or null, which is also the answer when the newest is here already.</summary>
    /// <param name="fetch">Gets the file of a release from that server.</param>
    public static async Task<string?> Add(PluginStore store, PluginRegistry served, PluginRegistry? listed, string id, string server, bool replacePublic, int oldestApi, int api, Func<PluginEntry, PluginRelease, Task<Stream>> fetch)
    {
        var (all, problem) = Plan(store.States, served, listed, id, server, replacePublic, oldestApi, api);
        if (problem is not null) return problem;
        foreach (var (plugin, release) in all)
        {
            await using var file = await fetch(plugin, release);
            await Task.Run(() => store.Place(file, plugin, release));
        }
        store.Enter([.. all.Select(f => (f.Plugin.Id, f.Release.Version, f.Plugin.Id != id, f.Plugin.Server))]);
        return null;
    }
}
