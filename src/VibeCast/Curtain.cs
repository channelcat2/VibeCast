using System.Diagnostics;
using System.IO;
using System.Windows;

namespace VibeCast;

/// <summary>
/// The update screen, a small program of its own (VibeCast.Updating), because it must stay up while this one is replaced.
/// It opens before the old version closes and leaves when the new one says that its window is there.
/// </summary>
internal static class Curtain
{
    private const string Argument = "--updated";
    /// <summary>The update screen this start came from, or null after an ordinary start.</summary>
    private static readonly string? Open = Environment.GetCommandLineArgs() is var a && Array.IndexOf(a, Argument) is var i and > 0 && i + 1 < a.Length ? a[i + 1] : null;

    public static bool JustUpdated => Open is not null;

    /// <summary>Covers the area, in screen pixels. Returns the arguments for the new version once the screen is up, or null if it did not come.</summary>
    /// <param name="version">The new version of VibeCast. Empty when only plugins are updated.</param>
    /// <param name="plugins">The plugins that go in, in words. Empty when there are none.</param>
    public static async Task<string[]?> Show(Rect area, bool front, string version, string plugins = "")
    {
        try
        {
            // A copy elsewhere, because the updater closes every program that runs from the install folder.
            var folder = Path.Combine(Path.GetTempPath(), "VibeCast");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "VibeCast.Updating.exe");
            try { File.Copy(Path.Combine(AppContext.BaseDirectory, "VibeCast.Updating.exe"), file, true); }
            catch (IOException) when (File.Exists(file)) { /* The last one is still open. It is the same program. */ }
            var id = Guid.NewGuid().ToString("N");
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Ready." + id);
            var root = Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('\\'))!;
            using var p = Process.Start(new ProcessStartInfo(file,
            [
                id, $"{(int)area.X}", $"{(int)area.Y}", $"{(int)area.Width}", $"{(int)area.Height}", front ? "1" : "0",
                $"{Environment.ProcessId}", root, version, plugins,
            ]) { UseShellExecute = false, WorkingDirectory = folder });
            return await Task.Run(() => ready.WaitOne(5000)) ? [Argument, id] : null;
        }
        catch (Exception) { return null; } // The update goes on, with the updater's own window instead.
    }

    /// <summary>Tells the update screen that there is something else to look at now.</summary>
    public static void Leave()
    {
        if (Open is null) return;
        if (!EventWaitHandle.TryOpenExisting("VibeCast.Shown." + Open, out var shown)) return;
        shown.Set();
        shown.Dispose();
    }
}
