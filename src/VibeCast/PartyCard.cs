using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Says at the top of the screen that the party gets something else to see, to the host who did it and to everybody it comes to. It stays until it
/// has loaded for all, or for as long as somebody would want to wait.
/// </summary>
internal sealed class PartyCard
{
    private const double Wide = 900, High = 190, ThumbWide = 240, ThumbHigh = 135;
    private const int LeastMs = 4500, MostMs = 15_000, RunsMs = 2500, ForcedMs = MostMs + 3000;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly LookBorder _picture = new() { Width = ThumbWide, Height = ThumbHigh, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _what = Ui.Label("", 21, Theming.Accent, true), _title = Ui.Label("", 32, bold: true), _sum = Ui.Label("", 19, Theming.Dim);
    private readonly StackPanel _faces = new() { Orientation = Orientation.Horizontal };
    private readonly DispatcherTimer _tick = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(300) };
    /// <summary>Takes the window away when nothing else does, whatever became of the rest.</summary>
    private readonly Timer _last;
    private nint _handle;
    private long _runs;
    private CancellationTokenSource _gone = new();
    private string _shown = "";
    private bool _opening;
    private readonly System.Windows.Media.TranslateTransform _come = new();
    private long _since;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    public PartyCard(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        foreach (var t in new[] { _what, _title, _sum }) (t.TextWrapping, t.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        _sum.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_faces, Dock.Left);
        var words = Ui.Stack(_what, _title.Margin(0, 1, 0, 8), new DockPanel { Children = { _faces, _sum.Margin(14, 0, 0, 0) } });
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(26, 0, 8, 0));
        DockPanel.SetDock(_picture, Dock.Left);
        var all = new LookBorder
        {
            Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(28), Padding = new Thickness(24, 14, 24, 14), Cursor = Cursors.Hand, RenderTransform = _come,
            Child = new DockPanel { Children = { _picture, words } },
        };
        all.MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); if (_together.MayGo) _together.Go(); else _together.OpenPanel(); };
        all.MouseEnter += (_, _) => all.BorderBrush = Theming.Accent;
        all.MouseLeave += (_, _) => all.BorderBrush = Theming.Frame;
        _overlay = new OverlayWindow(window, all);
        _tick.Tick += (_, _) => Look();
        _last = new(_ => { if (_handle != 0) Rescue.Hide(_handle); });
        together.Heres += () => { if (IsOpen) Faces(); };
    }

    /// <summary>It is on for everybody now.</summary>
    public void Changed(string what, PartyItem item)
    {
        _opening = false;
        Picture(PartyLook.Thumb(_window, item, ThumbWide, ThumbHigh, 14, Fresh()));
        Show(what, item.Title);
    }

    /// <summary>The host has opened something, which comes here in a moment.</summary>
    public void Opening(Person host, string what, string title)
    {
        if (IsOpen && _opening && _title.Text == title) return;
        _opening = true;
        Fresh();
        Picture(VibeCast.Faces.Of(host, 120));
        Show(what, title);
    }

    private CancellationToken Fresh() { _gone.Cancel(); return (_gone = new()).Token; }
    private void Picture(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; _picture.Child = e; }

    private void Show(string what, string title)
    {
        if (_window.WindowState == WindowState.Minimized) return;
        (_what.Text, _title.Text, _since, _shown) = (what, title, Environment.TickCount64, "");
        if (!IsOpen) Ui.Animate(_come, System.Windows.Media.TranslateTransform.YProperty, 0, 320, -36);
        IsOpen = true;
        _runs = 0;
        Faces();
        Reposition();
        _handle = new System.Windows.Interop.WindowInteropHelper(_overlay).Handle;
        _last.Change(ForcedMs, Timeout.Infinite);
        _tick.Start();
        _window.PartyLog($"the card opened, {(_opening ? "the host is choosing" : _together.IsHost ? "as the host" : "as a guest")}");
    }

    /// <summary>Everybody with how far they are.</summary>
    private void Faces()
    {
        var all = _together.Crowd();
        var now = string.Join('|', all.Select(p => $"{p.Id} {_together.StateOf(p.Id)}"));
        _sum.Text = _opening ? "It opens for everyone in a moment." : _together.Summary();
        if (now == _shown) return;
        _shown = now;
        _faces.Children.Clear();
        foreach (var p in all.Take(6)) _faces.Children.Add(PartyLook.Member(p, 42, _together.StateOf(p.Id)).Margin(0, 0, 6, 0));
    }

    private void Look()
    {
        var on = Environment.TickCount64 - _since;
        if (_opening) { if (on > 1500 && !_together.HostOpens) Close("the host chose nothing"); else if (on > 2 * MostMs) Close("the host takes too long"); return; }
        // It lies over the film. Once that runs here, whoever still loads is seen at their character.
        _runs = !_together.RunsHere ? 0 : _runs == 0 ? Environment.TickCount64 : _runs;
        if (on > MostMs) Close("its time is over");
        else if (on > LeastMs && _together.Crowd().All(p => PartyIs.Settled(_together.StateOf(p.Id)))) Close("everybody is ready");
        else if (on > LeastMs && _runs != 0 && Environment.TickCount64 - _runs > RunsMs) Close("it runs here");
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Left + (view.Width - Wide * s) / 2, 36 * s), Wide * s, High * s, s);
        _overlay.Raise();
        _window.Escape.Raise();
        _together.Note.Reposition(); // Under this.
    }

    /// <summary>How far down a note has to go for it.</summary>
    internal double Height => IsOpen ? High + 12 : 0;

    public void Close() => Close("something else came");
    private void Close(string why)
    {
        if (!IsOpen) return;
        IsOpen = false;
        _tick.Stop();
        _last.Change(1000, Timeout.Infinite);
        _window.PartyLog("the card closed, " + why);
        _gone.Cancel();
        Ui.Animate(_come, System.Windows.Media.TranslateTransform.YProperty, -24, 240);
        _overlay.Vanish(240);
        _together.Note.Reposition();
        _together.Welcome();
    }

    internal string Describe() => $"card open={IsOpen} {(IsOpen ? $"{_what.Text} / {_title.Text} / {_sum.Text}" : "")}";
}

/// <summary>The one button for the mouse, at the right edge of a film, an app or a game while the mouse moves. It opens the quick menu.</summary>
internal sealed class PartyTab
{
    private const double Round = 76, Wide = Round + 36;
    private const int StayMs = 4000;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly Border _box, _news;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private string? _sign;
    private (int X, int Y) _mouse;
    private long _moved = -StayMs;

    internal Window Window => _overlay;
    public bool IsOpen { get; private set; }
    /// <summary>When the mouse moved last over VibeCast.</summary>
    internal long Moved => _moved;

    public PartyTab(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        var lines = MenuIcons.Draw("M4 6.5H20M4 12H20M4 17.5H20", 34, Ui.Text, 2.2);
        (lines.HorizontalAlignment, lines.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _news = new LookBorder { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Theming.Accent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -6, 0), Visibility = Visibility.Collapsed };
        _box = new LookBorder { Width = Round, Height = Round, CornerRadius = new CornerRadius(Round / 2), Background = QuickBar.Glass, BorderBrush = QuickBar.Edge, BorderThickness = new Thickness(2), Cursor = Cursors.Hand, Child = new Grid { Children = { lines, _news } } };
        (_box.HorizontalAlignment, _box.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        System.Windows.Automation.AutomationProperties.SetName(_box, "Menu");
        _box.MouseEnter += (_, _) => _box.BorderBrush = Theming.Accent;
        _box.MouseLeave += (_, _) => _box.BorderBrush = QuickBar.Edge;
        _box.MouseLeftButtonUp += (_, e) => { e.Handled = true; Hide(); _window.OpenQuickMenu(); };
        _overlay = new OverlayWindow(window, new Grid { Children = { _box } });
        _tick.Tick += (_, _) => Look();
        _tick.Start();
    }

    private void Look()
    {
        var now = Environment.TickCount64;
        // A browser and a game get the mouse themselves, so where it is has to be asked.
        if (Pointer.Place is var at && at != _mouse) { if (_window.HasPointer(at)) { _moved = now; Pointer.Moved(); } _mouse = at; } // A page that still loads doesn't say it either.
        if (_together.CanReact) _together.Touchable(now - _moved < StayMs && InHand.With == Hand.Mouse);
        if (now - _moved > StayMs || InHand.With != Hand.Mouse || !_window.WantsTab) { Hide(); return; }
        if (_sign != _together.NewsIcon)
        {
            _sign = _together.NewsIcon;
            _news.Visibility = _sign is null ? Visibility.Collapsed : Visibility.Visible;
            if (_sign is not null) { var icon = MenuIcons.Draw(_sign, 17, Theming.OnAccent, 2.8); (icon.HorizontalAlignment, icon.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); _news.Child = icon; }
        }
        if (IsOpen) return;
        IsOpen = true;
        Reposition();
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - Wide * s, view.Top + (view.Height / 2 - 90 * s) - Wide * s / 2), Wide * s, Wide * s, s);
        _overlay.Raise();
    }

    public void Hide()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Vanish(200);
    }

    public void Close() { _tick.Stop(); Hide(); }

    internal string Describe() => $"tab open={IsOpen}";
}
