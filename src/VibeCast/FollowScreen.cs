using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the host of the party looks at, by its picture and name, for those who follow. It needs neither their app nor their sign-in.</summary>
internal sealed class FollowScreen : Screen
{
    private const double Side = 90, Words = 720, Wide = 960, High = 540, Tall = 700;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly Image _back = new() { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false };
    private readonly Grid _stage = new() { Width = Wide, Height = Tall, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Side, 0) };
    private readonly Border _face = new() { Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _who = Ui.Label("", 27, Ui.Dim, maxWidth: Words - 90), _title = Ui.Label("", 62, bold: true, maxWidth: Words), _detail = Ui.Label("", 27, Ui.Dim, maxWidth: Words), _note = Ui.Label("", 22, Ui.Dim, maxWidth: Words);
    private readonly ChipRow _do = new() { Active = true, HorizontalAlignment = HorizontalAlignment.Left };
    private CancellationTokenSource _turn = new();
    private string? _shown, _chips, _pictured;
    private Mirror.ScreenView? _screen;
    /// <summary>The host's screen comes in, or word that it isn't for others right now.</summary>
    internal bool Heard => _screen is { } s && (s.There || s.Hidden);
    internal BitmapSource? Seen => _screen is { There: true } s ? s.Now : null;

    /// <summary>The page of a plugin that this lies over, because it doesn't know what the host has selected.</summary>
    public Screen? Under { get; init; }
    internal string Said => $"screen={(_screen is null ? "none" : _screen.There ? $"there {_screen.Count}" : _screen.Hidden ? "hidden" : "waiting")} {_who.Text} / {_title.Text} / {_detail.Text} / picture={_pictured}";

    public FollowScreen(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        Background = Ui.Background;
        ClipToBounds = true;
        (_title.MaxHeight, _title.TextTrimming) = (250, TextTrimming.CharacterEllipsis);
        _who.VerticalAlignment = VerticalAlignment.Center;
        var head = new StackPanel { Orientation = Orientation.Horizontal, Children = { _face, _who.Margin(18, 0, 0, 0) } };
        var words = Ui.Stack(head, _title.Margin(0, 34, 0, 0), _detail.Margin(2, 12, 0, 0), _do.Margin(-2, 40, 0, 0), _note.Margin(2, 22, 0, 0));
        (words.Width, words.HorizontalAlignment, words.VerticalAlignment, words.Margin) = (Words, HorizontalAlignment.Left, VerticalAlignment.Center, new Thickness(Side, 0, 0, 0));
        Children.Add(_back);
        Children.Add(_stage);
        Children.Add(words);
        MouseLeftButtonUp += (_, e) => { if (_screen is { There: true }) { e.Handled = true; _together.OpenPanel(); } }; // Its buttons lie under the picture.
    }

    /// <summary>Shows this, or while something is on for the party that isn't on here, what that is.</summary>
    public void Show(Browsing? sees, PartyItem? on)
    {
        if (_together.Party is not { } party) return;
        if (_together.Mirrors != _screen is not null)
        {
            if (_screen is null) Children.Add(_screen = _together.Watch(party.Id));
            else { Children.Remove(_screen); _screen.Dispose(); _screen = null; }
        }
        Buttons(on);
        var host = _together.Who(party.Host);
        var name = host?.Name ?? "The host";
        var why = on is null ? null : _together.WhyNot(on);
        var now = $"{host} {sees?.App} {sees?.Place} {sees?.Item} {sees?.Title} {sees?.Detail} {sees?.Picture} {on?.Id} {why}";
        if (now == _shown) return;
        _shown = now;
        if (host is not null) _face.Child = Faces.Of(host, 64);
        _who.Text = on is not null ? $"{name}'s party is {(on.App == PartyItem.Game ? "playing" : "watching")}" : sees is null ? $"Following {name}" : sees.App == Browsing.Home ? $"{name} is on the home page" : $"{name} is browsing {sees.Name ?? "an app"}";
        _title.Text = on?.Title ?? sees?.Title ?? (sees is null ? $"Waiting for {name}" : sees.Name ?? "Another app");
        _detail.Text = on is not null ? why ?? "" : sees is null ? "What they select appears here." : sees.Title is null ? "There is nothing to show from this page yet." : sees.Detail ?? "";
        _detail.Visibility = _detail.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Draw(on is not null ? new(on.App == PartyItem.Game ? "retro" : on.App) { Item = on.Key, Picture = on.Picture, Title = on.Title } : sees);
    }

    // ---- Its picture ----

    private Look? LookOf(Browsing b)
    {
        var id = b.App == Browsing.Home ? b.Item ?? "" : b.App;
        if (id == PlanesScreen.AppId) return PlanesScreen.Card;
        return _window.Plugins.Apps.Concat(_window.DoorApps).FirstOrDefault(a => a.Id == id || id.EndsWith("/" + a.Id, StringComparison.Ordinal))?.Look ?? AppLook.All.FirstOrDefault(l => (l.App?.Id ?? PartyPlaces.Plex) == id);
    }

    private async void Draw(Browsing? b)
    {
        _turn.Cancel();
        var gone = (_turn = new()).Token;
        _pictured = null;
        var look = b is null ? null : LookOf(b);
        BitmapSource? picture = null, front = null;
        if (b is not null)
            try
            {
                await Task.Delay(60, gone); // While the host holds a key, only where it ends is worth a picture.
                if (b.App == Browsing.Home && Tile(b.Item) is { } tile) (picture, front) = await tile.Load(1200);
                else if (b.Picture is { } url && url.StartsWith("https://", StringComparison.Ordinal)) picture = await ImageLoader.Web.LoadAsync(url, 1280, gone);
                else if (await _together.Find(b) is { } found && (found.Art ?? found.Thumb) is { } art) picture = await _window.Images.LoadAsync(PlexServer.ImagePath(art, 1280, 720), 1280, gone);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
        if (gone.IsCancellationRequested) return;
        _pictured = picture is null ? "none" : $"{picture.PixelWidth}x{picture.PixelHeight}";
        var upright = picture is not null && picture.PixelHeight > picture.PixelWidth;
        var (w, h) = upright ? (Tall * picture!.PixelWidth / picture.PixelHeight, Tall) : (Wide, High);
        var clip = new RectangleGeometry(new Rect(0, 0, w, h), 28, 28);
        clip.Freeze();
        var box = new Grid { Width = w, Height = h, Clip = clip, Background = look?.Fill() ?? Ui.PanelHigh, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (picture is null)
        {
            FrameworkElement mark = look?.Mark(High * 0.36) ?? (b?.App == "retro" ? (FrameworkElement)MenuIcons.Draw(MenuIcons.Pad, High * 0.36, Ui.Dim, 1.1) : null) ?? Ui.Logo(High * 0.36);
            (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            box.Children.Add(mark);
        }
        foreach (var layer in new[] { picture, front }) if (layer is not null) box.Children.Add(new Image { Source = layer, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        while (_stage.Children.Count > 1) _stage.Children.RemoveAt(0);
        if (_stage.Children.Count > 0) Ui.Animate(_stage.Children[0], OpacityProperty, 0, 260);
        _stage.Children.Add(box);
        Ui.Animate(box, OpacityProperty, 1, 220, 0);
        if (picture is null) { Ui.Animate(_back, OpacityProperty, 0, 300); return; }
        _back.Source = Small(picture); // Drawn large it is soft by itself, which costs nothing for each frame.
        Ui.Animate(_back, OpacityProperty, 0.26, 400);
    }

    private TileArt? Tile(string? id)
    {
        if (id is null) return null;
        if (id.Split('/') is not [var plugin, var app]) return AppLook.All.Any(l => (l.App?.Id ?? PartyPlaces.Plex) == id) ? TileArt.Own(id) : null;
        return _window.Plugins.Running.FirstOrDefault(r => r.Manifest.Id == plugin && r.Apps.Any(a => a.Id == app)) is { } from ? TileArt.In(from.Folder, app) : null;
    }

    private static BitmapSource Small(BitmapSource of)
    {
        var small = new TransformedBitmap(of, new ScaleTransform(24.0 / of.PixelWidth, 24.0 / of.PixelWidth));
        var kept = new CachedBitmap(small, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        kept.Freeze();
        return kept;
    }

    // ---- What there is to do ----

    private void Buttons(PartyItem? on)
    {
        var now = $"{_together.CanFollow} {on is not null} {InHand.With}";
        if (now == _chips) return;
        _chips = now;
        var at = _do.Index;
        _do.Clear();
        if (on is not null) _do.Add("Return to party", _together.Go);
        if (_together.CanFollow) _do.Add("Stop following", () => _together.Follow(false));
        _do.Add("Party", _together.OpenPanel);
        _do.Focus(Math.Min(at, _do.Children.Count - 1));
        _note.Text = _together.CanFollow ? "Back also stops following." : "The host has locked the party. You can leave it at any time.";
    }

    public override bool OnNav(Nav key)
    {
        if (_screen is not { There: true }) return _do.OnNav(key);
        if (key is Nav.Menu or Nav.Back) return false; // The menu has one's own settings.
        if (key == Nav.Select) _together.OpenPanel();
        return true;
    }
    public override void Close() { _turn.Cancel(); _screen?.Dispose(); _screen = null; }
}

/// <summary>Says over the page of an app that it follows the host, and leads out of that with the mouse.</summary>
internal sealed class FollowBar
{
    private const double High = 62;

    private readonly MainWindow _window;
    private readonly Together _together;
    private readonly OverlayWindow _overlay;
    private readonly StackPanel _all = new() { Orientation = Orientation.Horizontal };
    private string _shown = "";
    private double _wide;

    public bool IsOpen { get; private set; }
    internal Window Window => _overlay;

    public FollowBar(MainWindow window, Together together)
    {
        (_window, _together) = (window, together);
        _overlay = new OverlayWindow(window, new Border
        {
            Background = Ui.Background, BorderBrush = Ui.PanelHigh, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(High / 2), Padding = new Thickness(8, 0, 8, 0), Child = _all,
        });
    }

    public void Open()
    {
        if (_together.Party is not { } party || _together.Who(party.Host) is not { } host) return;
        var now = $"{host} {_together.Locked} {InHand.With} {InHand.Pad}";
        if (now != _shown) Fill(host, now);
        else if (IsOpen) return;
        IsOpen = true;
        Reposition();
    }

    private void Fill(Person host, string now)
    {
        _shown = now;
        _all.Children.Clear();
        _all.Children.Add(new Border { Width = 44, Height = 44, Child = Faces.Of(host, 44), VerticalAlignment = VerticalAlignment.Center });
        void Word(string text, Brush ink, double before)
        {
            var t = Ui.Label(text, 21, ink, true).Margin(before, 0, 0, 0);
            (t.TextWrapping, t.VerticalAlignment) = (TextWrapping.NoWrap, VerticalAlignment.Center);
            _all.Children.Add(t);
        }
        Word(_together.Locked ? $"Locked to {host.Name}" : $"Following {host.Name}", Ui.Text, 12);
        void Button(string label, Action does)
        {
            var b = new Border { Background = Ui.PanelHigh, CornerRadius = new CornerRadius(19), Height = 38, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            var t = Ui.Label(label, 19, Ui.Text, true);
            (t.TextWrapping, t.VerticalAlignment, b.Child) = (TextWrapping.NoWrap, VerticalAlignment.Center, t);
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; does(); };
            _all.Children.Add(b);
        }
        if (!_together.Locked) Button(InHand.Name(Nav.Back) is { } back ? $"Stop ({back})" : "Stop", () => _together.Follow(false));
        Button("Party", _together.OpenPanel);
        _all.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _wide = _all.DesiredSize.Width + 28;
    }

    public void Reposition()
    {
        if (!IsOpen) return;
        var (s, view) = (_window.UiScale, _window.Frame);
        _overlay.ShowAt(_window.PointAt(view.Left + (view.Width - _wide * s) / 2, view.Bottom - (High + 14) * s), _wide * s, High * s, s);
        _overlay.Raise();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _overlay.Vanish(200);
    }
}
