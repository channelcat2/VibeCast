using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A strip of all themes along the lower edge of the home page. The highlighted one shows behind it, as large as the screen.</summary>
internal sealed class ThemePicker : Screen
{
    private const double CardWidth = 288, CardHeight = 162, Gap = 24, Side = 70;
    private readonly Action<HomeTheme> _preview, _choose;
    private readonly HomeTheme _was;
    private readonly List<(HomeTheme Theme, Border Ring, ScaleTransform Size, Border Used)> _cards = [];
    private readonly Canvas _row = new() { Height = CardHeight, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TranslateTransform _slide = new();
    private readonly TextBlock _name = Ui.Label("", 46, bold: true), _about = Ui.Label("", 24, Showcase.Soft), _follows = Ui.Label("", 21, Showcase.Soft);
    private readonly StackPanel _badges = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(260) };
    private readonly ContentControl _hint = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Focusable = false };
    private int _index;
    private bool _chosen;

    /// <param name="preview">Shows a theme for now.</param>
    /// <param name="choose">Takes it for good, and closes this.</param>
    public ThemePicker(HomeTheme now, Action<HomeTheme> preview, Action<HomeTheme> choose)
    {
        (_was, _preview, _choose) = (now, preview, choose);
        _index = Array.IndexOf(HomeTheme.All, now);
        var shade = new LinearGradientBrush(Color.FromArgb(0, 8, 9, 11), Color.FromArgb(0xE6, 8, 9, 11), 90);
        shade.GradientStops.Insert(1, new(Color.FromArgb(0x96, 8, 9, 11), 0.42));
        shade.Freeze();
        Children.Add(new System.Windows.Shapes.Rectangle { Fill = shade, Height = 560, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4000, 0, -4000, -4), IsHitTestVisible = false });
        _row.RenderTransform = _slide;
        _row.Width = HomeTheme.All.Length * (CardWidth + Gap);
        for (var i = 0; i < HomeTheme.All.Length; i++) AddCard(i, HomeTheme.All[i]);
        var words = new Grid { Children = { Ui.Stack(_name, _about.Margin(1, 4, 0, 0), _badges), _hint } };
        var all = Ui.Stack(words, _row.Margin(0, 34, 0, 0));
        (all.VerticalAlignment, all.Margin) = (VerticalAlignment.Bottom, new Thickness(Side, 0, Side, 64));
        Children.Add(all);
        _follows.VerticalAlignment = VerticalAlignment.Center;
        _wait.Tick += (_, _) => { _wait.Stop(); _preview(HomeTheme.All[_index]); };
        InHand.While(this, Hint);
        SizeChanged += (_, _) => Paint(0);
        Paint(0);
    }

    private void AddCard(int i, HomeTheme theme)
    {
        var picture = new ImageBrush(Small(theme)) { Stretch = Stretch.UniformToFill };
        picture.Freeze();
        var size = new ScaleTransform();
        var ring = new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(20), Margin = new Thickness(-7), Opacity = 0, IsHitTestVisible = false };
        var mark = MenuIcons.Draw(MenuIcons.Check, 20, Theming.OnAccent, 2.8);
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        var used = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Theming.Accent, Child = mark, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10), Visibility = theme == _was ? Visibility.Visible : Visibility.Collapsed };
        var card = new Grid
        {
            Width = CardWidth, Height = CardHeight, Cursor = Cursors.Hand, RenderTransform = size, RenderTransformOrigin = new Point(0.5, 0.5),
            Children = { new Border { Background = picture, CornerRadius = new CornerRadius(14), BorderBrush = Showcase.Glassy, BorderThickness = new Thickness(1.5) }, used, ring },
        };
        Canvas.SetLeft(card, i * (CardWidth + Gap));
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (_index == i) Choose(); else { Go(i); Sounds.Play(Cue.Move); } };
        _row.Children.Add(card);
        _cards.Add((theme, ring, size, used));
    }

    private static BitmapSource Small(HomeTheme theme)
    {
        using var s = typeof(ThemePicker).Assembly.GetManifestResourceStream($"themes/{theme.Id}.jpg")!;
        var b = new BitmapImage();
        b.BeginInit();
        (b.CacheOption, b.StreamSource) = (BitmapCacheOption.OnLoad, s);
        b.EndInit();
        b.Freeze();
        return b;
    }

    private void Go(int to)
    {
        if (to == _index) return;
        var from = _index;
        _index = to;
        Paint(Math.Sign(to - from));
        _wait.Stop();
        _wait.Start(); // Running along the strip draws none of the themes that are passed.
    }

    private void Paint(int direction)
    {
        for (var i = 0; i < _cards.Count; i++)
        {
            var on = i == _index;
            Ui.Animate(_cards[i].Ring, OpacityProperty, on ? 1 : 0, 160);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Animate(_cards[i].Size, p, on ? 1.06 : 1, 240);
        }
        var theme = HomeTheme.All[_index];
        (_name.Text, _about.Text) = (theme.Name, theme.About);
        _badges.Children.Clear();
        _badges.Children.Add(Ui.Badge(theme.Kind));
        if (theme.Follows is { } follows) { _follows.Text = "Changes with: " + follows.ToLowerInvariant()[..1] + follows[1..]; _badges.Children.Add(_follows); }
        if (ActualWidth > 0)
        {
            var room = ActualWidth - 2 * Side;
            var all = _cards.Count * (CardWidth + Gap) - Gap;
            Ui.Animate(_slide, TranslateTransform.XProperty, -Math.Clamp(_index * (CardWidth + Gap) + CardWidth / 2 - room / 2, 0, Math.Max(0, all - room)), 360);
        }
        if (direction != 0) Ui.Animate(_name, OpacityProperty, 1, 260, 0.2);
        Hint();
    }

    private void Hint() => _hint.Content = PadInHand.Style is { } style
        ? PadGlyph.Row(style, 34, ([PadButton.South], "Use theme"), ([PadButton.East], "Cancel"))
        : Ui.Label(InHand.Say("OK to use this theme.   Back to cancel."), 23, Showcase.Soft);

    private void Choose()
    {
        _wait.Stop();
        _chosen = true;
        _choose(HomeTheme.All[_index]);
    }

    public override bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Left or Nav.Right:
                var to = Math.Clamp(_index + (key == Nav.Left ? -1 : 1), 0, _cards.Count - 1);
                if (to != _index) { Go(to); Sounds.Play(Cue.Move); }
                return true;
            case Nav.Select: Sounds.Play(Cue.Select); Choose(); return true;
            case Nav.Back or Nav.Menu: return false;
            default: return true;
        }
    }

    public override void Close()
    {
        _wait.Stop();
        if (!_chosen) _preview(_was);
    }
}
