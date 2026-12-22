using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The home page as somebody wants it. An app or a row is picked up from its menu and moved where it is, apps also with the mouse, and one list
/// has everything there is, hidden things too. The settings keep the order, see <see cref="HomeOrder"/>.
/// </summary>
public sealed partial class Launcher
{
    /// <summary>Every app, in the usual order. <see cref="_cards"/> are those that show, in the order somebody gave them.</summary>
    private readonly List<Card> _all = [];
    private List<string> _rowIds = [], _before = [];
    private Card? _held;
    private string? _heldRow;
    private bool _rowsWait, _follows, _dragging;
    private (Card Card, Point At)? _press;
    private double _grab;
    private readonly Border _hint = new()
    {
        Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(24), Padding = new Thickness(26, 12, 26, 13),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 34), Opacity = 0, IsHitTestVisible = false,
    };
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(6) };

    /// <summary>An app or a row was picked up and not put down yet.</summary>
    public bool Moving => _held is not null || _heldRow is not null;
    /// <summary>The line at the bottom says what just happened.</summary>
    internal bool Telling => _hintTimer.IsEnabled;

    /// <summary>All apps in their order, for the menu.</summary>
    public IEnumerable<(Look Look, PluginApp? Plugin, bool Hidden)> Apps => Ordered.Select(c => (c.Look, c.Plugin, !_cards.Contains(c)));

    private Settings Kept => _shell.Settings;
    private List<Card> Ordered => HomeOrder.Sort(_all, c => c.Id, Kept.AppOrder, true);
    /// <summary>The rows there are now, and hidden ones that may come back.</summary>
    private List<string> AllRows => HomeOrder.Sort([.. _rowIds.Union(Kept.HiddenRows)], r => r, Kept.RowOrder, false);

    private void ArrangeCards(bool glide)
    {
        var focused = _cards.ElementAtOrDefault(_index);
        var was = _cards.ToHashSet();
        var all = Ordered;
        var shown = all.Where(c => !Kept.HiddenApps.Contains(c.Id)).ToList();
        if (shown.Count == 0) shown = [.. all.Take(1)]; // The plugin with the only app that showed may have gone.
        _cards.Clear();
        _cards.AddRange(shown);
        foreach (var c in _all) c.Visibility = c.Halo.Visibility = shown.Contains(c) ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < shown.Count; i++)
        {
            var (card, x) = (shown[i], i * (CardWidth + CardGap));
            var from = Canvas.GetLeft(card);
            foreach (var e in new FrameworkElement[] { card.Halo, card }) Canvas.SetLeft(e, x);
            if (!glide) continue;
            if (!was.Contains(card)) card.Rise(0);
            else if (from != x) card.Glide(from - x);
        }
        _index = focused is not null && shown.IndexOf(focused) is var at and >= 0 ? at : Math.Clamp(_index, 0, shown.Count - 1);
    }

    // ---- Menus ----

    /// <param name="at">Where the pointer is, or null to open it at the app.</param>
    private void OfferCard(Card card, Point? at)
    {
        Tell(null);
        if (_cards.IndexOf(card) is var index and >= 0) Focus(Area.Apps, index);
        _shell.ShowMenu(at ?? Below(this, card.TransformToAncestor(this).TransformBounds(new Rect(0, 0, CardWidth, CardHeight))), Items, card.Look.Name);

        IEnumerable<MenuItem> Items()
        {
            if (_cards.Count > 1)
            {
                yield return new("Move", () => { if (_cards.Contains(card)) PickUp(card, at is not null); }) { Icon = Arrows };
                yield return new("Hide", () => { ShowApp(card, false); Tell($"{card.Look.Name} is hidden. Arrange the home page, in the menu, brings it back."); }) { Icon = Hidden };
            }
            foreach (var item in MoreItems) yield return item;
        }
    }

    private void OfferRow(Point? at, bool pointer)
    {
        Tell(null);
        if (_board is not { IsEmpty: false } board || _rowTitles.ElementAtOrDefault(board.Row) is not { } row) return;
        _shell.ShowMenu(at ?? Below(board, board.FocusArea), Items, row);

        IEnumerable<MenuItem> Items()
        {
            if (_rowTitles.Count > 1) yield return new("Move this row", () => PickUp(row, pointer)) { Icon = Arrows };
            yield return new("Hide this row", () => { ShowRow(row, false); Tell($"“{row}” is hidden. Arrange the home page, in the menu, brings it back."); }) { Icon = Hidden };
            foreach (var item in MoreItems) yield return item;
        }
    }

    private const string Arrows = "M12 3.5V20.5M3.5 12H20.5M9.5 6L12 3.5 14.5 6M9.5 18L12 20.5 14.5 18M6 9.5L3.5 12 6 14.5M18 9.5L20.5 12 18 14.5",
        Hidden = "M3 12C6 7 9 5.5 12 5.5S18 7 21 12C18 17 15 18.5 12 18.5S6 17 3 12M12 9.5A2.5 2.5 0 1 0 12 14.5A2.5 2.5 0 1 0 12 9.5M4.5 20L19.5 4";

    private IEnumerable<MenuItem> MoreItems =>
    [
        new("Arrange the home page", Arrange, Then.Open) { Icon = MenuIcons.Rows },
        new("VibeCast menu", _shell.OpenMenu, Then.Open) { Icon = MenuIcons.Logo },
    ];

    private static Point? Below(FrameworkElement e, Rect area) => TitleMenus.InWindow(e, area) is { } r ? new Point(r.X + r.Width * 0.12, r.Y + r.Height * 0.62) : null;

    /// <summary>One list with every app and row, for moving, hiding and bringing back.</summary>
    public void Arrange()
    {
        PutDown();
        _shell.ShowMenu(null, Items, "Arrange the home page");

        IEnumerable<MenuItem> Items()
        {
            const string help = "Left and Right move it up and down. OK shows or hides it.";
            yield return MenuItem.Heading("Apps");
            foreach (var c in Ordered)
                yield return new(c.Look.Name, () => ShowApp(c, !_cards.Contains(c)), Then.Stay)
                {
                    On = () => _cards.Contains(c), Value = () => $"{Ordered.IndexOf(c) + 1}", Help = help,
                    Shift = by => MoveApp(c, [.. Ordered.Select(o => o.Id)], by),
                };
            if (AllRows is { Count: > 0 } rows)
            {
                yield return MenuItem.Heading("Rows");
                foreach (var r in rows)
                    yield return new(r, () => ShowRow(r, Kept.HiddenRows.Contains(r)), Then.Stay)
                    {
                        On = () => !Kept.HiddenRows.Contains(r), Value = () => $"{AllRows.IndexOf(r) + 1}", Help = help,
                        Shift = by => { if (!MoveRow(r, AllRows, by)) return false; if (_board is { } b) ShowRows(b); return true; },
                    };
            }
            yield return MenuItem.Heading("Start over");
            yield return new("Put everything back", () => { }) { Icon = MenuIcons.Restart, Help = "The usual order, with nothing hidden.", Sub = () => [new("Yes, put everything back", Reset, Then.Open) { Icon = MenuIcons.Check, Help = "Your own order is gone then." }] };
        }
    }

    private void Reset()
    {
        (Kept.AppOrder, Kept.HiddenApps, Kept.RowOrder, Kept.HiddenRows) = ([], [], [], []);
        Kept.Save();
        ArrangeCards(true);
        if (_board is { } b) ShowRows(b); else Paint(0);
        Arrange();
    }

    // ---- Hiding ----

    private void ShowApp(Card card, bool on)
    {
        if (!on && _cards.Count < 2) return; // One stays, or there would be nothing to choose.
        Kept.HiddenApps.Remove(card.Id);
        if (!on) Kept.HiddenApps.Add(card.Id);
        Kept.Save();
        ArrangeCards(true);
        Paint(0);
    }

    private void ShowRow(string row, bool on)
    {
        Kept.HiddenRows.Remove(row);
        if (!on) Kept.HiddenRows.Add(row);
        Kept.Save();
        if (_board is { } b) ShowRows(b);
    }

    // ---- Moving ----

    /// <param name="seen">The ids it steps through.</param>
    private bool MoveApp(Card card, IReadOnlyList<string> seen, int by)
    {
        if (HomeOrder.Move(HomeOrder.Complete(_all.Select(c => c.Id), Kept.AppOrder, true), seen, card.Id, by) is not { } order) return false;
        Kept.AppOrder = order;
        if (!Moving) Kept.Save();
        ArrangeCards(true);
        Paint(0);
        return true;
    }

    private bool MoveRow(string row, IReadOnlyList<string> seen, int by)
    {
        if (HomeOrder.Move(HomeOrder.Complete(_rowIds.Union(Kept.HiddenRows), Kept.RowOrder, false), seen, row, by) is not { } order) return false;
        Kept.RowOrder = order;
        if (!Moving) Kept.Save();
        return true;
    }

    private void PickUp(Card card, bool pointer)
    {
        Focus(Area.Apps, _cards.IndexOf(card));
        (_held, _before, _follows, _grab) = (card, Kept.AppOrder, pointer, CardWidth / 2);
        foreach (var c in _all) if (c != card) c.Aside(true);
        ShowHeld();
        ShowHint();
    }

    private void PickUp(string row, bool pointer)
    {
        if (_board is not { } board || _rowTitles.IndexOf(row) is not (>= 0 and var at)) return;
        Focus(Area.Rows, 0);
        if (board.Row != at) board.Select(at, 0);
        (_heldRow, _before, _follows) = (row, Kept.RowOrder, pointer);
        board.Lit = true;
        Paint(0);
        ShowHint();
    }

    private void ShowHeld() => _held?.Hold(true, _index > 0, _index < _cards.Count - 1);

    /// <summary>A key while something is held.</summary>
    private void Place(Nav key)
    {
        if (_follows && _held is { } card) card.Glide(0); // From the pointer to its place.
        _follows = false;
        var (less, more) = _held is not null ? (Nav.Left, Nav.Right) : (Nav.Up, Nav.Down);
        if (key == less || key == more) Step(key == less ? -1 : 1);
        else if (key is Nav.Select or Nav.Menu or Nav.Play or Nav.PlayPause) PutDown();
        else if (key == Nav.Back) PutDown(false);
    }

    private bool Step(int by)
    {
        if (_held is { } card)
        {
            if (!MoveApp(card, [.. _cards.Select(c => c.Id)], by)) return false;
            ShowHeld();
        }
        else if (_heldRow is { } row && _board is { } board)
        {
            if (!MoveRow(row, [.. _rowTitles.OfType<string>()], by)) return false;
            var at = board.Row;
            (_rowTitles[at], _rowTitles[at + by]) = (_rowTitles[at + by], _rowTitles[at]);
            board.MoveRowBy(by);
            Paint(0);
        }
        Sounds.Play(Cue.Move);
        return true;
    }

    /// <summary>Ends the moving, where it is now or where it was before.</summary>
    public void PutDown(bool keep = true)
    {
        _press = null;
        if (!Moving) return;
        var (card, row) = (_held, _heldRow);
        (_held, _heldRow, _follows) = (null, null, false);
        if (_dragging) { _dragging = false; ReleaseMouseCapture(); }
        Tell(null);
        if (card is not null)
        {
            if (!keep) Kept.AppOrder = _before;
            card.Hold(false, false, false);
            card.Glide(0);
            foreach (var c in _all) if (c != card) c.Aside(false);
            if (!keep) ArrangeCards(true);
        }
        if (row is not null && _board is { } board)
        {
            if (!keep) Kept.RowOrder = _before;
            board.Lit = false;
            if (!keep || _rowsWait) ShowRows(board);
            _rowsWait = false;
        }
        Kept.Save();
        Paint(0);
    }

    // ---- The pointer ----

    private void Drag(MouseEventArgs e)
    {
        var p = e.GetPosition(_apps);
        if (!Moving && _press is { } press && Math.Abs(p.X - press.At.X) > 14 && _cards.Count > 1 && _cards.IndexOf(press.Card) is var index and >= 0)
        {
            var left = Canvas.GetLeft(press.Card);
            PickUp(press.Card, true);
            _grab = press.At.X - left;
            _dragging = CaptureMouse();
            ShowHint();
        }
        if (_held is not { } card || !_follows) return;
        const double step = CardWidth + CardGap;
        var x = p.X - _grab;
        var to = Math.Clamp((int)Math.Round(x / step), 0, _cards.Count - 1);
        while (to != _index && Step(Math.Sign(to - _index))) { }
        card.Follow(Math.Clamp(x, -CardGap, (_cards.Count - 1) * step + CardGap) - _index * step);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _press = null;
        if (!Moving) return;
        e.Handled = true; // It only puts it down, and opens nothing.
        PutDown();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { if (_dragging && e.OriginalSource == this) PutDown(); }
    protected override void OnMouseLeave(MouseEventArgs e) { if (!_dragging) _press = null; }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (!Moving) return;
        e.Handled = true;
        Step(e.Delta > 0 ? -1 : 1);
    }

    // ---- The line at the bottom ----

    private Border BuildHint()
    {
        _hintTimer.Tick += (_, _) => Tell(null);
        InHand.Changed += () => { if (Moving) ShowHint(); };
        return _hint;
    }

    private void ShowHint()
    {
        var card = _held is not null;
        if (PadInHand.Style is { } style)
            Show(PadGlyph.Row(style, 34, (card ? [PadButton.Left, PadButton.Right] : [PadButton.Up, PadButton.Down], "Move"), ([PadButton.South], "Put it here"), ([PadButton.East], "Back to where it was")));
        else
            Show(Ui.Label(_dragging ? "Let go to put it here" : _follows ? card ? "A click puts it here" : "The wheel moves it, and a click puts it here" : (card ? "Left and Right" : "Up and Down") + InHand.Say(" move it.   OK puts it here.   Back returns it to where it was."), 23));
    }

    private void Tell(string? text)
    {
        _hintTimer.Stop();
        if (text is null) { Move(_hint, OpacityProperty, 0, 200); return; }
        Show(Ui.Label(text, 23));
        _hintTimer.Start();
    }

    private void Show(UIElement what)
    {
        _hintTimer.Stop();
        _hint.Child = what;
        Move(_hint, OpacityProperty, 1, 200);
    }
}
