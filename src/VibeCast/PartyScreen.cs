using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The page of the party: everybody in it, what to do, what is on and comes next, and what they write. Without a party it shows whom to start one
/// with. Emojis fly out of the faces here, and not at the edge of the screen.
/// </summary>
public sealed class PartyScreen : Screen
{
    private const double Side = 90, Left = 1210, Talk = 480, FaceSize = 124, Seat = 186, TileWide = 300, TileHigh = 169;
    private const int Rows = 3, MostFlying = 24;

    private readonly IShell _shell;
    private readonly Together _together;
    private readonly TextBlock _title = Ui.Label("The party", 52, bold: true), _about = Ui.Label("", 24, Ui.Dim, maxWidth: Left);
    private readonly Strip _people = new(Left), _next = new(Left);
    private readonly ChipRow _do = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _nextTitle = Ui.Label("What is on", 26, bold: true), _empty = Ui.Label("", 24, Ui.Dim, maxWidth: 1000);
    private readonly StackPanel _lines = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Border _talk;
    private readonly Canvas _flying = new() { IsHitTestVisible = false };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Random _random = new();
    private readonly CancellationTokenSource _gone = new();
    private readonly Dictionary<string, (FrameworkElement Face, ScaleTransform Hop)> _faces = [];
    private List<Message> _said = [];
    private string? _party, _shown;
    private Rectangle? _played;
    private int _row;

    public PartyScreen(IShell shell)
    {
        (_shell, _together) = (shell, shell.Together);
        var left = Ui.Stack(_title, _about.Margin(2, 2, 0, 0), _people.Margin(-12, 26, 0, 0), _do.Margin(0, 22, 0, 0), _nextTitle.Margin(2, 34, 0, 8), _empty.Margin(2, 0, 0, 0), _next.Margin(-12, 0, 0, 0));
        (left.Width, left.HorizontalAlignment, left.Margin) = (Left, HorizontalAlignment.Left, new Thickness(Side, 60, 0, 0));
        _talk = new Border
        {
            Width = Talk, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 60, 40, 40), Background = Ui.Panel, CornerRadius = new CornerRadius(26), Padding = new Thickness(24, 18, 24, 18), Cursor = Cursors.Hand,
        };
        var head = Ui.Label("Messages", 26, bold: true).Margin(4, 0, 0, 14);
        DockPanel.SetDock(head, Dock.Top);
        _talk.Child = new DockPanel { Children = { head, new Grid { ClipToBounds = true, Children = { _lines } } } };
        _talk.MouseLeftButtonUp += (_, e) => { e.Handled = true; _together.Write(null); };
        Children.Add(left);
        Children.Add(_talk);
        Children.Add(_flying);
        _people.Clicked += i => { Go(0); _people.Focus(i); _people.Choose(); };
        _next.Clicked += i => { Go(2); _next.Focus(i); _next.Choose(); };
        _do.Clicked += () => Go(1);
        _tick.Tick += (_, _) => Tick();
        _together.Changed += Fill;
        Fill();
        _row = _do.Children.Count > 0 ? 1 : 0;
        Go(_row);
    }

    // ---- What it shows ----

    private void Fill()
    {
        var party = _together.Party;
        if (_party != party?.Id) { (_party, _said) = (party?.Id, []); Read(); }
        _talk.Visibility = party is null ? Visibility.Collapsed : Visibility.Visible;
        _about.Text = !_together.There ? _shell.Link.Online ? "Say who you are first, so that others can find you." : "The VibeCast server does not answer. The party goes on when it is back."
            : party is null ? "Watch films and play games with others on your server, each at home. Choose somebody to invite, and what you play opens for them too."
            : party.Host == _shell.Link.Me?.Id ? party.Open ? "You choose what is on. Everybody may pause." : "You choose what is on, and pause and skip for everybody." : $"{_together.Name(party.Host)} chooses what is on.";
        // Built again only when something is another, for faces should not blink and the focus has to stay.
        var seats = Seats().ToList();
        var now = string.Join('|', seats.Select(s => $"{s.Who} {s.In} {s.State}")) + $"#{party?.Host}#{party?.Now?.Item.Id} {string.Join(' ', party?.Queue.Select(i => i.Id) ?? [])}#{party?.Members.Contains(_shell.Link.Me?.Id ?? "")}";
        if (now != _shown)
        {
            _shown = now;
            _faces.Clear();
            _people.Fill(seats.Select(s => (Of(s, party), s.Who.Id, (Action)(() => Person(s.Who)))));
            FillNext(party);
        }
        Actions();
        Go(_row);
    }

    private sealed record Place(Person Who, bool In, string State);

    /// <summary>Those in the party, then whoever is asked, then everybody else on the server.</summary>
    private IEnumerable<Place> Seats()
    {
        if (!_together.There) yield break;
        var (party, me) = (_together.Party, _shell.Link.Me?.Id);
        if (party is null && _shell.Link.Me is { } self) yield return new(self, true, "Your profiles");
        foreach (var m in _together.Crowd()) yield return new(m, true, !m.Online ? "Away" : m.Doing ?? "Here");
        foreach (var p in _shell.Link.People.Where(p => party?.Members.Contains(p.Id) != true && (party is not null || p.Id != me)).OrderByDescending(p => party?.Invited.Contains(p.Id) == true).ThenByDescending(p => p.Online).ThenBy(p => p.Name))
            yield return new(p, false, party?.Invited.Contains(p.Id) == true ? "Invited" : p.Online ? "Here now" : "Away");
    }

    private FrameworkElement Of(Place s, Party? party)
    {
        var face = Faces.Draw(s.Who.Face, s.Who.Colour, FaceSize, s.Who.Name);
        var hop = new ScaleTransform(1, 1);
        (face.RenderTransformOrigin, face.RenderTransform, face.HorizontalAlignment) = (new Point(0.5, 0.5), hop, HorizontalAlignment.Center);
        if (!s.In) face.Opacity = s.Who.Online ? 0.6 : 0.3;
        var top = new Grid { Width = FaceSize + 12, Height = FaceSize + 12, Children = { face } };
        void Badge(string drawing, Brush fill, Brush ink) => top.Children.Add(new Border
        {
            Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = fill, BorderBrush = Ui.Background, BorderThickness = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Child = MenuIcons.Draw(drawing, 22, ink, 2.6),
        });
        if (party?.Host == s.Who.Id) Badge(PartyLook.Crown, Ui.Accent, Ui.OnAccent);
        else if (!s.In) Badge(s.State == "Invited" ? MenuIcons.Clock : MenuIcons.Plus, Ui.PanelHigh, Ui.Text);
        if (s.In) _faces[s.Who.Id] = (face, hop);
        var name = Ui.Label(s.Who.Id == _shell.Link.Me?.Id ? "You" : s.Who.Name, 23, s.In ? Ui.Text : Ui.Dim, true, Seat - 20);
        var state = Ui.Label(s.State, 17, Ui.Dim, maxWidth: Seat - 20);
        (name.TextWrapping, name.HorizontalAlignment, state.HorizontalAlignment, state.TextAlignment, state.MaxHeight) = (TextWrapping.NoWrap, HorizontalAlignment.Center, HorizontalAlignment.Center, TextAlignment.Center, 46);
        var all = Ui.Stack(top, name.Margin(0, 8, 0, 0), state);
        (all.Width, all.Height) = (Seat, 232);
        return all;
    }

    private void Person(Person p)
    {
        if (p.Id == _shell.Link.Me?.Id) _shell.ShowMenu(null, () => [.. _together.Mine(), .. _together.Rules()], "Profiles");
        else _shell.ShowMenu(null, () => _together.ForPerson(p.Id), p.Name);
    }

    private void FillNext(Party? party)
    {
        _played = null;
        var all = new List<(FrameworkElement, string, Action)>();
        if (party?.Now is { } on) all.Add((Tile(on.Item, "On now", true), on.Item.Id, () => { if (_together.MayGo) _together.Go(); else Now(); }));
        foreach (var i in party?.Queue ?? []) all.Add((Tile(i, i.By == _shell.Link.Me?.Id ? "Added by you" : $"Added by {_together.Name(i.By)}", false), i.Id, () => _shell.ShowMenu(null, () => _together.QueueItem(i), i.Title)));
        _next.Fill(all);
        _nextTitle.Visibility = party is null ? Visibility.Collapsed : Visibility.Visible;
        _nextTitle.Text = party?.Now is null ? "What comes next" : party.Queue.Count > 0 ? "On now, and what comes next" : "On now";
        _empty.Visibility = party is not null && all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _empty.Text = party?.Host == _shell.Link.Me?.Id ? "Nothing yet. Play a film, a video or a game, and it opens for everybody." : "Nothing yet. Highlight or play a video, open the menu and choose Party to add it here.";
    }

    private void Now() => _shell.ShowMenu(null, () => _together.Rules(), "On now");

    private FrameworkElement Tile(PartyItem item, string by, bool now)
    {
        Look? look = item.App == PartyItem.Game ? _shell.Plugins.Apps.FirstOrDefault(a => a.Id == item.App)?.Look : AppLook.All.FirstOrDefault(l => (l.App?.Id ?? PartyPlaces.Plex) == item.App);
        var picture = new Image { Stretch = Stretch.UniformToFill, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var round = new RectangleGeometry(new Rect(0, 0, TileWide, TileHigh), 14, 14);
        round.Freeze();
        var box = new Grid { Width = TileWide, Height = TileHigh, Clip = round, Background = look?.Fill() ?? Ui.PanelHigh };
        if (look?.Mark(60) is { } mark) { (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); box.Children.Add(mark); }
        box.Children.Add(picture);
        if (now)
        {
            _played = new Rectangle { Fill = Ui.Accent, Height = 6, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
            box.Children.Add(_played);
        }
        Load(item, picture);
        var title = Ui.Label(item.Title, 21, bold: true, maxWidth: TileWide);
        var from = Ui.Label(by, 17, now ? Ui.Accent : Ui.Dim, maxWidth: TileWide);
        title.TextWrapping = from.TextWrapping = TextWrapping.NoWrap;
        return Ui.Stack(box, title.Margin(2, 8, 0, 0), from.Margin(2, 1, 0, 0));
    }

    private async void Load(PartyItem item, Image into)
    {
        try
        {
            BitmapSource? image = null;
            if (item.Picture is { } url && url.StartsWith("https://", StringComparison.Ordinal)) image = await ImageLoader.Web.LoadAsync(url, (int)TileWide * 2, _gone.Token);
            else if (item.App == PartyPlaces.Plex && await _together.Find(item) is { } found && (found.Art ?? found.Thumb) is { } art)
                image = await _shell.Images.LoadAsync(PlexServer.ImagePath(art, (int)TileWide * 2, (int)TileHigh * 2), (int)TileWide * 2, _gone.Token);
            if (image is null) return;
            into.Source = image;
            Ui.Animate(into, OpacityProperty, 1, 300);
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
    }

    private void Actions()
    {
        var at = (_do.Children.Count > 0 ? (Chip)_do.Children[_do.Index] : null)?.Label;
        _do.Clear();
        foreach (var (label, icon, act, first) in _together.Actions())
        {
            var chip = _do.Add(label, act, 22).Icon(icon);
            chip.Current = first;
            chip.CornerRadius = new CornerRadius(14);
        }
        _do.Focus(Math.Max(0, _do.Children.Cast<Chip>().ToList().FindIndex(c => c.Label == at)));
    }

    // ---- Messages ----

    private async void Read()
    {
        Said();
        if (_party is not { } party || _shell.Link.Client is not { } c) return;
        try
        {
            var all = await c.Messages(null);
            if (party != _party || _gone.IsCancellationRequested) return;
            _said = [.. all, .. _said.Where(m => all.All(o => o.Id != m.Id))];
            Said();
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { }
    }

    /// <summary>Something for the party.</summary>
    internal void Take(Message m)
    {
        if (_said.Any(o => o.Id == m.Id)) return;
        _said.Add(m);
        Said();
        Hop(m.From);
    }

    private void Said()
    {
        _lines.Children.Clear();
        TalkView.Lines(_lines, _said.TakeLast(20), _together, _shell.Link.Me?.Id, 340);
        if (_said.Count == 0) _lines.Children.Add(Ui.Label("Nothing written yet.", 20, Ui.Dim));
    }

    // ---- Emojis ----

    private void Hop(string who)
    {
        if (!_faces.TryGetValue(who, out var f)) return;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            f.Hop.BeginAnimation(p, new DoubleAnimation(1.2, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut } });
    }

    internal void Fly(string who, string what)
    {
        if (!_faces.TryGetValue(who, out var f) || !f.Face.IsVisible || _flying.Children.Count >= MostFlying) return;
        Hop(who);
        var from = f.Face.TransformToVisual(_flying).Transform(new Point(FaceSize / 2, FaceSize / 2));
        PartyFaces.Launch(_flying, what, 96, from, new Vector((_random.NextDouble() - 0.35) * 420, -(from.Y + 20) * (0.5 + _random.NextDouble() * 0.5)), _random, 60);
    }

    private void Tick()
    {
        // The small picture lies at the lower right.
        var low = 40 + (_together.Corner.IsOpen ? PartyCorner.Tall + 24 : 0);
        if (_talk.Margin.Bottom != low) _talk.Margin = new Thickness(0, 60, 40, low);
        if (_played is { } p && _together.Part is { } part) p.Width = TileWide * part;
    }

    // ---- Moving ----

    private void Go(int row)
    {
        bool Has(int r) => r switch { 0 => _people.Count > 0, 1 => _do.Children.Count > 0, _ => _next.Count > 0 };
        if (!Has(row)) row = Has(1) ? 1 : 0;
        _row = row;
        (_people.Active, _do.Active, _next.Active) = (row == 0, row == 1, row == 2);
    }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.Up or Nav.Down)
        {
            var before = _row;
            for (var r = _row + (key == Nav.Up ? -1 : 1); r is >= 0 and < Rows; r += key == Nav.Up ? -1 : 1) { Go(r); if (_row == r) break; Go(before); }
            if (_row != before) Sounds.Play(Cue.Move);
            return true;
        }
        if (key == Nav.Menu && _row == 0) { _people.Choose(); return true; }
        if (key is Nav.PlayPause or Nav.Play && _together.MayGo) { _together.Go(); return true; }
        return _row switch { 0 => _people.OnNav(key), 1 => _do.OnNav(key) || key is Nav.Left or Nav.Right, _ => _next.OnNav(key) };
    }

    public override void OnShown() { _together.Page = this; _together.Gone(); _tick.Start(); Fill(); Tick(); }
    public override void Close()
    {
        if (_together.Page == this) _together.Page = null;
        _tick.Stop();
        _gone.Cancel();
        _together.Changed -= Fill;
    }

    internal string Describe() => $"party page row={_row} people={_people.Count}:{_people.Index} do={string.Join(",", _do.Children.Cast<Chip>().Select(c => c.Label))}:{_do.Index} next={_next.Count}:{_next.Index} said={_said.Count}";

    /// <summary>Things in a line that slides when there are more than fit.</summary>
    private sealed class Strip : Canvas
    {
        private const double Pad = 12, Gap = 4;
        private readonly double _wide;
        private readonly TranslateTransform _slide = new();
        private readonly StackPanel _line = new() { Orientation = Orientation.Horizontal };
        private readonly List<(Border Ring, string Id, Action Do)> _all = [];
        private bool _active;

        public event Action<int>? Clicked;
        public int Index { get; private set; }
        public int Count => _all.Count;

        public Strip(double wide)
        {
            _wide = wide + 2 * Pad;
            (Width, ClipToBounds, HorizontalAlignment) = (_wide, true, HorizontalAlignment.Left);
            _line.RenderTransform = _slide;
            Children.Add(_line);
        }

        public void Fill(IEnumerable<(FrameworkElement What, string Id, Action Do)> all)
        {
            var at = Index < _all.Count ? _all[Index].Id : null;
            _all.Clear();
            _line.Children.Clear();
            foreach (var (what, id, act) in all)
            {
                var ring = new Border { Child = what, Padding = new Thickness(Pad - 3), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, Gap, 0), Cursor = Cursors.Hand };
                var index = _all.Count;
                ring.MouseLeftButtonUp += (_, e) => { e.Handled = true; Clicked?.Invoke(index); };
                _all.Add((ring, id, act));
                _line.Children.Add(ring);
            }
            _line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Height = _line.DesiredSize.Height;
            Focus(Math.Max(0, _all.FindIndex(a => a.Id == at)));
        }

        public bool Active { set { _active = value; Paint(); } }
        public void Focus(int index) { Index = Math.Clamp(index, 0, Math.Max(0, _all.Count - 1)); Paint(); }
        public void Choose() { if (Index < _all.Count) _all[Index].Do(); }

        private void Paint()
        {
            for (var i = 0; i < _all.Count; i++)
            {
                var on = _active && i == Index;
                (_all[i].Ring.BorderBrush, _all[i].Ring.Background) = (on ? Ui.Accent : Brushes.Transparent, on ? Ui.PanelHigh : Brushes.Transparent);
            }
            if (_all.Count == 0) return;
            var one = _all[0].Ring.DesiredSize.Width;
            Ui.Animate(_slide, TranslateTransform.XProperty, -Math.Clamp(Index * one - (_wide - one) / 2, 0, Math.Max(0, _all.Count * one - _wide)), 220);
        }

        public bool OnNav(Nav key)
        {
            if (key == Nav.Select) { Choose(); return true; }
            if (key is not (Nav.Left or Nav.Right)) return false;
            var to = Index + (key == Nav.Left ? -1 : 1);
            if (to < 0 || to >= _all.Count) return true;
            Focus(to);
            Sounds.Play(Cue.Move);
            return true;
        }
    }
}
