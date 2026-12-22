using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The lines for the look of subtitles, in the menus and the settings, and a picture of that look.</summary>
internal static class SubtitleLooks
{
    public const string Own = "Subtitles with a look of their own, as many anime films have, keep it.";

    private sealed record Part(string Name, string Help, IReadOnlyList<SubtitleChoice> All, Func<SubtitleStyle, string> Get, Func<SubtitleStyle, string, SubtitleStyle> With);

    private static readonly Part[] Parts =
    [
        new("Subtitle size", "How large subtitles are, in Plex and the streaming apps.", SubtitleStyle.Sizes, s => s.Size, (s, v) => s with { Size = v }),
        new("Subtitle font", "The letters of subtitles. " + Own, SubtitleStyle.Fonts, s => s.Font, (s, v) => s with { Font = v }),
        new("Subtitle colour", "Soft white is easier on the eyes in a dark room and in HDR. Words with a colour of their own keep it.", SubtitleStyle.Colours, s => s.Colour, (s, v) => s with { Colour = v }),
        new("Subtitle edge", "Keeps the letters readable over bright pictures.", SubtitleStyle.Edges, s => s.Edge, (s, v) => s with { Edge = v }),
        new("Subtitle background", "A box behind the words.", SubtitleStyle.Backs, s => s.Back, (s, v) => s with { Back = v }),
    ];

    /// <summary>For a menu, where Left and Right go through the choices.</summary>
    public static IEnumerable<MenuItem> Menu(Func<SubtitleStyle> get, Action<SubtitleStyle> set, string when) => Parts.Select(p =>
    {
        void Step(int by) => set(p.With(get(), SubtitleStyle.Step(p.All, p.Get(get()), by)));
        return new MenuItem(p.Name.Replace("Subtitle ", "") is var n ? char.ToUpperInvariant(n[0]) + n[1..] : "", () => Step(1), Then.Stay)
            { Value = () => SubtitleStyle.Of(p.All, p.Get(get())).Name, Adjust = Step, Help = $"{p.Help} {when}" };
    });

    public static IEnumerable<Option> Options(string group, Func<SubtitleStyle> get, Action<SubtitleStyle> set)
    {
        foreach (var p in Parts)
            yield return new(group, MenuIcons.Subtitles, p.Name, () => p.Help)
            {
                Choices = () => p.All.Select(c => c.Name).ToList(), At = () => p.All.ToList().IndexOf(SubtitleStyle.Of(p.All, p.Get(get()))), Pick = i => set(p.With(get(), p.All[Math.Clamp(i, 0, p.All.Count - 1)].Id)),
                Picture = () => Picture(get()),
            };
        yield return new(group, MenuIcons.Rows, "Same look in streaming apps", () => "Gives subtitles in YouTube, Netflix and the other apps this look too, where their players allow it. Off leaves each app's own look. "
            + "Crunchyroll often sends subtitles as part of the picture, and those can't be changed.")
            { On = () => get().Apps, Do = () => set(get() with { Apps = !get().Apps }), Picture = () => Picture(get()) };
    }

    /// <summary>A bit of a film with two lines in it.</summary>
    private static FrameworkElement Picture(SubtitleStyle style) => new Border
    {
        Height = 210, CornerRadius = new CornerRadius(18), ClipToBounds = true,
        Background = new LinearGradientBrush([new(Color.FromRgb(0x2B, 0x4A, 0x6B), 0), new(Color.FromRgb(0xD9, 0x8F, 0x5C), 0.62), new(Color.FromRgb(0xF1, 0xD9, 0xB0), 0.78), new(Color.FromRgb(0x4A, 0x3B, 0x3A), 0.8), new(Color.FromRgb(0x1D, 0x1A, 0x20), 1)], 90),
        Child = new Words(style),
    };

    private sealed class Words(SubtitleStyle style) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var size = 27 * style.Scale;
            var y = ActualHeight - 20 - 2 * size * 1.3;
            foreach (var line in new[] { "This is how subtitles look.", "Easy to read from the sofa." })
            {
                var text = new FormattedText(line, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(style.Family), size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                var at = new Point((ActualWidth - text.Width) / 2, y);
                if (style.Cover > 0) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(style.Cover * 255), 0, 0, 0)), null, new Rect(at.X - size * 0.25, y, text.Width + size * 0.5, size * 1.3 + 0.5));
                if (style.Shadowed) dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), null, text.BuildGeometry(new Point(at.X + size * 0.05, y + size * 0.05)));
                var words = text.BuildGeometry(at);
                if (style.Outlined) dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(235, 0, 0, 0)), size * 0.11) { LineJoin = PenLineJoin.Round }, words);
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb((byte)(style.Rgb >> 16), (byte)(style.Rgb >> 8), (byte)style.Rgb)), null, words);
                y += size * 1.3;
            }
        }
    }
}
