using System.IO;
using System.Runtime.InteropServices;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The window itself: full screen, the screensaver and the volume.</summary>
public sealed partial class MainWindow
{
    // ---- Full screen and window ----

    /// <summary>The area full screen fills. Scripted checks use a smaller one, so they never cover the desktop.</summary>
    private Rect FullArea()
    {
        var d = Display;
        if (_devSize is not { } size) return new Rect(d.X, d.Y, d.Width, d.Height);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (w, h) = (size.Width * dpi, size.Height * dpi);
        return new Rect(d.X + (d.Width - w) / 2, d.Y + (d.Height - h) / 2, w, h);
    }

    /// <summary>Where the window is going to be, in screen pixels, before there is one.</summary>
    internal static Rect StartArea(Settings s, Size? devSize)
    {
        var d = devSize is null ? Displays.Choose(s.Display) : Displays.Choose(null);
        var all = new Rect(d.X, d.Y, d.Width, d.Height);
        if (devSize is null && s.Fullscreen) return all;
        var h = devSize?.Height ?? (s.WindowHeight > 0 ? s.WindowHeight : all.Height * 2 / 3);
        var w = devSize?.Width ?? (s.WindowWidth > 0 ? s.WindowWidth : h * 16 / 9);
        return new Rect(all.X + (all.Width - w) / 2, all.Y + (all.Height - h) / 2, w, h);
    }

    public void ToggleFullscreen()
    {
        if (Fullscreen) ApplyMode(false);
        else
        {
            RememberWindow();
            ApplyMode(true);
        }
        Settings.Fullscreen = Fullscreen;
        Settings.Save();
    }

    private void RememberWindow()
    {
        if (Fullscreen) return;
        _wasMaximized = WindowState == WindowState.Maximized;
        if (WindowState != WindowState.Normal || !GetWindowRect(Handle, out var r)) return;
        _windowRect = new Rect(r.L, r.T, r.R - r.L, r.B - r.T);
        (Settings.WindowWidth, Settings.WindowHeight) = (r.R - r.L, r.B - r.T);
    }

    private void ApplyMode(bool full)
    {
        var area = FullArea();
        Fullscreen = full;
        WindowState = WindowState.Normal;
        WindowStyle = full ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = full ? ResizeMode.NoResize : ResizeMode.CanResize;
        var to = area;
        if (!full)
        {
            // Two thirds of the screen's height, 16:9, until the person picks a size.
            var h = Settings.WindowHeight > 0 ? Settings.WindowHeight : area.Height * 2 / 3;
            var w = Settings.WindowWidth > 0 ? Settings.WindowWidth : h * 16 / 9;
            (w, h) = (Math.Min(w, area.Width * 0.95), Math.Min(h, area.Height * 0.9));
            to = _windowRect is { } last && last.IntersectsWith(area) ? last
                : new Rect(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
        }
        // Twice, because the first move can change the scaling and with it the size.
        for (var i = 0; i < 2; i++)
            SetWindowPos(Handle, 0, (int)to.X, (int)to.Y, (int)to.Width, (int)to.Height, 0x34);
        if (!full && _wasMaximized) WindowState = WindowState.Maximized;
        Reposition();
    }

    private void Reposition()
    {
        if (!IsLoaded || WindowState == WindowState.Minimized) return;
        _playback.Reposition();
        _escape.Reposition();
        _keyboard.Reposition();
        Together.Reposition();
        Voice.Reposition();
        Trying.Reposition();
        Over.Reposition();
        _volume.Reposition();
        Popups.Reposition();
        _padHints.Reposition();
        Saver.Reposition();
    }

    // ---- The screensaver ----

    internal Saver Saver { get; }

    /// <summary>Something runs that somebody may be watching or playing without pressing anything.</summary>
    internal async Task<bool> InUse()
    {
        if (_playback.Active) return _playback.Over || !_playback.Paused;
        if (OverGame.HasScreen || Page is { Behind: true } && !InFront) return true; // The game of another program, whose buttons nobody tells of.
        if (InGame) return !_escape.IsOpen; // Its menu pauses it.
        if (Together.Corner.IsOpen && await Together.Corner.Now() is { Ended: false, Player.Paused: false }) return true;
        return MusicInFront || await _web.Plays();
    }

    /// <summary>Nothing is on its way that the screensaver would come in between of.</summary>
    internal bool MayRest => !_closing && !_opening.Arriving && !_playback.Ending && !_starting && !_home.Covering && !_home.Moving && !Voice.IsOpen && !OverGame.Open && !OverGame.Moving && !_webLeaves;

    /// <summary>All keys arrive in this window, and none in a page of a browser.</summary>
    internal void TakesKeysForSaver()
    {
        if (!IsActive) return; // Another program has them.
        Keyboard.Focus(this);
        TakeKeys();
    }

    internal void GivesKeysBack()
    {
        _lastInput = Environment.TickCount64;
        if (_web.MayFocus()) _web.FocusPage(); else Keyboard.Focus(this);
    }

    // ---- The volume ----

    /// <summary>Takes the volume keys while VibeCast is in front, and keeps the Game Bar away from the logo button. Never in a scripted check, which would take them from whoever uses the PC.</summary>
    private void HoldVolumeKeys(bool? front = null)
    {
        if (_devSize is not null) return;
        var now = !_closing && (front ?? InFront);
        _volumeKeys.Hold(Handle, now && (Receivers.TakesVolume || OverGame.Game is null));
        GameBar.Keep(Settings, KeepsLogo && !_closing && (now || _steam.Watching || OverGame.Game is not null)); // Not given back to the Game Bar while a press may still reach it, or a game from here runs.
    }

    /// <summary>The logo button is for VibeCast alone while it is in front.</summary>
    private bool KeepsLogo => Settings.LogoAlone && Settings.PadsMove;
    private readonly SteamAway _steam;
#if DEBUG
    private bool MayHold => _devSize is null || FirstDesktop.Unseen || Environment.GetEnvironmentVariable("VIBECAST_DESKTOP") == "current"; // A check must not hold the front of the PC it runs on.
#else
    private static bool MayHold => true;
#endif

    internal bool MayCover => MayHold;
    internal SteamAway Steam => _steam;

    /// <summary>The menu over the game of another program.</summary>
    internal OverGame OverGame { get; }
    internal void UnderGame(GameUnder? game) { OverGame.Set(game); HoldVolumeKeys(); }
    /// <summary>What the menu over such a game has besides what is about the game.</summary>
    internal IEnumerable<MenuItem> ItemsOverGame() => PluginLines;
    internal void OnVeilKey(KeyEventArgs e) { TakeKey(e); e.Handled = true; }

    private static bool InFront => GetWindowThreadProcessId(GetForegroundWindow(), out var id) != 0 && id == Environment.ProcessId;
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);

    /// <summary>For remotes without volume buttons, and to see where it is.</summary>
    private IEnumerable<MenuItem> VolumeItem => !Receivers.TakesVolume ? OwnVolumeItem :
        [new("Volume", Receivers.ToggleMute, Then.Stay) { Icon = MenuIcons.Sound, Value = () => Receivers.Status, Level = () => Receivers.Volume.Muted ? 0 : Receivers.Share, Adjust = Receivers.Turn, Help = "Left and Right change the volume of the receiver. OK mutes it." }];
    /// <summary>None while the volume is the receiver's.</summary>
    internal IEnumerable<MenuItem> OwnVolumeItem => OwnVolume.IsReceivers ? [] :
        [new("Volume", () => OwnVolume.Press(0), Then.Stay) { Icon = MenuIcons.Sound, Value = () => OwnVolume.Status, Level = () => OwnVolume.Level, Slide = OwnVolume.SetLevel, Adjust = OwnVolume.Slide, Help = "Left and Right change the volume of VibeCast only. Other apps stay as they are. OK mutes it." }];

    /// <summary>The slider, just above the volume among the buttons over a film.</summary>
    /// <param name="onScreen">The top of that button.</param>
    internal void OpenVolume(Point? onScreen) => OpenVolumeAt(onScreen is { } p ? Root.PointFromScreen(p) : null);
    private void OpenVolumeAt(Point? at) => ShowMenu(at is { } p ? new(p.X, Math.Max(0, p.Y - 84 * UiScale)) : null, () => OwnVolumeItem, "Volume");

    private string? _volumeTold = "";
    /// <summary>The buttons over films show the volume, unless it is the receiver's.</summary>
    private void TellVolume()
    {
        var now = OwnVolume.IsReceivers ? null : OwnVolume.Status;
        if (now == _volumeTold) return;
        _web.Volume = _volumeTold = now;
        _playback.VolumeChanged();
    }

    /// <summary>A point in the window as a place for another window.</summary>
    public Point PointAt(double x, double y)
    {
        var p = _root.PointToScreen(new Point(x, y));
        var dpi = VisualTreeHelper.GetDpi(this);
        return new(p.X / dpi.DpiScaleX, p.Y / dpi.DpiScaleY);
    }
}
