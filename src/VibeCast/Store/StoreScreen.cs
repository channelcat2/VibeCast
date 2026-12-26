using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The app Video store: one walks along the shelves of a rental store that is stocked with one's own library, takes a box in the hand, turns it around,
/// and plays it. <see cref="StoreScene"/> draws it.
/// </summary>
internal sealed class StoreScreen : Screen
{
    public const string AppId = "store";
    public static readonly Look Card = new("Video store", "Browse your library on the shelves", Look.Rgb(0x2A1440), Look.Rgb(0xEE6A55), Look.Rgb(0xF6B23C),
        [("M3 4h18a1 1 0 0 1 1 1v14a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1zm1.5 3v7h15V7zm3.5 1.4a2.1 2.1 0 1 1 0 4.2 2.1 2.1 0 0 1 0-4.2zm8 0a2.1 2.1 0 1 1 0 4.2 2.1 2.1 0 0 1 0-4.2zM6 16v2h12v-2z", 1)]);

    private readonly MainWindow _window;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Grid _wide = new() { Background = Brushes.Black };
    private StoreView? _view;
    private StoreScene? _scene;
    private StoreLibrary? _library;
    private StorePlan? _plan;
    private int _at = -1, _opening;
    private string? _from; // The host whose store this is, or null.
    private StoreShare? _share;
    private ILookup<string, int>? _spots;
    private bool _taken, _closed, _over;
    // Walking freely: one does so now, and looks at a box in reach. Otherwise one stands before a shelf, and the arrows go from box to box.
    private bool _walks, _aimed, _led;
    private int _goes;
    private StoreBy _by;
    private readonly StoreLegs _legs;
    private StoreFloor? _floor;
    private PlexItem? _full;
    private double _scale;
    private readonly CancellationTokenSource _end = new();
    private readonly TextBlock _note = Ui.Label("Opening the store…", 30, Ui.Dim);

    public StoreScreen(MainWindow window)
    {
        _window = window;
        Background = Brushes.Black;
        Children.Add(_wide);
        (_note.HorizontalAlignment, _note.VerticalAlignment, _note.TextAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextAlignment.Center);
        Children.Add(_note);
        _legs = new() { Sticks = () => _over ? default : (window.Pads.Stick, Controllers.Right is var r ? new(r.X, r.Y) : default, Math.Max(0, r.Zoom)) };
        _tick.Tick += (_, _) => Watch();
        window.Deactivated += Away;
        IsVisibleChanged += (_, _) => { _tick.IsEnabled = IsVisible && !_closed; Watch(); };
        InHand.While(this, Hints);
        _ = Open();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // On a wide screen the store goes on beside the page.
        if (e.Property == Middle.BesideProperty && _wide is not null) _wide.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    // ---- Coming and going ----

    private async Task Open()
    {
        var turn = ++_opening;
        _from = _window.Shop.Host;
        (_share, _library) = (null, null);
        if (_from is { } host)
        {
            Say($"Opening {_window.Together.Name(host)}'s store…");
            var share = await _window.Shop.Get(_end.Token);
            if (_closed || turn != _opening) return;
            if (share is not null) { _share = share; Build(share.Sections); return; }
        }
        // Without a party, and when the host has none or doesn't answer, one's own.
        if (!_window.HasPlex) { Say(_from is null ? "Sign in to Plex to stock the store with your library." : $"{_window.Together.Name(_from)}'s store isn't available. Sign in to Plex to browse your own library."); return; }
        try
        {
            Say("Opening the store…");
            var library = await StoreLibrary.Get(_window.Server, _window.PlexId + "|" + _window.PlexAccountName);
            if (_closed || turn != _opening) return;
            if (library.Sections.Count == 0) { Say("There are no films or series in your Plex library yet."); return; }
            _library = library;
            _window.Shop.Renew(library);
            // In a party the shelves are the same for everybody, so what somebody is in the middle of has no place there.
            Build(_window.Together.Party is null ? library.Sections : StoreShare.Of(_window.PlexId ?? "", library.Sections).Sections is { Count: > 0 } s ? s : library.Sections);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { StoreLibrary.Forget(); Say("Plex isn't responding. Try again in a moment."); }
    }

    private void Say(string text) { _note.Text = text; _note.Foreground = Ui.Text; }

    /// <summary>Whose Plex server the boxes are from. The numbers of the titles only count there.</summary>
    private string Server => _share?.Server ?? _window.PlexId ?? "";
    /// <summary>The boxes are from the server that is used here too.</summary>
    private bool Ours => _share is null || _window.HasPlex && _share.Server == _window.PlexId;

    private async void Build(IReadOnlyList<StoreSection> sections)
    {
        var turn = _opening;
        var plan = await Task.Run(() => new StorePlan(sections));
        if (_closed || turn != _opening) return;
        (_plan, _at) = (plan, -1);
        _spots = plan.Places.Index().ToLookup(p => sections[p.Item.Section].Titles[p.Item.Title].Id, p => p.Index);
        _view = new StoreView();
        _view.Moved += OnMouse;
        _view.Clicked += OnClick;
        // Pulled like a picture, or turned like a head.
        _view.Pulled += (x, y) => { if (_taken || _over) return; _legs.Turn(-x * 0.85f, -y * 0.85f); };
        _view.Looked += (x, y) => { if (_taken || _over) return; _legs.Turn(x * 2.4f, y * 2.4f); };
        _view.Lost += () => _legs.Rest();
        _view.RightClicked += () => _window.Dispatch(Nav.Menu);
        _view.Wheel += d => { if (_taken) Turn(d > 0 ? -1 : 1); else Choose(d > 0 ? -1 : 1, 0); };
        _wide.Children.Add(_view);
        _wide.UpdateLayout();
        _floor = new StoreFloor(plan);
        _scene = new StoreScene(_view.Handle, _plan, Loader(), _legs, line => PluginManager.Log(AppId, line));
        _scene.Walked += (by, goes) => Dispatcher.BeginInvoke(() => OnWalked(by, goes));
        _scene.Aimed += (place, goes) => Dispatcher.BeginInvoke(() => OnAimed(place, goes));
        _scene.Met += goes => Dispatcher.BeginInvoke(() => OnMet(goes));
        _scene.Whole += () => Dispatcher.BeginInvoke(() => OnOpen(false));
        _scene.Filled += () => Dispatcher.BeginInvoke(() => _stage?.Filled.TrySetResult());
        _scene.Black += () => Dispatcher.BeginInvoke(() => OnOpen(true));
        _scene.Broken += () => Dispatcher.BeginInvoke(() => { if (_closed) return; _wide.Children.Clear(); _scene?.Dispose(); (_scene, _view) = (null, null); Say("The store can't be shown on this graphics card."); });
        _scene.Start();
        // One comes in through the door.
        (_at, _walks, _aimed) = (0, true, false);
        _scene.Enter();
        Report();
        Hints();
        Watch();
    }

    /// <summary>Posters come from one's own server, or from the shelves of the host.</summary>
    private StorePosterLoad Loader()
    {
        if (Ours) { var images = _window.Images; return (poster, w, h, ct) => images.LoadAsync(PlexServer.ImagePath(poster, w, h), 0, ct, false); }
        var titles = _share!.Sections.SelectMany(s => s.Titles).Where(t => t.Poster is not null).DistinctBy(t => t.Poster).ToDictionary(t => t.Poster!, t => t.Id);
        return async (poster, w, _, ct) => titles.TryGetValue(poster, out var id) ? await _window.Shop.Poster(id, w, ct).ConfigureAwait(false) : null;
    }

    /// <summary>The party has another host, or the person here came to one or left it.</summary>
    private void Again()
    {
        if (_taken) (_taken, _full) = (false, null);
        (_walks, _aimed, _goes) = (false, false, 0);
        Free();
        _scene?.Dispose();
        _wide.Children.Clear();
        _view?.Dispose();
        (_scene, _view, _plan, _others, _at) = (null, null, null, [], -1);
        _ = Open();
    }

    // ---- The others ----

    private List<StorePerson> _others = [];

    /// <summary>Everybody of the party who is in the same store.</summary>
    private void Meet()
    {
        if (_scene is null || _spots is null) return;
        var all = _window.Shop.Others(Server).Select(o => new StorePerson(o.Who.Id, Avatar.LookOf(o.Who.Avatar, o.Who.Face), o.Who.Colour, o.Who.Name, PlaceOf(o.Section, o.Title), o.Held, o.Sees.Title ?? "", o.Walks)).Where(p => p.Place >= 0 || p.Pose is not null).ToList();
        if (all.SequenceEqual(_others)) return;
        _others = all;
        _scene.Invite(all);
    }

    /// <summary>Where a title stands here: in that section, or else anywhere. -1 when it doesn't.</summary>
    private int PlaceOf(int section, string title)
    {
        var name = section >= 0 && section < _plan!.Sections.Count ? section : -1;
        var all = _spots![title];
        return all.Any() ? all.OrderBy(i => _plan!.Places[i].Section == name ? 0 : 1).First() : -1;
    }

    /// <summary>For the others: where the person here is, and whether they have the box in their hand.</summary>
    private void Report() { if (_stage is { By: not null }) return; if (_scene is not null && _at >= 0) _window.Link.Browses(StoreParty.At(Server, _plan!.Places[_at].Section, Title(_at), Section(_at).Name, _taken, _walks && !_taken ? _scene.Pose : null, _stage is { All: true })); }

    /// <summary>Goes to the box that the host looks at. False when it isn't here.</summary>
    internal bool Follow(Browsing sees)
    {
        if (_scene is null || _plan is null || _spots is null || StoreParty.Read(sees, Server) is not { } at) return false;
        if (_stage is not null || _home is not null || sees.Place == StoreShow.Place) return true; // See Join.
        // While they walk freely, one sees through their eyes.
        if (at.Walks is { } pose)
        {
            if (_taken) Take(false);
            _scene.Lead(pose);
            return true;
        }
        if (PlaceOf(at.Section, at.Title) is not (>= 0 and var place)) return false;
        if (at.Held && _walks && InReach(place)) { if (_taken && _at != place) Take(false); (_at, _aimed) = (place, true); }
        else if (place != _at || _walks && !_taken) Go(place);
        if (at.Held != _taken) Take(at.Held);
        return true;
    }

    /// <summary>Whether somebody sees it, and how large it is.</summary>
    private void Watch()
    {
        if (IsVisible && !_closed && _from != _window.Shop.Host && _window.PagesVisible && _window.Page == this && _stage is null && _home is null) { Again(); return; }
        if (_played is not null && _home is null && _window.PagesVisible) Return(); // The film went somewhere else, so nobody saw it go back into its box.
        Meet();
        Join();
        if (_scene is null || _view is null) return;
        var together = _window.Together;
        if (_led != together.Steers) { _led = together.Steers; Hints(); }
        _over = !(_window.PagesVisible && _window.KeyPage == this) || together.Quick.IsOpen || together.Talk.IsOpen || together.Aim.IsOn || _window.Saver is { On: true };
        if (_over || _taken) Free();
        _window.Pads.StickFree = !_over && !_taken && !_closed && IsVisible;
        if (_walks)
        {
            if (!_over && !_legs.Idle(Environment.TickCount64)) _window.Used();
            Report();
        }
        _scene.Visible = IsVisible && !_closed && (_window.PagesVisible || Opened || _home is not null || _early) && _window.Page == this;
        if (_window.PagesVisible) _early = false;
        var scale = _view.ActualHeight * _window.UiScale * VisualTreeHelper.GetDpi(this).DpiScaleX / 1080;
        if (Math.Abs(scale - _scale) < 0.002 || scale < 0.05) return;
        _scale = scale;
        Tell();
        if (_taken) Beside();
        Hints();
    }

    public override void OnShown() { _scene?.Veil(false); Watch(); }

    /// <summary>It gets dark for a moment before another page comes, which would be there with a jump otherwise.</summary>
    private async void Under(Action open)
    {
        if (_scene is null || _veils) return;
        _veils = true;
        _scene.Veil(true);
        await Task.Delay(150);
        _veils = false;
        if (_closed) return;
        if (_window.Page == this && _window.PagesVisible) open();
        if (_window.Page == this) _scene?.Veil(false);
    }
    private bool _veils;

    /// <summary>The box in the hand, where a film goes back to that was not in the viewing room.</summary>
    public override (Rect Area, ImageSource? Image)? Picture
    {
        get
        {
            if (!_taken || _view is null || _scene?.Held() is not { } at || !_view.IsVisible) return null;
            at.Scale(_view.ActualWidth, _view.ActualHeight);
            return (_view.TransformToAncestor(_window.Root).TransformBounds(at), null);
        }
    }

    /// <summary>Gets dark before a film opens that doesn't go to the viewing room.</summary>
    internal async Task Dim() { if (_scene is null) return; _scene.Veil(true); await Task.Delay(150); }
    /// <summary>There again behind the film, which is on its way back.</summary>
    internal void Reappear() { _early = true; _scene?.Veil(false); Watch(); }

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        if (_stage is not null) { _stage = null; _window.Playback.Unready(); }
        if (_window.Link.Said?.App == AppId) _window.Link.Browses(null);
        _tick.Stop();
        _end.Cancel();
        _window.Deactivated -= Away;
        _window.Pads.StickFree = false;
        Free();
        // The one who draws has to be done before its window goes.
        _scene?.Dispose();
        _wide.Children.Clear();
        _view?.Dispose();
        (_scene, _view) = (null, null);
    }

    // ---- The viewing room ----

    /// <param name="By">Who has chosen it, or null for whoever is here.</param>
    /// <param name="All">The others in the store see it too.</param>
    private sealed record Stage(int Place, string? By, bool All)
    {
        /// <summary>What begins the film. A guest waits for the one who has chosen it.</summary>
        public Action? Go;
        /// <summary>Which episode it is.</summary>
        public string? Part;
        public bool Open, Ends;
        public long OpenAt;
        /// <summary>When it began, and when the button was last pressed that doesn't wait.</summary>
        public long Since = Environment.TickCount64, Pressed = Environment.TickCount64;
        /// <summary>The film is on the television, and then in the whole window.</summary>
        public StoreFilm? Film;
        /// <summary>Who sat there, and sits there again afterwards.</summary>
        public List<StoreGuest> Guests = [];
        public readonly TaskCompletionSource Filled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Dark = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private Stage? _stage;
    private long _seen; // The one of somebody else that began then was seen, or left.
    private const int WaitMs = 12_000;

    internal bool Showing => _stage is not null;
    /// <summary>The film can take over from here.</summary>
    internal bool Opened => _stage is { Open: true };

    /// <summary>It is the box in the hand, or an episode of it.</summary>
    internal bool Has(PlexItem? item) => _taken && _at >= 0 && _scene is not null && item is not null
        && (Ours && Title(_at).Id is var id && (item.RatingKey == id || item.GrandparentRatingKey == id) || _full is { } full && (item.RatingKey == full.RatingKey || item.GrandparentRatingKey == full.RatingKey));

    /// <summary>Takes it to the viewing room first. False when it can begin now.</summary>
    internal bool Stages(PlexItem? item, bool all, Action go)
    {
        if (_closed || _scene is null) return false;
        if (_home is not null || _played is not null) Return(); // Something else begins already.
        if (_stage is { } on)
        {
            if (on.Open) return false;
            if (on.By is null && !Has(item)) { Return(); return false; } // The party has something else on.
            // Whoever has chosen it goes on already. When that is only a moment ahead, this one still sees all of it.
            on.Go = go;
            if (_scene.Left < 2) return true;
            on.Ends = true;
            _scene.Darken();
            return true;
        }
        if (!_window.Settings.StoreShow) return false;
        if (!_scene.Runs || (item is null ? !_taken : !Has(item)))
        {
            Log($"no viewing room for {(item is null ? "what was chosen" : $"a {item.Type}")}: the store {(_scene.Runs ? "draws" : "doesn't draw")}, a box is {(_taken ? "" : "not ")}in the hand");
            return false;
        }
        Show(new(_at, null, all && _window.Together.Party is not null) { Go = go, Part = item?.Type == "episode" ? item.DisplaySubtitle : null }, 0);
        if (item is not null) Prepare(item);
        return true;
    }

    private static void Log(string line) => PluginManager.Log(AppId, line);

    /// <summary>The screen changes to what the film needs while it is dark, between the store and the room. A real one is black for some seconds then, and nobody would see the room.</summary>
    private async void Prepare(PlexItem film)
    {
        var scene = _scene;
        scene?.Hold(true);
        await Task.WhenAny(_window.Playback.Ready(_window.Server, film), Task.Delay(ScreenMs));
        scene?.Hold(false);
    }
    private const int ScreenMs = 7000;

    private void Show(Stage stage, float late)
    {
        _stage = stage;
        Free();
        if (stage.All) stage.Guests = Guests();
        _scene!.Show(new(stage.Place, stage.Guests, late));
        Report();
        Hints();
        Now();
        Menu();

        async void Now()
        {
            var words = await StoreWords.Showing(Title(stage.Place), stage.All ? stage.By ?? _window.Together.Who(_window.Together.Me)?.Name : null, stage.Part, Math.Max(_scale, 0.3));
            if (_stage == stage) _scene?.Say(StoreText.Show, words);
        }
        async void Menu()
        {
            if (_plan!.Formats[stage.Place].Tape) return;
            try
            {
                var full = _full ?? await Mine(Title(stage.Place));
                if (full?.Art is not { } a || await _window.Images.LoadAsync(PlexServer.ImagePath(a, 1280, 720), 0, _end.Token, false) is not { } art) return;
                var pixels = await Task.Run(() => StorePictures.Pixels(art, 1280, 720));
                if (_stage == stage && pixels is not null) _scene?.Backdrop(new(pixels, 1280, 720));
            }
            catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
        }
    }

    /// <summary>Everybody of the party who is in this store, in the same order for all of them, and those who take part with their phone. Nobody when one is alone.</summary>
    private List<StoreGuest> Guests()
    {
        var together = _window.Together;
        if (together.Party is not { } party) return [];
        var here = _window.Shop.Others(Server).Select(o => o.Who.Id).Append(together.Me).ToHashSet();
        var all = party.Members.Where(here.Contains).Select(together.Who).OfType<Person>()
            .Concat((party.Phones ?? []).Where(p => p is { Of: null, Online: true }).Select(p => together.Who(p.Id)).OfType<Person>()).DistinctBy(p => p.Id).ToList();
        return all.Count < 2 ? [] : [.. all.Take(12).Select(p => new StoreGuest(p.Id, Avatar.LookOf(p.Avatar, p.Face), p.Colour))];
    }

    /// <summary>Somebody else in the store has chosen a film for everybody, or has thought better of it.</summary>
    private void Join()
    {
        var together = _window.Together;
        if (_stage is { } on)
        {
            if (on.Open && Environment.TickCount64 - on.OpenAt > WaitMs && !_window.Playback.Active) { Return(); return; } // It never came.
            if (on.By is not null && _window.Shop.Others(Server).FirstOrDefault(o => o.Who.Name == on.By) is { Sees: { } sees } && sees.Place != StoreShow.Place && together.Party?.Now is null) Return();
            return;
        }
        if (_over || _scene is not { Runs: true } || !_window.Settings.StoreShow || together.Party is not { Apart: false } || together.Time is not { } now) return;
        foreach (var o in _window.Shop.Others(Server))
        {
            if (o.Sees.Place != StoreShow.Place || o.Sees.Since <= _seen || PlaceOf(o.Section, o.Title) is not (>= 0 and var place)) continue;
            _seen = o.Sees.Since;
            if (!new StoreShow(_plan!.Formats[place].Medium, 2).Joins(o.Sees.Since, now)) continue;
            Begin(place, o.Who.Name, Math.Max(0, (now - o.Sees.Since) / 1000f));
            return;
        }
    }

    private async void Begin(int place, string by, float late)
    {
        // The box is put into their hand too, so that it has its pictures.
        if (_taken && _at != place) Take(false);
        (_at, _aimed) = (place, true);
        Take(true);
        var stage = new Stage(place, by, true);
        Show(stage, late);
        try { if (Title(place) is { Series: false } film && await Mine(film) is { } mine && _stage == stage) Prepare(mine); }
        catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
    }

    /// <summary>The picture of the television fills the window, or all is dark because somebody didn't want to wait.</summary>
    private void OnOpen(bool dark)
    {
        if (_home is { } home) { if (dark) home.TrySetResult(); return; }
        if (_closed || _stage is not { } on) return;
        if (dark) on.Dark.TrySetResult();
        if (on.Open || dark && !on.Ends) return;
        Log(FormattableString.Invariant($"viewing room: {StoreWords.Kind(_plan!.Formats[on.Place].Medium)}, {(on.Ends ? on.Go is not null && on.By is null ? "skipped" : "ended early" : "whole")} after {(Environment.TickCount64 - on.Since) / 1000.0:0.0} s"));
        (on.Open, on.OpenAt) = (true, Environment.TickCount64);
        Hints();
        var go = on.Go;
        on.Go = null;
        go?.Invoke();
    }

    /// <summary>The film can be seen on the television, for nobody has skipped it.</summary>
    internal bool Airs => _scene is not null && _stage is { Open: true, Ends: false };

    /// <summary>The film plays on the television, and then the view moves in until it fills the window.</summary>
    internal async Task Play(StoreFilm film)
    {
        if (_scene is null || _stage is not { } on) return;
        on.Film = film;
        _scene.Plays(film);
        await Task.WhenAny(on.Filled.Task, on.Dark.Task, Task.Delay(9000));
        film.Let();
    }

    /// <summary>The film goes somewhere else from the television. Where it is seen now.</summary>
    internal Glide.Look? Give() => _stage?.Film?.Let();

    /// <summary>Somebody doesn't want to wait until the film fills the window.</summary>
    internal void Hurry() => _scene?.Hurry();

    /// <summary>The film has the whole window now. The room waits for its end, with the box still in the hand.</summary>
    internal void Leaves()
    {
        if (_stage is not { } on) return;
        (_stage, _played) = (null, on);
        _scene?.Say(StoreText.Show, null);
        Watch();
        Report();
    }
    private Stage? _played;
    private TaskCompletionSource? _home;
    private bool _early;

    /// <summary>It can go back into its box where one sees it.</summary>
    internal bool Homes(PlexItem? film) => !_closed && _scene is not null && _played is { } on && _taken && _at == on.Place && _window.Settings.StoreShow && Has(film);

    /// <summary>The page comes into view, and nobody is at the shelf yet. <see cref="Home"/> has to follow.</summary>
    internal void Expect() => _home = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Out of the television, back into the box, and to the shelf. Any button goes there at once.</summary>
    /// <param name="film">Null when it has ended, and the room comes out of the dark.</param>
    internal async Task Home(StoreFilm? film)
    {
        if (_played is not { } on || _home is not { } home || _scene is null) return;
        var there = _window.Together.Party is null ? [] : on.Guests.Where(g => _window.Together.Who(g.Key) is not null).ToList();
        _scene.Show(new(on.Place, there.Count < 2 ? [] : there, 0, true, film));
        Hints();
        Watch();
        await Task.WhenAny(home.Task, Task.Delay(8000));
        film?.Let();
        if (_home == home) Return();
    }
    internal void SkipHome() { if (_home is not null) _scene?.Darken(); }

    /// <summary>The film is there.</summary>
    internal async Task Darken()
    {
        if (_scene is null || _stage is not { } on) return;
        _scene.Darken();
        await Task.WhenAny(on.Dark.Task, Task.Delay(1000));
    }

    /// <summary>Back to the shelf.</summary>
    internal void Return()
    {
        if (_stage is null && _played is null) return;
        if (_stage is not null) _window.Playback.Unready();
        _home?.TrySetResult();
        var puts = _taken;
        _early = _home is not null || _window.Playback.Ending; // The player still lets go of the film. Nobody has to wait in the dark for that.
        (_stage, _played, _home) = (null, null, null);
        if (_closed) return;
        _taken = false;
        _walks = false;
        _goes++;
        _scene?.Go(_at);
        _scene?.Return(puts);
        _scene?.Say(StoreText.Show, null);
        Watch();
        Tell();
        Hints();
        Report();
    }

    /// <summary>In the viewing room there is only one thing to do. Who has chosen the film can begin it at once.</summary>
    private void OnStage(Nav key)
    {
        if (_stage is not { } on) return;
        if (key == Nav.Back) { if (!on.Open || on.By is not null) Return(); return; }
        if (key is not (Nav.Select or Nav.PlayPause or Nav.Play) ) return;
        // A button that is still held, or pressed twice, is no wish to skip.
        var (now, before) = (Environment.TickCount64, on.Pressed);
        on.Pressed = now;
        if (now - before < 600) return;
        if (on.Open) { if (!on.Ends) Hurry(); return; }
        if (on.By is not null || on.Ends) return;
        on.Ends = true;
        _scene?.Darken();
    }

    // ---- Which box ----

    private StoreTitle Title(int place) => _plan!.Sections[_plan.Places[place].Section].Titles[_plan.Places[place].Title];
    private StoreSection Section(int place) => _plan!.Sections[_plan.Places[place].Section];

    private void Go(int place)
    {
        if (_plan is null || place < 0 || place >= _plan.Places.Count) return;
        if (_taken) Take(false);
        (_at, _walks, _aimed) = (place, false, false);
        _goes++;
        _scene?.Go(place);
        Free();
        Hints();
        Tell();
        Report();
    }

    private bool Step(int right, int down)
    {
        if (_plan is null || _plan.Step(_at, right, down) is not { } to) return false;
        Go(to);
        return true;
    }

    private void Jump(int by)
    {
        var now = _plan!.Places[_at].Section;
        // In the middle of a section, back goes to its beginning first.
        if (by < 0 && _at != _plan.First(now)) { Go(_plan.First(now)); return; }
        // In the order in which one passes them.
        var order = _plan.Places.Index().GroupBy(p => p.Item.Section).OrderBy(g => g.Min(p => p.Item.Face * 1000 + p.Item.Column)).Select(g => g.Key).ToList();
        Go(_plan.First(order[(order.IndexOf(now) + by + order.Count) % order.Count]));
    }

    private void Take(bool on)
    {
        if (_scene is null || _at < 0 || _taken == on) return;
        _taken = on;
        _scene.Take(on, _at);
        if (on) Free();
        _window.Pads.StickFree = !_over && !on;
        Hints();
        Report();
        if (!on) return;
        _full = null;
        Beside();
        _ = Fill(_at);
    }

    /// <summary>The large pictures of the box in the hand, and what there is to read about it.</summary>
    private async Task Fill(int place)
    {
        var title = Title(place);
        bool Gone() => _closed || !_taken || _at != place;
        try
        {
            var front = Front();
            // Its sides take their colour from the picture. When that takes long, they get another one until then.
            await Task.WhenAny(front, Task.Delay(500, _end.Token));
            if (Gone()) return;
            var early = front.IsCompleted;
            var tone = early ? await front : null;
            await Side(tone);
            if (!early && await front is { } late && !Gone()) await Side(late);
        }
        catch (OperationCanceledException) { }

        async Task<Vector3?> Front()
        {
            var picture = title.Poster is { } poster ? await Loader()(poster, StoreWords.HeldWide, StoreWords.HeldHigh, _end.Token) : null;
            if (Gone()) return null;
            var pixels = await Task.Run(() => picture is not null ? StorePictures.Pixels(picture, StoreWords.HeldWide, StoreWords.HeldHigh) : StoreWords.Cover(title, StoreWords.HeldWide, StoreWords.HeldHigh));
            if (pixels is null) return null;
            var tone = StorePictures.ToneOf(pixels);
            _scene?.Dress(place, new(pixels, StoreWords.HeldWide, StoreWords.HeldHigh), null, null, tone);
            return tone;
        }

        async Task Side(Vector3? tone)
        {
            var (format, c) = (_plan!.Formats[place], tone is { } t ? StoreWords.Shown(t) : StoreWords.Sleeve(title.Id));
            _scene?.Dress(place, null, await StoreWords.Back(title, format, c, null, null), await StoreWords.Side(title, format, c));
            PlexItem? full = null;
            try { full = await Mine(title); }
            catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
            if (Gone() || full is null) return;
            _full = full;
            Beside();
            if (full.Type == "movie") _window.LookAhead(full);
            var art = full.Art is { } a ? await _window.Images.LoadAsync(PlexServer.ImagePath(a, 960, 540), 0, _end.Token, false) : null;
            if (!Gone()) _scene?.Dress(place, null, await StoreWords.Back(title, format, c, full, art), null);
        }
    }

    private void Turn(int by) => _scene?.Turn(by);

    // ---- Walking freely ----

    private const float EyeHigh = 1.58f;
    private Vector3 Eye => _scene!.Pose.At + new Vector3(0, EyeHigh, 0);
    private bool InReach(int place) => _scene is not null && _plan is not null && Vector3.Distance(_plan.Middle(_plan.Places[place]), Eye) < StoreFloor.Arm + 0.6f && !_plan.Hides(Eye, _plan.Before(_plan.Places[place]));

    /// <summary>Nothing is held any more, and the mouse is a pointer again.</summary>
    private void Free()
    {
        _legs.Rest();
        if (_view is { Grabbed: true } v) v.Grabbed = false;
    }
    private void Away(object? sender, EventArgs e) => Free();

    private void OnWalked(StoreBy by, int goes)
    {
        if (_closed || goes != _goes || _scene is null) return;
        (_walks, _by) = (true, by);
        // A stick presses nothing, so nobody else notices that a controller is used.
        if (by == StoreBy.Stick) { InHand.Take(Hand.Controller, _window.Pads.All.FirstOrDefault()?.Style ?? InHand.Pad); Pointer.Hide(); if (_view is { Grabbed: true } v) v.Grabbed = false; }
        if (by != StoreBy.None) _window.Used();
        Hints();
        Report();
    }

    private void OnAimed(int place, int goes)
    {
        if (_closed || goes != _goes || _scene is null || _taken) return;
        (_walks, _aimed) = (true, place >= 0);
        if (_aimed) { _at = place; Tell(); }
        Hints();
    }

    /// <summary>From box to box. Whoever has walked freely goes on from the box they look at, or first to the nearest one.</summary>
    private bool Choose(int right, int down)
    {
        if (!_walks) return Step(right, down);
        if (!_aimed) Go(_floor!.Nearest(Eye, _scene!.Pose.Ahead)); else if (!Step(right, down)) Go(_at);
        return true;
    }

    /// <summary>Away from the shelf one stands before, and on along the aisle.</summary>
    private void Stroll()
    {
        if (_scene is null || _walks) return;
        (_walks, _aimed) = (true, false);
        _scene.Stroll();
        Hints();
        Report();
    }

    /// <summary>How far away a shelf may be that one turns to. Nobody has to come close to it first.</summary>
    private const float Beckons = 2.4f;

    /// <summary>A quarter of a turn. When that leads to a shelf, one steps up to it.</summary>
    private void Quarter(int by)
    {
        var yaw = StorePose.Square(_scene!.Heading) - by * MathF.PI / 2;
        var way = new Vector3(MathF.Round(MathF.Sin(yaw)), 0, MathF.Round(MathF.Cos(yaw)));
        if (!StepUp(way, Beckons)) _scene.Quarter(by);
    }

    private bool StepUp(Vector3 way, float most)
    {
        if (_floor!.Front(_scene!.Pose.At, way, most) is not (>= 0 and var face) || _floor.Before(face, _scene.Pose.At) is not (>= 0 and var place)) return false;
        Go(place);
        return true;
    }

    private void OnMet(int goes) { if (!_closed && goes == _goes && _scene is not null && _walks && !_taken && !_over && StepUp(_scene.Pose.Way, Beckons)) _met = Environment.TickCount64; }
    private long _met; // When the button was last pressed that brought one to the shelf. Held on, it is still for walking, and not for the shelf above.

    /// <summary>A controller has sticks to walk with, so its cross chooses boxes.</summary>
    private bool ArrowsWalk => _walks && !_taken && InHand.With != Hand.Controller;
    private static StoreLeg? Arrow(Nav key) => key switch { Nav.Up => StoreLeg.Onward, Nav.Down => StoreLeg.Homeward, _ => null };

    /// <summary>A button of a remote that says how long it is held.</summary>
    internal bool OnHeld(Nav key, bool down)
    {
        if (Arrow(key) is not { } leg || down && !ArrowsWalk) return false;
        _legs.Hold(leg, down);
        return true;
    }

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (key is Key.LeftShift or Key.RightShift) { _legs.Hold(StoreLeg.Quick, down); return false; }
        var step = key switch { Key.W => StoreLeg.Ahead, Key.S => StoreLeg.Back, Key.A => StoreLeg.Left, Key.D => StoreLeg.Right, _ => (StoreLeg?)null };
        var leg = step ?? (key switch { Key.Up => Arrow(Nav.Up), Key.Down => Arrow(Nav.Down), _ => null });
        if (leg is not { } l) return false;
        if (!down) return _legs.Hold(l, false);
        if (_scene is null || _taken || _over || _stage is not null || _home is not null || step is null && !ArrowsWalk || (Keyboard.Modifiers & ~ModifierKeys.Shift) != 0) return false;
        _legs.Hold(l, true);
        _window.Used();
        if (step is not null && _view is { Grabbed: false } v) v.Grabbed = true;
        return true;
    }

    /// <summary>The title in one's own Plex library, or null.</summary>
    private async Task<PlexItem?> Mine(StoreTitle title)
    {
        if (!_window.HasPlex) return null;
        if (Ours) return await _window.Server.GetItemAsync(title.Id, _end.Token);
        return title.Key is { } key && key.StartsWith("plex://", StringComparison.Ordinal) ? (await _window.Server.FindByGuidAsync(key)).FirstOrDefault() : null;
    }

    private bool _asking;
    private async void Play(bool fromStart = false)
    {
        if (_asking || _at < 0) return;
        var (at, title) = (_at, Title(_at));
        var item = _full is not null && _taken ? _full : _library?.Items.GetValueOrDefault(title.Id);
        if (item is null)
        {
            _asking = true;
            try { item = await Mine(title); }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
            finally { _asking = false; }
            if (_closed || _at != at || _scene is null) return;
        }
        if (item is not null)
        {
            StoreLibrary.Forget();
            if (item.Type is "show" or "season") { Under(() => Details.Open(_window, item)); return; }
            // The button for playing works at the shelf too. It is still a box that goes to the viewing room.
            if (!_taken) Take(true);
            _full ??= item;
             _window.Play(item, fromStart);
            return;
        }
        // It is only in the library of the host. A film can still be suggested to the party, for whoever can open it.
        void Not() => _window.Together.Note.Show(null, title.Name, _from is null ? "This title isn't available." : $"This title is only in {_window.Together.Name(_from)}'s Plex library.");
        var key = title.Key is { } k && PartyPlaces.IsPlex(k) ? k : $"server/{Server}/{title.Id}";
        if (title.Series || !_window.Together.Offer(new("", PartyPlaces.Plex, key, title.Name, null, ""), null, Not)) Not();
    }

    // ---- Words ----

    private int _told;
    private async void Tell()
    {
        if (_at < 0 || _scale <= 0 || _plan is null) return;
        var mine = ++_told;
        var words = await StoreWords.Plate(Title(_at), Section(_at).Name, _scale);
        if (mine == _told) _scene?.Say(StoreText.Plate, words);
    }

    private async void Beside()
    {
        if (_scale <= 0) return;
        var (at, full) = (_at, _full);
        var words = await StoreWords.Aside(Title(at), full, Section(at).Name, _scale);
        if (at == _at && full == _full) _scene?.Say(StoreText.Aside, words);
    }

    /// <summary>What the buttons do.</summary>
    private void Hints()
    {
        if (_scene is null || _scale <= 0 || _at < 0) return;
        if (_led || _home is not null || _played is not null || _stage is { } s && (s.By is not null || s.Open)) { _scene.Say(StoreText.Hints, null); return; } // The buttons are not for this page.
        var play = Title(_at).Series ? "Episodes" : "Play";
        FrameworkElement row;
        var roams = _walks && !_taken;
        if (InHand.With == Hand.Controller)
            row = _stage is not null ? PadGlyph.Row(InHand.Pad, 30, ([PadButton.South], "Skip"), ([PadButton.East], "Back to the store"))
                : _taken ? PadGlyph.Row(InHand.Pad, 30, ([PadButton.South], play), ([PadButton.Left, PadButton.Right], "Turn around"), ([PadButton.East], "Put back"), ([PadButton.North], "More"))
                : roams ? PadGlyph.Row(InHand.Pad, 30, [.. _aimed ? new[] { (new[] { PadButton.South }, "Take") } : [], ([PadButton.RightStick], "Look"), ([PadButton.RightTrigger], "Faster"), ([PadButton.Up, PadButton.Down, PadButton.Left, PadButton.Right], "Shelves"), ([PadButton.North], "Menu")])
                : PadGlyph.Row(InHand.Pad, 30, ([PadButton.South], "Take"), ([PadButton.LeftStick], "Walk"), ([PadButton.East], "Step back"), ([PadButton.LeftShoulder, PadButton.RightShoulder], "Section"), ([PadButton.North], "Menu"));
        else
        {
            var (ok, menu) = (InHand.Name(Nav.Select) ?? "OK", InHand.Name(Nav.Menu));
            string[] words = _stage is not null ? InHand.With == Hand.Mouse ? ["Click  Skip"] : [$"{ok}  Skip", $"{InHand.Name(Nav.Back) ?? "Back"}  Back to the store"]
                : roams && _view?.Grabbed == true ? [_aimed ? "Click  Take" : "", "W A S D  Walk", "Mouse  Look", "Shift  Faster"]
                : roams && ArrowsWalk && InHand.With != Hand.Mouse ? [_aimed ? $"{ok}  Take" : "", "↑  ↓  Walk", "←  →  Turn to a shelf", menu is null ? "" : $"{menu}  Menu"]
                : InHand.With == Hand.Mouse
                ? _taken ? [$"Click  {play}", "Scroll  Turn around", "Right-click  More"] : ["Click a box to take it", "Drag  Look around", "W A S D  Walk", "Right-click  Menu"]
                : _taken ? [$"{ok}  {play}", "←  →  Turn around", menu is null ? "" : $"{menu}  More"] : [$"{ok}  Take", $"{InHand.Name(Nav.Back) ?? "Back"}  Walk on", menu is null ? "" : $"{menu}  Menu"];
            var t = Ui.Label(string.Join("        ", words.Where(w => w.Length > 0)), 21, new SolidColorBrush(Color.FromRgb(0xD8, 0xD3, 0xCB)));
            t.TextWrapping = TextWrapping.NoWrap;
            row = t;
        }
        var box = new Border { Child = row, LayoutTransform = new ScaleTransform(_scale, _scale), Padding = new Thickness(2) };
        box.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        box.Arrange(new(box.DesiredSize));
        box.UpdateLayout();
        _scene.Say(StoreText.Hints, StoreWords.Of(box, (int)Math.Ceiling(box.DesiredSize.Width), (int)Math.Ceiling(box.DesiredSize.Height)));
    }

    // ---- Keys ----

    public override bool OnNav(Nav key)
    {
        if (_scene is null || _plan is null) return false;
        if (_home is not null) { SkipHome(); return true; }
        if (_stage is not null) { OnStage(key); return true; }
        if (_taken)
            switch (key)
            {
                case Nav.Left or Nav.Rewind or Nav.Previous: Turn(-1); return true;
                case Nav.Right or Nav.Forward or Nav.Next: Turn(1); return true;
                case Nav.Up or Nav.Down: return true;
                case Nav.Select or Nav.PlayPause or Nav.Play: Play(); return true;
                case Nav.Back: Take(false); return true;
                case Nav.Menu: Choices(); return true;
                case Nav.PageUp or Nav.PageDown: Take(false); Jump(key == Nav.PageUp ? -1 : 1); return true;
                default: return false;
            }
        if (key == Nav.Up && !_walks && Environment.TickCount64 - _met < 450) { _met = Environment.TickCount64; return true; }
        switch (key)
        {
            case Nav.Left or Nav.Right when ArrowsWalk: Quarter(key == Nav.Left ? -1 : 1); return true;
            case Nav.Up or Nav.Down when ArrowsWalk: _legs.Push(Arrow(key)!.Value, Environment.TickCount64); return true;
            case Nav.Left: Choose(-1, 0); return true;
            case Nav.Right: Choose(1, 0); return true;
            case Nav.Up: if (!Choose(0, -1)) Directory(); return true;
            case Nav.Down: Choose(0, 1); return true;
            case Nav.Select or Nav.PlayPause or Nav.Play when _walks && !_aimed: Choose(0, 0); return true;
            case Nav.Select when ArrowsWalk: Go(_at); Take(true); return true; // Whoever puts it back stands before its shelf.
            case Nav.Back when !_walks: Stroll(); return true;
            case Nav.PageUp or Nav.Previous or Nav.Rewind: Jump(-1); return true;
            case Nav.PageDown or Nav.Next or Nav.Forward: Jump(1); return true;
            case Nav.Select: Take(true); return true;
            case Nav.PlayPause or Nav.Play: Play(); return true;
            default: return false;
        }
    }

    /// <summary>All sections, to go there at once.</summary>
    private void Directory()
    {
        if (_plan is null) return;
        _window.ShowMenu(null, () => _plan.Sections.Select((s, i) => new MenuItem(s.Name, () => Go(_plan.First(i)), Current: _plan.Places[_at].Section == i)
        {
            Radio = true, Value = () => s.Titles.Count.ToString(System.Globalization.CultureInfo.CurrentCulture),
        }), "Sections");
    }

    private IEnumerable<MenuItem> About()
    {
        if ((_full ?? _library?.Items.GetValueOrDefault(Title(_at).Id)) is not { } item) { yield return new(Title(_at).Series ? "Episodes" : "Play", () => Play(), Then.Leave) { Icon = MenuIcons.Play }; yield break; }
        var film = item.Type is "movie" or "episode";
        yield return new(film ? item.ViewOffset > 0 ? "Resume" : "Play" : "Episodes", () => Play(), Then.Leave) { Icon = MenuIcons.Play };
        if (film && item.ViewOffset > 0) yield return new("Play from start", () => Play(true), Then.Leave) { Icon = MenuIcons.Play };
        if (item.Type == "movie") yield return new("Details", () => Under(() => Details.Open(_window, item)), Then.Leave) { Icon = MenuIcons.About, Help = "Cast, trailers and similar titles." };
    }

    /// <summary>For the box in the hand.</summary>
    private void Choices() => _window.ShowMenu(null, () => About(), Title(_at).Name);

    /// <summary>What the menu offers while this page is in front.</summary>
    public IEnumerable<MenuItem> Items()
    {
        if (_plan is null || _scene is null) yield break;
        if (_from is { } host) yield return MenuItem.Heading(_share is not null ? $"{_window.Together.Name(host)}'s store" : $"{_window.Together.Name(host)}'s store isn't available. This is your own.");
        foreach (var p in _others) yield return new($"Go to {p.Name}", () => Go(p.Place)) { Icon = MenuIcons.People, Value = () => Title(p.Place).Name };
        yield return new("Sections", Directory) { Icon = MenuIcons.Film, Value = () => Section(_at).Name, Help = "Goes to another part of the store." };
        yield return new("Store sounds", () => { _window.Settings.StoreSounds = !_window.Settings.StoreSounds; _window.Settings.Save(); }, Then.Stay) { Icon = MenuIcons.Sound, On = () => _window.Settings.StoreSounds };
        yield return new("Viewing room", () => { _window.Settings.StoreShow = !_window.Settings.StoreShow; _window.Settings.Save(); }, Then.Stay) { Icon = MenuIcons.Play, Help = "Puts the tape or disc into its player before the film begins.", On = () => _window.Settings.StoreShow };
    }

    // ---- The mouse ----

    private void OnMouse(float x, float y)
    {
        if (_scene is null || _view is null) return;
        if (_stage is not null || _home is not null) { _view.Hand = false; return; }
        _view.Hand = _scene.Hit(x, y) is not -1;
    }

    private void OnClick(float x, float y)
    {
        if (_scene is null || _window.Escape.IsOpen) return;
        if (_home is not null) { SkipHome(); return; }
        if (_stage is not null) { OnStage(Nav.Select); return; }
        if (_view is { Grabbed: true }) { if (_aimed && !_taken) Take(true); return; }
        var hit = _scene.Hit(x, y);
        if (_taken) { if (hit == -2) Play(); else Take(false); return; }
        if (hit < 0) return;
        // What is in reach is taken from where one stands.
        if (_walks && InReach(hit)) (_at, _aimed) = (hit, true); else if (hit != _at || _walks) Go(hit);
        Take(true);
    }

#if DEBUG
    internal string Describe() => $"{_scene?.Describe() ?? "store: not open, " + _note.Text}, taken {_taken}, store of {_from ?? "oneself"}{(_share is null ? "" : " shared")}, walks {_walks} grabbed {_view?.Grabbed}, title {(_at < 0 ? "none" : Title(_at).Name)}, section {(_at < 0 ? "none" : Section(_at).Name)}";
    internal Task<(byte[] Pixels, int Width, int Height)>? Photo() => _scene?.Photo();
    internal void GoTo(int place) => Go(place);
    internal void Walk() => Stroll();
    internal void Drag(float x, float y) => _legs.Turn(-x * 0.85f, -y * 0.85f);
    /// <summary>What there was to see since the last time, one line for each picture.</summary>
    internal string Trace()
    {
        if (_scene is null) return "";
        var was = _scene.Trace;
        _scene.Trace = [];
        return was is null ? "" : string.Join("\n", was.Select(p => FormattableString.Invariant($"{p.At:0.0000} {p.For:0.0000} {p.Eye.X:0.0000} {p.Eye.Z:0.0000} {p.Yaw:0.00000} {p.Pitch:0.00000}")));
    }
    internal void Click(float x, float y) => OnClick(x, y);
#endif
}
