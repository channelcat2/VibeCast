using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using LibVLCSharp.Shared;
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

    protected override void OnWindowPositionChanged(Rect box)
    {
        base.OnWindowPositionChanged(box);
        if (Corner > 0) SetWindowRgn(Handle, CreateRoundRectRgn(0, 0, (int)box.Width + 1, (int)box.Height + 1, Corner * 2, Corner * 2), true);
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

/// <summary>
/// Controls drawn over the video. A separate window, because nothing in the main window can appear above native video.
/// It is hidden while a film plays, so Windows has only the video to compose.
/// </summary>
public sealed class OverlayWindow : Window
{
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Window _main;

    public OverlayWindow(Window owner, FrameworkElement content)
    {
        _main = owner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        Content = new Grid { LayoutTransform = _scale, Children = { content } };
        // Never take the keyboard away from the main window.
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80);
        };
    }

    /// <summary>Place and size in screen units. The scale matches the main window's.</summary>
    public void ShowAt(Point topLeft, double width, double height, double scale)
    {
        (_scale.ScaleX, _scale.ScaleY) = (scale, scale);
        (Left, Top, Width, Height) = (topLeft.X, topLeft.Y, width, height);
        Owner ??= _main; // Only allowed once the main window is on screen.
        if (IsVisible) return;
        if (Content is UIElement content)
        {
            content.BeginAnimation(OpacityProperty, null);
            content.Opacity = 0; // Its first picture is an empty one.
            Ui.Animate(content, OpacityProperty, 1, 220, 0, AppearAfter);
            AppearAfter = 0;
        }
        Show();
    }

    /// <summary>How long it waits, in milliseconds, before it fades in the next time it is shown.</summary>
    public int AppearAfter { get; set; }

    /// <summary>In front of the program's other windows, without taking the keyboard.</summary>
    public void Raise() => SetWindowPos(new WindowInteropHelper(this).Handle, 0, 0, 0, 0, 0, 0x13);

    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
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

    public static string KeyFor(Settings s) => string.Join('|', Options(s));

    private static string[] Options(Settings s)
    {
        var o = new List<string>
        {
            "--no-video-title-show", "--no-osd", "--no-snapshot-preview", "--no-sub-autodetect-file",
            "--vout=direct3d11",
            s.HardwareDecoding ? "--avcodec-hw=d3d11va" : "--avcodec-hw=none",
            $"--network-caching={s.BufferMs}", "--http-reconnect",
            "--aout=mmdevice",
            s.Passthrough ? "--spdif" : "--no-spdif",
            // 2 also allows Dolby Digital Plus, TrueHD and DTS-HD, which is where Atmos lives.
            $"--mmdevice-passthrough={(s.Passthrough ? 2 : 0)}",
        };
        if (s.AudioDevice is not null) o.Add($"--mmdevice-audio-device={s.AudioDevice}");
        return [.. o];
    }

    public VlcEngine(Settings s)
    {
        Key = KeyFor(s);
        LibVLCSharp.Shared.Core.Initialize();
        Lib = new LibVLC(LogFile is not null, Options(s));
        Lib.SetUserAgent("VibeCast", "VibeCast/0.1");
        if (LogFile is not null) Lib.Log += (_, e) => Log($"{e.Level} {e.Module}: {e.Message}");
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
