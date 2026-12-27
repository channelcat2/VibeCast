using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        foreach (var p in people.Take(shown)) Add(Faces.Of(p, size));
        if (shown == people.Count) return row;
        var more = Ui.Label($"+{people.Count - shown}", size * 0.42, bold: true);
        (more.HorizontalAlignment, more.VerticalAlignment, more.TextWrapping) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.NoWrap);
        Add(new Border { Background = Ui.PanelHigh, CornerRadius = new CornerRadius(size / 2), Child = more });
        return row;
    }

    public const string Up = "M3.500 11H7.500V20.500H3.500ZM7.500 11.500L11.500 3.500C13.300 3.500 14.300 5 14 6.600L13.300 10H18.800C20.200 10 21.100 11.200 20.800 12.500L19.400 18.700C19.100 19.800 18.200 20.500 17.100 20.500H7.500",
        Down = "M3.500 13H7.500V3.500H3.500ZM7.500 12.500L11.500 20.500C13.300 20.500 14.300 19 14 17.400L13.300 14H18.800C20.200 14 21.100 12.800 20.800 11.500L19.400 5.300C19.100 4.200 18.200 3.500 17.100 3.500H7.500",
        Poll = "M5 20V12M12 20V4M19 20V8.500";
    /// <summary>How many thumbs up and down something has. Null without any.</summary>
    public static StackPanel? Thumbs(int up, int down, double size)
    {
        if (up + down == 0) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (n, sign) in new[] { (up, Up), (down, Down) })
        {
            if (n == 0) continue;
            var count = Ui.Label($"{n}", size, bold: true);
            count.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(MenuIcons.Draw(sign, size * 1.1, Ui.Text).Margin(row.Children.Count == 0 ? 0 : 12, 0, 5, 0));
            row.Children.Add(count);
        }
        return row;
    }

    public const string Crown = "M3 8L8 12 12 5 16 12 21 8 19 18H5Z";
    private const string Wrong = "M12 5V13.5M12 18.5V18.51";
    private static readonly Brush Green = Solid(0x4C, 0xC3, 0x8A), Blue = Solid(0x6F, 0xB1, 0xF5);
    private static SolidColorBrush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

    /// <summary>The colour and the sign of how it goes for somebody. Never the colour alone, for not everybody sees it.</summary>
    public static (Brush Tone, string? Sign) Sign(string how) => how switch
    {
        PartyIs.Sync => (Green, MenuIcons.Check),
        PartyIs.Opening or PartyIs.Loading or PartyIs.Buffering or PartyIs.Ad => (Ui.Accent, MenuIcons.Clock),
        PartyIs.Off or PartyIs.Failed => (Ui.Danger, Wrong),
        PartyIs.Small => (Blue, MenuIcons.Screen),
        PartyIs.Away or PartyIs.Offline => (Ui.Dim, MenuIcons.Minus),
        _ => (Ui.Dim, null),
    };

    /// <summary>Somebody in the party, with a sign of how it goes for them. Every place that shows who is in it draws them with this.</summary>
    /// <param name="how">One of <see cref="PartyIs"/>.</param>
    public static FrameworkElement Member(Person who, double size, string how, bool host = false, bool muted = false)
    {
        var whole = size >= 80;
        var all = new Grid { Width = whole ? size * 1.24 : size + 6, Height = whole ? size * 1.34 : size + 6, Children = { whole ? Whole(who, size, how) : Faces.Of(who, size, Act(how)) } };
        // It fades after its yawn, and is there again at once.
        var dim = how == PartyIs.Offline;
        if (!whole || !Dim.TryGetValue(who.Id, out var before) || before == dim) all.Opacity = dim ? Faint : 1;
        else all.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(dim ? 1 : Faint, dim ? Faint : 1, TimeSpan.FromMilliseconds(dim ? 900 : 200)) { BeginTime = TimeSpan.FromMilliseconds(dim ? 1500 : 0), FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd });
        if (whole) Dim[who.Id] = dim;
        ((FrameworkElement)all.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)all.Children[0]).VerticalAlignment = VerticalAlignment.Center;
        var badge = Math.Max(20, size * 0.34);
        void Badge(string drawing, Brush fill, HorizontalAlignment x, VerticalAlignment y) => all.Children.Add(new Border
        {
            Width = badge, Height = badge, CornerRadius = new CornerRadius(badge / 2), Background = fill, BorderBrush = Ui.Background, BorderThickness = new Thickness(Math.Max(2, size * 0.025)), HorizontalAlignment = x, VerticalAlignment = y,
            Child = Centred(MenuIcons.Draw(drawing, badge * 0.58, Ui.OnAccent, 3.2)),
        });
        if (host) Badge(Crown, Ui.Accent, HorizontalAlignment.Left, VerticalAlignment.Top);
        if (muted) Badge(MenuIcons.Muted, Ui.Dim, HorizontalAlignment.Right, VerticalAlignment.Top);
        if (Sign(how) is { Sign: { } sign } s) Badge(sign, s.Tone, HorizontalAlignment.Right, VerticalAlignment.Bottom);
        return all;
    }

    /// <summary>What somebody's character does while it goes for them like this.</summary>
    public static AvatarAct Act(string how, bool game = false) => how switch
    {
        PartyIs.Opening or PartyIs.Loading or PartyIs.Buffering or PartyIs.Ad => AvatarAct.Wait,
        PartyIs.Sync or PartyIs.Off or PartyIs.Small => game ? AvatarAct.Play : AvatarAct.Watch,
        PartyIs.Offline => AvatarAct.Away,
        _ => AvatarAct.Idle,
    };

    private const double Faint = 0.6;
    private static readonly Dictionary<string, bool> Dim = [];
    private static readonly Dictionary<string, Avatar> Kept = [];
    private static FrameworkElement Whole(Person who, double size, string how)
    {
        // Pages build this again at each change, and it goes on where it was.
        var id = Avatar.IdOf(who.Avatar, who.Face);
        if (!Kept.TryGetValue(who.Id, out var a) || a.Id != id || a.Colour != who.Colour) Kept[who.Id] = a = new(Avatar.LookOf(who), who.Colour);
        else lock (a) a.Wear(Avatar.LookOf(who)); // It is seen to change.
        var view = new AvatarView(a, size * 1.24, size * 1.34, who.Id);
        view.Tell(v => v.Act = Act(how, (Application.Current.MainWindow as MainWindow)?.Together.Party?.Now?.Item.App == PartyItem.Game));
        return view;
    }
    private static FrameworkElement Centred(FrameworkElement e) { (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return e; }

    /// <summary>The picture of something to watch, on the colours of its app until it is there.</summary>
    public static Grid Thumb(IShell shell, PartyItem item, double wide, double high, double round, CancellationToken gone)
    {
        var look = item.App == PartyItem.Game ? shell.Plugins.Apps.FirstOrDefault(a => a.Id == item.App)?.Look : AppLook.All.FirstOrDefault(l => (l.App?.Id ?? PartyPlaces.Plex) == item.App);
        var picture = new Image { Stretch = Stretch.UniformToFill, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var clip = new RectangleGeometry(new Rect(0, 0, wide, high), round, round);
        clip.Freeze();
        var box = new Grid { Width = wide, Height = high, Clip = clip, Background = look?.Fill() ?? Ui.PanelHigh };
        if (look?.Mark(high * 0.36) is { } mark) box.Children.Add(Centred(mark));
        box.Children.Add(picture);
        Load(shell, item, picture, wide, high, gone);
        return box;
    }

    private static async void Load(IShell shell, PartyItem item, Image into, double wide, double high, CancellationToken gone)
    {
        try
        {
            BitmapSource? image = null;
            if (item.Picture is { } url && url.StartsWith("https://", StringComparison.Ordinal)) image = await ImageLoader.Web.LoadAsync(url, (int)wide * 2, gone);
            else if (item.App == PartyPlaces.Plex && await shell.Together.Find(item) is { } found && (found.Art ?? found.Thumb) is { } art)
                image = await shell.Images.LoadAsync(PlexServer.ImagePath(art, (int)wide * 2, (int)high * 2), (int)wide * 2, gone);
            if (image is null) return;
            into.Source = image;
            Ui.Animate(into, UIElement.OpacityProperty, 1, 300);
        }
        catch (Exception e) when (Errors.IsNetwork(e) || e is OperationCanceledException) { }
    }
}

/// <summary>The frame of the small picture: who is there, what is on, and the way back, which a click anywhere on it is too.</summary>
internal sealed class PartyFrame
{
    public const double Bar = 72;
    public const double Line = 3, Round = 12;

    private readonly MainWindow _window;
    private readonly OverlayWindow _overlay;
    private readonly Border _ring = new() { BorderThickness = new Thickness(Line), CornerRadius = new CornerRadius(Round), Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.Hand }; // Clear enough to look through, and still there for a click.
    private readonly Border _who = new(), _key = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = Ui.Label("", 17, Ui.Dim);
    private string _shown = "";
    private readonly Grid _all;
    private (string Key, BitmapSource Picture)? _print;

    internal Window Window => _overlay;

    public PartyFrame(MainWindow window, double wide, double high)
    {
        _window = window;
        var back = Ui.Label("Return to party", 20, bold: true);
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
        _all = new Grid { Width = wide, Height = high + Bar, Children = { _ring } };
        _overlay = new OverlayWindow(window, _all);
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
            _ => home ? Ui.Badge("Esc", 19) : null,
        };
    }

    /// <summary>What it looks like now, for moving it together with the film. Twice as fine as it is in the corner, because it grows.</summary>
    /// <returns>The key is another one whenever the picture is.</returns>
    public (string Key, BitmapSource Picture) Print(string title, double scale)
    {
        Fill(title);
        var k = Math.Min(scale * 2, 2048 / _all.Width);
        var key = FormattableString.Invariant($"{_shown} {title} {_ring.IsMouseOver} {k:0.###}");
        if (_print is { } p && p.Key == key) return p;
        _all.Measure(new Size(_all.Width, _all.Height)); // It may never have been on the screen.
        if (!_all.IsArrangeValid || !_overlay.IsVisible) _all.Arrange(new Rect(0, 0, _all.Width, _all.Height));
        _all.UpdateLayout();
        var picture = new RenderTargetBitmap((int)Math.Round(_all.Width * k), (int)Math.Round(_all.Height * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
        picture.Render(_ring);
        picture.Freeze();
        _print = (key, picture);
        return (key, picture);
    }

    public void ShowAt(Point at, double width, double height, double scale) { _overlay.ShowAt(at, width, height, scale); _overlay.Raise(); }
    public void Hide() => _overlay.Hide();
}
