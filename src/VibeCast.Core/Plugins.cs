using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace VibeCast.Core;

/// <summary>The plugin.json of a plugin: what it is, and what it needs.</summary>
public sealed record PluginManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Version { get; set; } = "";
    /// <summary>The version of the plugin contract it was built against.</summary>
    public int Api { get; set; }
    /// <summary>The file with its code, in the same folder.</summary>
    public string Assembly { get; set; } = "";
    /// <summary>The other plugins it needs, each with the lowest version that will do.</summary>
    public Dictionary<string, string> Requires { get; set; } = [];
    /// <summary>A line drawing on a 24 by 24 square, for the settings.</summary>
    public string? Icon { get; set; }

    /// <summary>Null when the text is not a manifest that can be used.</summary>
    public static PluginManifest? Read(string json)
    {
        try
        {
            var m = JsonSerializer.Deserialize(json, PluginJson.Default.PluginManifest);
            return m is not null && Plugins.IsId(m.Id) && m.Name.Length > 0 && Plugins.Parse(m.Version) is not null && m.Requires.All(r => Plugins.IsId(r.Key) && Plugins.Parse(r.Value) is not null)
                && m.Assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && m.Assembly.IndexOfAny(['/', '\\', ':']) < 0 ? m : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>One version of a plugin that can be fetched. The SHA-256 is of the whole file, so nothing else is ever put in.</summary>
public sealed record PluginRelease(string Version, int Api, string Url, string Sha256, long Size)
{
    public Dictionary<string, string> Requires { get; set; } = [];
    /// <summary>What it brings, one line each.</summary>
    public List<string> Changes { get; set; } = [];
}

/// <summary>A plugin of the list in VibeCast's repository.</summary>
public sealed record PluginEntry(string Id, string Name, string Description, string Repo)
{
    public string Author { get; set; } = "";
    public string? Icon { get; set; }
    public List<PluginRelease> Versions { get; set; } = [];

    /// <summary>The newest version that this VibeCast can run.</summary>
    public PluginRelease? Newest(int oldestApi, int api) =>
        Versions.Where(v => v.Api >= oldestApi && v.Api <= api).MaxBy(v => Plugins.Parse(v.Version));

    /// <summary>What each version after one brought, up to and including another, newest first. Null stands for no limit.</summary>
    public List<VersionChanges> Notes(string? after, string? upTo) =>
        Versions.Select(v => new VersionChanges(Plugins.Parse(v.Version), v.Changes ?? [])).Where(v => v.Items.Count > 0 && v.Number is not null
            && (after is null || v.Number > Plugins.Parse(after)) && (upTo is null || v.Number <= Plugins.Parse(upTo))).OrderByDescending(v => v.Number).ToList();
}

/// <summary>plugins/registry.json in VibeCast's repository. Only what is listed there can be added.</summary>
public sealed record PluginRegistry(List<PluginEntry> Plugins)
{
    /// <summary>Leaves out every entry that is not in order, so that one mistake does not take the others along.</summary>
    /// <param name="anywhere">Also accepts files that are not on the release page of the plugin's own repository. For trying things out.</param>
    public static PluginRegistry Read(string json, bool anywhere = false)
    {
        var all = JsonSerializer.Deserialize(json, PluginJson.Default.PluginRegistry)?.Plugins ?? [];
        return new(all.Where(p => p is not null && Core.Plugins.IsId(p.Id) && p.Name?.Length > 0 && Regex.IsMatch(p.Repo ?? "", @"^https://github\.com/[\w.-]+/[\w.-]+$"))
            .DistinctBy(p => p.Id).Select(p => p with { Versions = (p.Versions ?? []).Where(v => Fits(p, v, anywhere)).ToList() }).Where(p => p.Versions.Count > 0).ToList());
    }

    private static bool Fits(PluginEntry p, PluginRelease v, bool anywhere) =>
        v is not null && Core.Plugins.Parse(v.Version) is not null && Regex.IsMatch(v.Sha256 ?? "", "^[0-9a-fA-F]{64}$") && v.Size is > 0 and <= PluginStore.Largest
        && (v.Requires ?? []).All(r => Core.Plugins.IsId(r.Key) && Core.Plugins.Parse(r.Value) is not null)
        && (anywhere || v.Url?.StartsWith(p.Repo + "/releases/download/", StringComparison.Ordinal) == true && !v.Url.Contains(".."));
}

/// <summary>What is known here of a plugin that was added.</summary>
public sealed record PluginState
{
    public string Version { get; set; } = "";
    public bool Enabled { get; set; }
    /// <summary>It came along because another plugin needs it.</summary>
    public bool Dependency { get; set; }
}

public sealed class PluginStates
{
    public Dictionary<string, PluginState> Plugins { get; set; } = [];
    /// <summary>Versions that are here already, but need a newer VibeCast. They take over all together, at its first start.</summary>
    public Dictionary<string, PluginState> Coming { get; set; } = [];
    /// <summary>The plugin that is being started. Still set at the next start when VibeCast stopped over it.</summary>
    public string? Starting { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PluginManifest))]
[JsonSerializable(typeof(PluginRegistry))]
[JsonSerializable(typeof(PluginStates))]
public sealed partial class PluginJson : JsonSerializerContext;

/// <summary>Which plugins go with which, worked out without touching any of them.</summary>
public static partial class Plugins
{
    [GeneratedRegex("^[a-z][a-z0-9-]{1,39}$")] private static partial Regex Id();
    public static bool IsId(string? id) => id is not null && Id().IsMatch(id);

    public static Version? Parse(string? version) => version is not null && Regex.IsMatch(version, @"^\d+\.\d+\.\d+$") && Version.TryParse(version, out var v) ? v : null;
    /// <summary>The first number stands for changes that break the plugins building on it.</summary>
    public static bool Suits(string? has, string needs) => Parse(has) is { } h && Parse(needs) is { } n && h >= n && h.Major == n.Major;

    /// <summary>What has to be fetched to have this plugin, the ones it needs first. Says why not when that is impossible.</summary>
    /// <param name="installed">The versions that are here already.</param>
    public static (List<(PluginEntry Plugin, PluginRelease Release)> Fetch, string? Problem) Plan(PluginRegistry registry, IReadOnlyDictionary<string, string> installed, string id, int oldestApi, int api)
    {
        var fetch = new List<(PluginEntry, PluginRelease)>();
        var (done, open) = (new HashSet<string>(), new HashSet<string>());
        return Add(id, null) is { } problem ? ([], problem) : (fetch, null);

        string? Add(string id, string? least)
        {
            if (done.Contains(id)) return null;
            if (least is not null && installed.TryGetValue(id, out var has) && Suits(has, least)) return null;
            if (!open.Add(id)) return "These plugins require each other and can't be installed.";
            if (registry.Plugins.FirstOrDefault(p => p.Id == id) is not { } entry) return $"It requires the plugin \"{id}\", which isn't available.";
            if (entry.Newest(oldestApi, api) is not { } release) return $"{entry.Name} requires a newer version of VibeCast.";
            if (least is not null && !Suits(release.Version, least)) return $"It requires {entry.Name} {least}, but only {release.Version} is available.";
            foreach (var (other, version) in release.Requires) if (Add(other, version) is { } problem) return problem;
            open.Remove(id);
            done.Add(id);
            if (!installed.TryGetValue(id, out var now) || Parse(now) < Parse(release.Version)) fetch.Add((entry, release));
            return null;
        }
    }

    /// <summary>The order to start them in, so that each comes after the ones it needs. Those that lack something are left out, with the reason.</summary>
    public static (List<PluginManifest> Order, Dictionary<string, string> Problems) Order(IReadOnlyCollection<PluginManifest> all, int oldestApi, int api)
    {
        var (order, problems, open) = (new List<PluginManifest>(), new Dictionary<string, string>(), new HashSet<string>());
        foreach (var m in all.OrderBy(m => m.Id, StringComparer.Ordinal)) Visit(m);
        return (order, problems);

        bool Visit(PluginManifest m)
        {
            if (order.Contains(m)) return true;
            if (problems.ContainsKey(m.Id)) return false;
            if (m.Api > api) return Fail("It requires a newer version of VibeCast.");
            if (m.Api < oldestApi) return Fail("It was made for an older version of VibeCast and needs an update.");
            if (!open.Add(m.Id)) return Fail("It requires itself through another plugin.");
            foreach (var (id, least) in m.Requires)
            {
                if (all.FirstOrDefault(o => o.Id == id) is not { } other) return Fail($"It requires the plugin \"{id}\", which is turned off or missing.");
                if (!Suits(other.Version, least)) return Fail($"It requires {other.Name} {least}, but {other.Version} is installed.");
                if (!Visit(other)) return Fail($"It requires {other.Name}, which couldn't start.");
            }
            order.Add(m);
            return true;
            bool Fail(string why) { problems.TryAdd(m.Id, why); return false; }
        }
    }

    /// <summary>Every plugin that stops working without this one, directly or by way of another.</summary>
    public static List<string> Dependents(IEnumerable<PluginManifest> all, string id)
    {
        var (list, found) = (all.ToList(), new List<string>());
        void Look(string of)
        {
            foreach (var m in list.Where(m => m.Requires.ContainsKey(of) && m.Id != id && !found.Contains(m.Id)).ToList()) { found.Add(m.Id); Look(m.Id); }
        }
        Look(id);
        return found;
    }
}

/// <summary>
/// The folder with the plugins that were added: one folder for each, and in it one for each version. A new version goes beside the old one,
/// whose files are in use, and the old one goes away at the next start.
/// </summary>
public sealed class PluginStore
{
    public const long Largest = 200L << 20;
    private const long LargestUnpacked = 600L << 20;
    private readonly string _folder;

    public PluginStates States { get; }

    public PluginStore(string folder)
    {
        _folder = folder;
        try { States = JsonSerializer.Deserialize(File.ReadAllText(StateFile), PluginJson.Default.PluginStates) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { States = new(); }
        foreach (var id in States.Plugins.Keys.Where(k => !Plugins.IsId(k) || Plugins.Parse(States.Plugins[k]?.Version) is null).ToList()) States.Plugins.Remove(id);
        if ((States.Coming ??= []).Any(c => !Plugins.IsId(c.Key) || Plugins.Parse(c.Value?.Version) is null)) States.Coming.Clear();
    }

    private string StateFile => Path.Combine(_folder, "plugins.json");
    public string FolderOf(string id, string version) => Path.Combine(_folder, id, version);

    public void Save()
    {
        Directory.CreateDirectory(_folder);
        var tmp = StateFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(States, PluginJson.Default.PluginStates));
        File.Move(tmp, StateFile, true);
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PluginManifest> _read = new();

    /// <summary>The manifest of a plugin that was added, or null when its files are gone or damaged.</summary>
    public PluginManifest? Manifest(string id)
    {
        if (!States.Plugins.TryGetValue(id, out var state)) return null;
        // The settings ask many times a second while something is fetched, and the files of a version never change.
        if (_read.TryGetValue(id, out var known) && known.Version == state.Version) return known;
        if (ReadFolder(FolderOf(id, state.Version)) is not { } m || m.Id != id || m.Version != state.Version) return null;
        return _read[id] = m;
    }

    public static PluginManifest? ReadFolder(string folder)
    {
        try { return PluginManifest.Read(File.ReadAllText(Path.Combine(folder, "plugin.json"))) is { } m && File.Exists(Path.Combine(folder, m.Assembly)) ? m : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Removes old versions, and what is left of plugins that were removed. For the start, before any is in use.</summary>
    public void Clean()
    {
        if (!Directory.Exists(_folder)) return;
        foreach (var plugin in Directory.GetDirectories(_folder))
        {
            var kept = States.Plugins.GetValueOrDefault(Path.GetFileName(plugin))?.Version;
            var coming = States.Coming.GetValueOrDefault(Path.GetFileName(plugin))?.Version;
            if (Path.GetFileName(plugin).StartsWith('~')) { Delete(plugin); continue; }
            foreach (var version in Directory.GetDirectories(plugin)) if (Path.GetFileName(version) != kept && Path.GetFileName(version) != coming) Delete(version);
            if (kept is null && coming is null) Delete(plugin);
        }
    }

    /// <summary>Deletes all of a folder, or nothing of it when something in it is in use.</summary>
    private static void Delete(string folder)
    {
        try
        {
            // A name that no version has, so that what is left half deleted is never taken for a plugin.
            var gone = Path.Combine(Path.GetDirectoryName(folder)!, "~" + Guid.NewGuid().ToString("N"));
            Directory.Move(folder, gone);
            Directory.Delete(gone, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Next time.
    }

    /// <summary>Unpacks a file that was fetched, after checking that it is the very one the list names.</summary>
    public PluginManifest Install(Stream package, PluginEntry plugin, PluginRelease release, bool dependency)
    {
        var m = Place(package, plugin, release);
        Use(plugin.Id, release.Version, dependency);
        Save();
        return m;
    }

    private void Use(string id, string version, bool dependency)
    {
        var had = States.Plugins.GetValueOrDefault(id);
        States.Plugins[id] = new() { Version = version, Enabled = had?.Enabled ?? true, Dependency = had?.Dependency ?? dependency };
    }

    /// <summary>Notes versions that were placed here for a newer VibeCast. Until that runs, everything stays as it is.</summary>
    public void Await(IEnumerable<(string Id, string Version, bool Dependency)> placed)
    {
        foreach (var (id, version, dependency) in placed) States.Coming[id] = new() { Version = version, Dependency = dependency };
        Save();
    }

    /// <summary>Puts the versions to use that waited for this VibeCast. All or none, since they may need each other. For the start, before <see cref="Clean"/>.</summary>
    public void TakeOver(int oldestApi, int api)
    {
        if (States.Coming.Count == 0) return;
        var all = States.Coming.Select(c => (c.Key, c.Value, Manifest: ReadFolder(FolderOf(c.Key, c.Value.Version)))).ToList();
        var whole = all.All(c => c.Manifest is { } m && m.Id == c.Key && m.Version == c.Value.Version && m.Api >= oldestApi);
        if (whole && all.Any(c => c.Manifest!.Api > api)) return; // Not this VibeCast yet.
        if (whole)
            foreach (var (id, coming, _) in all)
                if (!States.Plugins.TryGetValue(id, out var now) || Plugins.Parse(now.Version) < Plugins.Parse(coming.Version)) Use(id, coming.Version, coming.Dependency);
        States.Coming.Clear();
        Save();
    }

    /// <summary>Unpacks and checks it as <see cref="Install"/> does, without putting it to use.</summary>
    public PluginManifest Place(Stream package, PluginEntry plugin, PluginRelease release)
    {
        package.Position = 0;
        if (package.Length != release.Size || !Convert.ToHexString(SHA256.HashData(package)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download couldn't be verified, so it was deleted.");
        package.Position = 0;
        var to = FolderOf(plugin.Id, release.Version);
        var tmp = Path.Combine(_folder, plugin.Id, "~" + Guid.NewGuid().ToString("N"));
        try
        {
            Unpack(package, tmp);
            if (ReadFolder(tmp) is not { } m || m.Id != plugin.Id || m.Version != release.Version || m.Api != release.Api) throw new InvalidDataException("The plugin's files don't match its entry in the list.");
            if (!m.Requires.OrderBy(r => r.Key).SequenceEqual(release.Requires.OrderBy(r => r.Key))) throw new InvalidDataException("The plugin's requirements don't match its entry in the list.");
            if (Directory.Exists(to)) Delete(to);
            // Still there when it is in use: removed and added again without a restart. Then it has to be the very same.
            if (!Directory.Exists(to)) Directory.Move(tmp, to);
            else if (!Same(tmp, to)) throw new InvalidDataException("An older copy of it is still in use. Restart VibeCast and try again.");
            return m;
        }
        finally { if (Directory.Exists(tmp)) Delete(tmp); }
    }

    private static bool Same(string a, string b)
    {
        var files = Directory.GetFiles(a, "*", SearchOption.AllDirectories);
        return files.Length == Directory.GetFiles(b, "*", SearchOption.AllDirectories).Length
               && files.All(f => Path.Combine(b, Path.GetRelativePath(a, f)) is var other && File.Exists(other) && File.ReadAllBytes(f).AsSpan().SequenceEqual(File.ReadAllBytes(other)));
    }

    private static void Unpack(Stream package, string to)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        var root = Path.GetFullPath(to) + Path.DirectorySeparatorChar;
        long total = 0;
        if (zip.Entries.Count > 5000) throw new InvalidDataException("The plugin has too many files.");
        foreach (var e in zip.Entries)
        {
            var path = Path.GetFullPath(Path.Combine(to, e.FullName));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || e.FullName.Contains(':')) throw new InvalidDataException("The plugin has a file outside its own folder.");
            if (e.FullName.EndsWith('/') || e.FullName.EndsWith('\\')) { Directory.CreateDirectory(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var from = e.Open();
            using var file = File.Create(path);
            var buffer = new byte[81920];
            for (int n; (n = from.Read(buffer)) > 0;)
            {
                if ((total += n) > LargestUnpacked) throw new InvalidDataException("The plugin is too large."); // Counted here, because the zip's own numbers may lie.
                file.Write(buffer, 0, n);
            }
        }
    }

    /// <summary>Forgets a plugin. Its files go now, or at the next start when they are in use.</summary>
    public void Remove(string id)
    {
        if (!States.Plugins.Remove(id)) return;
        if (States.Coming.ContainsKey(id)) States.Coming.Clear(); // The others may have come along for it.
        _read.TryRemove(id, out _);
        Save();
        Delete(Path.Combine(_folder, id));
    }
}
