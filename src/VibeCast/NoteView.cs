using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A few words at the top right for a moment, such as that somebody wrote. Lies over films and websites too, and takes no buttons.</summary>
public sealed class NoteView
{
    private const double Wide = 640, High = 132;

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Border _face = new() { Width = 76, Height = 76, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = Ui.Label("", 25, bold: true), _text = Ui.Label("", 21, Ui.Dim);
    private readonly DispatcherTimer _leave = new();

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;
    internal string Said => IsOpen ? $"{_title.Text} / {_text.Text}" : "";

    public NoteView(MainWindow window)
    {
        _window = window;
        (_title.TextWrapping, _title.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        (_text.MaxHeight, _text.TextTrimming) = (58, TextTrimming.CharacterEllipsis);
        var words = Ui.Stack(_title, _text.Margin(0, 2, 0, 0));
        words.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_face, Dock.Left);
        _overlay = new OverlayWindow(window, new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(30), Padding = new Thickness(24, 12, 30, 14),
            Child = new DockPanel { Children = { _face, words.Margin(22, 0, 0, 0) } },
        });
        _leave.Tick += (_, _) => Close();
    }

    internal void Show(Person? who, string title, string text, string? icon = null)
    {
        if (_window.WindowState == WindowState.Minimized) return;
        _face.Child = who is not null ? Faces.Draw(who.Face, who.Colour, 76, who.Name) : MenuIcons.Draw(icon ?? MenuIcons.People, 52, Ui.Accent);
        (_title.Text, _text.Text) = (title, text);
        _text.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        IsOpen = true;
        Reposition();
        _leave.Stop();
        _leave.Interval = TimeSpan.FromSeconds(4 + Math.Min(6, text.Length / 20.0)); // Long enough to read it.
        _leave.Start();
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - (Wide + 44 + _window.Together.Panel.Width) * s, (44 + _window.Together.Card.Height) * s), Wide * s, High * s, s);
        _overlay.Raise();
    }

    public void Close()
    {
        _leave.Stop();
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Hide();
    }
}
