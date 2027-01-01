using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Everything about plugins: the list in VibeCast's repository, fetching them, and starting and stopping them. docs/make-a-plugin.md says how to make one.
/// A plugin runs with all the rights of VibeCast. So only those of the list can be added, and only the exact file whose SHA-256 the list names.
/// </summary>
public sealed class PluginManager
{
    private const string List = "https://raw.githubusercontent.com/channelcat2/VibeCast/main/plugins/registry.json";
    /// <summary>Another list to use, as a file or an address, and plugins to run straight from a folder. For making plugins.</summary>
    private static readonly string? OtherList = Environment.GetEnvironmentVariable("VIBECAST_PLUGINS");
    private static readonly string[] DevFolders = (Environment.GetEnvironmentVariable("VIBECAST_PLUGIN_DEV") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private readonly MainWindow _window;
    private readonly HttpClient _http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8), AutomaticDecompression = System.Net.DecompressionMethods.All })
        { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestHeaders = { { "User-Agent", "VibeCast" } } };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly Dictionary<string, PluginContext> _loaded = [];
    private readonly List<RunningPlugin> _running = [];
    private readonly Dictionary<string, string> _problems = [];
    private readonly Dictionary<string, (string Name, string Folder)> _dev = [];
    private readonly HashSet<string> _devOff = []; // Until the next start.
    private readonly Dictionary<string, (string? Profile, List<Option> Lines)> _kept = [];
    private static readonly string LogFile = Path.Combine(Settings.Folder, "plugins.log");

    public PluginStore Store { get; } = new(Path.Combine(Settings.Folder, "plugins"));
    /// <summary>What can be had: the list in VibeCast's repository, and what the server of this VibeCast offers its people.</summary>
    public PluginRegistry? Registry => _public?.With(Served, Store.States.Plugins.ToDictionary(p => p.Key, p => p.Value.Server));
    private PluginRegistry? _public;
    private PluginRegistry _served = new([]);
    private string? _asked; // The server whose list was asked for since it was last reached.
    /// <summary>Nothing of a server that this VibeCast has left.</summary>
    private PluginRegistry Served => _served.Plugins.Count > 0 && _served.Plugins[0].Server == _window.Link.Id ? _served : new([]);
    /// <summary>What the server is called that a plugin comes from, or null for the public list.</summary>
    public string? ServerOf(string id) => (Store.States.Plugins.TryGetValue(id, out var state) ? state.Server : Served.Plugins.FirstOrDefault(p => p.Id == id && _public?.Plugins.Any(o => o.Id == id) != true)?.Server) is not { } from ? null
        : from == _window.Link.Id && _window.Link.Title is { Length: > 0 } title ? title : "another VibeCast server";
    /// <summary>Why the list of plugins is not there, or null.</summary>
    public string? ListProblem { get; private set; }
    /// <summary>The plugin that is being fetched, and how far that is.</summary>
    public (string Id, double Share)? Fetching { get; private set; }

    /// <summary>Something the settings show is different.</summary>
    public event Action? Changed;
    /// <summary>What plugins add has changed: apps, filters, or the source of downloads.</summary>
    public event Action? Added;
    internal event Action? FiltersChanged;

    public PluginManager(MainWindow window)
    {
        _window = window;
        _window.Link.Changed += OnLink;
        _timer.Tick += async (_, _) =>
        {
            if (_window.Undisturbed) { _timer.Interval = TimeSpan.FromMinutes(1); return; }
            _timer.Interval = TimeSpan.FromMinutes(15);
            await Look();
        };
    }

    /// <summary>What happens every quarter of an hour while nothing plays.</summary>
    internal async Task Look()
    {
        await Refresh();
        if (_window.Settings.AutoUpdate) await UpdateAll();
        await BringDownloads();
        await BringIncluded();
    }

    // ---- What there is ----

    public IReadOnlyList<PluginApp> Apps => _running.SelectMany(r => r.Apps).ToList();
    public IReadOnlyList<VideoFilter> Filters => _running.SelectMany(r => r.Filters).ToList();
    /// <summary>The one that downloads. The first, should there ever be two.</summary>
    public IDownloadSource? Downloads => _running.Select(r => r.Downloads).FirstOrDefault(d => d is not null);
    /// <summary>What plugins can share with the people on a server, by kind.</summary>
    public IEnumerable<(string Kind, IServerAccess Access)> Accesses => _running.SelectMany(r => r.Access.Select(a => ($"{r.Manifest.Id}.{a.Offer.Id}", a)));
    internal IReadOnlyList<RunningPlugin> Running => _running;

    public IReadOnlyList<PluginManifest> Installed => Store.States.Plugins.Keys.Select(Store.Manifest).OfType<PluginManifest>()
        .Where(m => !_dev.ContainsKey(m.Id)).Concat(_dev.Values.Select(d => PluginStore.ReadFolder(d.Folder)).OfType<PluginManifest>()).OrderBy(m => m.Name).ToList();
    public bool IsOn(string id) => _dev.ContainsKey(id) ? !_devOff.Contains(id) : Store.States.Plugins.GetValueOrDefault(id)?.Enabled == true;
    public string? Problem(string id) => _problems.GetValueOrDefault(id);
    public bool Runs(string id) => _running.Any(r => r.Manifest.Id == id);
    /// <summary>The version that runs while a newer one is here already, which takes over at the next start. Null when there is nothing to wait for.</summary>
    public string? RunsStill(string id) =>
        _loaded.TryGetValue(id, out var old) && Installed.FirstOrDefault(m => m.Id == id) is { } m && old.Manifest.Version != m.Version ? old.Manifest.Version : null;
    /// <summary>The plugins that take over with a restart.</summary>
    public IReadOnlyList<PluginManifest> Waiting => Installed.Where(m => RunsStill(m.Id) is not null).ToList();
    /// <summary>The plugins of which a newer version can be fetched.</summary>
    public IReadOnlyList<PluginManifest> Outdated => Installed.Where(m => NewerOf(m) is not null).ToList();
    /// <summary>When the list was read last.</summary>
    public DateTime? Looked { get; private set; }

    /// <summary>What came after one version, up to another, with the newest first. Null stands for no limit.</summary>
    public List<Core.VersionChanges> Notes(string id, string? after, string? upTo) => Registry?.Plugins.FirstOrDefault(p => p.Id == id)?.Notes(after, upTo) ?? [];

    /// <summary>What is new in a plugin from the version that runs to this one, whether that is here already or not.</summary>
    internal News NewsOf(PluginManifest m, string upTo) => NewsOf(m, RunsStill(m.Id) ?? m.Version, upTo);
    internal News NewsOf(PluginManifest m, string from, string upTo) => new(m.Name, m.Icon ?? MenuIcons.Plugin, from, upTo, Notes(m.Id, from, upTo));

    /// <summary>Every version of a plugin there ever was.</summary>
    internal News HistoryOf(PluginManifest m) => new(m.Name, m.Icon ?? MenuIcons.Plugin, RunsStill(m.Id) ?? m.Version, null, Notes(m.Id, null, null));

    /// <summary>What is new in every plugin that has an update, fetched or not.</summary>
    internal List<News> NewsOfAll(bool withVibeCast)
    {
        var more = Updatable(withVibeCast);
        return [.. more.Select(u => NewsOf(u.Plugin, u.Release.Version)), .. Waiting.Where(w => more.All(u => u.Plugin.Id != w.Id)).Select(w => NewsOf(w, w.Version))];
    }

    /// <summary>The versions of the plugins that were added, for noticing at the next start which were updated.</summary>
    internal Dictionary<string, string> Versions => Store.States.Plugins.Where(p => !_dev.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => p.Value.Version);

    /// <summary>A version that only a newer VibeCast can run, or null.</summary>
    public string? TooNew(PluginManifest m) => Registry?.Plugins.FirstOrDefault(p => p.Id == m.Id)?.Versions
        .Where(v => v.Api > PluginApi.Version && Core.Plugins.Parse(v.Version) > Core.Plugins.Parse(m.Version)).MaxBy(v => Core.Plugins.Parse(v.Version))?.Version;

    /// <summary>The newer version of a plugin that is here, when the list has one that the others can live with.</summary>
    public PluginRelease? NewerOf(PluginManifest m) =>
        !_dev.ContainsKey(m.Id) && Registry?.Plugins.FirstOrDefault(p => p.Id == m.Id)?.Newest(PluginApi.Oldest, PluginApi.Version) is { } r && Core.Plugins.Parse(r.Version) > Core.Plugins.Parse(m.Version)
        && Installed.All(o => !o.Requires.TryGetValue(m.Id, out var need) || Core.Plugins.Suits(r.Version, need)) ? r : null;

    /// <summary>
    /// The plugins that have a newer version, with that version. With an update of VibeCast about to go in, that may also be one that only the newer
    /// VibeCast can run. What is here already and waits for the restart is not among them.
    /// </summary>
    public IReadOnlyList<(PluginManifest Plugin, PluginRelease Release)> Updatable(bool withVibeCast) =>
        Installed.Select(m => (Plugin: m, Release: withVibeCast && TooNew(m) is not null ? LaterOf(m) : NewerOf(m))).Where(u => u.Release is not null).Select(u => (u.Plugin, u.Release!)).ToList();

    private PluginRelease? LaterOf(PluginManifest m) => _dev.ContainsKey(m.Id) || Store.States.Coming.GetValueOrDefault(m.Id)?.Version == TooNew(m) ? null
        : Registry!.Plugins.First(p => p.Id == m.Id).Versions.First(v => v.Version == TooNew(m));

    /// <summary>The version that is here already and takes over with a newer VibeCast, or null.</summary>
    public string? Coming(string id) => Store.States.Coming.GetValueOrDefault(id)?.Version;

    // ---- Starting and stopping ----

    /// <summary>Starts every plugin that is on. The home page waits for this.</summary>
    public void Start()
    {
        try { Store.TakeOver(PluginApi.Oldest, PluginApi.Version); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("VibeCast", $"plugins.json could not be saved: {e.Message}"); }
        if (Watching.Last?.Unproven() is null) Store.Clean(); // The version before may come back, and needs its own.
        foreach (var folder in DevFolders)
            if (PluginStore.ReadFolder(folder) is { } dev) _dev[dev.Id] = (dev.Name, folder);
            else Log("VibeCast", $"No plugin in {folder}");
        if (Store.States.Starting is { } guilty)
        {
            // VibeCast stopped while this one was starting. Without it, the next start would only end the same way.
            Store.States.Starting = null;
            if (Store.States.Plugins.TryGetValue(guilty, out var state)) state.Enabled = false;
            _problems[guilty] = "Turned off because VibeCast stopped working while it was starting.";
            LeftOut = NameOf(guilty);
            Save();
        }
        else if (Watching.WithoutPlugins > 0) LeaveOut(Watching.WithoutPlugins > 1);
        StartAll();
        _timer.Start();
        _ = BringDownloads();
    }

    /// <summary>The plugins that were turned off because VibeCast did not open with them, in words, until somebody was told.</summary>
    public string? LeftOut { get; private set; }

    /// <summary>
    /// VibeCast did not open with its plugins, though none of them was starting just then. Turns off the one that the error names, or else those that
    /// are new since the version before, or else all.
    /// </summary>
    private void LeaveOut(bool all)
    {
        var on = Installed.Where(m => !_dev.ContainsKey(m.Id) && IsOn(m.Id)).ToList();
        var guilty = new List<PluginManifest>();
        if (!all)
        {
            try { var crash = File.ReadAllText(Path.Combine(Settings.Folder, "crash.txt")); guilty = on.Where(m => crash.Contains($"{Path.GetFileNameWithoutExtension(m.Assembly)}.", StringComparison.Ordinal)).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (guilty.Count == 0 && Watching.Last?.PluginsBefore is { } before)
            {
                var had = new PluginStore(before).States.Plugins;
                guilty = on.Where(m => had.GetValueOrDefault(m.Id)?.Version != m.Version).ToList();
            }
        }
        if (guilty.Count == 0) guilty = on;
        foreach (var m in guilty)
        {
            Store.States.Plugins[m.Id].Enabled = false;
            _problems[m.Id] = "Turned off because VibeCast didn't open with it.";
            Log(m.Id, $"{m.Version} was turned off, because VibeCast didn't open");
        }
        LeftOut = string.Join(", ", guilty.Select(m => m.Name));
        Save();
    }

    private void StartAll()
    {
        var before = _running.Count;
        var (order, problems) = Core.Plugins.Order(Installed.Where(m => IsOn(m.Id)).ToList(), PluginApi.Oldest, PluginApi.Version);
        foreach (var (id, why) in problems) _problems[id] = why;
        foreach (var id in Store.States.Plugins.Where(p => p.Value.Enabled && Store.Manifest(p.Key) is null).Select(p => p.Key)) _problems[id] = "Its files are damaged or missing. Remove it and add it again.";
        foreach (var m in order.Where(m => !Runs(m.Id))) StartOne(m);
        if (_running.Count == before) return;
        Added?.Invoke();
        FiltersChanged?.Invoke();
    }

    private void StartOne(PluginManifest m)
    {
        _problems.Remove(m.Id);
        foreach (var need in m.Requires.Keys) if (!Runs(need)) { _problems[m.Id] = $"It requires {NameOf(need)}, which couldn't start."; return; }
        var clock = Stopwatch.StartNew();
        RunningPlugin? run = null;
        try
        {
            if (!_dev.ContainsKey(m.Id)) { Store.States.Starting = m.Id; Store.Save(); }
            if (!_loaded.TryGetValue(m.Id, out var context))
                _loaded[m.Id] = context = new(m, _dev.TryGetValue(m.Id, out var dev) ? dev.Folder : Store.FolderOf(m.Id, m.Version), m.Requires.Keys.Select(id => _loaded[id]).ToList());
            var type = context.Main.GetExportedTypes().FirstOrDefault(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsAbstract)
                       ?? throw new InvalidDataException($"{m.Assembly} has no public class that is an IPlugin.");
            run = new RunningPlugin(m, context, this, _window, (IPlugin)Activator.CreateInstance(type)!);
            run.Plugin.Start(run);
            _running.Add(run);
            Log(m.Id, $"{m.Version} started in {clock.ElapsedMilliseconds} ms");
        }
        catch (Exception e)
        {
            e = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
            Log(m.Id, $"{m.Version} did not start: {e}");
            _problems[m.Id] = $"Couldn't start: {e.Message}";
            run?.Clear();
        }
        if (Store.States.Starting is null) return;
        Store.States.Starting = null;
        Save();
    }

    private void StopOne(RunningPlugin run)
    {
        _running.Remove(run);
        try { run.Plugin.Stop(); }
        catch (Exception e) { Log(run.Manifest.Id, $"did not stop well: {e}"); }
        run.Clear();
    }

    /// <summary>VibeCast is closing. The last one started goes first, so that none loses what it needs.</summary>
    public void Stop()
    {
        _timer.Stop();
        _window.Link.Changed -= OnLink;
        foreach (var r in _running.AsEnumerable().Reverse().ToList()) StopOne(r);
    }

    /// <summary>Turns a plugin on, with those it needs, or off, with those that need it.</summary>
    public void Turn(string id, bool on)
    {
        var all = Installed;
        if (on)
        {
            void On(string id)
            {
                _devOff.Remove(id);
                if (Store.States.Plugins.TryGetValue(id, out var state)) state.Enabled = true;
                foreach (var need in all.FirstOrDefault(m => m.Id == id)?.Requires.Keys ?? Enumerable.Empty<string>()) On(need);
            }
            On(id);
            Save();
            StartAll();
        }
        else
        {
            var off = Core.Plugins.Dependents(all, id).Append(id).ToHashSet();
            foreach (var r in _running.Where(r => off.Contains(r.Manifest.Id))) Keep(r);
            _devOff.UnionWith(off.Where(_dev.ContainsKey));
            foreach (var o in off) if (Store.States.Plugins.TryGetValue(o, out var state)) state.Enabled = false;
            foreach (var o in off) _problems.Remove(o);
            Save();
            foreach (var r in _running.Where(r => off.Contains(r.Manifest.Id)).Reverse().ToList()) StopOne(r);
            Added?.Invoke();
            FiltersChanged?.Invoke();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Remembers what a plugin has to set before it is turned off, for its page. Only the names go to the disk: what is set is each person's own, so that is
    /// remembered until VibeCast closes, and for them alone.
    /// </summary>
    private void Keep(RunningPlugin r)
    {
        try
        {
            if (SettingsScreen.OptionsOf(r) is not { Count: > 0 } all) return;
            var off = $"{r.Manifest.Name} is off. Turn it on to change this setting.";
            _kept[r.Manifest.Id] = (_window.Settings.Now?.Id, all.Select(o =>
            {
                var (on, value, help) = (o.On?.Invoke(), o.Choices is { } choices && o.At!() is var at && choices() is var c && at >= 0 && at < c.Count ? c[at] : o.Value?.Invoke(), o.Help());
                return new Option(o.Group, o.Icon, o.Name, () => $"{off}\n\n{help}") { On = on is { } was ? () => was : null, Value = value is null ? null : () => value, Do = () => { }, Faint = true };
            }).ToList());
            if (!_dev.ContainsKey(r.Manifest.Id)) Store.Keep(r.Manifest.Id, all.Select(o => new KeptSetting(o.Group, o.Icon, o.Name)));
        }
        catch (Exception e) { r.Log($"its settings can't be shown while it is off: {e.Message}"); }
    }

    /// <summary>What a plugin that is off has to set, to be seen only.</summary>
    internal List<Option> Kept(string id) => _kept.TryGetValue(id, out var kept) && kept.Profile == _window.Settings.Now?.Id ? kept.Lines
        : Store.Kept(id).Select(k => new Option(k.Group, k.Icon, k.Name, () => $"{NameOf(id)} is off. Turn it on to see and change this setting.") { Do = () => { }, Faint = true }).ToList();

    /// <summary>The plugins, by name, that would stop working without this one.</summary>
    public List<string> NeedIt(string id) => Core.Plugins.Dependents(Installed.Where(m => IsOn(m.Id)), id).Select(NameOf).ToList();
    /// <summary>The copy here came from this server. One that a developer runs from a folder counts as it.</summary>
    public bool CameFrom(string id, string? server) => _dev.ContainsKey(id) || server is not null && Store.States.Plugins.TryGetValue(id, out var s) && s.Server == server;
    public string NameOf(string id) => Installed.FirstOrDefault(m => m.Id == id)?.Name ?? Registry?.Plugins.FirstOrDefault(p => p.Id == id)?.Name ?? id;

    /// <summary>A plugin caused an error while VibeCast ran. True when it was one, which is then off until the next start, and VibeCast goes on.</summary>
    public bool Blame(Exception e)
    {
        for (var at = e; at is not null; at = at.InnerException)
            foreach (var frame in new StackTrace(at).GetFrames())
                if (frame.GetMethod()?.Module.Assembly is { } assembly && AssemblyLoadContext.GetLoadContext(assembly) is PluginContext { Manifest: { } m } && _running.FirstOrDefault(r => r.Manifest.Id == m.Id) is { } run)
                {
                    Log(m.Id, $"stopped over an error: {e}");
                    _window.LeavePlugin(m.Id);
                    var off = Core.Plugins.Dependents(_running.Select(r => r.Manifest), m.Id);
                    foreach (var r in _running.Where(r => off.Contains(r.Manifest.Id)).Reverse().ToList()) { StopOne(r); _problems[r.Manifest.Id] = $"It requires {m.Name}, which stopped."; }
                    StopOne(run);
                    _problems[m.Id] = $"Stopped because of an error: {e.Message}";
                    Added?.Invoke();
                    FiltersChanged?.Invoke();
                    Changed?.Invoke();
                    return true;
                }
        return false;
    }

    // ---- The list, and fetching ----

    /// <summary>A server was joined, came back or was left.</summary>
    private void OnLink()
    {
        var now = _window.Link.Online ? _window.Link.Id : null;
        if (now == _asked) return;
        _asked = now;
        if (now is not null) _ = Ask();
        else if (!_window.Link.Joined) Changed?.Invoke();
        async Task Ask() { await RefreshServed(); Changed?.Invoke(); }
    }

    private async Task<PluginRegistry> ReadServed(string server)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var from = await ((IServer)_window.Link).Read(ServerFiles.List, ct: stop.Token);
        using var text = new StreamReader(from);
        return PluginRegistry.ReadServer(await text.ReadToEndAsync(stop.Token), server);
    }

    /// <summary>Asks the server what it offers. When it is away, what it said last still stands.</summary>
    private async Task RefreshServed()
    {
        if (_window.Link is not { Online: true, Id: { } server }) return;
        try
        {
            var list = await ReadServed(server);
            if (_window.Link.Id == server) _served = list;
        }
        catch (ServerRefused e) when (e.Status == System.Net.HttpStatusCode.NotFound) { _served = new([]); } // An older server.
        catch (Exception e) when (ServerLink.IsNetwork(e)) { Log("VibeCast", $"the server's list of plugins can't be read: {e.Message}"); }
    }

    public async Task Refresh()
    {
        await Task.WhenAll(RefreshPublic(), RefreshServed());
        Changed?.Invoke();
    }

    private async Task RefreshPublic()
    {
        try
        {
            string json;
            if (OtherList is { Length: > 0 } file && !file.StartsWith("http", StringComparison.OrdinalIgnoreCase)) json = await File.ReadAllTextAsync(file);
            else
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                json = await _http.GetStringAsync(OtherList is { Length: > 0 } web ? web : List, stop.Token);
            }
            _public = PluginRegistry.Read(json, OtherList is { Length: > 0 });
            ListProblem = null;
            Looked = DateTime.Now;
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is UnauthorizedAccessException)
        {
            ListProblem = e is System.Text.Json.JsonException ? "The list of plugins can't be read." : "Can't reach GitHub to load the list of plugins.";
        }
    }

    /// <summary>Fetches a plugin, with those it needs, and starts it. For one that is here, that is an update. Says what went wrong, or null.</summary>
    /// <param name="later">Fetches the newest version even if only a newer VibeCast can run it, and keeps it for that one.</param>
    public async Task<string?> Add(string id, bool later = false)
    {
        if (Fetching is not null) return "Another plugin is downloading. Try again when it's finished.";
        Fetching = (id, 0);
        Changed?.Invoke();
        try
        {
            if (Registry is null) await Refresh();
            if (Registry is not { } list) return ListProblem;
            var here = Installed.ToDictionary(m => m.Id, m => m.Version);
            var (fetch, problem) = Core.Plugins.Plan(list, here, id, PluginApi.Oldest, later ? int.MaxValue : PluginApi.Version);
            if (problem is not null) return problem;
            var (all, done) = (fetch.Sum(f => f.Release.Size), 0L);
            foreach (var (plugin, release) in fetch)
            {
                if (_dev.ContainsKey(plugin.Id)) continue;
                await Bring(plugin, release, share => Tell((done + share * release.Size) / all));
                if (!later) Store.Enter(plugin.Id, release.Version, plugin.Id != id, plugin.Server);
                Log(plugin.Id, $"{release.Version} {(later ? "is here for the next VibeCast" : "added")}");
                done += release.Size;
            }
            if (later) { Store.Await(fetch.Where(f => !_dev.ContainsKey(f.Plugin.Id)).Select(f => (f.Plugin.Id, f.Release.Version, f.Plugin.Id != id, f.Plugin.Server))); return null; }
            Turn(id, here.ContainsKey(id) ? IsOn(id) : true);
            return null;
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is InvalidDataException or UnauthorizedAccessException or ServerRefused)
        {
            Log(id, $"not added: {e.Message}");
            return e is InvalidDataException or ServerRefused ? e.Message : e is IOException or UnauthorizedAccessException ? "Couldn't save the plugin. Check that there is enough free disk space." : "The download failed. Check the internet connection.";
        }
        finally
        {
            Fetching = null;
            Changed?.Invoke();
        }

        void Tell(double share)
        {
            if (Fetching is { } f && share - f.Share < 0.01) return;
            Fetching = (id, share);
            Changed?.Invoke();
        }
    }

    /// <summary>This server has it for whoever is here, also when a copy from the public list stands before it in <see cref="Registry"/>.</summary>
    public bool Offers(string id, string? server) => server is not null && Served.Plugins.Exists(p => p.Id == id && p.Server == server);

    /// <summary>The copy that is here, or would be, is the one of the public list. Ask before <see cref="AddServed"/>, and say that it is replaced.</summary>
    public bool IsPublic(string id) => ServedPlugins.IsPublic(Store.States, _public, id);

    /// <summary>
    /// A newer version on the server of a plugin that came from the public list and is no longer there, so that it gets no updates any more. For as long as
    /// the public list has it, nothing is offered in its place.
    /// </summary>
    public PluginRelease? MovedToServer(string id) => _public is { } listed && listed.Plugins.TrueForAll(p => p.Id != id) && !_dev.ContainsKey(id) && Store.States.Plugins.GetValueOrDefault(id) is { Server: null } had
        && Served.Plugins.Find(p => p.Id == id)?.Newest(PluginApi.Oldest, PluginApi.Version) is { } r && Core.Plugins.Parse(r.Version) > Core.Plugins.Parse(had.Version) ? r : null;

    /// <summary>
    /// Adds a plugin that a server offers its people, or updates it, from that server and nowhere else. Only after somebody pressed something that says so.
    /// What the plugin saved stays, and from then on its updates come from that server. Says in words for the screen why it didn't work, or null. Then
    /// everything is as it was before.
    /// </summary>
    /// <param name="serverId">The server they were asked about. Not another one that this VibeCast is connected to by now.</param>
    /// <param name="replacePublic">They were told that the copy from VibeCast's public list is replaced, see <see cref="IsPublic"/>. Without it, that one stays and this says so.</param>
    public async Task<string?> AddServed(string id, string serverId, bool replacePublic = false)
    {
        const string gone = "VibeCast isn't connected to this server any more.", away = "The server isn't responding. Try again in a moment.";
        if (Fetching is not null) return "Another plugin is downloading. Try again when it's finished.";
        if (_dev.ContainsKey(id)) return $"{NameOf(id)} runs from a folder for developers.";
        if (_window.Link.Id != serverId) return gone;
        if (!_window.Link.Online) return away;
        Fetching = (id, 0);
        Changed?.Invoke();
        try
        {
            if (_public is null) await RefreshPublic();
            var list = await ReadServed(serverId);
            if (_window.Link.Id != serverId) return gone;
            _served = list;
            var wasHere = Store.States.Plugins.ContainsKey(id);
            if (await ServedPlugins.Add(Store, list, _public, id, serverId, replacePublic, PluginApi.Oldest, PluginApi.Version,
                async (plugin, release) => await Fetch(release.Url, release.Size, n => Tell(plugin.Id, (double)n / release.Size), serverId)) is { } problem) { Log(id, $"not added from the server: {problem}"); return problem; }
            Log(id, $"{Store.States.Plugins[id].Version} added from the server{(replacePublic ? ", in place of the public one" : "")}");
            Turn(id, !wasHere || IsOn(id));
            return null;
        }
        catch (Exception e) when (Errors.IsNetwork(e) || ServerLink.IsNetwork(e) || e is InvalidDataException or UnauthorizedAccessException or ServerRefused)
        {
            Log(id, $"not added from the server: {e.Message}");
            return e is InvalidDataException or ServerRefused ? e.Message : e is UnauthorizedAccessException or IOException and not HttpIOException ? "Couldn't save the plugin. Check that there is enough free disk space." : away;
        }
        finally
        {
            Fetching = null;
            Changed?.Invoke();
        }

        void Tell(string what, double share)
        {
            if (Fetching is { } f && f.Id == what && share - f.Share < 0.01) return;
            Fetching = (what, share);
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Fetches a version and puts its files in place. Of one that is here in an older version, only what is different, when that is known and less.
    /// Of a new version the whole package comes last, some minutes after the others. Until then it is put together from its parts.
    /// </summary>
    private async Task Bring(PluginEntry plugin, PluginRelease release, Action<double> progress)
    {
        try
        {
            if (release.Small is { } small && await Task.Run(() => Store.Have(plugin.Id, small)) is { } here
                && small.Size + small.Parts.Where(p => !here.ContainsKey(p)).Sum(p => p.Packed) < release.Size) { await Parts(small, here); return; }
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is InvalidDataException or UnauthorizedAccessException)
        {
            Log(plugin.Id, $"{release.Version}: only the changes did not work, so all of it is fetched: {e.Message}");
        }
        try
        {
            using var whole = await Fetch(release.Url, release.Size, n => progress((double)n / release.Size), plugin.Server);
            await Task.Run(() => Store.Place(whole, plugin, release));
        }
        catch (Exception e) when (release.Small is not null && Errors.IsNetwork(e))
        {
            Log(plugin.Id, $"{release.Version}: the whole package can't be fetched, so it is put together from its parts: {e.Message}");
            await Parts(release.Small, []);
        }

        async Task Parts(PluginSmall small, Dictionary<PluginPart, string> here)
        {
            var missing = small.Parts.Where(p => !here.ContainsKey(p)).ToList();
            var (all, done) = (small.Size + missing.Sum(p => p.Packed), 0L);
            var fetched = new Dictionary<PluginPart, Stream>();
            try
            {
                using var file = await Fetch(small.Url, small.Size, n => progress((double)n / all));
                done = small.Size;
                foreach (var part in missing)
                {
                    fetched[part] = await Fetch(part.Url, part.Packed, n => progress((double)(done + n) / all));
                    done += part.Packed;
                }
                await Task.Run(() => Store.Place(file, plugin, release, here, fetched));
            }
            finally { foreach (var f in fetched.Values) f.Dispose(); }
            Log(plugin.Id, $"{release.Version}: fetched {all >> 10} KB, the whole is {release.Size >> 10} KB, {here.Count} large files were here, {missing.Count} new");
        }
    }

    /// <summary>A file of a release, in a temporary file that goes when it is closed. Never more of it than the list says there is.</summary>
    /// <param name="server">The server whose file it is. Null for one on the internet.</param>
    private async Task<FileStream> Fetch(string url, long size, Action<long> progress, string? server = null)
    {
        var file = new FileStream(Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}.zip"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            if (server is not null)
            {
                if (_window.Link.Id != server) throw new HttpRequestException("This VibeCast has left the server of the plugin");
                await using var sent = await ((IServer)_window.Link).Read(ServerFiles.File(url));
                await Copy(sent);
                return file;
            }
            if (OtherList is { Length: > 0 } && !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                await using var local = File.OpenRead(url);
                await local.CopyToAsync(file);
                return file;
            }
            using var answer = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            answer.EnsureSuccessStatusCode();
            await using var from = await answer.Content.ReadAsStreamAsync();
            await Copy(from);
            return file;
        }
        catch { await file.DisposeAsync(); throw; }

        async Task Copy(Stream from)
        {
            var buffer = new byte[1 << 16];
            while (true)
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var n = await from.ReadAsync(buffer, stop.Token);
                if (n == 0) return;
                if (file.Position + n > size) throw new InvalidDataException("The download has the wrong size, so it was deleted.");
                await file.WriteAsync(buffer.AsMemory(0, n));
                progress(file.Position);
            }
        }
    }

    /// <summary>Fetches every newer version there is. Says what went wrong, by plugin.</summary>
    public async Task<Dictionary<string, string>> UpdateAll()
    {
        var problems = new Dictionary<string, string>();
        // One may bring another along, so each is looked at again when it is its turn.
        foreach (var id in Outdated.Select(m => m.Id))
            if (Outdated.Any(m => m.Id == id) && await Add(id) is { } problem) problems[id] = problem;
        return problems;
    }

    /// <summary>Fetches everything of <see cref="Updatable"/>. Says what went wrong, by plugin.</summary>
    public async Task<Dictionary<string, string>> UpdateAll(bool withVibeCast)
    {
        var problems = new Dictionary<string, string>();
        foreach (var id in Updatable(withVibeCast).Select(u => u.Plugin.Id).ToList())
        {
            while (Fetching is not null) await Task.Delay(200); // The hourly look may be at it.
            // One may have brought another along.
            if (Updatable(withVibeCast).FirstOrDefault(u => u.Plugin.Id == id) is not { Release: { } release }) continue;
            if (await Add(id, release.Api > PluginApi.Version) is { } problem) problems[id] = problem;
        }
        return problems;
    }

    /// <param name="saved">Also deletes what the plugin saved.</param>
    public void Remove(string id, bool saved)
    {
        Turn(id, false);
        Store.Remove(id);
        _problems.Remove(id);
        _kept.Remove(id);
        // What came along only for it goes too, unless something else needs it.
        foreach (var other in Store.States.Plugins.Keys.ToList())
            if (Store.GoesAlong(other) && !Installed.Any(m => m.Requires.ContainsKey(other))) { Turn(other, false); Store.Remove(other); }
        if (saved)
            try { foreach (var data in _window.Settings.Viewers.Select(v => DataOf(id, v)).Append(DataOf(id)).Distinct()) if (Directory.Exists(data)) Directory.Delete(data, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log(id, $"what it saved could not be deleted: {e.Message}"); }
        Changed?.Invoke();
    }

    internal static string DataOf(string id) => Path.Combine(Settings.Folder, "plugin-data", id);
    internal static string DataOf(string id, Viewer? who) => Path.Combine(Settings.FolderOf(who), "plugin-data", id);

    /// <summary>
    /// Reelhound used to be a part of VibeCast. Whoever had connected it gets the plugin, with the connection, and notices nothing.
    /// Without the internet it is tried again later, and until it has worked the settings keep everything.
    /// </summary>
    private async Task BringDownloads()
    {
        const string id = "reelhound";
        var s = _window.Settings;
        if (s.DownloadsAddress is null || s.DownloadsPin is null || s.ProtectedDownloadsToken is null) return;
        if (!Store.States.Plugins.ContainsKey(id) && !_dev.ContainsKey(id))
        {
            try
            {
                Directory.CreateDirectory(DataOf(id));
                await File.WriteAllTextAsync(Path.Combine(DataOf(id), "connection.json"), System.Text.Json.JsonSerializer.Serialize(
                    new { Address = s.DownloadsAddress, Pin = s.DownloadsPin, ProtectedToken = s.ProtectedDownloadsToken, Outside = s.DownloadsOutside }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log(id, $"the connection could not be moved: {e.Message}"); return; }
            if (await Add(id) is { } problem) { Log(id, $"could not take over yet: {problem}"); return; }
        }
        (s.DownloadsAddress, s.DownloadsPin, s.ProtectedDownloadsToken, s.DownloadsOutside) = (null, null, null, []);
        s.Save();
    }

    private DateTime _notBefore;
    private int _failed;

    /// <summary>
    /// Fetches the plugins that everybody has, in the background and without a word. Nothing waits for it. Without the internet there is no list, and the next
    /// look tries again. When the list is there and the download fails, the next try is an hour later, then two, up to a day.
    /// </summary>
    internal async Task BringIncluded()
    {
#if DEBUG
        if (OtherList is not { Length: > 0 }) return; // Checks start with an empty folder, and must not fetch anything from the internet each time.
#endif
        foreach (var id in Core.Plugins.Included)
        {
            if (!Store.Lacks(id) || _dev.ContainsKey(id)) continue;
            if (await Task.Run(() => LeftBehind(id)))
            {
                Log(id, "was removed before, so it stays away");
                try { Store.NoteRemoved(id); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("VibeCast", $"plugins.json could not be saved: {e.Message}"); }
                continue;
            }
            // The page for new people has them wait until somebody has chosen. And never from a server, which could name any code like that.
            if (_public?.Plugins.Any(p => p.Id == id) != true || Fetching is not null || _window.Welcoming && _window.Settings.WelcomeDue || _window.Undisturbed || DateTime.UtcNow < _notBefore) continue;
            if (await Add(id) is null) { _failed = 0; continue; } // Why not is in the log.
            _notBefore = DateTime.UtcNow.AddHours(Math.Min(24, 1 << Math.Min(_failed++, 5)));
        }
    }

    /// <summary>Whether a plugin that is not here once was: each has a folder for its data from its first start on, and a line in the log.</summary>
    private static bool LeftBehind(string id)
    {
        if (Directory.Exists(DataOf(id))) return true;
        try { lock (Logging) return File.Exists(LogFile) && Core.Plugins.WasHere(File.ReadLines(LogFile), id); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Save()
    {
        try { Store.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("VibeCast", $"plugins.json could not be saved: {e.Message}"); }
    }

    internal void Say() { Added?.Invoke(); }
    internal event Action? ProfileChanged;
    /// <summary>Somebody else uses VibeCast now. A plugin that fails at it keeps nobody from it.</summary>
    internal void SayProfile()
    {
        foreach (var told in ProfileChanged?.GetInvocationList() ?? [])
            try { ((Action)told)(); }
            catch (Exception e) { Log("profiles", $"a plugin failed at the change: {e}"); }
    }

    internal void SayFilters() { FiltersChanged?.Invoke(); }

    private static readonly Lock Logging = new();
    internal static void Log(string id, string line)
    {
        lock (Logging)
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                if (new FileInfo(LogFile) is { Exists: true, Length: > 1 << 20 }) File.Delete(LogFile);
                File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {id}: {line}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>
/// Where the code of one plugin lives. What VibeCast and the plugin share comes from VibeCast, what it needs of another plugin from that one,
/// and everything else from its own folder, so two plugins can use different versions of a library.
/// </summary>
internal sealed class PluginContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _files;
    private readonly List<PluginContext> _needs;
    public PluginManifest Manifest { get; }
    public string Folder { get; }
    public Assembly Main { get; }

    public PluginContext(PluginManifest m, string folder, List<PluginContext> needs) : base(m.Id)
    {
        (Manifest, Folder, _needs) = (m, folder, needs);
        var main = Path.Combine(folder, m.Assembly);
        _files = new(main);
        Main = LoadFromAssemblyPath(main);
    }

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is "VibeCast.Sdk" or "VibeCast.Core" or "Microsoft.Windows.SDK.NET" or "WinRT.Runtime") return null; // From VibeCast, or the types would not be the same.
        // One copy of what reads controllers for the whole program, so that no two of them ask the same controller at once.
        if (name.Name == "SDL3-CS")
            try { return Default.LoadFromAssemblyName(name); }
            catch (Exception e) when (e is FileNotFoundException or FileLoadException) { } // It wants a newer one than VibeCast has, and gets its own.
        foreach (var n in _needs) if (n.Main.GetName().Name == name.Name) return n.Main;
        var path = _files.ResolveAssemblyToPath(name) ?? Path.Combine(Folder, name.Name + ".dll");
        return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
    }

    protected override nint LoadUnmanagedDll(string name)
    {
        var file = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
        var path = _files.ResolveUnmanagedDllToPath(name) ?? new[] { Path.Combine(Folder, file), Path.Combine(Folder, "runtimes", "win-x64", "native", file) }.FirstOrDefault(File.Exists);
        return path is null ? 0 : LoadUnmanagedDllFromPath(path);
    }
}

/// <summary>A plugin that has started, and what it added. This is the side of VibeCast that it sees.</summary>
internal sealed class RunningPlugin(PluginManifest manifest, PluginContext context, PluginManager all, MainWindow window, IPlugin plugin) : IPluginHost
{
    private readonly List<object> _services = [];
    public IPlugin Plugin => plugin;
    public List<PluginApp> Apps { get; } = [];
    public List<VideoFilter> Filters { get; } = [];
    public IDownloadSource? Downloads { get; private set; }
    public List<IServerAccess> Access { get; } = [];
    public Func<IEnumerable<Option>>? Options { get; private set; }
    public Func<Screen>? Page { get; private set; }
    public Assistant? Helper { get; private set; }
    public IMusic? Music { get; private set; }

    public PluginManifest Manifest => manifest;
    public string Folder => context.Folder;
    public string Data { get; } = Directory.CreateDirectory(PluginManager.DataOf(manifest.Id)).FullName;

    private Viewer? Now => window.Settings.Now;
    public string? Profile => Now is null or { IsFirst: true } ? null : Now.Id;
    public string? ProfileName => Now?.Name;
    public string ProfileData => Directory.CreateDirectory(PluginManager.DataOf(manifest.Id, Now)).FullName;
    private Action? _profileChanged;
    public event Action? ProfileChanged
    {
        add { _profileChanged += value; all.ProfileChanged += value; }
        remove { _profileChanged -= value; all.ProfileChanged -= value; }
    }

    /// <summary>What it is asked to add while it starts is announced once, for all plugins together.</summary>
    private bool Started => all.Running.Contains(this);
    public void AddApp(PluginApp app) { Apps.Add(app); if (Started) all.Say(); }
    public void AddSettings(Func<IEnumerable<Option>> options) => Options = options;
    public void AddAssistant(Assistant assistant) => Helper = assistant;
    public void AddMusic(IMusic music) => Music = music;
    public Task UseMusicFormat(bool on) => window.UseMusicFormat(on);
    public IGuide Guide => window.Guide;
    public Action? Hold() => window.HoldAll();
    private Screen? _over;
    public void ShowOver(Screen? page, Action? closed = null)
    {
        if (page is not null) window.Over.Open(_over = page, closed);
        else if (_over is not null && window.Over.Page == _over) window.Over.Close();
    }
    public void AddSettingsPage(Func<Screen> page) => Page = page;
    public void AddFilters(IEnumerable<VideoFilter> filters) { Filters.AddRange(filters); if (Started) { all.Say(); all.SayFilters(); } }
    public PluginPermissions? Permissions { get; private set; }
    public void AddPermissions(PluginPermissions permissions) { Permissions = permissions; if (Started) all.Say(); }
    public void AddAccess(IServerAccess access) { Access.Add(access); if (Started) all.Say(); }
    public void AddDownloads(IDownloadSource source)
    {
        Downloads = source;
        source.Changed += Tell;
        if (Started) all.Say();
    }
    private void Tell() => Later(() => { if (Started) all.Say(); });
    public void Provide<T>(T service) where T : class => _services.Add(service);
    public T? Get<T>() where T : class => all.Running.Where(r => manifest.Requires.ContainsKey(r.Manifest.Id)).SelectMany(r => r._services).OfType<T>().FirstOrDefault();

    IReadOnlyList<VideoFilter> IPluginHost.Filters => [.. all.Filters.Where(f => !f.VideosOnly)];
    private Action? _filtersChanged;
    public event Action? FiltersChanged
    {
        add { _filtersChanged += value; all.FiltersChanged += value; }
        remove { _filtersChanged -= value; all.FiltersChanged -= value; }
    }

    public void Clear()
    {
        if (Downloads is not null) Downloads.Changed -= Tell;
        foreach (var d in _filtersChanged?.GetInvocationList() ?? []) all.FiltersChanged -= (Action)d;
        foreach (var d in _profileChanged?.GetInvocationList() ?? []) all.ProfileChanged -= (Action)d;
        _profileChanged = null;
        ShowOver(null);
        if (Music is not null) _ = window.UseMusicFormat(false);
        (Downloads, Options, Page, Lines, Helper, Music, _filtersChanged) = (null, null, null, null, null, null, null);
        Apps.Clear();
        Access.Clear();
        Filters.Clear();
        _services.Clear();
    }

    public void Open(Screen screen) => window.Open(screen);
    public void CloseScreen() => window.CloseScreen();
    public void GoHome() => window.GoHome();
    public void ShowSettings(string section) => window.ShowSettings(section);
    public void Tell(string title, string text, string icon) => window.Together.Note.Show(null, title, text, icon);
    /// <summary>Its lines in the menu.</summary>
    public Func<IEnumerable<MenuItem>>? Lines { get; private set; }
    public void AddMenu(Func<IEnumerable<MenuItem>> items) => Lines = items;
    public bool Playing => window.Playback.Active || window.Web.App is not null || window.InGame;
    public bool Quiet => window.QuietFor(Apps);
    public TimeSpan Idle => window.Idle;
    public void Write(string title, string help, string start, int most, Func<string, Task<string?>> done)
    {
        var status = Ui.Label(help, 24, Ui.Dim, maxWidth: 1100);
        WriteScreen? page = null;
        var pad = new WordPad("", "Done", most, true, async text => { if (await done(text) is { } wrong) status.Text = wrong; else if (page is { IsVisible: true }) CloseScreen(); });
        pad.Set(start);
        window.Open(page = new WriteScreen(title, status, pad));
    }
    public void ShowMenu(Func<IEnumerable<MenuItem>> items, string title, MenuCard? card = null, Action? closed = null)
    {
        window.Trying.Close();
        if (window.InGame && items().FirstOrDefault()?.Label == "Resume") window.OpenGameMenu(items, title, card, closed ?? (() => { })); // The menu of a running game begins with the way back to it.
        else window.Escape.Open(null, closed ?? (() => { }), items, title, card);
    }

    public void TryFilters(FilterSteps steps, Action? closed = null) => window.Filtering.TryFilters(steps, closed);
    public void PlacePeople(IReadOnlyDictionary<string, Point>? places) => window.Together.Places = places;
    public bool ButtonsTaken => window.Together.Quick.Takes || window.Together.Aim.Takes || window.Together.Talk.Takes || window.Together.Answering || window.Together.Steers;
    public void OpenPerson(string id) => window.Together.OpenPerson(id);
    public bool MenuOpen => window.Escape.IsOpen;
    /// <summary>It reads controllers itself.</summary>
    public bool ReadsPads { get; private set; }
    /// <summary>The page is one of this plugin's.</summary>
    public bool Made(Screen page) => System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(page.GetType().Assembly) == context;
    public void Press(Nav key) { ReadsPads = true; window.OnPluginPad(this, key); }
    /// <summary>What its page does with the buttons of a remote while they are held.</summary>
    internal Func<Nav, bool, bool>? Held { get; private set; }
    public void HoldRemote(Func<Nav, bool, bool>? takes) => Held = takes;
    public void UnderGame(GameUnder? game)
    {
        if (game is null && !_game) return; // Another plugin's may be running.
        _game = game is not null;
        window.UnderGame(game);
    }
    private bool _game;
    public void Curtain(Action swap) => window.OverGame.Curtain(swap);
    public bool InFront => window.TakesDevices;
    public Window Window => window;
    public Size ViewSize => window.Frame.Size;
    public double UiScale => window.UiScale;
    public Task<BitmapSource?> Picture(string url, int width, CancellationToken ct = default) =>
        url.StartsWith("https://", StringComparison.Ordinal) ? ImageLoader.Web.LoadAsync(url, width, ct) : Task.FromResult<BitmapSource?>(null);
    public (bool Supported, bool On) Hdr => Displays.GetHdr(window.Display.Device);
    public Task UseHdr(bool on) => on ? window.Hdr.On(window.Display.Device) : window.Hdr.Off();
    public Task UseSurround(bool on) => window.SurroundOut.Use(Manifest.Id, on);
    public string? PlexAddress => window.Settings.ServerUri;
    public Task<List<string>> PlexAddresses() => window.PlexAddressesAsync();
    public IServer Server => window.Link;
    public string Protect(string secret) => Settings.Protect(secret);
    public string? Unprotect(string? secret) => Settings.Unprotect(secret);
    public void Later(Action action) => window.Dispatcher.BeginInvoke(action);
    public void Log(string line) => PluginManager.Log(manifest.Id, line);
}
