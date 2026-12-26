using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Who somebody is on the server: a name, a character and a colour. For new people and for changing it later.</summary>
public sealed class ProfileScreen : Screen, ITakesSpeech
{
    SpokenBox? ITakesSpeech.Box => Writing_ ? _pad.Box : null;
    private const int Across = 10, Tile = 96, High = 3; // Three lines hold the longest list, and everything below stays where it is.
    private readonly Func<Profile, Task<string?>> _save;
    private readonly LookBorder _large = new() { Width = 440, Height = 500, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<AvatarView> _small = [];
    private readonly DispatcherTimer _show = new() { Interval = TimeSpan.FromMilliseconds(3600) };
    private AvatarView? _shown;
    private int _step;
    private readonly TextBlock _name = Ui.Label("", 44, bold: true, maxWidth: 420), _status = Ui.Label("", 22, Theming.Dim, maxWidth: 1000);
    private readonly StackPanel _choices = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _page = new() { Width = 1560, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<List<Spot>> _rows = [];
    private readonly WordPad _pad;
    private readonly StackPanel _writing;
    private readonly ChipRow _nameRow = new(), _tabs = new(), _endRow = new();
    private readonly StackPanel _grid = new() { Height = High * (Tile + 8) };
    private readonly TextBlock _called = Ui.Label(" ", 22, bold: true);
    private readonly List<Spot> _colours;
    private const int Top = 2; // The name and the tabs are above the rows.
    private WearOn? _tab;
    private Profile _now;
    private int _row, _column;
    private bool _busy;

    /// <summary>One thing to choose: a character or a colour.</summary>
    private sealed record Spot(Border Ring, Func<bool> Chosen, Action Choose, string Name);

    public ProfileScreen(string title, Profile start, string saveLabel, Func<Profile, Task<string?>> save, string ask = "Enter your name", WearOn? at = null)
    {
        (_now, _save) = (start with { Avatar = Avatar.LookOf(start.Avatar, start.Face) }, save);
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        _name.TextAlignment = TextAlignment.Center;
        var left = Ui.Stack(_large, _name.Margin(0, 10, 0, 0));
        (left.VerticalAlignment, left.Width, left.HorizontalAlignment) = (VerticalAlignment.Center, 460, HorizontalAlignment.Left);

        _choices.Children.Add(Ui.Label(title, 46, bold: true).Margin(0, 0, 0, 22));
        _nameRow.Add("Change the name", () => Write(true), 24).Icon("M4 20L5 15.5 16 4.5 19.5 8 8.5 19ZM14 6.5L17.5 10");
        _nameRow.Clicked += () => Go(0, 0);
        _choices.Children.Add(_nameRow);
        foreach (var (name, on) in new (string, WearOn?)[] { ("Character", null), ("Hats", WearOn.Head), ("Outfits", WearOn.Body), ("Face", WearOn.Face) }) _tabs.Add(name, () => Tab(on), 22);
        _tabs.Add("Surprise me", () => { _now = _now with { Avatar = Wardrobe.Surprise(_now.Avatar!, Random.Shared) }; Paint(); }, 22);
        _tabs.Clicked += () => Go(1, 0);
        _choices.Children.Add(_tabs.Margin(0, 20, 0, 14));
        _choices.Children.Add(_grid);
        _choices.Children.Add(_called.Margin(4, 0, 0, 0));
        _choices.Children.Add(Ui.Label("Colour", 22, Theming.Dim).Margin(4, 14, 0, 8));
        _colours = [.. Enumerable.Range(0, Faces.Colours).Select(c => Make(new System.Windows.Shapes.Ellipse { Width = 46, Height = 46, Fill = new SolidColorBrush(Faces.Tone(c)) }, 60, "", () => _now.Colour == c, () => _now = _now with { Colour = c }))];
        _choices.Children.Add(Line(_colours));
        Tab(at);
        _endRow.Add(saveLabel, Save, 26);
        _endRow.Clicked += () => Go(Last, 0);
        _choices.Children.Add(_endRow.Margin(0, 30, 0, 0));
        _choices.Children.Add(_status.Margin(4, 18, 0, 0));
        _choices.Margin = new Thickness(520, 0, 0, 0);

        _pad = new WordPad("Name", "Done", ServerText.NameLength, true, n => { _now = _now with { Name = n }; Write(false); });
        _writing = Ui.Stack(Ui.Label(ask, 46, bold: true).Margin(0, 0, 0, 26), _pad);
        (_writing.VerticalAlignment, _writing.HorizontalAlignment, _writing.Visibility) = (VerticalAlignment.Center, HorizontalAlignment.Center, Visibility.Collapsed);
        _page.Children.Add(left);
        _page.Children.Add(_choices);
        _show.Tick += (_, _) => Next();
        Loaded += (_, _) => _show.Start();
        Unloaded += (_, _) => _show.Stop();
        Children.Add(_page);
        Children.Add(_writing);
        _row = start.Name.Length > 0 ? 1 : 0;
        if (at is not null) (_row, _column) = Worn();
        Paint();
        if (start.Name.Length == 0) Write(true);
    }

    private int Last => Top + _rows.Count;

    private static StackPanel Line(IEnumerable<Spot> row)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var s in row) line.Children.Add(s.Ring);
        return line;
    }

    /// <summary>What there is to choose of one kind: characters, or something for them to wear.</summary>
    private void Tab(WearOn? on)
    {
        _tab = on;
        _grid.Children.Clear();
        _small.Clear();
        _rows.Clear();
        IEnumerable<Spot> spots;
        if (on is { } place)
        {
            var who = Avatar.IdOf(_now.Avatar, _now.Face);
            spots = new Garment?[] { null }.Concat(Wardrobe.For(place)).Select(g =>
            {
                var tile = WardrobeTile.Of(who, _now.Colour, g, Tile - 8, false);
                (tile.Background, tile.BorderThickness) = (Brushes.Transparent, default);
                if (tile.Child is AvatarView v) _small.Add(v);
                return Make(tile, Tile, g?.Name ?? "Nothing", () => Wardrobe.On(_now.Avatar, place)?.Id == g?.Id, () => _now = _now with { Avatar = Wardrobe.With(_now.Avatar!, place, g?.Id) }, 22);
            });
        }
        else
            spots = Avatar.All.Select(a =>
            {
                var view = new AvatarView(a.Id, _now.Colour, Tile - 8, Tile - 8) { Frame = AvatarFrame.Head, Rate = 30 };
                view.Tell(v => v.Seated = false);
                _small.Add(view);
                // Older versions of VibeCast know icons only, so they get the one that comes closest.
                return Make(view, Tile, a.Name, () => Avatar.IdOf(_now.Avatar, _now.Face) == a.Id, () => _now = _now with { Avatar = Wardrobe.Dress(a.Id, Wardrobe.Clothes(_now.Avatar)), Face = Faces.Near(a.Id) }, 22);
            });
        foreach (var some in spots.Chunk(Across)) { _rows.Add([.. some]); _grid.Children.Add(Line(some)); }
        _rows.Add(_colours);
        foreach (var (i, c) in _tabs.Children.OfType<Chip>().Index()) c.Current = i == (on is { } p ? (int)p + 1 : 0);
        if (_shown is not null) Paint();
    }

    /// <summary>Where what is chosen of this kind is.</summary>
    private (int, int) Worn()
    {
        for (var r = 0; r < _rows.Count - 1; r++) if (_rows[r].FindIndex(s => s.Chosen()) is >= 0 and var c) return (Top + r, c);
        return (Top, 0);
    }

    private Spot Make(UIElement what, double size, string name, Func<bool> chosen, Action choose, double round = 0)
    {
        var ring = new LookBorder { Width = size, Height = size, CornerRadius = new CornerRadius(round > 0 ? round : size / 2), BorderThickness = new Thickness(4), Margin = new Thickness(0, 0, 8, 8), Child = what, Cursor = Cursors.Hand, Background = round > 0 ? Theming.Panel : Brushes.Transparent };
        ((FrameworkElement)what).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)what).VerticalAlignment = VerticalAlignment.Center;
        var spot = new Spot(ring, chosen, choose, name);
        ring.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            var r = _rows.FindIndex(l => l.Contains(spot));
            Go(Top + r, _rows[r].IndexOf(spot));
            Choose();
        };
        return spot;
    }

    private void Go(int row, int column) { (_row, _column) = (row, column); Paint(); }
    internal string Describe() => $"profile {_now} at {_row},{_column}";

    private void Choose() { _rows[_row - Top][_column].Choose(); Paint(); }

    private void Paint()
    {
        var here = !Writing_;
        _nameRow.Active = here && _row == 0;
        _tabs.Active = here && _row == 1;
        _endRow.Active = here && _row == Last;
        var name = "";
        for (var r = 0; r < _rows.Count; r++)
            for (var c = 0; c < _rows[r].Count; c++)
            {
                var (s, on) = (_rows[r][c], here && r == _row - Top && c == _column);
                if (on) name = s.Name;
                s.Ring.BorderBrush = on ? Brushes.White : s.Chosen() ? Theming.Accent : Brushes.Transparent;
            }
        if (name.Length == 0 && _tab is { } place) name = Wardrobe.On(_now.Avatar, place)?.Name ?? "";
        _called.Text = name.Length > 0 ? name : _tab is null ? Avatar.NameOf(Avatar.IdOf(_now.Avatar, _now.Face)) : " ";
        if (_shown?.Id == Avatar.IdOf(_now.Avatar, _now.Face))
        {
            if (_shown.Clothed != _now.Avatar)
            {
                // It changes in peace, and only then goes on with what it does.
                _shown.Tell(a => { a.Act = AvatarAct.Idle; a.Wear(_now.Avatar); });
                _show.Stop();
                _show.Start();
            }
        }
        else
        {
            _large.Child = _shown = new AvatarView(_now.Avatar!, _now.Colour, 440, 500);
            _step = 0;
            Next();
        }
        foreach (var v in _small.Append(_shown!)) if (v.Colour != _now.Colour) v.Colour = _now.Colour;
        _name.Text = _now.Name.Length > 0 ? _now.Name : "Name";
        _name.Foreground = _now.Name.Length > 0 ? Ui.Text : Theming.Dim;
    }

    /// <summary>What there is to see of it, one after the other: it waves, watches a film, plays, and feels something in between.</summary>
    private static readonly (AvatarAct Act, string? Feels)[] All =
        [(AvatarAct.Idle, "\U0001F44B"), (AvatarAct.Watch, null), (AvatarAct.Watch, "\U0001F602"), (AvatarAct.Watch, "\U0001F62E"), (AvatarAct.Play, null), (AvatarAct.Play, "\U0001F525"), (AvatarAct.Idle, "\u2764"), (AvatarAct.Idle, "\U0001F622"), (AvatarAct.Idle, "\U0001F44F"), (AvatarAct.Idle, "\U0001F389")];

    private void Next()
    {
        var (act, feels) = All[_step++ % All.Length];
        _shown?.Tell(a => { a.Act = act; if (feels is not null) a.Feel(feels); });
        _show.Stop();
        _show.Start();
    }

    private bool Writing_ => _writing.Visibility == Visibility.Visible;
    public override bool Writing => Writing_ && _pad.Real;

    private void Write(bool on)
    {
        if (on) _pad.Set(_now.Name);
        _writing.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _page.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (!on && _row == 0 && _now.Name.Length > 0) (_row, _column) = Worn();
        Paint();
    }

    private async void Save()
    {
        if (_busy) return;
        if (_now.Name.Length == 0) { Write(true); return; }
        _busy = true;
        _status.Text = "Saving…";
        _status.Text = await _save(_now) ?? "";
        _busy = false;
    }

    internal bool OnPad(PadButton b) => Writing_ && _pad.OnPad(b);
    public override void OnLetter(char c) { if (Writing_) _pad.OnText(char.ToLowerInvariant(c).ToString()); }
    public override bool OnText(string text) => Writing_ && _pad.OnText(text);
    public override bool OnEscape() { _pad.OnEscape(); return false; }

    public override bool OnNav(Nav key)
    {
        if (Writing_)
        {
            if (_pad.OnNav(key)) return true;
            if (key == Nav.Back && _now.Name.Length > 0) { Write(false); return true; }
            return key != Nav.Back;
        }
        var last = Last;
        if (_row == 1 && _tabs.OnNav(key)) return true;
        switch (key)
        {
            case Nav.Up or Nav.Down:
                var to = _row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to > last) return true;
                bool Lone(int r) => r < Top || r == last;
                // Straight up and down, as far as the lines go. The colours are narrower than the icons.
                var x = Lone(_row) ? 0 : _column * (_rows[_row - Top][0].Ring.Width + 8);
                _column = Lone(to) ? 0 : Math.Min(_rows[to - Top].Count - 1, (int)Math.Round(x / (_rows[to - Top][0].Ring.Width + 8)));
                _row = to;
                Sounds.Play(Cue.Move);
                Paint();
                return true;
            case Nav.Left or Nav.Right when _row >= Top && _row < last:
                var at = _column + (key == Nav.Left ? -1 : 1);
                if (at >= 0 && at < _rows[_row - Top].Count) { _column = at; Sounds.Play(Cue.Move); Paint(); }
                return true;
            case Nav.Select:
                if (_row == 0) _nameRow.OnNav(key); else if (_row == last) _endRow.OnNav(key); else Choose();
                return true;
            case Nav.Left or Nav.Right: return true;
            default: return false;
        }
    }
}
