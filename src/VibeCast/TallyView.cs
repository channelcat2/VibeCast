using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What is counted while a film plays, as small pills at the top right. A number that goes up jumps for a moment. It takes no clicks and no buttons.</summary>
internal sealed class TallyView
{
    internal const int Most = 4;
    private const double Wide = 460, High = 330, Edge = 34, Room = 20;
    private sealed record Pill(LookBorder Whole, TextBlock Number, ScaleTransform Jump, LookBorder Glow, string Emoji) { public int Total { get; set; } }

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _list = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Room, Room, 0) };
    private readonly Dictionary<string, Pill> _pills = new(StringComparer.OrdinalIgnoreCase);

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;
    internal string Said => string.Join(", ", _pills.Select(p => $"{p.Key}={p.Value.Total}")) + (_state.Length > 0 ? $" [{_state}]" : "");
    private LookBorder? _stated;
    private string _state = "";

    public TallyView(MainWindow window)
    {
        _window = window;
        _overlay = new OverlayWindow(window, new Grid { Children = { _list } });
        _overlay.SourceInitialized += (_, _) => _overlay.LetClicksThrough();
    }

    /// <summary>These, with what each has come to.</summary>
    /// <param name="state">What is being made ready, under them. Empty for nothing.</param>
    internal void Show(IReadOnlyList<(string Name, string Emoji, int Total)> all, string state = "")
    {
        if (all.Count == 0 && state.Length == 0) { Close(); return; }
        if (state != _state)
        {
            if (_stated is not null) _list.Children.Remove(_stated);
            _stated = state.Length == 0 ? null : Working(state);
            _state = state;
        }
        foreach (var gone in _pills.Where(p => !all.Any(a => a.Name.Equals(p.Key, StringComparison.OrdinalIgnoreCase) && a.Emoji == p.Value.Emoji)).ToList())
        {
            _list.Children.Remove(gone.Value.Whole);
            _pills.Remove(gone.Key);
        }
        foreach (var (name, emoji, total) in all.Take(Most))
        {
            if (!_pills.TryGetValue(name, out var pill)) { _pills[name] = pill = Make(name, emoji, total); _list.Children.Insert(_pills.Count - 1, pill.Whole); if (IsOpen) Ui.Animate(pill.Whole, UIElement.OpacityProperty, 1, 300, from: 0); continue; }
            if (pill.Total == total) continue;
            var up = total > pill.Total;
            (pill.Total, pill.Number.Text) = (total, total.ToString());
            if (up && IsOpen) Bump(pill);
        }
        if (_stated is { Parent: null }) _list.Children.Add(_stated);
        if (IsOpen) return;
        IsOpen = true;
        Reposition();
    }

    private static Pill Make(string name, string emoji, int total)
    {
        var jump = new ScaleTransform(1, 1);
        var number = Ui.Label(total.ToString(), 32, Theming.Text, true);
        (number.RenderTransform, number.RenderTransformOrigin, number.VerticalAlignment, number.MinWidth, number.TextAlignment) = (jump, new Point(0.5, 0.55), VerticalAlignment.Center, 24, TextAlignment.Right);
        var words = Ui.Label(name, 20, Theming.Dim, true).Margin(11, 0, 16, 2);
        words.VerticalAlignment = VerticalAlignment.Center;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 4, 20, 6) };
        if (emoji.Length > 0) { var sign = Emoji.Draw(emoji, 32); sign.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(sign); }
        line.Children.Add(words);
        line.Children.Add(number);
        var glow = new LookBorder { Background = Theming.Accent, CornerRadius = new CornerRadius(24), Opacity = 0 };
        var whole = new LookBorder { Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(26), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 10), Child = new Grid { Children = { glow, line } } };
        return new(whole, number, jump, glow, emoji) { Total = total };
    }

    private static LookBorder Working(string state)
    {
        var dot = new System.Windows.Shapes.Ellipse { Width = 12, Height = 12, Fill = Theming.Accent, VerticalAlignment = VerticalAlignment.Center };
        dot.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0.2, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });
        var words = Ui.Label(state, 18, Theming.Text, maxWidth: Wide - 90).Margin(11, 0, 0, 1);
        return new() { Background = Theming.Ground, BorderBrush = Theming.Frame, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(22), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(16, 7, 20, 8), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, words } } };
    }

    private static void Bump(Pill pill)
    {
        var spring = new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = EasingMode.EaseOut };
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(pill.Jump, side, 1, 700, from: 1.75, ease: spring);
        Ui.Animate(pill.Glow, UIElement.OpacityProperty, 0, 700, from: 0.55);
    }

    internal void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Right - (Edge - Room + Wide) * s, (Edge - Room) * s), Wide * s, High * s, s);
    }

    internal void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Vanish(250);
    }
}
