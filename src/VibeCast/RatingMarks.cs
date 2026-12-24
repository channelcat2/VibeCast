using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The ratings of a title in VibeCast's own pages: a small picture of who gave each, and the number. The scripts draw the same in the streaming apps,
/// see vibecastRatedLooks in common.js.
/// </summary>
internal static class RatingMarks
{
    private static readonly Dictionary<string, ImageSource> Drawn = [];
    private static readonly Brush Back = Frozen(Color.FromArgb(0xE0, 0x0B, 0x0D, 0x10)), Edge = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));

    /// <summary>The picture and the number, about as high as <paramref name="size"/>, the size of its letters.</summary>
    /// <param name="named">Says in words who rates, for a page that has room.</param>
    public static FrameworkElement One(Score s, double size, bool named = false)
    {
        var number = s.Value.TrimEnd('%');
        var value = Ui.Label(number, size, bold: true);
        if (number != s.Value) value.Inlines.Add(new Run("%") { FontSize = size * 0.72, FontWeight = FontWeights.SemiBold, Foreground = Ui.Dim });
        value.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new Image { Source = Picture(RatingIcon.Of(s)), Width = size * 1.3, Height = size * 1.3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, size * 0.36, 0) }, value },
        };
        if (named)
        {
            var who = Ui.Label(RatingIcon.NameOf(s), size * 0.74, Ui.Dim);
            who.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(who.Margin(size * 0.4, size * 0.08, 0, 0));
        }
        foreach (var t in row.Children.OfType<TextBlock>()) TextOptions.SetTextHintingMode(t, TextHintingMode.Animated);
        AutomationProperties.SetName(row, $"{RatingIcon.NameOf(s)} {s.Value}");
        return row;
    }

    /// <summary>The same on a dark plate, so that it can be read on any picture.</summary>
    public static FrameworkElement Plate(Score s, double size, bool named = false) => new Border
    {
        Background = Back, BorderBrush = Edge, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(size * 0.9), Height = size * 1.8,
        Padding = new Thickness(size * 0.42, 0, size * 0.62, 0), Child = One(s, size, named),
    };

    // ---- The one beside the name of a title ----

    private static string? _choice = RatingSource.Default;
    private static TitleRatings? _finder;
    /// <summary>Another source was chosen, or none.</summary>
    internal static event Action? Changed;

    /// <param name="source">Whose rating stands beside names, see <see cref="RatingSource"/>. Null for none.</param>
    /// <param name="finder">Knows the ratings that a Plex server doesn't have. Null when nobody is signed in.</param>
    internal static void Choose(string? source, TitleRatings? finder)
    {
        if ((_choice, _finder) == (source, finder)) return;
        (_choice, _finder) = (source, finder);
        Changed?.Invoke();
    }

    /// <summary>The number in Plex's catalog of what the name on a tile belongs to: an episode has the name of its series.</summary>
    private static string? IdOf(PlexItem i) => i.Found?.PlexId ?? PlexOnline.IdOf(i.Type switch { "movie" or "show" => i.GuidUri, "episode" => i.GrandparentGuid, _ => null });

    /// <summary>The rating of a title as far as it is known already.</summary>
    /// <param name="Later">It may still be found, see <see cref="FindAsync"/>.</param>
    internal readonly record struct Known(Score? Score, bool Later);

    internal static Known One(PlexItem i)
    {
        if (_choice is null || i.Web is not null || i.Door is not null) return default;
        if (i.Type is "movie" or "show" && RatingSource.One(i.Scores, _choice) is { } own) return new(own, false);
        if (_finder is null || IdOf(i) is not { } id) return default;
        return _finder.AtHand(id) is { } all ? new(RatingSource.One(all, _choice), false) : new(null, !NotNow(id));
    }

    // Asked for in vain a moment ago. It keeps no place free until then.
    private static readonly Dictionary<string, DateTime> Vain = [];
    private static bool NotNow(string id) => Vain.TryGetValue(id, out var at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(2);

    /// <summary>Asks for one that is not known yet, unless somebody has moved on by then.</summary>
    internal static async Task<Score?> FindAsync(PlexItem i, CancellationToken ct = default)
    {
        if (One(i) is not { Later: true } || _finder is not { } finder || IdOf(i) is not { } id) return One(i).Score;
        await Task.Delay(250, ct);
#if DEBUG
        var found = MadeUp.On ? MadeUp.Scores(id.Sum(c => c)) : await finder.OfAsync(id, i.Year ?? 0, ct);
#else
        var found = await finder.OfAsync(id, i.Year ?? 0, ct);
#endif
        if (found is null) Vain[id] = DateTime.UtcNow;
        return found is null || _choice is null ? null : RatingSource.One(found, _choice);
    }

    /// <summary>A name with its rating behind it on the same line. A long name is cut, and never the rating.</summary>
    internal static DockPanel Beside(TextBlock title, FrameworkElement rating)
    {
        DockPanel.SetDock(rating, Dock.Right);
        return new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { rating, title } };
    }

    private const string Gap = "   ·   ";

    /// <summary>Writes a line about a title, with these ratings at the end.</summary>
    /// <param name="last">What comes between the words and the ratings.</param>
    /// <param name="below">Words for a line below that.</param>
    /// <param name="most">How wide the line may be. When it is longer, its last words go, because Windows would draw a picture behind the "…".</param>
    public static void Say(TextBlock line, string words, IReadOnlyList<Score> scores, string below = "", double most = double.PositiveInfinity)
    {
        line.Inlines.Clear();
        if (words.Length > 0) line.Inlines.Add(new Run(scores.Count > 0 ? words + Gap : words));
        var size = line.FontSize;
        for (var i = 0; i < scores.Count; i++)
        {
            var s = scores[i];
            if (i > 0) line.Inlines.Add(new Run("     "));
            if (!RatingIcon.Knows(s)) { line.Inlines.Add(new Run(s.Words)); continue; }
            line.Inlines.Add(new InlineUIContainer(new Image { Source = Picture(RatingIcon.Of(s)), Width = size * 1.15, Height = size * 1.15, Margin = new Thickness(0, -size * 0.2, size * 0.3, -size * 0.2) }) { BaselineAlignment = BaselineAlignment.Center });
            line.Inlines.Add(new Run(s.Value) { FontWeight = FontWeights.SemiBold, Foreground = Ui.Text });
        }
        if (scores.Count > 0 && most < double.PositiveInfinity && words.LastIndexOf(Gap, StringComparison.Ordinal) is > 0 and var end)
        {
            line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (line.DesiredSize.Width > most) { Say(line, words[..end], scores, below, most); return; }
        }
        if (below.Length > 0) line.Inlines.Add(new Run(words.Length + scores.Count > 0 ? "\n" + below : below));
        AutomationProperties.SetName(line, string.Join(", ", new[] { words, below }.Concat(scores.Select(s => s.Words)).Where(w => w.Length > 0)));
    }

    /// <summary>How wide <see cref="Draw"/> gets with letters of this size, for one that is still to be found.</summary>
    public static double Room(double size) => size * 3.1;

    /// <summary>Draws one so that it ends at the right, for what is not made of elements. Returns how wide it is.</summary>
    /// <param name="text">Sets words in this size.</param>
    public static double Draw(DrawingContext dc, Score s, Point right, double size, Func<string, FormattedText> text)
    {
        var (t, picture) = (text(s.Value), size * 1.15);
        var wide = picture + size * 0.28 + t.Width;
        dc.DrawImage(Picture(RatingIcon.Of(s)), new Rect(right.X - wide, right.Y + (t.Height - picture) / 2, picture, picture));
        dc.DrawText(t, new Point(right.X - t.Width, right.Y));
        return wide;
    }

    /// <summary>Always the whole square of 24, so that all of them are equally large.</summary>
    private static ImageSource Picture(RatingIcon icon)
    {
        if (Drawn.TryGetValue(icon.Id, out var known)) return known;
        var all = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, 24, 24)) };
        all.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        foreach (var l in icon.Layers)
            all.Children.Add(new GeometryDrawing(Ink(l.Fill), Ink(l.Line) is { } line ? new Pen(line, l.Width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round } : null, Geometry.Parse(l.Path)));
        var image = new DrawingImage(all);
        image.Freeze();
        return Drawn[icon.Id] = image;
    }

    private static Brush? Ink(string? rgb) => rgb is null ? null : Frozen((Color)ColorConverter.ConvertFromString("#" + rgb));
    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
}

/// <summary>The rating of a title for the line of its name. What is not known yet comes in as soon as it is, and moves nothing but the end of a long name.</summary>
internal sealed class OneRating : Border
{
    private readonly double _size;
    private int _turn;
    private Score? _shows;

    /// <param name="size">Of its letters.</param>
    /// <param name="beside">Of the letters of the name, for the middle of the line.</param>
    public OneRating(double size, double beside)
    {
        (_size, Height, VerticalAlignment) = (size, beside * Ui.Font.LineSpacing, VerticalAlignment.Top);
        Visibility = Visibility.Collapsed;
    }

    public async void Of(PlexItem? item)
    {
        var turn = ++_turn;
        var known = item is null ? default : RatingMarks.One(item);
        Show(known.Score);
        if (!known.Later) return;
        var found = await RatingMarks.FindAsync(item!);
        if (turn == _turn && found is not null) { Show(found); Ui.Animate(this, OpacityProperty, 1, 220, 0); }
    }

    public void Show(Score? s)
    {
        if (s == _shows) return;
        _shows = s;
        Visibility = s is null ? Visibility.Collapsed : Visibility.Visible;
        var one = s is null ? null : RatingMarks.One(s, _size);
        if (one is not null) (one.VerticalAlignment, one.Margin) = (VerticalAlignment.Center, new Thickness(_size * 0.9, _size * 0.1, 0, 0));
        Child = one;
    }
}
