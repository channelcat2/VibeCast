using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The search of "More like this": a button at the top, and the keys to type with at the bottom. What it finds are posters in the space, so those belong to
/// <see cref="LikeWay"/>.
/// </summary>
internal sealed class LikeSearch : Grid
{
    private readonly Border _button, _panel;
    private readonly TextBlock _words = Ui.Label("Search for a title", 23, bold: true), _none = Ui.Label("", 30, Ui.Dim);
    private readonly StackPanel _typing = Ui.Stack();
    private readonly Border _pads = new() { Margin = new(6, 4, 0, 0) };
    private readonly System.Windows.Shapes.Path _icon = MenuIcons.Draw(Launcher.Magnifier, 26, Ui.Text, 2.2);
    public WordPad Pad { get; }

    public LikeSearch(Action open, Action changed, Action done)
    {
        Pad = new WordPad("Search for a title", "Results", 60, false, _ => done()) { Keys = KeyField.Search };
        Pad.Changed += changed;
        _button = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 34, 0, 0), CornerRadius = new(27), Height = 54, Padding = new(22, 0, 28, 2), Cursor = Cursors.Hand,
            Child = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _icon.Margin(0, 2, 13, 0), _words } },
        };
        _button.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _button.MouseLeftButtonUp += (_, e) => { e.Handled = true; open(); };
        _typing.Children.Add(Pad);
        _typing.Children.Add(_pads);
        _panel = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 34), CornerRadius = new(24), Padding = new(26, 24, 18, 14),
            Background = new SolidColorBrush(Color.FromArgb(226, 0x0B, 0x0E, 0x14)), Child = _typing, Visibility = Visibility.Collapsed,
        };
        // A click between the keys is not one on the poster behind them.
        _panel.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _panel.MouseLeftButtonUp += (_, e) => e.Handled = true;
        (_none.HorizontalAlignment, _none.VerticalAlignment, _none.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new(0, 250, 0, 0));
        foreach (var e in new UIElement[] { _none, _button, _panel }) Children.Add(e);
        Focused = false;
        InHand.While(this, () => _pads.Child = PadInHand.Style is { } pad ? PadHints.Typing(pad, false) : null);
    }

    /// <summary>The button has the focus.</summary>
    public bool Focused
    {
        get;
        set
        {
            field = value;
            _button.Background = value ? Ui.Accent : new SolidColorBrush(Color.FromArgb(200, 0x1B, 0x1F, 0x2A));
            _words.Foreground = _icon.Stroke = value ? Ui.OnAccent : Ui.Text;
        }
    }

    /// <summary>The keys are there, instead of the button.</summary>
    public void Show(bool keys, bool button)
    {
        _button.Visibility = button ? Visibility.Visible : Visibility.Collapsed;
        if (keys == (_panel.Visibility == Visibility.Visible)) return;
        _panel.Visibility = keys ? Visibility.Visible : Visibility.Collapsed;
        if (keys) Ui.Animate(_panel, OpacityProperty, 1, 180, 0);
    }

    public void Say(string text) => _none.Text = text;
}
