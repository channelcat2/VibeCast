using System.Diagnostics;
using System.IO;

namespace VibeCast;

/// <summary>
/// The first thing VibeCast does. While its version is new here, a small program of the version before watches whether it opens, and brings that one back
/// if it does not (VibeCast.Updating). Uses nothing of VibeCast but <see cref="LastGood"/>, since anything else may be what is broken.
/// </summary>
internal static class Watching
{
    public const string Updated = "--updated";
    private const string Without = "--without-plugins";
    private static string? _id;

    /// <summary>What is kept of the version before. Null when this copy was not installed.</summary>
    public static LastGood? Last { get; } = AppContext.BaseDirectory.TrimEnd('\\') is var here && Path.GetFileName(here).Equals("current", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(here) is { } root ? new(root) : null;

    /// <summary>The screen or the watcher that waits for this one, by the name of its events.</summary>
    public static string? Id => _id;
    /// <summary>It did not open with the plugins: 1 leaves out those that are suspected, 2 all. 0 as always.</summary>
    public static int WithoutPlugins { get; private set; }

    /// <summary>Returns true when that was all there is to do.</summary>
    public static bool Begin(string[] args)
    {
        if (args.Contains("--reaches")) { Environment.ExitCode = 73; return true; } // Only asked whether it gets as far as this.
        if (args.Any(a => a.StartsWith("--veloapp", StringComparison.Ordinal))) return false;
        if (Array.IndexOf(args, Without) is var w and >= 0 && w + 1 < args.Length && int.TryParse(args[w + 1], out var level)) WithoutPlugins = level;
        if (Array.IndexOf(args, Updated) is var i and >= 0 && i + 1 < args.Length && args[i + 1] != "none")
        {
            _id = args[i + 1];
            Environment.SetEnvironmentVariable("DOTNET_DISABLE_GUI_ERRORS", null); // From the watcher, and not for the games and programs that are started from here.
            return false;
        }
        if (Last?.Unproven() is not { Worked: < LastGood.Starts } s) return false;
        var id = Guid.NewGuid().ToString("N");
        if (s.Area.Split(',') is not [var x, var y, var width, var height, var front]) return false;
        if (Start(Last.App, [id, x, y, width, height, front, $"{Environment.ProcessId}", Path.GetDirectoryName(Last.Current)!, "", "", s.DataFolder, "watch"]) is not { } p) return false;
        p.Dispose();
        _id = id;
        return false;
    }

    /// <summary>Opens the update screen of a version, as a copy elsewhere, because the updater closes every program that runs from the install folder.</summary>
    public static Process? Start(string from, string[] arguments)
    {
        var folder = Path.Combine(Path.GetTempPath(), "VibeCast");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"VibeCast.Updating-{LastGood.VersionIn(from) ?? "here"}.exe");
        foreach (var old in Directory.GetFiles(folder, "VibeCast.Updating*.exe"))
            if (old != file) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        try { File.Copy(Path.Combine(from, "VibeCast.Updating.exe"), file, true); }
        catch (IOException) when (File.Exists(file)) { /* The last one is still open. It is the same program. */ }
        return Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, WorkingDirectory = folder });
    }

    /// <summary>Somebody else says it when this one can't go on, and opens it again. Right after the start that may still be on its way.</summary>
    public static bool Watched
    {
        get
        {
            if (_id is null) return false;
            for (var i = 0; i < 20; i++, Thread.Sleep(100))
                if (EventWaitHandle.TryOpenExisting("VibeCast.Watching." + _id, out var there)) { there.Dispose(); return true; }
            return false;
        }
    }

    /// <summary>The window is there, or there is something else to look at now.</summary>
    public static void Shown()
    {
        if (_id is null || !EventWaitHandle.TryOpenExisting("VibeCast.Shown." + _id, out var shown)) return;
        shown.Set();
        shown.Dispose();
    }
}
