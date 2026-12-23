using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace VibeCast;

/// <summary>
/// When Windows stops drawing for this program, such as after its own drawing crashed or the graphics card ran out of memory, WPF can't go
/// on: its windows stay as they were, over a film that still runs. So they are taken away, and VibeCast starts anew where it was.
/// </summary>
internal static class Rescue
{
    /// <summary>What was on, for the one that starts anew.</summary>
    /// <param name="Plex">The film's number on the Plex server.</param>
    /// <param name="Web">The streaming app.</param>
    /// <param name="Key">What was on in that app.</param>
    public sealed record Place(string? Plex, string? Web, string? Key, string? Title, double At);
    private sealed record Kept(List<long> When, Place? Was);

    /// <summary>How often it may happen within a while. After that it says so, and does not try again.</summary>
    private const int Most = 2, WithinMs = 10 * 60_000, PatienceMs = 5000;
    private const string Again = "--again";
    private static string KeptFile => Path.Combine(Settings.Folder, "restart.json");
    private static int _on;

    /// <summary>What an earlier one left for this one, which took over from it.</summary>
    public static Place? Was { get; private set; }
    /// <summary>This one took over.</summary>
    public static bool TookOver { get; private set; }

    /// <summary>Whether WPF can't draw any more, whatever it was doing.</summary>
    public static bool Is(object? error)
    {
        for (var e = error as Exception; e is not null; e = e.InnerException)
        {
            if (((uint)e.HResult & 0xFFFF0000) == 0x88980000) return true; // All of WPF's own drawing.
            if (e.StackTrace?.Contains("NotifyPartitionIsZombie", StringComparison.Ordinal) == true) return true; // Out of memory comes this way too.
        }
        return false;
    }

    /// <summary>Starts anew. Comes back only when that happened too often, or could not be done.</summary>
    /// <param name="was">What is on.</param>
    /// <param name="save">Whatever must not be lost, such as a game.</param>
    public static void Go(Func<Place?> was, Action save)
    {
        if (Interlocked.Exchange(ref _on, 1) != 0) return;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var before = Read()?.When.Where(t => now - t is >= 0 and < WithinMs).ToList() ?? [];
        if (before.Count >= Most || Environment.ProcessPath is not { } self) { HideAll(); return; }
        Place? place = null;
        try { place = was(); } catch (Exception e) { Debug.WriteLine(e); }
        try { Directory.CreateDirectory(Settings.Folder); File.WriteAllText(KeptFile, JsonSerializer.Serialize(new Kept([.. before, now], place))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { HideAll(); return; } // It could not be counted, and might never end.
        try
        {
            var start = new ProcessStartInfo(self) { UseShellExecute = false };
            start.ArgumentList.Add(Again);
            start.ArgumentList.Add($"{Environment.ProcessId}");
#if DEBUG
            start.Environment["VIBECAST_SCRIPT"] = Environment.GetEnvironmentVariable("VIBECAST_SCRIPT_AGAIN") ?? "quit";
#endif
            using var next = Process.Start(start);
            if (next is not null) AllowSetForegroundWindow(next.Id); // This one is in front, and hands that on.
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { HideAll(); return; }
        // What is saved may hang, as may everything here now.
        new Thread(() => { Thread.Sleep(PatienceMs); End(); }) { IsBackground = true }.Start();
        HideAll();
        try { save(); } catch (Exception e) { Debug.WriteLine(e); }
        End();
    }

    /// <summary>Nothing is closed in the usual way, for that would draw.</summary>
    private static void End() => Process.GetCurrentProcess().Kill();

    /// <summary>First of all in a new one: waits until the one before is gone, which holds the film, the sound and the settings.</summary>
    public static void TakeOver(string[] arguments)
    {
        if (Array.IndexOf(arguments, Again) is not (>= 0 and var at) || at + 1 >= arguments.Length || !int.TryParse(arguments[at + 1], out var id)) return;
        try { using var last = Process.GetProcessById(id); last.WaitForExit(2 * PatienceMs); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // It is gone.
        (TookOver, Was) = (true, Read()?.Was);
    }

    private static Kept? Read()
    {
        try { return JsonSerializer.Deserialize<Kept>(File.ReadAllText(KeptFile)) is { When: not null } k ? k : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>Takes every window of this program off the screen, without WPF.</summary>
    public static void HideAll()
    {
        EnumWindows((w, _) =>
        {
            var thread = GetWindowThreadProcessId(w, out var of);
            if (of != Environment.ProcessId || !IsWindowVisible(w)) return true;
            // Not waiting for another thread, which may be stuck. This one gets to no message any more.
            if (thread == GetCurrentThreadId()) ShowWindow(w, 0); else ShowWindowAsync(w, 0);
            return true;
        }, 0);
    }

    /// <summary>Takes one window away without waiting for its thread, or for anything to be drawn.</summary>
    public static void Hide(nint window) { if (IsWindowVisible(window)) ShowWindowAsync(window, 0); }

    private delegate bool Each(nint window, nint with);
    [DllImport("user32")] private static extern bool EnumWindows(Each each, nint with);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] private static extern bool ShowWindowAsync(nint window, int how);
    [DllImport("user32")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
}
