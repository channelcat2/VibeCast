using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Where one chooses the TV provider, and whether its channels have commercials.</summary>
internal sealed class CableProviderPage : Grid
{
    private const int Across = 3;
    private const double Wide = 560, High = 300, Gap = 26;
    private static readonly (CableBreaks Kind, string Name, string Help)[] Kinds =
    [
        (CableBreaks.Off, "Off", "Programs follow each other closely, without commercials."),
        (CableBreaks.Short, "Short breaks", "A short break now and then, with commercials that fit the channel and its time."),
        (CableBreaks.Real, "Like real TV", "A 22 minute episode takes half an hour, with as many commercials as there were. Many networks begin on the hour and the half hour, as they did."),
    ];

    private readonly Border[] _cards, _chips;
    private readonly TextBlock[] _counts;
    private readonly TextBlock _help = Ui.Label("", 21, Showcase.Soft);
    private readonly Action<string, CableBreaks> _done;
    private CableBreaks _breaks;
    private int _card, _chip;
    private bool _below;

    /// <param name="done">The provider and the commercials that were chosen.</param>
    public CableProviderPage(string? provider, CableBreaks breaks, Action<string, CableBreaks> done)
    {
        (_done, _breaks) = (done, breaks);
        _card = Math.Max(0, CableProvider.All.ToList().FindIndex(p => p.Id == provider));
        _chip = (int)breaks;
        _counts = [.. CableProvider.All.Select(_ => Ui.Label("", 18, Showcase.Soft, maxWidth: Wide - 60))];
        _cards = [.. CableProvider.All.Select(Card)];
        _chips = [.. Kinds.Select((k, i) => Clicks(new Border { CornerRadius = new CornerRadius(24), Padding = new Thickness(26, 10, 26, 12), Margin = new Thickness(0, 0, 14, 0), BorderThickness = new Thickness(3), Child = Ui.Label(k.Name, 23, bold: true) }, () => { (_below, _chip) = (true, i); Take(); }))];
        var cards = new WrapPanel { Width = Across * (Wide + Gap), Margin = new Thickness(0, 34, 0, 0) };
        foreach (var c in _cards) cards.Children.Add(c);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 12) };
        var word = Ui.Label("Commercials", 26, bold: true).Margin(0, 0, 28, 0);
        word.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(word);
        foreach (var c in _chips) line.Children.Add(c);
        var all = Ui.Stack(Ui.Label("Choose your TV provider", 48, bold: true), Ui.Label("Each has its own channels and schedule, made from your library. You can change it at any time in the menu of the guide.", 23, Showcase.Soft).Margin(0, 6, 0, 0), cards, line, _help);
        (all.HorizontalAlignment, all.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(all);
        Paint();
    }

    private static Border Clicks(Border b, Action act)
    {
        b.Cursor = Cursors.Hand;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; act(); };
        return b;
    }

    private static Color Of(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private Border Card(CableProvider p, int index)
    {
        var accent = new SolidColorBrush(Of(p.Colors.Accent));
        var stripes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        for (var i = 0; i < 3; i++) stripes.Children.Add(new Border { Width = 58 - i * 16, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 7, 0), Background = accent, Opacity = 1 - i * 0.3 });
        var about = Ui.Label(p.About, 20, maxWidth: Wide - 60).Margin(0, 10, 0, 0);
        var words = Ui.Stack(stripes, Ui.Label(p.Name, 34, bold: true), Ui.Label(p.Years, 20, accent, true), about);
        var count = _counts[index];
        (count.VerticalAlignment, count.MaxHeight) = (VerticalAlignment.Bottom, 50);
        return Clicks(new Border
        {
            Width = Wide, Height = High, Margin = new Thickness(0, 0, Gap, Gap), Padding = new Thickness(27, 22, 27, 18), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(4), RenderTransformOrigin = new(0.5, 0.5),
            Background = new LinearGradientBrush(Of(p.Colors.Films), Of(p.Colors.Series), 35), Child = new Grid { Children = { words, count } },
        }, () => { (_below, _card) = (false, index); Paint(); Choose(); });
    }

    /// <summary>What each would have with this library.</summary>
    public async void Count(CableGuide guide)
    {
        for (var i = 0; i < _counts.Length; i++)
        {
            IReadOnlyList<CableChannel> all;
            try { all = await guide.ChannelsOf(CableProvider.All[i].Id, DateTime.UtcNow); }
            catch (Exception e) when (Errors.IsNetwork(e)) { return; }
            // Those from all over its list, not only the first ones.
            var some = Enumerable.Range(0, Math.Min(5, all.Count)).Select(n => all[n * all.Count / Math.Min(5, all.Count)].Name);
            _counts[i].Text = all.Count == 0 ? "Nothing in your library fits" : $"{all.Count} {(all.Count == 1 ? "channel" : "channels")}: {string.Join(", ", some)}{(all.Count > 5 ? " …" : "")}";
        }
    }

    private void Paint()
    {
        for (var i = 0; i < _cards.Length; i++)
        {
            var here = !_below && i == _card;
            _cards[i].BorderBrush = here ? new SolidColorBrush(Of(CableProvider.All[i].Colors.Accent)) : Brushes.Transparent;
            _cards[i].Opacity = here || _below && i == _card ? 1 : 0.72;
        }
        for (var i = 0; i < _chips.Length; i++)
        {
            var set = (int)_breaks == i;
            _chips[i].Background = set ? Ui.Accent : Ui.PanelHigh;
            ((TextBlock)_chips[i].Child).Foreground = set ? Ui.OnAccent : Ui.Text;
            _chips[i].BorderBrush = _below && i == _chip ? Ui.Text : Brushes.Transparent;
        }
        _help.Text = Kinds[_below ? _chip : (int)_breaks].Help + ((_below ? Kinds[_chip].Kind : _breaks) == CableBreaks.Off ? "" : " They come from YouTube.");
    }

    private void Take() { _breaks = Kinds[_chip].Kind; Paint(); }
    private void Choose() => _done(CableProvider.All[_card].Id, _breaks);

    /// <returns>False for Back, which leaves it.</returns>
    public bool OnNav(Nav key)
    {
        var was = (_card, _chip, _below);
        switch (key)
        {
            case Nav.Left: if (_below) _chip = Math.Max(0, _chip - 1); else _card = Math.Max(0, _card - 1); break;
            case Nav.Right: if (_below) _chip = Math.Min(_chips.Length - 1, _chip + 1); else _card = Math.Min(_cards.Length - 1, _card + 1); break;
            case Nav.Up: if (_below) _below = false; else if (_card >= Across) _card -= Across; break;
            case Nav.Down: if (!_below) { if (_card + Across < _cards.Length) _card += Across; else (_below, _chip) = (true, (int)_breaks); } break;
            case Nav.Select or Nav.Play or Nav.PlayPause: if (_below) Take(); else Choose(); return true;
            default: return false;
        }
        if (was != (_card, _chip, _below)) { Sounds.Play(Cue.Move); Paint(); }
        return true;
    }

    internal string Describe() => $"providers card={CableProvider.All[_card].Id} below={_below} chip={_chip} breaks={_breaks} [{string.Join(" | ", _counts.Select(c => c.Text))}]";
}
