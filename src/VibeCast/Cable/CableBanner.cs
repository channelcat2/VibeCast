using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the banner of a channel says.</summary>
/// <param name="On">What it is about, with its times. Null while only the title is known, as on the channel of the host.</param>
internal sealed record CableWords(string Number, string Name, PlexItem? Item, Airing? On, Airing? Next, string? Heading, string State, bool Paused)
{
    /// <summary>A drawing of what the channel is about. Null when that is not known, as on the channel of the host.</summary>
    public string? Icon { get; init; }
}

/// <summary>The banner at the bottom of a channel, as the boxes of cable TV had it: channel, programme, how far it is, and what comes next. Above it the number that is typed.</summary>
internal sealed class CableBanner
{
    private const double High = 250, Side = 70, Below = 46;

    private readonly MainWindow _window;
    private readonly OverlayWindow _box, _typed;
    private readonly OneRating _rating = new(24, 38);
    private readonly TextBlock _number = Ui.Label("", 76, bold: true), _name = Ui.Label("", 25, Showcase.Soft, maxWidth: 270), _heading = Ui.Label("", 18, Ui.Accent, true), _title = Line(38, true), _sub = Line(22, false),
        _times = Ui.Label("", 21, Showcase.Soft), _state = Ui.Label("", 21, Ui.Accent, true), _clock = Ui.Label("", 38, bold: true), _next = Ui.Label("", 20, Showcase.Soft, maxWidth: 290), _digits = Ui.Label("", 84, bold: true);
    private readonly System.Windows.Shapes.Path _sort = MenuIcons.Draw(CableIcons.Tv, 54, Ui.Accent, 1.8);
    private readonly Border _fill = new() { Background = Ui.Accent, CornerRadius = new CornerRadius(3) };
    private readonly ColumnDefinition _done = new() { Width = new GridLength(0, GridUnitType.Star) }, _rest = new() { Width = new GridLength(1, GridUnitType.Star) };
    private readonly Border _track;
    private readonly TranslateTransform _move = new();
    private int _turn;

    private static TextBlock Line(double size, bool bold)
    {
        var t = Ui.Label("", size, bold ? null : Showcase.Soft, bold);
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }

    public CableBanner(MainWindow window)
    {
        _window = window;
        _name.MaxHeight = 66;
        _next.MaxHeight = 82;
        System.Windows.Documents.Typography.SetNumeralAlignment(_clock, FontNumeralAlignment.Tabular);
        _track = new Border { Background = Showcase.Glassy, CornerRadius = new CornerRadius(3), Height = 6, Margin = new Thickness(0, 0, 40, 0), Child = new Grid { ColumnDefinitions = { _done, _rest }, Children = { _fill } } };
        var left = Ui.Stack(new StackPanel { Orientation = Orientation.Horizontal, Children = { _number, _sort.Margin(20, 12, 0, 0) } }.Margin(0, -14, 0, 0), _name);
        var middle = Ui.Stack(_heading, RatingMarks.Beside(_title, _rating), _sub.Margin(0, 2, 0, 16), _track, new StackPanel { Orientation = Orientation.Horizontal, Children = { _times, _state.Margin(22, 0, 0, 0) } }.Margin(0, 10, 0, 0));
        middle.VerticalAlignment = left.VerticalAlignment = VerticalAlignment.Center;
        _clock.HorizontalAlignment = _next.HorizontalAlignment = HorizontalAlignment.Right;
        _next.TextAlignment = TextAlignment.Right;
        var right = Ui.Stack(_clock, _next.Margin(0, 10, 0, 0));
        right.VerticalAlignment = VerticalAlignment.Center;
        var line = new Border { Width = 2, Background = Showcase.Glassy, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-29, 30, 0, 30) };
        Grid.SetColumn(line, 1);
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(right, 2);
        _box = new OverlayWindow(window, new Border
        {
            Background = Ui.Glass, CornerRadius = new CornerRadius(22), Padding = new Thickness(38, 0, 38, 0), RenderTransform = _move,
            Child = new Grid { ColumnDefinitions = { new() { Width = new GridLength(330 - 38) }, new(), new() { Width = new GridLength(300) } }, Children = { left, line, middle, right } },
        });
        _typed = new OverlayWindow(window, new Border { Background = Ui.Glass, CornerRadius = new CornerRadius(18), Padding = new Thickness(34, 4, 34, 14), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = _digits });
    }

    public bool Open => _box.Open;

    /// <summary>Made before it is needed. It takes a moment the first time.</summary>
    public void Warm() => CableVeil.Make(_box, new(_window.Frame.Width - 2 * Side * _window.UiScale, High * _window.UiScale), _window.UiScale);

    public IEnumerable<Window> Windows => [_box, _typed];

    public void Show(int after)
    {
        var there = _box.Open;
        if (!there) _box.AppearAfter = after;
        Place();
        if (!there) Ui.Move(_move, TranslateTransform.YProperty, 0, 340, after, from: 26);
    }

    public void Hide(int ms)
    {
        if (ms > 0) { if (_box.Open) Ui.Animate(_move, TranslateTransform.YProperty, 20, ms); _box.Vanish(ms); }
        else { _box.Hide(); _typed.Hide(); }
    }

    public void Reposition()
    {
        if (_box.Open) Place();
        if (_typed.Open) PlaceTyped();
    }

    private void Place()
    {
        var (s, view) = (_window.UiScale, _window.Frame);
        _box.ShowAt(_window.PointAt(view.X + Side * s, view.Height - (High + Below) * s), view.Width - 2 * Side * s, High * s, s);
        _window.Escape.Raise();
    }

    private void PlaceTyped()
    {
        var (s, view) = (_window.UiScale, _window.Frame);
        _typed.ShowAt(_window.PointAt(view.Right - (900 + Side) * s, 50 * s), 900 * s, 150 * s, s);
    }

    public void Say(CableWords w)
    {
        var now = DateTime.UtcNow;
        _number.Text = w.Number;
        _name.Text = w.Name;
        _sort.Visibility = w.Icon is null ? Visibility.Collapsed : Visibility.Visible;
        if (w.Icon is { } icon) _sort.Data = Geometry.Parse(icon);
        _heading.Text = w.Heading ?? "";
        _heading.Visibility = w.Heading is null ? Visibility.Collapsed : Visibility.Visible;
        _title.Text = w.Item?.DisplayTitle ?? "";
        if (w.Item is { Type: not "episode" } i) _sub.Text = Showcase.Meta(i); else _sub.Text = w.Item?.DisplaySubtitle ?? "";
        _rating.Of(w.Item);
        _times.Text = w.On is { } on ? $"{Clock(on.Start)} – {Clock(on.End)}{(on.Start <= now && now < on.End ? $"   ·   {Cable.Left(on.End - now)}" : "")}" : "";
        _track.Visibility = w.On is null ? Visibility.Collapsed : Visibility.Visible;
        var part = w.On is { } o ? Math.Clamp((now - o.Start) / (o.End - o.Start), 0, 1) : 0;
        (_done.Width, _rest.Width) = (new GridLength(part, GridUnitType.Star), new GridLength(1 - part, GridUnitType.Star));
        _state.Text = w.State.Length > 0 ? w.State : w.Paused ? "Paused" : "";
        _clock.Text = DateTime.Now.ToString("t");
        _next.Text = w.Next is { } n ? $"{Clock(n.Start)}   {n.Item.DisplayTitle}" : "";
    }

    internal static string Clock(DateTime utc) => utc.ToLocalTime().ToString("t");

    /// <summary>The number so far, or a word about it that goes away by itself. Empty for none.</summary>
    public async void Number(string text, int ms = 0)
    {
        var turn = ++_turn;
        if (text.Length == 0) { _typed.Vanish(160); return; }
        _digits.FontSize = ms > 0 ? 40 : 84;
        _digits.Text = ms > 0 ? text : text.PadRight(3, '·');
        PlaceTyped();
        if (ms == 0) return;
        await Task.Delay(ms);
        if (turn == _turn) _typed.Vanish(200);
    }

    internal string Describe() => $"banner={Open} [{_number.Text} {_name.Text} | {_title.Text} | {_sub.Text} | {_times.Text} | {_state.Text} | next {_next.Text}] typed={(_typed.Open ? _digits.Text : "")}";
}

/// <summary>Lies over the picture between two channels and in the breaks: the artwork of what comes, the channel, and when it begins.</summary>
internal sealed class CableVeil
{
    private readonly MainWindow _window;
    private readonly OverlayWindow _box;
    private readonly Grid _all;
    private readonly Image _art = new() { Stretch = Stretch.UniformToFill, Opacity = 0 };
    private readonly TextBlock _number = Ui.Label("", 30, Ui.Accent, true), _title = Ui.Label("", 64, bold: true, maxWidth: 1100), _state = Ui.Label("", 30, Showcase.Soft, maxWidth: 1100), _more = Ui.Label("", 24, Ui.Dim, maxWidth: 1100);
    private readonly StackPanel _stripes = new();
    private readonly System.Windows.Shapes.Path _sort = MenuIcons.Draw(CableIcons.Tv, 74, Brushes.White, 1.6);
    private readonly Border _sign;
    private readonly TranslateTransform _come = new();
    private Color _color;
    private string? _shown;

    public CableVeil(MainWindow window)
    {
        _window = window;
        var shade = new LinearGradientBrush(Color.FromArgb(0xE8, 8, 9, 12), Color.FromArgb(0x50, 8, 9, 12), 0);
        shade.Freeze();
        for (var i = 0; i < 3; i++) _stripes.Children.Add(new Border { Width = 150 - i * 44, Height = 9, CornerRadius = new CornerRadius(4.5), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 7) });
        // The sign of the channel stands there while it has nothing else to show, as stations had one.
        _sign = new Border { Width = 132, Height = 132, CornerRadius = new CornerRadius(30), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 34), Child = _sort, Visibility = Visibility.Collapsed };
        (_sort.HorizontalAlignment, _sort.VerticalAlignment, _stripes.RenderTransform) = (HorizontalAlignment.Center, VerticalAlignment.Center, _come);
        var words = Ui.Stack(_sign, _stripes.Margin(0, 0, 0, 20), _number, _title.Margin(0, 6, 0, 12), _state, _more.Margin(0, 6, 0, 0));
        (words.HorizontalAlignment, words.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        _all = new Grid { Background = Brushes.Black, ClipToBounds = true, Children = { _art, new System.Windows.Shapes.Rectangle { Fill = shade }, words.Margin(110, 190, 0, 0) } };
        // As large as the screen, which holds the page up for half a second unless Windows puts it together.
        _box = new OverlayWindow(window, _all, glass: true);
    }

    public bool Open => _box.Open;
    public Window Window => _box;

    /// <summary>Made before it is needed. It takes a moment the first time.</summary>
    public void Warm() => Make(_box, _window.ViewSize, _window.UiScale);

    /// <summary>Shown once, beside every screen and in the size it will have. Only that takes the time, and not again after it.</summary>
    internal static async void Make(OverlayWindow box, Size size, double scale)
    {
        if (box.IsVisible || new System.Windows.Interop.WindowInteropHelper(box).Handle != 0) return;
        box.ShowAt(new Point(-32000, 0), size.Width, size.Height, scale);
        await Task.Delay(60);
        if (box.Left < -30000) box.Hide();
    }
    public void Show() => Place();
    public void Hide() { _box.Hide(); Clear(); }
    public void Vanish(int ms) => _box.Vanish(ms);
    public void Reposition() { if (_box.Open) Place(); }
    private void Clear() { _shown = null; _art.BeginAnimation(UIElement.OpacityProperty, null); (_art.Source, _art.Opacity) = (null, 0); }

    private void Place()
    {
        if (!_box.IsVisible) { Clear(); Ui.Animate(_all, UIElement.OpacityProperty, 1, 220, 0); Ui.Animate(_come, TranslateTransform.XProperty, 0, 520, -90); }
        var view = _window.ViewSize;
        _box.ShowAt(_window.PointAt(0, 0), view.Width, view.Height, _window.UiScale);
        _window.Escape.Raise();
    }

    public async void Say(string number, string name, PlexItem? item, string state, string more, MainWindow window, uint? color, string? sign = null)
    {
        if (!Open) return;
        _sign.Visibility = sign is null ? Visibility.Collapsed : Visibility.Visible;
        if (sign is not null) _sort.Data = Geometry.Parse(sign);
        _number.Text = sign is null ? $"{number}   {name}" : $"Channel {number}";
        var main = color is { } c ? Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c) : ((SolidColorBrush)Ui.Accent).Color;
        if (main != _color)
        {
            _color = main;
            // Three stripes, each paler, as the cards of stations had them.
            for (var i = 0; i < _stripes.Children.Count; i++) ((Border)_stripes.Children[i]).Background = new SolidColorBrush(main) { Opacity = 1 - i * 0.32 };
            _sign.Background = new LinearGradientBrush(main, Color.FromRgb((byte)(main.R * 0.55), (byte)(main.G * 0.55), (byte)(main.B * 0.55)), 60);
            _number.Foreground = new SolidColorBrush(Color.FromRgb((byte)(main.R + (255 - main.R) * 0.4), (byte)(main.G + (255 - main.G) * 0.4), (byte)(main.B + (255 - main.B) * 0.4)));
        }
        _title.Text = sign is null ? item?.DisplayTitle ?? "" : name;
        (_state.Text, _more.Text) = sign is null || item is null ? (state, more) : (item.DisplayTitle, state);
        var art = item?.Art ?? item?.Thumb;
        if (art == _shown) return;
        _shown = art;
        Ui.Animate(_art, UIElement.OpacityProperty, 0, 120);
        if (art is null || await window.Images.LoadAsync(PlexServer.ImagePath(art, 1920, 1080), 1920, CancellationToken.None) is not { } picture || _shown != art) return;
        _art.Source = picture;
        Ui.Animate(_art, UIElement.OpacityProperty, 0.75, 260, 0);
    }
}
