using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>One thing to choose on a page of Play for it. It rises when it is in focus, and has a check while it is on.</summary>
internal sealed class FairTile : Grid
{
    private readonly Border _box;
    private readonly Border? _check;
    private readonly ScaleTransform _size = new(1, 1);
    private readonly TranslateTransform _up = new();
    private bool _focused, _was;
    public Action Do { get; }
    private readonly Func<bool>? _on;
    /// <summary>What it is about, for a line below.</summary>
    public string About { get; init; } = "";

    public FairTile(FrameworkElement of, double wide, double high, Action act, Func<bool>? on = null)
    {
        (Do, _on, Width, Height, Margin, Cursor) = (act, on, wide, high, new(8), Cursors.Hand);
        Background = Brushes.Transparent;
        (RenderTransformOrigin, RenderTransform) = (new(0.5, 0.5), new TransformGroup { Children = { _size, _up } });
        (of.HorizontalAlignment, of.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(_box = new() { CornerRadius = new(22), BorderThickness = new(3), Child = of });
        if (on is not null)
        {
            _check = NeedLook.Badge(MenuIcons.Check, Ui.Accent, 34);
            (_check.HorizontalAlignment, _check.VerticalAlignment, _check.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new(0, -8, -8, 0));
            (_check.RenderTransformOrigin, _check.RenderTransform) = (new(0.5, 0.5), new ScaleTransform(0, 0));
            Children.Add(_check);
        }
        Paint(false);
    }

    internal string Describe() => $"{(_focused ? "*" : "")}{_size.ScaleX:0.00}/{_up.Y:0.0}/{(_check?.RenderTransform as ScaleTransform)?.ScaleX:0.0}";
    public bool Focused { get => _focused; set { if (_focused != value) { _focused = value; Paint(true); } } }

    /// <summary>After something was chosen, here or in another one.</summary>
    public void Paint(bool moves)
    {
        var on = _on?.Invoke() == true;
        _box.Background = new SolidColorBrush(_focused ? Color.FromArgb(245, 0x3B, 0x2F, 0x63) : on ? Color.FromArgb(225, 0x2A, 0x22, 0x48) : Color.FromArgb(190, 0x17, 0x13, 0x28));
        _box.BorderBrush = _focused ? Ui.Accent : on ? new SolidColorBrush(Color.FromArgb(150, 0xF7, 0xBC, 0x35)) : new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
        Panel.SetZIndex(this, _focused ? 1 : 0);
        var ms = moves ? 230 : 0;
        var ease = new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.7 };
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_size, p, _focused ? 1.07 : 1, ms, ease: ease);
        Ui.Move(_up, TranslateTransform.YProperty, _focused ? -6 : 0, ms, ease: ease);
        if (_check?.RenderTransform is ScaleTransform c && (on != _was || !moves)) foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(c, p, on ? 1 : 0, moves ? 320 : 0, ease: ease);
        _was = on;
    }
}

/// <summary>Rows of <see cref="FairTile"/>, with one in focus.</summary>
internal sealed class FairTiles : StackPanel
{
    private readonly List<List<FairTile>> _rows = [];
    private int _row, _at;
    private bool _active;
    public event Action? Moved, Clicked;
    public FairTile? On => _row < _rows.Count && _at < _rows[_row].Count ? _rows[_row][_at] : null;
    public (int Row, int At) Place => (_row, _at);
    internal string Describe() => string.Join(" ", _rows.SelectMany(r => r).Select(t => t.Describe()));
    public bool Active { get => _active; set { _active = value; Light(); } }

    public void Clear() { Children.Clear(); _rows.Clear(); (_row, _at) = (0, 0); }

    public void Row(IEnumerable<FairTile> tiles, string? head = null)
    {
        var all = tiles.ToList();
        if (all.Count == 0) return;
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var row = _rows.Count;
        for (var i = 0; i < all.Count; i++)
        {
            var (tile, at) = (all[i], i);
            tile.MouseEnter += (_, _) => { if (!Pointer.Hidden) Go(row, at, false); };
            tile.MouseLeftButtonDown += (_, e) => e.Handled = true;
            tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; Clicked?.Invoke(); Go(row, at, false); Press(); };
            line.Children.Add(tile);
        }
        if (head is not null) { var t = Ui.Label(head, 21, Ui.Dim, true); (t.HorizontalAlignment, t.Margin) = (HorizontalAlignment.Center, new(0, row == 0 ? 0 : 14, 0, 2)); Children.Add(t); }
        Children.Add(line);
        _rows.Add(all);
    }

    public void Focus(int row, int at) => Go(Math.Clamp(row, 0, Math.Max(0, _rows.Count - 1)), at, false);
    private void Go(int row, int at, bool heard = true)
    {
        if (_rows.Count == 0) return;
        at = Math.Clamp(at, 0, _rows[row].Count - 1);
        if (heard && (row, at) != (_row, _at)) Toys.Play("fair-slide", 0.5 + (at - _rows[row].Count / 2d) * 0.05, 0.45f, 1.15f);
        (_row, _at) = (row, at);
        Light();
        Moved?.Invoke();
    }
    private void Light() { for (var r = 0; r < _rows.Count; r++) for (var i = 0; i < _rows[r].Count; i++) _rows[r][i].Focused = _active && r == _row && i == _at; }
    public void Paint() { foreach (var t in _rows.SelectMany(r => r)) t.Paint(true); }
    private void Press() { On?.Do(); }

    /// <returns>False for what leads out of it.</returns>
    public bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Left or Nav.Right: Go(_row, _at + (key == Nav.Left ? -1 : 1)); return true;
            case Nav.Up or Nav.Down:
                var to = _row + (key == Nav.Up ? -1 : 1);
                if (to < 0 || to >= _rows.Count) return false;
                // The one that lies nearest, whatever lengths the rows have.
                var x = _at - (_rows[_row].Count - 1) / 2d;
                Go(to, (int)Math.Round(x + (_rows[to].Count - 1) / 2d));
                return true;
            case Nav.Select: Press(); return true;
            default: return false;
        }
    }
}
