using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>
/// A small strip at the top of the film or game, which goes on: Up and Down try each filter, Left and Right its presets. OK keeps the one on
/// the screen, Back brings back the one from before.
/// </summary>
public sealed class FilterTry
{
    private const double Wide = 1040, High = 138, Faint = 0.35;
    private const int RestAfterMs = 5000;

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Border _panel;
    private readonly TextBlock _name = Ui.Label("", 29, bold: true), _which = Ui.Label("", 19, Theming.Dim), _preset = Ui.Label("", 29, bold: true), _whichPreset = Ui.Label("", 19, Theming.Dim), _hint = Ui.Label("", 19, Theming.Dim);
    private readonly StackPanel _presets;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private FilterSteps? _steps;
    private Func<bool> _there = () => false;
    private Func<VideoFilter?, string?>? _problem;
    private Action? _closed;
    private long _touched;
    private bool _faint;

    public bool IsOpen => _steps is not null;
    internal Window Window => _overlay;

    public FilterTry(MainWindow window)
    {
        _window = window;
        foreach (var t in new[] { _name, _which, _preset, _whichPreset, _hint }) (t.TextWrapping, t.VerticalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center);
        var filters = Line(Arrow("M5.5 15L12 8.5 18.5 15", Nav.Up), Arrow("M5.5 9L12 15.5 18.5 9", Nav.Down), _name.Margin(12, 0, 14, 0), _which);
        _presets = Line(Arrow("M14.5 5.5L8 12 14.5 18.5", Nav.Left), _preset.Margin(8, 0, 8, 0), Arrow("M9.5 5.5L16 12 9.5 18.5", Nav.Right), _whichPreset.Margin(10, 0, 0, 0));
        _presets.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(_presets, Dock.Right);
        _hint.HorizontalAlignment = HorizontalAlignment.Left;
        _panel = new LookBorder
        {
            Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(28), Padding = new Thickness(26, 14, 34, 14), Width = Wide, Height = High,
            Child = Ui.Stack(new DockPanel { Height = 58, LastChildFill = false, Children = { _presets, filters } }, _hint.Margin(8, 6, 0, 0)),
        };
        _overlay = new OverlayWindow(window, _panel);
        _panel.MouseMove += (_, _) => Wake();
        _tick.Tick += (_, _) => Look();
        InHand.Changed += Paint;

        static StackPanel Line(params UIElement[] all)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var e in all) line.Children.Add(e);
            return line;
        }
        Border Arrow(string shape, Nav key)
        {
            var b = new LookBorder { Padding = new Thickness(5), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = MenuIcons.Draw(shape, 30, Theming.Accent, 2.6) };
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; OnNav(key); };
            return b;
        }
    }

    /// <param name="there">Whether what it lies over is still on the screen. It closes by itself when not.</param>
    /// <param name="problem">Why a filter doesn't work, or null.</param>
    /// <param name="closed">Runs once it is closed, in whichever way.</param>
    public void Open(FilterSteps steps, Func<bool> there, Action? closed, Func<VideoFilter?, string?>? problem = null)
    {
        Close();
        (_steps, _there, _closed, _problem) = (steps, there, closed, problem);
        Paint();
        Wake();
        Reposition();
        _tick.Start();
    }

    private void Look()
    {
        if (!_there()) { Close(); return; }
        Paint(); // A filter can fail a moment later, on the thread that draws.
        if (!_faint && Environment.TickCount64 - _touched > RestAfterMs) { _faint = true; Ui.Animate(_panel, UIElement.OpacityProperty, Faint, 500); }
    }

    private void Wake()
    {
        _touched = Environment.TickCount64;
        if (!_faint) return;
        _faint = false;
        Ui.Animate(_panel, UIElement.OpacityProperty, 1, 120);
    }

    private void Paint()
    {
        if (_steps is not { } s) return;
        _name.Text = s.Name;
        _which.Text = $"{s.At + 1} of {s.Count}";
        _presets.Visibility = s.PresetCount > 0 ? Visibility.Visible : Visibility.Hidden;
        _preset.Text = s.PresetName;
        _whichPreset.Text = $"{s.PresetAt + 1} of {s.PresetCount}";
        _hint.Text = _problem?.Invoke(s.Now) ?? InHand.Say("Up and Down: filter      Left and Right: preset      OK: apply      Back: cancel");
    }

    /// <summary>True when it was meant for this.</summary>
    public bool OnNav(Nav key)
    {
        if (_steps is not { } s) return false;
        if (!_there()) { Close(); return false; }
        Wake();
        switch (key)
        {
            case Nav.Up or Nav.Down: s.Filter(key == Nav.Up ? -1 : 1); Sounds.Play(Cue.Move); break;
            case Nav.Left or Nav.Right: if (s.PresetCount > 1) { s.Preset(key == Nav.Left ? -1 : 1); Sounds.Play(Cue.Move); } break;
            case Nav.Back: s.Undo(); Close(); break;
            case Nav.Select or Nav.Menu or Nav.Escape: Close(); break;
            default: return false;
        }
        Paint();
        return true;
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, f) = (_window.UiScale, _window.Frame);
        var (w, h) = (Math.Min(Wide * s, f.Width), High * s);
        _overlay.ShowAt(_window.PointAt(f.X + (f.Width - w) / 2, 36 * s), w, h, s);
        _overlay.Raise();
    }

    public void Close()
    {
        if (!IsOpen) return;
        _tick.Stop();
        var closed = _closed;
        (_steps, _closed, _problem) = (null, null, null);
        _overlay.Hide();
        closed?.Invoke();
    }

    internal string Describe() => $"trying={IsOpen} {_name.Text} ({_which.Text}), {(_presets.IsVisible ? _preset.Text : "no preset")} ({_whichPreset.Text}), faint={_faint}, {_hint.Text}";
}
