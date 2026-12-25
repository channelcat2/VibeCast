using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using CecSharp;
using Microsoft.Win32;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The TV's own remote, over HDMI-CEC. Needs a Pulse-Eight USB-CEC adapter and its software, which brings cec.dll.
/// Without them this does nothing and costs nothing.
/// </summary>
public sealed class Cec
{
    /// <summary>Values of <see cref="Settings.CecInput"/>. 1 and up is the TV's HDMI input that shows this PC.</summary>
    public const int Off = -1, Automatic = 0;

    /// <summary>Longer than for other remotes: libCEC says after half a second that a button was let go when the TV doesn't.</summary>
    private const int MenuMs = 700;

    private readonly Action<Nav> _press;
    private readonly MenuHold _menu;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _repeat;
    private readonly HeldKey _held = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IDisposable? _connection;
    private Func<bool>? _alive;
    private int _turn, _input = Off, _connectedInput;
    private volatile string _status = "Off.";
    private Nav _last;
    private static nint _library;

    public string Status => _status;

    public Cec(Action<Nav> press, MenuHold menu)
    {
        (_press, _menu) = (press, menu);
        // TVs repeat a held button only two to four times a second, which is slow for moving through a library.
        _repeat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(90) };
        _repeat.Tick += (_, _) => { if (_held.IsHeld(Environment.TickCount64)) _press(_last); else _repeat.Stop(); };
    }

    /// <summary>Connects, or checks that the connection still works. Only the last of several quick calls counts.</summary>
    public void Refresh(int input, int delay = 0)
    {
        _input = input;
        var turn = Interlocked.Increment(ref _turn);
        _ = Task.Run(async () =>
        {
            await Task.Delay(delay);
            if (turn != _turn) return;
            await _gate.WaitAsync();
            try { if (turn == _turn) Update(); }
            catch (Exception e)
            {
                Debug.WriteLine(e);
                Disconnect();
                _status = "The adapter software did not start: " + e.Message;
            }
            finally { _gate.Release(); }
        });
    }

    /// <summary>Lets go of the adapter, so the next program can use it. Waits for a connection being made, within reason.</summary>
    public async Task Shutdown()
    {
        Interlocked.Increment(ref _turn);
        _repeat.Stop();
        await Task.Run(async () => { if (await _gate.WaitAsync(3000)) Disconnect(); }).WaitAsync(TimeSpan.FromSeconds(5)).ContinueWith(_ => { });
    }

    private void Update()
    {
        if (_connection is not null && _input == _connectedInput && _alive!()) return;
        Disconnect();
        if (_input == Off) { _status = "Off."; return; }
        if (_library == 0 && (_library = LoadLibrary()) == 0) return;
        Connect();
    }

    private void Disconnect()
    {
        _connection?.Dispose();
        (_connection, _alive) = (null, null);
    }

    /// <summary>Finds cec.dll beside VibeCast or where the adapter's installer put it.</summary>
    private nint LoadLibrary()
    {
        var folders = new List<string> { AppContext.BaseDirectory };
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = root.OpenSubKey(@"Software\Pulse-Eight\USB-CEC Adapter software");
            if (key?.GetValue("") is string { Length: > 0 } folder) folders.Add(folder);
        }
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Pulse-Eight", "USB-CEC Adapter"));
        _status = "Needs a Pulse-Eight USB-CEC adapter and its software. Graphics cards do not pass the TV's remote on.";
        foreach (var file in folders.Select(f => Path.Combine(f, "cec.dll")).Where(File.Exists))
        {
            // Other major versions lay out their data differently, and would crash instead of failing.
            if (FileVersionInfo.GetVersionInfo(file).FileMajorPart is not (0 or 8)) _status = "The adapter software is too old or too new. VibeCast needs libCEC 8.";
            else if (NativeLibrary.TryLoad(file, out var handle)) return handle;
            else _status = "The adapter software could not be loaded. Install the x64 version of libCEC 8.";
        }
        return 0;
    }

    // Kept apart so the CEC assembly is not even loaded on a PC without an adapter.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Connect()
    {
        if (!_resolving)
        {
            NativeLibrary.SetDllImportResolver(typeof(LibCecSharp).Assembly, (name, _, _) => name == "cec" ? _library : 0);
            _resolving = true;
        }
        var config = new LibCECConfiguration
        {
            DeviceName = "VibeCast",
            ClientVersion = LibCECConfiguration.CurrentVersion,
            ActivateSource = true, // The TV only sends its buttons to the input it is showing.
            PowerOffDevices = new CecLogicalAddresses(),
            ComboKey = CecUserControlCode.Unknown, ComboKeyTimeoutMs = 0, // Otherwise Stop waits a second.
        };
        config.DeviceTypes.Types[0] = CecDeviceType.RecordingDevice; // What Kodi uses. TVs pass on the most buttons to it.
        // The binding's default means HDMI 1, and libCEC only looks for the real input when the address is not a valid one.
        config.PhysicalAddress = _input > 0 ? (ushort)(_input << 12) : (ushort)0xFFFF;
        var lib = new LibCecSharp(new Listener(this), config);
        var ok = false;
        try
        {
            var found = lib.FindAdapters("");
            if (found.Length == 0) { _status = "No USB-CEC adapter found. It connects automatically when you plug one in."; return; }
            ok = lib.Open(found[0].ComPort, 10000);
            if (!ok) { _status = "The adapter isn't responding. Close other programs that use it, such as CEC-Tray or Kodi."; return; }
            (_connection, _alive, _connectedInput) = (lib, lib.PingAdapter, _input);
            _status = "Connected. If buttons do nothing, turn on HDMI-CEC in the TV's own settings.";
        }
        finally { if (!ok) lib.Dispose(); }
    }
    private static bool _resolving;

    private sealed class Listener(Cec cec) : CecCallbackMethods
    {
        public override int ReceiveKeypress(CecKeypress key)
        {
            cec.OnKey((int)key.Keycode, key.Duration > 0);
            return 1;
        }

        // Some TVs send their playback buttons as commands to a player instead of as buttons.
        public override int ReceiveCommand(CecCommand command)
        {
            if (command.Parameters.Size > 0) cec.OnCommand((int)command.Opcode, command.Parameters.Data[0]);
            return 1;
        }
    }

    /// <summary>A button went down, or up. Called on libCEC's own thread.</summary>
    internal void OnKey(int code, bool released) => _ui.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (released)
        {
            _held.Release(code);
            if (Map(code) is Nav.Select or Nav.Escape) _menu.Up();
            return;
        }
        if (Map(code) is not { } nav) return;
        _repeat.Stop();
        var first = _held.Press(code, Environment.TickCount64);
        _last = nav;
        // OK held has the options of a title, and Menu held the emojis.
        if (nav is Nav.Select or Nav.Escape)
        {
            // A TV that sent it only once may just not have said that it was let go.
            if (first) _menu.Down(() => Press(nav), sure: () => _held.Repeats, ms: MenuMs, held: nav == Nav.Select ? () => { Press(Nav.Menu); return true; } : null);
            return;
        }
        var moves = nav is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
        if (first || moves || nav is Nav.PageUp or Nav.PageDown or Nav.Forward or Nav.Rewind) Press(nav);
        if (moves && _held.IsHeld(Environment.TickCount64)) _repeat.Start();
    });

    internal void OnCommand(int opcode, int operand)
    {
        Nav? nav = (opcode, operand) switch
        {
            (0x41, 0x24) => Nav.Play, (0x41, 0x25) => Nav.Pause,
            (0x42, 1) => Nav.Forward, (0x42, 2) => Nav.Rewind, (0x42, 3) => Nav.Stop,
            _ => null,
        };
        if (nav is { } n) _ui.BeginInvoke(DispatcherPriority.Input, () => Press(n));
    }

    private void Press(Nav nav)
    {
        SetThreadExecutionState(3); // Windows does not count these as input, and would turn the screen off.
        _press(nav);
    }

    /// <summary>CEC button codes, from the HDMI specification. Volume and power stay with the TV.</summary>
    private static Nav? Map(int code) => code switch
    {
        0x00 or 0x2B => Nav.Select,
        0x01 => Nav.Up, 0x02 => Nav.Down, 0x03 => Nav.Left, 0x04 => Nav.Right,
        0x0D or 0x91 => Nav.Back, // 0x91 is Return on Samsung remotes.
        0x09 or 0x0A or 0x0B or 0x10 or 0x11 or 0x51 or 0x71 => Nav.Escape, // Menu, setup, contents, top and disc menus, subtitles, blue.
        0x30 or 0x37 => Nav.PageUp, 0x31 or 0x38 => Nav.PageDown,
        0x44 or 0x60 => Nav.Play, 0x46 => Nav.Pause, 0x61 => Nav.PlayPause, 0x45 or 0x64 => Nav.Stop,
        0x48 => Nav.Rewind, 0x49 => Nav.Forward, 0x4B => Nav.Next, 0x4C => Nav.Previous,
        _ => null,
    };

    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
}
