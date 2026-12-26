using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What is new in VibeCast or in one plugin.</summary>
/// <param name="Icon">A drawing from <see cref="MenuIcons"/>.</param>
/// <param name="Has">The version in use, or the one before the update.</param>
/// <param name="Gets">The version it goes to. Null when there is none.</param>
public sealed record News(string Name, string Icon, string Has, string? Gets, IReadOnlyList<VersionChanges> Versions)
{
    public const string Own = "VibeCast";
    public string Range => Gets is null || Gets == Has ? $"Version {Has}" : $"{Has}  →  {Gets}";
    public string Count => Versions.Count == 1 ? "1 update" : $"{Versions.Count} updates";
}

/// <summary>Release notes that scroll: those of one thing, or of several under a heading each. Used by the menu that offers updates and by <see cref="ChangesPage"/>.</summary>
internal sealed class NewsView : Grid
{
    private readonly double _size;
    private readonly bool _heads;
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 0, 0, 60) };
    private readonly ScrollViewer _scroll;
    private readonly Rectangle _thumb = new() { Width = 5, RadiusX = 2.5, RadiusY = 2.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Fill = Theming.Dim, Opacity = 0.5 };
    private readonly TranslateTransform _thumbMove = new();
    private double _goal;

    private static readonly DependencyProperty OffsetProperty = DependencyProperty.Register("Offset", typeof(double), typeof(NewsView),
        new PropertyMetadata(0.0, (d, e) => ((NewsView)d)._scroll.ScrollToVerticalOffset((double)e.NewValue)));

    /// <param name="heads">Also names the only one there is.</param>
    public NewsView(double size, bool heads)
    {
        (_size, _heads) = (size, heads);
        _list.Margin = new Thickness(0, 0, 34, size * 2.4);
        _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        // The text fades out at the lower edge, which says that there is more.
        var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), GradientStops = { new(Colors.Black, 0.92), new(Colors.Transparent, 1) } };
        fade.Freeze();
        _thumb.RenderTransform = _thumbMove;
        Background = Brushes.Transparent;
        Children.Add(_scroll);
        Children.Add(_thumb);
        _scroll.ScrollChanged += (_, _) =>
        {
            _scroll.OpacityMask = Scrolls && _scroll.VerticalOffset < _scroll.ScrollableHeight - 1 ? fade : null;
            Shaped?.Invoke();
            _thumb.Visibility = Scrolls ? Visibility.Visible : Visibility.Hidden;
            if (!Scrolls) return;
            _thumb.Height = Math.Max(40, _scroll.ViewportHeight * _scroll.ViewportHeight / _scroll.ExtentHeight);
            _thumbMove.Y = (_scroll.ViewportHeight - _thumb.Height) * _scroll.VerticalOffset / _scroll.ScrollableHeight;
        };
        PreviewMouseWheel += (_, e) => { e.Handled = true; ScrollBy(-e.Delta); };
    }

    /// <summary>It was laid out or scrolled, so <see cref="Scrolls"/> may have changed.</summary>
    public event Action? Shaped;
    public bool Scrolls => _scroll.ScrollableHeight > 1;
    /// <summary>What it says, for scripted checks.</summary>
    internal string Said { get; private set; } = "";
    internal double At => _goal;

    /// <summary>The keys go here.</summary>
    public bool Active { set { _thumb.Fill = value ? Theming.Accent : Theming.Dim; _thumb.Opacity = value ? 1 : 0.5; } }

    /// <summary>One change with its dot, as the update card shows it too.</summary>
    public static Grid Line(string text, double size, double width = double.NaN)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Fill = Theming.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var line = new Grid { Children = { dot.Margin(2, size * 0.58, 0, 0), Ui.Label(text, size).Margin(24, 0, 0, 0) } };
        if (!double.IsNaN(width)) (line.Width, line.HorizontalAlignment) = (width, HorizontalAlignment.Left);
        return line;
    }

    /// <summary>The name of what is updated, with its versions beside it.</summary>
    public static StackPanel Head(News n, double size, string? more = null)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(MenuIcons.Draw(n.Icon, size * 1.1, Theming.Accent).Margin(0, 2, size * 0.45, 0));
        line.Children.Add(Ui.Label(n.Name, size, bold: true));
        var range = Ui.Label(n.Range + (more is null ? "" : "   ·   " + more), size * 0.76, Theming.Dim);
        range.VerticalAlignment = VerticalAlignment.Bottom;
        line.Children.Add(range.Margin(size * 0.6, 0, 0, size * 0.08));
        return line;
    }

    public void Fill(IReadOnlyList<News> all, bool toTop = true)
    {
        _list.Children.Clear();
        foreach (var n in all)
        {
            if (_heads || all.Count > 1) _list.Children.Add(Head(n, _size * 1.35, n.Versions.Count > 1 ? n.Count : null).Margin(0, _list.Children.Count == 0 ? 0 : _size * 2, 0, 0));
            foreach (var v in n.Versions)
            {
                var number = v.Number?.ToString() ?? "Not released yet";
                var here = number == n.Has;
                var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, _size * 0.95, 0, _size * 0.25) };
                head.Children.Add(Ui.Label(number, _size * 1.1, here ? Theming.Accent : _heads ? Theming.Dim : null, true));
                if (here) head.Children.Add(Ui.Label("installed", _size * 0.88, Theming.Dim).Margin(16, _size * 0.2, 0, 0));
                _list.Children.Add(head);
                foreach (var item in v.Items) _list.Children.Add(Line(item, _size).Margin(0, _size * 0.2, 0, _size * 0.2));
            }
            if (n.Versions.Count == 0) _list.Children.Add(Ui.Label("No release notes for this version.", _size, Theming.Dim).Margin(0, _size * 0.6, 0, 0));
        }
        Said = string.Join(" | ", all.Select(n => $"{n.Name} {n.Range}: {string.Join(" ", n.Versions.Select(v => v.Number?.ToString() ?? "Next"))}"));
        if (!toTop) return;
        _goal = 0;
        BeginAnimation(OffsetProperty, null);
        _scroll.ScrollToTop();
    }

    /// <summary>False at the end.</summary>
    public bool ScrollBy(double by)
    {
        var goal = Math.Clamp(_goal + by, 0, _scroll.ScrollableHeight);
        if (goal == _goal) return false;
        _goal = goal;
        Ui.Animate(this, OffsetProperty, goal, 260, _scroll.VerticalOffset);
        return true;
    }
}
