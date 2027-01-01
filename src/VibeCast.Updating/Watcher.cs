using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace VibeCast.Updating;

/// <summary>
/// Opens VibeCast after an update and sees to it that it opens. When it ends before its window is there, or shortly after, or hangs, it is opened once more,
/// then without its plugins, and when that does not help, the version that worked last comes back. It works through that in one go, on a thread of its
/// own, and the window only shows how far it is.
/// </summary>
internal sealed class Watcher
{
    /// <summary>Slow PCs take half a minute after an update, when everything is looked at by a virus scanner. This is far beyond that.</summary>
    private static readonly int HangsMs = Given("VIBECAST_HANGS", 180_000);
    private const int SlowMs = 40_000, StaysMs = 10_000;
    /// <summary>What a VibeCast ends with that was only asked whether it gets as far as its own code.</summary>
    private const int Reached = 73;

    private readonly int _process;
    private readonly string _root, _version, _plugins, _data, _for;
    private readonly bool _front;
    private readonly LastGood _last;
    private readonly EventWaitHandle _shown, _watching;
    private volatile bool _shows, _done, _stuck, _ending;
    private volatile string _text, _head;
    private double _goal = 0.2, _speed = 2;

    public Watcher(string id, int process, string root, string version, string plugins, string data, string what, bool front)
    {
        (Id, _process, _root, _version, _plugins, _data, _for, _front) = (id, process, root, version, plugins, data, what, front);
        _last = new LastGood(root);
        _shown = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Shown." + id);
        // While this is there, VibeCast leaves it to this program to say that something went wrong.
        _watching = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Watching." + id);
        _shows = what == "update";
        _text = "Closing VibeCast";
        _head = version != "" ? "Updating VibeCast" : plugins != "" ? $"Updating {plugins}" : "VibeCast";
    }

    public string Id { get; }
    public bool Shows => _shows;
    public bool Done => _done;
    public bool Stuck => _stuck;
    public string Text => _text;
    public string Head => _head;
    public (double Goal, double Speed) Stage => (_goal, _speed);
    /// <summary>Windows shuts down. Then programs end before they have a window, and that is nobody's fault.</summary>
    public bool Ending { get => _ending || GetSystemMetrics(0x2000) != 0; set => _ending = value; }

    private static int Given(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), out var ms) ? ms : otherwise;
    private string Program => Path.Combine(_last.Current, "VibeCast.exe");
    private void Log(string line) => LastGood.Log(_data, line);

    public void Run()
    {
        try
        {
            // Two of them must not go back at the same time. The one that came first is done soon.
            using var turn = new Mutex(false, Names.Of("VibeCast.Watcher"));
            var mine = false;
            if (_for != "watch") try { mine = turn.WaitOne(HangsMs); } catch (AbandonedMutexException) { mine = true; }
            try { Work(); }
            finally { if (mine) turn.ReleaseMutex(); }
        }
        catch (Exception e) { Log($"Watching stopped: {e}"); }
        finally { _watching.Dispose(); if (!_stuck) { _shows = false; _done = true; } }
    }

    private void Work()
    {
        if (_for == "watch") { Try(OpenProcess(0x101001, false, _process)); return; }
        WaitFor(_process, Timeout.Infinite);
        if (_version != "")
        {
            (_goal, _speed, _text) = (0.75, 0.6, $"Installing version {_version}{(_plugins == "" ? "" : " and " + _plugins)}");
            Install();
            if (LastGood.VersionIn(_last.Current) != _version) Log($"Version {_version} was not installed.");
            else if ((LastGood.Damage(_last.Current) ?? (_for == "exit" && !Reaches() ? "it does not start" : null)) is { } wrong)
            {
                Log($"Version {_version} can't be used: {wrong}.");
                if (!Back() && _for != "exit") { Give(); return; }
            }
        }
        if (_for == "exit") return;
        (_goal, _speed, _text) = (0.97, 1, "Starting VibeCast");
        Try(Start(""));
    }

    /// <summary>The updater was started before VibeCast closed, and ends when it is done.</summary>
    private void Install()
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 600_000; Thread.Sleep(100))
            if (!Names.From(_root, "Update").Any() && (LastGood.VersionIn(_last.Current) == _version || clock.ElapsedMilliseconds > 3000)) return;
    }

    /// <summary>Whether it gets as far as its own first line, without opening anything. For an update that goes in while nobody waits.</summary>
    private bool Reaches()
    {
        var p = Open("--reaches");
        if (p == IntPtr.Zero) return false;
        try
        {
            if (WaitForSingleObject(p, 60_000) == 0) return CodeOf(p) == Reached;
            TerminateProcess(p, 1);
            return true; // Slow is not broken.
        }
        finally { CloseHandle(p); }
    }

    private enum Went { Well, Away, Crashed, Hung }

    /// <summary>Until VibeCast is open, or nothing is left to try.</summary>
    private void Try(IntPtr process)
    {
        var (plain, without, blamed, back, restored) = (1, 0, 0, false, false);
        while (true)
        {
            // One that is gone already may also have found VibeCast open and brought that to the front.
            var went = process != IntPtr.Zero ? Look(process) : _for == "watch" && !_shows && Others().Any() ? Went.Away : Went.Crashed;
            if (process != IntPtr.Zero) CloseHandle(process);
            if (went == Went.Well) { if (!back) _last.Opened(); return; }
            if (went == Went.Away) return;
            Thread.Sleep(Ending ? 0 : 1500);
            if (Ending) { Log("Windows shuts down, so nothing is concluded."); return; }
            Log($"Version {LastGood.VersionIn(_last.Current)} {(went == Went.Hung ? "hung" : "ended")} before it was open{(without > 0 ? ", without plugins" : "")}.");
            (_text, _shows) = ("Opening VibeCast again", true);
            (_goal, _speed) = (0.97, 0.5);
            var arguments = "";
            if (blamed < 4 && Plugins("\"starting\"\\s*:\\s*\"")) blamed++; // It ended while that one started, and turns it off itself the next time.
            else if (went == Went.Crashed && plain < 2 && without == 0) plain++;
            else if (without < 2 && Plugins("\"enabled\"\\s*:\\s*true"))
            {
                without = went == Went.Hung ? 2 : without + 1; // Nobody should have to wait that long too often.
                arguments = $"--without-plugins {without} ";
            }
            else if (!back && Back()) (back, plain, without, blamed) = (true, 1, 0, 0);
            else if (back && !restored && _last.RestoreData(_data)) { (restored, plain, without) = (true, 1, 0); Log("The settings from before the update are back too."); }
            else { Give(); return; }
            process = Start(arguments);
        }
    }

    /// <summary>The version that worked last takes its place again.</summary>
    private bool Back()
    {
        if (_last.Kept() is not { } kept || kept.To != LastGood.VersionIn(_last.Current)) { Log("There is no earlier version to go back to."); return false; }
        // It was opened while this was at work. That one has somebody who watches it too.
        if (Others().Any()) { Log("VibeCast is open, so nothing is changed."); return false; }
        if (_for != "exit") (_head, _text, _shows) = ($"Going back to version {kept.From}", $"Version {kept.To} doesn't open on this PC. Your settings are kept.", true);
        (_goal, _speed) = (0.75, 0.6);
        var clock = Stopwatch.StartNew();
        if (_last.GoBack() is { } why) { Log($"Going back to version {kept.From} failed: {why}."); return false; }
        Log($"Version {kept.From} is back instead of {kept.To}, after {clock.ElapsedMilliseconds} ms.");
        (_goal, _speed) = (0.97, 1);
        return true;
    }

    private void Give()
    {
        Log("Nothing is left to try.");
        (_head, _text, _stuck, _shows) = ("VibeCast couldn't open", "Your settings are kept. Press OK to close this, then restart the PC or install VibeCast again.", true, true);
    }

    private System.Collections.Generic.IEnumerable<Process> Others() => Names.From(_last.Current, "VibeCast");

    /// <summary>Those that may get the keyboard from the update screen.</summary>
    public System.Collections.Generic.IEnumerable<Process> Opened => Names.From(_last.Current, "VibeCast", unknown: !Names.Apart);

    private IntPtr Start(string arguments)
    {
        _shown.Reset();
        return Open($"{arguments}--updated {Id}");
    }

    private IntPtr Open(string arguments)
    {
        try
        {
            var start = new ProcessStartInfo(Program, arguments) { UseShellExecute = false, WorkingDirectory = _last.Current };
            start.EnvironmentVariables["DOTNET_DISABLE_GUI_ERRORS"] = "1"; // When .NET can't load, it would show a box, and only end once somebody pressed OK. VibeCast takes this away again, see Watching.
            using var p = Process.Start(start);
            if (_front) AllowSetForegroundWindow(p.Id);
            return OpenProcess(0x101001, false, p.Id);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { Log($"VibeCast could not be started: {e.Message}"); return IntPtr.Zero; }
    }

    private Went Look(IntPtr process)
    {
        var (since, before, lasted) = (Awake(), Awake(), 0L);
        while (!_shown.WaitOne(0))
        {
            var ended = WaitForSingleObject(process, 50) == 0;
            if (ended && !_shown.WaitOne(0))
            {
                // One that finds VibeCast open already brings that to the front and ends.
                return CodeOf(process) == 0 && Others().Any() ? Went.Away : Went.Crashed;
            }
            // Time in which the PC slept, or in which nobody is signed in to see a window, does not count.
            var now = Awake();
            if (Active()) lasted += now - before;
            before = now;
            if (lasted > SlowMs && _shows && _text == "Starting VibeCast") _text = "Starting VibeCast. This takes longer than usual.";
            if (lasted < HangsMs) continue;
            TerminateProcess(process, 1);
            WaitForSingleObject(process, 10_000);
            return Went.Hung;
        }
        _shows = false;
        // A normal end is fine at any time. This is for what goes wrong right after.
        for (since = Awake(); Awake() - since < StaysMs;)
            if (WaitForSingleObject(process, 100) == 0) return CodeOf(process) == 0 ? Went.Well : Went.Crashed;
        return Went.Well;
    }

    private bool Plugins(string has)
    {
        try { return Regex.IsMatch(File.ReadAllText(Path.Combine(_data, "plugins", "plugins.json")), has); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void WaitFor(int process, int ms)
    {
        var p = OpenProcess(0x100000, false, process);
        if (p == IntPtr.Zero) return; // Closed already.
        WaitForSingleObject(p, unchecked((uint)ms));
        CloseHandle(p);
    }

    private static int CodeOf(IntPtr process) => GetExitCodeProcess(process, out var code) ? code : -1;

    /// <summary>Milliseconds since the PC started, without those in which it slept.</summary>
    private static long Awake() => QueryUnbiasedInterruptTime(out var t) ? (long)(t / 10_000) : Environment.TickCount;

    private static bool Active()
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, 8, out var state, out _)) return true;
        try { return Marshal.ReadInt32(state) == 0; }
        finally { WTSFreeMemory(state); }
    }

    [DllImport("kernel32")] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32")] private static extern bool GetExitCodeProcess(IntPtr process, out int code);
    [DllImport("kernel32")] private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32")] private static extern bool QueryUnbiasedInterruptTime(out ulong time);
    [DllImport("user32")] private static extern int GetSystemMetrics(int what);
    [DllImport("user32")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("wtsapi32")] private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int what, out IntPtr value, out int size);
    [DllImport("wtsapi32")] private static extern void WTSFreeMemory(IntPtr memory);
}
