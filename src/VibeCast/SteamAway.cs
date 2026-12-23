using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>
/// Steam listens to the logo button of every controller, whatever is in front, and comes to the front itself. Nothing of Steam is changed against that.
/// For a few seconds after a press VibeCast lies above all other windows, so that Steam opens under it and nobody sees it, and asks Windows to let no
/// other program to the front. If Steam gets the keyboard all the same, VibeCast takes it back, and it closes the Big Picture mode that was opened by the
/// press. When somebody goes to another window in that time, it all ends at once.
/// </summary>
internal sealed class SteamAway
{
    private const int For = 5000; // Big Picture takes its time to open.
    private const int Tries = 12;
    private readonly DispatcherTimer _look;
    private readonly Action _back, _over;
    private volatile nint _window;
    private long _since;
    private int _taken;
    private bool _wasBig, _closed;

    /// <param name="back">Brings VibeCast to the front.</param>
    /// <param name="over">It has stopped watching.</param>
    public SteamAway(Action back, Action over)
    {
        (_back, _over) = (back, over);
        _look = new(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) };
        _look.Tick += (_, _) => Look();
    }

    /// <summary>A game of another program has the screen, or VibeCast's menu lies over it. That is above all others already, and the main window stays behind.</summary>
    public bool OverGame { get; set; }
    /// <summary>Whether that game is in front.</summary>
    public Func<bool> GameInFront { get; init; } = () => false;
    /// <summary>The game may have the front again. Steam is still watched for the rest of the time.</summary>
    public void Free() => LockSetForegroundWindow(2);

    public bool Watching => _look.IsEnabled;

    /// <summary>Right at the press, on whatever thread heard it, as Steam hears it at the same time. Only while VibeCast is in front.</summary>
    public void Hold()
    {
        LockSetForegroundWindow(1);
        Raise();
        _look.Dispatcher.BeginInvoke(DispatcherPriority.Send, Watch); // Which also ends it.
    }

    /// <summary>The main window, once there is one.</summary>
    public nint Window { set => _window = value; }

    /// <summary>Above all others, with the menus that belong to it. Does not wait for the window, which may be busy.</summary>
    private void Raise() { if (_window != 0 && !OverGame) SetWindowPos(_window, -1, 0, 0, 0, 0, 0x4013); }

    /// <summary>One window among others again. When another one is in front, it goes right behind that.</summary>
    private void Lower()
    {
        if (OverGame) return;
        var front = Front();
        GetWindowThreadProcessId(front, out var id);
        var under = front != 0 && id != Environment.ProcessId && !IsSteam(id) && (GetWindowLongW(front, -20) & 8) == 0;
        SetWindowPos(_window, under ? front : -2, 0, 0, 0, 0, 0x13);
    }

    private void Watch()
    {
        (_since, _taken, _closed) = (Environment.TickCount64, 0, false);
        if (!Watching) _wasBig = Big(Ids());
        _look.Start();
    }

    /// <summary>Something is chosen, which may well open another program. Not right after the press, when Steam is still on its way.</summary>
    public void Chosen() { if (Watching && Environment.TickCount64 - _since > 1500) Stop(); }

    public void Stop()
    {
        if (!Watching) return;
        _look.Stop();
        LockSetForegroundWindow(2);
        Lower();
        if (_taken > 0 || _closed)
        {
            GetWindowThreadProcessId(Front(), out var front);
            PluginManager.Log("controllers", $"Steam opened with the logo button. In front of VibeCast: {_taken} times, and now {(front == Environment.ProcessId ? "VibeCast is" : IsSteam(front) ? "Steam still is" : "something else is")}. Asked Big Picture to close: {(_closed ? "yes" : "no")}");
        }
        _over();
    }

    /// <summary>VibeCast is no longer in front. That is not the time to wait for the next look.</summary>
    public void Left() { if (Watching) Look(); }

    private void Look()
    {
        if (Environment.TickCount64 - _since > For) { Stop(); return; }
        GetWindowThreadProcessId(Front(), out var front);
        var steam = front != Environment.ProcessId && IsSteam(front);
        if (steam && _taken < Tries) { _taken++; Raise(); _back(); if (!OverGame) LockSetForegroundWindow(1); }
        else if (!steam && front != 0 && front != Environment.ProcessId && !(OverGame && GameInFront())) { Stop(); return; } // Somebody went elsewhere.
        if (!_wasBig && !_closed && Environment.TickCount64 - _since > 200 && Big(Ids()))
        {
            _closed = true;
#if DEBUG
            if (FirstDesktop.Unseen) return; // The Steam of this PC has nothing to do with a check.
#endif
            try { Process.Start(new ProcessStartInfo("steam://close/bigpicture") { UseShellExecute = true })?.Dispose(); } // Steam's own link for it.
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
    }

    /// <summary>The window in front.</summary>
    internal static nint Front()
    {
#if DEBUG
        if (FirstDesktop.Unseen) // Nothing is ever in front there, so the uppermost window has to do.
        {
            var top = GetTopWindow(0);
            while (top != 0 && !(IsWindowVisible(top) && GetWindowRect(top, out var r) && r.R - r.L > 300)) top = GetWindow(top, 2);
            return top;
        }
#endif
        return GetForegroundWindow();
    }

    private static readonly string[] Names = ["steam", "steamwebhelper"];

    private static bool IsSteam(int id)
    {
        try { using var p = Process.GetProcessById(id); return Names.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    private static HashSet<int> Ids()
    {
        var ids = new HashSet<int>();
        foreach (var name in Names) foreach (var p in Process.GetProcessesByName(name)) { ids.Add(p.Id); p.Dispose(); }
        return ids;
    }

    /// <summary>Whether a window of Steam fills a display. Its name is different in every language.</summary>
    private static bool Big(HashSet<int> ids)
    {
        if (ids.Count == 0) return false;
        var big = false;
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var id);
            if (!ids.Contains(id) || !IsWindowVisible(w) || IsIconic(w) || !GetWindowRect(w, out var r)) return true;
            var m = new Monitor { Size = Marshal.SizeOf<Monitor>() };
            // A maximized window is larger than the display by its frame, so only the exact size counts.
            big = GetMonitorInfoW(MonitorFromWindow(w, 2), ref m) && (r.L, r.T, r.R, r.B) == (m.All.L, m.All.T, m.All.R, m.All.B);
            return !big;
        }, 0);
        return big;
    }

#if DEBUG
    [DllImport("user32")] private static extern nint GetTopWindow(nint parent);
    [DllImport("user32")] private static extern nint GetWindow(nint window, int which);
#endif
    private struct Rect { public int L, T, R, B; }
    private struct Monitor { public int Size; public Rect All, Work; public int Flags; }
    private delegate bool Each(nint window, nint with);
    [DllImport("user32")] private static extern bool LockSetForegroundWindow(int code);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern int GetWindowLongW(nint window, int which);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32")] private static extern bool EnumWindows(Each each, nint with);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] private static extern bool IsIconic(nint window);
    [DllImport("user32")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint window, int otherwise);
    [DllImport("user32")] private static extern bool GetMonitorInfoW(nint monitor, ref Monitor info);
}
