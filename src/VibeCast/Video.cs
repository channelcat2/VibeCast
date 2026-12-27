using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using LibVLCSharp.Shared;
using VibeCast.Core;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace VibeCast;

/// <summary>A plain black native window that VLC draws into directly, so video never passes through the interface's renderer.</summary>
public sealed partial class VideoHost : HwndHost
{
    private delegate nint NativeProc(nint hwnd, uint msg, nint w, nint l);
    private static readonly NativeProc Proc = DefWindowProcW;
    private static bool _registered;
    private nint _lastMouse;

    public event Action? MouseMoved;
    public event Action? Clicked;
    public event Action? DoubleClicked;
    /// <summary>Carries the place, in units of the main window.</summary>
    public event Action<Point>? RightClicked;

    public VideoHost() => Pointer.Changed += Repoint;

    private bool _pointer = true;
    /// <summary>Whether the mouse pointer shows over the video.</summary>
    public bool PointerVisible
    {
        get => _pointer;
        set
        {
            if (_pointer == value) return;
            _pointer = value;
            Repoint();
        }
    }

    private void Repoint() { if (GetCursorPos(out var p) && WindowFromPoint(p) == Handle) SetPointer(); }

    /// <summary>Rounds the corners, in screen pixels. 0 for a plain rectangle.</summary>
    public int Corner
    {
        get => _corner;
        set
        {
            if (_corner == value) return;
            _corner = value;
            if (value == 0) SetWindowRgn(Handle, 0, true);
        }
    }
    private int _corner;

    /// <summary>A part of a video with round corners that is left out, so that the page shows through, in screen pixels from its own corner.</summary>
    public Rect Gap { get => _gap; set { _gap = value; Shape(); } }
    private Rect _gap = Rect.Empty, _box = Rect.Empty;

    private void Shape()
    {
        if (Corner == 0 || _box.IsEmpty) return;
        var all = CreateRoundRectRgn(0, 0, (int)_box.Width + 1, (int)_box.Height + 1, Corner * 2, Corner * 2);
        if (!Gap.IsEmpty)
        {
            var round = (int)Gap.Height;
            var gap = CreateRoundRectRgn((int)Math.Round(Gap.Left), (int)Math.Round(Gap.Top), (int)Math.Round(Gap.Right) + 1, (int)Math.Round(Gap.Bottom) + 1, round, round);
            CombineRgn(all, all, gap, 4); // The first without the second.
            DeleteObject(gap);
        }
        SetWindowRgn(Handle, all, true); // Windows owns it from here on.
    }

    protected override void OnWindowPositionChanged(Rect box)
    {
        base.OnWindowPositionChanged(box);
        _box = box;
        Shape();
    }

    private void SetPointer() => SetCursor(_pointer && !Pointer.Hidden ? LoadCursorW(0, 32512) : 0);

    protected override unsafe HandleRef BuildWindowCore(HandleRef parent)
    {
        const string name = "VibeCastVideo";
        var instance = GetModuleHandleW(null);
        if (!_registered)
        {
            fixed (char* n = name)
            {
                var wc = new WndClass { Style = 8, Proc = Marshal.GetFunctionPointerForDelegate(Proc), Instance = instance, Background = GetStockObject(4), Name = (nint)n };
                _registered = RegisterClassW(&wc) != 0;
            }
        }
        var hwnd = CreateWindowExW(0, name, "", 0x40000000 | 0x02000000, 0, 0, 1, 1, parent.Handle, 0, instance, 0);
        return new HandleRef(this, hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

    protected override nint WndProc(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        // Windows repeats "mouse moved" at the same spot whenever something above changes.
        if (msg == 0x200 && l != _lastMouse)
        {
            var first = _lastMouse == 0;
            _lastMouse = l;
            if (Pointer.Moved() && !first) MouseMoved?.Invoke(); // The film itself may have moved.
        }
        else if (msg is 0x201 or 0x204) Pointer.Show();
        else if (msg == 0x202) Clicked?.Invoke();
        else if (msg == 0x205)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            RightClicked?.Invoke(new Point((short)(l & 0xFFFF) / dpi.DpiScaleX, (short)((l >> 16) & 0xFFFF) / dpi.DpiScaleY));
        }
        else if (msg == 0x203) DoubleClicked?.Invoke();
        else if (msg == 0x20)
        {
            SetPointer();
            handled = true;
            return 1;
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClass { public uint Style; public nint Proc; public int Extra, WndExtra; public nint Instance, Icon, Cursor, Background, Menu, Name; }
    private struct Pixel { public int X, Y; }
    [DllImport("gdi32")] private static extern nint CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32")] private static extern int CombineRgn(nint into, nint a, nint b, int how);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint what);
    [DllImport("user32")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("user32")] private static extern bool GetCursorPos(out Pixel p);
    [DllImport("user32")] private static extern nint WindowFromPoint(Pixel p);
    [DllImport("user32")] private static extern nint SetCursor(nint cursor);
    [DllImport("user32")] private static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] private static extern unsafe ushort RegisterClassW(WndClass* wc);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("gdi32")] private static extern nint GetStockObject(int i);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}

/// <summary>One VLC instance, built for one set of options. VLC reads these once, so changing them means a new engine.</summary>
public sealed partial class VlcEngine : IDisposable
{
    private static readonly string? LogFile = Environment.GetEnvironmentVariable("VIBECAST_LOG");
    private static readonly Lock LogLock = new();

    public LibVLC Lib { get; }
    public MediaPlayer Player { get; }
    /// <summary>A second player for the small silent previews, so they never disturb the settings of the real one.</summary>
    public MediaPlayer Small => _small ??= new MediaPlayer(Lib) { EnableKeyInput = false, EnableMouseInput = false };
    private MediaPlayer? _small;
    public string Key { get; }
    /// <summary>What became of the sound of the film that plays now or played last.</summary>
    public SoundNotes Sound { get; } = new();

    public static string KeyFor(Settings s) => string.Join('|', Options(s));

    private static string[] Options(Settings s)
    {
        var o = new List<string>
        {
            "--no-video-title-show", "--no-osd", "--no-snapshot-preview", "--no-sub-autodetect-file",
            "--vout=direct3d11", FilmSubtitles.Option, FilmSubtitles.PlaceOption,
            s.HardwareDecoding ? "--avcodec-hw=d3d11va" : "--avcodec-hw=none",
            $"--network-caching={s.BufferMs}", "--http-reconnect",
            "--aout=mmdevice",
            s.Passthrough ? "--spdif" : "--no-spdif",
            // 2 also allows Dolby Digital Plus, TrueHD and DTS-HD, which is where Atmos lives.
            $"--mmdevice-passthrough={(s.Passthrough ? 2 : 0)}",
        };
#if DEBUG
        if (Environment.GetEnvironmentVariable("VIBECAST_SILENT") == "1") o.Add("--aout=adummy"); // For checks with films that have sound, while somebody is here.
#endif
        if (s.AudioDevice is not null) o.Add($"--mmdevice-audio-device={s.AudioDevice}");
        return [.. o];
    }

    public VlcEngine(Settings s)
    {
        Key = KeyFor(s);
        LibVLCSharp.Shared.Core.Initialize();
        Lib = new LibVLC(LogFile is not null, Options(s));
        Lib.SetUserAgent("VibeCast", "VibeCast/0.1");
        // Some hundred lines when a film opens, and next to none while it plays.
        Lib.Log += (_, e) =>
        {
            Sound.Hear(e.Module, e.Level is LibVLCSharp.Shared.LogLevel.Error or LibVLCSharp.Shared.LogLevel.Warning, e.Message);
            if (LogFile is not null) Log($"{e.Level} {e.Module}: {e.Message}");
        };
        Player = new MediaPlayer(Lib) { EnableKeyInput = false, EnableMouseInput = false };
    }

    public static void Log(string line)
    {
        if (LogFile is null) return;
        lock (LogLock) File.AppendAllText(LogFile, $"{DateTime.Now:HH:mm:ss.fff} {Token().Replace(line, "X-Plex-Token=***")}\n");
    }

    [GeneratedRegex(@"X-Plex-Token=[^&\s""']*")] private static partial Regex Token();

    public void Dispose()
    {
        _small?.Stop();
        _small?.Dispose();
        Player.Stop();
        Player.Dispose();
        Lib.Dispose();
    }
}
