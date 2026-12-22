using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Who somebody is on the server: a name, an icon and a colour. For new people and for changing it later.</summary>
public sealed class ProfileScreen : Screen
{
    private const int Across = 10;
    private readonly Func<Profile, Task<string?>> _save;
    private readonly Border _large = new() { Width = 260, Height = 260, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _name = Ui.Label("", 44, bold: true, maxWidth: 420), _status = Ui.Label("", 22, Ui.Dim, maxWidth: 1000);
    private readonly StackPanel _choices = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _page = new() { Width = 1560, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<List<Spot>> _rows = [];
    private readonly WordPad _pad;
    private readonly StackPanel _writing;
    private readonly ChipRow _nameRow = new(), _endRow = new();
    private Profile _now;
    private int _row, _column;
    private bool _busy;

    /// <summary>One thing to choose: an icon or a colour.</summary>
    private sealed record Spot(Border Ring, Func<bool> Chosen, Action Choose);

    public ProfileScreen(string title, Profile start, string saveLabel, Func<Profile, Task<string?>> save)
    {
        (_now, _save) = (start, save);
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        _name.TextAlignment = TextAlignment.Center;
        var left = Ui.Stack(_large, _name.Margin(0, 26, 0, 0));
        (left.VerticalAlignment, left.Width, left.HorizontalAlignment) = (VerticalAlignment.Center, 420, HorizontalAlignment.Left);

        _choices.Children.Add(Ui.Label(title, 46, bold: true).Margin(0, 0, 0, 22));
        _nameRow.Add("Change the name", () => Write(true), 24).Icon("M4 20L5 15.5 16 4.5 19.5 8 8.5 19ZM14 6.5L17.5 10");
        _nameRow.Clicked += () => Go(0, 0);
        _choices.Children.Add(_nameRow);
        _choices.Children.Add(Ui.Label("Icon", 22, Ui.Dim).Margin(4, 24, 0, 8));
        foreach (var faces in Faces.All.Chunk(Across)) Line(faces.Select(f => Make(Faces.Draw(f, _now.Colour, 76), 88, () => _now.Face == f, () => _now = _now with { Face = f })));
        _choices.Children.Add(Ui.Label("Colour", 22, Ui.Dim).Margin(4, 20, 0, 8));
        Line(Enumerable.Range(0, Faces.Colours).Select(c => Make(new System.Windows.Shapes.Ellipse { Width = 46, Height = 46, Fill = new SolidColorBrush(Faces.Tone(c)) }, 60, () => _now.Colour == c, () => _now = _now with { Colour = c })));
        _endRow.Add(saveLabel, Save, 26);
        _endRow.Clicked += () => Go(_rows.Count + 1, 0);
        _choices.Children.Add(_endRow.Margin(0, 30, 0, 0));
        _choices.Children.Add(_status.Margin(4, 18, 0, 0));
        _choices.Margin = new Thickness(520, 0, 0, 0);

        _pad = new WordPad("Your name", "Done", ServerText.NameLength, true, n => { _now = _now with { Name = n }; Write(false); });
        _writing = Ui.Stack(Ui.Label("What should people call you?", 46, bold: true).Margin(0, 0, 0, 26), _pad);
        (_writing.VerticalAlignment, _writing.HorizontalAlignment, _writing.Visibility) = (VerticalAlignment.Center, HorizontalAlignment.Center, Visibility.Collapsed);
        _page.Children.Add(left);
        _page.Children.Add(_choices);
        Children.Add(_page);
        Children.Add(_writing);
        _row = start.Name.Length > 0 ? 1 : 0;
        Paint();
        if (start.Name.Length == 0) Write(true);
    }

    private void Line(IEnumerable<Spot> spots)
    {
        var row = spots.ToList();
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var s in row) line.Children.Add(s.Ring);
        _choices.Children.Add(line);
        _rows.Add(row);
    }

    private Spot Make(UIElement what, double size, Func<bool> chosen, Action choose)
    {
        var ring = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(4), Margin = new Thickness(0, 0, 8, 8), Child = what, Cursor = Cursors.Hand, Background = Brushes.Transparent };
        ((FrameworkElement)what).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)what).VerticalAlignment = VerticalAlignment.Center;
        var spot = new Spot(ring, chosen, choose);
        ring.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            var r = _rows.FindIndex(l => l.Contains(spot));
            Go(r + 1, _rows[r].IndexOf(spot));
            Choose();
        };
        return spot;
    }

    private void Go(int row, int column) { (_row, _column) = (row, column); Paint(); }

    private void Choose() { _rows[_row - 1][_column].Choose(); Paint(); }

    private void Paint()
    {
        var here = !Writing_;
        _nameRow.Active = here && _row == 0;
        _endRow.Active = here && _row == _rows.Count + 1;
        for (var r = 0; r < _rows.Count; r++)
            for (var c = 0; c < _rows[r].Count; c++)
            {
                var (s, on) = (_rows[r][c], here && r == _row - 1 && c == _column);
                s.Ring.BorderBrush = on ? Brushes.White : s.Chosen() ? Ui.Accent : Brushes.Transparent;
            }
        _large.Child = Faces.Draw(_now.Face, _now.Colour, 260, _now.Name);
        _name.Text = _now.Name.Length > 0 ? _now.Name : "Your name";
        _name.Foreground = _now.Name.Length > 0 ? Ui.Text : Ui.Dim;
    }

    private bool Writing_ => _writing.Visibility == Visibility.Visible;
    public override bool Writing => Writing_ && _pad.Real;

    private void Write(bool on)
    {
        if (on) _pad.Set(_now.Name);
        _writing.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _page.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (!on && _row == 0 && _now.Name.Length > 0) (_row, _column) = (1, 0);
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
        var last = _rows.Count + 1;
        switch (key)
        {
            case Nav.Up or Nav.Down:
                var to = _row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to > last) return true;
                int Count(int r) => r == 0 || r == last ? 1 : _rows[r - 1].Count;
                // Straight up and down, as far as the lines go. The colours are narrower than the icons.
                var x = _row == 0 || _row == last ? 0 : _column * (_rows[_row - 1][0].Ring.Width + 8);
                _column = to == 0 || to == last ? 0 : Math.Min(Count(to) - 1, (int)Math.Round(x / (_rows[to - 1][0].Ring.Width + 8)));
                _row = to;
                Sounds.Play(Cue.Move);
                Paint();
                return true;
            case Nav.Left or Nav.Right when _row > 0 && _row < last:
                var at = _column + (key == Nav.Left ? -1 : 1);
                if (at >= 0 && at < _rows[_row - 1].Count) { _column = at; Sounds.Play(Cue.Move); Paint(); }
                return true;
            case Nav.Select:
                if (_row == 0) _nameRow.OnNav(key); else if (_row == last) _endRow.OnNav(key); else Choose();
                return true;
            case Nav.Left or Nav.Right: return true;
            default: return false;
        }
    }
}
