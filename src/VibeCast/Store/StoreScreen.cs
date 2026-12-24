using System.Windows;
using System.Windows.Controls;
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
    private int _at = -1;
    private bool _taken, _closed, _over;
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
        _tick.Tick += (_, _) => Watch();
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
        if (!_window.HasPlex) { Say("Sign in to Plex to stock the store with your library."); return; }
        try
        {
            var library = await StoreLibrary.Get(_window.Server, _window.PlexId + "|" + _window.PlexAccountName);
            if (_closed) return;
            if (library.Sections.Count == 0) { Say("There are no films or series in your Plex library yet."); return; }
            Build(library);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { StoreLibrary.Forget(); Say("Plex isn't responding. Try again in a moment."); }
    }

    private void Say(string text) { _note.Text = text; _note.Foreground = Ui.Text; }

    private async void Build(StoreLibrary library)
    {
        _library = library;
        _plan = await Task.Run(() => new StorePlan(library.Sections));
        if (_closed) return;
        _view = new StoreView();
        _view.Moved += OnMouse;
        _view.Clicked += OnClick;
        _view.RightClicked += () => _window.Dispatch(Nav.Menu);
        _view.Wheel += d => { if (_taken) Turn(d > 0 ? -1 : 1); else Step(d > 0 ? -1 : 1, 0); };
        _wide.Children.Add(_view);
        _wide.UpdateLayout();
        var images = _window.Images;
        _scene = new StoreScene(_view.Handle, _plan, (poster, w, h, ct) => images.LoadAsync(PlexServer.ImagePath(poster, w, h), 0, ct, false), line => PluginManager.Log(AppId, line))
        {
            Stick = () => _over ? default : Controllers.Right is var r ? (r.X, r.Y) : default,
        };
        _scene.Broken += () => Dispatcher.BeginInvoke(() => { if (_closed) return; _wide.Children.Clear(); _scene?.Dispose(); (_scene, _view) = (null, null); Say("The store can't be shown on this graphics card."); });
        _scene.Start();
        Go(0);
        Hints();
        Watch();
    }

    /// <summary>Whether somebody sees it, and how large it is.</summary>
    private void Watch()
    {
        if (_scene is null || _view is null) return;
        _over = !(_window.PagesVisible && _window.Page == this) || _window.Escape.IsOpen;
        _scene.Visible = IsVisible && !_closed && _window.PagesVisible && _window.Page == this;
        var scale = _view.ActualHeight * _window.UiScale * VisualTreeHelper.GetDpi(this).DpiScaleX / 1080;
        if (Math.Abs(scale - _scale) < 0.002 || scale < 0.05) return;
        _scale = scale;
        Tell();
        if (_taken) Beside();
        Hints();
    }

    public override void OnShown() => Watch();

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _tick.Stop();
        _end.Cancel();
        // The one who draws has to be done before its window goes.
        _scene?.Dispose();
        _wide.Children.Clear();
        _view?.Dispose();
        (_scene, _view) = (null, null);
    }

    // ---- Which box ----

    private StoreTitle Title(int place) => _plan!.Sections[_plan.Places[place].Section].Titles[_plan.Places[place].Title];
    private StoreSection Section(int place) => _plan!.Sections[_plan.Places[place].Section];

    private void Go(int place)
    {
        if (_plan is null || place < 0 || place >= _plan.Places.Count) return;
        if (_taken) Take(false);
        _at = place;
        _scene?.Go(place);
        Tell();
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
        _scene.Take(on);
        Hints();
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
            _ = Side();
            var front = title.Poster is { } poster ? await _window.Images.LoadAsync(PlexServer.ImagePath(poster, StoreWords.HeldWide, StoreWords.HeldHigh), 0, _end.Token, false) : null;
            if (Gone()) return;
            if (front is not null)
            {
                var pixels = await Task.Run(() => StorePictures.Pixels(front, StoreWords.HeldWide, StoreWords.HeldHigh));
                _scene?.Dress(place, new(pixels, StoreWords.HeldWide, StoreWords.HeldHigh), null, null);
            }
            else if (await Task.Run(() => StoreWords.Cover(title, StoreWords.HeldWide, StoreWords.HeldHigh)) is { } made) _scene?.Dress(place, new(made, StoreWords.HeldWide, StoreWords.HeldHigh), null, null);
        }
        catch (OperationCanceledException) { }

        async Task Side()
        {
            _scene?.Dress(place, null, await StoreWords.Back(title, null, null), await StoreWords.Side(title));
            PlexItem? full = null;
            try { full = await _window.Server.GetItemAsync(title.Id, _end.Token); }
            catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
            if (Gone() || full is null) return;
            _full = full;
            Beside();
            if (full.Type == "movie") _window.LookAhead(full);
            var art = full.Art is { } a ? await _window.Images.LoadAsync(PlexServer.ImagePath(a, 960, 540), 0, _end.Token, false) : null;
            if (!Gone()) _scene?.Dress(place, null, await StoreWords.Back(title, full, art), null);
        }
    }

    private void Turn(int by) => _scene?.Turn(by);

    private void Play(bool fromStart = false)
    {
        if (_library is null || !_library.Items.TryGetValue(Title(_at).Id, out var item)) return;
        StoreLibrary.Forget();
        if (item.Type is "show" or "season") Details.Open(_window, _full ?? item); else _window.Play(_full ?? item, fromStart);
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
        var play = Title(_at).Series ? "Episodes" : "Play";
        FrameworkElement row;
        if (InHand.With == Hand.Controller)
            row = _taken ? PadGlyph.Row(InHand.Pad, 30, ([PadButton.South], play), ([PadButton.Left, PadButton.Right], "Turn around"), ([PadButton.East], "Put back"), ([PadButton.North], "More"))
                : PadGlyph.Row(InHand.Pad, 30, ([PadButton.South], "Take"), ([PadButton.LeftShoulder, PadButton.RightShoulder], "Section"), ([PadButton.North], "Menu"));
        else
        {
            var (ok, menu) = (InHand.Name(Nav.Select) ?? "OK", InHand.Name(Nav.Menu));
            string[] words = InHand.With == Hand.Mouse
                ? _taken ? [$"Click  {play}", "Scroll  Turn around", "Right-click  More"] : ["Click a box to take it", "Scroll  Walk along", "Right-click  Menu"]
                : _taken ? [$"{ok}  {play}", "←  →  Turn around", menu is null ? "" : $"{menu}  More"] : [$"{ok}  Take", "↑  Sections", menu is null ? "" : $"{menu}  Menu"];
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
        switch (key)
        {
            case Nav.Left: Step(-1, 0); return true;
            case Nav.Right: Step(1, 0); return true;
            case Nav.Up: if (!Step(0, -1)) Directory(); return true;
            case Nav.Down: Step(0, 1); return true;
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
        if (_library is null || !_library.Items.TryGetValue(Title(_at).Id, out var item)) yield break;
        var film = item.Type is "movie" or "episode";
        yield return new(film ? item.ViewOffset > 0 ? "Resume" : "Play" : "Episodes", () => Play(), Then.Leave) { Icon = MenuIcons.Play };
        if (film && item.ViewOffset > 0) yield return new("Play from start", () => Play(true), Then.Leave) { Icon = MenuIcons.Play };
        if (item.Type == "movie") yield return new("Details", () => Details.Open(_window, item), Then.Leave) { Icon = MenuIcons.About, Help = "Cast, trailers and similar titles." };
    }

    /// <summary>For the box in the hand.</summary>
    private void Choices() => _window.ShowMenu(null, () => About(), Title(_at).Name);

    /// <summary>What the menu offers while this page is in front.</summary>
    public IEnumerable<MenuItem> Items()
    {
        if (_plan is null || _scene is null) yield break;
        yield return new("Sections", Directory) { Icon = MenuIcons.Film, Value = () => Section(_at).Name, Help = "Goes to another part of the store." };
    }

    // ---- The mouse ----

    private void OnMouse(float x, float y)
    {
        if (_scene is null || _view is null) return;
        _view.Hand = _scene.Hit(x, y) is not -1;
    }

    private void OnClick(float x, float y)
    {
        if (_scene is null || _window.Escape.IsOpen) return;
        var hit = _scene.Hit(x, y);
        if (_taken) { if (hit == -2) Play(); else Take(false); return; }
        if (hit < 0) return;
        if (hit != _at) Go(hit);
        Take(true);
    }

#if DEBUG
    internal string Describe() => $"{_scene?.Describe() ?? "store: not open, " + _note.Text}, taken {_taken}, title {(_at < 0 ? "none" : Title(_at).Name)}, section {(_at < 0 ? "none" : Section(_at).Name)}";
    internal Task<(byte[] Pixels, int Width, int Height)>? Photo() => _scene?.Photo();
    internal void GoTo(int place) => Go(place);
    internal void Click(float x, float y) => OnClick(x, y);
#endif
}
