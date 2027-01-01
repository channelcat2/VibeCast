using System.IO;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;
using VibeCast.Core;
using ZstdSharp;
using ZstdSharp.Unsafe;

namespace VibeCast;

/// <summary>
/// Finds new versions among the GitHub releases and fetches them. A fetched version goes in when VibeCast closes,
/// so it never interrupts a film. Only a copy put there by the installer can update itself.
/// </summary>
public sealed class Updates
{
    private const string Repository = "https://github.com/channelcat2/VibeCast";
    private enum State { Idle, Checking, Downloading, Ready, UpToDate, Failed }

    private readonly Settings _settings;
    private readonly Func<bool> _busy;
    private readonly UpdateManager? _manager;
    private readonly Watched _source;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private State _state;
    private UpdateProgress? _progress;
    private (string Text, double Share) _now;
    private string _coming = "";
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private string _error = "";
    private VelopackAsset? _ready;
    private bool _asked, _looking, _lookFailed;
    private long? _looked;

    /// <summary>Raised on the interface thread when <see cref="Status"/> changes.</summary>
    public event Action? Changed;

    /// <param name="busy">True while something is playing, when a download could disturb it.</param>
    public Updates(Settings settings, Func<bool> busy)
    {
        (_settings, _busy) = (settings, busy);
        (_manager, _source) = Manager();
        if (_manager is null) return;
        _ready = _manager.UpdatePendingRestart is { } waiting && !Refused(waiting) ? waiting : null;
        if (_ready is not null) _state = State.Ready;
        _timer.Tick += (_, _) =>
        {
            // Soon after the start, then every quarter of an hour, which GitHub allows for several PCs in one house. While something plays, look again shortly.
            if (_settings.AutoUpdate && _busy()) { _timer.Interval = TimeSpan.FromSeconds(30); return; }
            _timer.Interval = TimeSpan.FromMinutes(15);
            if (_settings.AutoUpdate) _ = Check();
        };
        _timer.Start();
        _look.Tick += (_, _) => Look();
    }

    private void Look()
    {
        if (_progress?.Read() is not { } now || now == _now) return;
        _now = now;
        Changed?.Invoke();
    }

    /// <summary>The manager is null when this copy was not installed, and so cannot update.</summary>
    private static (UpdateManager?, Watched) Manager()
    {
        // VIBECAST_UPDATES, a folder or web address with releases, is for trying an update before publishing it.
        var source = new Watched(Environment.GetEnvironmentVariable("VIBECAST_UPDATES") is not { Length: > 0 } other ? new GithubSource(Repository, null, false)
            : other.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new SimpleWebSource(other) : new SimpleFileSource(new DirectoryInfo(other)));
        if (!VelopackLocator.IsCurrentSet) return (null, source);
        var manager = new Quick(source);
        return (manager.IsInstalled ? manager : null, source);
    }

    /// <summary>
    /// An update that was fetched but never put in, because the PC was switched off with VibeCast open. Puts it in before
    /// anything else opens. Returns true when this process should end for it.
    /// </summary>
    public static bool ApplyAtStart(Func<Rect> area, bool front)
    {
        if (Curtain.JustUpdated) return false; // Never twice in a row, should it keep failing.
        try
        {
            if (Manager().Item1 is not { UpdatePendingRestart: { } waiting } manager || Refused(waiting)) return false;
            var at = area();
            Keep(waiting, at, front);
            var covered = Curtain.Show(at, front, waiting.Version.ToString()).GetAwaiter().GetResult();
            manager.WaitExitThenApplyUpdates(waiting, silent: covered, restart: !covered, restartArgs: covered ? null : ["--updated", "none"]);
            return true;
        }
        catch (Exception) { return false; }
    }

    public static string Version { get; } = typeof(Updates).Assembly.GetName().Version!.ToString(3);
    internal bool Busy => _state is State.Checking or State.Downloading;
    /// <summary>It is not known yet whether there is something new.</summary>
    internal bool Checking => _state is State.Checking;
    /// <summary>Why the last look or download failed, or null.</summary>
    internal string? Trouble => _state is State.Failed ? _error : null;
    /// <summary>The version that is arriving or waits for the restart, with what it brings.</summary>
    internal News Coming
    {
        get
        {
            var version = _state is State.Downloading && System.Version.TryParse(_coming, out var coming) ? coming : _ready is null ? null : Number(_ready);
            return new(VibeCast.News.Own, MenuIcons.Logo, Version, version?.ToString(), version is null ? [] : Since(version));
        }
    }
    public bool Ready => _ready is not null;
    /// <summary>What the waiting update brings, from every version since this one. It travels with the update.</summary>
    public List<VersionChanges> ReadyChanges => _ready is null ? [] : Since(Number(_ready));
    /// <summary>The same up to the newest version that is out, fetched or not, as far as is known.</summary>
    public List<VersionChanges> NewerChanges => Newest is { } n ? Since(n) : [];
    /// <summary>The newest version that is out, once GitHub was asked. Null when this one is the newest or that is not known.</summary>
    public Version? Newest => new[] { _source.Published.Newest, _ready is null ? null : Number(_ready) }.Max() is { } n && n > System.Version.Parse(Version) ? n : null;

    private List<VersionChanges> Since(Version last) =>
        Changes.Between(_source.Published.Changes.Concat(Changes.Parse(_ready?.NotesMarkdown)).DistinctBy(v => v.Number).OrderByDescending(v => v.Number), System.Version.Parse(Version), last);

    private static Version Number(VelopackAsset a) => new(a.Version.Major, a.Version.Minor, a.Version.Patch);

    /// <summary>One line about how this copy stands to the newest version, for above the list of changes.</summary>
    public string News => _state is State.Downloading ? $"Downloading version {_coming}. {_now.Text}"
        : Ready ? $"Version {ReadyVersion} is ready and will be installed when VibeCast restarts."
        : _asked && _state is State.Failed ? _error
        : _looking || _state is State.Checking ? "Checking for updates…"
        : Newest is { } n ? _manager is null ? $"Version {n} is available." : $"Version {n} is available. Update in Settings > VibeCast > Version."
        : _lookFailed ? "Can't reach GitHub to check for updates."
        : _looked is null ? "" : "VibeCast is up to date.";
    public string? ReadyVersion => _ready?.Version.ToString();

    public string Status => _manager is null ? Version : _state switch
    {
        State.Checking => "Checking…",
        State.Downloading => _now.Text,
        State.Ready => $"Restart to install {_ready!.Version}",
        State.UpToDate => _skipped is null ? $"{Version}, up to date" : $"{Version}. Version {_skipped} didn't open here",
        State.Failed => _error,
        _ => Version,
    };

    /// <summary>False when this copy was not installed, and so can't put in a new version.</summary>
    public bool Possible => _manager is not null
#if DEBUG
        || _ready is not null || _finds is not null
#endif
        ;

    /// <summary>How much of fetching an update is done, from 0 to 1. Null while none is being fetched.</summary>
    public double? Share => _state is State.Downloading ? _now.Share : null;

    public string Help => _manager is null
        ? "This copy of VibeCast wasn't installed with the installer, so it can't update automatically."
        : _state is State.Downloading ? $"Version {_coming} is being downloaded and prepared. You can keep using VibeCast in the meantime."
        : Ready ? "The update is ready. Press OK to install it now, or it's installed when you exit."
        : "Press OK to check for updates of VibeCast and your plugins.";

    /// <summary>Asks what is out, without fetching it. For the list of changes, in every copy of VibeCast.</summary>
    public async void LookUp()
    {
#if DEBUG
        if (_finds is not null) return;
#endif
        // GitHub answers only so often in an hour.
        if (_looking || Busy || _looked is { } t && Environment.TickCount64 - t < 10 * 60_000) return;
        _looking = true;
        Changed?.Invoke();
        try
        {
            await _source.GetReleaseFeed(new Quiet(), "VibeCastApp", "win");
            _looked = Environment.TickCount64;
            _lookFailed = false;
        }
        catch (Exception) { _lookFailed = true; } // The list this copy came with is still there.
        _looking = false;
        Changed?.Invoke();
    }

    private sealed class Quiet : IVelopackLogger
    {
        public void Log(VelopackLogLevel logLevel, string? message, Exception? exception) { }
    }

    /// <param name="asked">The person pressed for it, so they are told what went wrong.</param>
    /// <returns>Done when it is known that there is nothing, or when the update is here.</returns>
    public async Task Check(bool asked = false)
    {
#if DEBUG
        if (_finds is { } finds) { await Act(finds); return; }
#endif
        if (_manager is null) return;
        if (Busy)
        {
            if (!asked) return;
            _asked = true;
            return;
        }
        _asked = asked;
        var waiting = Ready; // An older update may be waiting already. It stays usable if this fails.
        try
        {
            Set(State.Checking);
            var found = await _manager.CheckForUpdatesAsync();
            (_looked, _lookFailed) = (Environment.TickCount64, false);
            _skipped = found is not null && Refused(found.TargetFullRelease) ? found.TargetFullRelease.Version.ToString() : null;
            if (found is null || _skipped is not null) { Set(waiting ? State.Ready : State.UpToDate); return; }
            if (found.TargetFullRelease.Version != _ready?.Version)
            {
                _coming = found.TargetFullRelease.Version.ToString();
                _progress = _source.Watch(found);
                _now = _progress.Read();
                Set(State.Downloading);
                _look.Start();
                try { await _manager.DownloadUpdatesAsync(found); }
                finally { _look.Stop(); }
                await Whole(found.TargetFullRelease);
                _ready = found.TargetFullRelease;
            }
            Set(State.Ready);
        }
        catch (Exception e) // Whatever goes wrong here must not take the app down with it.
        {
            _error = e is System.Net.Http.HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } ? "No releases found"
                : Errors.IsNetwork(e) ? "Can't reach GitHub"
                : e is ChecksumFailedException or InvalidDataException ? "The download was damaged" : "The update failed";
            Set(waiting ? State.Ready : State.Failed);
        }
    }

    /// <summary>Hands the update to the installer, which waits for this process to end. Call as the last thing before exit, when everything is saved.</summary>
    /// <param name="covered">The update screen is up, see <see cref="Curtain.Show"/>, and opens VibeCast again. Without it the updater does, and shows its own window.</param>
    public void ApplyAfterExit(bool restart, bool covered, Rect area, bool front)
    {
        if (_ready is null) return;
        try
        {
            Keep(_ready, area, front);
            if (!restart) Curtain.Check(area, front, _ready.Version.ToString());
            _manager!.WaitExitThenApplyUpdates(_ready, silent: !restart || covered, restart: restart && !covered, restartArgs: null);
        }
        catch (Exception) { /* The next start tries again. */ }
    }

    private string? _skipped;
    /// <summary>It did not open on this PC once, so the version before came back. A later one is put in as ever.</summary>
    private static bool Refused(VelopackAsset version) => Watching.Last?.Refuses(version.Version.ToString()) == true;

    /// <summary>This version stays beside the new one until that has shown that it works. Without that the update goes in all the same.</summary>
    private static void Keep(VelopackAsset next, Rect area, bool front)
    {
        var why = Watching.Last is { } last ? last.Keep(next.Version.ToString(), Settings.Folder, $"{(int)area.X},{(int)area.Y},{(int)area.Width},{(int)area.Height},{(front ? 1 : 0)}") : "it was not installed";
        LastGood.Log(Settings.Folder, why is null ? $"Version {Version} is kept until {next.Version} has opened {LastGood.Starts} times." : $"Version {Version} can't be kept while {next.Version} goes in: {why}.");
    }

    /// <summary>Looks at every file of a version that was fetched. One that isn't what it should be is deleted, and fetched anew the next time.</summary>
    private async Task Whole(VelopackAsset fetched)
    {
        var file = Path.Combine(VelopackLocator.Current.PackagesDir!, fetched.FileName);
        try { await Task.Run(() => QuickPackage.Check(file)); }
        catch (InvalidDataException e)
        {
            LastGood.Log(Settings.Folder, $"Version {fetched.Version} was not taken: {e.Message}");
            try { File.Delete(file); } catch (IOException) { }
            throw;
        }
    }

    /// <summary>The same for whoever waits for it: also when one is being fetched already, it is done when that is over.</summary>
    public async Task CheckToEnd()
    {
        if (!Busy) { await Check(true); return; }
        var over = new TaskCompletionSource();
        void Look() { if (!Busy) over.TrySetResult(); }
        Changed += Look;
        try { await over.Task; }
        finally { Changed -= Look; }
    }

#if DEBUG
    /// <summary>For checks: as if this version were here, waiting for the restart.</summary>
    internal void Pretend(string version)
    {
        _ready = new VelopackAsset { Version = SemanticVersion.Parse(version), NotesMarkdown = $"## {version}\n- Something new that this version brings\n- And something else, with a line that is long enough to need a second one on the card" };
        Set(State.Ready);
    }

    private string? _finds;
    /// <summary>For checks: what looking for an update finds from now on. A version, which then arrives slowly, or "none", or "failed".</summary>
    internal void Finds(string what) { _finds = what; Changed?.Invoke(); }

    private async Task Act(string what)
    {
        if (Busy) return;
        var waiting = Ready;
        Set(State.Checking);
        await Task.Delay(1500);
        if (what == "none") { Set(waiting ? State.Ready : State.UpToDate); return; }
        if (what == "failed") { _error = "Can't reach GitHub"; Set(waiting ? State.Ready : State.Failed); return; }
        for (var i = 0; i <= 10; i++)
        {
            (_coming, _now) = (what, ($"Downloading {i * 1.2:0.0} of 12.0 MB", i / 10.0));
            Set(State.Downloading);
            await Task.Delay(300);
        }
        Pretend(what);
    }
#endif

    private void Set(State s)
    {
        _state = s;
        Changed?.Invoke();
    }

    /// <summary>Puts a new version together in a fraction of the time, see <see cref="QuickPackage"/>. After anything unexpected the whole version is fetched.</summary>
    private sealed class Quick(IUpdateSource source) : UpdateManager(source)
    {
        protected override async Task DownloadAndApplyDeltaUpdates(UpdateInfo updates, string targetFile, Action<int> progress, CancellationToken cancelToken)
        {
            // What goes wrong here makes the updater fetch the whole version, as ever.
            var changes = updates.DeltasToTarget.OrderBy(d => d.Version).ToList();
            await Task.WhenAll(changes.Select(async c =>
            {
                await Source.DownloadReleaseEntry(Log, c, Here(c), _ => { }, cancelToken);
                await VerifyPackageChecksumAsync(c);
            }));
            // The updater's own way of putting it together does not compare the files that stay the same, so it is not tried after this one.
            var old = Here(updates.BaseRelease!);
            var files = changes.Select(c => Here(c)).ToList();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Task.Run(() => QuickPackage.Build(old, files, targetFile, Apply), cancelToken);
            Log.Log(VelopackLogLevel.Information, $"Put together from {files.Count} changes in {clock.ElapsedMilliseconds} ms.", null);
            progress(100);
        }

        private string Here(VelopackAsset package) => Path.Combine(Locator.PackagesDir!, package.FileName);

        /// <summary>The differences are made as with "zstd --patch-from": the old file is what the new one refers to.</summary>
        private static byte[] Apply(byte[] old, byte[] difference)
        {
            var size = Decompressor.GetDecompressedSize(difference);
            if (size > int.MaxValue) throw new InvalidDataException("The difference is damaged."); // Also when it does not say.
            var made = new byte[size];
            using var reader = new Decompressor();
            reader.SetParameter(ZSTD_dParameter.ZSTD_d_windowLogMax, 31);
            reader.LoadDictionary(old);
            if (reader.Unwrap(difference, made, 0) != made.Length) throw new InvalidDataException("The difference is damaged.");
            return made;
        }
    }

    /// <summary>Passes everything on to the real source, and notes which files are being written, so their progress can be seen.</summary>
    private sealed class Watched(IUpdateSource source) : IUpdateSource
    {
        private UpdateProgress? _progress;
        private string _whole = "";
        private volatile Out _published = new(null, []);

        /// <summary>What was out when the releases were last read.</summary>
        public Out Published => _published;
        public sealed record Out(Version? Newest, List<VersionChanges> Changes);

        public UpdateProgress Watch(UpdateInfo update)
        {
            _whole = update.TargetFullRelease.FileName;
            return _progress = new(update.TargetFullRelease.Size, update.DeltasToTarget.Sum(d => d.Size), Length);
        }

        // Asks for the size without opening the file, which the updater does not share.
        private static long Length(string file)
        {
            try { return new FileInfo(file) is { Exists: true } f ? f.Length : 0; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
        }

        public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
        {
            var feed = await source.GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease);
            var whole = feed.Assets.Where(a => a.Type == VelopackAssetType.Full).OrderByDescending(a => a.Version).ToList();
            if (whole.Count > 0) _published = new(Number(whole[0]), Changes.Merge(whole.Select(a => a.NotesMarkdown)));
            return feed;
        }

        public async Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset entry, string file, Action<int> progress, CancellationToken cancel = default)
        {
            if (entry.FileName == _whole) _progress?.StartWhole(file);
            else
            {
                // The updater puts the new version together under this name. One left by an attempt that was cut off would look like progress.
                var built = Path.Combine(Path.GetDirectoryName(file)!, _whole + ".partial");
                try { File.Delete(built); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                _progress?.StartChanges(file, entry.Size, built);
            }
            await source.DownloadReleaseEntry(logger, entry, file, progress, cancel);
            _progress?.Finished(file);
        }
    }
}
