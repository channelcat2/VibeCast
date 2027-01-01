using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace VibeCast;

/// <summary>
/// Closing. Alt+F4 takes everything off the screen at once, wherever one is, and whatever has to be saved is saved after that, where nobody
/// waits for it. "Exit VibeCast" does the same after the closing animation.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Whatever is still not saved then hangs. A game may take its time, but nobody would see that VibeCast is still there.</summary>
    private const int PatienceMs = 30_000;
    /// <summary>How long the page of a service gets to tell where one was, as long as the animation gives it.</summary>
    private const int PageMs = 850;
    private bool _vanished, _closed;

    /// <summary>Before any page, menu, game or button of a remote gets the key, whichever window of VibeCast has the keyboard.</summary>
    private void OnMessage(ref MSG m, ref bool handled)
    {
        if (handled || m.message != 0x104 || m.wParam != 0x73 || ((long)m.lParam & 0x20000000) == 0) return;
        handled = true;
        Vanish($"Alt+F4, heard after {unchecked(Environment.TickCount - m.time)} ms");
    }

    /// <summary>The page of a website has the keyboard in a process of its own, and hands such keys on.</summary>
    private static bool IsAltF4(KeyEventArgs e) => (e.Key == Key.System ? e.SystemKey : e.Key) == Key.F4 && (e.Key == Key.System || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));

    /// <summary>Gone from the screen at once, without a question or an animation. The rest follows unseen.</summary>
    internal void Vanish(string by)
    {
        if (_vanished) return;
        _vanished = true;
        InputLog.Note($"{by}: VibeCast is off the screen, and closes");
        Rescue.HideAll();
        Close(); // Does nothing when it is closing already.
    }

    private async void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_closed) return;
        e.Cancel = true; // Also when it is asked once more meanwhile. Otherwise it would end before all is saved.
        if (_closing) return;
        _closing = true;
        var clock = Stopwatch.StartNew();
        if (!_upkeep.Restarting) GoodBye.Begin(PatienceMs);
        if (_vanished)
        {
            Try(_playback.Leave); // Silence first.
            Try(_web.SilenceAll);
        }
        Try(RememberWindow);
        Try(Settings.Save);
        Try(_steam.Stop);
        Try(() => { Saver.Leave(); Saver.Close(); });
        Try(Voice.Cancel);
        Try(() => HoldVolumeKeys(false));
        Try(_volume.Close);
        Try(Popups.Close);
        Try(Receivers.Stop);
        Try(Link.Stop);
        Try(Together.Close);
        Try(_remotes.Shutdown);
        Try(_pads.Dispose);
        Try(_keyboard.Close);
        foreach (var page in _stack.ToList()) Try(page.OnLeaving);
        var (covered, area) = (false, Rect.Empty);
        if (GetWindowRect(Handle, out var r)) area = new Rect(r.L, r.T, Math.Max(0, r.R - r.L), Math.Max(0, r.B - r.T));
        if ((_upkeep.Restarting ? Updates.ReadyVersion : _upkeep.Renewing ? "" : null) is { } version)
            await Try(async () =>
            {
                covered = await Curtain.Show(area, Fullscreen && _devSize is null, version, _upkeep.Along);
                if (covered) Program.StartAgain = false; // The update screen does that.
            });
        if (_vanished)
        {
            var page = _web.Active;
            Try(PutAwayAll);
            if (page) await Task.Delay(PageMs);
        }
        else if (!_upkeep.Restarting && !covered && WindowState != WindowState.Minimized) await Try(FadeOut);
        foreach (var page in _stack.ToList()) Try(page.Close); // A game saves where it is.
        Try(Plugins.Stop);
        if (!_upkeep.Restarting || covered || _vanished) Hide(); // Without the update screen, this one stays up for as long as it can.
        await Try(Together.Corner.Shutdown);
        Try(_web.SilenceAll);
        await Try(OwnVolume.Stop);
        await Try(_web.Shutdown);
        Try(KeptProfiles.ReleaseAll);
        await Task.WhenAll(Try(Casting.Close), Try(_playback.Shutdown), Try(_cec.Shutdown));
        await Task.WhenAll(Try(Hdr.Off), Try(Atmos.Off), Try(SurroundOut.End), Try(MusicOut.Off)); // Last, so nothing is still drawing in HDR.
        // Somebody who has opened it again already gets the update from that one. The installer would end it.
        if (_upkeep.Restarting || !GoodBye.Awaited) Try(() => Updates.ApplyAfterExit(_upkeep.Restarting, covered, area, Fullscreen && _devSize is null));
        InputLog.Note($"Closed after {clock.ElapsedMilliseconds} ms");
        _closed = true;
        Close();
    }

    /// <summary>One thing that fails must not keep the others from being saved, or VibeCast from ending.</summary>
    private static void Try(Action what)
    {
        try { what(); }
        catch (Exception e) { InputLog.Note($"While closing: {e}"); }
    }

    private static async Task Try(Func<Task> what)
    {
        try { await what(); }
        catch (Exception e) { InputLog.Note($"While closing: {e}"); }
    }

    /// <summary>Websites, films and menus are windows of their own, which would lie over the closing animation.</summary>
    private void PutAwayAll()
    {
        Trying.Close();
        Over.Close();
        _escape.Vanish();
        Preview.Stop();
        Uncover();
        _web.Leave();
        _playback.Leave();
        _video.Visibility = Visibility.Hidden;
    }

    /// <summary>The closing animation.</summary>
    private async Task FadeOut()
    {
        var covered = _web.Active || _playback.Active;
        PutAwayAll();
        await _opening.Leave(covered);
    }
}
