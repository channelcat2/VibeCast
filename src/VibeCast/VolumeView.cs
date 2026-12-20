using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>The receiver's volume, at the top of the screen for a moment whenever it changes. Lies over films and websites too.</summary>
public sealed class VolumeView
{
    private const double Wide = 620, High = 112, Bar = 300, Quietest = -80, Loudest = 11;
    private const string Speaker = "M4 9.5V14.5H8L13 19V5L8 9.5Z", Waves = "M16.5 9A4.2 4.2 0 0 1 16.5 15M19 6.5A8 8 0 0 1 19 17.5", Cross = "M16.5 9.5L21 14.5M21 9.5L16.5 14.5";

    private readonly MainWindow _window;
    private readonly Receivers _receivers;
    private readonly OverlayWindow _overlay;
    private readonly TextBlock _name = Ui.Label("", 19, Ui.Dim), _value = Ui.Label("", 30, bold: true);
    private readonly Grid _track;
    private readonly ScaleTransform _level = new(0, 1);
    private readonly System.Windows.Shapes.Path _waves = MenuIcons.Draw(Waves, 40, Ui.Text), _cross = MenuIcons.Draw(Cross, 40, Ui.Danger);
    private readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(1900) };

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    public VolumeView(MainWindow window, Receivers receivers)
    {
        (_window, _receivers) = (window, receivers);
        var fill = new Border { Height = 8, Width = Bar, Background = Ui.Accent, RenderTransform = _level };
        _track = new Grid { Width = Bar, Height = 8, HorizontalAlignment = HorizontalAlignment.Left, Clip = new RectangleGeometry(new Rect(0, 0, Bar, 8), 4, 4), Children = { new Border { Background = Ui.PanelHigh }, fill } };
        var icon = new Grid { Width = 40, Height = 40, VerticalAlignment = VerticalAlignment.Center, Children = { MenuIcons.Draw(Speaker, 40, Ui.Text), _waves, _cross } };
        _value.TextWrapping = _name.TextWrapping = TextWrapping.NoWrap;
        _value.VerticalAlignment = VerticalAlignment.Center;
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        var middle = Ui.Stack(_name, _track.Margin(0, 10, 0, 0));
        middle.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(middle, Dock.Left);
        _overlay = new OverlayWindow(window, new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(High / 2), Padding = new Thickness(24, 10, 34, 14), Width = Wide, Height = High,
            Child = new DockPanel { Children = { icon.Margin(8, 0, 22, 0), middle, _value } },
        });
        _leave.Tick += (_, _) => Close();
        receivers.Show += Show;
        receivers.Changed += () => { if (IsOpen) Paint(); };
    }

    private void Show()
    {
        if (_window.WindowState == WindowState.Minimized || _receivers.Current is null) return;
        Paint();
        IsOpen = true;
        Reposition();
        _leave.Stop();
        _leave.Start();
    }

    private void Paint()
    {
        if (_receivers.Current is not { } r) { Close(); return; }
        var v = _receivers.Volume;
        var works = _receivers.Answers && v.On != false;
        _name.Text = works && v.AtLimit ? "Highest volume" : works && v.Muted && v.Db is { } was ? $"{r.Title}, {Receivers.Words(was)}" : r.Title;
        _value.Text = _receivers.Status;
        _value.FontSize = works ? 30 : 22;
        _value.Foreground = works && !v.Muted ? Ui.Text : Ui.Dim;
        _waves.Visibility = v.Muted || !works ? Visibility.Collapsed : Visibility.Visible;
        _cross.Visibility = v.Muted && works ? Visibility.Visible : Visibility.Collapsed;
        _track.Opacity = !works || v.Muted ? 0.45 : 1;
        Ui.Animate(_level, ScaleTransform.ScaleXProperty, works && v.Db is { } db ? Math.Clamp((db - Quietest) / (Loudest - Quietest), 0, 1) : 0, 110);
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.ViewSize);
        var (w, h) = (Wide * s, High * s);
        _overlay.ShowAt(_window.PointAt((view.Width - w) / 2, 44 * s), w, h, s);
        _overlay.Raise();
    }

    public void Close()
    {
        _leave.Stop();
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Hide();
    }

    internal string Describe() => $"volume open={IsOpen} says={_name.Text} / {_value.Text}";
}
