using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// A poll at the right of the picture for a moment, with who voted for what. It takes no buttons for itself: a click on an answer votes, and the
/// button of the reactions brings up its answers.
/// </summary>
internal sealed class PollCard
{
    private const double Wide = 460, Pad = 22, Inner = Wide - 2 * Pad - 4, Line = 50, Right = 92, Top = 188;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _all = new();
    private readonly Border _box;
    private readonly TranslateTransform _come = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly Dictionary<int, double> _bars = [];
    private readonly NoteStay _stay = new();
    private string _shown = "";
    private double _high;
    private long _until;

    public bool IsOpen { get; private set; }
    /// <summary>The id of the poll it shows.</summary>
    public string? Of { get; private set; }
    internal Window Window => _overlay;

    public PollCard(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        _box = new LookBorder
        {
            Width = Wide, VerticalAlignment = VerticalAlignment.Top, Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(28), Padding = new Thickness(Pad, 16, Pad, 16),
            RenderTransform = _come, Child = _all,
        };
        _overlay = new OverlayWindow(window, _box);
        _tick.Tick += (_, _) =>
        {
            if (Environment.TickCount64 < _until) return;
            // Never held by a pointer that only lies there, which may be hidden.
            if (_stay.More(_box.IsMouseOver && !Pointer.Hidden, Pointer.Place)) _until = Environment.TickCount64 + NoteStay.MoreMs; else Close();
        };
        InHand.Changed += () => { if (IsOpen) Fill(); };
    }

    public void Show(string poll, int ms)
    {
        if (_window.WindowState == WindowState.Minimized || Find(poll) is null) return;
        if (Of != poll) { _bars.Clear(); _shown = ""; }
        Of = poll;
        _until = Environment.TickCount64 + ms;
        _stay.Begin(Pointer.Place);
        if (!IsOpen) { _shown = ""; _bars.Clear(); Ui.Animate(_come, TranslateTransform.XProperty, 0, 300, 50); }
        IsOpen = true;
        Fill();
        Reposition();
        _tick.Start();
    }

    private Poll? Find(string? id) => _together.Party?.Polls?.Find(p => p.Id == id);

    /// <summary>The votes as they are now.</summary>
    public void Fill()
    {
        if (!IsOpen) return;
        if (Find(Of) is not { } p) { Close(); return; }
        var mine = p.VoteOf(_together.Me);
        var hint = Hint(p, mine is not null);
        var now = $"{p.Ended} {p.Right} {hint} {p.Question} {string.Join('|', p.Votes)} {string.Join('|', p.Votes.Select(v => _together.Who(v.Person)))}";
        if (now == _shown) return;
        _shown = now;
        _all.Children.Clear();
        var asks = Ui.Label(p.Right is not null ? "The answer is in" : p.Ended ? "Poll ended" : p.By == _together.Me ? "Your poll" : $"{_together.Name(p.By)} asks", 18, Theming.Accent, true);
        var question = Ui.Label(p.Question, 25, bold: true, maxWidth: Inner);
        (question.MaxHeight, question.TextTrimming) = (102, TextTrimming.CharacterEllipsis);
        _all.Children.Add(Ui.Stack(asks, question.Margin(0, 1, 0, 10)));
        var most = p.Leading();
        for (var i = 0; i < p.Options.Count; i++) _all.Children.Add(Option(p, i, mine == i, p.Right is { } r ? r == i : p.Ended && most.Contains(i)));
        if (hint.Length > 0) _all.Children.Add(Ui.Label(hint, 17, Theming.Dim, maxWidth: Inner).Margin(2, 8, 0, 0));
        _box.Measure(new Size(Wide, double.PositiveInfinity));
        _high = _box.DesiredSize.Height;
        Reposition();
    }

    private string Hint(Poll p, bool voted)
    {
        if (p.Right is not null) return p.Called.ToList() is { Count: > 0 } who ? $"{_together.Names(who)} called it!" : "Nobody called it.";
        if (p.Ended) return p.Votes.Count == 1 ? "1 vote" : $"{p.Votes.Count} votes";
        if (voted) return "";
        return InHand.With switch
        {
            Hand.Mouse => "Click an answer to vote.",
            Hand.Controller => _window.InGame ? "Vote in the quick menu, under Party." : $"Hold {InHand.Name(Nav.Escape)} to vote.",
            Hand.Remote => InHand.Holds ? "Hold Input to vote." : "Hold Menu to vote.",
            _ => "Hold Esc to vote.",
        };
    }

    private FrameworkElement Option(Poll p, int i, bool mine, bool best)
    {
        var count = p.Count(i);
        var share = p.Votes.Count == 0 ? 0 : (double)count / p.Votes.Count;
        var bar = new LookBorder { Background = best ? Theming.Accent : Theming.PanelHigh, Opacity = best ? 0.42 : 1, HorizontalAlignment = HorizontalAlignment.Left, Width = _bars.GetValueOrDefault(i), CornerRadius = new CornerRadius(14) };
        if (bar.Width != share * Inner) bar.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(share * Inner, TimeSpan.FromMilliseconds(420)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _bars[i] = share * Inner;
        var label = Ui.Label(p.Options[i], 20, bold: mine || best);
        (label.TextWrapping, label.TextTrimming, label.VerticalAlignment) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, VerticalAlignment.Center);
        var number = Ui.Label(count == 0 ? "" : $"{count}", 19, bold: true);
        (number.VerticalAlignment, number.MinWidth, number.TextAlignment) = (VerticalAlignment.Center, 24, TextAlignment.Right);
        var faces = PartyLook.Circle([.. p.Votes.Where(v => v.Option == i).Select(v => _together.Who(v.Person)).OfType<Person>()], 26, 4);
        var words = new DockPanel { Margin = new Thickness(14, 0, 12, 0) };
        DockPanel.SetDock(number, Dock.Right);
        DockPanel.SetDock(faces, Dock.Right);
        words.Children.Add(number);
        words.Children.Add(faces.Margin(8, 0, 4, 0));
        if (mine || p.Right == i)
        {
            var tick = MenuIcons.Draw(MenuIcons.Check, 22, Theming.Accent, 2.8);
            DockPanel.SetDock(tick, Dock.Left);
            words.Children.Add(tick.Margin(0, 0, 9, 0));
        }
        words.Children.Add(label);
        var line = new LookBorder { Height = Line - 6, Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(14), Background = Theming.Panel, BorderThickness = new Thickness(2), BorderBrush = mine ? Theming.Accent : Brushes.Transparent, Child = new Grid { Children = { bar, words } } };
        if (p.Ended) return line;
        line.Cursor = Cursors.Hand;
        line.MouseEnter += (_, _) => line.BorderBrush = Theming.Accent;
        line.MouseLeave += (_, _) => line.BorderBrush = mine ? Theming.Accent : Brushes.Transparent;
        line.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (Find(p.Id) is { Ended: false } now) _together.Vote(now, i); };
        return line;
    }

    /// <summary>Where a menu with its answers comes up instead of it.</summary>
    internal Point Place
    {
        get
        {
            var (s, view) = (_window.UiScale, _window.Frame);
            return new(view.Right - (Right + Wide) * s, view.Top + (Top + _together.Card.Height) * s);
        }
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        var right = Right; // Beside the characters at the edge.
        _overlay.ShowAt(_window.PointAt(view.Right - (Wide + right) * s, (Top + _together.Card.Height) * s), Wide * s, _high * s, s);
        _overlay.Raise();
        _window.Escape.Raise();
    }

    public void Close()
    {
        _tick.Stop();
        if (!IsOpen) return;
        IsOpen = false;
        Ui.Animate(_come, TranslateTransform.XProperty, 40, 200);
        _overlay.Vanish(200);
    }

    internal string Describe() => $"poll open={IsOpen} {(IsOpen && Find(Of) is { } p ? $"{p.Question} {string.Join(", ", p.Options.Select((o, i) => $"{o}={p.Count(i)}"))} hint={Hint(p, p.VoteOf(_together.Me) is not null)}" : "")}";
}
