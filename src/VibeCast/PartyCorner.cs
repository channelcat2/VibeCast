using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using LibVLCSharp.Shared;
using VibeCast.Core;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace VibeCast;

/// <summary>
/// What the party watches, small in a corner, for whoever looks around meanwhile. It has a player of its own in a window of its own, so that every
/// page and app under it works as always, also the one the film comes from. Its frame lies over it and takes the clicks.
/// </summary>
public sealed class PartyCorner
{
    internal const double Wide = 512, High = 288, Edge = 40;

    private readonly MainWindow _window;
    private readonly WebShelf _shelf;
    private readonly Window _own;
    private readonly Grid _in = new() { Background = Ui.Background };
    private readonly PartyFrame _frame;
    private readonly TextBlock _said = Ui.Label("", 22, Ui.Dim, maxWidth: Wide - 60);
    private WebHost? _web;
    private VideoHost? _video;
    private MediaPlayer? _player;
    private string? _key;
    private bool _started, _loading, _silent, _ended;
    /// <summary>The page the film was on shows it, for it went on from there without a break.</summary>
    private bool _lent;
    private bool _arrives; // Its frame waits until the film is there.
    private long _length;
    private int _run;

    public PartyItem? Item { get; private set; }
    public bool IsOpen => Item is not null;
    /// <summary>The width it takes at the right edge, for what else wants to be there.</summary>
    internal double Takes => IsOpen ? Wide + Edge : 0;
    /// <summary>And how high it is, with its frame.</summary>
    internal const double Tall = High + PartyFrame.Bar;
    internal Window Window => _own;
    internal Window Frame => _frame.Window;

    internal PartyCorner(MainWindow window, WebShelf shelf)
    {
        (_window, _shelf) = (window, shelf);
        _frame = new(window, Wide, High);
        (_said.HorizontalAlignment, _said.VerticalAlignment, _said.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextAlignment.Center);
        _own = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Focusable = false, Background = Ui.Background, Content = _in,
        };
        _own.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(_own).Handle;
            SetWindowLongPtrW(h, -20, GetWindowLongPtrW(h, -20) | 0x08000000 | 0x80); // Never takes the keyboard, and is no window of its own to switch to.
            EnableWindow(h, false);
            var round = 2;
            _ = DwmSetWindowAttribute(h, 33, ref round, 4); // Windows 10 knows no round corners, and leaves them.
        };
    }

    /// <summary>The film that was on here is the one in the corner, with the same player.</summary>
    internal bool Lent => _lent;
    /// <summary>It is one of Plex, with the player for whole films.</summary>
    internal bool LentFilm => _lent && _player is not null;
    /// <summary>The app whose page plays it, away from everything else. Null when it is in the page in front, which goes on by itself.</summary>
    internal string? LentPage => _lent && _player is null && !_window.Web.SmallInPage ? _window.Web.SmallApp?.Id : null;
    /// <summary>Where the film goes, in parts of the window.</summary>
    internal Rect Spot
    {
        get
        {
            var (s, view, all) = (_window.UiScale, _window.Frame, _window.ViewSize);
            return new((view.Right - (Wide + Edge) * s) / all.Width, (view.Bottom - (Tall + Edge) * s) / all.Height, Wide * s / all.Width, High * s / all.Height);
        }
    }

    /// <summary>Its border as a picture, which goes along while the film moves.</summary>
    internal (string Key, System.Windows.Media.Imaging.BitmapSource Picture) Print(string title) => _frame.Print(title, _window.UiScale * System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX);
    /// <summary>How high the border is in parts of the film's height, and how thick in parts of its width.</summary>
    internal const double Taller = Tall / High, Line = PartyFrame.Line / Wide;
    /// <summary>The film leaves the corner, with the picture of the border around it. The border itself goes at once.</summary>
    internal void Lift() { _arrives = true; _frame.Hide(); }

    /// <summary>Takes over the film that has just gone into the corner by itself.</summary>
    /// <param name="player">For a film of Plex, which is on its way for so many milliseconds.</param>
    internal async void Adopt(PartyItem item, MediaPlayer? player = null, long length = 0, int ms = 0)
    {
        Clear();
        (Item, _lent, _started) = (item, true, true);
        if (player is not null) (_player, _key, _length) = (player, item.Key, length);
        _arrives = ms > 0;
        Reposition();
        Silence();
        if (!_arrives) return;
        var run = _run;
        await Task.Delay(ms);
        if (run != _run) return;
        _arrives = false;
        Reposition();
    }

    /// <summary>The film has gone back to the whole window, with its player.</summary>
    internal void Release()
    {
        if (_silent) { _silent = false; Silence(); }
        if (_lent) _player = null;
        _lent = _bare = false;
        Close();
    }

    /// <summary>The page in the corner goes on to the party's next one. False when it has to be opened anew.</summary>
    internal async Task<bool> GoOn(PartyItem item, long at)
    {
        if (!_lent || _player is not null || Item?.App != item.App || Together.Address(item, at) is not { } url) return false;
        Item = item;
        if (!await _window.Web.SmallGoOn(url)) return false;
        Refresh();
        return true;
    }

    /// <summary>Opens the party's film at this place.</summary>
    internal async Task Open(PartyItem item, long at)
    {
        Clear();
        var run = ++_run;
        Item = item;
        Draw(item);
        Reposition();
        try
        {
            if (item.App == PartyPlaces.Plex) await Film(item, at, run);
            else Page(item, at);
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is VLCException) { if (run == _run) Tell("Picture-in-picture isn't available right now"); }
    }

    // ---- The picture of the title, wherever its film can't be seen ----

    private Viewbox? _card;
    private CancellationTokenSource? _drawing;
    /// <summary>The page has no film to show, so the picture covers its place. A film just taken over is there.</summary>
    private bool _bare;
    private long _without;
    /// <summary>A page that lost its film for so long does not bring it back by itself.</summary>
    private const long GivenUp = 5000;
    /// <summary>The page that went into the corner has no film any more, so the party's film has to be opened anew.</summary>
    internal bool Lost => _lent && _player is null && _bare && Environment.TickCount64 - _without > GivenUp;

    private void Draw(PartyItem item)
    {
        Undraw();
        _drawing = new();
        _card = new Viewbox { Stretch = System.Windows.Media.Stretch.Fill, Child = PartyLook.Thumb(_window, item, Wide, High, 0, _drawing.Token) };
        _in.Children.Insert(0, _card);
    }
    private void Undraw()
    {
        _drawing?.Cancel();
        _drawing = null;
        if (_card is not null) _in.Children.Remove(_card);
        _card = null;
    }

    /// <summary>The website is never what is seen: its page comes into sight with the film, and goes out of sight without it.</summary>
    private void Sees(bool film)
    {
        if (_web is { } web)
        {
            if (film && web.Concealed) web.Reveal(); else if (!film && !web.Concealed) web.Conceal();
            return;
        }
        if (!_lent || _player is not null || _arrives || Item is not { } item) return; // On its way back it is not in the corner any more.
        if (film) _without = 0; else if (_without == 0) _without = Environment.TickCount64;
        // Between two films there is none for a moment, and nothing else is drawn then either.
        if (_bare == !film || !film && Environment.TickCount64 - _without < 500) return;
        _bare = !film;
        if (_bare) Draw(item); else Undraw();
        Reposition();
    }

    private void Tell(string text) { _said.Text = text; if (!_in.Children.Contains(_said)) _in.Children.Insert(_card is null ? 0 : 1, _said); }

    private async Task Film(PartyItem item, long at, int run)
    {
        if (!_window.HasPlex || await _window.FindForParty(item.Key) is not { } found) { if (run == _run) Tell("It is not in the Plex library this VibeCast uses"); return; }
        var full = await _window.Server.GetItemAsync(found.RatingKey);
        if (run != _run) return;
        if (full is null || MediaChoice.Best(full) is not { } choice) { Tell("This title has no playable file"); return; }
        var engine = await _window.Playback.Engine();
        if (run != _run) return;
        _video = new VideoHost();
        _in.Children.Add(_video);
        _own.UpdateLayout();
        var player = _player = new MediaPlayer(engine.Lib) { EnableKeyInput = false, EnableMouseInput = false };
        void On(Action a) => _window.Dispatcher.BeginInvoke(() => { if (run == _run) a(); }); // VLC must never be called back from its own threads.
        player.Playing += (_, _) => On(() => { _started = true; Silence(); });
        player.Buffering += (_, b) => On(() => _loading = b.Cache < 100);
        player.EndReached += (_, _) => On(() => _ended = true);
        player.EncounteredError += (_, _) => On(() => Tell("VLC couldn't play this file"));
        _length = full.Duration;
        using var media = new Media(engine.Lib, new Uri(_window.Server.FileUrl(choice.Part.Key)));
        if (at > 0) media.AddOption(FormattableString.Invariant($":start-time={at / 1000.0:0.###}"));
        var audio = choice.Audio.ToList().FindIndex(s => s.Selected);
        if (audio >= 0) media.AddOption($":audio-track={audio}");
        var sub = choice.SubtitlesInVlc().ToList().FindIndex(s => s.Selected && !s.IsExternal);
        media.AddOption($":sub-track={(sub >= 0 ? sub : 999)}");
        player.Hwnd = _video.Handle;
        _key = item.Key;
        player.Play(media);
    }

    private void Page(PartyItem item, long at)
    {
        if (WebApp.All.FirstOrDefault(a => a.Id == item.App) is not { } app || Together.Address(item, at) is not { } url) { Tell("This VibeCast may need an update for it"); return; }
        _web = new WebHost(_shelf) { Viewer = () => _window.Settings.Now, MayFocus = () => false, Subtitles = _window.Settings.Subtitles, OnlyFilm = true };
        _web.Failed += _ => Tell("Picture-in-picture isn't available right now");
        _web.NotLoaded += () => Tell($"{app.Name} isn't responding");
        _in.Children.Add(_web);
        _own.UpdateLayout();
        _web.Refused += (_, _, _) => Tell($"{app.Name} won't play this here");
        _web.Open(app, true, url); // Beside its place until the film can be seen.
    }

    /// <summary>What it shows now, for keeping it in step.</summary>
    internal async Task<Seen> Now()
    {
        if (Item is not { } item) return default;
        if (_player is { } p)
            return new(PartyPlaces.Plex, _key, new(_started, p.State == VLCState.Paused, Math.Max(0, p.Time), _loading && p.State != VLCState.Paused), p.Length > 0 ? p.Length : _length, _ended || p.State == VLCState.Ended);
        var run = _run;
        var seen = _web is { } page && await page.HasFilm();
        if (run != _run) return default;
        if (_web is not null) Sees(seen);
        var (guest, more) = (!_window.Together.Host, _window.Together.Party?.Next() is not null);
        if ((_lent ? await _window.Web.SmallNow(guest, more) : _web is { } w ? await w.FilmNow(guest: guest, more: more) : null) is not { } f || Item != item) { if (run == _run && _lent) Sees(false); return default; }
        if (_lent) Sees(true);
        if (!_started) { _started = true; _web?.Silence(_silent); }
        return new(f.App, f.Key, f.Player with { Ready = !f.Fixed }, f.Length, f.Ended);
    }

    /// <summary>A page runs a little faster or slower for a moment, by so many thousandths.</summary>
    internal void Pace(int rate) { if (_lent && _player is null) _window.Web.PaceSmall(rate); _web?.Pace(rate); }

    internal void Put(bool paused, long at, bool stay = false)
    {
        if (_lent && _player is null) _window.Web.PutSmall(paused, stay ? null : at);
        _web?.Put(paused, stay ? null : at);
        if (_player is not { } p || !_started) return;
        if (!stay && Math.Abs(p.Time - at) > 300) p.Time = at;
        if (paused != (p.State == VLCState.Paused)) p.SetPause(paused);
    }

    /// <summary>Somebody came or went, or the page behind it is another.</summary>
    internal void Refresh() { if (Item is { } i && (_lent || _own.IsVisible)) { _frame.Fill(i.Title); if (_lent && _player is null) _window.Web.RaiseSmall(); } }

    /// <summary>Whether something in front has the sound.</summary>
    internal bool Silent { get => _silent; set { if (_silent == value) return; _silent = value; Silence(); } }

    private int _track = -1;
    private void Silence()
    {
        if (_lent && _player is null) _window.Web.SilenceSmall(_silent);
        _web?.Silence(_silent);
        if (_player is not { } p || !_started) return;
        // Dolby goes to the receiver as it is, where no volume counts, so the track itself is taken away.
        if (_silent) { if (p.AudioTrack >= 0) _track = p.AudioTrack; p.SetAudioTrack(-1); }
        else if (_track >= 0) p.SetAudioTrack(_track);
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        if (_window.WindowState == WindowState.Minimized) { _own.Hide(); _frame.Hide(); return; }
        var (s, view) = (_window.UiScale, _window.Frame);
        var at = _window.PointAt(view.Right - (Wide + Edge) * s, view.Bottom - (Tall + Edge) * s);
        if (_lent && _bare) _window.Web.PlaceSmall(Spot); // Under the picture.
        if (_lent && !_bare) { _own.Hide(); if (_player is null) _window.Web.PlaceSmall(Spot); else _window.PlaceFilm(Spot); }
        else
        {
            (_own.Left, _own.Top, _own.Width, _own.Height) = (at.X, at.Y, Wide * s, High * s);
            _own.Owner ??= _window;
            if (!_own.IsVisible) _own.Show();
        }
        if (_arrives) return;
        _frame.Fill(Item!.Title);
        _frame.ShowAt(at, Wide * s, Tall * s, s);
    }

    private void Clear()
    {
        _run++;
        if (_lent && _player is not null) { _player = null; _window.EndFilm(); }
        else if (_lent) _window.Web.EndSmall();
        _lent = _arrives = _bare = false;
        _without = 0;
        Undraw();
        (Item, _key, _started, _loading, _ended, _length, _track) = (null, null, false, false, false, 0, -1);
        var (web, video, player) = (_web, _video, _player);
        (_web, _video, _player) = (null, null, null);
        _in.Children.Remove(_said);
        // Stopping waits for VLC's own window thread, so it must not hold up this one. Its window stays for that long.
        if (player is not null) _ = End(player, video!);
        if (web is not null) _ = End(web);
    }

    private async Task End(MediaPlayer player, VideoHost video)
    {
        video.Visibility = Visibility.Hidden;
        await Task.Run(() => { player.Stop(); player.Dispose(); });
        _in.Children.Remove(video);
        video.Dispose();
    }

    private async Task End(WebHost web)
    {
        web.Silence(true);
        await web.Shutdown();
        _in.Children.Remove(web);
    }

    /// <summary>It plays a film that only a protected player shows, which must not be ended with that of another page.</summary>
    internal bool Protected => (_web is not null || _lent && _player is null) && Item?.App != "youtube";

    public void Close()
    {
        if (!IsOpen) return;
        Clear();
        _own.Hide();
        _frame.Hide();
        _window.CornerClosed();
    }

    /// <summary>VibeCast is closing.</summary>
    internal async Task Shutdown()
    {
        if (_lent) _player = null; // It belongs to the big player, which ends it.
        var (web, video, player) = (_web, _video, _player);
        (_web, _video, _player, Item) = (null, null, null, null);
        _run++;
        _own.Hide();
        _frame.Hide();
        if (player is not null) await End(player, video!);
        if (web is not null) await End(web);
    }

#if DEBUG
    /// <summary>The page in here, for checks.</summary>
    internal WebHost? Web => _web;
#endif
    internal string Describe() => $"corner open={IsOpen} {(_lent ? "lent " : "")}{Item?.App} started={_started} picture={_card is not null && (_bare || _web?.Concealed == true)} silent={_silent} at={_player?.Time} said={(_in.Children.Contains(_said) ? _said.Text : "")}";

    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
    [DllImport("user32")] private static extern bool EnableWindow(nint window, bool on);
    [DllImport("user32")] private static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
}
