using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// What is seen in place of a streaming app whose page doesn't load: which app it is, what is wrong in one sentence, and what one can do. It fades in,
/// changes its words gently when more is known, and the page fades in over it once it loads again.
/// </summary>
internal sealed class TroubleScreen : Grid
{
    private const int In = 420, Change = 160;
    private readonly Image _before = new() { Stretch = Stretch.Fill, IsHitTestVisible = false }, _page = new() { Stretch = Stretch.Fill, IsHitTestVisible = false, Opacity = 0 };
    private readonly LookBorder _tile = new() { Width = 156, Height = 156, CornerRadius = new CornerRadius(38), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly System.Windows.Shapes.Rectangle _glow = new() { Opacity = 0, IsHitTestVisible = false };
    private readonly TextBlock _title = Ui.Label("", 46, bold: true, maxWidth: 1300), _text = Ui.Label("", 26, Theming.Dim, maxWidth: 1100), _next = Ui.Label("", 21, Theming.Dim, maxWidth: 1100), _known = Ui.Label("", 20, Theming.Dim, maxWidth: 1000);
    private readonly ChipRow _chips = new() { HorizontalAlignment = HorizontalAlignment.Center, Active = true, HoverFocus = true };
    private readonly Border _details;
    private readonly StackPanel _words, _all;
    private int _turn;

    public event Action? TryAgain, Home;

    public TroubleScreen()
    {
        Background = Theming.Ground;
        Visibility = Visibility.Collapsed;
        ClipToBounds = true;
        foreach (var t in new[] { _title, _text, _next }) (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
        _known.LineHeight = 31;
        _details = new LookBorder
        {
            CornerRadius = new CornerRadius(18), Background = Theming.Panel, Padding = new Thickness(30, 22, 30, 24), HorizontalAlignment = HorizontalAlignment.Center, Child = _known,
            Visibility = Visibility.Collapsed,
        };
        _chips.Add("Try again", () => TryAgain?.Invoke()).Icon(MenuIcons.Reload);
        _chips.Add("Home", () => Home?.Invoke()).Icon(MenuIcons.Home);
        _chips.Add("Details", ShowDetails).Icon(MenuIcons.About);
        ((Chip)_chips.Children[^1]).Margin = default;
        _words = Ui.Stack(_title, _text.Margin(0, 14, 0, 0));
        _all = Ui.Stack(_tile, _words.Margin(0, 38, 0, 0), _chips.Margin(0, 42, 0, 0), _next.Margin(0, 30, 0, 0), _details.Margin(0, 28, 0, 0));
        (_all.VerticalAlignment, _all.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
        foreach (var e in new UIElement[] { _glow, _all, _before, _page }) Children.Add(e);
    }

    /// <summary>The page is on its way in, so there is nothing to choose any more.</summary>
    private bool _leaves;

    /// <summary>Comes into sight for this app.</summary>
    /// <param name="before">What was on the screen until now, which fades into this. Null when nothing was.</param>
    /// <param name="over">Something else is behind it still, so all of it fades in.</param>
    /// <returns>Done when nothing behind it is seen any more.</returns>
    public Task Enter(WebApp app, ImageSource? before, bool over)
    {
        var look = AppLook.All.First(l => l.App == app);
        _turn++;
        _leaves = false;
        _tile.Background = look.Fill();
        _tile.Child = look.Mark(86);
        var glow = new RadialGradientBrush(Color.FromArgb(0x4C, look.Bright.R, look.Bright.G, look.Bright.B), Color.FromArgb(0, look.Bright.R, look.Bright.G, look.Bright.B)) { Center = new(0.5, 0.3), GradientOrigin = new(0.5, 0.3), RadiusX = 0.55, RadiusY = 0.7 };
        glow.Freeze();
        _glow.Fill = glow;
        _details.Visibility = Visibility.Collapsed;
        _chips.Focus(0);
        Clear(_page);
        Clear(_before);
        _before.Source = before;
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        Visibility = Visibility.Visible;
        if (over) Ui.Animate(this, OpacityProperty, 1, 300, 0);
        if (before is not null) Ui.Animate(_before, OpacityProperty, 0, In, 1);
        Ui.Move(_glow, OpacityProperty, 1, 900, from: 0);
        var at = 0;
        foreach (FrameworkElement e in _all.Children)
        {
            var rise = new TranslateTransform();
            e.RenderTransform = rise;
            Ui.Move(e, OpacityProperty, 1, In, at, from: 0);
            Ui.Move(rise, TranslateTransform.YProperty, 0, In, at, from: 26);
            at += 55;
        }
        return Task.Delay(over ? 320 : 0);
    }

    private static void Clear(Image image)
    {
        image.BeginAnimation(OpacityProperty, null);
        (image.Opacity, image.Source) = (0, null);
    }

    /// <summary>Says what is wrong. Other words than before take their place softly.</summary>
    public async void Say(string title, string text, string details)
    {
        _known.Text = details;
        if (_title.Text == title && _text.Text == text) return;
        var turn = _turn;
        if (_title.Text.Length > 0 && IsVisible && _words.Opacity > 0.5)
        {
            Ui.Animate(_words, OpacityProperty, 0, Change);
            await Task.Delay(Change);
            if (turn != _turn) return;
            Ui.Animate(_words, OpacityProperty, 1, Change * 2);
        }
        (_title.Text, _text.Text) = (title, text);
    }

    /// <summary>The line about what happens next.</summary>
    public string Next { get => _next.Text; set { if (_next.Text != value) _next.Text = value; } }

    private void ShowDetails()
    {
        var on = _details.Visibility != Visibility.Visible;
        _details.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ((Chip)_chips.Children[^1]).Label = on ? "Hide details" : "Details";
        if (on) Ui.Animate(_details, OpacityProperty, 1, 260, 0);
    }

    public void OnNav(Nav key)
    {
        if (_leaves) return;
        if (key == Nav.Select) Sounds.Play(Cue.Select);
        _chips.OnNav(key);
    }

    /// <summary>The page has loaded, and its picture fades in over this. The page itself then takes the place of the picture.</summary>
    public async Task Give(ImageSource? page)
    {
        _leaves = true;
        if (page is null) { Ui.Animate(_all, OpacityProperty, 0, 220); await Task.Delay(230); return; }
        _page.Source = page;
        Ui.Animate(_page, OpacityProperty, 1, 360, 0);
        await Task.Delay(380);
    }

    public void Leave()
    {
        _turn++;
        Visibility = Visibility.Collapsed;
        Clear(_page);
        Clear(_before);
        _all.BeginAnimation(OpacityProperty, null);
        _title.Text = _text.Text = _next.Text = _known.Text = "";
        ((Chip)_chips.Children[^1]).Label = "Details";
    }

#if DEBUG
    internal string Describe() => $"\"{_title.Text}\" | {_text.Text} | {Next} | chosen {((Chip)_chips.Children[_chips.Index]).Label}{(_details.IsVisible ? " | " + _known.Text.Replace("\n", "; ") : "")}";
#endif
}
