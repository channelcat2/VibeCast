using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace VibeCast;

/// <summary>
/// The version that worked last, kept beside the new one until that has opened a few times. Should the new one not open, it takes its place again.
/// Part of VibeCast, which keeps it before an update goes in, and of VibeCast.Updating, which watches the new version and goes back. It needs
/// nothing but what .NET itself has, because it runs before anything of a new version that could be broken.
/// </summary>
/// <param name="root">The install folder, with "current" in it.</param>
internal sealed class LastGood(string root)
{
    /// <summary>A new version has to open this often. Some faults only show once it reads what it saved itself.</summary>
    public const int Starts = 3;
    private const long Room = 1L << 30;
    /// <summary>In the install folder, where the updater and the packaging tool write their own.</summary>
    private static readonly string[] NotListed = ["sq.version", "Squirrel.exe", "VibeCast_ExecutionStub.exe", "files.sha256"];

    public string Current { get; } = Path.Combine(root, "current");
    public string Folder { get; } = Path.Combine(root, "last");
    public string App => Path.Combine(Folder, "app");
    private string Data => Path.Combine(Folder, "data");
    /// <summary>The folder with the list of plugins from before the update, or null.</summary>
    public string? PluginsBefore => Path.Combine(Data, "plugins") is var at && File.Exists(Path.Combine(at, "plugins.json")) ? at : null;
    private string StateFile => Path.Combine(Folder, "state.txt");
    private string RefusedFile => Path.Combine(root, "refused.txt");

    /// <param name="From">The version that is kept.</param>
    /// <param name="To">The one that has to show that it works.</param>
    /// <param name="DataFolder">Where the settings are.</param>
    /// <param name="Area">Where the window was, and 1 when it was in front of everything: x,y,width,height,front.</param>
    /// <param name="Worked">How often the new one has opened.</param>
    public sealed class State(string from, string to, string dataFolder, string area, int worked)
    {
        public string From { get; } = from;
        public string To { get; } = to;
        public string DataFolder { get; } = dataFolder;
        public string Area { get; } = area;
        public int Worked { get; } = worked;
    }

    /// <summary>What is kept, or null. Only there once everything of it is.</summary>
    public State? Kept()
    {
        try
        {
            var l = File.ReadAllLines(StateFile);
            return l.Length >= 6 && l[5] == "whole" && int.TryParse(l[4], out var worked) ? new(l[0], l[1], l[2], l[3], worked) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private void Write(State s) => Replace(StateFile, string.Join("\n", s.From, s.To, s.DataFolder, s.Area, $"{s.Worked}", "whole"));

    private static void Replace(string file, string text)
    {
        var tmp = file + ".tmp";
        using (var f = new FileStream(tmp, FileMode.Create))
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            f.Write(bytes, 0, bytes.Length);
            f.Flush(true);
        }
        if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
    }

    /// <summary>The version in a folder, as the updater wrote it down.</summary>
    public static string? VersionIn(string folder)
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(folder, "sq.version"));
            var (from, to) = (text.IndexOf("<version>", StringComparison.Ordinal), text.IndexOf("</version>", StringComparison.Ordinal));
            return from >= 0 && to > from ? text.Substring(from + 9, to - from - 9) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The installed version has not opened often enough yet, and the one before it is kept.</summary>
    public State? Unproven() => Kept() is { } s && s.To == VersionIn(Current) ? s : null;

    // ---- Keeping ----

    /// <summary>
    /// Keeps the version that runs, before another one goes in. The files are not copied: each gets a second name, and the updater only ever takes
    /// away the first. Returns why it can't be kept, or null.
    /// </summary>
    public string? Keep(string to, string dataFolder, string area)
    {
        try
        {
            if (VersionIn(Current) is not { } from) return "the installed version is not known";
            if (Room > Free()) return "there is too little room on the disk";
            if (Unproven() is { } before && before.Worked < Starts) return KeepBefore(before, to, dataFolder, area);
            Drop();
            Directory.CreateDirectory(App);
            foreach (var file in Directory.GetFiles(Current, "*", SearchOption.AllDirectories))
            {
                var at = Path.Combine(App, file.Substring(Current.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(at)!);
                if (!CreateHardLinkW(at, file, IntPtr.Zero)) File.Copy(file, at);
            }
            if (Damage(App) is { } damage) { Drop(); return damage; }
            foreach (var name in new[] { "VibeCast.exe", "Update.exe" }) if (File.Exists(Path.Combine(root, name))) File.Copy(Path.Combine(root, name), Path.Combine(Folder, name));
            KeepData(dataFolder);
            Write(new(from, to, dataFolder, area, 0));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Drop(); return e.Message; }
    }

    /// <summary>The version that runs has not shown yet that it can be relied on, so the one before it stays the one to go back to.</summary>
    private string? KeepBefore(State before, string to, string dataFolder, string area)
    {
        if (Damage(App) is { } damage) { Drop(); return damage; }
        KeepData(dataFolder); // Those of now: what was changed since must not be lost.
        Write(new(before.From, to, dataFolder, area, 0));
        return null;
    }

    private long Free()
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!).AvailableFreeSpace; }
        catch (ArgumentException) { return long.MaxValue; } // A folder on another PC.
    }

    /// <summary>
    /// The settings as the old version left them. A new one that never opened may have written them in a way that the old one can't read. Sign-ins,
    /// what websites keep and what plugins keep are not among them: nobody should have to sign in again.
    /// </summary>
    private void KeepData(string from)
    {
        if (Directory.Exists(Data)) Directory.Delete(Data, true);
        foreach (var file in Settings(from))
        {
            var at = Path.Combine(Data, file.Substring(from.TrimEnd('\\').Length + 1));
            Directory.CreateDirectory(Path.GetDirectoryName(at)!);
            File.Copy(file, at);
        }
    }

    private static IEnumerable<string> Settings(string folder)
    {
        bool Is(string f) => (f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".json.before", StringComparison.OrdinalIgnoreCase)) && Path.GetFileName(f) != "casting.json";
        if (!Directory.Exists(folder)) yield break;
        foreach (var f in Directory.GetFiles(folder).Where(Is)) yield return f;
        if (Directory.Exists(Path.Combine(folder, "profiles"))) foreach (var d in Directory.GetDirectories(Path.Combine(folder, "profiles"))) foreach (var f in Directory.GetFiles(d).Where(Is)) yield return f;
        var plugins = Path.Combine(folder, "plugins", "plugins.json");
        if (File.Exists(plugins)) yield return plugins;
    }

    // ---- How it went ----

    /// <summary>The new version has opened. After the last of those the old one is not needed any more, and goes at the next start, when nobody waits.</summary>
    public void Opened() { if (Unproven() is { } s) Write(new(s.From, s.To, s.DataFolder, s.Area, s.Worked + 1)); }

    /// <summary>Takes away what is not needed any more. For a quiet moment after the start.</summary>
    public void Tidy()
    {
        if (!Directory.Exists(Folder) || Unproven() is { Worked: < Starts }) return;
        Drop();
    }

    private void Drop()
    {
        try
        {
            if (File.Exists(StateFile)) File.Delete(StateFile); // First, so that nothing half deleted is ever taken for a version.
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Next time.
    }

    /// <summary>It did not open here, so it is not put in again. A later one is.</summary>
    public bool Refuses(string version)
    {
        try { return File.Exists(RefusedFile) && File.ReadAllLines(RefusedFile).Contains(version); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Puts the version that worked last back in its place, with its settings if the new one never opened. VibeCast must be closed. Returns why it
    /// could not be done, or null. Whenever the power fails in between, either the one or the other is there, apart from the moment between two names.
    /// </summary>
    public string? GoBack()
    {
        try
        {
            if (Kept() is not { } s) return "no earlier version is kept";
            if (VersionIn(App) != s.From) return "the earlier version is not whole";
            if (Damage(App) is { } damage) return damage;
            File.AppendAllText(RefusedFile, s.To + "\n"); // First: whatever happens now, it is not tried again.
            var packages = Path.Combine(root, "packages");
            if (Directory.Exists(packages)) foreach (var p in Directory.GetFiles(packages, $"*-{s.To}-*.nupkg")) Try(() => File.Delete(p));
            var broken = Path.Combine(root, "broken");
            Try(() => { if (Directory.Exists(broken)) Directory.Delete(broken, true); });
            if (Directory.Exists(broken)) broken += Guid.NewGuid().ToString("N").Substring(0, 6);
            if (Directory.Exists(Current)) Patiently(() => Directory.Move(Current, broken));
            try { Patiently(() => Directory.Move(App, Current)); }
            catch (Exception) when (!Directory.Exists(Current)) { Directory.Move(broken, Current); throw; }
            foreach (var name in new[] { "VibeCast.exe", "Update.exe" })
                if (File.Exists(Path.Combine(Folder, name))) Try(() => File.Copy(Path.Combine(Folder, name), Path.Combine(root, name), true));
            if (s.Worked == 0) RestoreData(s.DataFolder);
            Try(() => Replace(Path.Combine(s.DataFolder, "went-back.txt"), $"{s.To}\n{s.From}"));
            Try(() => Directory.Delete(broken, true));
            Try(() => File.Delete(StateFile));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return e.Message; }
    }

    /// <summary>The settings from before the update. Also what is left to try when the old version doesn't open any more either.</summary>
    public bool RestoreData(string to)
    {
        if (!Directory.Exists(Data)) return false;
        foreach (var file in Directory.GetFiles(Data, "*", SearchOption.AllDirectories))
            Try(() =>
            {
                var at = Path.Combine(to, file.Substring(Data.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(at)!);
                File.Copy(file, at, true);
            });
        return true;
    }

    private static void Try(Action what)
    {
        try { what(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A virus scanner may look at a folder just then, and the processes of a page may take a moment to end.</summary>
    private static void Patiently(Action what)
    {
        for (var clock = Stopwatch.StartNew(); ; System.Threading.Thread.Sleep(200))
            try { what(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && clock.ElapsedMilliseconds < 20_000) { }
    }

    // ---- Whether files are what they should be ----

    /// <summary>What is wrong with the files of a version, or null. Compared with the list that it brings along since 0.1.327.</summary>
    public static string? Damage(string folder)
    {
        var list = Path.Combine(folder, "files.sha256");
        string? wrong = null;
        if (File.Exists(list))
            Parallel.ForEach(File.ReadAllLines(list).Where(l => l.Length > 65), new ParallelOptions { MaxDegreeOfParallelism = 4 }, (line, loop) =>
            {
                var (sum, name) = (line.Substring(0, 64), line.Substring(65));
                if (Is(Path.Combine(folder, name.Replace('/', '\\')), sum)) return;
                wrong = $"{name} is damaged or missing";
                loop.Stop();
            });
        else // Nothing to compare with. A file with only zeros is what a power cut leaves behind.
            wrong = Directory.GetFiles(folder, "*.dll", SearchOption.AllDirectories).Where(f => !IsProgram(f)).Select(f => $"{Path.GetFileName(f)} is damaged").FirstOrDefault();
        if (wrong is null && !IsProgram(Path.Combine(folder, "VibeCast.exe"))) wrong = "VibeCast.exe is damaged or missing";
        return wrong;
    }

    private static bool Is(string file, string sum)
    {
        try
        {
            using var sha = SHA256.Create();
            using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(sum, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsProgram(string file)
    {
        try
        {
            using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return f.ReadByte() == 'M' && f.ReadByte() == 'Z';
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A line about what was kept, or why not, and how a new version did.</summary>
    public static void Log(string dataFolder, string line)
    {
        try
        {
            var file = Path.Combine(dataFolder, "updates.log");
            if (File.Exists(file) && new FileInfo(file).Length > 200_000) File.Delete(file);
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateHardLinkW(string name, string existing, IntPtr security);
}
