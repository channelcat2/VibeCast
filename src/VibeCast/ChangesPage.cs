using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The list of what each version brought, over whatever page is open. Up and Down scroll, anything else closes it.</summary>
internal sealed class ChangesPage : Grid
{
    /// <summary>The list this version was built with.</summary>
    public static List<VersionChanges> Own { get; } = ReadOwn();

    private readonly StackPanel _list = new() { Margin = new Thickness(70, 0, 70, 120), Width = 1180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer _scroll;
    private readonly TranslateTransform _rise = new();
    private readonly TextBlock _title, _news = Ui.Label("", 23, Ui.Dim);
    private readonly Rectangle _share = new() { Height = 6, RadiusX = 3, RadiusY = 3, Fill = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _bar;
    private const double BarWidth = 700;
    private double _goal;
    private string _shown = "";
    private Action? _restart;
    private long _since;

    public bool IsOpen { get; private set; }
    /// <summary>Shows only what an update brings, while it arrives.</summary>
    public bool Arriving { get; private set; }
    /// <summary>What the page says, for scripted checks.</summary>
    internal string Said => $"{_title.Text}: {_news.Text} [{_shown}]";
    /// <summary>The list moves smoothly to here.</summary>
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.Register("Offset", typeof(double), typeof(ChangesPage),
        new PropertyMetadata(0.0, (d, e) => ((ChangesPage)d)._scroll.ScrollToVerticalOffset((double)e.NewValue)));

    public ChangesPage()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x13)); // Solid, so that nothing shines through the text.
        Visibility = Visibility.Collapsed;
        var page = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() } };
        SizeChanged += (_, e) => page.MaxWidth = Middle.Beside(e.NewSize.Width) > 0 ? Middle.Width : double.PositiveInfinity;
        _title = Ui.Label("What's new", 50, bold: true);
        _bar = new Grid { Width = BarWidth, HorizontalAlignment = HorizontalAlignment.Left, Children = { new Rectangle { Height = 6, RadiusX = 3, RadiusY = 3, Fill = Ui.Dim, Opacity = 0.3 }, _share } };
        page.Children.Add(Ui.Stack(_title, _news.Margin(0, 8, 0, 0), _bar.Margin(0, 14, 0, 0)).Margin(70, 54, 70, 18));
        _scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, RenderTransform = _rise };
        InHand.While(this, () => { if (_restart is not null) Say(_said, _share.Width / BarWidth, _restart); });
        PreviewMouseWheel += (_, e) => { e.Handled = true; ScrollBy(-e.Delta); };
        SetRow(_scroll, 1);
        page.Children.Add(_scroll);
        Children.Add(page);
        MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); };
    }

    /// <summary>One change with its dot, as the update card shows it too.</summary>
    public static Grid Line(string text, double size, double width)
    {
        var dot = new Ellipse { Width = 8, Height = 8, Fill = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        return new Grid { Width = width, HorizontalAlignment = HorizontalAlignment.Left, Children = { dot.Margin(2, size * 0.58, 0, 0), Ui.Label(text, size).Margin(24, 0, 0, 0) } };
    }

    /// <param name="running">The version in use, which is marked.</param>
    /// <param name="arriving">The versions are those of an update that is being fetched.</param>
    public void Open(IReadOnlyList<VersionChanges> versions, string running, bool arriving = false)
    {
        Arriving = arriving;
        _title.Text = arriving ? "What this update brings" : "What's new";
        _shown = "-";
        Fill(versions, running);
        IsOpen = true;
        _goal = 0;
        BeginAnimation(OffsetProperty, null);
        _scroll.ScrollToTop();
        Visibility = Visibility.Visible;
        Ui.Animate(this, OpacityProperty, 1, 240, 0);
        Ui.Animate(_rise, TranslateTransform.YProperty, 0, 340, 70);
    }

    private string _said = "";
    /// <summary>The line above the list, with the bar while something is fetched.</summary>
    /// <param name="restart">Set once the update is ready: OK then restarts into it.</param>
    public void Say(string news, double? share, Action? restart)
    {
        if (restart is not null && _restart is null) _since = Environment.TickCount64;
        (_restart, _said) = (restart, news);
        _news.Text = restart is null ? news : news + " " + InHand.Say("Press OK to restart now, or Back to go on.", clicks: false);
        _news.Visibility = news == "" ? Visibility.Collapsed : Visibility.Visible;
        _bar.Visibility = share is not null ? Visibility.Visible : Arriving ? Visibility.Hidden : Visibility.Collapsed; // The list must not jump when the update is there.
        _share.Width = BarWidth * Math.Clamp(share ?? 0, 0, 1);
    }

    /// <summary>Draws the list, unless it shows these versions already.</summary>
    public void Fill(IReadOnlyList<VersionChanges> versions, string running)
    {
        var numbers = string.Join(" ", versions.Select(v => v.Number?.ToString() ?? "Next"));
        if (numbers == _shown) return;
        _shown = numbers;
        _list.Children.Clear();
        foreach (var v in versions)
        {
            var number = v.Number?.ToString() ?? "Not released yet";
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 26, 0, 8) };
            head.Children.Add(Ui.Label(number, 30, number == running ? Ui.Accent : null, true));
            if (number == running) head.Children.Add(Ui.Label("the version you have", 21, Ui.Dim).Margin(16, 8, 0, 0));
            _list.Children.Add(head);
            foreach (var item in v.Items) _list.Children.Add(Line(item, 24, 1180).Margin(0, 5, 0, 5));
        }
        if (versions.Count == 0) _list.Children.Add(Ui.Label("There is no list for this version.", 24, Ui.Dim));
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Visibility = Visibility.Collapsed;
    }

    public void OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Up: ScrollBy(-200); break;
            case Nav.Down: ScrollBy(200); break;
            case Nav.PageUp: ScrollBy(-700); break;
            case Nav.PageDown: ScrollBy(700); break;
            case Nav.Select when _restart is { } restart:
                // A press that was meant to close the list, just as the update became ready, must not restart.
                if (Environment.TickCount64 - _since >= 800) restart();
                break;
            case Nav.Select or Nav.Back or Nav.Escape or Nav.Menu: Close(); break;
        }
    }

    private void ScrollBy(double by)
    {
        var goal = Math.Clamp(_goal + by, 0, _scroll.ScrollableHeight);
        if (goal == _goal) return;
        _goal = goal;
        Ui.Animate(this, OffsetProperty, goal, 260, _scroll.VerticalOffset);
    }

    private static List<VersionChanges> ReadOwn()
    {
        using var s = typeof(ChangesPage).Assembly.GetManifestResourceStream("CHANGES.md")!;
        using var r = new StreamReader(s);
        return Changes.Parse(r.ReadToEnd());
    }
}
