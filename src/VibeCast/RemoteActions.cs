using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What a button of a Bluetooth remote can be set to do. The numbers are saved.</summary>
public enum ButtonAction { Nothing = 0, Home = 1, Plex = 2, YouTube = 3, Netflix = 4, Crunchyroll = 5, Twitch = 6, Apps = 7, PlayPause = 8, ScreenOff = 9, Sleep = 10, Exit = 11, Disney = 12, Hulu = 13, Max = 14, Prime = 15, AppleTv = 16, Party = 17, Instagram = 37,
    Up = 18, Down = 19, Left = 20, Right = 21, Ok = 22, Back = 23, Menu = 24, Play = 25, Pause = 26, Stop = 27, Next = 28, Previous = 29, Forward = 30, Rewind = 31, ChannelUp = 32, ChannelDown = 33, VolumeUp = 34, VolumeDown = 35, Mute = 36 }

/// <summary>Turns the buttons of a Bluetooth remote into what VibeCast does: moves, apps, volume and the screen.</summary>
public sealed class RemoteActions
{
    public static readonly List<(ButtonAction Do, string Name)> Choices =
    [
        (ButtonAction.YouTube, "Open YouTube"), (ButtonAction.Netflix, "Open Netflix"), (ButtonAction.Plex, "Open Plex"), (ButtonAction.Crunchyroll, "Open Crunchyroll"), (ButtonAction.Twitch, "Open Twitch"),
        (ButtonAction.Disney, "Open Disney+"), (ButtonAction.Hulu, "Open Hulu"), (ButtonAction.Max, "Open HBO Max"), (ButtonAction.Prime, "Open Prime Video"), (ButtonAction.AppleTv, "Open Apple TV"), (ButtonAction.Instagram, "Open Instagram"),
        (ButtonAction.Home, "VibeCast home"), (ButtonAction.Apps, "Open menu"), (ButtonAction.PlayPause, "Play or pause"), (ButtonAction.Party, "Party"),
        (ButtonAction.ScreenOff, "Turn off screen"), (ButtonAction.Sleep, "Put PC to sleep"), (ButtonAction.Exit, "Exit VibeCast"), (ButtonAction.Nothing, "Do nothing"),
    ];
    /// <summary>For the buttons of other remotes, which may lack even the simplest.</summary>
    public static readonly List<(ButtonAction Do, string Name)> AllChoices =
    [
        .. Choices.SkipLast(1),
        (ButtonAction.Back, "Back"), (ButtonAction.Menu, "Options for this title"), (ButtonAction.Ok, "OK"), (ButtonAction.Up, "Up"), (ButtonAction.Down, "Down"), (ButtonAction.Left, "Left"), (ButtonAction.Right, "Right"),
        (ButtonAction.Play, "Play"), (ButtonAction.Pause, "Pause"), (ButtonAction.Stop, "Stop"), (ButtonAction.Next, "Next"), (ButtonAction.Previous, "Previous"),
        (ButtonAction.Forward, "Fast forward"), (ButtonAction.Rewind, "Rewind"), (ButtonAction.ChannelUp, "Page up"), (ButtonAction.ChannelDown, "Page down"),
        (ButtonAction.VolumeUp, "Volume up"), (ButtonAction.VolumeDown, "Volume down"), (ButtonAction.Mute, "Mute"), Choices[^1],
    ];
    /// <summary>The button of a remote that does the same, if there is one.</summary>
    public static RemoteButton? Button(ButtonAction a) => a == ButtonAction.PlayPause ? RemoteButton.PlayPause : a >= ButtonAction.Up && Enum.TryParse<RemoteButton>(a.ToString(), out var b) ? b : null;
    public static ButtonAction? For(RemoteButton b) => Enum.TryParse<ButtonAction>(b.ToString(), out var a) ? a : null;
    /// <summary>It goes on while the button is held.</summary>
    public static bool Repeats(ButtonAction a) => a is ButtonAction.Up or ButtonAction.Down or ButtonAction.Left or ButtonAction.Right or ButtonAction.ChannelUp or ButtonAction.ChannelDown
        or ButtonAction.Forward or ButtonAction.Rewind or ButtonAction.VolumeUp or ButtonAction.VolumeDown;

    private const int HoldMs = 550, RepeatAfterMs = 400, LongestHoldMs = 20000, LongestLouderMs = 4000;

    private readonly MainWindow _window;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input);
    private RemoteButton? _held, _menu;
    private long _since;
    private bool _heldLong, _dark;
    private readonly Dictionary<RemoteButton, Action> _given = []; // The buttons that a page has for itself while they are held, and how it hears that they were let go.
    private readonly DispatcherTimer _lost = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(LongestHoldMs) };
    private long _gaveBack = -1000;

    /// <summary>Every press and release, for the page that shows them.</summary>
    public event Action<RemoteButton, bool>? Seen;
    /// <summary>The buttons only light up on the Remotes page, and do nothing else.</summary>
    public bool Trying { get; set; }

    public RemoteActions(MainWindow window, Remotes remotes)
    {
        _window = window;
        _timer.Tick += (_, _) => OnTimer();
        _lost.Tick += (_, _) => TakeBack(); // The remote may have gone without a word.
        remotes.Button += OnButton;
        remotes.Second += (b, down) => { if (!down) { if (_given.ContainsKey(b)) TakeBack(b); } else if (_given.Count > 0 && !_given.ContainsKey(b)) Give(b); };
    }

    /// <summary>The microphone button reports by way of the sound.</summary>
    public void Light(RemoteButton b, bool down) => Seen?.Invoke(b, down);

    /// <summary>A button of another remote, held as long as it is down.</summary>
    public void Press(RemoteButton b, bool down) => OnButton(b, down, false);

    /// <summary>One press of something that is assigned to this.</summary>
    /// <param name="code">The key of Windows it is on, if it is one.</param>
    /// <param name="told">Whoever calls this says when it was let go, with <see cref="MenuHold.Up"/>.</param>
    public void Act(ButtonAction action, int code = 0, bool told = false)
    {
        if (Wake()) return;
        Pointer.Hide();
        InHand.Take(Hand.Remote);
        if (action is ButtonAction.Menu or ButtonAction.Apps && (told || code != 0)) { _window.MenuHold.Down(() => _window.Dispatch(action == ButtonAction.Menu ? Nav.Menu : Nav.Escape), code); return; }
        if (action == ButtonAction.Home) { _window.PressHome(code, told: told); return; }
        if (Button(action) is not { } b) Do(action);
        else if (Volume(b) is { } key) Turn(b, key);
        else if (b == RemoteButton.Ok) _window.Dispatch(Nav.Select);
        else if (Map(b) is { } nav) _window.Dispatch(nav);
    }

    private void OnButton(RemoteButton b, bool down, bool windowsToo)
    {
        if (_window.OtherRemotes.Learning) { if (down) _window.OtherRemotes.Refuse(); return; }
        var trying = Trying; // Read first, because a press can end it.
        Seen?.Invoke(b, down);
        if (!down)
        {
            if (_given.ContainsKey(b)) { if (!_window.Remotes.IsDown(b)) TakeBack(b); return; }
            if (_menu == b) { _menu = null; _window.MenuHold.Up(); return; }
            if (_held != b) return;
            var tapped = b is (RemoteButton.Ok or RemoteButton.Back) && !_heldLong;
            Release();
            if (tapped && !trying) _window.Dispatch(b == RemoteButton.Ok ? Nav.Select : Nav.Back); // On the way up, because holding it means something else.
            return;
        }
        if (_given.ContainsKey(b)) return; // Held already, together with another one.
        Release();
        _menu = null;
        Pointer.Hide();
        InHand.Take(Hand.Remote, holds: true);
        if (_window.Saver.Wake()) { Light(); return; }
        if (_dark) { WakeScreen(); return; }
        if (_window.ScreenOff && !Scripted)
        {
            Program.LightScreen();
            if (b != RemoteButton.Home) return; // Nobody can see yet what it would do.
        }
        if (!trying && windowsToo && b == RemoteButton.Back && !_window.Aside && Give(b)) { _gaveBack = Environment.TickCount64; return; } // Windows tells of it too, but not when it is let go.
        if (trying || windowsToo || b == RemoteButton.Voice) return;
        SetThreadExecutionState(3); // Windows does not count these as input, and would turn the screen off.
        if (Volume(b) is { } key) { Turn(b, key); Hold(b, RepeatAfterMs); return; }
        var there = _window.Leads;
        if (Assigned(b) is { } action)
        {
            // Turning the screen off or the PC to sleep needs no window.
            if (action is not (ButtonAction.Nothing or ButtonAction.ScreenOff or ButtonAction.Sleep or ButtonAction.Exit)) _window.ComeForward(true);
            if (action == ButtonAction.Home) { _menu = b; _window.PressHome(told: true, there: there); return; }
            if (action == ButtonAction.Apps) { _menu = b; _window.MenuHold.Down(() => Do(action)); return; }
            Do(action);
            return;
        }
        if (!_window.ComeForward(b == RemoteButton.Home)) return; // A game or another program has the screen. Only Home and the app buttons bring it back.
        if (b == RemoteButton.Home) { _menu = b; _window.PressHome(told: true, there: there); return; }
        if (Give(b)) return;
        if (b == RemoteButton.Ok || b == RemoteButton.Back && (_window.MayReact || _window.MayGather)) { Hold(b, HoldMs); return; }
        if (Map(b) is not { } nav) return;
        if (nav == Nav.Menu) { _menu = b; _window.MenuHold.Down(() => _window.Dispatch(nav)); return; }
        _window.Dispatch(nav);
        if (nav is Nav.Up or Nav.Down or Nav.Left or Nav.Right or Nav.PageUp or Nav.PageDown or Nav.Forward or Nav.Rewind) Hold(b, RepeatAfterMs);
    }

    /// <summary>To the page in front, if it follows how long buttons are held. Never one that leads to a menu or home.</summary>
    private bool Give(RemoteButton b)
    {
        if ((b == RemoteButton.Ok ? Nav.Select : Map(b)) is not { } nav || nav == Nav.Menu) return false;
        if (_window.GiveHeld(nav) is not { } letGo) return false;
        _given[b] = letGo;
        _lost.Stop();
        _lost.Start();
        return true;
    }
    private void TakeBack(RemoteButton b)
    {
        if (!_given.Remove(b, out var letGo)) return;
        if (_given.Count == 0) _lost.Stop();
        letGo();
    }
    private void TakeBack() { foreach (var b in _given.Keys.ToList()) TakeBack(b); }
    /// <summary>Whether a page got the Back that Windows tells of now, from the remote itself.</summary>
    internal bool GaveBack => _given.ContainsKey(RemoteButton.Back) || Environment.TickCount64 - _gaveBack < 400;

    /// <summary>The direction that is held on a remote which says when it is let go. Down and right are more than 0. On any thread.</summary>
    internal System.Numerics.Vector2 Way => (RemoteButton)Volatile.Read(ref _way) switch { RemoteButton.Up => new(0, -1), RemoteButton.Down => new(0, 1), RemoteButton.Left => new(-1, 0), RemoteButton.Right => new(1, 0), _ => default };
    private int _way = -1;

    private void Hold(RemoteButton b, int ms)
    {
        Volatile.Write(ref _way, (int)b);
        (_held, _since, _heldLong) = (b, Environment.TickCount64, false);
        _timer.Interval = TimeSpan.FromMilliseconds(ms);
        _timer.Start();
    }
    private void Release() { _held = null; _timer.Stop(); Volatile.Write(ref _way, -1); }

    private void OnTimer()
    {
        if (_held is not { } b || Environment.TickCount64 - _since > (ForReceiver(b) ? LongestLouderMs : LongestHoldMs)) { Release(); return; } // The remote may have gone without a word.
        if (!_heldLong) _timer.Interval = TimeSpan.FromMilliseconds(ForReceiver(b) ? 130 : 90);
        _heldLong = true;
        if (b == RemoteButton.Ok) { _timer.Stop(); _window.Dispatch(Nav.Menu); }
        else if (b == RemoteButton.Back) { _timer.Stop(); _window.React(); }
        else if (Volume(b) is { } key) { if (b != RemoteButton.Mute || !ForReceiver(b)) Turn(b, key); }
        else if (Map(b) is { } nav) _window.Dispatch(nav);
    }

    private static Nav? Map(RemoteButton b) => b switch
    {
        RemoteButton.Up => Nav.Up, RemoteButton.Down => Nav.Down, RemoteButton.Left => Nav.Left, RemoteButton.Right => Nav.Right, RemoteButton.Back => Nav.Back, RemoteButton.Menu => Nav.Menu,
        RemoteButton.PlayPause => Nav.PlayPause, RemoteButton.Play => Nav.Play, RemoteButton.Pause => Nav.Pause, RemoteButton.Stop => Nav.Stop, RemoteButton.Next => Nav.Next,
        RemoteButton.Previous => Nav.Previous, RemoteButton.Forward => Nav.Forward, RemoteButton.Rewind => Nav.Rewind, RemoteButton.ChannelUp => Nav.PageUp, RemoteButton.ChannelDown => Nav.PageDown,
        _ => null,
    };

    private static byte? Volume(RemoteButton b) => b switch { RemoteButton.VolumeUp => 0xAF, RemoteButton.VolumeDown => 0xAE, RemoteButton.Mute => 0xAD, _ => null };

    private ButtonAction? Assigned(RemoteButton b) => b switch
    {
        RemoteButton.YouTube => _window.Settings.YouTubeButton, RemoteButton.Netflix => _window.Settings.NetflixButton,
        RemoteButton.Input => _window.Settings.InputButton, RemoteButton.Power => _window.Settings.PowerButton, _ => null,
    };

    private void Do(ButtonAction action)
    {
        switch (action)
        {
            case ButtonAction.Home: _window.HomeButton(); break;
            case ButtonAction.Plex: _window.OpenApp(null, null); break;
            case ButtonAction.YouTube or ButtonAction.Netflix or ButtonAction.Crunchyroll or ButtonAction.Twitch or ButtonAction.Disney or ButtonAction.Hulu or ButtonAction.Max or ButtonAction.Prime or ButtonAction.AppleTv or ButtonAction.Instagram:
                _window.OpenApp(WebApp.All.First(a => a.Id == action.ToString().ToLowerInvariant()), null); break;
            case ButtonAction.Apps: _window.Dispatch(Nav.Escape); break;
            case ButtonAction.Party: _window.Together.Press(); break;
            case ButtonAction.PlayPause: _window.Dispatch(Nav.PlayPause); break;
            case ButtonAction.ScreenOff: Darken(); break;
            case ButtonAction.Sleep:
                _window.PauseAll();
                if (!Scripted) SetSuspendState(false, false, false);
                break;
            case ButtonAction.Exit: _window.Close(); break;
        }
    }

    private async void Darken()
    {
        _window.PauseAll(); // A film that plays would keep the screen on.
        if (Scripted) return;
        await Task.Delay(700); // Letting go of the button would light it again.
        _dark = true;
        PostMessageW(new WindowInteropHelper(_window).Handle, 0x112, 0xF170, 2);
    }

    /// <summary>The screensaver is over, and Windows may have turned the screen off meanwhile.</summary>
    private void Light()
    {
        _dark = false;
        if (!Scripted) Program.LightScreen();
    }

    private void WakeScreen()
    {
        _dark = false;
        Program.LightScreen(); // Only real input lights a screen.
    }

    /// <summary>For a button of something else, such as a controller. True when it only lit the screen.</summary>
    public bool Wake()
    {
        if (_window.Saver.Wake()) { Light(); return true; }
        if (_dark) { WakeScreen(); return true; }
        if (_window.ScreenOff && !Scripted) { Program.LightScreen(); return true; }
        SetThreadExecutionState(3); // Windows does not count these as input either.
        return false;
    }

    private bool ForReceiver(RemoteButton b) => Volume(b) is not null && _window.Receivers.TakesVolume;

    /// <summary>The volume of the receiver, or else of VibeCast itself, or of Windows over the game of another program.</summary>
    private void Turn(RemoteButton b, byte key)
    {
        if (!ForReceiver(b) && _window.TurnsOwn) _window.OwnVolume.Press(b == RemoteButton.Mute ? 0 : b == RemoteButton.VolumeUp ? 1 : -1);
        else if (!ForReceiver(b)) Tap(key);
        else if (b == RemoteButton.Mute) _window.Receivers.ToggleMute();
        else _window.Receivers.Turn(b == RemoteButton.VolumeUp ? 1 : -1);
    }

    private static void Tap(byte key)
    {
        if (Scripted) return;
        keybd_event(key, 0, 1, 0);
        keybd_event(key, 0, 3, 0);
    }

    /// <summary>Scripted checks must not touch the volume, the screen or the power of the PC they run on.</summary>
#if DEBUG
    private static bool Scripted => Dev.Size is not null;
#else
    private static bool Scripted => false;
#endif

    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32")] private static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    [DllImport("user32")] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("powrprof")] private static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
}
