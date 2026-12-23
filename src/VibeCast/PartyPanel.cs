using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The party at the right of the screen, over whatever is on: what plays, how it goes for everybody, what to do, and the queue. Nothing is paused by it.
/// </summary>
public sealed class PartyPanel
{
    private const double Wide = 640, Side = 28, Inner = Wide - 2 * Side, Across = 4, TilesAcross = 5;
    private const int MostQueued = 30, AfterMs = 250;

    private sealed record Spot(Border Ring, string Id, Action Do);

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly TextBlock _about = Ui.Label("", 20, Ui.Dim, maxWidth: Inner), _hint = Ui.Label("", 18, Ui.Dim), _peopleTitle = Heading(), _nextTitle = Heading(), _sum = Ui.Label("", 20, Ui.Dim, maxWidth: Inner);
    private readonly StackPanel _now = new(), _do = new(), _people = new(), _next = new();
    private readonly StackPanel _all;
    private readonly Border _view;
    private readonly TranslateTransform _slide = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Dictionary<Panel, (string Is, List<List<Spot>> Rows)> _built = [];
    private readonly Dictionary<string, Grid> _thumbs = [];
    private CancellationTokenSource _gone = new();
    private List<List<Spot>> _rows = [];
    private (int Row, int At) _at;
    private Rectangle? _played;
    private TextBlock? _time;
    private double _moved;
    private long _closed = -AfterMs;
    private bool _takes;

    public bool IsOpen { get; private set; }
    /// <summary>Buttons are meant for this, or were a moment ago, so a game leaves them alone. Asked from its own thread.</summary>
    internal bool Takes => Volatile.Read(ref _takes) || Environment.TickCount64 - Volatile.Read(ref _closed) < AfterMs;
    /// <summary>The width it takes at the right edge.</summary>
    internal double Width => IsOpen ? Wide : 0;
    internal Window Window => _overlay;

    private static TextBlock Heading() => Ui.Label("", 22, bold: true).Margin(2, 24, 0, 8);

    internal PartyPanel(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        _all = Ui.Stack(_now, _sum.Margin(4, 12, 0, 0), _do.Margin(0, 16, 0, 0), _peopleTitle, _people, _nextTitle, _next);
        _all.RenderTransform = _slide;
        _all.VerticalAlignment = VerticalAlignment.Top;
        var head = Ui.Stack(Ui.Label("Party", 36, bold: true), _about);
        head.Margin = new Thickness(4, 0, 0, 18);
        DockPanel.SetDock(head, Dock.Top);
        _hint.Margin = new Thickness(4, 14, 0, 0);
        DockPanel.SetDock(_hint, Dock.Bottom);
        var body = new Canvas { ClipToBounds = true, Children = { _all }, Background = Brushes.Transparent };
        _all.Width = Inner;
        _view = new Border { Child = body };
        _overlay = new OverlayWindow(window, new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(Side, 34, Side, 24), Child = new DockPanel { Children = { head, _hint, _view } },
        });
        _view.SizeChanged += (_, _) => Follow();
        _all.SizeChanged += (_, _) => Follow();
        body.MouseWheel += (_, e) => { e.Handled = true; Scroll(_moved - e.Delta); };
        _tick.Tick += (_, _) => Tick();
        InHand.Changed += () => { if (IsOpen) Hint(); };
        together.Changed += Fill;
        together.Heres += Fill;
    }

    internal void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        Volatile.Write(ref _takes, true);
        Keyboard.Focus(_window); // Not a browser under it.
        _gone = new();
        (_at, _moved, _rows) = ((0, 0), 0, []);
        _slide.BeginAnimation(TranslateTransform.YProperty, null);
        _slide.Y = 0;
        Hint();
        Fill();
        First();
        Reposition();
        _together.Note.Reposition(); // One that is still up makes room.
        _tick.Start();
    }

    /// <summary>The way back to the party if one is away, and otherwise the first thing to do.</summary>
    private void First()
    {
        var row = _together.MayGo ? 0 : _rows.FindIndex(r => r.Count > 0 && r[0].Id.StartsWith("do/"));
        _at = (Math.Max(0, row), 0);
        Paint();
    }

    private void Hint() => _hint.Text = InHand.Say("Press Back to close this.");

    // ---- What it shows ----

    /// <summary>Only what is another is built again, so that nothing blinks and the focus stays.</summary>
    internal void Fill()
    {
        if (!IsOpen) return;
        if (_together.Party is not { } party) { Close(); return; }
        var focused = Focused?.Id;
        _about.Text = _together.IsHost ? party.Open ? "You're the host. Everyone can pause." : "You're the host. You control what plays." : $"{_together.Name(party.Host)} is the host and controls what plays.";
        _sum.Text = _together.Summary();
        _sum.Visibility = _sum.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var may = _together.MayGo;
        Part(_now, $"{party.Now?.Item.Id} {party.Now?.Paused} {may} {_together.IsHost}", () => Now(party));
        var tiles = _together.Tiles().ToList();
        Part(_do, string.Join('|', tiles.Select(t => $"{t.Label} {t.Icon} {t.First} {t.Count}")), () => Lines(tiles, (int)TilesAcross, Tile, _do));
        var crowd = _together.Crowd();
        _peopleTitle.Text = crowd.Count == 1 ? "In the party: only you" : $"In the party: {crowd.Count}";
        Part(_people, $"{party.Host}#{string.Join('|', crowd.Select(p => $"{p} {_together.StateOf(p.Id)} {_together.SayOf(p.Id)}"))}", () => Lines(crowd, (int)Across, p => Member(p, party), _people));
        _nextTitle.Text = party.Queue.Count == 0 ? "Up next" : $"Up next: {party.Queue.Count}";
        Part(_next, string.Join('|', party.Queue.Select(i => $"{i.Id} {_together.Name(i.By)}")), () => Queue(party));

        _rows = [.. new Panel[] { _now, _do, _people, _next }.SelectMany(p => _built[p].Rows).Where(r => r.Count > 0)];
        // The tiles do something else now, but the one at the same place is still about the same.
        var row = _rows.FindIndex(r => r.Any(s => s.Id == focused));
        if (row >= 0) _at = (row, _rows[row].FindIndex(s => s.Id == focused));
        _at.Row = Math.Clamp(_at.Row, 0, Math.Max(0, _rows.Count - 1));
        if (_rows.Count > 0) _at.At = Math.Clamp(_at.At, 0, _rows[_at.Row].Count - 1);
        Paint();
        Tick();
    }

    private void Part(Panel into, string now, Func<List<List<Spot>>> build)
    {
        if (_built.TryGetValue(into, out var b) && b.Is == now) return;
        into.Children.Clear();
        _built[into] = (now, build());
    }

    private Spot Make(string id, FrameworkElement what, Action act, double round = 16, double pad = 7, Brush? rest = null)
    {
        var ring = new Border { Child = what, Padding = new Thickness(pad), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(round), Cursor = Cursors.Hand, Tag = rest ?? Brushes.Transparent };
        var spot = new Spot(ring, id, act);
        ring.MouseEnter += (_, _) => { if (!Pointer.Hidden) To(spot, false); };
        ring.MouseLeftButtonUp += (_, e) => { e.Handled = true; To(spot, false); Sounds.Play(Cue.Select); act(); };
        return spot;
    }

    private static List<List<Spot>> Lines<T>(IReadOnlyList<T> all, int across, Func<T, Spot> make, Panel into)
    {
        var rows = new List<List<Spot>>();
        foreach (var some in all.Chunk(across))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var row = some.Select(make).ToList();
            foreach (var s in row) line.Children.Add(s.Ring);
            rows.Add(row);
            into.Children.Add(line);
        }
        return rows;
    }

    private Grid Thumb(PartyItem item, double wide, double high)
    {
        var key = $"{item.Id} {wide}";
        if (!_thumbs.TryGetValue(key, out var t)) _thumbs[key] = t = PartyLook.Thumb(_window, item, wide, high, 10, _gone.Token);
        (t.Parent as Panel)?.Children.Remove(t);
        return t;
    }

    private List<List<Spot>> Now(Party party)
    {
        (_played, _time) = (null, null);
        if (party.Now is not { } on)
        {
            _now.Children.Add(new Border
            {
                Background = Ui.Panel, CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 18, 22, 20),
                Child = Ui.Stack(Ui.Label("Nothing is playing", 24, bold: true), Ui.Label(_together.IsHost ? "Play a film, video or game, and it opens for everyone." : $"What {_together.Name(party.Host)} plays opens here too.", 20, Ui.Dim, maxWidth: Inner - 50)),
            });
            return [];
        }
        const double wide = 208, high = 117;
        var picture = new Grid { Width = wide, Height = high, VerticalAlignment = VerticalAlignment.Center, Children = { Thumb(on.Item, wide, high) } };
        var state = Ui.Label(on.Paused ? "Paused" : "Now playing", 18, Ui.Accent, true);
        var title = Ui.Label(on.Item.Title, 24, bold: true, maxWidth: Inner - wide - 50);
        (title.MaxHeight, title.TextTrimming) = (66, TextTrimming.CharacterEllipsis);
        _time = Ui.Label("", 18, Ui.Dim);
        var words = Ui.Stack(state, title, _time);
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(18, 0, 0, 0));
        DockPanel.SetDock(picture, Dock.Left);
        _played = new Rectangle { Fill = Ui.Accent, Height = 5, Width = 0, RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left };
        var line = new Grid { Height = 5, Margin = new Thickness(0, 12, 0, 0), Children = { new Rectangle { Fill = Ui.PanelHigh, RadiusX = 2, RadiusY = 2 }, _played } };
        if (on.Item.App == PartyItem.Game) line.Visibility = Visibility.Collapsed;
        var spot = Make("now", Ui.Stack(new DockPanel { Children = { picture, words } }, line), Main, 18, 13, Ui.Panel);
        _now.Children.Add(spot.Ring);
        return _together.MayGo || _together.MayPause ? [[spot]] : [];
    }

    /// <summary>To the party, or its film pauses.</summary>
    private void Main() { if (_together.MayGo) _together.Go(); else _together.TogglePause(); }

    private Spot Tile(Together.QuickOne t)
    {
        var icon = MenuIcons.Draw(t.Icon, 30, t.First ? Ui.OnAccent : Ui.Text);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var top = new Grid { Height = 54, Width = 54, HorizontalAlignment = HorizontalAlignment.Center, Children = { new Ellipse { Fill = t.First ? Ui.Accent : Ui.PanelHigh }, icon } };
        if (t.Count > 0)
        {
            var count = Ui.Label(t.Count > 9 ? "9+" : $"{t.Count}", 15, Ui.OnAccent, true);
            (count.HorizontalAlignment, count.VerticalAlignment, count.TextWrapping) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.NoWrap);
            top.Children.Add(new Border { Background = Ui.Accent, CornerRadius = new CornerRadius(12), MinWidth = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -6, 0), Child = count });
        }
        var label = Ui.Label(t.Label, 17);
        (label.HorizontalAlignment, label.TextAlignment, label.TextWrapping, label.TextTrimming) = (HorizontalAlignment.Center, TextAlignment.Center, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var all = Ui.Stack(top, label.Margin(0, 6, 0, 0));
        all.Width = Inner / TilesAcross - 14;
        return Make($"do/{t.Label}", all, t.Do, pad: 4);
    }

    private Spot Member(Person p, Party party)
    {
        var how = _together.StateOf(p.Id);
        var face = PartyLook.Member(p, 92, how, party.Host == p.Id);
        face.HorizontalAlignment = HorizontalAlignment.Center;
        var name = Ui.Label(_together.Name(p.Id), 20, bold: true);
        var state = Ui.Label(_together.SayOf(p.Id), 16, how == PartyIs.Nothing ? Ui.Dim : PartyLook.Sign(how).Tone);
        (name.HorizontalAlignment, name.TextWrapping, name.TextTrimming) = (HorizontalAlignment.Center, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        (state.HorizontalAlignment, state.TextAlignment, state.Height, state.TextTrimming) = (HorizontalAlignment.Center, TextAlignment.Center, 44, TextTrimming.CharacterEllipsis);
        var all = Ui.Stack(face, name.Margin(0, 6, 0, 0), state);
        all.Width = Inner / Across - 14;
        return Make($"who/{p.Id}", all, () => _together.Person(p), pad: 4);
    }

    private List<List<Spot>> Queue(Party party)
    {
        if (party.Queue.Count == 0) { _next.Children.Add(Ui.Label("The queue is empty. Highlight or play a video, then choose Add to queue here.", 19, Ui.Dim, maxWidth: Inner).Margin(2, 0, 0, 0)); return []; }
        var rows = new List<List<Spot>>();
        foreach (var (n, item) in party.Queue.Take(MostQueued).Index())
        {
            const double wide = 116, high = 65;
            var number = Ui.Label($"{n + 1}", 20, Ui.Dim, true);
            (number.Width, number.VerticalAlignment) = (32, VerticalAlignment.Center);
            var title = Ui.Label(item.Title, 20, bold: true, maxWidth: Inner - wide - 80);
            (title.TextWrapping, title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            var words = Ui.Stack(title, Ui.Label(item.By == _window.Link.Me?.Id ? "Added by you" : $"Added by {_together.Name(item.By)}", 17, Ui.Dim));
            (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(16, 0, 0, 0));
            var line = new DockPanel { Children = { number, new Grid { Children = { Thumb(item, wide, high) } }, words } };
            var spot = Make($"next/{item.Id}", line, () => _window.ShowMenu(null, () => _together.QueueItem(item), item.Title), 14, 6);
            _next.Children.Add(spot.Ring);
            rows.Add([spot]);
        }
        if (party.Queue.Count > MostQueued) _next.Children.Add(Ui.Label($"And {party.Queue.Count - MostQueued} more", 18, Ui.Dim).Margin(8, 6, 0, 0));
        return rows;
    }

    private void Tick()
    {
        if (_together.Party?.Now is not { } on || _time is null || _played is null) return;
        _played.Width = (Inner - 32) * (_together.Part ?? 0);
        _time.Text = on.Item.App == PartyItem.Game ? $"Runs on {_together.Name(on.Item.By) switch { "You" => "your PC", var n => $"{n}'s PC" }}" : _together.Place;
    }

    // ---- Moving ----

    private Spot? Focused => _at.Row < _rows.Count && _at.At < _rows[_at.Row].Count ? _rows[_at.Row][_at.At] : null;

    private void To(Spot spot, bool follow)
    {
        var row = _rows.FindIndex(r => r.Contains(spot));
        if (row < 0) return;
        _at = (row, _rows[row].IndexOf(spot));
        Paint(follow);
    }

    private void Paint(bool follow = true)
    {
        var on = Focused;
        foreach (var s in _rows.SelectMany(r => r)) (s.Ring.BorderBrush, s.Ring.Background) = (s == on ? Ui.Accent : Brushes.Transparent, s == on ? Ui.PanelHigh : (Brush)s.Ring.Tag);
        if (follow) Follow();
    }

    /// <summary>What has the focus is in sight, with a little of what comes after it.</summary>
    private void Follow()
    {
        if (Focused is not { } on || !on.Ring.IsDescendantOf(_all) || _view.ActualHeight <= 0) return;
        var top = on.Ring.TranslatePoint(new Point(), _all).Y;
        var bottom = top + on.Ring.ActualHeight;
        var to = _moved;
        if (_at.Row == 0) to = 0;
        else if (top - 60 < to) to = top - 60;
        else if (bottom + 60 > to + _view.ActualHeight) to = bottom + 60 - _view.ActualHeight;
        Scroll(to);
    }

    private void Scroll(double to)
    {
        to = Math.Clamp(to, 0, Math.Max(0, _all.ActualHeight - _view.ActualHeight));
        if (to == _moved) return;
        _moved = to;
        Ui.Animate(_slide, TranslateTransform.YProperty, -to, 200);
    }

    public void OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Back or Nav.Menu: Close(); return;
            case Nav.Select: Focused?.Do(); return;
            case Nav.PlayPause or Nav.Play or Nav.Pause when _together.MayPause: _together.TogglePause(); return;
            case Nav.Up or Nav.Down:
                var to = _at.Row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to >= _rows.Count) { if (key == Nav.Down) Scroll(double.MaxValue); return; }
                // To what lies under it, and not to the same number, for the lines have different many.
                var part = (_at.At + 0.5) / Math.Max(1, Slots(_rows[_at.Row]));
                _at = (to, Math.Clamp((int)(part * Slots(_rows[to])), 0, _rows[to].Count - 1));
                break;
            case Nav.Left or Nav.Right:
                var at = _at.At + (key == Nav.Left ? -1 : 1);
                if (_at.Row >= _rows.Count || at < 0 || at >= _rows[_at.Row].Count) return;
                _at.At = at;
                break;
            default: return;
        }
        Sounds.Play(Cue.Move);
        Paint();
    }

    private static int Slots(List<Spot> row) => row[0].Id.StartsWith("do/") ? (int)TilesAcross : row[0].Id.StartsWith("who/") ? (int)Across : 1;

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - Wide * s, 0), Wide * s, view.Height, s);
        Raise();
    }

    /// <summary>What a film shows over itself stays under this, and a menu over it.</summary>
    internal void Raise()
    {
        if (!IsOpen) return;
        _overlay.Raise();
        _window.Escape.Raise();
    }

    public event Action? Closed;
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Volatile.Write(ref _closed, Environment.TickCount64);
        Volatile.Write(ref _takes, false);
        _tick.Stop();
        _gone.Cancel();
        _thumbs.Clear();
        _built.Clear();
        _rows = [];
        foreach (var p in new[] { _now, _do, _people, _next }) p.Children.Clear();
        _overlay.Vanish(140);
        Closed?.Invoke();
    }

    internal string Describe() => $"panel open={IsOpen} focus={Focused?.Id} sum={_sum.Text} rows={string.Join(" / ", _rows.Select(r => string.Join(",", r.Select(s => s.Id.StartsWith("do/") ? s.Id[3..] : s.Id.StartsWith("who/") ? $"{_together.Name(s.Id[4..])}={_together.SayOf(s.Id[4..])}" : s.Id.Split('/')[0]))))}";
}
