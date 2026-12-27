using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A page of rows or a grid, with the title in focus shown large above them.</summary>
public abstract class BoardScreen : Screen, IWheeled
{
    protected readonly IShell Shell;
    protected readonly TileBoard Board;
    protected readonly Showcase Showcase;
    protected readonly TextBlock Status = Ui.Label("Loading…", 26, Ui.Dim).Margin(70, 40, 0, 0);

    protected BoardScreen(IShell shell, bool grid, double top, double boardTop, bool underBar, bool words = true, bool letters = true, Size? wall = null)
    {
        Shell = shell;
        Children.Add(Showcase = new Showcase(shell, top, words, underBar, letters, wall is not null));
        Board = new TileBoard(shell.Images, grid, !grid) { Wall = wall, Margin = new Thickness(0, boardTop, 0, 0) };
        Children.Add(Board);
        Children.Add(Status);
        Board.Clicked += shell.FocusContent;
        Board.Moved += Follow;
        // A wall has no names under its posters. What is under the mouse is described beside it.
        if (wall is not null) Board.Pointed += i => { if (i is null || i == Board.Selected) Follow(); else Showcase.Show(i, null); };
        Board.MenuWanted += (item, at) => { if (item.Type is not ("person" or "clip" or "playlist" or "collection")) TitleMenus.Open(shell, item, Board.TranslatePoint(at, ((MainWindow)Window.GetWindow(this)).Root), Changed); };
    }

    /// <summary>Where a silent preview may play, in units of the board.</summary>
    protected virtual Rect PreviewArea => Board.FocusArea;
    protected virtual Rect? PreviewPlace() => TitleMenus.InWindow(Board, PreviewArea);
    /// <summary>The title that has the focus, or that the page is about.</summary>
    internal virtual PlexItem? Choice => Board.Active ? Board.Selected : null;
    /// <summary>Something about a title on this page was changed.</summary>
    protected virtual void Changed() => OnShown();

#if DEBUG
    internal string Where => $"at={Board.Row},{Board.Column} active={Board.Active} {Board.Selected?.Title}";
#endif

    /// <summary>Home and End: to the first or last title of the row.</summary>
    internal virtual void ToEnd(bool last)
    {
        if (Board.Active) Board.ToEnd(last);
    }

    /// <summary>What comes into place when the page opens. The artwork is not part of it, for the page before may have shown the same.</summary>
    protected virtual IEnumerable<UIElement> Moving => [Board];

    /// <summary>How far from its place a part is at rest.</summary>
    protected virtual double Rest(UIElement part) => 0;

    /// <summary>The page opens, or comes back when the one over it has closed.</summary>
    internal void Arrive(bool back)
    {
        var i = 0;
        foreach (var part in Moving)
        {
            var move = new TranslateTransform();
            part.RenderTransform = move;
            var delay = back ? 0 : 35 * i++;
            var rest = Rest(part);
            Ui.Move(move, TranslateTransform.YProperty, rest, back ? 260 : 420, delay, rest + (back ? -18 : 44));
            Ui.Move(part, OpacityProperty, 1, back ? 200 : 300, delay, 0);
        }
    }

    /// <summary>Takes the place of the page of another tab, whose artwork stays behind it until its own is there.</summary>
    internal void Follows(BoardScreen before) => Showcase.TakeOver(before.Showcase);

    /// <summary>Comes in from the side its tab is on.</summary>
    internal void Enter(int way)
    {
        foreach (var part in Moving.Append(Showcase.Words))
        {
            var move = new TranslateTransform(0, Rest(part));
            part.RenderTransform = move;
            Ui.Move(move, TranslateTransform.XProperty, 0, 260, from: way * 60);
            Ui.Move(part, OpacityProperty, 1, 200, from: 0);
        }
    }

    /// <summary>Shows the title in focus. Previews only while the rows have the focus.</summary>
    protected virtual void Follow() => Showcase.Show(Board.Selected, Board.Active ? PreviewPlace : null, PreviewBar);
    /// <summary>Only when the preview lies over the title itself, and not in a place of its own.</summary>
    protected Rect? PreviewBar() => PreviewPlace() == TitleMenus.InWindow(Board, Board.FocusArea) ? TitleMenus.InWindow(Board, Board.FocusBar) : null;

    public override (Rect Area, ImageSource? Image)? Picture => TitleMenus.InWindow(Board, Board.FocusArea) is { } r ? (r, Board.FocusImage) : null;

    /// <summary>Where a film that is closed goes, and what this page shows there, drawn as large as asked for.</summary>
    internal virtual (Rect Area, Func<int, int, ImageSource?> Print)? Landing => Picture is { } p ? (p.Area, Board.FocusPrint) : null;

    /// <summary>A film was closed at this place. The page says so before it comes back, so that nothing on it changes once it is there.</summary>
    internal virtual void Left(PlexItem film, long at) { }

    public override void SetActive(bool active)
    {
        if (Board.Active == active) return;
        Board.Active = active;
        Follow();
    }

    void IWheeled.Wheel(Nav way) => Wheel(way);
    /// <summary>The wheel goes through the rows, also with the pointer over the artwork, and with Shift along the row in focus.</summary>
    private protected virtual void Wheel(Nav way)
    {
        if (way is Nav.Left or Nav.Right) OnNav(way);
        else if (way == Nav.Down || (Board.Active && Board.Row > 0)) Board.Wheel(way == Nav.Down ? 1 : -1);
        else if (Board.Active) WheelOut();
    }
    /// <summary>It was turned up at the first row.</summary>
    private protected virtual void WheelOut() { }

    public override bool OnNav(Nav key)
    {
        if (key != Nav.Menu || !Board.Active || Board.Selected is not { } item) return Board.OnNav(key);
        if (item.Type is "person" or "clip" or "playlist" or "collection") { Details.Open(Shell, item); return true; } // Nothing to choose from there.
        TitleMenus.Open(Shell, item, null, Changed);
        return true;
    }
}

public sealed class HomeScreen : BoardScreen
{
    private HashSet<PlexItem> _resume = [];
    private List<PlexHub> _hubs = [];
    private readonly Waiting _waiting = new(new Size(210, 315)) { Margin = new Thickness(0, Showcase.WordsHeight + 82, 0, 0) };
    private bool _failed;

    public HomeScreen(IShell shell) : base(shell, false, 6, Showcase.WordsHeight + 10, true)
    {
        Children.Add(_waiting);
        Status.Text = "";
        Board.Activated += item =>
        {
            if (_resume.Contains(item) && item.IsPlayable) shell.Play(item);
            else Details.Open(shell, item);
        };
    }

    public override async void OnShown()
    {
        if (Board.IsEmpty && !_failed) _waiting.Start();
        else Follow();
        try
        {
            var hubs = await Shell.Server.GetHomeAsync();
            var first = Board.IsEmpty;
            _waiting.Stop();
            // Continue Watching changes its order. The focus stays on the same title.
            var column = _hubs.ElementAtOrDefault(Board.Row) is { IsResume: true } && hubs.ElementAtOrDefault(Board.Row) is { IsResume: true } now && Board.Selected is { } on
                && now.Metadata!.FindIndex(i => i.RatingKey == on.RatingKey) is >= 0 and var same ? same : Board.Column;
            _hubs = hubs;
            Fill(Board.Row, column);
            if (first) Board.Rise();
            Shell.LookAhead(hubs.SelectMany(h => h.Metadata!.Take(6)).DistinctBy(i => i.RatingKey)); // What is in sight first.
            _failed = false;
            Status.Text = hubs.Count == 0 ? "Nothing here yet. Choose a library above." : "";
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _failed = true;
            _waiting.Stop();
            Status.Text = Board.IsEmpty ? InHand.Say("Can't reach the server. Press OK to try again.", clicks: false) : "";
        }
    }

    private void Fill(int row, int column)
    {
        _resume = _hubs.Where(h => h.IsResume).SelectMany(h => h.Metadata!).ToHashSet();
        Board.SetRows(_hubs.Select(h => new BoardRow(h.Title, h.IsResume ? TileShape.Wide : TileShape.Poster, h.Metadata!.Count, i => h.Metadata[i]) { Going = h.IsResume }).ToList(), row, column);
    }

    internal override void Left(PlexItem film, long at)
    {
        if (_hubs.ElementAtOrDefault(Board.Row) is not { IsResume: true } hub || Resuming.After(hub.Metadata!, film, at) is not { } list) return;
        hub.Metadata = list;
        Fill(Board.Row, 0);
    }

    /// <summary>There is no alphabet to jump through here, so letters start a search.</summary>
    public override void OnLetter(char c) => ((MainWindow)Shell).TypeToSearch(char.ToLowerInvariant(c).ToString());

    public override bool OnNav(Nav key)
    {
        if (key == Nav.Select && _failed && Board.IsEmpty)
        {
            (Status.Text, _failed) = ("", false);
            OnShown();
            return true;
        }
        return base.OnNav(key);
    }
}

/// <summary>Where pictures will be, while the server has not answered yet. Not shown for an answer that comes at once.</summary>
public sealed class Waiting : FrameworkElement
{
    private readonly Size _tile;
    private readonly double _below;
    private int _turn;

    /// <param name="below">Room under each picture.</param>
    public Waiting(Size tile, double below = 100)
    {
        (_tile, _below) = (tile, below);
        (IsHitTestVisible, Visibility) = (false, Visibility.Collapsed);
    }

    public async void Start()
    {
        var turn = ++_turn;
        await Task.Delay(350);
        if (turn != _turn) return;
        Visibility = Visibility.Visible;
        BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.25, 0.8, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
    }

    public void Stop()
    {
        _turn++;
        Visibility = Visibility.Collapsed;
        BeginAnimation(OpacityProperty, null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (var y = 0.0; y < ActualHeight; y += _tile.Height + _below)
            for (var x = 70.0; x < ActualWidth - 70; x += _tile.Width + 26)
                dc.DrawRoundedRectangle(Ui.Panel, null, new Rect(new Point(x, y), _tile), 10, 10);
    }
}
