#if DEBUG
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>Drawn posters for test runs with the stand-in server, so that nothing is asked of Plex. They have a design and the name of the title.</summary>
internal static class MadeUp
{
    public static bool On { get; } = Environment.GetEnvironmentVariable("VIBECAST_SERVER") is not null;

    /// <summary>Lists like those of Plex, with titles of the map.</summary>
    public static List<Core.FoundRow> Rows(Finds finds)
    {
        var r = new Random(3);
        return [.. new[] { "Trending", "New films", "New series", "Coming soon", "Most watchlisted this week" }.Select(name => new Core.FoundRow(name, name, [.. finds.Atlas.Titles.Where(t => t.Fame > 0.6f && t.Year >= 2015 && (name != "New films" || !t.Series) && (name != "New series" || t.Series))
            .OrderBy(_ => r.Next()).Take(30).Select(t => new Core.FoundTitle { Type = t.Series ? "tv" : "movie", Id = t.Tmdb, PlexId = t.PlexId, Title = t.Name, Year = t.Year.ToString() })]))];
    }

    public static BitmapSource Poster(Find f, bool large)
    {
        var (w, h) = large ? (SpacePainter.LargeWide, SpacePainter.LargeHigh) : (SpacePainter.SmallWide, SpacePainter.SmallHigh);
        var r = new Random(f.Index * 7919 + 13);
        Color Mix(double light, double turn)
        {
            var c = f.Colour * (float)light;
            var x = new[] { c.X, c.Y, c.Z };
            return Color.FromRgb((byte)Math.Clamp(255 * (x[0] * (1 - turn) + x[1] * turn), 0, 255), (byte)Math.Clamp(255 * (x[1] * (1 - turn) + x[2] * turn), 0, 255), (byte)Math.Clamp(255 * (x[2] * (1 - turn) + x[0] * turn), 0, 255));
        }
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(w / 160.0, h / 240.0));
            d.DrawRectangle(new LinearGradientBrush(Mix(0.25 + r.NextDouble() * 0.7, r.NextDouble() * 0.5), Mix(0.1 + r.NextDouble() * 0.35, r.NextDouble()), 60 + r.NextDouble() * 60), null, new Rect(0, 0, 160, 240));
            for (var i = 0; i < 4; i++)
            {
                var fill = new SolidColorBrush(Mix(0.4 + r.NextDouble() * 1.1, r.NextDouble() * 0.7)) { Opacity = 0.25 + r.NextDouble() * 0.6 };
                var at = new Point(r.Next(160), r.Next(30, 190));
                switch (r.Next(3))
                {
                    case 0: var s = r.Next(14, 60); d.DrawEllipse(fill, null, at, s, s); break;
                    case 1: d.DrawGeometry(fill, null, Geometry.Parse(FormattableString.Invariant($"M{r.Next(-20, 80)} 240L{at.X} {at.Y}L{r.Next(90, 200)} 240Z"))); break;
                    default: d.PushTransform(new RotateTransform(r.Next(-40, 40), at.X, at.Y)); d.DrawRectangle(fill, null, new Rect(at.X - 60, at.Y, 120, r.Next(3, 24))); d.Pop(); break;
                }
            }
            d.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), 90), null, new Rect(0, 130, 160, 110));
            var text = new FormattedText(f.Name.ToUpperInvariant(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(r.Next(3) switch { 0 => "Georgia", 1 => "Impact", _ => "Segoe UI Black" }), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                f.Name.Length < 9 ? 25 : f.Name.Length < 22 ? 18 : 13, Brushes.White, 1) { MaxTextWidth = 146, MaxTextHeight = 76, TextAlignment = TextAlignment.Center };
            d.DrawText(text, new Point(7, 226 - text.Height));
        }
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        b.Freeze();
        return b;
    }
}
#endif
