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
    private readonly LookBorder _hint = new()
    {
        Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(24), Padding = new Thickness(26, 12, 26, 13),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 34), Opacity = 0, IsHitTestVisible = false,
    };
    private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(6) };

    /// <summary>An app or a row was picked up and not put down yet.</summary>
    public bool Moving => _held is not null || _heldRow is not null;
    /// <summary>The line at the bottom says what just happened.</summary>
    internal bool Telling => _hintTimer.IsEnabled;

    /// <summary>All apps in their order, for the menu.</summary>
    public IEnumerable<(Look Look, PluginApp? Plugin, bool Hidden)> Apps => Ordered.Select(c => (c.Look, c.Plugin, !_cards.Contains(c)))
        .Concat(_doors.Select(d => (d.Look, (PluginApp?)d, Kept.HiddenRows.Contains(DoorsRow))));

    /// <summary>The row under Continue watching with the ways to find something to watch: apps of VibeCast's own, with a large card each.</summary>
    internal const string DoorsRow = "Discover";
    private const string GoingRow = "Continue watching";
    private IReadOnlyList<PluginApp> _doors = [];
    private List<PlexItem> _doorTiles = [];
    /// <summary>The apps of that row. The picture of a card is tiles/&lt;id&gt;-door.jpg, and what stands before it &lt;id&gt;-door.png, 1200 x 460.</summary>
    internal IReadOnlyList<PluginApp> Doors
    {
        set => (_doors, _doorTiles) = (value, [.. value.Select(d => new PlexItem { RatingKey = "door:" + d.Id, Type = "door", Door = d.Id, Title = d.Look.Name, Tagline = d.Look.Tagline })]);
    }

    private Settings Kept => _shell.Settings;
    private List<Card> Ordered => InLines(HomeOrder.Sort(_all, c => c.Id, Kept.AppOrder, true)) is var (apps, games) ? [.. apps, .. games] : [];
    private (List<Card> Apps, List<Card> Games) InLines(List<Card> cards) => HomeOrder.Lines(cards, c => c.ForGames, Kept.GamesRow);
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
        _split = InLines(shown).Apps.Count;
        foreach (var c in _all) c.Visibility = c.Halo.Visibility = shown.Contains(c) ? Visibility.Visible : Visibility.Collapsed;
        for (var i = 0; i < shown.Count; i++)
        {
            var (line, column) = i < _split ? (_lines[0], i) : (_lines[1], i - _split);
            var (card, x) = (shown[i], column * (CardWidth + CardGap));
            var from = Canvas.GetLeft(card);
            var stays = line.Has(card);
            if (!stays) { LineOf(card).Drop(card); line.Take(card); }
            foreach (var e in new FrameworkElement[] { card.Halo, card }) Canvas.SetLeft(e, x);
            if (!glide) continue;
            if (!was.Contains(card) || !stays) card.Rise(0);
            else if (from != x) card.Glide(from - x);
        }
        _index = focused is not null && shown.IndexOf(focused) is var at and >= 0 ? at : Math.Clamp(_index, 0, shown.Count - 1);
        PlaceRow();
        Settle();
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
            if (CardsBeside(card).Count > 1) yield return new("Move", () => { if (_cards.Contains(card)) PickUp(card, at is not null); }) { Icon = Arrows };
            if (_cards.Count > 1)
            {
                yield return new("Hide", () => { ShowApp(card, false); Tell($"{card.Look.Name} is hidden. To show it again, choose Edit home page in the menu."); }) { Icon = Hidden };
            }
            foreach (var item in MoreItems) yield return item;
        }
    }

    private void OfferRow(Point? at, bool pointer)
    {
        Tell(null);
        if (_board is not { IsEmpty: false } board || _rowTitles.ElementAtOrDefault(board.Row) is not { } row) return;
        // A title of a streaming app offers the same as in that app. What is for the whole row comes after that.
        var web = board.Selected?.Web is { Page: not null } w ? w : null;
        var mine = board.Selected is { Web: null, Door: null } plex ? plex : null;
        _shell.ShowMenu(at ?? Below(board, board.FocusArea), Items, web is null ? row : TitleMenus.Called(web.Title));

        IEnumerable<MenuItem> Items()
        {
            if (web is not null)
            {
                yield return new(web.At > 0 ? "Resume" : "Play", () => _shell.PlayNow(web), Then.Leave) { Icon = MenuIcons.Play };
                foreach (var queue in _shell.Together.ToQueue(Together.Of(web))) yield return queue;
                foreach (var recommend in _shell.Together.Recommend(Together.Of(web))) yield return recommend;
                yield return new(web.IsSeries ? "Go to series" : "Go to film", () => _shell.OpenPage(web), Then.Leave) { Icon = web.IsSeries ? MenuIcons.Episodes : MenuIcons.About };
            }
            else if (mine is not null) foreach (var recommend in _shell.Together.Recommend(mine)) yield return recommend;
            if (_rowTitles.Count > 1) yield return new("Move row", () => PickUp(row, pointer)) { Icon = Arrows };
            yield return new("Hide row", () => { ShowRow(row, false); Tell($"“{row}” is hidden. To show it again, choose Edit home page in the menu."); }) { Icon = Hidden };
            foreach (var item in MoreItems) yield return item;
        }
    }

    private const string Arrows = "M12 3.5V20.5M3.5 12H20.5M9.5 6L12 3.5 14.5 6M9.5 18L12 20.5 14.5 18M6 9.5L3.5 12 6 14.5M18 9.5L20.5 12 18 14.5",
        Hidden = "M3 12C6 7 9 5.5 12 5.5S18 7 21 12C18 17 15 18.5 12 18.5S6 17 3 12M12 9.5A2.5 2.5 0 1 0 12 14.5A2.5 2.5 0 1 0 12 9.5M4.5 20L19.5 4";

    private IEnumerable<MenuItem> MoreItems =>
    [
        new("Edit home page", Arrange, Then.Open) { Icon = MenuIcons.Rows },
        new("Theme", _shell.ChooseTheme, Then.Leave) { Icon = HomeTheme.Icon },
        new("VibeCast menu", _shell.OpenMenu, Then.Open) { Icon = MenuIcons.Logo },
    ];

    private static Point? Below(FrameworkElement e, Rect area) => TitleMenus.InWindow(e, area) is { } r ? new Point(r.X + r.Width * 0.12, r.Y + r.Height * 0.62) : null;

    /// <summary>One list with every app and row, for moving, hiding and bringing back.</summary>
    public void Arrange()
    {
        PutDown();
        _shell.ShowMenu(null, Items, "Edit home page");

        IEnumerable<MenuItem> Items()
        {
            const string help = "Left and Right change its position. OK shows or hides it.";
            var (apps, games) = InLines(Ordered);
            foreach (var (name, some) in new[] { ("Apps", apps), ("Games", games) })
            {
                if (some.Count == 0) continue;
                yield return MenuItem.Heading(name);
                foreach (var c in some)
                    yield return new(c.Look.Name, () => ShowApp(c, !_cards.Contains(c)), Then.Stay)
                    {
                        On = () => _cards.Contains(c), Value = () => $"{Listed(c).IndexOf(c.Id) + 1}", Help = help,
                        Shift = by => MoveApp(c, Listed(c), by),
                    };
            }
            if (_all.Any(c => c.ForGames))
            {
                yield return MenuItem.Heading("Layout");
                yield return new("Games in their own row", () => SplitGames(!Kept.GamesRow), Then.Stay)
                {
                    Relists = true, On = () => Kept.GamesRow, Help = "Shows games in a row below the other apps.",
                };
            }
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
            yield return MenuItem.Heading("Reset");
            yield return new("Reset to defaults", () => { }) { Icon = MenuIcons.Restart, Help = "Restores the default order and shows all apps and rows.", Sub = () => [new("Reset home page", Reset, Then.Open) { Icon = MenuIcons.Check, Help = "This can't be undone." }] };
        }

        // The ids of the list that the app is in.
        List<string> Listed(Card c) => InLines(Ordered) is var (a, g) && g.Contains(c) ? [.. g.Select(o => o.Id)] : [.. a.Select(o => o.Id)];
    }

    private void SplitGames(bool on)
    {
        Kept.GamesRow = on;
        Kept.Save();
        ArrangeCards(true);
        Paint(0);
    }

    private void Reset()
    {
        (Kept.AppOrder, Kept.HiddenApps, Kept.RowOrder, Kept.HiddenRows, Kept.GamesRow) = ([], [], [], [], true);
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

    private void ShowHeld() => _held?.Hold(true, Column > 0, Column < Span(LineNow).Count - 1);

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
            if (!MoveApp(card, [.. CardsBeside(card).Select(c => c.Id)], by)) return false;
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
        if ((_held ?? _press?.Card) is not { } over) return;
        var p = e.GetPosition(LineOf(over).Cards);
        if (!Moving && _press is { } press && Math.Abs(p.X - press.At.X) > 14 && CardsBeside(press.Card).Count > 1 && _cards.IndexOf(press.Card) is var index and >= 0)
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
        var last = Span(LineNow).Count - 1;
        var to = Math.Clamp((int)Math.Round(x / step), 0, last);
        while (to != Column && Step(Math.Sign(to - Column))) { }
        card.Follow(Math.Clamp(x, -CardGap, last * step + CardGap) - Column * step);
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
        if (_sheet is ThemePicker themes && !Covering)
        {
            e.Handled = true;
            for (var steps = _wheel.Turn(e.Delta, Environment.TickCount64); steps != 0; steps -= Math.Sign(steps)) themes.OnNav(steps > 0 ? Nav.Left : Nav.Right);
            return;
        }
        if (_sheet is not null || Covering) return;
        e.Handled = true;
        if (!Moving)
        {
            var sideways = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            Wheel(sideways ? -e.Delta : e.Delta, sideways); // Down is to the right then, as everywhere in Windows.
            return;
        }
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
            Show(PadGlyph.Row(style, 34, (card ? [PadButton.Left, PadButton.Right] : [PadButton.Up, PadButton.Down], "Move"), ([PadButton.South], "Done"), ([PadButton.East], "Cancel")));
        else
            Show(Ui.Label(_dragging ? "Release to drop" : _follows ? card ? "Click to drop" : "Scroll to move, click to drop" : (card ? "Left and Right" : "Up and Down") + InHand.Say(" to move.   OK to confirm or Back to cancel."), 23));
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
