using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Tells the server which permissions the plugins here add, so that admins can choose who gets them. Only the VibeCast of an admin does, and only when the
/// server doesn't have them like that yet.
/// </summary>
internal sealed class PluginRights(ServerLink link, Func<IEnumerable<(string Plugin, PluginPermissions Said)>> all)
{
    private readonly HashSet<string> _told = []; // By server, so that each hears it once while VibeCast runs.
    private bool _busy;

    public async void Look()
    {
        if (_busy || !link.Online || link.Me is not { Level: >= Level.Admin } || link.State is not { Closed: null, May.Known: not null } || link.Client is not { } c) return;
        var news = all().Select(p => (p.Plugin, p.Said, Read: Permissions.Read(p.Plugin, p.Said))).Where(p => p.Read is not null && !_told.Contains($"{link.Id} {p.Plugin}")).ToList();
        if (news.Count == 0) return;
        _busy = true;
        try
        {
            var known = (await c.Admin()).Permissions ?? [];
            foreach (var (plugin, said, read) in news)
            {
                var (ours, there) = (read!.Select(r => r.Permission).ToList(), known.Where(k => k.Id.StartsWith(plugin + ".", StringComparison.Ordinal)).ToList());
                // Another admin may have a newer version of the plugin, which knows more of them.
                if (!ours.SequenceEqual(there) && there.All(t => ours.Exists(o => o.Id == t.Id))) await c.AddPermissions(plugin, said);
                _told.Add($"{link.Id} {plugin}");
            }
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { } // Tried again with the next thing the server says.
        finally { _busy = false; }
    }
}
