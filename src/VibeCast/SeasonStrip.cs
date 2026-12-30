using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>How far one is in the season, in words, and how good its copies are.</summary>
public sealed class SeasonStrip : Grid
{
    private readonly TextBlock _head = Ui.Label("", 24, bold: true), _rest = Ui.Label("", 22, Showcase.Soft).Margin(18, 0, 0, 0), _all = Ui.Label("", 20, Ui.Dim);
    private readonly StackPanel _words, _copies = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(26, 0, 0, 0) };

    public SeasonStrip()
    {
        (Height, VerticalAlignment, Opacity) = (36, VerticalAlignment.Top, 0);
        _words = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { _head, _rest, _copies } };
        (_rest.VerticalAlignment, _head.VerticalAlignment) = (VerticalAlignment.Bottom, VerticalAlignment.Bottom);
        (_all.HorizontalAlignment, _all.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
        _all.Margin(0, 4, 0, 0);
        Children.Add(_words);
        Children.Add(_all);
    }

    public void Show(SeasonProgress p, int watched, int all)
    {
        if (_head.Text != p.Head || _rest.Text != p.Rest)
        {
            (_head.Text, _rest.Text) = (p.Head, p.Rest);
            Ui.Animate(_words, OpacityProperty, 1, 260, 0);
        }
        _all.Text = watched == all ? "Whole series watched" : $"Whole series: {watched} of {all} watched";
    }

    /// <summary>How good the copies of the season are, see <see cref="OwnCopies.OfSeason"/>.</summary>
    public void Quality(IReadOnlyList<string> copies)
    {
        if (_quality.SequenceEqual(copies)) return;
        _quality = copies;
        _copies.Children.Clear();
        foreach (var c in copies) _copies.Children.Add(Ui.Badge(c, 17));
        Ui.Animate(_copies, OpacityProperty, 1, 260, 0);
    }
    private IReadOnlyList<string> _quality = [];

    /// <summary>For checks.</summary>
    internal string Describe() => $"{_head.Text} | {_rest.Text} | {string.Join(", ", _quality)} | {_all.Text}";
}
