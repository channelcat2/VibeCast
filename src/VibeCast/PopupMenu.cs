using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>An app in the line of apps. Choosing the one that is open goes back to it.</summary>
public sealed record MenuApp(string Name, Brush Fill, Func<double, FrameworkElement> Mark, Action Do, bool Current);

/// <summary>
/// The menus. The Menu button brings up the quick menu at the bottom, see <see cref="QuickBar"/>. What a page asks for comes in from the left, over a
/// darkened page. A right-click opens a small one at the pointer, and the film plays on. Lists inside them slide in, and Back returns from each.
/// Works with a mouse and with a remote.
/// </summary>
public sealed class PopupMenu
{
    // In units of a screen 1080 high.
    private const double Edge = 24, Wide = 600, High = 1080 - 2 * Edge, Pad = 24, Small = 430, Slim = 480, SmallPad = 10, HelpHigh = 84, CardHigh = 156, Dark = 0.55, KeysWide = 924, NewsWide = 860, ListHigh = 640, ShadeHigh = 800;

    private sealed class Level(string title, Func<IEnumerable<MenuItem>> items)
    {
        public string Title => title;
        public Func<IEnumerable<MenuItem>> Items => items;
        public int? Index { get; set; }
        /// <summary>It changes the film or game under it, which therefore stays bright, with a narrow menu beside it.</summary>
        public bool Clear { get; set; }
        /// <summary>It asks for a line of text and has no lines of its own.</summary>
        public MenuWriting? Writing { get; init; }
    }

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Dimmer _dimmer;
    private readonly Grid _panel = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly LookBorder _back = new() { Background = Theming.Ground, Touched = true }, _rim = new() { BorderThickness = new Thickness(1.5), IsHitTestVisible = false };
    private readonly Canvas _lights = new() { IsHitTestVisible = false };
    private readonly Grid _lightBox = new();
    private readonly TranslateTransform _slide = new(), _lightMove = new();
    private readonly ScaleTransform _size = new(1, 1);
    private readonly Grid _top = new() { Height = 60 }, _lists = new() { ClipToBounds = true };
    private readonly Border _cardBox = new();
    private readonly StackPanel _content;
    private readonly TextBlock _help = Ui.Label("", 19, Theming.Dim);
    private readonly TextBlock _clock = Ui.Label("", 28, bold: true);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly List<Level> _levels = [];
    private MenuList _list = new(50, 20);
    private FrameworkElement _shown = new();
    /// <summary>The bar at the bottom, which is the first level of the quick menu.</summary>
    private QuickBar? _bar;
    private readonly Grid _root;
    private readonly Border _barBox = new();
    /// <summary>The window of the bar and of the lists in its place, as wide as the picture. What darkens that behind them is in it too.</summary>
    private OverlayWindow? _low;
    private readonly Border _shade = new() { Height = ShadeHigh, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Opacity = 0 };
    private readonly Grid _lowRoot;
    private OverlayWindow Front => Low && _low is { } low ? low : _overlay;
    /// <summary>What takes the clicks above that.</summary>
    private readonly Outside _outside;
    /// <summary>It is up over another program, such as a game.</summary>
    internal bool Abroad => IsOpen && _over;
    internal nint Around => _outside.Handle;
    /// <summary>The bar or a list in its place is there, and not a narrow menu beside a picture that changes.</summary>
    private bool Low => _bar is not null && !_clear;
    private Action? _closed;
    private Point? _at;
    private int _turn;
    private double _width = Wide, _height = High;
    private bool _clear, _over;
    private WordPad? _pad;
    private NewsView? _notes;
    private IReadOnlyList<News> _news = [];
    private readonly LookBorder _notesBox = new() { CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(2), Padding = new Thickness(30, 26, 14, 0) };
    private string? _about;
    private bool _reading;

    /// <summary>Somebody writes a line of text in it, and whether they do so on a real keyboard, where Space is a space.</summary>
    public bool Asks => IsOpen && _pad is not null;
    public bool Writing => Asks && _pad!.Real;
    internal SpokenBox? Box => Asks ? _pad!.Box : null;
    public bool IsOpen { get; private set; }
    private long _openedAt = -10_000;
    /// <summary>How long ago it came up, in milliseconds.</summary>
    public long OpenedAgo => Environment.TickCount64 - _openedAt;
    /// <summary>Opened at the pointer, rather than at the side.</summary>
    public bool AtPointer => IsOpen && _at is not null;
    internal Window Window => Front;
    /// <summary>For checks: how dark the page under the menu is.</summary>
    internal double Dim => _dimmer.Level;

    /// <summary>
    /// Those who see the host's screen may see this menu too: the first lines of VibeCast's own, and those that a page opens about what is on it. Never
    /// what is about people and accounts, or what somebody writes.
    /// </summary>
    internal bool ForAll => IsOpen && !Private && !Asks && _levels.Count > 0 && (_levels.Count == 1 || _levels[0].Title != "VibeCast") && _bar?.Section != PartySection;
    internal const string PartySection = "party";
    /// <summary>The quick menu is up, at this part of it.</summary>
    internal bool Shows(string section) => IsOpen && _bar?.Section == section;
    internal bool Quick => IsOpen && _bar is not null;
    /// <summary>The volume is there already, and need not come up at the top as well.</summary>
    internal bool HasVolume => Quick && _levels.Count == 1 && _bar!.HasSlider;
    /// <summary>It is about people or accounts. Until it opens the next time.</summary>
    internal bool Private { get; set; }

    public PopupMenu(MainWindow window)
    {
        _window = window;
        _dimmer = new Dimmer(window);
        _rim.BorderBrush = Theming.Edge;
        _lights.RenderTransform = _lightMove;
        _lightBox.Children.Add(_lights);
        _help.VerticalAlignment = VerticalAlignment.Bottom;
        _help.MaxHeight = 54;
        _content = Ui.Stack(_top, _cardBox, _lists);
        _panel.Children.Add(_back);
        _panel.Children.Add(_lightBox);
        _panel.Children.Add(_content);
        _panel.Children.Add(_help);
        _panel.Children.Add(_notesBox);
        _notesBox.Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0));
        _notesBox.MouseLeftButtonUp += (_, _) => Read(true);
        _panel.Children.Add(_rim);
        _panel.RenderTransform = new TransformGroup { Children = { _size, _slide } };
        _panel.MouseLeftButtonUp += (_, e) => e.Handled = true;
        _tick.Tick += (_, _) =>
        {
            _clock.Text = DateTime.Now.ToString("t");
            if (IsOpen && _levels.Count > 1) _ = _window.Filtering.LookFilter(); // Another video may have begun.
            if (IsOpen && _bar is not null && _levels.Count == 1) { _ = _window.LookUnder(); _bar.Fill(); } // The film under it goes on.
        };
        InHand.Changed += () => { if (IsOpen) SayHelp(); };
        _root = new Grid { Children = { _panel } };
        _lowRoot = new Grid { Background = Brushes.Transparent, Children = { _shade, _barBox } };
        _lowRoot.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (IsOpen) Close(); };
        _overlay = new OverlayWindow(window, _root);
        var dark = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (at, how) in new[] { (0.0, 0), (0.35, 0x48), (0.7, 0xA8), (1.0, 0xE0) }) dark.GradientStops.Add(new(Color.FromArgb((byte)how, 0, 0, 0), at));
        dark.Freeze();
        _shade.Background = dark;
        _outside = new Outside(window, () => { if (IsOpen) Close(); });
    }

    /// <summary>
    /// Opens at the side, or small at a point in the window. <paramref name="closed"/> runs when the menu closes,
    /// unless the person picked an item that leaves. With <paramref name="over"/> it lies over the window of another program, which
    /// <see cref="OverGame"/> darkens. The items are asked for again whenever their list comes back.
    /// </summary>
    /// <param name="bar">The parts of the quick menu, which then is at the bottom and has no lines of its own.</param>
    /// <param name="section">The part it opens at.</param>
    /// <param name="news">Release notes that stand beside the lines. See <see cref="MenuItem.About"/>.</param>
    internal void Open(Point? at, Action closed, Func<IEnumerable<MenuItem>> items, string title = "VibeCast", MenuCard? card = null, bool over = false, IReadOnlyList<News>? news = null, Func<IReadOnlyList<BarSection>>? bar = null, string? section = null)
    {
        var arriving = !IsOpen || _at != at;
        var pace = bar is null || IsOpen ? null : new BarPace(over ? "another program" : _window.Under);
        if (!IsOpen) _openedAt = Environment.TickCount64;
        ThemeView.Menu(true);
        _window.Home.Dress();
        (_at, _closed) = (at, closed);
        _turn++;
        (IsOpen, Private) = (true, false);
        var small = at is not null;
        _over = over;
        var window = bar is null ? _overlay : LowWindow();
        if (window.Topmost != over) window.Topmost = over && _window.MayCover;
        if (small || over) _dimmer.Hide();
        _levels.Clear();
        _levels.Add(new(title, items));
        (_news, _notes, _about, _reading) = (small ? [] : news ?? [], null, null, false);
        if (_news.Count > 0) 
        {
            _notes = new NewsView(23, true);
            _notes.Shaped += SayHelp;
            _notes.Fill(_news);
        }
        _notesBox.Child = _notes;
        Clear(false);
        _bar?.DropAside();
        _barBox.Child = _bar = bar is null ? null : new QuickBar(bar, section, Choose, BarWide);
        if (_bar is null) { _low?.Vanish(120); _outside.Close(); }
        else
        {
            _bar.Moved += SayHelp;
            _bar.Asked += () => { if (_levels.Count > 1) Back(_levels.Count - 1); };
        }
        Shape();
        Light(small || bar is not null ? null : Theming.Now.Accent);
        ShowCard(small ? null : card);
        (_tick.Interval, _tick.IsEnabled) = (TimeSpan.FromSeconds(_bar is null ? 5 : 1), !small);
        ShowLevel(0);
        Reposition();
        if (!arriving) return;
        if (small) ArriveSmall();
        else Arrive();
        pace?.Built(Front.Glass);
    }

    private double BarWide => Math.Min(QuickBar.MostWide, _window.Frame.Width / _window.UiScale);

    /// <summary>Windows itself puts it together with the film where a graphics card draws, and otherwise WPF has to copy it.</summary>
    private OverlayWindow LowWindow()
    {
        var glass = RenderCapability.Tier >> 16 > 0 && !SystemParameters.IsRemoteSession && RenderOptions.ProcessRenderMode != RenderMode.SoftwareOnly;
        if (_low is { } there && there.Glass == glass) return there;
        if (_low is { } old) { old.Release(); old.Close(); }
        return _low = new OverlayWindow(_window, _lowRoot, glass);
    }

    /// <summary>Makes the bar and its window once while nobody waits for them. The first time takes ten times as long as all others.</summary>
    /// <param name="film">The same as it is over a film, whose card has more on it.</param>
    internal void Warm(Func<IReadOnlyList<BarSection>> bar, Func<IReadOnlyList<BarSection>> film)
    {
        if (IsOpen || _low is not null) return;
        var turn = ++_turn;
        LowWindow().ShowAt(new Point(-32000, 0), _window.ViewSize.Width, QuickBar.Tall * _window.UiScale, _window.UiScale);
        _ = Cool();
        async Task Cool()
        {
            QuickBar? home = null;
            if (!await Step(() => home = new QuickBar(bar, null, _ => { }, BarWide)) || !await Step(() => _barBox.Child = home)) return;
            await Task.Delay(Settle);
            await Calm();
            // What comes up in it later, one thing at a time, so that whoever moves about on the page meanwhile notices nothing. None of it may make a sound.
            QuickBar? over = null;
            var list = new MenuList(56, 23);
            foreach (var step in new Action[]
            {
                () => over = new QuickBar(film, null, _ => { }, BarWide), () => _barBox.Child = over, () => over!.Arrive(),
                () => over!.Find("Pause"), () => over!.Find("Subtitles"),
                () => over!.Over(() => BarCard.Of(new("", () => { }) { Sub = () => [new("Yes", () => { }) { Icon = MenuIcons.Play }, new("No", () => { }) { Icon = MenuIcons.Pause }] }), null),
                () => over!.Back(), () => over!.To("other"),
                () =>
                {
                    list.Fill([MenuItem.Heading("Subtitles"), new("Off", () => { }, Current: true), new("English", () => { }) { Icon = MenuIcons.Subtitles, Value = () => "On" }, new("Names", () => { }, Then.Stay) { On = () => true }], 1);
                    (list.Width, list.Height, list.VerticalAlignment) = (600, list.ContentHeight, VerticalAlignment.Bottom);
                    _barBox.Child = list;
                    list.Focus(1, moving: false);
                    list.Active = true;
                },
                () => list.Focus(2),
            })
                if (!await Step(step)) return;
            if (turn == _turn && !IsOpen) Vanish();
        }

        // False when somebody opened it meanwhile.
        async Task<bool> Step(Action what)
        {
            await _window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            if (turn != _turn || IsOpen) return false;
            what();
            await Task.Delay(60);
            return true;
        }
    }

    /// <summary>The size of the panel and what is in it besides the list.</summary>
    private void Shape()
    {
        var (small, slim) = (_at is not null, _at is not null || _clear);
        _rim.BorderThickness = new Thickness(Theming.RimWide);
        _back.CornerRadius = _rim.CornerRadius = new CornerRadius(slim ? 18 : 28);
        _content.Margin = slim ? new Thickness(SmallPad) : new Thickness(Pad, Pad - 8, Pad, 0);
        _help.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        _help.Margin = _clear ? new Thickness(SmallPad + 16, 0, SmallPad + 16, 14) : new Thickness(Pad + 18, 0, Pad + 18, Pad);
        _cardBox.Visibility = _lightBox.Visibility = _clear || _pad is not null ? Visibility.Collapsed : Visibility.Visible;
        _width = Math.Min(_pad is not null ? KeysWide : small ? Small : _clear ? Slim : Wide, _window.Frame.Width / _window.UiScale - 2 * Edge);
        // The notes stand to the right of everything else, which keeps its width.
        var beside = 0.0;
        if (_notes is not null && _pad is null && !_clear)
        {
            beside = Math.Min(NewsWide, _window.Frame.Width / _window.UiScale - 2 * Edge - _width);
            _notesBox.Margin = new Thickness(_width, Pad, Pad, Pad);
            _width += beside;
            _content.Margin = new Thickness(Pad, Pad - 8, Pad + beside, 0);
            _help.Margin = new Thickness(Pad + 18, 0, Pad + 18 + beside, Pad);
        }
        _notesBox.Visibility = beside > 0 ? Visibility.Visible : Visibility.Collapsed;
        PaintNotes();
        _back.Background = Low ? Theming.Plate : Theming.Ground;
        (_panel.HorizontalAlignment, _panel.VerticalAlignment) = Low ? (HorizontalAlignment.Center, VerticalAlignment.Bottom) : (HorizontalAlignment.Left, VerticalAlignment.Top);
        _panel.Width = _width;
        // It is in the window it belongs to now.
        var home = Low ? _lowRoot : _root;
        if (_panel.Parent == home) return;
        ((Grid)_panel.Parent).Children.Remove(_panel);
        home.Children.Add(_panel);
    }

    /// <summary>Whether nothing but this menu lies over the film or game.</summary>
    private void Clear(bool on)
    {
        if (_clear == on) return;
        _clear = on;
        _window.Playback.Bare = on;
    }

    // ---- Levels ----

    private void ShowLevel(int way)
    {
        var level = _levels[^1];
        var items = level.Items().ToList();
        var had = _pad is not null;
        _pad = null;
        var body = level.Writing is { } writing ? Keys(writing) : null;
        var first = _bar is not null && _levels.Count == 1;
        if (_fades) { _fades = false; Set(_panel, UIElement.OpacityProperty, 1); }
        // Only a film or a game is worth seeing. What a list leads to is about the same picture.
        level.Clear = _at is null && _window.VideoUnder && (items.Any(i => i.Pictured) || _levels.Count > 1 && _levels[^2].Clear);
        // Back to the card the list fades as it is, while the card comes up in its place.
        var fades = first && way < 0 && Low && !level.Clear && !had && _panel.Visibility == Visibility.Visible;
        if (level.Clear != _clear)
        {
            Clear(level.Clear);
            Shape();
            Darken(260);
        }
        else if (had || _pad is not null) Shape();
        var small = _at is not null || _clear;
        var help = _clear && body is null ? HelpHigh : 0;
        var old = _shown;
        _list = new MenuList(small ? 50 : 56, small ? 20 : 23) { VerticalAlignment = VerticalAlignment.Top };
        _list.Highlighted += i => { SayHelp(); ShowNotes(i.About); };
        _list.Chosen += Choose;
        _list.Pointed += () => Read(false);
        if (!fades) Header(level.Title, small);
        var room = Room(small, help);
        _list.Fill(items, level.Index);
        _list.Height = small ? Math.Min(room, _list.ContentHeight) : Low ? _list.Fits(room) : room;
        _list.Focus(_list.Index, moving: false); // Now that it knows how much is in view.
        _reading = false;
        PaintNotes();
        _list.Active = true;
        SayHelp();
        _shown = body ?? _list;
        if (body is not null) { body.Measure(new Size(_width, High)); _list.Height = body.DesiredSize.Height; }
        _height = small ? _list.Height + _top.Height + 2 * SmallPad + help : Low ? Pad - 8 + _top.Height + _list.Height + (body is null && items.Any(i => !string.IsNullOrEmpty(i.About) || !string.IsNullOrEmpty(i.Help)) ? LineHigh : Pad - 8) : High;
        // On the first level of the quick menu there is only its card.
        _panel.IsHitTestVisible = !fades;
        _panel.Visibility = first && !fades ? Visibility.Collapsed : Visibility.Visible;
        _barBox.Visibility = _bar is not null && _clear ? Visibility.Collapsed : Visibility.Visible;
        if (_bar is not null) _bar.CardShown = first;
        var shown = ++_shows;
        if (fades) { FadeList(shown); return; }

        _lists.Children.Clear();
        _panel.BeginAnimation(FrameworkElement.HeightProperty, null);
        if (way != 0)
        {
            // The old list leaves to one side while the new one comes from the other.
            old.IsHitTestVisible = false;
            old.Height = Math.Min(double.IsNaN(old.Height) ? old.ActualHeight : old.Height, _list.Height);
            _lists.Children.Add(old);
            var (gone, come) = (new TranslateTransform(), new TranslateTransform());
            (old.RenderTransform, _shown.RenderTransform) = (gone, come);
            Ui.Animate(gone, TranslateTransform.XProperty, -way * 90, 200);
            Ui.Animate(old, UIElement.OpacityProperty, 0, 130);
            Ui.Animate(come, TranslateTransform.XProperty, 0, 280, way * 130);
            Ui.Animate(_shown, UIElement.OpacityProperty, 1, 220, 0);
            if (_at is not null || Low && !first && _levels.Count > (way > 0 ? 2 : 1)) Ui.Animate(_panel, FrameworkElement.HeightProperty, _height, 220, _panel.ActualHeight);
            else if (Low && way > 0) Ui.Animate(_panel, UIElement.OpacityProperty, 1, 180, 0);
        }
        _lists.Children.Add(_shown);
        _panel.Height = _height;
    }

    /// <summary>Counts what was shown, and whether the last list is still on its way out.</summary>
    private int _shows;
    private bool _fades;

    private async void FadeList(int shown)
    {
        _fades = true;
        Ui.Animate(_panel, UIElement.OpacityProperty, 0, 140);
        await Task.Delay(160);
        if (shown != _shows || !IsOpen) return; // Something else is there by now, or all of it is on its way out.
        _fades = false;
        _panel.Visibility = Visibility.Collapsed;
        Set(_panel, UIElement.OpacityProperty, 1);
        _lists.Children.Clear();
        _lists.Children.Add(_shown);
    }

    /// <summary>How much of the panel is left for the lines.</summary>
    private double Room(bool small, double help) => small ? High - 2 * SmallPad - _top.Height - help
        : Low ? ListHigh - (Pad - 8) - _top.Height - LineHigh
        : High - (Pad - 8) - _top.Height - (_cardBox.Child is null ? 0 : CardHigh + 16) - LineHigh;
    /// <summary>The room for what is said about the highlighted line.</summary>
    private const double LineHigh = 92;

    /// <summary>The keys to write on, with what is wrong or what it is for under them.</summary>
    private FrameworkElement Keys(MenuWriting w)
    {
        var said = Ui.Label(w.Help, 21, Theming.Dim, maxWidth: 840);
        var pad = _pad = new WordPad(w.Empty, w.Enter, w.Most ?? OwnPresets.LongestName, true, text =>
        {
            if (_levels[^1].Writing != w) return; // Saved already, and on its way out.
            if (w.Done(text) is { } wrong) { said.Text = wrong; said.Foreground = Ui.Danger; }
            else Back(w.Backs);
        });
        pad.Offer(w.Start);
        Keyboard.Focus(_window); // Not a browser under it.
        return new Border { Child = Ui.Stack(pad, said.Margin(6, 8, 0, 0)), Padding = new Thickness(10, 4, 0, 12), VerticalAlignment = VerticalAlignment.Top };
    }

    // While somebody writes, these come here first.
    public void OnText(string text) => _pad?.OnText(text);
    /// <summary>A digit on a keyboard sends an emoji from the card of the party.</summary>
    public bool OnDigit(int digit) => IsOpen && _bar is not null && _levels.Count == 1 && _bar.OnDigit(digit);
    public void Paste() => _pad?.Paste();
    /// <summary>Esc never deletes, so the Back that follows leaves the keys.</summary>
    public void OnEscape() => _pad?.OnEscape();
    public bool OnPad(Core.PadButton b) => Asks && _pad!.OnPad(b);

    private void Header(string title, bool small)
    {
        _top.Children.Clear();
        var below = _levels.Count > 1;
        _top.Height = small ? below ? 48 : 0 : 60;
        if (small && !below) return;
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent };
        var name = Ui.Label(title, small ? 19 : 27, small ? Theming.Dim : Ui.Text, true, small ? 320 : below ? 480 : 360);
        name.TextWrapping = TextWrapping.NoWrap;
        name.VerticalAlignment = VerticalAlignment.Center;
        if (below)
        {
            line.Children.Add(MenuIcons.Draw("M14.5 5.5L8 12 14.5 18.5", small ? 20 : 26, Theming.Dim, 2.4).Margin(small ? 16 : 10, 0, 10, 0));
            line.Cursor = Cursors.Hand;
            line.MouseLeftButtonUp += (_, e) => { e.Handled = true; Back(); };
        }
        else if (title == "VibeCast") line.Children.Add(Ui.Logo(36).Margin(6, 0, 8, 0));
        else name.Margin(10, 0, 0, 0);
        line.Children.Add(name);
        _top.Children.Add(line);
        if (small || below) return;
        _clock.Text = DateTime.Now.ToString("t");
        (_clock.HorizontalAlignment, _clock.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Center);
        _top.Children.Add(_clock.Margin(0, 0, 10, 0));
    }

    /// <summary>A list in place of what is shown. Back returns from it.</summary>
    internal void Push(string title, Func<IEnumerable<MenuItem>> items)
    {
        _levels[^1].Index = _list.Index;
        _levels.Add(new(title, items));
        ShowLevel(1);
        Reposition();
    }

    /// <summary>A card of its own in the quick menu, see <see cref="QuickBar.Over"/>.</summary>
    internal void Push(Func<BarCard> card, Action gone)
    {
        if (_bar is null) return;
        if (_levels.Count > 1) Back(_levels.Count - 1);
        _bar.Over(card, gone, true);
        SayHelp();
    }

    /// <summary>To this part of the quick menu, if that is up.</summary>
    internal bool To(string section)
    {
        if (!Quick) return false;
        if (_levels.Count > 1) Back(_levels.Count - 1);
        return _bar!.To(section);
    }

    private void Choose(MenuItem item)
    {
        if (!IsOpen) return; // It is on its way out.
        if (item.Sub is { } sub)
        {
            if (_bar is not null && _levels.Count == 1 && BarCard.Of(item) is not null) { _bar.Over(() => BarCard.Of(item), null); SayHelp(); return; }
            Push(item.Label, sub);
            return;
        }
        if (item.Write is { } write)
        {
            if (write() is not { } writing) return;
            _levels[^1].Index = _list.Index;
            _levels.Add(new(item.Label, () => []) { Writing = writing });
            ShowLevel(1);
            Reposition();
            return;
        }
        if (item.Then == Then.Stay)
        {
            item.Do();
            if (item.About is not null) { Read(true); return; }
            if (item.Backs is { } backs) { Back(backs()); return; }
            if (item.Relists && IsOpen && !(_bar is not null && _levels.Count == 1))
            {
                ShowLevel(0);
                _list.Focus(Math.Max(0, _list.IndexOf(item.Label)), moving: false);
                return;
            }
            if (IsOpen) { _list.Refresh(); if (_levels.Count == 1) _bar?.Fill(); }
            return;
        }
        if (item.Then == Then.Leave) _closed = null;
        if (item.Then != Then.Open) Close();
        item.Do();
    }

    private void Back(int lists = 1)
    {
        while (_bar is not null && _levels.Count == 1 && lists > 0 && _bar.Back()) if (--lists == 0) return;
        if (_levels.Count <= lists) { Close(); return; }
        _levels.RemoveRange(_levels.Count - lists, lists);
        ShowLevel(-1);
        Reposition();
    }

    // ---- Release notes ----

    /// <summary>Those of one, or all.</summary>
    private void ShowNotes(string? about)
    {
        if (_notes is null || _news.All(n => n.Name != about)) about = null;
        if (about == _about) return;
        _about = about;
        _notes?.Fill(about is null ? _news : _news.Where(n => n.Name == about).ToList());
    }

    /// <summary>Whether the keys scroll the notes. A list of lines is what they go back to.</summary>
    private void Read(bool on)
    {
        if (_reading == on || on && (_notes is not { Scrolls: true } || _notesBox.Visibility != Visibility.Visible)) return;
        _reading = on;
        PaintNotes();
        _list.Active = !on;
        Sounds.Play(Cue.Move);
        SayHelp();
    }

    private void PaintNotes()
    {
        _notesBox.BorderBrush = _reading ? Theming.Accent : Brushes.Transparent;
        if (_notes is not null) _notes.Active = _reading;
    }

    private void SayHelp() => _help.Text = _reading ? "Up and Down scroll. Left returns to the menu." : InHand.Say((_list.Selected?.Help ?? "") + (_list.Selected?.About is not null && _list.Selected.Then == Then.Stay && _notes is { Scrolls: true } ? " Press OK to scroll through them." : ""));

    // ---- Looks ----

    private void ShowCard(MenuCard? card)
    {
        _cardBox.Child = null;
        _cardBox.Margin = new Thickness(0);
        if (card is null) return;
        var width = _width - 2 * Pad;
        var round = new RectangleGeometry(new Rect(0, 0, width, CardHigh), 18, 18);
        round.Freeze();
        var picture = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0 };
        var dark = new LinearGradientBrush(Color.FromArgb(0x30, 8, 10, 13), Color.FromArgb(0xE8, 8, 10, 13), 90);
        dark.Freeze();
        var title = Ui.Label(card.Title, 27, bold: true);
        var detail = Ui.Label(card.Detail, 19);
        title.TextWrapping = detail.TextWrapping = TextWrapping.NoWrap;
#pragma warning disable CS0618 // For plugins from before.
        card.Write?.Invoke(detail, width - 40);
#pragma warning restore CS0618
        detail.Opacity = 0.8;
        var words = Ui.Stack(card.Beside is { } beside ? RatingMarks.Beside(title, beside(title.FontSize)) : title, detail);
        words.VerticalAlignment = VerticalAlignment.Bottom;
        var body = new Grid { Width = width, Height = CardHigh, Clip = round, Children = { new Rectangle { Fill = card.Fill ?? Theming.PanelHigh }, picture, new Rectangle { Fill = dark } } };
        if (card.Mark is not null && card.Picture is null)
        {
            var mark = card.Mark(54);
            (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
            body.Children.Add(mark.Margin(0, 18, 20, 0));
        }
        body.Children.Add(words.Margin(20, 0, 20, card.Progress > 0 ? 24 : 16));
        if (card.Progress > 0)
        {
            var grow = new ScaleTransform(1, 1);
            body.Children.Add(new Rectangle { Fill = Track, Height = 5, VerticalAlignment = VerticalAlignment.Bottom });
            body.Children.Add(new Rectangle
            {
                Fill = Theming.Accent, Height = 5, Width = width * Math.Clamp(card.Progress, 0, 1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = grow,
            });
            Launcher.Move(grow, ScaleTransform.ScaleXProperty, 1, 700, 260, from: 0);
        }
        _cardBox.Child = body;
        _cardBox.Margin = new Thickness(0, 0, 0, 16);
        if (card.Picture is not null) Load(card.Picture);

        async void Load(Task<BitmapSource?> loading)
        {
            BitmapSource? image;
            try { image = await loading; }
            catch (Exception e) when (Errors.IsNetwork(e)) { return; }
            if (image is null || _cardBox.Child != body) return;
            picture.Source = image;
            Ui.Animate(picture, UIElement.OpacityProperty, 1, 350);
        }
    }
    private static readonly Brush Track = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255));

    /// <summary>Two soft lights, one in the colour of the app that is open.</summary>
    private void Light(Color? colour)
    {
        _lights.Children.Clear();
        if (colour is not { } c) return;
        _lightBox.Clip = Theming.Outline(new Rect(0, 0, _width, High), 28);
        Add(Color.FromArgb(0x5C, c.R, c.G, c.B), -330, -420, 900);
        Add(MenuLook.Thin(Theming.Now.Second, 0x38), 180, 640, 760);

        void Add(Color light, double x, double y, double size)
        {
            var brush = new RadialGradientBrush(light, Color.FromArgb(0, light.R, light.G, light.B));
            brush.Freeze();
            var e = new Ellipse { Width = size, Height = size, Fill = brush };
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            _lights.Children.Add(e);
        }
    }

    // ---- Coming and going ----

    private void Arrive()
    {
        Set(_size, ScaleTransform.ScaleXProperty, 1);
        Set(_size, ScaleTransform.ScaleYProperty, 1);
        var wait = _over ? 50 : 0; // Its window is drawn for the first time meanwhile, and a game may keep the graphics card busy.
        if (_bar is null) Launcher.Move(_panel, UIElement.OpacityProperty, 1, 160, wait, from: 0); else Set(_panel, UIElement.OpacityProperty, 1);
        Darken(260);
        if (_bar is not null)
        {
            Set(_slide, TranslateTransform.XProperty, 0);
            if (_over) _shade.BeginAnimation(UIElement.OpacityProperty, null);
            _bar.Arrive(wait + 20); // Its window shows from the third picture on.
            return;
        }
        Launcher.Move(_slide, TranslateTransform.XProperty, 0, _over ? 440 : 380, wait, from: -_width * 0.6);
        Launcher.Move(_lightMove, TranslateTransform.XProperty, 0, 1100, from: -220);
        if (_cardBox.Child is not null) Launcher.Move(_cardBox, UIElement.OpacityProperty, 1, 320, 70, from: 0);
        _list.Arrive(-46, 130);
    }

    /// <summary>The whole page behind a menu at the side, and only its lower part behind the bar.</summary>
    private void Darken(int ms)
    {
        if (_over) return;
        _dimmer.Fade(_clear || _bar is not null ? 0 : Dark, ms);
        if (Low) Ui.Animate(_shade, UIElement.OpacityProperty, 1, ms); else { _low?.Vanish(ms); _outside.Close(); }
    }

    private void ArriveSmall()
    {
        Set(_slide, TranslateTransform.XProperty, 0);
        Launcher.Move(_panel, UIElement.OpacityProperty, 1, 120, from: 0);
        Launcher.Move(_size, ScaleTransform.ScaleXProperty, 1, 200, from: 0.9);
        Launcher.Move(_size, ScaleTransform.ScaleYProperty, 1, 200, from: 0.9);
        _list.Arrive(-14, 20);
    }

    private static void Set(IAnimatable target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        ((DependencyObject)target).SetValue(property, value);
    }

    /// <summary>
    /// The window is as high as the screen, so the panel can move and change its height without the window doing so.
    /// Clicks beside the panel fall through.
    /// </summary>
    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        if (_at is { } at)
        {
            var width = _width * s;
            var x = Math.Clamp(at.X, 0, Math.Max(0, view.Width - width - 12 * s));
            var wanted = at.Y / s;
            var y = Math.Clamp(wanted, 0, Math.Max(0, view.Height / s - _height - 12));
            (_size.CenterX, _size.CenterY) = ((at.X - x) / s, wanted - y);
            _panel.Margin = new Thickness(0, y, 0, 0);
            _overlay.ShowAt(_window.PointAt(x, 0), width, view.Height, s);
            _overlay.Raise();
            return;
        }
        if (Low)
        {
            var low = LowWindow();
            // The page may end above the edge of a tall window, and the bar with it.
            var below = Math.Max(0, view.Height - _window.Frame.Bottom) / s;
            (_barBox.Margin, _panel.Margin) = (new Thickness(0, 0, 0, below), new Thickness(0, 0, 0, QuickBar.Low + below));
            if (_overlay.IsVisible) _overlay.Vanish(120);
            low.ShowAt(_window.PointAt(0, view.Height - (QuickBar.Tall + below) * s), view.Width, (QuickBar.Tall + below) * s, s);
            low.Raise();
            if (!_over) _outside.Place(new System.Windows.Interop.WindowInteropHelper(low).Handle);
            return;
        }
        // On a wide screen it comes out of the dark beside the page, so its window needs some room there.
        var side = Math.Min(_window.Frame.X, _width * 0.6 * s);
        _panel.Margin = new Thickness(Edge + side / s, Edge, 0, 0);
        _overlay.ShowAt(_window.PointAt(_window.Frame.X - side, 0), Math.Min(view.Width, side + (_width + 2 * Edge) * s), view.Height, s);
        _overlay.Raise();
        if (!_over) _dimmer.Place(_overlay);
    }

    /// <summary>It was closed, whatever opened it.</summary>
    public event Action? Gone;

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        ThemeView.Menu(false);
        var side = _clear;
        Clear(false);
        _bar?.DropAside();
        Leave(side);
        var closed = _closed;
        _closed = null;
        closed?.Invoke();
        Gone?.Invoke();
    }

    private const int Settle = 800;

    /// <summary>Until some pictures of the page came one right after the other, or it is clear that they will not.</summary>
    private static async Task Calm()
    {
        const int enough = 8, atMost = 4000;
        var (calm, before, clock) = (0, 0L, System.Diagnostics.Stopwatch.StartNew());
        var even = new TaskCompletionSource();
        void Drawn(object? s, EventArgs e)
        {
            var now = clock.ElapsedMilliseconds;
            calm = now - before < 40 ? calm + 1 : 0;
            before = now;
            if (calm >= enough) even.TrySetResult();
        }
        CompositionTarget.Rendering += Drawn;
        await Task.WhenAny(even.Task, Task.Delay(atMost));
        CompositionTarget.Rendering -= Drawn;
    }

    /// <param name="side">It was beside a picture that changes.</param>
    private async void Leave(bool side)
    {
        var turn = ++_turn;
        var small = _at is not null;
        _tick.Stop();
        _dimmer.Fade(0, 180);
        Ui.Animate(_shade, UIElement.OpacityProperty, 0, 180);
        _outside.Close();
        Ui.Animate(_panel, UIElement.OpacityProperty, 0, small ? 90 : 170);
        _bar?.Depart();
        if (!small && (_bar is null || side)) Launcher.Move(_slide, TranslateTransform.XProperty, -_width * 0.45, 190, ease: new CubicEase { EasingMode = EasingMode.EaseIn });
        await Task.Delay(small ? 100 : 200);
        if (turn != _turn) return;
        // Nothing of it is left to see, and the mouse goes through it. To hide a window WPF waits until everything is drawn, and that took half a second
        // while the page that was chosen in here was being built. So that comes when the page is there.
        _dimmer.Hide();
        _low?.Park();
        await Task.Delay(Settle);
        await Calm();
        if (turn == _turn) Vanish();
    }

    /// <summary>Opens the list behind the line with this name.</summary>
    internal void Point(string label)
    {
        if (_bar is not null && _levels.Count == 1) { _bar.Find(label); return; }
        for (var i = 0; i < _list.Count; i++) if (_list[i].Label == label) { _list.Focus(i, moving: false); return; }
    }

    internal void Into(string label)
    {
        if (_bar is not null && IsOpen && _levels.Count == 1) { if (_bar.Find(label)) Choose(_bar.Selected!); return; }
        if (!IsOpen || _list.IndexOf(label) is not (>= 0 and var i)) return;
        _list.Focus(i, moving: false);
        Choose(_list.Selected!);
    }

    /// <summary>What closing the menu does, such as playing on. For a menu that takes its place.</summary>
    internal Action Closed => IsOpen && _closed is { } c ? c : () => { };

    /// <summary>Closes it without going on with what is under it, which is going away.</summary>
    internal void Drop() { _closed = null; Close(); }

    /// <summary>In front of what came up after it.</summary>
    internal void Raise() { if (IsOpen) Front.Raise(); }

    /// <summary>Shows the switches as they are now.</summary>
    public void Refresh()
    {
        if (!IsOpen) return;
        if (_levels.Count == 1) _bar?.Fill();
        _list.Refresh();
        SayHelp();
    }

    /// <summary>Off the screen at once, for when something else takes all of it.</summary>
    public void Vanish()
    {
        _turn++;
        Clear(false);
        _tick.Stop();
        _overlay.Hide();
        _dimmer.Hide();
        _low?.Hide();
        _shade.BeginAnimation(UIElement.OpacityProperty, null);
        _outside.Close();
        _lists.Children.Clear();
        _cardBox.Child = null;
        _barBox.Child = null;
    }

    public void OnNav(Nav key)
    {
        ThemeView.MenuMoves();
        if (_pad is { } pad)
        {
            if (!pad.OnNav(key) && key is Nav.Back or Nav.Menu) Back();
            return;
        }
        if (_bar is not null && _levels.Count == 1)
        {
            if (key == Nav.Back && _bar.Back()) return;
            if (key is Nav.Play or Nav.PlayPause or Nav.Pause && _window.PlayPause(key)) return;
            if (key is Nav.Back or Nav.Menu or Nav.Play or Nav.PlayPause) Close(); else _bar.OnNav(key);
            return;
        }
        if (_bar is not null && key is (Nav.Play or Nav.PlayPause or Nav.Pause) && _window.PlayPause(key)) return;
        if (_reading && key is not (Nav.Menu or Nav.Play or Nav.PlayPause))
        {
            if (key is Nav.Up or Nav.Down) _notes!.ScrollBy(key == Nav.Up ? -200 : 200);
            else if (key is Nav.PageUp or Nav.PageDown) _notes!.ScrollBy(key == Nav.PageUp ? -700 : 700);
            else if (key is Nav.Back or Nav.Left or Nav.Select) Read(false);
        }
        else if (key == Nav.Back) Back();
        else if (key is Nav.Menu or Nav.Play or Nav.PlayPause) Close();
        else if (!_list.OnNav(key))
        {
            if (key == Nav.Left && _levels.Count > 1) Back();
            else if (key == Nav.Right) Read(true);
        }
    }

    /// <summary>For checks: what is highlighted, and where.</summary>
    internal string Describe() => $"menu open={IsOpen} visible={Front.IsVisible} level={_levels.Count} title={(_levels.Count > 0 ? _levels[^1].Title : "")} {_bar?.Describe()} "
        + $"index={_list.Index}/{_list.Count} item={_list.Selected?.Label} value={_list.Selected?.Value?.Invoke()} on={_list.Selected?.On?.Invoke()} dim={Dim:0.00}"
        + (_notes is null ? "" : $" reading={_reading} at {_notes.At:0} notes [{_notes.Said}]")
        + (_pad is { } pad ? $" writing={pad.Text} real={pad.Real}" : "");
}

/// <summary>
/// Darkens everything in the main window, films and websites included, which WPF cannot draw over. It is a plain black window that Windows
/// itself blends, so fading it costs next to nothing at any size. Clicks go through it to the main window, never to a website.
/// </summary>
internal sealed class Dimmer(Window main) : UIElement
{
    private static readonly DependencyProperty LevelProperty = DependencyProperty.Register("Level", typeof(double), typeof(Dimmer), new PropertyMetadata(0.0, (d, _) => ((Dimmer)d).Blend()));
    private nint _window;
    private bool _shown;

    public double Level => _shown ? (double)GetValue(LevelProperty) : 0;

    public void Fade(double to, int ms)
    {
        if (to > 0 || _shown) BeginAnimation(LevelProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));
    }

    /// <summary>Over the main window's content, and directly behind <paramref name="over"/>.</summary>
    public void Place(Window over)
    {
        var owner = new WindowInteropHelper(main).Handle;
        if (_window == 0)
        {
            // A black rectangle that has no frame, is not in the taskbar and never takes the keyboard.
            _window = CreateWindowExW(0x80000 | 0x08000000 | 0x80, "STATIC", "", 0x80000000 | 4, 0, 0, 0, 0, owner, 0, 0, 0);
            SetLayeredWindowAttributes(_window, 0, 0, 2);
        }
        GetClientRect(owner, out var r);
        var corner = new Corner();
        ClientToScreen(owner, ref corner);
        SetWindowPos(_window, new WindowInteropHelper(over).Handle, corner.X, corner.Y, r.R - r.L, r.B - r.T, 0x10 | 0x40);
        _shown = true;
    }

    private void Blend()
    {
        if (_window != 0) SetLayeredWindowAttributes(_window, 0, (byte)((double)GetValue(LevelProperty) * 255), 2);
    }

    public void Hide()
    {
        BeginAnimation(LevelProperty, null);
        if (!_shown) return;
        _shown = false;
        ShowWindow(_window, 0);
    }

    private struct Corner { public int X, Y; }
    private struct Box { public int L, T, R, B; }
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern bool ClientToScreen(nint hwnd, ref Corner p);
}
