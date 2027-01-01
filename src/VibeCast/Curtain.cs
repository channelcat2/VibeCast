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
    /// <summary>This start came from an update, and not from a person.</summary>
    public static bool JustUpdated { get; } = Environment.GetCommandLineArgs().Contains(Watching.Updated);

    /// <summary>
    /// Covers the area, in screen pixels. Returns true once the screen is up. It waits for this process to end, and then opens VibeCast again and sees to it
    /// that it opens, so nobody else may do that.
    /// </summary>
    /// <param name="version">The new version of VibeCast. Empty when only plugins are updated.</param>
    /// <param name="plugins">The plugins that go in, in words. Empty when there are none.</param>
    public static async Task<bool> Show(Rect area, bool front, string version, string plugins = "")
    {
        try
        {
            var id = Guid.NewGuid().ToString("N");
            using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Ready." + id);
            using var p = Open(id, area, front, version, plugins, "update");
            if (await Task.Run(() => ready.WaitOne(5000))) return true;
            p?.Kill(); // Somebody else opens VibeCast again now, and one of them is enough.
            return false;
        }
        catch (Exception) { return false; } // The update goes on, with the updater's own window instead.
    }

    /// <summary>The same program without the screen, for an update that goes in while VibeCast is closed: it looks at the new version and brings this one back if that is no good.</summary>
    public static void Check(Rect area, bool front, string version)
    {
        try { Open(Guid.NewGuid().ToString("N"), area, front, version, "", "exit")?.Dispose(); }
        catch (Exception e) { LastGood.Log(Settings.Folder, $"Version {version} goes in without a check: {e.Message}"); }
    }

    private static Process? Open(string id, Rect area, bool front, string version, string plugins, string what) => Watching.Start(AppContext.BaseDirectory,
    [
        id, $"{(int)area.X}", $"{(int)area.Y}", $"{(int)area.Width}", $"{(int)area.Height}", front ? "1" : "0",
        $"{Environment.ProcessId}", Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('\\'))!, version, plugins, Settings.Folder, what,
    ]);

    /// <summary>Tells the update screen that there is something else to look at now.</summary>
    public static void Leave() => Watching.Shown();
}
