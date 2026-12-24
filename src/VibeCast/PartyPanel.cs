using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The party at the right of the screen, over whatever is on: everybody in it, reactions, what plays, the queue right under it, and the few things to do.
/// Without a party it is where one starts. Nothing is paused by it.
/// </summary>
public sealed class PartyPanel
{
    private const double Edge = 20, Wide = 640, Side = 26, Inner = Wide - Edge - 2 * Side, Across = 4, Tiles = 5, SeatWide = (Inner - 16) / Across, MenuWide = 430;
    private const int MostQueued = 30, CardWide = 150, CardHigh = 180, AfterMs = 250, MostAsked = 3;

    private sealed record Spot(Border Ring, string Id, Action Do);

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly Outside _outside;
    private readonly TextBlock _title = Ui.Label("Party", 36, bold: true), _about = Ui.Label("", 20, Ui.Dim, maxWidth: Inner), _hint = Ui.Label("", 18, Ui.Dim), _nextTitle = Ui.Label("", 22, bold: true).Margin(4, 12, 0, 6);
    private readonly StackPanel _people = new(), _react = new(), _now = new(), _big = new(), _do = new(), _next = new(), _code = new();
    internal PartyPhones Phones { get; }
    private readonly Border _stage;
    private readonly Canvas _air = new() { IsHitTestVisible = false };
    private readonly Halo _halo = new();
    /// <summary>The queue, one beside the other, and how far it is moved along.</summary>
    private StackPanel? _strip;
    private double _along;
    private readonly StackPanel _lines;
    private readonly Grid _all;
    private readonly Border _view, _shut, _box;
    private readonly TranslateTransform _slide = new(), _come = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Dictionary<Panel, (string Is, List<List<Spot>> Rows)> _built = [];
    private readonly Dictionary<string, Grid> _thumbs = [];
    private readonly Dictionary<string, FrameworkElement> _seats = [];
    private HashSet<string>? _sat;
    /// <summary>Those who just left. They wave, and their seat goes after them.</summary>
    private readonly Dictionary<string, (Person Who, int Place)> _byes = [];
    private readonly Dictionary<string, (Person Who, int Place)> _were = [];
    private CancellationTokenSource _gone = new();
    private List<List<Spot>> _rows = [];
    private (int Row, int At) _at;
    private Rectangle? _played;
    private TextBlock? _time;
    private double _moved;
    private Point? _mouse;
    private bool _menu;
    private long _closed = -AfterMs;
    private bool _takes, _had;

    public bool IsOpen { get; private set; }
    /// <summary>Buttons are meant for this, or were a moment ago, so a game leaves them alone. Asked from its own thread.</summary>
    internal bool Takes => Volatile.Read(ref _takes) || Environment.TickCount64 - Volatile.Read(ref _closed) < AfterMs;
    /// <summary>The width it takes at the right edge.</summary>
    internal double Width => IsOpen ? Wide : 0;
    internal Window Window => _overlay;
    /// <summary>What takes the clicks beside it.</summary>
    internal nint Around => _outside.Handle;

    internal PartyPanel(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        var light = new RadialGradientBrush(Color.FromRgb(0x3A, 0x33, 0x4E), Color.FromRgb(0x1B, 0x1E, 0x24)) { Center = new Point(0.5, 0.35), GradientOrigin = new Point(0.5, 0.35), RadiusX = 0.75, RadiusY = 0.9 };
        light.Freeze();
        _stage = new Border { Background = light, CornerRadius = new CornerRadius(24), Padding = new Thickness(8, 10, 8, 4), Child = _people };
        _lines = Ui.Stack(_stage, _react.Margin(0, 10, 0, 0), _now.Margin(0, 10, 0, 0), _big.Margin(0, 10, 0, 0), _nextTitle, _next, _do.Margin(0, 4, 0, 0), _code);
        _all = new Grid { Width = Inner, RenderTransform = _slide, VerticalAlignment = VerticalAlignment.Top, Children = { _lines, _halo, _air } };
        var cross = MenuIcons.Draw("M6 6L18 18M18 6L6 18", 24, Ui.Dim);
        _shut = new Border { Child = cross, Background = Brushes.Transparent, Padding = new Thickness(10), CornerRadius = new CornerRadius(22), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        _shut.MouseEnter += (_, _) => _shut.Background = Ui.PanelHigh;
        _shut.MouseLeave += (_, _) => _shut.Background = Brushes.Transparent;
        _shut.MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); };
        var head = new Grid { Margin = new Thickness(4, 0, 0, 16), Children = { Ui.Stack(_title, _about), _shut } };
        DockPanel.SetDock(head, Dock.Top);
        _hint.Margin = new Thickness(4, 12, 0, 0);
        DockPanel.SetDock(_hint, Dock.Bottom);
        var body = new Canvas { ClipToBounds = true, Children = { _all }, Background = Brushes.Transparent };
        _view = new Border { Child = body };
        _box = new Border
        {
            VerticalAlignment = VerticalAlignment.Top,
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(34), Padding = new Thickness(Side - 2, 24, Side - 2, 18), Margin = new Thickness(0, Edge, Edge, Edge),
            RenderTransform = _come, Child = new DockPanel { Children = { head, _hint, _view } },
        };
        _overlay = new OverlayWindow(window, _box);
        _outside = new Outside(window, Aside);
        _view.SizeChanged += (_, _) => Follow();
        _all.SizeChanged += (_, _) => { Fit(true); Follow(); };
        body.MouseWheel += (_, e) => { e.Handled = true; Scroll(_moved - e.Delta); };
        _tick.Tick += (_, _) => Tick();
        InHand.Changed += () => { if (IsOpen) Hint(); };
        Phones = new(together, window.Link);
        Phones.Changed += Fill;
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
        (_deaf, _down) = (Environment.TickCount64 + DeafMs, null);
        (_at, _moved, _rows, _sat, _had) = ((0, 0), 0, [], null, _together.Party is not null);
        _slide.BeginAnimation(TranslateTransform.YProperty, null);
        _slide.Y = 0;
        _mouse = null;
        _halo.Hide();
        Hint();
        Fill();
        First();
        (_view.Height, _high) = (400, 0);
        _view.BeginAnimation(FrameworkElement.HeightProperty, null);
        Reposition();
        _box.UpdateLayout();
        Fit(false);
        Arrive();
        _together.Note.Reposition(); // One that is still up makes room.
        _tick.Start();
    }

    private const int DeafMs = 500;
    /// <summary>Until then a press is still the one that opened this, or its echo, and is meant for nothing in here.</summary>
    private long _deaf;
    /// <summary>What the button of the mouse went down on. It may have been pressed before this opened.</summary>
    private string? _down;
    private bool Heeds()
    {
        if (Environment.TickCount64 >= _deaf) return true;
        _window.PartyLog("a press came too soon after the popup opened, and did nothing");
        return false;
    }

    /// <summary>A click beside it closes it and does nothing else. A menu that came up beside it goes first.</summary>
    private void Aside()
    {
        if (!Heeds()) return; // The second half of the double click that opened it.
        _window.ComeForward(false);
        if (_window.Escape.IsOpen) _window.Escape.Close(); else Close();
    }

    private double _high;
    /// <summary>It is as high as what is in it, up to the whole screen.</summary>
    private void Fit(bool glide)
    {
        if (!IsOpen || !_box.IsArrangeValid || _box.ActualHeight <= 0) return;
        var most = _window.Frame.Height / _window.UiScale - 2 * Edge - (_box.ActualHeight - _view.ActualHeight);
        var to = Math.Min(_all.ActualHeight, most);
        if (Math.Abs(to - _high) < 0.5) return;
        var first = _high == 0;
        _high = to;
        if (glide && !first) { Ui.Animate(_view, FrameworkElement.HeightProperty, to, 240); return; }
        _view.BeginAnimation(FrameworkElement.HeightProperty, null);
        _view.Height = to;
    }

    /// <summary>It comes in from the side, and its parts one just after the other.</summary>
    private void Arrive()
    {
        Ui.Animate(_come, TranslateTransform.XProperty, 0, 320, 90);
        var n = 0;
        foreach (UIElement part in _lines.Children)
        {
            if (part.Visibility != Visibility.Visible) continue;
            var move = new TranslateTransform();
            part.RenderTransform = move;
            Ui.Move(move, TranslateTransform.YProperty, 0, 340, 40 + n++ * 40, 26);
        }
    }

    /// <summary>The way to what the others watch if one is elsewhere, and otherwise what most would want first.</summary>
    private void First()
    {
        var row = _rows.FindIndex(r => r[0].Id.StartsWith("big/"));
        if (row < 0) row = _rows.FindIndex(r => r[0].Id == "now");
        var at = 0;
        if (_together.Unread > 0 && _rows.FindIndex(r => r.Any(s => s.Id == "do/Messages")) is >= 0 and var news && (row < 0 || _rows[row][0].Id == "now")) (row, at) = (news, _rows[news].FindIndex(s => s.Id == "do/Messages"));
        // Alone, somebody to invite. Never oneself, for one press too many would open one's profiles.
        foreach (var other in new[] { "ask/", "next/", "do/Messages", "invite", "emoji/", "do/", "who/" })
            if (row < 0 && (row = _rows.FindIndex(r => r.Any(s => s.Id.StartsWith(other)))) >= 0) at = _rows[row].FindIndex(s => s.Id.StartsWith(other));
        _at = (Math.Max(0, row), at);
        Paint();
    }

    private void Hint()
    {
        var mouse = InHand.With == Hand.Mouse;
        _shut.Visibility = mouse ? Visibility.Visible : Visibility.Hidden;
        _hint.Visibility = mouse ? Visibility.Collapsed : Visibility.Visible;
        _hint.Text = InHand.Say(Phones.On ? "Press Back to return to the party." : "Press Back to close this.");
    }

    // ---- What it shows ----

    /// <summary>Only what is another is built again, so that nothing blinks and the focus stays.</summary>
    internal void Fill()
    {
        if (!IsOpen) return;
        var party = _together.Party;
        if (!_together.There || _had && party is null) { Close(); return; }
        _had |= party is not null;
        var focused = Focused?.Id;
        foreach (UIElement part in _lines.Children) if (part != _nextTitle) part.Visibility = (part == _code) == Phones.On ? Visibility.Visible : Visibility.Collapsed;
        if (Phones.On) { FillPhones(); return; }
        var (crowd, invited, asked) = _together.Seats(MostAsked);
        _title.Text = party is not null && crowd.Count > 1 ? $"Party of {crowd.Count}" : "Party";
        _about.Text = _together.Mood();

        foreach (var id in _byes.Keys.Where(id => crowd.Any(p => p.Id == id) || party is null).ToList()) _byes.Remove(id);
        foreach (var (id, was) in _were) if (party is not null && _sat?.Contains(id) == true && crowd.All(p => p.Id != id) && _byes.TryAdd(id, was)) Bye(id);
        invited.RemoveAll(p => _byes.ContainsKey(p.Id));
        asked.RemoveAll(p => _byes.ContainsKey(p.Id));
        _were.Clear();
        for (var i = 0; i < crowd.Count; i++) _were[crowd[i].Id] = (crowd[i], i);
        var there = crowd.Select(p => p.Id).ToHashSet();
        foreach (var bye in _byes.Values.OrderBy(b => b.Place)) crowd.Insert(Math.Min(bye.Place, crowd.Count), bye.Who);
        var more = _together.MayInvite;
        var full = (crowd.Count + invited.Count + asked.Count) % (int)Across == 0;
        Part(_people, $"{party?.Host}#{more}#{string.Join('|', _byes.Keys)}#{string.Join('|', crowd.Select(p => $"{p} {_together.StateOf(p.Id)} {_together.SayOf(p.Id)} {_together.PlaceOf(p.Id)}"))}#{string.Join('|', invited)}#{string.Join('|', asked)}", () =>
        {
            _seats.Clear();
            var seats = crowd.Select(p => Member(p, party)).Concat(invited.Select(p => Asked(p, true))).Concat(asked.Select(p => Asked(p, false))).ToList();
            if (more && seats.Count % (int)Across != 0) seats.Add(Empty()); // Otherwise there is a button for it, and no line for one seat.
            var rows = Lines(seats, (int)Across, _people);
            // Whoever comes while it is open hops in.
            if (_sat is { } sat) foreach (var id in there.Except(sat)) { Hop(_seats[id], 0.4, 460); Wave(id); }
            _sat = there;
            return rows;
        });
        Part(_react, $"{_together.CanReact} {string.Join(' ', LastSent)}", () => _together.CanReact ? Emojis() : []);
        Part(_now, $"{party?.Now?.Item.Id} {party?.Now?.Paused} {party is null} {_together.IsHost} {_together.MayPause && !_together.MayGo}", () => party is null ? [] : Now(party));
        var tiles = _together.Tiles(more && full).ToList();
        foreach (var (into, first) in new[] { (_big, true), (_do, false) })
        {
            var some = tiles.Where(t => t.First == first).ToList();
            Part(into, string.Join('|', some.Select(t => $"{t.Label} {t.Detail} {t.Icon} {t.Count}")), () => first ? [.. some.Select(t => { var s = Big(t); into.Children.Add(s.Ring); return new List<Spot> { s }; })] : Lines([.. some.Select(Tile)], (int)Tiles, into));
        }
        _nextTitle.Visibility = party is null ? Visibility.Collapsed : Visibility.Visible;
        _nextTitle.Text = party is not { Queue.Count: > 0 } ? "Up next" : $"Up next: {party.Queue.Count}";
        Part(_next, party is null ? "" : $"#{party.Adds}" + string.Join('|', party.Queue.Select(i => $"{i.Id} {_together.Name(i.By)}")) + $"#{_together.MayVote}#{string.Join('|', party.Votes ?? [])}", () => party is null ? [] : Queue(party));

        _rows = [.. new Panel[] { _people, _react, _now, _big, _next, _do }.SelectMany(p => _built[p].Rows).Where(r => r.Count > 0)];
        Keep(focused);
    }

    /// <summary>What had the focus keeps it, wherever it is now.</summary>
    private void Keep(string? focused)
    {
        // Whoever was invited is still the same person.
        static string Same(string? id) => id is null ? "" : id.StartsWith("ask/") ? "who/" + id[4..] : id;
        var row = _rows.FindIndex(r => r.Any(s => Same(s.Id) == Same(focused)));
        if (row >= 0) _at = (row, _rows[row].FindIndex(s => Same(s.Id) == Same(focused)));
        else if (focused is not null) { First(); _deaf = Environment.TickCount64 + DeafMs; } // What it was on is gone, and whoever was about to press it meant nothing else.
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
        ring.MouseMove += (_, e) =>
        {
            // Something that comes up under a mouse that nobody moves is not pointed at.
            var at = e.GetPosition(_overlay);
            var moved = _mouse is { } was && was != at;
            _mouse = at;
            if (moved && !Pointer.Hidden && Focused != spot) To(spot, false);
        };
        ring.MouseLeftButtonDown += (_, _) => _down = id;
        ring.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            var here = _down == id;
            _down = null;
            if (!here || !Heeds()) return;
            To(spot, false);
            Sounds.Play(Cue.Select);
            Press(spot);
        };
        return spot;
    }

    /// <summary>It gives a little under the press.</summary>
    private static void Press(Spot s) { Hop(s.Ring, 0.92, 260); s.Do(); }

    private static void Hop(FrameworkElement e, double from, int ms)
    {
        var size = new ScaleTransform(1, 1);
        (e.RenderTransformOrigin, e.RenderTransform) = (new Point(0.5, 0.5), size);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            size.BeginAnimation(p, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } });
    }

    private static List<List<Spot>> Lines(IReadOnlyList<Spot> all, int across, Panel into)
    {
        var rows = new List<List<Spot>>();
        foreach (var some in all.Chunk(across))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };
            foreach (var s in some) line.Children.Add(s.Ring);
            rows.Add([.. some]);
            into.Children.Add(line);
        }
        return rows;
    }

    // ---- Phones ----

    /// <summary>The code for a phone, in place of everything else. Back leads back.</summary>
    internal void OpenPhones()
    {
        if (!IsOpen || Phones.On) return;
        Phones.Show(false);
        Go("code/mine");
        Hint();
        Scroll(0);
    }

    private void LeavePhones()
    {
        Phones.Close();
        _built.Remove(_code);
        _code.Children.Clear();
        _rows = [];
        Hint();
        Fill();
        Go("do/Phones");
    }

    private void FillPhones()
    {
        var (focused, party) = (Focused?.Id, _together.Party);
        _title.Text = "Phones";
        _about.Text = "Scan the code to react, write messages and add YouTube videos from a phone.";
        _nextTitle.Visibility = Visibility.Collapsed;
        var mine = party?.Phones?.Where(p => Phones.Guest ? p.Of is null : p.Of is not null && p.Of == _window.Link.Me?.Id).ToList() ?? [];
        Part(_code, $"{Phones.Guest} {Phones.Link} {Phones.Wrong} {Phones.Connected} {Phones.Warns} {_together.IsHost}#{string.Join('|', mine)}", () => Code(mine));
        _rows = _built[_code].Rows;
        Keep(focused);
    }

    private List<List<Spot>> Code(List<PartyPhone> phones)
    {
        const double size = 380;
        Spot Kind(string id, string label, bool guest)
        {
            var on = Phones.Guest == guest;
            var words = Centred(Ui.Label(label, 20, on ? Ui.OnAccent : Ui.Text, true));
            return Make(id, new Border { Width = Inner / 2 - 14, Height = 50, CornerRadius = new CornerRadius(16), Background = on ? Ui.Accent : Ui.PanelHigh, Child = words }, () => { if (Phones.Guest != guest || Phones.Connected) Phones.Show(guest); }, 20, 3);
        }
        var rows = Lines([Kind("code/mine", "My phone", false), Kind("code/guests", "Guests", true)], 2, _code);
        FrameworkElement inside;
        if (Phones.Link is { } link) inside = PartyPhones.Draw(link, size);
        else
        {
            var words = Phones.Connected ? Ui.Stack(Centred(MenuIcons.Draw(MenuIcons.Check, 96, Ui.Accent, 2.6)), Centred(Ui.Label("Your phone is connected", 24, bold: true).Margin(0, 14, 0, 0)))
                : Ui.Stack(Centred(Ui.Label(Phones.Wrong ?? "Getting the code...", 21, Ui.Dim, maxWidth: size - 60)));
            if (words.Children[^1] is TextBlock t) t.TextAlignment = TextAlignment.Center;
            inside = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(22), Background = Ui.Panel, Child = Centred(words) };
        }
        _code.Children.Add(Centred(inside).Margin(0, 14, 0, 14));
        var about = Phones.Connected ? "To connect another one, choose My phone again."
            : Phones.Guest ? "Anyone who scans it joins as a guest with their own name. It works until the party ends."
            : "This phone will act as you. The code works once, so only scan it with your own phone.";
        if (Phones.Link is not null && Phones.Warns) about += " The browser shows a security warning first. Choose to continue to the site.";
        var line = Ui.Label(about, 19, Ui.Dim, maxWidth: Inner - 20);
        line.TextAlignment = TextAlignment.Center;
        _code.Children.Add(Centred(line).Margin(0, 0, 0, 12));
        foreach (var p in phones)
        {
            // Everybody sees who is there. A guest's is the host's to disconnect.
            var may = p.Of is not null || _together.IsHost;
            var face = p.Of is null && _together.Who(p.Id) is { } who ? Faces.Of(who, 44) : new Grid { Width = 44, Height = 44, Children = { new Ellipse { Fill = Ui.PanelHigh }, Centred(MenuIcons.Draw(PartyPhones.Icon, 24, Ui.Text)) } };
            var name = Ui.Stack(Ui.Label(p.Of is null ? p.Name : "Your phone", 20, bold: true), Ui.Label(p.Online ? "Connected" : "Asleep", 16, Ui.Dim));
            name.VerticalAlignment = VerticalAlignment.Center;
            var row = new DockPanel { Width = Inner - 34, LastChildFill = true };
            DockPanel.SetDock(face, Dock.Left);
            row.Children.Add(face);
            if (may)
            {
                var off = Ui.Label("Disconnect", 18, Ui.Accent, true);
                off.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(off, Dock.Right);
                row.Children.Add(off);
            }
            row.Children.Add(name.Margin(14, 0, 0, 0));
            var spot = Make($"code/{p.Id}", row, () => { if (may) _together.HangUp(p.Id); }, 18, 10, Ui.Panel);
            spot.Ring.Margin = new Thickness(0, 0, 0, 6);
            _code.Children.Add(spot.Ring);
            if (may) rows.Add([spot]);
        }
        if (Phones.Guest && _together.IsHost && Phones.Link is not null)
        {
            var label = Centred(Ui.Label(phones.Count > 0 ? "Disconnect all and create a new code" : "Create a new code", 19, bold: true));
            var spot = Make("code/new", new Border { Width = Inner - 14, Height = 48, CornerRadius = new CornerRadius(16), Background = Ui.PanelHigh, Child = label }, _together.NewGuestCode, 20, 3);
            _code.Children.Add(spot.Ring);
            rows.Add([spot]);
        }
        return rows;
    }

    // ---- The people ----

    private Spot Seat(string id, FrameworkElement figure, string name, string state, Brush tone, Action act)
    {
        figure.HorizontalAlignment = HorizontalAlignment.Center;
        var (n, t) = (Ui.Label(name, 20, bold: true), Ui.Label(state, 17, tone));
        foreach (var l in new[] { n, t }) (l.HorizontalAlignment, l.TextWrapping, l.TextTrimming) = (HorizontalAlignment.Center, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var all = Ui.Stack(figure, n.Margin(0, 2, 0, 0), t);
        (all.Width, all.Margin) = (SeatWide - 8, new Thickness(0, 0, 0, 7));
        return Make(id, all, act, 20, 1);
    }

    private const double Body = 92, BodyHigh = Body * 1.34;

    /// <summary>Once it is on the page.</summary>
    private void Wave(string who) => _all.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (IsOpen) AvatarView.TellAll(who, a => { if (a.Act != AvatarAct.Away) a.Feel("\U0001F44B"); }); });

    private async void Bye(string who)
    {
        Wave(who);
        await Task.Delay(1500 + 180 * (_byes.Count - 1));
        if (!IsOpen || !_byes.ContainsKey(who)) return;
        if (_seats.TryGetValue(who, out var seat))
        {
            var size = new ScaleTransform(1, 1);
            (seat.RenderTransformOrigin, seat.RenderTransform) = (new Point(0.5, 0.8), size);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                size.BeginAnimation(p, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseIn } });
            await Task.Delay(270);
        }
        if (_byes.Remove(who) && IsOpen) Fill();
    }

    private Spot Member(Person p, Party? party)
    {
        if (_byes.ContainsKey(p.Id))
        {
            var last = _seats[p.Id] = PartyLook.Member(p, Body, PartyIs.Nothing);
            return Seat($"who/{p.Id}", last, p.Name, "Left", Ui.Dim, () => { });
        }
        var how = _together.StateOf(p.Id);
        var face = PartyLook.Member(p, Body, how, party?.Host == p.Id, party is not null && _together.Muted(p.Id));
        _seats[p.Id] = face;
        return Seat($"who/{p.Id}", face, _together.Numbered(p.Id), party is null ? "Edit profile" : how == PartyIs.Nothing && party.Host == p.Id && p.Online ? "Host" : _together.SayOf(p.Id), how == PartyIs.Nothing ? Ui.Dim : PartyLook.Sign(how).Tone, () => _together.Person(p));
    }

    /// <summary>Somebody who isn't in the party. One press invites them.</summary>
    private Spot Asked(Person p, bool invited)
    {
        var face = new Grid { Height = BodyHigh, Width = Body * 1.24, Children = { new Border { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Child = Faces.Of(p, 72), Opacity = invited || !p.Online ? 0.5 : 0.85 } } };
        return Seat($"ask/{p.Id}", face, p.Name, invited ? "Invited" : p.Online ? "Invite" : "Offline", invited ? Ui.Dim : p.Online ? Ui.Accent : Ui.Dim, () => { if (invited) _together.Person(p); else _together.Invite(p.Id); });
    }

    /// <summary>A free seat, for anybody else.</summary>
    private Spot Empty()
    {
        var plus = MenuIcons.Draw(MenuIcons.Plus, 34, Ui.Text);
        (plus.HorizontalAlignment, plus.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var round = new Grid { Width = 72, Height = 72, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { new Ellipse { Stroke = Ui.Dim, StrokeThickness = 2, StrokeDashArray = [4, 3] }, plus } };
        return Seat("invite", new Grid { Height = BodyHigh, Children = { round } }, "Invite", "", Ui.Dim, _together.InviteMenu);
    }

    // ---- Reactions ----

    private const int ReactAcross = 8;
    /// <summary>What was sent last, in a line of its own.</summary>
    private IEnumerable<string> LastSent => _together.LastSent.Take(ReactAcross);

    private List<List<Spot>> Emojis()
    {
        const double wide = Inner / ReactAcross, high = 44;
        Spot One(string id, FrameworkElement what, Action act) => Make("emoji/" + id, new Grid { Width = wide - 6, Height = high, Children = { Centred(what) } }, act, 18, 0);
        List<Spot> all =
        [
            .. Reaction.All.Take(QuickSay.Page).Append(Reaction.Gun).Select(e => One(e, _together.Picture(e, 38), () => _together.Use(e))), // The first page of the card.
            One("aim", Emoji.Draw(QuickSay.Target, 38), _together.TakeAim),
            One("more", MenuIcons.Draw(MenuIcons.Plus, 26, Ui.Dim), () => _together.OpenQuick()),
        ];
        var rows = new List<List<Spot>>();
        if (LastSent.Any())
        {
            _react.Children.Add(Ui.Label("Recent", 17, Ui.Dim).Margin(10, 0, 0, 2));
            rows.AddRange(Lines([.. LastSent.Select(e => One("last/" + e, _together.Picture(e, 38), () => _together.Use(e)))], ReactAcross, _react));
            _react.Children.Add(Ui.Label("All", 17, Ui.Dim).Margin(10, 2, 0, 2));
        }
        rows.AddRange(Lines(all, ReactAcross, _react));
        foreach (var line in _react.Children.OfType<StackPanel>()) line.HorizontalAlignment = HorizontalAlignment.Left; // Under each other.
        return rows;
    }

    private static FrameworkElement Centred(FrameworkElement e) { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    /// <summary>What somebody sent rises from their character.</summary>
    /// <summary>The middle of somebody's head, on a page as high as the window that begins at its left edge.</summary>
    internal Point? HeadOf(string who)
    {
        if (!IsOpen || Phones.On || !_seats.TryGetValue(who, out var seat) || !seat.IsDescendantOf(_all)) return null;
        var at = seat.TranslatePoint(new(seat.ActualWidth / 2, seat.ActualHeight * 0.42), (UIElement)_overlay.Content);
        return new(_window.Frame.Right / _window.UiScale - Wide + at.X, at.Y);
    }

    internal void Fly(string who, string what)
    {
        if (!IsOpen || Phones.On || !_seats.TryGetValue(who, out var seat) || !seat.IsDescendantOf(_all)) return;
        const double size = 46;
        var at = Place(seat);
        var e = Emoji.Draw(what, size);
        var (move, grow) = (new TranslateTransform(), new ScaleTransform());
        (e.RenderTransformOrigin, e.RenderTransform) = (new Point(0.5, 0.5), new TransformGroup { Children = { grow, move } });
        Canvas.SetLeft(e, at.X + at.Width * 0.72 - size / 2 + Random.Shared.Next(-10, 11));
        Canvas.SetTop(e, at.Y + 30);
        if (_air.Children.Count > 12) _air.Children.RemoveAt(0);
        _air.Children.Add(e);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            grow.BeginAnimation(p, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(300)) { EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } });
        Ui.Animate(move, TranslateTransform.YProperty, -34, 1300, 0);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400)) { BeginTime = TimeSpan.FromMilliseconds(900) };
        fade.Completed += (_, _) => _air.Children.Remove(e);
        e.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // ---- What is on ----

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
                Background = Ui.Panel, CornerRadius = new CornerRadius(20), Padding = new Thickness(22, 14, 22, 16),
                Child = Ui.Stack(Ui.Label("Nothing is playing", 22, bold: true), Ui.Label(_together.IsHost ? "Choose something to play it for everyone or add it to the queue." : $"What {_together.Name(party.Host)} plays opens here too.", 19, Ui.Dim, maxWidth: Inner - 50)),
            });
            return [];
        }
        const double wide = 176, high = 99, knob = 58;
        var press = _together.MayPause && !_together.MayGo;
        var picture = new Grid { Width = wide, Height = high, VerticalAlignment = VerticalAlignment.Center, Children = { Thumb(on.Item, wide, high) } };
        var state = Ui.Label(on.Paused ? "Paused" : "Now playing", 18, Ui.Accent, true);
        var title = Ui.Label(on.Item.Title, 23, bold: true, maxWidth: Inner - wide - 50 - (press ? knob + 16 : 0));
        (title.MaxHeight, title.TextTrimming) = (62, TextTrimming.CharacterEllipsis);
        _time = Ui.Label("", 18, Ui.Dim);
        var words = Ui.Stack(state, title, _time);
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(18, 0, 0, 0));
        DockPanel.SetDock(picture, Dock.Left);
        var card = new DockPanel { Children = { picture } };
        if (press)
        {
            // What a press does, for everybody.
            var round = new Grid { Width = knob, Height = knob, Margin = new Thickness(12, 0, 2, 0), Children = { new Ellipse { Fill = Ui.PanelHigh }, Centred(MenuIcons.Draw(on.Paused ? MenuIcons.Play : MenuIcons.Pause, 30, Ui.Text, 2.6)) } };
            DockPanel.SetDock(round, Dock.Right);
            card.Children.Add(round);
        }
        card.Children.Add(words);
        _played = new Rectangle { Fill = Ui.Accent, Height = 5, Width = 0, RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left };
        var line = new Grid { Height = 5, Margin = new Thickness(0, 12, 0, 0), Children = { new Rectangle { Fill = Ui.PanelHigh, RadiusX = 2, RadiusY = 2 }, _played } };
        if (on.Item.App == PartyItem.Game) line.Visibility = Visibility.Collapsed;
        var spot = Make("now", Ui.Stack(card, line), _together.TogglePause, 20, 14, Ui.Panel);
        _now.Children.Add(spot.Ring);
        return press ? [[spot]] : [];
    }

    // ---- What to do ----

    /// <summary>What most would want now, over the whole width.</summary>
    private Spot Big(Together.QuickOne t)
    {
        var label = Ui.Label(t.Label, 24, Ui.OnAccent, true);
        label.TextWrapping = TextWrapping.NoWrap;
        var words = Ui.Stack(label);
        if (t.Detail is { Length: > 0 } detail)
        {
            var d = Ui.Label(detail, 17, Ui.OnAccent, maxWidth: Inner - 120);
            (d.TextWrapping, d.TextTrimming, d.Opacity) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, 0.8);
            words.Children.Add(d);
        }
        words.VerticalAlignment = VerticalAlignment.Center;
        var icon = MenuIcons.Draw(t.Icon, 32, Ui.OnAccent, 2.6);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var line = new StackPanel { Orientation = Orientation.Horizontal, MinHeight = 48, Children = { icon, words.Margin(16, 0, 0, 0) } };
        var spot = Make($"big/{t.Label}", new Border { Background = Ui.Accent, CornerRadius = new CornerRadius(18), Padding = new Thickness(22, 9, 22, 11), Child = line }, t.Do, 22, 3);
        spot.Ring.Margin = new Thickness(0, 0, 0, 6);
        return spot;
    }

    private Spot Tile(Together.QuickOne t)
    {
        var top = new Grid { Height = 56, Width = 56, HorizontalAlignment = HorizontalAlignment.Center, Children = { new Ellipse { Fill = t.On ? Ui.Accent : Ui.PanelHigh }, Centred(MenuIcons.Draw(t.Icon, 30, t.On ? Ui.OnAccent : Ui.Text)) } };
        if (t.Count > 0)
        {
            var count = Ui.Label(t.Count > 9 ? "9+" : $"{t.Count}", 15, Ui.OnAccent, true);
            count.TextWrapping = TextWrapping.NoWrap;
            top.Children.Add(new Border { Background = Ui.Accent, CornerRadius = new CornerRadius(12), MinWidth = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -6, 0), Child = Centred(count) });
        }
        var label = Ui.Label(t.Said ?? t.Label, 16, t.On && t.Said is not null ? Ui.Accent : null, t.On && t.Said is not null);
        (label.HorizontalAlignment, label.TextWrapping, label.TextTrimming) = (HorizontalAlignment.Center, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        var all = Ui.Stack(top, label.Margin(0, 5, 0, 0));
        all.Width = Inner / Tiles - 14; // With its ring exactly a fifth, for what is wider is cut off.
        return Make($"do/{t.Label}", all, t.Do, 20, 4);
    }

    private List<List<Spot>> Queue(Party party)
    {
        if (party.Queue.Count == 0) { _next.Children.Add(Ui.Label(!_together.MayAdd ? $"Only {_together.Name(party.Host)} can add to the queue." : party.Adds == false ? "Choose something to play, then Add to queue. Only you can." : "Choose something to play, then Add to queue. Anyone in the party can.", 19, Ui.Dim, maxWidth: Inner).Margin(2, 0, 0, 0)); return []; }
        var strip = _strip = new StackPanel { Orientation = Orientation.Horizontal, RenderTransform = new TranslateTransform(-_along, 0) };
        var (row, thumbs) = (new List<Spot>(), new List<Spot>());
        var votes = _together.MayVote;
        foreach (var (n, item) in party.Queue.Take(MostQueued).Index())
        {
            const double high = CardWide * 9 / 16;
            var number = Ui.Label($"{n + 1}", 16, bold: true);
            (number.HorizontalAlignment, number.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            var badge = new Border { Background = Ui.Background, CornerRadius = new CornerRadius(12), MinWidth = 24, Height = 24, Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = number };
            var title = Ui.Label(item.Title, 18, bold: true, maxWidth: CardWide);
            (title.MaxHeight, title.TextTrimming) = (48, TextTrimming.CharacterEllipsis);
            var by = Ui.Label(item.By == _window.Link.Me?.Id ? "Added by you" : $"Added by {_together.Name(item.By)}", 15, Ui.Dim, maxWidth: CardWide);
            (by.TextWrapping, by.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            var card = Ui.Stack(new Grid { Width = CardWide, Height = high, Children = { Thumb(item, CardWide, high), badge } }, title.Margin(2, 6, 0, 0), by.Margin(2, 1, 0, 0));
            (card.Width, card.Height) = (CardWide, CardHigh - 18);
            var spot = Make($"next/{item.Id}", card, () => _together.Over(() => _together.QueueItem(item), item.Title), 16, 6);
            row.Add(spot);
            if (!votes) { strip.Children.Add(spot.Ring); continue; }
            var both = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var up in new[] { true, false })
            {
                var thumb = Thumb(party, item, up);
                both.Children.Add(thumb.Ring);
                thumbs.Add(thumb);
            }
            strip.Children.Add(Ui.Stack(spot.Ring, both));
        }
        if (party.Queue.Count > MostQueued) strip.Children.Add(Ui.Label($"And {party.Queue.Count - MostQueued} more", 18, Ui.Dim).Margin(10, 40, 10, 0));
        // A canvas, for anything else would cut off what doesn't fit before it is moved along.
        var view = new Canvas { Width = Inner, Height = CardHigh + (votes ? ThumbsHigh : 0), ClipToBounds = true, Background = Brushes.Transparent, Children = { strip } };
        view.MouseWheel += (_, e) => e.Handled = Slide(_along - e.Delta); // At its end the wheel moves all of it.
        strip.SizeChanged += (_, _) => { Slide(_along); Show(); };
        _next.Children.Add(view);
        return [row, thumbs];
    }

    private const double ThumbsHigh = 76;
    /// <summary>A thumb under something in the queue, with how many and who gave it.</summary>
    private Spot Thumb(Party party, PartyItem item, bool up)
    {
        var who = party.Thumbs(item.Id, up).ToList();
        var mine = party.ThumbOf(item.Id, _together.Me) == up;
        var ink = mine ? Ui.OnAccent : Ui.Text;
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { MenuIcons.Draw(up ? PartyLook.Up : PartyLook.Down, 21, ink) } };
        if (who.Count > 0)
        {
            var count = Ui.Label($"{who.Count}", 17, ink, true);
            count.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(count.Margin(6, 0, 0, 0));
        }
        var pill = new Border { Width = 66, Height = 34, CornerRadius = new CornerRadius(17), Background = mine ? Ui.Accent : Ui.PanelHigh, Child = line };
        var faces = PartyLook.Circle([.. who.Select(_together.Who).OfType<Person>()], 18, 3);
        (faces.HorizontalAlignment, faces.Height) = (HorizontalAlignment.Center, 26);
        return Make($"vote/{item.Id}/{(up ? "up" : "down")}", Ui.Stack(pill, faces.Margin(0, 2, 0, 0)), () => _together.Vote(item.Id, up), 18, 2);
    }

    /// <summary>Moves the queue along. False when it is there already.</summary>
    private bool Slide(double to)
    {
        if (_strip is not { } strip) return false;
        to = Math.Clamp(to, 0, Math.Max(0, strip.ActualWidth - Inner));
        if (to == _along) return false;
        _along = to;
        Ui.Animate((TranslateTransform)strip.RenderTransform, TranslateTransform.XProperty, -to, 200);
        Show();
        return true;
    }

    private void Tick()
    {
        if (_together.Party?.Now is not { } on || _time is null || _played is null) return;
        _played.Width = (Inner - 34) * (_together.Part ?? 0);
        _time.Text = on.Item.App == PartyItem.Game ? $"Hosted by {_together.Name(on.Item.By) switch { "You" => "you", var n => n }}" : _together.Place;
    }

    // ---- Moving ----

    /// <summary>Puts the focus on something, such as a person or the reactions.</summary>
    internal void Go(string id)
    {
        var row = _rows.FindIndex(r => r.Any(s => s.Id.StartsWith(id)));
        if (row < 0) return;
        _at = (row, _rows[row].FindIndex(s => s.Id.StartsWith(id)));
        Paint();
    }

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
        foreach (var s in _rows.SelectMany(r => r)) s.Ring.Background = s == on && s.Ring.Tag == Brushes.Transparent ? Lit : (Brush)s.Ring.Tag;
        if (follow) Follow(); else Show();
    }
    private static readonly Brush Lit = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));

    /// <summary>Where something lies among all of it, wherever a movement has it right now.</summary>
    private Rect Place(FrameworkElement e)
    {
        var at = new Vector();
        for (Visual? v = e; v is not null && v != _all; v = VisualTreeHelper.GetParent(v) as Visual)
        {
            at += VisualTreeHelper.GetOffset(v);
            if (v == _strip) at.X -= _along;
        }
        return new(new Point(at.X, at.Y), e.RenderSize);
    }

    /// <summary>Does it once the thing has its place, for a new one has none, and another colour takes it away for a moment too.</summary>
    private bool Later(Spot on, Action then)
    {
        if (on.Ring.IsArrangeValid) return false;
        _all.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (IsOpen && Focused == on) then(); });
        return true;
    }

    private void Show()
    {
        if (Focused is not { } on || !on.Ring.IsDescendantOf(_all)) return;
        if (Later(on, Show) || on.Ring.ActualHeight <= 0) return;
        var at = Place(on.Ring);
        if (InQueue(on)) at.Intersect(new Rect(0, at.Y, Inner, at.Height)); // The mouse may be on one that is only partly in sight.
        if (at.IsEmpty || at.Width < 8) _halo.Hide(); // The wheel moved it out of sight.
        else _halo.To(at, on.Ring.CornerRadius.TopLeft);
    }

    private static bool InQueue(Spot s) => s.Id.StartsWith("next/") || s.Id.StartsWith("vote/");

    /// <summary>What has the focus is in sight, with a little of what comes after it.</summary>
    private void Follow()
    {
        if (!IsOpen) return;
        if (Focused is not { } on || !on.Ring.IsDescendantOf(_all) || Later(on, Follow) || _high <= 0) return;
        if (InQueue(on))
        {
            // With a part of the one before and after it.
            var (left, wide) = (Place(on.Ring).X + _along, on.Ring.ActualWidth);
            Slide(left - 32 < _along ? left - 32 : left + wide + 32 > _along + Inner ? left + wide + 32 - Inner : _along);
        }
        Show();
        var (top, bottom) = (Place(on.Ring).Top, Place(on.Ring).Bottom);
        var to = _moved;
        if (_at.Row == 0) to = 0;
        else if (top - 60 < to) to = top - 60;
        else if (bottom + 60 > to + _high) to = bottom + 60 - _high;
        Scroll(to);
    }

    private void Scroll(double to)
    {
        to = Math.Clamp(to, 0, Math.Max(0, _all.ActualHeight - _high));
        if (to == _moved) return;
        _moved = to;
        Ui.Animate(_slide, TranslateTransform.YProperty, -to, 200);
    }

    public void OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Back when Phones.On: LeavePhones(); return;
            case Nav.Back or Nav.Menu: Close(); return;
            case Nav.Select: if (Heeds() && Focused is { } on) Press(on); return;
            case Nav.PlayPause or Nav.Play or Nav.Pause when _together.MayPause: _together.TogglePause(); return;
            case Nav.Up or Nav.Down:
                var to = _at.Row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to >= _rows.Count) { if (key == Nav.Down) Scroll(double.MaxValue); return; }
                // To what lies straight under it, for the lines have different many.
                var from = Middle(_rows[_at.Row][_at.At]);
                _at = (to, InQueue(_rows[to][0]) && !InQueue(_rows[_at.Row][_at.At]) ? 0 : _rows[to].Index().MinBy(s => Math.Abs(Middle(s.Item) - from)).Index); // In the queue to what is next.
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

    private double Middle(Spot s) => Place(s.Ring) is var r ? r.X + r.Width / 2 : 0;

    /// <summary>A menu about what has the focus.</summary>
    internal void Menu(Func<IEnumerable<MenuItem>> items, string title)
    {
        _menu = true;
        _window.Escape.Open(Beside, () => _menu = false, items, title);
    }

    /// <summary>Where a menu about what has the focus comes up: beside this, at the same height.</summary>
    private Point Beside
    {
        get
        {
            var (s, view) = (_window.UiScale, _window.Frame);
            var y = Focused is { } on && on.Ring.IsDescendantOf(_all) ? on.Ring.TranslatePoint(new Point(), (UIElement)_overlay.Content).Y : 0;
            return new(view.Right - (Wide + MenuWide) * s, view.Top + y);
        }
    }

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
        _outside.Place(new System.Windows.Interop.WindowInteropHelper(_overlay).Handle);
        _window.Escape.Raise();
    }

    public event Action? Closed;
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Volatile.Write(ref _closed, Environment.TickCount64);
        Volatile.Write(ref _takes, false);
        if (_menu && _window.Escape.AtPointer) _window.Escape.Close(); // What came up beside it goes with it.
        _menu = false;
        Phones.Close();
        _tick.Stop();
        _gone.Cancel();
        _thumbs.Clear();
        _built.Clear();
        _rows = [];
        foreach (var p in new[] { _people, _react, _now, _big, _next, _do, _code }) p.Children.Clear();
        _air.Children.Clear();
        _seats.Clear();
        _byes.Clear();
        _were.Clear();
        (_strip, _along) = (null, 0);
        Ui.Animate(_come, TranslateTransform.XProperty, 60, 160);
        _overlay.Vanish(160);
        _outside.Close();
        Closed?.Invoke();
    }

    internal string Describe() => $"panel open={IsOpen} focus={Focused?.Id} frame={_halo.On} place={(Focused is { } f && f.Ring.IsDescendantOf(_all) ? Place(f.Ring) : Rect.Empty)} sum={_about.Text} rows={string.Join(" / ", _rows.Select(r => string.Join(",", r.Select(s => s.Id.StartsWith("do/") ? s.Id[3..] : s.Id.StartsWith("big/") ? $"[{s.Id[4..]}]" : s.Id.StartsWith("ask/") ? $"+{_together.Name(s.Id[4..])}" : s.Id.StartsWith("who/") ? $"{_together.Name(s.Id[4..])}={_together.SayOf(s.Id[4..])}" : s.Id.Split('/')[0]))))}";
}

/// <summary>The frame around what has the focus. It glides, and nothing is laid out for that.</summary>
internal sealed class Halo : FrameworkElement
{
    private readonly RectangleGeometry _shape = new();
    private readonly Pen _pen = new(Ui.Text, 3.5);
    private Rect _at = Rect.Empty;

    public Halo() { IsHitTestVisible = false; }
    protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(null, _pen, _shape);

    internal Rect On => _at;
    public void Hide() { _at = Rect.Empty; BeginAnimation(OpacityProperty, null); Opacity = 0; }

    public void To(Rect to, double round)
    {
        to.Inflate(-2, -2);
        if (to == _at) return;
        var from = _at.IsEmpty ? Rect.Inflate(to, -10, -8) : _shape.Rect;
        if (_at.IsEmpty) Ui.Animate(this, OpacityProperty, 1, 140);
        _at = to;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var p in new[] { RectangleGeometry.RadiusXProperty, RectangleGeometry.RadiusYProperty }) _shape.BeginAnimation(p, new DoubleAnimation(round, TimeSpan.FromMilliseconds(180)));
        _shape.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(from, to, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
    }
}
