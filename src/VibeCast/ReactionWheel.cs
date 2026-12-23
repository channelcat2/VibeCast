using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Four emojis around a middle, one for each way to press. A press sends it at once, and the middle brings four others.</summary>
public sealed class ReactionWheel
{
    private const double Size = 330, High = 384, One = 92;
    private const int StayMs = 5000, AfterMs = 250;

    private readonly MainWindow _window;
    private readonly Action<string> _send;
    private readonly OverlayWindow _overlay;
    private readonly Canvas _ring = new() { Width = Size, Height = Size };
    private readonly TextBlock _hint = Ui.Label("", 19, Ui.Text);
    private readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(StayMs) };
    private readonly ScaleTransform[] _pops = new ScaleTransform[4];
    private int _page;
    private long _closed = -AfterMs;

    public bool IsOpen { get; private set; }
    /// <summary>Buttons are meant for this, or were a moment ago, so a game leaves them alone. Asked from its own thread.</summary>
    internal bool Takes => Volatile.Read(ref _takes) || Environment.TickCount64 - Volatile.Read(ref _closed) < AfterMs;
    private bool _takes;
    internal Window Window => _overlay;

    internal ReactionWheel(MainWindow window, Action<string> send)
    {
        (_window, _send) = (window, send);
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _overlay = new OverlayWindow(window, Ui.Stack(_ring, new Border { Child = _hint, Background = Ui.Background, CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 5, 16, 7), Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.92 }));
        _leave.Tick += (_, _) => Close();
    }

    internal void Open()
    {
        if (IsOpen) { Close(); return; }
        IsOpen = true;
        Volatile.Write(ref _takes, true);
        _page = 0;
        Fill();
        Reposition();
        _leave.Start();
    }

    private void Fill()
    {
        _ring.Children.Clear();
        _ring.Children.Add(new System.Windows.Shapes.Ellipse { Width = Size, Height = Size, Fill = Ui.Background, Stroke = Ui.PanelHigh, StrokeThickness = 2, Opacity = 0.92 });
        const double mid = (Size - One) / 2, edge = 20;
        (double X, double Y)[] at = [(mid, edge), (Size - One - edge, mid), (mid, Size - One - edge), (edge, mid)];
        for (var i = 0; i < 4; i++)
        {
            var e = Emoji.Draw(Reaction.All[_page * 4 + i], One - 14).Margin(7, 7, 7, 7);
            (e.RenderTransformOrigin, e.RenderTransform) = (new Point(0.5, 0.5), _pops[i] = new ScaleTransform(1, 1));
            // The whole quarter of the ring answers to the mouse, not only what is painted.
            var n = i;
            var spot = new Border { Child = e, Background = Brushes.Transparent, CornerRadius = new CornerRadius(One / 2), Cursor = System.Windows.Input.Cursors.Hand };
            spot.MouseEnter += (_, _) => spot.Background = Ui.PanelHigh;
            spot.MouseLeave += (_, _) => spot.Background = Brushes.Transparent;
            spot.MouseLeftButtonUp += (_, a) => { a.Handled = true; Stay(); Pick(n); };
            Canvas.SetLeft(spot, at[i].X);
            Canvas.SetTop(spot, at[i].Y);
            _ring.Children.Add(spot);
            Pop(i, 0.5, 260);
        }
        var more = Ui.Label("More", 20, Ui.Dim, true);
        more.TextAlignment = TextAlignment.Center;
        var turn = new Border { Child = more, Background = Brushes.Transparent, Padding = new Thickness(0, 26, 0, 26), Cursor = System.Windows.Input.Cursors.Hand };
        more.Width = 110;
        turn.MouseLeftButtonUp += (_, a) => { a.Handled = true; Stay(); More(); };
        Canvas.SetLeft(turn, Size / 2 - 55);
        Canvas.SetTop(turn, Size / 2 - 41);
        _ring.Children.Add(turn);
        _hint.Text = InHand.With switch { Hand.Controller => $"{ButtonNames.Of(Hand.Controller, InHand.Pad, false, PadButton.View) ?? "View"}: open Party", Hand.Keyboard => "F3: open Party", _ => InHand.Say("Press Back to close this.") };
    }

    private void Pop(int i, double from, int ms)
    {
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            _pops[i].BeginAnimation(p, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Takes every press while it is open, so that nothing under it pauses or moves.</summary>
    internal void OnNav(Nav key)
    {
        Stay();
        switch (key)
        {
            case Nav.Up: Pick(0); break;
            case Nav.Right: Pick(1); break;
            case Nav.Down: Pick(2); break;
            case Nav.Left: Pick(3); break;
            case Nav.Select: More(); break;
            case Nav.Back or Nav.Menu or Nav.Escape: Close(); break;
        }
    }

    private void Stay() { _leave.Stop(); _leave.Start(); }
    private void More() { _page = 1 - _page; Fill(); }
    private void Pick(int i) { Pop(i, 1.35, 300); _send(Reaction.All[_page * 4 + i]); }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - (Size + 60 + _window.Together.Corner.Takes) * s, view.Bottom - (High + 60) * s), Size * s, High * s, s);
        _overlay.Raise();
    }

    public event Action? Closed;
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Volatile.Write(ref _closed, Environment.TickCount64);
        Volatile.Write(ref _takes, false);
        _leave.Stop();
        _overlay.Hide();
        Closed?.Invoke();
    }
}
