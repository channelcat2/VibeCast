global using Permissions_ = VibeCast.Core.Permissions;
using System.Text.Json;
using System.Text.Json.Nodes;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>The plugins that the server offers its own people, see <see cref="ServerFiles"/>, and a permission for each. At first everybody has it, except for
/// those marked as "restricted" in the list: nobody has them until the owner says so.</summary>
internal sealed class Offers(string folder)
{
    private readonly Lock _gate = new();
    private readonly string _file = Path.Combine(folder, ServerFiles.Registry);
    private const string None = """{"plugins":[]}""";
    private string _text = None;
    private DateTime _at;
    private long _looked = long.MinValue;
    private List<(string Id, string Name, bool Restricted)> _all = [];

    /// <summary>The list can be another one at any time. This is asked for a lot, so it is looked at once a second at most.</summary>
    private void Look(bool now)
    {
        if (!now && _looked != long.MinValue && Environment.TickCount64 - _looked < 1000) return;
        _looked = Environment.TickCount64;
        try
        {
            if (!File.Exists(_file)) { (_text, _at, _all) = (None, default, []); return; }
            var at = File.GetLastWriteTimeUtc(_file);
            if (at == _at) return;
            var text = File.ReadAllText(_file);
            List<(string Id, string Name, bool Restricted)> all = [];
            var listed = Plugins(JsonNode.Parse(text)).ToList();
            foreach (var p in listed)
                if (Id(p) is { } id && all.TrueForAll(a => a.Id != id))
                    all.Add((id, ServerText.Clean(Text(p, "name"), Permissions_.NameLength) ?? id, listed.Exists(o => string.Equals(Id(o), id, StringComparison.OrdinalIgnoreCase) && Restricted(o))));
            (_text, _all, _at) = (text, all, at);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { } // It is being written. What was known still stands.
    }

    private static IEnumerable<JsonNode?> Plugins(JsonNode? list) => (list as JsonObject)?["plugins"] as JsonArray ?? [];
    private static string? Text(JsonNode? of, string name) => (of as JsonObject)?[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    private static string? Id(JsonNode? of) => Text(of, "id") is { Length: > 0 } id ? id : null;

    /// <summary>Whatever else stands there than false was meant to close it.</summary>
    private static bool Restricted(JsonNode? of) => (of as JsonObject)?["restricted"] is { } said && !(said is JsonValue v && v.TryGetValue<bool>(out var closed) && !closed);

    /// <summary>Whether whoever uses this VibeCast may see a plugin of the list, and get its files.</summary>
    public bool May(Store store, Connections connections, string device, string plugin)
    {
        bool restricted;
        // Not while asking the store: it asks here for the permissions.
        lock (_gate) { Look(false); if (_all.Find(a => a.Id == plugin) is not { Id: not null } p) return false; restricted = p.Restricted; }
        return restricted ? store.ForRestricted(device, plugin) is var (who, has) && (has || connections.Gives(who, plugin)) : store.Has(device, Permissions_.Offered(plugin));
    }

    /// <summary>The plugin a folder belongs to, as it is called in the list, or null. Windows finds the folder in capitals too, so that must not get around the permission.</summary>
    public string? Of(string folder) { lock (_gate) { Look(false); return _all.Find(a => string.Equals(a.Id, folder, StringComparison.OrdinalIgnoreCase)).Id; } }

    public List<ServerPermission> Permissions
    {
        get { lock (_gate) { Look(false); return [.. _all.Select(a => new ServerPermission(Permissions_.Offered(a.Id), $"Use {a.Name}", $"Install {a.Name} from this server and get its updates.{(a.Restricted ? " Guests never get it. Only the owner can change this." : "")}", !a.Restricted, !a.Restricted)
            { Of = "Plugins from this server", Owners = a.Restricted })]; } }
    }

    /// <summary>The list as it is in the file, without those that this person may not have.</summary>
    public string List(Func<string, bool> may)
    {
        string text;
        List<string> not;
        lock (_gate) { Look(true); (text, not) = (_text, [.. _all.Select(a => a.Id)]); }
        not.RemoveAll(id => may(id));
        if (not.Count == 0) return text;
        var list = JsonNode.Parse(text)!.AsObject();
        var plugins = list["plugins"]!.AsArray();
        foreach (var p in plugins.Where(p => Id(p) is { } id && not.Contains(id)).ToList()) plugins.Remove(p);
        return list.ToJsonString();
    }
}
