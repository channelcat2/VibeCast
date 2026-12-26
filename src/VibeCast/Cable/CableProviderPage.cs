using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Where one chooses the TV provider, and whether its channels have commercials. The one in focus is shown on a set of its time, with a little of what its channels have.
/// Choosing it goes into that set, and coming back comes out of it.
/// </summary>
internal sealed class CableProviderPage : Grid
{
    private const double Side = 70, CardWide = 285, CardHigh = 196, CardGap = 14, CardsTop = 738, SetLeft = 884, SetTop = 28;
    private const int ZoomMs = 620, FadeMs = 170, Pills = 6;
    private static readonly (CableBreaks Kind, string Name, string Help)[] Kinds =
    [
        (CableBreaks.Off, "Off", "Programs follow each other closely, without commercials."),
        (CableBreaks.Short, "Short breaks", "A short break now and then, with commercials that fit the channel and its time."),
        (CableBreaks.Real, "Like real TV", "A 22 minute episode takes half an hour, and many networks begin on the hour and the half hour."),
    ];

    private readonly ImageLoader _images;
    private readonly Action<string, CableBreaks> _chosen;
    private readonly Action<bool> _gone;
    private readonly string? _used;
    private readonly Grid _behind = new(), _stage = new() { IsHitTestVisible = true }, _rest = new();
    private readonly System.Windows.Shapes.Rectangle _cover = new() { Fill = Ui.Background, Opacity = 0, IsHitTestVisible = false };
    private readonly Canvas _row = new() { Width = Middle.Width - 2 * Side, Height = CardHigh, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Side, CardsTop, 0, 0) };
    private readonly Card[] _cards;
    private readonly Border[] _chips;
    private readonly StackPanel _words = new() { Width = 800, Margin = new Thickness(Side, 172, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _help = Ui.Label("", 20, Showcase.Soft, maxWidth: 760), _press = Ui.Label("", 21, bold: true);
    private readonly IReadOnlyList<CableChannel>?[] _channels = new IReadOnlyList<CableChannel>?[CableProvider.All.Count];
    private CableSet? _set;
    private CableBreaks _breaks;
    private int _card, _chip;
    private bool _below, _leaving, _closed;

    /// <param name="used">The provider in use, or null when one chooses for the first time.</param>
    /// <param name="chosen">At once, with the provider and the commercials that were chosen, so that its channels can be read meanwhile.</param>
    /// <param name="gone">Once the page has gone into the set. True when something was chosen.</param>
    /// <param name="fromChannels">It was opened from the guide, and comes out of the set.</param>
    public CableProviderPage(string? used, CableBreaks breaks, ImageLoader images, bool fromChannels, Action<string, CableBreaks> chosen, Action<bool> gone)
    {
        (_used, _breaks, _images, _chosen, _gone) = (used, breaks, images, chosen, gone);
        _card = Math.Max(0, CableProvider.All.ToList().FindIndex(p => p.Id == used));
        _chip = (int)breaks;
        _cards = [.. CableProvider.All.Select((p, i) => new Card(p, p.Id == used))];
        for (var i = 0; i < _cards.Length; i++)
        {
            var at = i;
            Canvas.SetLeft(_cards[i], i * (CardWide + CardGap));
            Clicks(_cards[i], () => { if (!_below && _card == at) { Choose(); return; } (_below, _card) = (false, at); Sounds.Play(Cue.Move); Paint(); });
            _row.Children.Add(_cards[i]);
        }
        _chips = [.. Kinds.Select((k, i) => Clicks(Chip(CableIcons.Of(k.Kind), k.Name), () => { (_below, _chip) = (true, i); Take(); }))];
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Height = 58, Margin = new Thickness(Side, 968, 0, 0) };
        line.Children.Add(MenuIcons.Draw(CableIcons.Horn, 32, Ui.Text).Margin(4, 0, 12, 0));
        var word = Ui.Label("Commercials", 25, bold: true).Margin(0, 0, 24, 3);
        word.VerticalAlignment = _help.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(word);
        foreach (var c in _chips) line.Children.Add(c);
        line.Children.Add(_help.Margin(14, 0, 0, 2));
        var head = Ui.Stack(Ui.Label("Choose your TV provider", 44, bold: true), Ui.Label("Each makes its own channels from your library. Change it any time in the menu.", 21, Showcase.Soft, maxWidth: 800).Margin(0, 4, 0, 0)).Margin(Side, 38, 0, 0);
        (head.HorizontalAlignment, head.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        foreach (var e in new UIElement[] { head, _words, _row, line }) _rest.Children.Add(e);
        Background = Ui.Background;
        foreach (var e in new UIElement[] { _behind, _stage, _rest, _cover }) Children.Add(e);
        InHand.While(this, () => _press.Text = InHand.Say("Press OK to choose"));
        IsVisibleChanged += (_, _) => { if (_set is not null) _set.Plays = IsVisible && !_leaving; };
        Paint(true);
        Enter(fromChannels);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Middle.BesideProperty && _cover is not null) _cover.Margin = new Thickness(-(double)e.NewValue, 0, -(double)e.NewValue, 0);
    }

    private static T Clicks<T>(T b, Action act) where T : FrameworkElement
    {
        b.Cursor = Cursors.Hand;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
        return b;
    }

    private static Border Chip(string icon, string name)
    {
        var text = Ui.Label(name, 22, bold: true).Margin(0, 0, 0, 3);
        text.VerticalAlignment = VerticalAlignment.Center;
        return new()
        {
            CornerRadius = new CornerRadius(26), Padding = new Thickness(18, 6, 24, 6), Margin = new Thickness(0, 0, 12, 0), BorderThickness = new Thickness(3),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { MenuIcons.Draw(icon, 25, Ui.Text, 2.1).Margin(0, 0, 10, 0), text } },
        };
    }

    /// <summary>What each would have with this library.</summary>
    public async void Count(CableGuide guide)
    {
        // The one in focus first, which one is looking at.
        foreach (var i in Enumerable.Range(0, _channels.Length).OrderBy(i => i == _card ? 0 : 1))
        {
            try { _channels[i] = await guide.ChannelsOf(CableProvider.All[i].Id, DateTime.UtcNow); }
            catch (Exception e) when (Errors.IsNetwork(e)) { return; }
            if (_closed) return;
            if (i == _card) { Tell(); Fill(); }
        }
    }

    // ---- The one in focus ----

    private void Paint(bool first = false)
    {
        for (var i = 0; i < _cards.Length; i++) _cards[i].Mark(i == _card, !_below && i == _card);
        for (var i = 0; i < _chips.Length; i++)
        {
            var set = (int)_breaks == i;
            _chips[i].Background = set ? Ui.Accent : Ui.PanelHigh;
            var inside = (StackPanel)_chips[i].Child;
            ((System.Windows.Shapes.Path)inside.Children[0]).Stroke = ((TextBlock)inside.Children[1]).Foreground = set ? Ui.OnAccent : Ui.Text;
            _chips[i].BorderBrush = _below && i == _chip ? Ui.Text : Brushes.Transparent;
        }
        _help.Text = Kinds[_below ? _chip : (int)_breaks].Help + ((_below ? Kinds[_chip].Kind : _breaks) == CableBreaks.Off ? "" : " They come from YouTube.");
        if (_set?.Provider == Provider) return;

        // Its set comes in from where one is going, and the one before makes way.
        var from = _set is null ? 0 : CableProvider.All.ToList().IndexOf(_set.Provider) < _card ? 1 : -1;
        while (_stage.Children.Count > 1) _stage.Children.RemoveAt(0);
        if (_set is { } old)
        {
            old.Close();
            Ui.Animate(old, OpacityProperty, 0, 160);
            Ui.Animate(old.Slide, TranslateTransform.XProperty, -130 * from, 200);
        }
        var fresh = _set = new CableSet(Provider, _images) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(SetLeft, SetTop, 0, 0) };
        Clicks(fresh, Choose);
        _stage.Children.Add(fresh);
        if (!first)
        {
            Ui.Animate(fresh, OpacityProperty, 1, 240, 0);
            Ui.Animate(fresh.Slide, TranslateTransform.XProperty, 0, 420, 170 * from);
        }
        fresh.Plays = true;
        while (_behind.Children.Count > 1) _behind.Children.RemoveAt(0);
        var pattern = new CableDrawing(Middle.Width, 1080) { Drawing = CableArt.PatternOf(Provider), IsHitTestVisible = false };
        _behind.Children.Add(pattern);
        if (!first) Ui.Animate(pattern, OpacityProperty, 1, 380, 0);
        Tell();
        Ui.Animate(_words, OpacityProperty, 1, 260, first ? null : 0.1);
        Fill();
    }

    private CableProvider Provider => CableProvider.All[_card];

    private void Tell()
    {
        var p = Provider;
        var accent = CableArt.Ink(0xFF000000 | p.Colors.Accent);
        var how = CableArt.Letters(p.Id);
        var name = Ui.Label(how.Capitals ? p.Name.ToUpperInvariant() : p.Name, how.Size);
        (name.FontFamily, name.FontWeight, name.FontStyle, name.TextWrapping, name.VerticalAlignment) = (how.Font, how.Weight, how.Style, TextWrapping.NoWrap, VerticalAlignment.Center);
        var years = new Border { BorderBrush = accent, BorderThickness = new Thickness(2.5), CornerRadius = new CornerRadius(19), Padding = new Thickness(18, 3, 18, 6), HorizontalAlignment = HorizontalAlignment.Left, Child = Ui.Label(p.Years, 21, accent, true) };
        (_press.Parent as Panel)?.Children.Remove(_press);
        _press.VerticalAlignment = years.VerticalAlignment = VerticalAlignment.Center;
        _words.Children.Clear();
        // Wide names become a little smaller, never cut.
        _words.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Height = 124, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { CableDrawing.Emblem(p.Id, 120).Margin(0, 0, 26, 0), name } } });
        _words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { years, _press.Margin(22, 0, 0, 2) } }.Margin(0, 20, 0, 0));
        _words.Children.Add(Ui.Label(p.About, 25, maxWidth: 780).Margin(0, 18, 0, 0));
        if (_channels[_card] is not { } all) return;
        if (all.Count == 0) { _words.Children.Add(Ui.Label("Nothing in your library fits this provider.", 23, Showcase.Soft).Margin(0, 24, 0, 0)); return; }
        _words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { MenuIcons.Draw(CableIcons.Tv, 30, accent, 2.1).Margin(0, 0, 12, 0), Ui.Label($"{all.Count} {(all.Count == 1 ? "channel" : "channels")} from your library", 24, bold: true) } }.Margin(0, 24, 0, 12));
        var pills = new WrapPanel { MaxHeight = 116, ClipToBounds = true };
        foreach (var c in Some(all, Pills))
        {
            var label = Ui.Label(c.Name, 20, maxWidth: 250).Margin(0, 0, 0, 2);
            label.TextWrapping = TextWrapping.NoWrap;
            pills.Children.Add(new Border { Background = Showcase.Glassy, CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 8, 17, 9), Margin = new Thickness(0, 0, 10, 10), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { MenuIcons.Draw(CableIcons.Of(c), 23, accent, 2).Margin(0, 0, 10, 0), label } } });
        }
        _words.Children.Add(pills);
    }

    /// <summary>Some from all over the list, not only the first ones.</summary>
    private static IEnumerable<CableChannel> Some(IReadOnlyList<CableChannel> all, int many) => Enumerable.Range(0, Math.Min(many, all.Count)).Select(n => all[n * all.Count / Math.Min(many, all.Count)]);

    /// <summary>A title of some of its channels for the set, none of them twice.</summary>
    private void Fill()
    {
        if (_channels[_card] is not { Count: > 0 } all || _set is null) return;
        var (seen, day) = (new HashSet<string>(), Cable.DayOf(DateTime.UtcNow));
        List<(CableChannel, PlexItem)> on = [];
        foreach (var c in Some(all, 12))
        {
            var with = c.Titles.Where(t => t.Art is not null && !seen.Contains(t.RatingKey)).ToList();
            if (with.Count == 0 || on.Count == 8) continue;
            var t = with[(day + c.Number) % with.Count];
            seen.Add(t.RatingKey);
            on.Add((c, t));
        }
        _set.Show(on);
    }

    // ---- Into the set and out of it ----

    private double Beside => (double)GetValue(Middle.BesideProperty);

    /// <summary>So large that its screen covers the window, and where the middle of that must go.</summary>
    private (double Scale, double X, double Y) Covering()
    {
        var s = _set!.Screen;
        var scale = Math.Max((Middle.Width + 2 * Beside) / s.Width, 1080 / s.Height) * 1.16; // The corners are round.
        return (scale, Middle.Width / 2 - (SetLeft + s.X + s.Width / 2), 540 - (SetTop + s.Y + s.Height / 2));
    }

    private void Zoom(bool into, int ms)
    {
        var (scale, x, y) = Covering();
        var set = _set!;
        set.RenderTransformOrigin = new((set.Screen.X + set.Screen.Width / 2) / CableArt.Wide, (set.Screen.Y + set.Screen.Height / 2) / CableArt.High);
        var ease = new CubicEase { EasingMode = into ? EasingMode.EaseIn : EasingMode.EaseOut };
        foreach (var (what, property, far, near) in new[] { ((Animatable)set.Size, ScaleTransform.ScaleXProperty, scale, 1.0), (set.Size, ScaleTransform.ScaleYProperty, scale, 1), (set.Slide, TranslateTransform.XProperty, x, 0), (set.Slide, TranslateTransform.YProperty, y, 0) })
            what.BeginAnimation(property, new DoubleAnimation(into ? near : far, into ? far : near, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
    }

    private void Enter(bool fromChannels)
    {
        if (!fromChannels)
        {
            Ui.Animate(this, OpacityProperty, 1, 300, 0);
            for (var i = 0; i < _cards.Length; i++) _cards[i].Rise(120 + i * 45);
            return;
        }
        _cover.Opacity = 1;
        Loaded += (_, _) =>
        {
            Zoom(false, ZoomMs);
            _set!.Snow(300);
            Ui.Animate(_cover, OpacityProperty, 0, FadeMs, 1);
            Ui.Move(_rest, OpacityProperty, 1, 280, 300, from: 0);
            for (var i = 0; i < _cards.Length; i++) _cards[i].Rise(300 + i * 40);
        };
    }

    private void Take() { _breaks = Kinds[_chip].Kind; Sounds.Play(Cue.Select); Paint(); }

    private void Choose()
    {
        if (_leaving) return;
        Sounds.Play(Cue.Select);
        _chosen(Provider.Id, _breaks);
        Leave(true);
    }

    /// <summary>Goes into the set, where the channels are. Without a choice it is the set of the provider in use.</summary>
    public async void Leave(bool chosen)
    {
        if (_leaving) return;
        if (!chosen && Provider.Id != _used) { (_card, _below) = (Math.Max(0, CableProvider.All.ToList().FindIndex(p => p.Id == _used)), false); Paint(); }
        _leaving = true;
        IsHitTestVisible = false;
        _set!.Snow(ZoomMs + 200);
        Zoom(true, ZoomMs);
        Ui.Animate(_rest, OpacityProperty, 0, 200);
        Ui.Move(_cover, OpacityProperty, 1, FadeMs, ZoomMs - FadeMs + 40, from: 0);
        await Task.Delay(ZoomMs + 60);
        if (_closed) return;
        Close();
        _gone(chosen);
    }

    public void Close()
    {
        _closed = true;
        _set?.Close();
    }

    /// <returns>False for Back, which leaves it.</returns>
    public bool OnNav(Nav key)
    {
        if (_leaving) return true;
        var was = (_card, _chip, _below);
        switch (key)
        {
            case Nav.Left: if (_below) _chip = Math.Max(0, _chip - 1); else _card = Math.Max(0, _card - 1); break;
            case Nav.Right: if (_below) _chip = Math.Min(_chips.Length - 1, _chip + 1); else _card = Math.Min(_cards.Length - 1, _card + 1); break;
            case Nav.Up: _below = false; break;
            case Nav.Down: if (!_below) (_below, _chip) = (true, (int)_breaks); break;
            case Nav.Select or Nav.Play or Nav.PlayPause: if (_below) Take(); else Choose(); return true;
            default: return false;
        }
        if (was != (_card, _chip, _below)) { Sounds.Play(Cue.Move); Paint(); }
        return true;
    }

    internal string Describe() => $"providers card={Provider.Id} below={_below} chip={_chip} breaks={_breaks} leaving={_leaving} set=[{_set?.Describe()}] [{string.Join(" | ", _channels.Select(c => c?.Count))}]";

    /// <summary>One provider in the row, with its emblem.</summary>
    private sealed class Card : Grid
    {
        private readonly Border _box;
        private readonly TranslateTransform _lift = new();
        private readonly ScaleTransform _size = new(1, 1), _pop = new(1, 1);
        private readonly RotateTransform _turn = new();
        private readonly Brush _accent;
        private readonly System.Windows.Shapes.Rectangle _glow;
        private bool? _here;

        public Card(CableProvider p, bool used)
        {
            (Width, Height) = (CardWide, CardHigh);
            _accent = CableArt.Ink(0xFF000000 | p.Colors.Accent);
            var emblem = CableDrawing.Emblem(p.Id, 104);
            (emblem.HorizontalAlignment, emblem.RenderTransformOrigin, emblem.RenderTransform) = (HorizontalAlignment.Center, new(0.5, 0.5), new TransformGroup { Children = { _pop, _turn } });
            var (name, years) = (Ui.Label(p.Name, 25, bold: true), Ui.Label(p.Years, 18, Showcase.Soft));
            name.HorizontalAlignment = years.HorizontalAlignment = HorizontalAlignment.Center;
            var inside = new Grid { Children = { Ui.Stack(emblem.Margin(0, 10, 0, 6), name, years) } };
            if (used) inside.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = _accent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0), Child = Centred(MenuIcons.Draw(MenuIcons.Check, 21, Ui.OnAccent, 3)) });
            _box = new Border { CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(4), Background = new LinearGradientBrush(CableArt.Tint(0xFF000000 | p.Colors.Films), CableArt.Tint(0xFF000000 | p.Colors.Series), 35), Child = inside };
            var light = CableArt.Tint(p.Colors.Accent);
            _glow = new() { Margin = new Thickness(-46), Opacity = 0, IsHitTestVisible = false, Fill = new RadialGradientBrush(Color.FromArgb(0x90, light.R, light.G, light.B), Color.FromArgb(0, light.R, light.G, light.B)) };
            Children.Add(_glow);
            Children.Add(_box);
            (RenderTransformOrigin, RenderTransform) = (new(0.5, 1), new TransformGroup { Children = { _size, _lift } });
        }

        private static FrameworkElement Centred(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Center; return e; }

        /// <param name="shown">Its set is on the page.</param>
        /// <param name="here">It has the focus as well.</param>
        public void Mark(bool shown, bool here)
        {
            _box.BorderBrush = here ? _accent : shown ? Showcase.Soft : Showcase.Glassy;
            Opacity = shown ? 1 : 0.8;
            if (_here == here) return;
            var first = _here is null;
            _here = here;
            SetZIndex(this, here ? 1 : 0);
            Ui.Animate(_size, ScaleTransform.ScaleXProperty, here ? 1.05 : 1, 220);
            Ui.Animate(_size, ScaleTransform.ScaleYProperty, here ? 1.05 : 1, 220);
            Ui.Animate(_glow, OpacityProperty, here ? 1 : 0, 260);
            if (!here || first) { Pop(1, 0, 180); return; }
            Pop(1.12, 0, 420, 0.72, -14);
        }

        private void Pop(double to, double turn, int ms, double? from = null, double? turnFrom = null)
        {
            var ease = from is null ? null : new BackEase { Amplitude = 0.9, EasingMode = EasingMode.EaseOut };
            Ui.Move(_pop, ScaleTransform.ScaleXProperty, to, ms, from: from, ease: ease);
            Ui.Move(_pop, ScaleTransform.ScaleYProperty, to, ms, from: from, ease: ease);
            Ui.Move(_turn, RotateTransform.AngleProperty, turn, ms, from: turnFrom, ease: ease);
        }

        public void Rise(int after) => Ui.Move(_lift, TranslateTransform.YProperty, 0, 420, after, from: 300);
    }
}
