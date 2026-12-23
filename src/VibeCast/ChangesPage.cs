using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What each version brought, over whatever page is open: of VibeCast and of its plugins, each under a tab of its own. Left and Right go from
/// tab to tab, Up and Down scroll, anything else closes it.
/// </summary>
internal sealed class ChangesPage : Grid
{
    /// <summary>The list this version was built with.</summary>
    public static List<VersionChanges> Own { get; } = ReadOwn();

    /// <summary>What the page is open for.</summary>
    public enum Kind { /// <summary>Every version there ever was.</summary>
        History, /// <summary>Only what an update brings, while it arrives.</summary>
        Arriving, /// <summary>Only what it was opened with.</summary>
        Given }

    private readonly NewsView _view = new(24, false) { Margin = new Thickness(70, 0, 70, 0), Width = 1214, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly WrapPanel _tabs = new() { Margin = new Thickness(70, 0, 70, 6) };
    private readonly TranslateTransform _rise = new();
    private readonly TextBlock _title, _news = Ui.Label("", 23, Ui.Dim);
    private readonly Rectangle _share = new() { Height = 6, RadiusX = 3, RadiusY = 3, Fill = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Grid _bar;
    private const double BarWidth = 700;
    private IReadOnlyList<News> _all = [];
    private string? _at, _wanted;
    private string _shown = "";
    private Action? _restart;
    private long _since;

    public bool IsOpen { get; private set; }
    public Kind For { get; private set; }
    /// <summary>What the page says, for scripted checks.</summary>
    internal string Said => $"{_title.Text}: {_news.Text} tabs [{string.Join(", ", _all.Select(n => n.Name))}] at {_at}, scrolled {_view.At:0} [{_view.Said}]";

    public ChangesPage()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x13)); // Solid, so that nothing shines through the text.
        Visibility = Visibility.Collapsed;
        var page = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() } };
        SizeChanged += (_, e) => page.MaxWidth = Middle.Beside(e.NewSize.Width) > 0 ? Middle.Width : double.PositiveInfinity;
        _title = Ui.Label("What's new", 50, bold: true);
        _bar = new Grid { Width = BarWidth, HorizontalAlignment = HorizontalAlignment.Left, Children = { new Rectangle { Height = 6, RadiusX = 3, RadiusY = 3, Fill = Ui.Dim, Opacity = 0.3 }, _share } };
        page.Children.Add(Ui.Stack(_title, _news.Margin(0, 8, 0, 0), _bar.Margin(0, 14, 0, 0)).Margin(70, 54, 70, 18));
        _view.RenderTransform = _rise;
        InHand.While(this, () => { if (_restart is not null) Say(_said, _share.Width / BarWidth, _restart); });
        PreviewMouseWheel += (_, e) => { e.Handled = true; _view.ScrollBy(-e.Delta); };
        SetRow(_tabs, 1);
        SetRow(_view, 2);
        page.Children.Add(_tabs);
        page.Children.Add(_view);
        Children.Add(page);
        MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); };
    }

    /// <param name="at">The name of the one to begin with. Otherwise the first.</param>
    public void Open(IReadOnlyList<News> all, Kind kind, string? at = null)
    {
        For = kind;
        _title.Text = kind switch { Kind.Arriving => "What's new in this update", Kind.Given => all.Count == 1 ? "What's new in this update" : "What's new in these updates", _ => "What's new" };
        (_shown, _at, _wanted) = ("-", null, at);
        Say("", null, null);
        Fill(all);
        IsOpen = true;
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
        _news.Text = restart is null ? news : news + " " + InHand.Say("Press OK to restart now, or Back to continue.", clicks: false);
        _news.Visibility = news == "" ? Visibility.Collapsed : Visibility.Visible;
        _bar.Visibility = share is not null ? Visibility.Visible : For == Kind.Arriving ? Visibility.Hidden : Visibility.Collapsed; // The list must not jump when the update is there.
        _share.Width = BarWidth * Math.Clamp(share ?? 0, 0, 1);
    }

    /// <summary>Draws the lists, unless it shows these versions already.</summary>
    public void Fill(IReadOnlyList<News> all)
    {
        var key = string.Join("|", all.Select(n => $"{n.Name} {n.Range} {string.Join(" ", n.Versions.Select(v => v.Number?.ToString() ?? "Next"))}"));
        if (key == _shown) return;
        (_shown, _all) = (key, all);
        // One whose notes are still on their way is gone to as soon as they are here.
        if (_wanted is not null && all.Any(n => n.Name == _wanted)) (_at, _wanted) = (_wanted, null);
        Show(all.FirstOrDefault(n => n.Name == _at)?.Name ?? all.FirstOrDefault()?.Name);
    }

    private void Show(string? name)
    {
        _at = name;
        _tabs.Children.Clear();
        _tabs.Visibility = _all.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var n in _all)
        {
            var on = n.Name == name;
            var (text, dim) = on ? (Brushes.Black, Brushes.Black) : ((Brush)Ui.Text, (Brush)Ui.Dim);
            var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { MenuIcons.Draw(n.Icon, 26, text).Margin(0, 0, 12, 0), Ui.Label(n.Name, 24, text, true), Ui.Label(n.Range, 20, dim).Margin(14, 4, 0, 0) } };
            var tab = new Border { Child = line, Background = on ? Ui.Accent : Ui.Panel, CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 9, 22, 11), Margin = new Thickness(0, 0, 12, 12), Cursor = Cursors.Hand };
            tab.MouseLeftButtonUp += (_, e) => { e.Handled = true; Show(n.Name); };
            _tabs.Children.Add(tab);
        }
        _view.Fill(_all.Where(n => n.Name == name).ToList());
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
            case Nav.Up: _view.ScrollBy(-200); break;
            case Nav.Down: _view.ScrollBy(200); break;
            case Nav.PageUp: _view.ScrollBy(-700); break;
            case Nav.PageDown: _view.ScrollBy(700); break;
            case Nav.Left or Nav.Right:
                var to = _all.TakeWhile(n => n.Name != _at).Count() + (key == Nav.Left ? -1 : 1);
                if (to < 0 || to >= _all.Count) break;
                Sounds.Play(Cue.Move);
                _wanted = null;
                Show(_all[to].Name);
                break;
            case Nav.Select when _restart is { } restart:
                // A press that was meant to close the list, just as the update became ready, must not restart.
                if (Environment.TickCount64 - _since >= 800) restart();
                break;
            case Nav.Select or Nav.Back or Nav.Escape or Nav.Menu: Close(); break;
        }
    }

    private static List<VersionChanges> ReadOwn()
    {
        using var s = typeof(ChangesPage).Assembly.GetManifestResourceStream("CHANGES.md")!;
        using var r = new StreamReader(s);
        return Changes.Parse(r.ReadToEnd());
    }
}
