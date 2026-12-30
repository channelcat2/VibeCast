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

/// <summary>Starting and leaving films, with the picture that grows out of its tile and shrinks back into it.</summary>
public sealed partial class MainWindow
{
    // ---- Playback ----

    public void Play(PlexItem item, bool fromStart = false) => Play(item, fromStart, null);

    /// <param name="start">Where it begins, in milliseconds, instead of where Plex has it.</param>
    internal async void Play(PlexItem item, bool fromStart, long? start)
    {
        if (item.Comes is not null || _playback.Active || _starting || _naming) return;
        if (!Together.Asks) { PlayNow(item, null, fromStart, start); return; }
        var at = Chosen;
        (_naming, _choosing) = (true, item);
        PartyItem? named;
        try { named = await Together.Named(item); }
        finally { _naming = false; }
        if (_closing || _playback.Active || _starting) return;
        _wanted = named is not null && Page is { } page && PageStays ? (named.App, named.Key, page) : null;
        if (!Together.Offer(named, at, () => PlayNow(item, null, fromStart, start), from: start ?? (fromStart ? 0 : item.ViewOffset))) PlayNow(item, null, fromStart, start);
    }
    private bool _naming;

    public void PlayNow(PlexItem item, bool fromStart = false) => PlayNow(item, null, fromStart);

    /// <param name="air">It is on a channel, and begins where that is.</param>
    internal async void PlayNow(PlexItem item, Airing? air, bool fromStart = false, long? start = null)
    {
        if (item.Comes is not null || !Together.MayLeave()) return;
        if (_playback.Active || _starting) return;
        if (_smallFilm is not null && !fromStart && start is null && Together.Returns(item)) return;
        if (air is null && Stages(item, Together.ForAll, () => PlayNow(item, null, fromStart, start))) return;
        var stage = _stack.Count > 0 && Page is StoreScreen { Opened: true } shop ? shop : null;
        _starting = true;
        if (_smallFilm is not null) Together.Corner.Close(); // There is one player for whole films.
        if (air is null) Together.Picked(Together.Of(item), start ?? (fromStart ? 0 : item.ViewOffset)); // A channel says so itself, for it may have a break.
        _cut?.TrySetResult();
        EndHomeward();
        while (_playback.Ending) await Task.Delay(15);
        if (_playback.Active || _closing) { _starting = false; return; }
        _ = KeepHome();
        if (stage is not null)
        {
            // The television of the viewing room fills the window, and stays until the film has a picture.
            _starting = false;
            (_stage, _playback.Behind, _leftAt) = (stage, true, null);
            await _playback.Play(Server, item, fromStart, null, start);
            return;
        }
        if (!_atHome && Page is StoreScreen shelf) { await shelf.Dim(); if (_playback.Active || _closing) { _starting = false; return; } }
        Sounds.Stop();
        Toys.Stop();
        ArcadeSound.Stop();
        var picture = PictureInFocus;
        _root.UpdateLayout();
        Uncover();
        var lifted = Preview.Lift(Handle, ViewSize, Dpi, Zoom.GrowMs);
        if (!lifted)
        {
            Preview.Stop();
            if (picture is { Image: { } image, Area: { IsEmpty: false } area }) _cover = ArtCover.Over(Handle, ViewSize, Dpi, image, area, 10 * UiScale);
            if (_cover is not null) await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); // It is drawn before it moves.
        }
        _starting = false;
        if (_closing) return;
        _zoom.Corner = 10 * UiScale;
        var grown = _zoom.Grow(picture?.Area, lifted ? null : picture?.Image, ViewSize);
        _cover?.Grow(Zoom.GrowMs);
        Recede(false, Zoom.GrowMs);
        _grown = Drift(grown, _cover);
        if (!lifted) SharpenZoom(item);
        _leftAt = null;
        var playing = _playback.Play(Server, item, fromStart, air, start);
        await grown;
        if (_playback.Active)
        {
            _ui.Visibility = Visibility.Collapsed; // Nothing but video is drawn while a film plays.
            _home.Hide();
            SettleInPlex();
        }
        await playing;
    }

    // ---- From the video store ----

    private StoreScreen? _stage;
    private PlexItem? _choosing;

    /// <summary>When it is the box in the hand in the video store, or an episode of it, it first goes into its player there. False when it can begin at once.</summary>
    /// <param name="item">Null for what was chosen last.</param>
    /// <param name="all">Everybody in the store watches along.</param>
    internal bool Stages(PlexItem? item, bool all, Action go)
    {
        if (_atHome || _playback.Active || _stack.OfType<StoreScreen>().FirstOrDefault() is not { } shop || !_stack.TakeWhile(p => p != shop).All(p => p is BoardScreen or MessageScreen)) return false;
        item ??= _choosing;
        if (shop.Showing || Page == shop) return shop.Stages(item, all, go);
        if (!shop.Has(item)) return false;
        while (Page != shop) _stack.Pop().Close();
        shop.Visibility = Visibility.Visible;
        Preview.Stop();
        shop.OnShown();
        return shop.Stages(item, all, go);
    }

    /// <summary>The film has a picture, so the room gets dark, and the film comes out of that.</summary>
    private async void LeaveStage(StoreScreen stage)
    {
        const int settle = 140; // VLC's window is empty for a few frames after it is shown.
        var look = WholeLook;
        if (stage.Airs && Glide.Take(Handle, _video.Handle, look with { Opacity = 0 }) is { } glide)
        {
            _onTelevision = glide;
            _video.Visibility = Visibility.Visible;
            await Task.Delay(settle);
            if (_onTelevision == glide) await stage.Play(new(glide, _playback.Shape, look.Window.Size));
            if (_onTelevision != glide) return; // It was left, see LeaveFilm.
            _onTelevision = null;
            if (_playback.Active) glide.Move(look, look, 0); else HideVideo();
            glide.Dispose();
        }
        else
        {
            await stage.Darken();
            if (!_playback.Active) return;
            _video.Visibility = Visibility.Visible;
            await Task.Delay(settle);
        }
        if (!_playback.Active || _stage != stage) return;
        _ui.Visibility = Visibility.Collapsed;
        _home.Hide();
        SettleInPlex();
        (_stage, _playback.Behind) = (null, false);
        stage.Leaves();
    }
    private Glide? _onTelevision; // The film, while it is seen in the viewing room.
    private void EndStage() { var was = _stage; _stage = null; was?.Return(); }

    /// <summary>Plays what the party has on, whatever is here now.</summary>
    /// <summary>The id of the Plex server in use, the same for everybody who uses it.</summary>
    internal string? PlexId => Settings.ServerId ?? (Environment.GetEnvironmentVariable("VIBECAST_SERVER") is null || SignsIn ? null : Environment.GetEnvironmentVariable("VIBECAST_SERVER_ID") ?? "dev"); // Two test copies in a party can have different ones.
    /// <summary>What a party has on, in this Plex library. Null when it is not there.</summary>
    internal async Task<PlexItem?> FindForParty(string key) => key.StartsWith("server/", StringComparison.Ordinal)
        ? PartyPlaces.OnServer(key, PlexId) is { } id ? await Server.GetItemAsync(id) : null : await Server.FindForPartyAsync(key);

    /// <param name="still">Whether that is still so, for the host may have chosen another one by now.</param>
    /// <param name="key">What the party calls it.</param>
    internal async Task PlayFor(PlexItem item, bool fromStart, Func<bool> still, string? key = null, long? start = null)
    {
        if (_upkeep.IsOpen) _upkeep.PutAside(); // It would lie over the film, and take the first press.
        if (_playback.Active)
        {
            // Plex is open with a film already, so it goes straight on to this one.
            if (!still()) return;
            _escape.Close();
            await _playback.GoOnWith(item, fromStart, at: start);
            return;
        }
        if (Page is StoreScreen { Showing: true } && !_atHome && _crossing == 0) { _escape.Close(); PlayNow(item, null, fromStart, start); return; } // They have just seen it go into its player.
        // Over the page it was chosen on, the film opens as it does without a party.
        var here = PageStays && _crossing == 0 && !_home.Covering && key is not null && Wanted(PartyPlaces.Plex, key);
        if (!here && (_web.Active || _plugin is not null || _crossing != 0 || _home.Covering)) { await CrossTo(item, fromStart, still, start); return; }
        for (var i = 0; i < 100 && (_home.Moving || _home.Covering || _playback.Ending || _playback.Active) && !_closing; i++) await Task.Delay(50);
        if (!still()) return;
        _escape.Close();
        PlayNow(item, null, fromStart, start);
    }

    /// <summary>What is on now, for the one that starts after this one can't go on. It asks nothing that may take a while.</summary>
    internal Rescue.Place? WasOn()
    {
        _keyLog.Say("NOTHING CAN BE DRAWN ANY MORE, so VibeCast starts again");
        return IsOn();
    }
    /// <summary>What is on now, to come back to it.</summary>
    private Rescue.Place? IsOn()
    {
        if (_playback is { Active: true, Item: { } film }) return new(film.RatingKey, null, null, film.Title, 0); // Plex knows the place.
        if (_web.App is not { } app) return null;
        var seen = Together.Seen;
        return seen.App == app.Id ? new(null, app.Id, seen.Key, Together.SeenTitle, seen.Player.At / 1000.0) : new(null, app.Id, null, null, 0);
    }

    /// <summary>A game saves where it is. The rest keeps its place by itself.</summary>
    internal void SaveAll() { foreach (var page in _stack) page.Close(); }

    /// <summary>After a crash: to what the party has on, which it opens by itself, or to what was on here.</summary>
    private async void GoBack()
    {
        if (!Rescue.TookOver) return;
        _keyLog.Say("This one took over");
        for (var i = 0; i < 80 && Link.Joined && !Together.There && !_closing; i++) await Task.Delay(100);
        if (_closing || !_atHome || _playback.Active) return;
        Together.Restarted();
        if (Together.Party?.Now?.Item is { } on && on.App != PartyItem.Game || Rescue.Was is not { } was) return;
        for (var i = 0; was.Plex is not null && i < 50 && !HasPlex && !_closing; i++) await Task.Delay(100);
        await OpenAgain(was, () => _atHome && !_closing);
    }

    private async Task OpenAgain(Rescue.Place was, Func<bool> still)
    {
        try
        {
            if (was.Plex is { } id)
            {
                if (HasPlex && await Server.GetItemAsync(id) is { } film) await PlayFor(film, false, still);
            }
            else if (WebApp.All.FirstOrDefault(a => a.Id == was.Web) is { } app)
            {
                if (was.Key is not { } key) SwitchTo(app);
                else if (app.Id is "youtube" or "netflix") SwitchTo(app, new WebPlace(app.Id, key, was.Title ?? "", "", null, was.At, 0, 0));
                else SwitchTo(app, null, PartyPlaces.Address(app.Id, key));
            }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { } // It stays at home.
    }

    private bool _starting;
    private TaskCompletionSource? _cut;
    private bool _left;
    internal double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private (Rect Area, ImageSource? Image)? PictureInFocus => _atHome ? _home.Picture : _stack.Count == 0 ? null : _stack.Peek().Picture;

    private ArtCover? _cover;
    private async Task Drift(Task grown, ArtCover? cover)
    {
        await grown;
        if (cover is not null && _cover == cover && !_video.IsVisible) cover.Drift();
    }
    private void Uncover() { _cover?.Dispose(); _cover = null; }

    /// <summary>The film has a picture. A preview that filled the window while it loaded fades into it, and artwork dissolves from the middle out. The film itself is left alone.</summary>
    private async void ShowFilm()
    {
        const int fade = 380, part = 950, settle = 140; // VLC's window is empty for a few frames after it is shown.
        if (_stage is { } stage) { LeaveStage(stage); return; }
        if (_home.Covering) // It comes after the video of another app, see CrossTo.
        {
            var last = Hold();
            _video.Visibility = Visibility.Visible;
            await Task.Delay(settle);
            if (_playback.Active) _home.Hide();
            _ = Unveil(last, 0, fade);
            return;
        }
        _video.Visibility = Visibility.Visible;
        _zoom.Hide();
        if (Preview.Lifted)
        {
            await Task.Delay(settle);
            await Preview.Yield(fade);
            return;
        }
        if (_cover is not { } cover) return;
        await Task.WhenAll(Task.Delay(settle), _grown, cover.Prepare());
        if (_cover != cover) return;
        await cover.Part(part);
        if (_cover == cover) Uncover();
    }
    private Task _grown = Task.CompletedTask;

    private const int FlyMs = 400, RestMs = 0, PartMs = 320, MeltMs = 90;

    /// <summary>The page goes a little further away while a film opens over it, and comes back while one closes.</summary>
    private void Recede(bool back, int ms)
    {
        var page = _atHome ? (FrameworkElement)_home : _ui;
        var size = new ScaleTransform();
        (page.RenderTransform, page.RenderTransformOrigin) = (size, new Point(0.5, 0.5));
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(size, p, back ? 1 : 0.94, ms, back ? 0.94 : 1);
    }
    private void StandStill() => _home.RenderTransform = _ui.RenderTransform = null;

    private (PlexItem Film, long At)? _leftAt; // For the page that comes back.
    private void TellLeft()
    {
        if (_leftAt is not var (film, at)) return;
        _leftAt = null;
        if (_atHome) _home.Left(film, at);
        else if (_stack.Count > 0 && _stack.Peek() is BoardScreen page) page.Left(film, at);
        _root.UpdateLayout();
    }

    /// <summary>The film flies back, standing still, to where it came from. The screen leaves HDR only after that. True when the home page is there.</summary>
    private async Task<bool> LeaveFilm()
    {
        _left = false;
        if (_onTelevision is { } small)
        {
            // Left before it had the window: the room gets dark, and one is at the shelf again.
            if (_stage is { } room) await room.Darken();
            _onTelevision = null;
            HideVideo();
            small.Dispose();
            EndStage();
            _left = true;
            return false;
        }
        if (_closing || WindowState == WindowState.Minimized || !_video.IsVisible) return false;
        _escape.Close();
        Preview.Stop();
        Uncover();
        var all = new Rect(0, 0, ViewSize.Width * Dpi, ViewSize.Height * Dpi);
        var full = new Glide.Look(all, all, 0, 1);
        using var glide = Glide.Take(Handle, _video.Handle, full);
        if (glide is null) return false;
        _left = true;
        _zoom.Clear();
        if (Page is StoreScreen shop && shop.Homes(_playback.Item)) await Settle(shop, new(glide, _playback.Shape, all.Size)); else await FlyBack(glide, full, _playback.Shape);
        HideVideo(); // Before it is given back, or it would flash.
        return _atHome;
    }

    /// <summary>Back to the video store, through its viewing room. Any button ends it at once.</summary>
    private async Task Settle(StoreScreen shop, StoreFilm? film)
    {
        StandStill();
        shop.Expect();
        _ui.Visibility = Visibility.Visible;
        _root.UpdateLayout();
        TellLeft();
        var cut = _cut = new TaskCompletionSource();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
        var home = shop.Home(film);
        await Task.WhenAny(home, cut.Task);
        shop.SkipHome();
        await home;
        if (_cut == cut) _cut = null;
    }

    // A film the party watches goes into the corner with its player. Windows draws its window smaller there, and the film itself knows nothing of it.
    private Glide? _smallFilm;
    private Rect _filmSpot;
    private Size _filmView;
    private const int SmallMs = 450;
    private Glide.Look WholeLook { get { var all = new Rect(0, 0, ViewSize.Width * Dpi, ViewSize.Height * Dpi); return new(all, all, 0, 1); } }
    /// <summary>The picture of the film in the whole window, without what stays black beside it.</summary>
    private Size FilmIn(Rect all) => all.Width / all.Height > _playback.Shape ? new(all.Height * _playback.Shape, all.Height) : new(all.Width, all.Width / _playback.Shape);
    /// <summary>The whole window, but in a very wide one without its black sides, which would go along otherwise.</summary>
    private Glide.Look MovingLook
    {
        get
        {
            var all = WholeLook.Window;
            var w = Math.Min(all.Width, Math.Max(FilmIn(all).Width, all.Height * 16 / 9));
            return new(all, new((all.Width - w) / 2, 0, w, all.Height), 0, 1);
        }
    }
    private Glide.Look SpotLook(Rect part)
    {
        var all = WholeLook.Window;
        var at = new Rect(Math.Round(part.X * all.Width), Math.Round(part.Y * all.Height), Math.Round(part.Width * all.Width), Math.Round(part.Height * all.Height));
        var film = FilmIn(all);
        var k = Math.Min(at.Width / film.Width, at.Height / film.Height); // As large as it fits, whatever the window looks like.
        var (w, h) = (all.Width * k, all.Height * k);
        return new(new Rect(at.X + (at.Width - w) / 2, at.Y + (at.Height - h) / 2, w, h), at, 0, 1);
    }

    /// <summary>Where the border of the corner is, there or around the whole film. Its line is then just outside of what is seen.</summary>
    private Rect Border(Rect part, bool whole)
    {
        var (all, at) = (WholeLook.Window, SpotLook(part).Seen);
        if (whole)
        {
            var film = FilmIn(all);
            var k = Math.Min(at.Width / film.Width, at.Height / film.Height);
            var (w, h) = (at.Width / k, at.Height / k);
            at = new((all.Width - w) / 2, (all.Height - h) / 2, w, h);
            var line = w * PartyCorner.Line / (1 - 2 * PartyCorner.Line);
            at = new(at.X - line, at.Y - line, w + 2 * line, h * (w + 2 * line) / w);
        }
        return new(at.X, at.Y, at.Width, at.Height * PartyCorner.Taller);
    }

    private async Task<bool> ShrinkFilm(bool plain)
    {
        _escape.Close();
        Preview.Stop();
        Uncover();
        if (_playback.Lent is not { } player || (_onTelevision ?? Glide.Take(Handle, _video.Handle, WholeLook)) is not { } glide) return false;
        var from = _onTelevision is null ? null : _stage?.Give();
        (_onTelevision, _stage) = (null, null);
        EnableWindow(_video.Handle, false); // The mouse is for what is under it.
        (_smallFilm, _filmSpot, _filmView, _left) = (glide, Together.Corner.Spot, ViewSize, true);
        _screenWaits |= Settings.HdrToRestore is not null;
        _zoom.Clear();
        Together.TakeFilm(player, _playback.Time.Length, SmallMs + 30);
        if (!plain)
        {
            StandStill();
            if (_atHome) _home.Return(); else _ui.Visibility = Visibility.Visible;
            if (Page is StoreScreen shop) shop.Return(); // It goes on in the corner, so nothing goes back into its box.
            _root.UpdateLayout();
            TellLeft();
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle); // The page is drawn before it comes into view.
        }
        if (_smallFilm != glide) return true;
        var (whole, there) = (Border(_filmSpot, true), Border(_filmSpot, false));
        if (Together.Corner.Item is { } on && Still.Of(Together.Corner.Print(on.Title).Picture) is { } border) glide.Surround(border, whole);
        glide.Around(whole, there, 0, 1, SmallMs, SmallMs / 3);
        glide.Move(from ?? MovingLook, SpotLook(_filmSpot), SmallMs);
        if (!plain) Recede(true, SmallMs);
        Settle(glide, plain);
        return true;
    }

    private async void Settle(Glide glide, bool plain)
    {
        await Task.Delay(SmallMs + 30);
        if (_smallFilm == glide && !_growing && !plain) StandStill();
        await Task.Delay(500); // The border itself has faded in over its picture.
        if (_smallFilm == glide && !_growing) glide.Surround(null, default);
    }

    /// <summary>The window or its corner has another size.</summary>
    internal void PlaceFilm(Rect spot)
    {
        if (_smallFilm is not { } glide || _growing || spot == _filmSpot && ViewSize == _filmView) return;
        (_filmSpot, _filmView) = (spot, ViewSize);
        _video.UpdateLayout();
        glide.Refit();
        var at = SpotLook(spot);
        glide.Move(at, at, 0);
    }

    private bool _growing;
    private async Task<bool> GrowFilm(Glide glide)
    {
        if (_growing) return true;
        _growing = true;
        try
        {
            Preview.Stop();
            glide.Refit();
            // A picture of the border takes its place and grows with the film.
            var (whole, there) = (Border(_filmSpot, true), Border(_filmSpot, false));
            if (Together.Corner.Item is { } on && Still.Of(Together.Corner.Print(on.Title).Picture) is { } border)
            {
                glide.Surround(border, there);
                await Task.Delay(20);
                if (_smallFilm != glide || _closing) return false;
            }
            Together.Corner.Lift();
            glide.Around(there, whole, 1, 0, SmallMs, SmallMs);
            glide.Move(SpotLook(_filmSpot), MovingLook, SmallMs);
            var flying = Task.Delay(SmallMs + 30);
            Recede(false, SmallMs);
            _turn++; // An app that is just opening stays away.
            if (_web.Active || _plugin is not null || _home.Covering) { _atHome = false; GoHome(); } // Under the film, where nobody sees it.
            await flying;
            for (var i = 0; i < 100 && (_web.Active || _plugin is not null || _home.Moving || _home.Covering) && !_closing && _smallFilm == glide; i++) await Task.Delay(30);
            if (_smallFilm != glide || _closing) return false;
            if (!_playback.TakeBack()) { Together.Corner.Close(); return false; }
            _smallFilm = null;
            EnableWindow(_video.Handle, true);
            glide.Dispose();
            _ui.Visibility = Visibility.Collapsed; // Nothing but video is drawn while a film plays.
            _home.Hide();
            SettleInPlex();
            if (_screenWaits && !_playback.IsHdr) _ = Hdr.Off();
            if (_soundWaits) SoundGone();
            (_screenWaits, _soundWaits) = (false, false);
            return true;
        }
        finally { _growing = false; StandStill(); }
    }

    /// <summary>The film in the corner ends.</summary>
    internal void EndFilm()
    {
        if (_smallFilm is not { } glide) return;
        _smallFilm = null;
        HideVideo(); // Before it is given back, or it would flash.
        glide.Dispose();
        EnableWindow(_video.Handle, true);
        _playback.EndSmall();
    }
    [DllImport("user32")] private static extern bool EnableWindow(nint hwnd, bool on);

    private void HideVideo()
    {
        ShowWindow(_video.Handle, 0);
        _video.Visibility = Visibility.Hidden;
    }

    /// <summary>
    /// Shows the page, and brings the still picture of the film to the place it came from. There the page's own picture comes in over it
    /// from the edges to the middle and takes its place. Any button ends it at once.
    /// </summary>
    private async Task FlyBack(Glide glide, Glide.Look full, double shape)
    {
        StandStill();
        var note = _atHome ? new WayHome("a film of the home page") : null;
        if (_atHome && _homePicture is not null) _home.Hold();
        if (_atHome) _home.Return(); else _ui.Visibility = Visibility.Visible;
        if (Page is StoreScreen shop) shop.Reappear();
        _root.UpdateLayout();
        TellLeft(); // Once it has its size again.
        note?.Step("the place");
        var cut = _cut = new TaskCompletionSource();
        // A picture of the home page lies under the film until the page itself is there. Any other page is drawn before it comes into view.
        var covered = _atHome && _homePicture is { } kept && _black is { } black && _home.Sheet is null && glide.Under(kept, full.Window.Size, 1.05, black, 0.45, FlyMs);
        if (covered) UncoverHome(glide, cut); else { await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); await Drawn(); }
        if (_atHome && !covered) _ = _home.Landed();
        note?.Moving();
        var landing = _atHome ? _home.Landing : _stack.Peek() is BoardScreen board ? board.Landing
            : _stack.Peek().Picture is { } p ? (p.Area, (_, _) => null) : null;
        // Without a place of its own on the home page it goes where its app is.
        HomePlace? goal = landing is { } own && InSight(own.Area) ? new(own.Area, 10, own.Print) : _atHome && _home.PlexCard is { } card && InSight(card.Area) ? card : null;
        Dissolve? lid = null;
        if (goal is { } place)
        {
            var to = Dots(place.Area);
            var there = Glide.In(to, full.Window.Size, shape, place.Corner * UiScale * Dpi);
            VlcEngine.Log(FormattableString.Invariant($"home: into {to} as {there}"));
            glide.Move(full, there, FlyMs);
            var flying = Task.Delay(FlyMs + RestMs);
            if (!covered) Recede(true, FlyMs);
            // Windows moves the film, so there is time to draw this meanwhile.
            await Task.Delay(120);
            if (!cut.Task.IsCompleted && place.Picture((int)to.Width, (int)to.Height) is { } print) lid = await Dissolve.Ready(print, (int)to.Width, (int)to.Height, to.Size, false, new(1, 1));
            await Task.WhenAny(flying, cut.Task);
            note?.Shrunk();
            if (!cut.Task.IsCompleted)
            {
                if (lid is not null && glide.Lay(lid, to.TopLeft, false)) await Task.WhenAny(lid.Run(false, PartMs, _ => new(1, 1)), cut.Task);
                if (!cut.Task.IsCompleted)
                {
                    var melt = lid is null ? 220 : MeltMs;
                    glide.Fade(1, 0, melt);
                    await Task.WhenAny(Task.Delay(melt + 20), cut.Task);
                }
            }
        }
        else
        {
            var small = full.Window;
            small.Inflate(-small.Width * 0.06, -small.Height * 0.06);
            glide.Move(full, new(small, small, 10 * UiScale * Dpi, 0), 360);
            if (!covered) Recede(true, 360);
            await Task.WhenAny(Task.Delay(380), cut.Task);
        }
        if (_cut == cut) _cut = null;
        note?.Over();
        StandStill();
        if (lid is not null) { glide.Unlay(); lid.Dispose(); }
    }

    /// <summary>Most of it is on the screen. The page may have changed since the film was opened.</summary>
    private bool InSight(Rect area)
    {
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return false;
        var seen = Rect.Intersect(area, new Rect(ViewSize));
        return !seen.IsEmpty && seen.Width * seen.Height > 0.6 * area.Width * area.Height;
    }

    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);

    /// <summary>The picture in the rows is small. Swaps in a larger one while the film loads.</summary>
    private async void SharpenZoom(PlexItem item)
    {
        if ((item.Type == "episode" ? item.Thumb ?? item.Art : item.Art) is not { } art) return;
        if (await Images.LoadAsync(PlexServer.ImagePath(art, 1920, 1080), 1920, CancellationToken.None) is { } image && _playback.Active) { _zoom.Sharpen(image); _cover?.Sharpen(image); }
    }

    private void OnFinished(string? error)
    {
        if (_closing) return;
        EndStage();
        if (_filmLeft)
        {
            // The home page is there already, and took the film's place.
            (_filmLeft, _left) = (false, false);
            HideVideo();
            return;
        }
        if (_crossing != 0 && _crossing == _turn)
        {
            // Another app comes, and a still picture lies over everything until then. So no page comes back.
            _left = false;
            Preview.Stop();
            Uncover();
            StandStill();
            _zoom.Clear();
            HideVideo();
            return;
        }
        var left = _left;
        _left = false;
        if (left)
        {
            if (_atHome) _home.Reload(); else if (_ui.IsVisible) _stack.Peek().OnShown();
            return;
        }
        _escape.Close();
        Preview.Stop();
        Uncover();
        StandStill();
        _video.Visibility = Visibility.Hidden;
        if (_atHome)
        {
            _zoom.Clear();
            _home.Enter();
            if (error is not null) _home.ShowMessage("Can't play this", error);
            return;
        }
        if (error is null && Page is StoreScreen shop)
        {
            // Its window is black, and so is the store at first.
            _zoom.Clear();
            if (shop.Homes(_playback.Item)) _ = Settle(shop, null); else { _ui.Visibility = Visibility.Visible; shop.Return(); shop.OnShown(); }
            return;
        }
        _ui.Visibility = Visibility.Visible;
        if (error is not null)
        {
            _zoom.Clear();
            Open(new MessageScreen("Can't play this", error, ("OK", Back)));
            return;
        }
        _root.UpdateLayout(); // The page has to be in place to say where the picture goes.
        _ = _zoom.Shrink(_stack.Peek().Picture?.Area, ViewSize, _stack.Peek().PictureBehind, 0.55);
        _stack.Peek().OnShown();
    }
}
