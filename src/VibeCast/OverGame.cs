using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>
/// VibeCast's menu over a game of another program, such as one from Steam. The game stays where it is and can be seen beside the menu, while VibeCast's
/// own window lies behind it all along. Only a <see cref="Veil"/> and the menu come up over it. The veil has the keyboard meanwhile, so the game
/// knows that nobody is playing, and gets it back once the menu is gone and no button is held any more.
/// </summary>
internal sealed class OverGame(MainWindow window, Func<bool> may)
{
    private const double Shade = 0.55;
    private const int HeldMs = 1000;
    private readonly Dispatcher _ui = window.Dispatcher;
    private Veil? _veil;
    private volatile nint _game;
    private volatile int _process;
    private long _openedAt = -10_000;
    private int _turn;
    private const int BetweenMs = 1500;
    private long _until = long.MinValue, _frontAt;
    private bool _awaited;

    /// <summary>A game from here is just coming to the front, or is just gone. On any thread.</summary>
    public bool Between
    {
        get
        {
            if (Environment.TickCount64 < Volatile.Read(ref _until)) return true;
            if (_game != 0) return false;
            try { return window.Page is { Behind: true }; }
            catch (InvalidOperationException) { return false; } // A page came or went at this moment.
        }
    }

    /// <summary>VibeCast has come to the front. After a game it is written down how long the way back took.</summary>
    public void InFront()
    {
        if (Game is null && !_awaited) return;
        (_frontAt, _awaited) = (Environment.TickCount64, true);
    }

    /// <summary>A press has arrived. The first one after a game says how soon VibeCast answers again.</summary>
    public void Pressed()
    {
        if (!_awaited || Game is not null) return;
        _awaited = false;
        var (came, front) = (Environment.TickCount64, _frontAt);
        _ui.BeginInvoke(DispatcherPriority.Loaded, () => InputLog.Note($"After a game: the first press came {came - front} ms after VibeCast was in front, and was drawn {Environment.TickCount64 - came} ms later"));
    }

    /// <summary>The game that was started from here and has a window of its own, whether or not it is in front.</summary>
    public GameUnder? Game { get; private set; }
    /// <summary>The menu lies over the game.</summary>
    public bool Open { get; private set; }
    /// <summary>The screen is on its way from one to the other, and a press would be meant for neither.</summary>
    public bool Moving { get; private set; }

    /// <summary>The game is in front. Asked on any thread.</summary>
    public bool HasScreen
    {
        get
        {
            var game = _game;
            if (game == 0) return false;
            var front = SteamAway.Front();
            if (front == game) return true;
            return front != 0 && _process != 0 && GetWindowThreadProcessId(front, out var id) != 0 && id == _process;
        }
    }

    /// <summary>A game got the screen, or is gone.</summary>
    public void Set(GameUnder? game)
    {
        Game = game;
        if (game is not null)
        {
            // Apps from the store all have their frames from the same process of Windows.
            var name = new char[40];
            var store = new string(name, 0, GetClassNameW(game.Window, name, name.Length)) == "ApplicationFrameWindow";
            _ = GetWindowThreadProcessId(game.Window, out var id);
            (_process, _game) = (store ? 0 : id, game.Window);
            _awaited = false;
            Ready();
            return;
        }
        if (_game != 0)
        {
            Volatile.Write(ref _until, Environment.TickCount64 + BetweenMs);
            if (!_awaited || Environment.TickCount64 - _frontAt > 5000) (_frontAt, _awaited) = (Environment.TickCount64, true);
        }
        (_process, _game) = (0, 0);
        window.Steam.OverGame = false;
        if (!Open) return;
        Open = false;
        window.Escape.Drop();
        _ = Lift(++_turn, 260);
    }

    /// <summary>
    /// Made while VibeCast is in front. Later Windows might not let a window lie above all others. In a check that must not show itself it belongs to
    /// the main window instead, and goes wherever that is.
    /// </summary>
    public void Ready()
    {
        if (_veil is not null) return;
        _veil = new Veil(window, may());
        _veil.Key += window.OnVeilKey;
        _veil.Clicked += () => { if (Open) window.Escape.Close(); };
    }

    /// <summary>The logo button goes down while the game is in front.</summary>
    public void Show()
    {
        if (Game is not { } game || Open) return;
        Ready();
        _turn++;
        (Open, Moving, _openedAt) = (true, false, Environment.TickCount64);
        window.Steam.OverGame = true;
        _veil!.Show();
        if (may()) _veil.TakeKeys();
        _veil.Fade(Shade, 320);
        window.OpenBar(Back, () => window.Sections(new("now", "Game", MenuIcons.Pad, () => new(game.Title, game.Detail ?? "", BarCard.Tiles(() => Items(game), "Continue", "Close game"))) { Tint = System.Windows.Media.Color.FromRgb(0x55, 0xCF, 0x6B) }, Wrap), null, true);
        Sounds.Play(Cue.Back);
    }

    /// <summary>The logo button, heard for the first time or once more. True when it was meant for the menu over the game.</summary>
    public bool Press()
    {
        if (Open)
        {
            if (Environment.TickCount64 - _openedAt >= 300) { Sounds.Play(Cue.Back); window.Escape.Close(); }
            return true;
        }
        if (Moving) return true;
        if (!HasScreen) return false;
        Show();
        return true;
    }

    /// <summary>Has the keyboard again, after another program took it.</summary>
    public void Again()
    {
        if (Game is not { } game || !may()) return;
        SetWindowPos(game.Window, 0, 0, 0, 0, 0, 0x4013); // Over whatever came up, which is under the menu.
        if (Open) _veil!.TakeKeys();
        else game.Return();
    }

    private IEnumerable<MenuItem> Items(GameUnder game)
    {
        yield return new("Continue", () => { }) { Icon = MenuIcons.Play, Help = $"Return to {game.Title}." };
        foreach (var item in window.ItemsOverGame()) yield return Wrap(item);
        yield return new("Close game", () => { })
        {
            Icon = MenuIcons.Stop, Help = "Unsaved progress will be lost.",
            Sub = () =>
            [
                new("Cancel", () => { }) { Icon = MenuIcons.Play },
                new("Close game", game.Close) { Icon = MenuIcons.Stop, Help = "Same as closing its window. Unsaved progress will be lost. The game may ask you to confirm." },
            ],
        };
    }

    /// <summary>The line that leads back, while VibeCast has the screen and the game goes on.</summary>
    public IEnumerable<MenuItem> Lines => Game is { } game && !Open
        ? [new($"Back to {TitleMenus.Short(game.Title)}", () => Curtain(game.Return), Then.Leave) { Icon = MenuIcons.Pad, Help = $"{game.Title} is still running." }] : [];

    /// <summary>What opens a page needs VibeCast in front. What only changes something stays over the game.</summary>
    private MenuItem Wrap(MenuItem item) => item switch
    {
        { IsHeading: true } => item,
        { Sub: { } sub } => item with { Sub = () => sub().Select(Wrap) },
        { Then: Then.Stay } => item,
        _ => item with { Then = Then.Leave, Do = () => Forth(item.Do) },
    };

    // ---- From one to the other ----

    /// <summary>The menu is closed, and the game goes on. It gets the controller only when nothing on it is held, or B would close the menu and jump as well.</summary>
    private async void Back()
    {
        var turn = ++_turn;
        (Open, Moving) = (false, true);
        _veil!.Fade(0, 240);
        await Task.Delay(210);
        for (var i = 0; i < HeldMs && window.Pads.Holding && turn == _turn; i += 15) await Task.Delay(15);
        if (turn != _turn) return;
        window.Steam.Free();
        if (Game is { } game && may())
        {
            game.Return();
            // Windows brings the main window up when the veil goes while it still has the keyboard, and the game would flicker.
            for (var i = 0; i < 300 && !HasScreen && turn == _turn; i += 15) await Task.Delay(15);
            if (turn != _turn) return;
            _veil.Hide();
            if (Game == game) SetWindowPos(window.Handle, game.Window, 0, 0, 0, 0, 0x213);
        }
        else _veil.Hide();
        Moving = false;
    }

    /// <summary>VibeCast comes to the front in the dark, and does this there.</summary>
    private void Forth(Action then) => Change(() => { window.Steam.OverGame = false; then(); ToFront(); });

    /// <summary>For a button that means VibeCast itself, wherever it leads.</summary>
    public void Leave()
    {
        if (!Open && !HasScreen) return;
        var open = Open;
        Open = false;
        window.Steam.OverGame = false;
        if (open) window.Escape.Drop();
        ToFront();
        if (open) _ = Lift(++_turn, 260);
    }

    private void ToFront()
    {
        if (!may()) return;
        Program.LightScreen(); // Windows lets a program to the front that somebody has just used.
        SetWindowPos(window.Handle, 0, 0, 0, 0, 0, 0x13);
        window.Activate();
        SetForegroundWindow(window.Handle);
        if (_game is not 0 and var game) SetWindowPos(game, window.Handle, 0, 0, 0, 0, 0x4213); // Whatever Windows made of that, the game is behind.
    }

    /// <summary>Swaps what is on the screen while it is dark for a moment. Does so at once when nothing can be drawn over it.</summary>
    public void Curtain(Action swap)
    {
        if (!may() || Open || Moving) { swap(); return; }
        Ready();
        Change(swap);
    }

    private async void Change(Action swap)
    {
        var turn = ++_turn;
        (Open, Moving) = (false, true);
        _veil!.Show();
        _veil.Fade(1, 220);
        await Task.Delay(240);
        try { swap(); } // Whatever came in between.
        finally { if (turn == _turn) Moving = false; }
        if (turn != _turn) return;
        await Task.Delay(140); // The first pictures of what is there now.
        await _ui.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        await Lift(turn, 380);
    }

    private async Task Lift(int turn, int ms)
    {
        if (_veil is null || turn != _turn) return;
        _veil.Fade(0, ms);
        await Task.Delay(ms + 30);
        if (turn == _turn) _veil.Hide();
    }

    /// <summary>For checks.</summary>
    internal string Describe() => $"over game: {(Game is { } g ? g.Title : "none")} screen={HasScreen} open={Open} moving={Moving} veil={_veil?.Level ?? 0:0.00}";

    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, [Out] char[] name, int size);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}

/// <summary>
/// Black over the whole screen, as dark as it is wanted, above the windows of all programs. It belongs to no other window, so that it can have the
/// keyboard without bringing VibeCast's own along. Hidden while nothing needs it, for a game is drawn faster with nothing over it.
/// </summary>
internal sealed class Veil : UIElement
{
    private static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(Veil), new PropertyMetadata(0.0, (d, _) => ((Veil)d).Blend()));
    private readonly MainWindow _main;
    private readonly HwndSource _source;
    private readonly bool _above;
    private bool _shown;

    public event Action<KeyEventArgs>? Key;
    public event Action? Clicked;
    public double Level => _shown ? (double)GetValue(LevelProperty) : 0;

    /// <param name="above">Above all others. Otherwise it only lies over the main window.</param>
    public Veil(MainWindow main, bool above)
    {
        (_main, _above) = (main, above);
        var black = new Grid { Background = Brushes.Black, Focusable = true, FocusVisualStyle = null };
        _source = new HwndSource(new HwndSourceParameters("VibeCast veil")
        {
            WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80000 | 0x80 | (above ? 8 : 0x08000000), ParentWindow = above ? 0 : main.Handle, Width = 1, Height = 1,
        });
        _source.CompositionTarget!.BackgroundColor = Colors.Black;
        _source.RootVisual = black;
        black.PreviewKeyDown += (_, e) => Key?.Invoke(e);
        _source.AddHook((nint _, int msg, nint _, nint _, ref bool handled) =>
        {
            if (msg == 0x202) { handled = true; Clicked?.Invoke(); }
            else if (msg == 0x10) handled = true; // Alt and F4 are not for this one.
            return 0;
        });
        Blend();
    }

    private void Blend() => SetLayeredWindowAttributes(_source.Handle, 0, (byte)Math.Round(Math.Clamp((double)GetValue(LevelProperty), 0, 1) * 255), 2);

    /// <summary>Over the place of the main window, without taking the keyboard.</summary>
    public void Show()
    {
        if (!GetWindowRect(_main.Handle, out var r)) return;
        SetWindowPos(_source.Handle, _above ? -1 : 0, r.L, r.T, r.R - r.L, r.B - r.T, 0x10 | 0x40 | 0x200);
        _shown = true;
        if (!_above || (GetWindowLongW(_source.Handle, -20) & 8) != 0) return;
        Program.LightScreen();
        SetWindowPos(_source.Handle, -1, 0, 0, 0, 0, 0x213);
    }

    public void TakeKeys()
    {
        if (GetForegroundWindow() != _source.Handle)
        {
            Program.LightScreen(); // Windows lets a program to the front that somebody has just used.
            SetForegroundWindow(_source.Handle);
        }
        Keyboard.Focus((IInputElement)_source.RootVisual);
    }

    public void Fade(double to, int ms) => BeginAnimation(LevelProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Ease });
    private static readonly IEasingFunction Ease = new SineEase { EasingMode = EasingMode.EaseInOut };

    public void Hide()
    {
        BeginAnimation(LevelProperty, null);
        if (!_shown) return;
        _shown = false;
        SetWindowPos(_source.Handle, 0, 0, 0, 0, 0, 0x297); // Not with ShowWindow, which would bring the main window to the front in its place.
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern int GetWindowLongW(nint window, int which);
    [DllImport("user32")] private static extern bool GetWindowRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint window);
}
