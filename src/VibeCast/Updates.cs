using System.IO;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;
using Velopack.Sources;
using VibeCast.Core;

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
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private State _state;
    private int _percent;
    private string _error = "";
    private VelopackAsset? _ready;

    /// <summary>Raised on the interface thread when <see cref="Status"/> changes.</summary>
    public event Action? Changed;

    /// <param name="busy">True while something is playing, when a download could disturb it.</param>
    public Updates(Settings settings, Func<bool> busy)
    {
        (_settings, _busy) = (settings, busy);
        if ((_manager = Manager()) is null) return;
        _ready = _manager.UpdatePendingRestart;
        if (_ready is not null) _state = State.Ready;
        _timer.Tick += (_, _) =>
        {
            // Soon after the start, then every few hours. While something plays, look again shortly.
            if (_settings.AutoUpdate && _busy()) { _timer.Interval = TimeSpan.FromSeconds(30); return; }
            _timer.Interval = TimeSpan.FromHours(6);
            if (_settings.AutoUpdate) Check();
        };
        _timer.Start();
    }

    /// <summary>Null when this copy was not installed, and so cannot update.</summary>
    private static UpdateManager? Manager()
    {
        if (!VelopackLocator.IsCurrentSet) return null;
        // VIBECAST_UPDATES, a folder or web address with releases, is for trying an update before publishing it.
        var manager = Environment.GetEnvironmentVariable("VIBECAST_UPDATES") is { Length: > 0 } other
            ? new UpdateManager(other) : new UpdateManager(new GithubSource(Repository, null, false));
        return manager.IsInstalled ? manager : null;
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
            if (Manager() is not { UpdatePendingRestart: { } waiting } manager) return false;
            var arguments = Curtain.Show(area(), front, waiting.Version.ToString()).GetAwaiter().GetResult();
            manager.WaitExitThenApplyUpdates(waiting, silent: arguments is not null, restart: true, restartArgs: arguments ?? ["--updated", "none"]);
            return true;
        }
        catch (Exception) { return false; }
    }

    public static string Version { get; } = typeof(Updates).Assembly.GetName().Version!.ToString(3);
    public bool Ready => _ready is not null;
    /// <summary>What the waiting update brings, from every version since this one. It travels with the update.</summary>
    public List<VersionChanges> ReadyChanges => _ready is null ? []
        : Changes.Between(Changes.Parse(_ready.NotesMarkdown), System.Version.Parse(Version), new(_ready.Version.Major, _ready.Version.Minor, _ready.Version.Patch));
    public string? ReadyVersion => _ready?.Version.ToString();

    public string Status => _manager is null ? Version : _state switch
    {
        State.Checking => "Checking…",
        State.Downloading => $"Downloading, {_percent}%",
        State.Ready => $"Restart to get {_ready!.Version}",
        State.UpToDate => $"{Version}, up to date",
        State.Failed => _error,
        _ => Version,
    };

    public string Help => _manager is null
        ? "This copy of VibeCast was not put here by its installer, so it can't update itself."
        : Ready ? "The new version is ready. Press OK to restart into it now, or it goes in by itself when you exit."
        : "Press OK to look for a new version.";

    public async void Check()
    {
        if (_manager is null || _state is State.Checking or State.Downloading) return;
        var waiting = Ready; // An older update may be waiting already. It stays usable if this fails.
        try
        {
            Set(State.Checking);
            var found = await _manager.CheckForUpdatesAsync();
            if (found is null) { Set(waiting ? State.Ready : State.UpToDate); return; }
            if (found.TargetFullRelease.Version != _ready?.Version)
            {
                _percent = 0;
                Set(State.Downloading);
                var ui = Dispatcher.CurrentDispatcher;
                await _manager.DownloadUpdatesAsync(found, p => ui.BeginInvoke(() => { _percent = p; Changed?.Invoke(); }));
                _ready = found.TargetFullRelease;
            }
            Set(State.Ready);
        }
        catch (Exception e) // Whatever goes wrong here must not take the app down with it.
        {
            _error = e is System.Net.Http.HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } ? "No releases found"
                : Errors.IsNetwork(e) ? "Can't reach GitHub"
                : e is ChecksumFailedException ? "The download was damaged" : "The update failed";
            Set(waiting ? State.Ready : State.Failed);
        }
    }

    /// <summary>Hands the update to the installer, which waits for this process to end. Call as the last thing before exit.</summary>
    /// <param name="arguments">For the new version, from <see cref="Curtain.Show"/>. Without them the updater shows its own window.</param>
    public void ApplyAfterExit(bool restart, string[]? arguments)
    {
        if (_ready is null) return;
        try { _manager!.WaitExitThenApplyUpdates(_ready, silent: !restart || arguments is not null, restart: restart, restartArgs: arguments); }
        catch (Exception) { /* The next start tries again. */ }
    }

    private void Set(State s)
    {
        _state = s;
        Changed?.Invoke();
    }
}
