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
    private readonly Border _picture = new() { Width = ThumbWide, Height = ThumbHigh, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _what = Ui.Label("", 21, Ui.Accent, true), _title = Ui.Label("", 32, bold: true), _sum = Ui.Label("", 19, Ui.Dim);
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
        var all = new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(28), Padding = new Thickness(24, 14, 24, 14), Cursor = Cursors.Hand, RenderTransform = _come,
            Child = new DockPanel { Children = { _picture, words } },
        };
        all.MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); if (_together.MayGo) _together.Go(); else _together.OpenPanel(); };
        all.MouseEnter += (_, _) => all.BorderBrush = Ui.Accent;
        all.MouseLeave += (_, _) => all.BorderBrush = Ui.PanelHigh;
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
        _overlay.ShowAt(_window.PointAt(view.Left + (view.Width - (Wide + _together.Panel.Width) * s) / 2, 36 * s), Wide * s, High * s, s);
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

/// <summary>The people of the party at the right edge while somebody uses the mouse or a button, where no page has a button for it. A click opens the panel.</summary>
internal sealed class PartyTab
{
    private const double Face = 42, Wide = Face + 6 + 22;
    private const int StayMs = 4000, Most = 4;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _all = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Border _react;
    private string _shown = "";
    private double _high;
    private (int X, int Y) _mouse;
    private long _moved = -StayMs;

    internal Window Window => _overlay;
    public bool IsOpen { get; private set; }
    /// <summary>When the mouse moved last over VibeCast.</summary>
    internal long Moved => _moved;

    public PartyTab(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        var box = new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2, 2, 0, 2), CornerRadius = new CornerRadius(20, 0, 0, 20), Padding = new Thickness(9, 12, 9, 12), Cursor = Cursors.Hand, Child = _all,
        };
        var smile = Emoji.Draw(Reaction.All[1], 34);
        var react = new Border { Child = smile, Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(7), CornerRadius = new CornerRadius(24), Margin = new Thickness(-3, 0, -3, 6), HorizontalAlignment = HorizontalAlignment.Center };
        react.MouseEnter += (_, _) => react.Background = Ui.PanelHigh;
        react.MouseLeave += (_, _) => react.Background = System.Windows.Media.Brushes.Transparent;
        react.MouseLeftButtonUp += (_, e) => { e.Handled = true; Hide(); _together.OpenQuick(true); };
        _react = react;
        box.MouseEnter += (_, _) => box.BorderBrush = Ui.Accent;
        box.MouseLeave += (_, _) => box.BorderBrush = Ui.PanelHigh;
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; _together.OpenPanel(); };
        _overlay = new OverlayWindow(window, box);
        _tick.Tick += (_, _) => Look();
        InHand.Changed += () => _shown = "";
    }

    /// <summary>There is a party, or none any more.</summary>
    public bool On { set { if (_tick.IsEnabled == value) return; _tick.IsEnabled = value; if (!value) Hide(); } }

    private void Look()
    {
        var now = Environment.TickCount64;
        // A browser and a game get the mouse themselves, so where it is has to be asked.
        if (Pointer.Place is var at && at != _mouse) { if (_window.HasPointer(at)) { _moved = now; Pointer.Moved(); } _mouse = at; } // A page that still loads doesn't say it either.
        _together.Touchable(now - _moved < StayMs && InHand.With == Hand.Mouse);
        if (now - Math.Max(_moved, _window.LastInput) > StayMs || !_window.WantsPartyTab) { Hide(); return; }
        Fill();
        if (IsOpen) return;
        IsOpen = true;
        Reposition();
    }

    private void Fill()
    {
        var (crowd, unread) = (_together.Crowd(), _together.Unread);
        var now = $"{unread} {InHand.With} {_window.InGame} {string.Join('|', crowd.Select(p => $"{p} {_together.StateOf(p.Id)}"))}";
        if (now == _shown) return;
        _shown = now;
        _all.Children.Clear();
        if (InHand.With == Hand.Mouse) _all.Children.Add(_react);
        foreach (var p in crowd.Take(crowd.Count > Most ? Most - 1 : Most)) _all.Children.Add(One(p));
        void Word(string text, System.Windows.Media.Brush ink) { var t = Ui.Label(text, 17, ink, true); (t.HorizontalAlignment, t.TextWrapping) = (HorizontalAlignment.Center, TextWrapping.NoWrap); _all.Children.Add(t); }
        if (crowd.Count > Most) Word($"+{crowd.Count - Most + 1}", Ui.Dim);
        if (unread > 0) Word($"{unread} new", Ui.Accent);
        var key = InHand.With == Hand.Controller && !_window.InGame ? PadGlyph.Draw(InHand.Pad, 34, PadButton.View) : InHand.With == Hand.Keyboard ? Ui.Label("F3", 17, Ui.Dim, true) : null;
        if (key is not null) { (key.HorizontalAlignment, key.Margin) = (HorizontalAlignment.Center, new Thickness(0, 4, 0, 0)); _all.Children.Add(key); }
        _all.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _high = _all.DesiredSize.Height + 28;
        if (IsOpen) Reposition();
    }

    /// <summary>A click on somebody opens the panel at that person, and on oneself the emojis.</summary>
    private FrameworkElement One(Person p)
    {
        var one = new Border { Child = PartyLook.Member(p, Face, _together.StateOf(p.Id), muted: _together.Muted(p.Id)), Background = System.Windows.Media.Brushes.Transparent, Margin = new Thickness(0, 0, 0, 6) };
        one.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (p.Id == _together.Me) Hide(); _together.OpenPerson(p.Id, true); };
        return one;
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - Wide * s, view.Top + (view.Height - _high * s) / 2 - 90 * s), Wide * s, _high * s, s);
        _overlay.Raise();
    }

    public void Hide()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Vanish(200);
    }

    internal string Describe() => $"tab open={IsOpen}";
}
