using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Where an app or a film belongs on the home page, in units of the window.</summary>
/// <param name="Corner">How round it is there.</param>
/// <param name="Print">What the page shows there, drawn as large as asked for.</param>
public readonly record struct HomePlace(Rect Area, double Corner, Func<int, int, ImageSource?> Print)
{
    /// <summary>That picture, or null when there is none. Now and then WPF draws nothing at all, and such a picture would make the card black.</summary>
    internal ImageSource? Picture(int width, int height)
    {
        if (Print(width, height) is not System.Windows.Media.Imaging.BitmapSource made) return null;
        var dot = new byte[made.Format.BitsPerPixel / 8];
        made.CopyPixels(new Int32Rect(made.PixelWidth / 2, made.PixelHeight / 2, 1, 1), dot, dot.Length, 0);
        return dot[^1] == 0 ? null : made;
    }
}

// The way from an app to the home page. The app shrinks into its card over a kept picture of the home page, and Windows moves both, so nothing waits for
// the page itself. That is drawn under them meanwhile, and takes over once it is there. The app stays whole on the way. Only where it has come to rest
// does the card's own picture come in over it. What the app leaves behind is cleared up last.
public sealed partial class MainWindow
{
    /// <summary>Shows the home page. Whatever is playing stops or pauses.</summary>
    internal async void GoHome()
    {
        Together.Aim.Stop();
        _escape.Close();
        _keyboard.Close();
        if (_atHome && !_playback.Active || !Together.MayLeave()) return;
        var turn = ++_turn;
        var note = new WayHome(Front, Handle, () => _atHome && !_closing && _home.Themed, () => _home.ThemeHolds);
        var small = Together.KeepsFilm;
        if (!small) await Together.Browse();
        if (_closing || turn != _turn) return;
        if (small && !_atHome)
        {
            // The party's film shrinks into its corner, and the home page is under it from the first moment.
            (_atHome, _homeSince, _homeDepth) = (true, Environment.TickCount64, 0);
            Sounds.Play(Cue.Home);
            _ui.Visibility = Visibility.Collapsed;
            _home.Await(null, null);
        }
        note.Step("the party");
        if (_playback.Active && !_atHome)
        {
            // The film stands still while it shrinks. The player, the refresh rate and HDR take their time afterwards.
            _early = LeaveBehind();
            note.Step("its picture");
            (_filmLeft, _filmEnds) = (true, new(TaskCreationOptions.RunContinuationsAsynchronously));
            _ = _playback.Stop(true, true, until: _filmEnds.Task);
            Uncover();
            note.Step("the film stops");
        }
        else
        {
            await StopFor(false, turn);
            if (_closing || turn != _turn || _atHome) { DropEarly(); return; } // A film started from the home page has already gone back to it.
        }
        // Out of the arcade one goes back the way one came, into the picture behind the home page.
        var walked = false;
        if (_plugin == Arcade && Page is ArcadeScreen arcade && !_web.Active && _smallFilm is null && WindowState != WindowState.Minimized && _home.CanTakeBack)
        {
            walked = await arcade.Return(_home.TakeBack);
            if (_closing || turn != _turn || _atHome) return;
            note.Step("out of the arcade");
        }
        var (app, plugin) = (_web.App, _plugin);
        if (walked) { EndHomeward(); _owed = true; }
        var way = walked ? null : _early ?? LeaveBehind();
        _early = null;
        note.Step("a picture");
        (_atHome, _homeSince) = (true, Environment.TickCount64);
        Sounds.Play(Cue.Home);
        _zoom.Clear(); // A film's picture was about to fly to the page of Plex.
        StandStill();
        var covered = way is not null && _homePicture is not null && _home.Sheet is null;
        var card = _home.Await(app, plugin, covered);
        note.Step("the place");
        if (covered) covered = SetOff(way!, card);
        if (covered) note.Moving(); else if (walked) _home.Follows(); else _home.Uncovered();
        // What is left of the app goes out of sight under the pictures.
        Preview.Stop();
        LeavePlugin(screen: false, later: covered);
        _homeDepth = 0;
        note.Step("the page");
        _webLeaves = way is { Still: null } && _live is null && _web.App is not null;
        if (_webLeaves) _web.Still(); else _web.Leave();
        note.Step("the website");
        Keyboard.Focus(this);
        if (_live is null) _ui.Visibility = Visibility.Collapsed; // A window in it would go at once.
        _root.UpdateLayout();
        note.Step("home");
        _ = FlyHome(way, card, covered, note);
        PrepareWeb();
    }

    /// <summary>The app that was left, as a picture on its way to its card. It lies over everything, so that whatever is under it can change unseen.</summary>
    /// <param name="Still">Null for a film, which moves with its own window. Such a window stays until the movement is over.</param>
    /// <param name="Shape">Of what is seen in it: a film has black bars, which are not to go along.</param>
    private sealed record Homeward(Still? Still, Glide Glide, Glide.Look Full, double Shape)
    {
        /// <summary>Where it comes to rest, in dots of the screen. Null when it has no place in sight and just fades.</summary>
        public Rect? Rest { get; set; }
        /// <summary>The picture of its card, which comes in there.</summary>
        public Task<Dissolve?>? Lid { get; set; }
    }
    private Homeward? _homeward, _early;
    private bool _filmLeft; // The film that was left has not ended yet, but nothing here waits for that.
    private bool _owed; // The screen and the sound are still as the app wanted them.
    private TaskCompletionSource? _filmEnds; // Until then the player keeps its last picture.
    private TaskCompletionSource? _hurry; // Somebody pressed a button, so the page itself has to show.
    /// <summary>Closing it can wait. A game or a page of a plugin may still make sound, or save something.</summary>
    private static bool Waits(Screen page) => page is CableScreen or StoreScreen or CranePage or DiscoverScreen or FairScreen or AnimeScreen or AnimeTitleScreen;
    private readonly List<Screen> _toClose = []; // Pages of the app that were left, once the movement is over.
    private const int HomeMs = 400, LiftMs = 160, HurryMs = 70, ThemeWaits = 1500;

    /// <summary>Null when there is no picture, or something else is moving over the window.</summary>
    private Homeward? LeaveBehind()
    {
        EndHomeward();
        _owed = true; // The screen goes black for a moment when it leaves HDR. That waits until the movement is over.
        if (WindowState == WindowState.Minimized || !IsVisible || _smallFilm is not null || _cover is not null || _web.HasSmall) return null;
        if (_playback is { Active: true, Pictured: true } && _video.IsVisible && Glide.Take(Handle, _video.Handle, WholeLook) is { } live)
            return _homeward = new(null, live, WholeLook, _playback.Shape); // Nothing is copied, so this takes no time at all.
        // A page that draws in a window of its own, such as the game room, moves with that. A picture of it would take longer, and Windows knows nothing of
        // the light of HDR in such pictures, so they come out far too bright.
        if (_plugin is not null && _web.App is null && Page is { } drawn && Drawing(drawn) is not 0 and var own && Glide.Take(Handle, own, WholeLook) is { } moving)
        {
            _live = (drawn, own);
            return _homeward = new(null, moving, WholeLook, ViewSize.Width / ViewSize.Height);
        }
        if (Still.Take(Handle) is not { } still) return null;
#if DEBUG
        if (still.Black && FirstDesktop.Unseen && _web.App is null && Still.Of(Dev.Drawn(this)) is { } painted) { still.Dispose(); still = painted; } // Windows has no picture of WPF's pages there.
#endif
        // Nobody may copy a protected film, but Windows can move the window that shows it.
        if (still.Black && _web.PageWindow is not 0 and var page && Glide.Take(Handle, page, WholeLook) is { } guarded)
        {
            still.Dispose();
            return _homeward = new(null, guarded, WholeLook, ViewSize.Width / ViewSize.Height);
        }
        var all = new Rect(0, 0, still.Width, still.Height);
        var full = new Glide.Look(all, all, 0, 1);
        if (Glide.Of(Handle, still, full) is { } glide) return _homeward = new(still, glide, full, _playback.Active ? _playback.Shape : all.Width / all.Height);
        still.Dispose();
        return null;
    }

    /// <summary>The page whose own window is moving, and that window. The page stays as it is until then, or the window would go along with it.</summary>
    private (Screen Page, nint Window)? _live;

    /// <summary>The window in which this page draws everything there is to see of it, or 0.</summary>
    private nint Drawing(DependencyObject at)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is System.Windows.Interop.HwndHost { Handle: not 0 } host)
            {
                if (host.ActualWidth * host.ActualHeight == 0) continue;
                var area = host.TransformToAncestor(this).TransformBounds(new(host.RenderSize));
                if (area.Width >= ViewSize.Width * 0.98 && area.Height >= ViewSize.Height * 0.98) return host.Handle;
            }
            else if (Drawing(child) is not 0 and var found) return found;
        }
        return 0;
    }

    /// <summary>Takes a page that was left out of the window and closes it. True when that waits for the end of the movement.</summary>
    private bool PutAway(Screen page, bool later)
    {
        if (_live?.Page == page)
        {
            // It stands still, is silent and lets go of the controllers, but its window is still on its way.
            try { page.OnLeaving(); } catch (Exception e) { VlcEngine.Log("home: " + e.Message); }
            _toClose.Add(page);
            return true;
        }
        _pages.Children.Remove(page);
        if (!later || !Waits(page)) return false;
        _toClose.Add(page);
        return true;
    }

    // ---- The kept picture of the home page ----

    private Still? _homePicture, _black;
    private int _pictureTurn;
    private long _uncovered = -1000; // When a page of a plugin over this window was closed.

    /// <summary>Something is about to open from the home page. Its picture is kept for the way back. It is taken elsewhere, so nothing waits for it.</summary>
    internal async Task KeepHome()
    {
        // A page of a plugin lies over it, or did a moment ago and is still on the screen. The picture from before that page is the right one.
        if (Over.IsOpen || Environment.TickCount64 - _uncovered < 200) return;
        if (!_atHome || !_home.IsVisible || _home.Covering || _home.Sheet is not null || _smallFilm is not null || _web.HasSmall || _homeward is not null || _opening.Arriving || WindowState == WindowState.Minimized) return;
        var turn = ++_pictureTurn;
        var window = Handle;
        Still? taken;
#if DEBUG
        if (FirstDesktop.Unseen)
        {
            var drawn = Dev.Drawn(this); // Windows has no picture of it there.
            using (var file = System.IO.File.Create(System.IO.Path.Combine(Settings.Folder, "kept.png"))) new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(drawn) } }.Save(file);
            taken = Still.Of(drawn);
        }
        else
#endif
        taken = await Task.Run(() => Still.Take(window, half: true));
        if (taken is null) return;
        if (_closing || turn != _pictureTurn || taken.Black) { taken.Dispose(); return; }
        if (_homeward is not null) { taken.Dispose(); return; } // The one before is on the screen again.
        _homePicture?.Dispose();
        _homePicture = taken;
        _black ??= Still.Dark();
    }

    /// <summary>It no longer looks like that, as after another size or for another person.</summary>
    private void ForgetHome()
    {
        _pictureTurn++;
        if (_homeward is not null) EndHomeward();
        _homePicture?.Dispose();
        _homePicture = null;
    }

    // ---- The movement ----

    /// <summary>The app shrinks into its card, over the picture of the page. False when that is not possible.</summary>
    private bool SetOff(Homeward way, HomePlace? card)
    {
        if (_homePicture is not { } page || _black is not { } black) return false;
        var all = way.Full.Window;
        if (!way.Glide.Under(page, all.Size, 1.05, black, 0.45, HomeMs)) { ForgetHome(); return false; }
        try { Shrink(way, card); return true; }
        catch (COMException e) { VlcEngine.Log("home: " + e.Message); return false; }
    }

    private void Shrink(Homeward way, HomePlace? card)
    {
        if (card is { } c && way.Still is not { Black: true } && _home.Sheet is null && InSight(c.Area))
        {
            var to = Dots(c.Area);
            var there = Glide.In(to, way.Full.Window.Size, way.Shape, c.Corner * UiScale * Dpi);
            VlcEngine.Log(FormattableString.Invariant($"home: into {to} as {there}"));
            way.Glide.Move(way.Full, there, HomeMs);
            way.Rest = to;
            return;
        }
        VlcEngine.Log($"home: fades on its way, {(way.Still is { Black: true } ? "as its picture is black" : card is null ? "as it has no place here" : "as its place is not in sight")}");
        var small = way.Full.Window;
        small.Inflate(-small.Width * 0.05, -small.Height * 0.05);
        way.Glide.Move(way.Full, new(small, small, 22 * UiScale * Dpi, 0), HomeMs * 7 / 10);
    }

    /// <summary>Waits for the page, and lets it take over. Buttons work all the while.</summary>
    private async Task FlyHome(Homeward? way, HomePlace? card, bool covered, WayHome note)
    {
        var moves = Task.Delay(HomeMs + 20);
        var hurry = _hurry = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (way is not null)
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded); // The page is drawn before it comes into view.
                await Drawn();
                note.Step("drawn");
                if (_homeward != way) { note.Over("something else"); _home.Arrive(0); return; }
            }
            if (covered)
            {
                MakeLid(way!, card);
                // The page takes over when its picture has come to rest. Before that, both would be seen at once, one a little larger than the other. Its
                // theme begins then too, so that the graphics card has time for the movement.
                await Task.WhenAny(moves, hurry.Task);
                note.Shrunk();
                if (_homeward != way) return;
                var change = BecomeCard(way!, hurry.Task); // Does not wait for the page, whose picture shows the same card.
                if (_home.Whole) _ = _home.Landed();
                else
                {
                    await Task.WhenAny(_home.Landed(), hurry.Task, Task.Delay(ThemeWaits));
                    await Drawn();
                }
                if (_homeward != way) return;
                var ms = hurry.Task.IsCompleted ? HurryMs : LiftMs;
                way!.Glide.Lift(ms);
                await Task.Delay(ms + 20);
                if (_homeward != way) return;
                note.Over();
                await change;
            }
            else
            {
                if (way is not null) Shrink(way, card);
                note.Moving();
                _home.Arrive(HomeMs);
                if (way is not null) MakeLid(way, card);
                await Task.WhenAny(Task.Delay(HomeMs + 20), hurry.Task);
                note.Over();
                if (way is not null && _homeward == way) await BecomeCard(way, hurry.Task);
            }
        }
        catch (COMException e) { VlcEngine.Log("home: " + e.Message); }
        note.Over("cut short");
        if (_hurry == hurry) _hurry = null;
        if (way is not null ? _homeward == way : _atHome && _homeward is null) EndHomeward();
    }

    /// <summary>The home page takes over from its picture while a film still flies to its place on it.</summary>
    private async void UncoverHome(Glide glide, TaskCompletionSource cut)
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        await Drawn();
        await Task.WhenAny(Task.Delay(FlyMs), cut.Task); // Until the picture has come to rest, see FlyHome.
        if (_home.Whole) _ = _home.Landed(); else await Task.WhenAny(_home.Landed(), cut.Task, Task.Delay(ThemeWaits));
        try { glide.Lift(LiftMs); }
        catch (COMException e) { VlcEngine.Log("home: " + e.Message); }
    }

    /// <summary>A part of the window in whole dots of the screen.</summary>
    private Rect Dots(Rect area)
    {
        area.Scale(Dpi, Dpi);
        return new(Math.Round(area.X), Math.Round(area.Y), Math.Round(area.Width), Math.Round(area.Height));
    }

    /// <summary>Draws the picture of the card while the app is on its way there.</summary>
    private static void MakeLid(Homeward way, HomePlace? card)
    {
        if (way.Rest is not { } to || card?.Picture((int)to.Width, (int)to.Height) is not { } print) return;
#if DEBUG
        using (var file = System.IO.File.Create(System.IO.Path.Combine(Settings.Folder, "card.png"))) new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create((System.Windows.Media.Imaging.BitmapSource)print) } }.Save(file);
#endif
        way.Lid = Dissolve.Ready(print, (int)to.Width, (int)to.Height, to.Size, false, new(1, 1));
    }

    /// <summary>The app has come to rest in its card. The card's own picture comes in over it, from the edges to the middle. A button cuts that short.</summary>
    private async Task BecomeCard(Homeward way, Task cut)
    {
        if (way.Rest is not { } to) return; // It has faded on its way.
        var lid = way.Lid is null || await Task.WhenAny(way.Lid, cut) == cut ? null : await way.Lid;
        if (_homeward != way) return;
        if (lid is not null && !cut.IsCompleted && way.Glide.Lay(lid, to.TopLeft, false)) await Task.WhenAny(lid.Run(false, PartMs, _ => new(1, 1)), cut);
        if (_homeward != way) return;
        var melt = cut.IsCompleted ? HurryMs : lid is null ? 220 : MeltMs;
        way.Glide.Fade(1, 0, melt);
        await Task.Delay(melt + 20);
    }

    /// <summary>What the page looks like now has reached the screen, and a browser that was moved aside is gone from it.</summary>
    private static async Task Drawn()
    {
        var (left, done) = (2, new TaskCompletionSource());
        void Next(object? s, EventArgs e) { if (--left == 0) done.TrySetResult(); }
        CompositionTarget.Rendering += Next;
        await Task.WhenAny(done.Task, Task.Delay(100));
        CompositionTarget.Rendering -= Next;
        await Task.WhenAny(Task.Run(DwmFlush), Task.Delay(100)); // Not for ever, should the screen be off.
    }
    [DllImport("dwmapi")] private static extern int DwmFlush();

    /// <summary>What is in front, for the log.</summary>
    private string Front => (_playback.Active ? _playback.OnAir ? "a channel of Cable TV" : "a film" : _web.App?.Name ?? _plugin?.Look.Name ?? "Plex") + (Together.KeepsFilm ? " of the party" : "");

    private bool _webLeaves;
    private void LeaveWeb()
    {
        _webLeaves = false;
        if (_atHome) _web.Leave();
    }

    private void DropEarly()
    {
        if (_early is null) return;
        _early = null;
        EndHomeward();
    }

    private readonly DispatcherTimer _leanTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    /// <summary>What <see cref="Lean"/> needs to know, and what it may take.</summary>
    private void KeepLean()
    {
        // Not while anything moves in the window or can be heard, and a theme behind the page is seen to stop for that tenth of a second.
        // Only when Windows has hardly any memory left to promise, that matters more.
        Lean.Calm = () => _atHome && !_closing && !_starting && !_playback.Active && !_playback.Ending && !_web.Active && _homeward is null && _smallFilm is null && !_web.HasSmall
            && !_opening.Arriving && Environment.TickCount64 - _lastInput > 4000 && (!ThemeView.Moving || Lean.Now.Promised > 0.9);
        Lean.Rests += () => { _web.Rest(); Images?.Rest(); ImageLoader.Web.Rest(); };
        Lean.Wakes += () => { if (_atHome) PrepareWeb(); };
        _leanTimer.Tick += (_, _) => { if (!_closing && Environment.TickCount64 - _lastInput > 3000) _web.Tidy(); };
        _leanTimer.Start();
    }

    /// <summary>At once, because it is there or something else comes in front.</summary>
    private void EndHomeward()
    {
        if (_homeward is { } way)
        {
            _homeward = _early = null;
            // Before its window is given back, or it would flash.
            if (_live is { } live) ShowWindow(live.Window, 0);
            else if (way.Still is null) { if (_webLeaves) LeaveWeb(); else HideVideo(); }
            way.Glide.Dispose();
            way.Still?.Dispose();
            way.Lid?.ContinueWith(t => t.Result?.Dispose(), default, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default); // It may still be in the making.
        }
        if (_atHome) _home.FocusLeft();
        if (_live is not null && _atHome) _ui.Visibility = Visibility.Collapsed;
        _live = null;
        foreach (var page in _toClose.ToArray())
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _pages.Children.Remove(page);
            try { page.Close(); } catch (Exception e) { VlcEngine.Log("home: a page did not close well: " + e); }
            if (clock.ElapsedMilliseconds > 50) InputLog.Note($"{page.GetType().Name} took {clock.ElapsedMilliseconds} ms to close");
        }
        _toClose.Clear();
        if (_atHome) Lean.Left(); // Also a film or a website leaves something behind.
        var film = _filmEnds;
        _filmEnds = null;
        film?.TrySetResult();
        if (!_owed) return;
        _owed = false;
        if (_closing) return; // That takes care of both.
        if (film is not null) { _ = AfterFilm(_turn); return; }
        _playback.RateBack();
        ScreenBack();
        SoundBack();
    }

    /// <summary>The player lets go of the screen first. Whatever was opened meanwhile has set it for itself.</summary>
    private async Task AfterFilm(int turn)
    {
        while (_playback.Ending && !_closing) await Task.Delay(15);
        if (_closing || turn != _turn || !_atHome || _playback.Active || _starting) return;
        ScreenBack();
        SoundBack();
    }

    /// <summary>Starts a browser ahead once the home page has settled, so that the next service opens sooner.</summary>
    private async void PrepareWeb()
    {
        Lean.Left(); // Starting leaves something behind as well.
        await Task.Delay(1200); // After the page has come into place, which it would hold up.
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (!_atHome || _closing || _playback.Active || _home.Covering) return;
        _ = Still.Prepare();
        await _web.Prepare();
        TakeKeys(); // They must go on moving through VibeCast, not into the empty browser.
    }
}
