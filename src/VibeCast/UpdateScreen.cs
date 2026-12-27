using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The one page for updates. It looks for new versions of VibeCast and of every plugin, shows them side by side with what they bring, downloads all of them with one
/// press, and restarts once. Its last picture is the first one of the update screen, see <see cref="Curtain"/>, so the two look like one.
/// Closing it before that calls the restart off. What was asked for goes on arriving, and the card offers it.
/// </summary>
internal sealed class UpdateScreen : Screen
{
    internal enum Stage { Looking, Offer, Going, Ready, Failed, Nothing, Leaving }
    private enum Area { Buttons, Lines, Notes }

    private const double Side = 110, ListWidth = 780, Top = 60, MostHigh = 112, LeastHigh = 76;
    private const int LookMs = 700, ReadyMs = 900, LeaveMs = 620;
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }, Sink = new CubicEase { EasingMode = EasingMode.EaseIn }, Swing = new SineEase { EasingMode = EasingMode.EaseInOut };

    private readonly MainWindow _window;
    private readonly bool _go;
    private readonly Action<UpdateScreen> _restart;
    private readonly Grid _page = new();
    private readonly Grid _found = new() { Opacity = 0 };
    private readonly TextBlock _title = Ui.Label("", 50, bold: true), _detail = Ui.Label("", 24, Theming.Dim, maxWidth: ListWidth);
    private readonly StackPanel _lines = new();
    private readonly ScrollViewer _scroll;
    private readonly NewsView _notes = new(22, true);
    private readonly LookBorder _notesPanel;
    private readonly ChipRow _buttons = new() { HoverFocus = true, Active = true };
    private readonly StackPanel _middle = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _middleTitle = Centred(46, true), _middleDetail = Centred(25, false);
    private readonly Viewbox _logo = Ui.Logo(140);
    private readonly ScaleTransform _logoSize = new(1, 1);
    private readonly Grid _dark;
    private readonly List<UpdateLine> _all = [];
    private Area _area = Area.Buttons;
    private int _at;
    private int _turn; // Goes up with each new beginning, and when the page is gone. Whatever still waits for an older one stops.
    private Dictionary<string, string> _problems = [];

    internal Stage Now { get; private set; }
    /// <summary>What the page says, for scripted checks.</summary>
    internal string Said => $"{Now}: {(Now is Stage.Looking or Stage.Nothing or Stage.Leaving ? $"{_middleTitle.Text} {_middleDetail.Text}" : $"{_title.Text} {_detail.Text}")} [{string.Join(", ", _all.Select(l => l.Said))}] buttons {string.Join("/", _buttons.Children.OfType<Chip>().Select(c => c.Label))} at {_area} {_at}";

    /// <param name="go">It was asked to update already, so that begins as soon as it is known what there is.</param>
    /// <param name="restart">Everything is here and the page has made way.</param>
    public UpdateScreen(MainWindow window, bool go, Action<UpdateScreen> restart)
    {
        (_window, _go, _restart) = (window, go, restart);
        Background = Theming.Ground; // Solid, so that nothing shines through.
        ClipToBounds = true;
        Children.Add(Glow());

        _scroll = new ScrollViewer { Content = _lines, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        var left = new Grid { Width = ListWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Side, Top, 0, 56), RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto } } };
        left.Children.Add(Ui.Stack(_title, _detail.Margin(0, 6, 0, 26)));
        Grid.SetRow(_scroll, 1);
        left.Children.Add(_scroll);
        Grid.SetRow(_buttons, 2);
        left.Children.Add(_buttons.Margin(0, 24, 0, 0));
        _notesPanel = new LookBorder { Background = Theming.Panel, CornerRadius = new CornerRadius(26), Padding = new Thickness(38, 34, 24, 10), Margin = new Thickness(Side + ListWidth + 50, Top + 8, Side, 60), BorderThickness = new Thickness(2.5), BorderBrush = Brushes.Transparent, Child = _notes };
        _notesPanel.MouseEnter += (_, _) => { if (!Pointer.Hidden) To(Area.Notes); };
        _found.Children.Add(left);
        _found.Children.Add(_notesPanel);
        _page.Children.Add(_found);

        // The mark and the words stand where the update screen has them.
        _logo.RenderTransformOrigin = new Point(0.5, 0.5);
        _logo.RenderTransform = _logoSize;
        _logo.HorizontalAlignment = HorizontalAlignment.Center;
        _middle.Children.Add(_logo.Margin(0, 330, 0, 0));
        _middle.Children.Add(_middleTitle.Margin(0, 40, 0, 0));
        _middle.Children.Add(_middleDetail.Margin(0, 14, 0, 0));
        _dark = CurtainLight();
        SizeChanged += (_, e) => _page.MaxWidth = Middle.Beside(e.NewSize.Width) > 0 ? Middle.Width : double.PositiveInfinity;
        Children.Add(_dark);
        Children.Add(_page);
        Children.Add(_middle);
        PreviewMouseWheel += (_, e) => { if (!_scroll.IsMouseOver) { e.Handled = true; _notes.ScrollBy(-e.Delta); } };
        InHand.While(this, () => _detail.Text = InHand.Say(_detailSaid));
        Begin(go);
    }

    private static TextBlock Centred(double size, bool bold)
    {
        var t = Ui.Label("", size, bold ? null : Theming.Dim, bold, 1300);
        (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
        return t;
    }

    // ---- What happens ----

    private bool Gone(int turn) => turn != _turn || _window.Ends;

    private async void Begin(bool go)
    {
        var turn = ++_turn;
        _problems = [];
        Enter(Stage.Looking);
        var clock = Environment.TickCount64;
        var (updates, plugins) = (_window.Updates, _window.Plugins);
        var list = plugins.Refresh();
        var app = updates.CheckToEnd();
        // It is enough to know what there is. Fetching it goes on meanwhile. One that waits already goes in as it is when GitHub takes long to answer.
        while (updates.Checking && !(updates.Ready && Environment.TickCount64 - clock > 5000)) { await Task.Delay(50); if (Gone(turn)) return; }
        await Task.WhenAny(list, Task.Delay(5000));
        if (clock + LookMs - Environment.TickCount64 is > 0 and var rest) await Task.Delay((int)rest); // A page that only flashes by says nothing.
        if (Gone(turn)) return;
        Find();
        if (_all.Count == 0)
        {
            if (updates.Trouble is null && plugins.ListProblem is null) Enter(Stage.Nothing);
            else Enter(Stage.Failed);
            return;
        }
        if (go) Go(app); else Enter(Stage.Offer);
    }

    /// <summary>Fetches everything at once: VibeCast, and the plugins one after the other. Then restarts.</summary>
    private async void Go(Task? app = null)
    {
        var turn = ++_turn;
        _problems = [];
        Enter(Stage.Going);
        app ??= _window.Updates.Ready ? Task.CompletedTask : _window.Updates.CheckToEnd();
        var own = _all.Any(l => l.Id is null);
        var problems = await _window.Plugins.UpdateAll(own);
        await app;
        if (Gone(turn)) return;
        _problems = problems;
        if (own && !_window.Updates.Ready) _problems[""] = _window.Updates.Trouble ?? "The update failed";
        Tell();
        if (_problems.Count > 0) { Enter(Stage.Failed); return; }
        Finish();
    }

    /// <summary>Everything is here: a moment to see that, and the page turns into the update screen.</summary>
    private async void Finish()
    {
        var turn = ++_turn;
        Enter(Stage.Ready);
        await Task.Delay(ReadyMs);
        if (Gone(turn)) return;
        Enter(Stage.Leaving);
        await Task.Delay(LeaveMs);
        if (Gone(turn)) return;
        _restart(this);
    }

    /// <summary>What there is to update, with what is here already and only waits for the restart.</summary>
    private void Find()
    {
        var (updates, plugins) = (_window.Updates, _window.Plugins);
        _all.Clear();
        _lines.Children.Clear();
        var own = updates.Possible && (updates.Ready || updates.Busy);
        if (own) Add(new(null, updates.Coming));
        foreach (var (m, release) in plugins.Updatable(own)) Add(new(m.Id, plugins.NewsOf(m, release.Version)));
        foreach (var m in plugins.Installed.Where(m => _all.All(l => l.Id != m.Id)))
            if (own && plugins.Coming(m.Id) is { } later) Add(new(m.Id, plugins.NewsOf(m, later)));
            else if (plugins.RunsStill(m.Id) is not null) Add(new(m.Id, plugins.NewsOf(m, m.Version)));
        Tell();

        void Add(UpdateLine line)
        {
            var i = _all.Count;
            _all.Add(line);
            line.MouseEnter += (_, _) => { if (!Pointer.Hidden) { _at = i; To(Area.Lines); } };
            line.MouseLeftButtonUp += (_, e) => { e.Handled = true; _at = i; To(Area.Lines); };
            _lines.Children.Add(line);
        }
    }

    /// <summary>How far each one is.</summary>
    public void Tell()
    {
        if (Now is Stage.Leaving) return;
        var (updates, plugins) = (_window.Updates, _window.Plugins);
        var own = _all.Any(l => l.Id is null);
        var left = plugins.Updatable(own).Select(u => u.Plugin.Id).ToHashSet();
        foreach (var line in _all)
        {
            var (id, wrong) = (line.Id, _problems.GetValueOrDefault(line.Id ?? ""));
            var share = id is null ? updates.Share : plugins.Fetching is { } f && f.Id == id ? f.Share : null;
            var here = id is null ? updates.Ready && !updates.Busy : !left.Contains(id);
            if (wrong is not null) line.Show(0, wrong, UpdateLine.How.Wrong);
            else if (share is { } s) line.Show(s, s >= 0.995 ? "Preparing…" : $"{s:0%}", UpdateLine.How.Coming);
            else if (here) line.Show(1, "Ready", UpdateLine.How.Here);
            else line.Show(0, Now is Stage.Going ? "Waiting" : "", UpdateLine.How.Coming);
        }
        if (Now is Stage.Going) Detail($"{_all.Count(l => l.Is == UpdateLine.How.Here)} of {_all.Count} ready. VibeCast restarts once when everything is downloaded.{Back}");
    }

    private string Back => _window.Together.Party is null ? "" : " You come back to the party.";
    private string _detailSaid = "";
    private void Detail(string text) => _detail.Text = InHand.Say(_detailSaid = text);

    // ---- What is seen ----

    private void Enter(Stage to)
    {
        Now = to;
        _buttons.Clear();
        switch (to)
        {
            case Stage.Looking:
                (_middleTitle.Text, _middleDetail.Text) = ("Checking for updates…", "");
                break;
            case Stage.Nothing:
                var n = _window.Plugins.Installed.Count;
                (_middleTitle.Text, _middleDetail.Text) = ("Everything is up to date", $"VibeCast {Updates.Version}{(n == 0 ? "" : n == 1 ? " and 1 plugin" : $" and {n} plugins")}");
                Ui.Move(_logoSize, ScaleTransform.ScaleXProperty, 1, 700, from: 0.8, ease: Spring);
                Ui.Move(_logoSize, ScaleTransform.ScaleYProperty, 1, 700, from: 0.8, ease: Spring);
                Button("OK", Leave);
                Button("What's new", () => { Leave(); _window.ShowChanges(); });
                break;
            case Stage.Offer:
                _title.Text = _all.Count == 1 ? "Update available" : $"{_all.Count} updates available";
                Detail($"VibeCast restarts once to install {(_all.Count == 1 ? "it" : "everything")}. That takes about ten seconds.{Back}");
                Button(_all.Count == 1 ? "Update now" : "Update all", () => Go());
                Button("Later", Leave);
                break;
            case Stage.Going:
                _title.Text = _all.Count == 1 ? "Downloading the update" : "Downloading updates";
                Button("Cancel", Leave);
                Tell();
                break;
            case Stage.Ready:
                _title.Text = "Ready to install";
                Detail("VibeCast restarts now.");
                Button("Cancel", Leave);
                break;
            case Stage.Failed when _all.Count == 0:
                (_middleTitle.Text, _middleDetail.Text) = ("Couldn't check for updates", _window.Plugins.ListProblem is { } list && _window.Updates.Trouble is null ? list : $"{_window.Updates.Trouble}. Check the internet connection.");
                Button("Try again", () => Begin(_go));
                Button("Later", Leave);
                break;
            case Stage.Failed:
                var ready = _all.Count(l => l.Is == UpdateLine.How.Here);
                _title.Text = _all.Count == 1 ? "The update couldn't be downloaded" : ready == 0 ? "The updates couldn't be downloaded" : "Some updates couldn't be downloaded";
                Detail(string.Join(" ", _problems.Where(p => p.Key != "").Select(p => p.Value).Distinct().Append(_problems.TryGetValue("", out var own) ? own + "." : "").Where(t => t != "")));
                Button("Try again", () => Begin(true));
                if (ready > 0) Button($"Install {(ready == 1 ? "the one that is ready" : $"the {ready} that are ready")}", Finish);
                Button("Later", Leave);
                break;
            case Stage.Leaving: Depart(); break;
        }
        _area = Area.Buttons;
        _buttons.Focus(0);
        // The buttons are under whatever is shown.
        var middle = to is Stage.Looking or Stage.Nothing or Stage.Leaving || to is Stage.Failed && _all.Count == 0;
        if (to != Stage.Leaving) Swap(middle);
        Paint();
        if (to is Stage.Looking) Wave(); else if (to is not Stage.Leaving) Calm();

        void Button(string label, Action act) => _buttons.Add(label, act);
    }

    private bool? _inMiddle;
    private void Swap(bool middle)
    {
        if (_inMiddle == middle) return;
        var first = _inMiddle is null;
        _inMiddle = middle;
        // One row of buttons, which goes to where it is needed.
        (_buttons.Parent as Panel)?.Children.Remove(_buttons);
        if (middle) { _buttons.HorizontalAlignment = HorizontalAlignment.Center; _middle.Children.Add(_buttons.Margin(0, 44, 0, 0)); }
        else { _buttons.HorizontalAlignment = HorizontalAlignment.Left; ((Grid)_scroll.Parent).Children.Add(_buttons.Margin(0, 24, 0, 0)); }
        Ui.Move(_middle, OpacityProperty, middle ? 1 : 0, first ? 420 : 240, from: first ? 0 : null);
        Ui.Move(_found, OpacityProperty, middle ? 0 : 1, 260);
        (_found.IsHitTestVisible, _middle.IsHitTestVisible) = (!middle, middle);
        if (middle) return;
        // The lines come up one after the other, and the notes from the side.
        var high = Math.Clamp((ActualHeight - 330) / Math.Max(1, _all.Count) - 14, LeastHigh, MostHigh);
        for (var i = 0; i < _all.Count; i++)
        {
            _all[i].Height = high;
            _all[i].Arrive(60 + 70 * i);
        }
        _at = 0;
        Notes(true);
        var from = new TranslateTransform();
        _notesPanel.RenderTransform = from;
        Ui.Move(from, TranslateTransform.XProperty, 0, 620, 160, from: 90);
        Ui.Move(_notesPanel, OpacityProperty, 1, 420, 160, from: 0);
    }

    private bool _waving;
    /// <summary>The waves of the mark go out for as long as it looks.</summary>
    private void Wave()
    {
        if (_waving || !SystemParameters.ClientAreaAnimation) return;
        _waving = true;
        var parts = ((Canvas)_logo.Child).Children;
        for (var i = 1; i < 3; i++)
            parts[i].BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(650)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(180 * i), EasingFunction = Swing });
    }

    private void Calm()
    {
        if (!_waving) return;
        _waving = false;
        foreach (UIElement part in ((Canvas)_logo.Child).Children) Ui.Move(part, OpacityProperty, 1, 200);
    }

    /// <summary>The lines are drawn into the mark, which grows out of them, and it is as dark as on the update screen that opens over this.</summary>
    private void Depart()
    {
        (_middleTitle.Text, _middleDetail.Text) = (_window.Updates.Ready ? "Updating VibeCast" : _all.Count == 1 ? $"Updating {_all[0].News.Name}" : "Updating your plugins", "Closing VibeCast");
        (_buttons.Parent as Panel)?.Children.Remove(_buttons);
        if (_lines.IsDescendantOf(this))
        {
            // Out of the list, which would cut them off at its edges.
            var from = _lines.TransformToAncestor(this).Transform(new Point());
            (_lines.Width, _lines.HorizontalAlignment, _lines.VerticalAlignment, _lines.Margin) = (_lines.ActualWidth, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(from.X, from.Y, 0, 0));
            _scroll.Content = null;
            Children.Insert(Children.IndexOf(_middle), _lines);
            UpdateLayout();
        }
        for (var i = 0; i < _all.Count; i++) _all[i].GoTo(new Point(ActualWidth / 2, 400), this, 45 * i);
        Ui.Move(_title, OpacityProperty, 0, 200);
        Ui.Move(_detail, OpacityProperty, 0, 200);
        Ui.Move(_notesPanel, OpacityProperty, 0, 260);
        Ui.Move(_dark, OpacityProperty, 1, 480);
        Ui.Move(_middle, OpacityProperty, 1, 360, 200);
        Ui.Move(_logoSize, ScaleTransform.ScaleXProperty, 1, 420, 180, from: 0.4, ease: Spring);
        Ui.Move(_logoSize, ScaleTransform.ScaleYProperty, 1, 420, 180, from: 0.4, ease: Spring);
        // As there, where the bar is 640 from the top and the words under it.
        var bar = new Rectangle { Width = 620, Height = 8, RadiusX = 4, RadiusY = 4, Fill = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 640, 0, 0), Opacity = 0 };
        Children.Add(bar);
        Ui.Move(bar, OpacityProperty, 1, 300, 300);
        _middleTitle.Margin = new Thickness(0, 40, 0, 0);
        _middleDetail.Margin = new Thickness(0, 694 - 510 - 61, 0, 0);
    }

    private void Notes(bool anew)
    {
        if (_all.Count == 0) return;
        _notes.Fill([_all[Math.Clamp(_at, 0, _all.Count - 1)].News], true);
        if (!anew) Ui.Move(_notes, OpacityProperty, 1, 220, from: 0.2);
    }

    private void To(Area area)
    {
        if (Now is Stage.Leaving || _inMiddle == true) return;
        _area = area;
        Paint();
    }

    private int _noted = -1;
    private void Paint()
    {
        _buttons.Active = _area == Area.Buttons;
        for (var i = 0; i < _all.Count; i++) _all[i].Mark(i == _at, _area == Area.Lines && i == _at);
        _notes.Active = _area == Area.Notes;
        _notesPanel.BorderBrush = _area == Area.Notes ? Theming.Accent : Brushes.Transparent;
        if (_noted != (_noted = _at)) Notes(false);
        if (_area == Area.Lines && _at < _all.Count) _all[_at].BringIntoView();
    }

    /// <summary>The colours of the look, very soft, in two corners.</summary>
    private static Grid Glow()
    {
        var (near, far) = (new Rectangle(), new Rectangle());
        var g = new Grid { IsHitTestVisible = false, Children = { near, far } };
        void Colour()
        {
            near.Fill = Light(Theming.Now.Accent, 0x4A, new(0.12, -0.05), 0.75);
            far.Fill = Light(Theming.Now.Touch == LookTouch.None ? Color.FromRgb(0xB0, 0x20, 0x8A) : Theming.Now.Second, 0x36, new(0.92, 1.02), 0.7);
        }
        Colour();
        Theming.While(g, Colour);
        return g;

        static Brush Light(Color c, byte most, Point at, double round)
        {
            var b = new RadialGradientBrush { Center = at, GradientOrigin = at, RadiusX = round * 0.8, RadiusY = round * 1.3 };
            foreach (var (r, share) in Fall) b.GradientStops.Add(new(MenuLook.Thin(c, (byte)(most * share)), r));
            b.Freeze();
            return b;
        }
    }

    private static readonly (double At, double Share)[] Fall = [(0, 1), (0.25, 0.879), (0.5, 0.5625), (0.75, 0.191), (1, 0)];

    /// <summary>The background of the update screen, as VibeCast.Updating works it out.</summary>
    private static Grid CurtainLight()
    {
        var g = new Grid { Background = Ui.Background, Opacity = 0, IsHitTestVisible = false };
        var lights = new[] { (X: 0.16, Y: -0.10, R: 1.15, C: Color.FromRgb(254, 172, 31)), (X: 0.86, Y: 0.02, R: 1.05, C: Color.FromRgb(182, 52, 163)), (X: 0.58, Y: 1.12, R: 0.85, C: Color.FromRgb(38, 84, 187)) };
        g.SizeChanged += (_, e) =>
        {
            g.Children.Clear();
            foreach (var l in lights)
            {
                var at = new Point(l.X * e.NewSize.Width, l.Y * e.NewSize.Height);
                var b = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = at, GradientOrigin = at, RadiusX = l.R * e.NewSize.Height, RadiusY = l.R * e.NewSize.Height };
                foreach (var (r, share) in Fall) b.GradientStops.Add(new(MenuLook.Thin(l.C, (byte)(127 * share)), r));
                b.Freeze();
                g.Children.Add(new Rectangle { Fill = b });
            }
        };
        return g;
    }

    // ---- Buttons ----

    private void Leave() => _window.Over.Close();

    public override bool OnNav(Nav key)
    {
        if (Now is Stage.Leaving) return true; // It restarts any moment.
        if (key is Nav.PageUp or Nav.PageDown) { _notes.ScrollBy(key == Nav.PageUp ? -600 : 600); return true; }
        if (_inMiddle == true) return key is not Nav.Back && (_buttons.OnNav(key) || true);
        switch (_area)
        {
            case Area.Buttons when key == Nav.Up: Go(Area.Lines, _all.Count - 1); return true;
            case Area.Buttons when key == Nav.Right && _buttons.Index == _buttons.Children.Count - 1: Go(Area.Notes, _at); return true;
            case Area.Buttons: return _buttons.OnNav(key) || key != Nav.Back;
            case Area.Lines when key == Nav.Up: if (_at > 0) Go(Area.Lines, _at - 1); return true;
            case Area.Lines when key == Nav.Down: if (_at < _all.Count - 1) Go(Area.Lines, _at + 1); else Go(Area.Buttons, _at); return true;
            case Area.Lines when key is Nav.Right or Nav.Select: Go(Area.Notes, _at); return true;
            case Area.Lines when key == Nav.Back: Go(Area.Buttons, _at); return true;
            case Area.Notes when key == Nav.Up: _notes.ScrollBy(-200); return true;
            case Area.Notes when key == Nav.Down: _notes.ScrollBy(200); return true;
            case Area.Notes when key is Nav.Left or Nav.Back: Go(Area.Lines, _at); return true;
            default: return true;
        }

        void Go(Area area, int at)
        {
            Sounds.Play(Cue.Move);
            _at = Math.Max(0, at);
            To(area);
        }
    }

    public override void OnShown()
    {
        Ui.Move(this, OpacityProperty, 1, 260, from: 0);
        _window.Updates.Changed += Tell;
        _window.Plugins.Changed += Tell;
    }

    public override void Close()
    {
        _turn++;
        _window.Updates.Changed -= Tell;
        _window.Plugins.Changed -= Tell;
    }
}

/// <summary>One thing that is updated: its icon in a ring that fills while it arrives and closes around a check, its versions, and how far it is.</summary>
internal sealed class UpdateLine : Grid
{
    internal enum How { Coming, Here, Wrong }

    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.9 };
    private readonly LookBorder _box = new() { Background = Theming.Panel, CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(2.5), BorderBrush = Brushes.Transparent };
    private readonly Ring _ring = new() { Width = 70, Height = 70 };
    private readonly TextBlock _state = Ui.Label("", 22, Theming.Dim, maxWidth: 300);
    private readonly LookBorder _check;
    private readonly ScaleTransform _checkSize = new(0, 0), _size = new(1, 1);
    private readonly TranslateTransform _move = new();

    /// <summary>The plugin, or null for VibeCast itself.</summary>
    public string? Id { get; }
    public News News { get; }
    public How Is { get; private set; }
    internal string Said => $"{News.Name} {News.Range} {_state.Text}".TrimEnd();

    public UpdateLine(string? id, News news)
    {
        (Id, News) = (id, news);
        Cursor = Cursors.Hand;
        var icon = id is null ? (FrameworkElement)Ui.Logo(38) : MenuIcons.Draw(news.Icon, 32, Theming.Text);
        (icon.HorizontalAlignment, icon.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var tick = MenuIcons.Draw(MenuIcons.Check, 16, Theming.OnAccent, 3.4);
        (tick.HorizontalAlignment, tick.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _check = new LookBorder { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Theming.Accent, Child = tick, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _checkSize };
        var badge = new Grid { Width = 70, Height = 70, Children = { _ring, icon, _check }, Margin = new Thickness(20, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center };
        var changes = news.Versions.Sum(v => v.Items.Count);
        var words = Ui.Stack(Ui.Label(news.Name, 27, bold: true), Ui.Label(news.Range + (changes == 0 ? "" : changes == 1 ? "   ·   1 change" : $"   ·   {changes} changes"), 20, Theming.Dim).Margin(0, 2, 0, 0));
        words.VerticalAlignment = VerticalAlignment.Center;
        _state.VerticalAlignment = VerticalAlignment.Center;
        _state.TextAlignment = TextAlignment.Right;
        var row = new DockPanel { Children = { badge, _state.Margin(16, 0, 28, 0), words } };
        DockPanel.SetDock(badge, Dock.Left);
        DockPanel.SetDock(_state, Dock.Right);
        Children.Add(_box);
        Children.Add(row);
        Margin = new Thickness(0, 0, 0, 14);
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _size, _move } };
    }

    public void Show(double share, string text, How how)
    {
        if (_state.Text != text) _state.Text = text;
        _state.Foreground = how == How.Wrong ? Ui.Danger : how == How.Here ? Theming.Accent : Theming.Dim;
        _ring.To(share);
        if (Is == how) return;
        Is = how;
        var on = how == How.Here ? 1 : 0;
        Ui.Move(_checkSize, ScaleTransform.ScaleXProperty, on, on == 1 ? 460 : 160, on * 140, ease: on == 1 ? Spring : null);
        Ui.Move(_checkSize, ScaleTransform.ScaleYProperty, on, on == 1 ? 460 : 160, on * 140, ease: on == 1 ? Spring : null);
    }

    /// <param name="read">What it brings stands beside the list.</param>
    /// <param name="focus">The buttons go here.</param>
    public void Mark(bool read, bool focus)
    {
        _box.Background = read ? Theming.PanelHigh : Theming.Panel;
        _box.BorderBrush = focus ? Theming.Accent : Brushes.Transparent;
    }

    public void Arrive(int delay)
    {
        Ui.Move(this, OpacityProperty, 1, 380, delay, from: 0);
        Ui.Move(_move, TranslateTransform.YProperty, 0, 560, delay, from: 70);
    }

    /// <summary>Flies to that point and is gone there.</summary>
    public void GoTo(Point to, Visual over, int delay)
    {
        var here = TransformToAncestor(over).Transform(new Point(ActualWidth / 2, ActualHeight / 2));
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        Ui.Move(_move, TranslateTransform.XProperty, to.X - here.X, 420, delay, ease: ease);
        Ui.Move(_move, TranslateTransform.YProperty, to.Y - here.Y, 420, delay, ease: ease);
        Ui.Move(_size, ScaleTransform.ScaleXProperty, 0.1, 420, delay, ease: ease);
        Ui.Move(_size, ScaleTransform.ScaleYProperty, 0.1, 420, delay, ease: ease);
        Ui.Move(this, OpacityProperty, 0, 260, delay + 160);
    }

    /// <summary>A circle that fills clockwise from the top.</summary>
    private sealed class Ring : FrameworkElement
    {
        private const double Wide = 5;
        private static readonly DependencyProperty ShareProperty = DependencyProperty.Register("Share", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        private double _goal;

        /// <summary>Glides there, because what arrives is told in steps.</summary>
        public void To(double share)
        {
            if (share == _goal) return;
            Ui.Animate(this, ShareProperty, _goal = share, 320);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var (share, r, c) = (Math.Clamp((double)GetValue(ShareProperty), 0, 1), RenderSize.Width / 2 - Wide / 2, new Point(RenderSize.Width / 2, RenderSize.Height / 2));
            dc.DrawEllipse(Theming.Tint, null, c, r, r);
            if (share <= 0.002) return;
            var pen = new Pen(Theming.Accent, Wide) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (share >= 0.998) { dc.DrawEllipse(null, pen, c, r, r); return; }
            var a = share * 2 * Math.PI;
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(new Point(c.X, c.Y - r), false, false);
                g.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, pen, arc);
        }
    }
}
