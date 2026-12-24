using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>
/// Writes down in input.log where key presses go: whether VibeCast is in front, which part of it has the keyboard, how many keys arrived and
/// what took them. Never which keys, nor what was typed. A line is only added when something is different, so that a keyboard that seemed
/// dead can be explained afterwards.
/// </summary>
internal sealed class InputLog
{
    private const int Every = 2000, Stood = 1500, Late = 100;
    private readonly Func<string> _state;
    private readonly Func<nint> _window;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<string, int> _taken = [];
    private string _lastState = "", _lastBy = "";
    private int _keys, _untold;
    private long _waited;
    private uint _heard;
    private bool _missed;
    private long _tick = Environment.TickCount64;

    private static string LogFile => Path.Combine(Settings.Folder, "input.log");

    /// <param name="state">What is on the screen now.</param>
    public InputLog(Func<nint> window, Func<string> state)
    {
        (_window, _state) = (window, state);
        // Also hears of keys that go to a window inside this one, before anything can take them. Those a browser has never pass here.
        ComponentDispatcher.ThreadFilterMessage += (ref MSG m, ref bool _) =>
        {
            if (m.message is 0x100 or 0x104) _keys++;
            if (m.message is 0x100 or 0x104 or 0xFF or 0x319) Waited(unchecked(Environment.TickCount - m.time));
            if (m.message is >= 0x100 and <= 0x109 or >= 0x200 and <= 0x20E or 0xFF or 0x312 or 0x319) (_heard, _missed) = ((uint)Environment.TickCount, false);
        };
        _timer = new(TimeSpan.FromMilliseconds(Every), DispatcherPriority.Input, (_, _) => Look(), Dispatcher.CurrentDispatcher);
    }

    /// <summary>How many were taken so far.</summary>
    public int Count { get; private set; }

    /// <summary>A key, or a button that stands for one, was taken.</summary>
    public void Took(string by)
    {
        Count++;
        _taken[by] = _taken.GetValueOrDefault(by) + 1;
        _heard = (uint)Environment.TickCount;
    }

    /// <summary>A press reached VibeCast, and it only got to it so many milliseconds later.</summary>
    public void Waited(long ms) => _waited = Math.Max(_waited, ms);

    /// <summary>Something that matters for the keyboard happened, such as another page coming to the front.</summary>
    public void Say(string what) => Write(what + ". " + State());

    private string State()
    {
        var front = GetForegroundWindow();
        GetWindowThreadProcessId(front, out var id);
        var focus = GetFocus();
        var name = new char[80];
        var kind = focus == 0 ? "nothing" : focus == _window() ? "VibeCast"
            : new string(name, 0, GetClassNameW(focus, name, 80)) is var c && c.StartsWith("Chrome") ? $"a web page{(IsWindowVisible(focus) ? "" : ", HIDDEN")}" : c;
        return $"In front: {(id == Environment.ProcessId ? "VibeCast" : "something else")}, keyboard: {kind}, {_state()}";
    }

    private void Look()
    {
        var late = Environment.TickCount64 - _tick - Every;
        _tick = Environment.TickCount64;
        if (late > Stood) Write($"VibeCast stood still for {late / 1000.0:0.0} s");
        var state = State();
        // The person did something while VibeCast was in front, and it heard nothing of it. Said once, until something arrives again.
        var info = new LastInput { Size = 8 };
        if (!_missed && _heard != 0 && state.StartsWith("In front: VibeCast") && !state.Contains("web=") && GetLastInputInfo(ref info) && (int)(info.Time - _heard) > 1000 && (uint)Environment.TickCount - info.Time > 300)
        {
            _missed = true;
            Write("NOTHING ARRIVED of what was pressed or moved. " + state);
        }
        var by = string.Join(", ", _taken.Keys.Order());
        var any = _keys > 0 || _taken.Count > 0;
        var held = _waited >= Late;
        // The same again is not worth a line of its own. How many those were stands in the next one.
        if (state == _lastState && (!any || by == _lastBy) && !held) { _untold += _taken.Values.Sum(); Clear(); return; }
        _lastState = state;
        if (any) _lastBy = by;
        Write((any ? $"{_keys} keys arrived, taken by: {(by == "" ? "NOTHING" : string.Join(", ", _taken.Select(t => $"{t.Key} {t.Value}")))}. " : "")
            + (_untold > 0 ? $"{_untold} more since the line before. " : "") + (held ? $"A PRESS WAITED {_waited} ms. " : "") + state);
        _untold = 0;
        Clear();
    }

    private void Clear() { (_keys, _waited) = (0, 0); _taken.Clear(); }

    private static readonly Lock Writing = new();
    /// <summary>A line that has nothing to do with keys. From any thread.</summary>
    public static void Note(string line) => Write(line);
    private static void Write(string line)
    {
        try
        {
            using var alone = Writing.EnterScope();
            Directory.CreateDirectory(Settings.Folder);
            if (new FileInfo(LogFile) is { Exists: true, Length: > 1 << 19 }) File.Move(LogFile, LogFile + ".old", true);
            File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e); }
    }

    private struct LastInput { public uint Size, Time; }
    [DllImport("user32")] private static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("user32")] private static extern nint GetFocus();
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint h, [Out] char[] name, int max);
}
