using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the party looks like wherever it is shown.</summary>
internal static class PartyLook
{
    /// <summary>The faces of these people, each a little over the one before, and how many more there are.</summary>
    public static StackPanel Circle(IReadOnlyList<Person> people, double size, int most = 5)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        void Add(FrameworkElement inside) => row.Children.Add(new Border
        {
            Width = size + 6, Height = size + 6, CornerRadius = new CornerRadius(size), Background = Ui.Background, Padding = new Thickness(3), Child = inside, Margin = new Thickness(row.Children.Count == 0 ? 0 : -size * 0.3, 0, 0, 0),
        });
        var shown = people.Count > most ? most - 1 : people.Count;
        foreach (var p in people.Take(shown)) Add(Faces.Draw(p.Face, p.Colour, size, p.Name));
        if (shown == people.Count) return row;
        var more = Ui.Label($"+{people.Count - shown}", size * 0.42, bold: true);
        (more.HorizontalAlignment, more.VerticalAlignment, more.TextWrapping) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.NoWrap);
        Add(new Border { Background = Ui.PanelHigh, CornerRadius = new CornerRadius(size / 2), Child = more });
        return row;
    }

    public const string Crown = "M3 8L8 12 12 5 16 12 21 8 19 18H5Z";
}

/// <summary>The frame of the small picture: who is there, what is on, and the way back, which a click anywhere on it is too.</summary>
internal sealed class PartyFrame
{
    public const double Bar = 72;
    private const double Line = 3;

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Border _ring = new() { BorderThickness = new Thickness(Line), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.Hand }; // Clear enough to look through, and still there for a click.
    private readonly Border _who = new(), _key = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = Ui.Label("", 17, Ui.Dim);
    private string _shown = "";

    internal Window Window => _overlay;

    public PartyFrame(MainWindow window, double wide, double high)
    {
        _window = window;
        var back = Ui.Label("Back to the party", 20, bold: true);
        (back.TextWrapping, _title.TextWrapping) = (TextWrapping.NoWrap, TextWrapping.NoWrap);
        var words = Ui.Stack(back, _title);
        words.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_who, Dock.Left);
        DockPanel.SetDock(_key, Dock.Right);
        _ring.Child = new Border
        {
            Height = Bar - Line, VerticalAlignment = VerticalAlignment.Bottom, Background = Ui.Background, CornerRadius = new CornerRadius(0, 0, 9, 9), Padding = new Thickness(12, 0, 16, 0),
            Child = new DockPanel { Children = { _who, _key, words.Margin(12, 0, 12, 0) } },
        };
        _ring.MouseEnter += (_, _) => Paint();
        _ring.MouseLeave += (_, _) => Paint();
        _ring.MouseLeftButtonUp += (_, e) => { e.Handled = true; _window.Together.Go(); };
        _overlay = new OverlayWindow(window, new Grid { Width = wide, Height = high + Bar, Children = { _ring } });
        Paint();
        InHand.Changed += () => { if (_overlay.IsVisible) Fill(_title.Text); };
    }

    private void Paint() => _ring.BorderBrush = _ring.IsMouseOver ? Ui.Accent : Ui.PanelHigh;

    /// <summary>Says how to get back with what is in somebody's hand.</summary>
    public void Fill(string title)
    {
        _title.Text = title;
        var people = _window.Together.Crowd();
        var home = _window.HomeInFront;
        var now = $"{InHand.With} {InHand.Pad} {home} {string.Join(' ', people)}";
        if (now == _shown) return;
        _shown = now;
        _who.Child = PartyLook.Circle(people, 40, 4);
        _key.Child = InHand.With switch
        {
            Hand.Controller => PadGlyph.Draw(InHand.Pad, 38, PadButton.View),
            Hand.Remote => home ? Ui.Badge("Back", 19).Margin(0, 0, 0, 0) : null,
            Hand.Mouse => MenuIcons.Draw(MenuIcons.Full, 26, Ui.Accent),
            _ => Ui.Badge("F3", 19).Margin(0, 0, 0, 0),
        };
    }

    public void ShowAt(Point at, double width, double height, double scale) { _overlay.ShowAt(at, width, height, scale); _overlay.Raise(); }
    public void Hide() => _overlay.Hide();
}
