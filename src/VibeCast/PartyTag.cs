using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>The small sign with somebody's name under their character.</summary>
internal static class PartyTag
{
    /// <summary>On a page of 1920 by 1080, with the space left below it.</summary>
    public const double High = 20, Under = 4;
    private const double Size = 13, Smallest = 11.5, Beside = 6, OnIcon = 84;
    private static readonly Brush Back = Dark();
    private static Brush Dark() { var b = new SolidColorBrush(Color.FromArgb(0xD2, 0x0B, 0x0D, 0x10)); b.Freeze(); return b; }

    /// <summary>The same for a page, over the lower edge of an icon.</summary>
    public static FrameworkElement Sign(string name, int colour)
    {
        var words = Ui.Label(name, Size, bold: true, maxWidth: OnIcon - 2 * Beside);
        (words.TextWrapping, words.HorizontalAlignment, words.VerticalAlignment) = (TextWrapping.NoWrap, HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Border
        {
            Height = High, MinWidth = High + 6, CornerRadius = new CornerRadius(High / 2), Background = Back, BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Faces.Tone(colour)) { Opacity = 0.75 },
            Padding = new Thickness(Beside - 1.5, 0, Beside - 1.5, 1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-12, 0, -12, -14), Child = words,
        };
    }

    private static FormattedText Of(string name, double size, double scale) => new(name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, Ui.Text, scale);

    /// <summary>How wide it is with the whole name.</summary>
    public static double Wants(string name, double scale) => Math.Max(High + 6, Of(name, Size, scale).Width + 2 * Beside + 1);

    /// <param name="wide">No wider than that. A name that needs more is a little smaller, and only then cut off.</param>
    public static AvatarTag Draw(string name, int colour, double scale, double wide)
    {
        var (text, room) = (Of(name, Size, scale), wide - 2 * Beside);
        if (text.Width > room) text = Of(name, Math.Max(Smallest, Size * (room - 0.5) / text.Width), scale);
        (text.MaxTextWidth, text.MaxLineCount, text.Trimming) = (room, 1, TextTrimming.CharacterEllipsis);
        var edge = new Pen(new SolidColorBrush(Faces.Tone(colour)) { Opacity = 0.75 }, 1.5);
        var (w, h) = ((int)Math.Ceiling(Math.Max(High + 6, text.Width + 2 * Beside) * scale), (int)Math.Ceiling(High * scale));
        var all = new DrawingVisual();
        using (var d = all.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(scale, scale));
            var at = new Rect(0.75, 0.75, w / scale - 1.5, h / scale - 1.5);
            d.DrawRoundedRectangle(Back, edge, at, at.Height / 2, at.Height / 2);
            d.DrawText(text, new Point((w / scale - text.Width) / 2, (h / scale - text.Height) / 2 - 0.5));
        }
        var picture = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        picture.Render(all);
        var bytes = new byte[w * h * 4];
        picture.CopyPixels(bytes, w * 4, 0);
        return new(bytes, w, h);
    }
}
