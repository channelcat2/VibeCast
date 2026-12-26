using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>All that is written in the store: its signs, the backs of the boxes, and the words beside one in the hand. A thread of its own paints them.</summary>
internal static class StoreWords
{
    /// <summary>What stands above the door.</summary>
    public const string Name = "Double Feature Video";

    private static readonly Color Dark = Rgb(0x0B4247), Cream = Rgb(0xFFF1D6), Gold = Rgb(0xF6B23C), Coral = Rgb(0xEE6A55), Ink = Rgb(0x14252A);
    private static readonly FontFamily Round = new("Segoe UI Variable Display, Segoe UI"), Fat = new("Segoe UI Black, Segoe UI"), Script = new("Segoe Script, Segoe Print, Segoe UI");
    private static Color Rgb(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
    private static SolidColorBrush B(Color c, double seen = 1) { var b = new SolidColorBrush(c) { Opacity = seen }; b.Freeze(); return b; }

    public static Task<StorePainting> Paint(int width, int height, Action<DrawingContext> draw) => Painted.Paint(width, height, draw);
    internal static StorePainting Of(Visual v, int width, int height) => Painted.Of(v, width, height);

    private static FormattedText Text(string text, double size, Color colour, FontFamily? font = null, bool bold = false, double wide = 0, int lines = 1, double seen = 1)
    {
        var t = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(font ?? Round, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, B(colour, seen), 1);
        if (wide > 0) (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (wide, lines, TextTrimming.WordEllipsis);
        return t;
    }

    /// <summary>As large as it fits into the width.</summary>
    private static FormattedText Fit(string text, double most, double wide, Color colour, FontFamily font, bool bold = false)
    {
        var t = Text(text, most, colour, font, bold);
        return t.WidthIncludingTrailingWhitespace <= wide ? t : Text(text, most * wide / t.WidthIncludingTrailingWhitespace, colour, font, bold);
    }

    // ---- Signs ----

    public static Task<StorePainting> Sign(string name, StoreKind kind) => Paint(StorePainter.SignWide, StorePainter.SignHigh, d =>
    {
        const double w = StorePainter.SignWide, h = StorePainter.SignHigh;
        var (back, line) = kind switch { StoreKind.New => (Rgb(0xB23A2C), Gold), StoreKind.Picks => (Rgb(0xB4730E), Cream), StoreKind.Going => (Rgb(0x4B2A66), Gold), _ => (Dark, Gold) };
        d.DrawRectangle(B(back), null, new(0, 0, w, h));
        d.DrawRectangle(B(line), null, new(0, h - 34, w, 12));
        d.DrawRectangle(B(kind == StoreKind.Aisle ? Coral : back == Dark ? Coral : Ink), null, new(0, h - 16, w, 6));
        var t = Fit(name, 132, w - 90, Cream, Fat);
        d.DrawText(t, new((w - t.WidthIncludingTrailingWhitespace) / 2, (h - 34 - t.Height) / 2));
    });

    /// <summary>The name of the store, with its two rolls of film.</summary>
    public static Task<StorePainting> NameSign() => Paint(StorePainter.SignWide, StorePainter.SignHigh, d =>
    {
        const double w = StorePainter.SignWide, h = StorePainter.SignHigh;
        d.DrawRectangle(B(Rgb(0x2A1440)), null, new(0, 0, w, h));
        d.DrawRoundedRectangle(null, new Pen(B(Gold), 7), new(13, 13, w - 26, h - 26), 26, 26);
        Reel(d, new(112, h / 2 - 22), 56, Coral);
        Reel(d, new(168, h / 2 + 32), 42, Gold);
        var one = Fit("Double Feature", 104, w - 290, Cream, Fat);
        d.DrawText(one, new(236, 34));
        var two = Text("VIDEO", 66, Gold, Fat);
        d.DrawText(two, new(240, 142));
        d.DrawRectangle(B(Coral), null, new(240 + two.WidthIncludingTrailingWhitespace + 26, 182, w - 240 - two.WidthIncludingTrailingWhitespace - 26 - 62, 9));
        d.DrawRectangle(B(Gold), null, new(240 + two.WidthIncludingTrailingWhitespace + 26, 199, w - 240 - two.WidthIncludingTrailingWhitespace - 26 - 62, 5));
    });

    public static Task<StorePainting> CounterSign() => Paint(StorePainter.SignWide, StorePainter.SignHigh, d =>
    {
        const double w = StorePainter.SignWide, h = StorePainter.SignHigh;
        d.DrawRectangle(B(Coral), null, new(0, 0, w, h));
        d.DrawRectangle(B(Gold), null, new(0, h - 30, w, 12));
        var t = Fit("Be kind, rewind", 118, w - 120, Cream, Script, true);
        d.DrawText(t, new((w - t.WidthIncludingTrailingWhitespace) / 2, (h - 30 - t.Height) / 2));
    });

    private static void Reel(DrawingContext d, Point at, double r, Color colour)
    {
        d.DrawEllipse(B(colour), null, at, r, r);
        for (var i = 0; i < 5; i++) { var (s, c) = Math.SinCos(i * Math.Tau / 5 - Math.PI / 2); d.DrawEllipse(B(Rgb(0x2A1440)), null, new(at.X + c * r * 0.56, at.Y + s * r * 0.56), r * 0.21, r * 0.21); }
        d.DrawEllipse(B(Rgb(0x2A1440)), null, at, r * 0.12, r * 0.12);
    }

    /// <summary>The name of somebody, for over their head, and the title of the box they hold. Twice as large as it is shown.</summary>
    public static async Task<StorePainting> NameTag(string name, string? holds)
    {
        const int most = 620;
        var high = holds is null ? 84 : 128;
        var wide = 0;
        FormattedText One() => Text(name, 44, Colors.White, bold: true, wide: most);
        FormattedText Two() => Text(holds!, 34, Gold, wide: most);
        await Paint(8, 8, _ => wide = (int)Math.Ceiling(Math.Max(One().WidthIncludingTrailingWhitespace, holds is null ? 0 : Two().WidthIncludingTrailingWhitespace)) + 60);
        return await Paint(wide, high, d =>
        {
            d.DrawRoundedRectangle(B(Color.FromArgb(0xD0, 0x12, 0x0A, 0x1E)), null, new(0, 0, wide, high), 42, 42);
            var (one, two) = (One(), holds is null ? null : Two());
            var y = (high - one.Height - (two?.Height ?? 0)) / 2;
            d.DrawText(one, new((wide - one.WidthIncludingTrailingWhitespace) / 2, y));
            if (two is not null) d.DrawText(two, new((wide - two.WidthIncludingTrailingWhitespace) / 2, y + one.Height));
        });
    }

    // ---- Boxes ----

    /// <summary>The colour of a box, always the same for a title.</summary>
    public static Color Sleeve(string id)
    {
        uint[] all = [0x7A2230, 0x1F4E57, 0x3C2A63, 0x8A4A1C, 0x24402F, 0x5C1F4B, 0x2B2F3A, 0x6B5A1E];
        var n = 17;
        foreach (var c in id) n = unchecked(n * 31 + c);
        return Rgb(all[(n & 0x7FFFFFFF) % all.Length]);
    }

    /// <summary>A front for a title without a poster. Waits until it is painted.</summary>
    public static byte[]? Cover(StoreTitle title, int width, int height) => Paint(width, height, d => Front(d, title, width, height)).GetAwaiter().GetResult().Pixels;

    private static void Front(DrawingContext d, StoreTitle title, double w, double h)
    {
        var c = Sleeve(title.Id);
        d.DrawRectangle(B(c), null, new(0, 0, w, h));
        d.DrawRectangle(B(Color.FromArgb(70, 255, 255, 255)), null, new(w * 0.07, h * 0.05, w * 0.86, h * 0.012));
        d.DrawRectangle(B(Gold), null, new(w * 0.07, h * 0.90, w * 0.86, h * 0.012));
        var t = Text(title.Name, w * 0.125, Cream, Fat, wide: w * 0.86, lines: 5);
        d.DrawText(t, new(w * 0.07, h * 0.12));
        if (title.Year is { } y) d.DrawText(Text(y.ToString(CultureInfo.InvariantCulture), w * 0.085, Cream, bold: true, seen: 0.85), new(w * 0.07, h * 0.925));
    }

    public const int HeldWide = 800, HeldHigh = 1200, SpineWide = 144;

    /// <summary>A colour of the graphics card as a screen shows it.</summary>
    public static Color Shown(System.Numerics.Vector3 c) { static byte B(float v) => (byte)Math.Clamp(MathF.Pow(Math.Max(0, v), 1 / 2.2f) * 255, 0, 255); return Color.FromRgb(B(c.X), B(c.Y), B(c.Z)); }

    /// <summary>What a kind of box says about itself.</summary>
    public static string Kind(StoreMedium m) => m switch { StoreMedium.Vhs or StoreMedium.Clamshell => "VHS", StoreMedium.Dvd => "DVD", StoreMedium.BluRay => "Blu-ray", _ => "4K Ultra HD" };

    /// <summary>The words on the boxes that say what is in them, one below the other. Only how much of a word is there counts, and store.hlsl gives it its colour.</summary>
    public static Task<StorePainting> Marks() => Paint(1024, 1024, d =>
    {
        d.DrawRectangle(Brushes.Black, null, new(0, 0, 1024, 1024));
        void Row(int row, string text, double size, FontFamily font, bool bold = false, double wide = 0)
        {
            // Spread out, as on such boxes.
            var letters = text.Select(ch => Text(ch.ToString(), size, Colors.White, font, bold)).ToList();
            var x = (1024 - letters.Sum(l => l.WidthIncludingTrailingWhitespace) - wide * (letters.Count - 1)) / 2;
            foreach (var l in letters) { d.DrawText(l, new(x, row * 128 + (128 - l.Height) / 2)); x += l.WidthIncludingTrailingWhitespace + wide; }
        }
        Row(0, "VHS   VIDEO CASSETTE", 62, Round, true, 9);
        Row(1, "DVD VIDEO", 84, Fat, false, 10);
        Row(2, "Blu-ray Disc", 88, Round, false, 6);
        Row(3, "4K ULTRA HD", 84, Round, true, 16);
        Row(4, "PLAY  \u25B6", 96, Round, true, 6);
        Row(5, "Scenes", 74, Round, true, 2);
        Row(6, "Languages", 74, Round, true, 2);
        Row(7, "12:00", 104, Round, true, 14);
    });

    /// <summary>The side of a box with its name.</summary>
    public static Task<StorePainting> Side(StoreTitle title, StoreFormat format, Color c) => Paint(SpineWide, HeldHigh, d =>
    {
        // It is painted as wide as the side is, so that no letters are stretched.
        var wide = HeldHigh * format.Deep / format.High;
        d.PushTransform(new ScaleTransform(SpineWide / wide, 1));
        d.DrawRectangle(B(c), null, new(0, 0, wide, HeldHigh));
        d.PushTransform(new RotateTransform(90));
        var t = Fit(title.Name, wide * 0.62, HeldHigh - 330, Cream, Fat);
        d.DrawText(t, new(70, -wide / 2 - t.Height / 2));
        var year = Text(title.Year?.ToString(CultureInfo.InvariantCulture) ?? "", wide * 0.34, Cream, bold: true, seen: 0.75);
        d.DrawText(year, new(HeldHigh - 235, -wide / 2 - year.Height / 2));
        d.Pop();
        d.DrawRectangle(B(Cream), null, new(0, HeldHigh - 118, wide, 118));
        var kind = Fit(format.Tape ? "VHS" : format.Medium == StoreMedium.Dvd ? "DVD" : format.Medium == StoreMedium.BluRay ? "Blu-ray" : "4K", 60, format.Tape ? wide - 26 : 96, Ink, Fat);
        if (format.Tape) d.DrawText(kind, new((wide - kind.Width) / 2, HeldHigh - 59 - kind.Height / 2));
        else { d.PushTransform(new RotateTransform(90)); kind = Fit(Kind(format.Medium).Split(' ')[0], wide * 0.5, 104, Ink, Fat); d.DrawText(kind, new(HeldHigh - 59 - kind.Width / 2, -wide / 2 - kind.Height / 2)); d.Pop(); }
        d.Pop();
    });

    /// <summary>The back of a box, as they were: a picture, what it is about, who is in it, and a table with the small print.</summary>
    public static Task<StorePainting> Back(StoreTitle title, StoreFormat format, Color c, PlexItem? full, BitmapSource? picture) => Paint(HeldWide, HeldHigh, d =>
    {
        const double w = HeldWide, side = 56, inside = w - 2 * side;
        d.DrawRectangle(B(c), null, new(0, 0, w, HeldHigh));
        d.DrawRectangle(B(Color.FromArgb(70, 0, 0, 0)), null, new(0, 0, w, HeldHigh));
        var y = 0.0;
        if (picture is not null)
        {
            const double high = 380;
            var scale = Math.Max(w / picture.PixelWidth, high / picture.PixelHeight);
            d.PushClip(new RectangleGeometry(new(0, 0, w, high)));
            d.DrawImage(picture, new((w - picture.PixelWidth * scale) / 2, (high - picture.PixelHeight * scale) / 2, picture.PixelWidth * scale, picture.PixelHeight * scale));
            d.Pop();
            y = high;
            d.DrawRectangle(B(Gold), null, new(0, y, w, 8));
        }
        y += 36;
        void Write(FormattedText t, double gap) { d.DrawText(t, new(side, y)); y += t.Height + gap; }
        if (full?.Tagline is { Length: > 0 } line) Write(Text(line, 36, Gold, bold: true, wide: inside, lines: 2), 14);
        else Write(Text(title.Name, 40, Gold, Fat, wide: inside, lines: 2), 14);
        const double table = HeldHigh - 262;
        // The cast is as good as a line or two, and the story gets what is left above it.
        var cast = full?.Role is { Count: > 0 } roles ? Text(string.Join("   ", roles.Take(6).Select(r => r.Tag)), 25, Cream, bold: true, wide: inside, lines: 2) : null;
        if ((full?.Summary ?? title.About) is { Length: > 0 } about)
        {
            var room = table - y - (cast is null ? 24 : cast.Height + 44);
            var t = Text(about, 28, Cream, wide: inside, lines: Math.Max(2, (int)(room / 37.5)));
            Write(t, 18);
        }
        if (cast is not null) Write(cast, 0);
        d.DrawRectangle(B(Cream), null, new(0, table, w, HeldHigh - table));
        d.DrawRectangle(B(Gold), null, new(0, table, w, 5));
        // The small print at the foot: what kind it is, and a code for the till.
        d.DrawRectangle(B(Ink, 0.35), null, new(side, table + 172, inside, 2));
        var kind = Text(Kind(format.Medium), 40, Ink, Fat);
        d.DrawText(kind, new(side, HeldHigh - 44 - kind.Height / 2));
        d.DrawText(Text($"{Name}\n{(format.Tape ? "Be kind, rewind. " : "")}Please return on time.", 15, Ink, seen: 0.8, wide: 330, lines: 2), new(side + kind.Width + 24, HeldHigh - 66));
        const double bar = w - side - 190;
        d.DrawRectangle(Brushes.White, null, new(bar - 12, HeldHigh - 80, 202, 72));
        var code = new Random(title.Id.Aggregate(7, (n, ch) => unchecked(n * 31 + ch)));
        for (var x = bar; x < bar + 176;) { double thick = code.Next(1, 4) * 2; d.DrawRectangle(B(Ink), null, new(x, HeldHigh - 75, thick, 62)); x += thick + code.Next(1, 4) * 2; }
        var media = full?.Media?.FirstOrDefault();
        var facts = new List<(string, string?)>
        {
            (title.Series ? "Episodes" : "Running time", title.Series ? title.Episodes > 0 ? title.Episodes.ToString(CultureInfo.CurrentCulture) : null : title.Minutes > 0 ? $"{title.Minutes} min" : null),
            ("Rated", title.Rated), ("Year", title.Year?.ToString(CultureInfo.InvariantCulture)), ("Directed by", full?.Director?.FirstOrDefault()?.Tag), ("Score", title.Score),
            ("Picture", media?.VideoResolution is { Length: > 0 } v ? v.ToUpperInvariant() is "4K" ? "4K" : v is "sd" ? "SD" : v + "p" : null),
        }.Where(f => f.Item2 is { Length: > 0 }).Take(6).ToList();
        for (var i = 0; i < facts.Count; i++)
        {
            var (x, top) = (side + 24 + i % 3 * (inside - 24) / 3, table + 14 + i / 3 * 78);
            d.DrawText(Text(facts[i].Item1, 18, Ink, seen: 0.75, wide: inside / 3 - 24), new(x, top));
            d.DrawText(Text(facts[i].Item2!, 27, Ink, bold: true, wide: inside / 3 - 24), new(x, top + 24));
        }
    });

    /// <summary>A colour of the graphics card as a screen shows it.</summary>
    public static Color Shown(System.Numerics.Vector3 c) { static byte B(float v) => (byte)Math.Clamp(MathF.Pow(Math.Max(0, v), 1 / 2.2f) * 255, 0, 255); return Color.FromRgb(B(c.X), B(c.Y), B(c.Z)); }

    /// <summary>What a kind of box says about itself.</summary>
    public static string Kind(StoreMedium m) => m switch { StoreMedium.Vhs or StoreMedium.Clamshell => "VHS", StoreMedium.Dvd => "DVD", StoreMedium.BluRay => "Blu-ray", _ => "4K Ultra HD" };

    /// <summary>The words on the boxes that say what is in them, one below the other. Only how much of a word is there counts, and store.hlsl gives it its colour.</summary>
    public static Task<StorePainting> Marks() => Paint(1024, 1024, d =>
    {
        d.DrawRectangle(Brushes.Black, null, new(0, 0, 1024, 1024));
        void Row(int row, string text, double size, FontFamily font, bool bold = false, double wide = 0)
        {
            // Spread out, as on such boxes.
            var letters = text.Select(ch => Text(ch.ToString(), size, Colors.White, font, bold)).ToList();
            var x = (1024 - letters.Sum(l => l.WidthIncludingTrailingWhitespace) - wide * (letters.Count - 1)) / 2;
            foreach (var l in letters) { d.DrawText(l, new(x, row * 128 + (128 - l.Height) / 2)); x += l.WidthIncludingTrailingWhitespace + wide; }
        }
        Row(0, "VHS   VIDEO CASSETTE", 62, Round, true, 9);
        Row(1, "DVD VIDEO", 84, Fat, false, 10);
        Row(2, "Blu-ray Disc", 88, Round, false, 6);
        Row(3, "4K ULTRA HD", 84, Round, true, 16);
    });

    /// <summary>The side of a box with its name.</summary>
    public static Task<StorePainting> Side(StoreTitle title, StoreFormat format, Color c) => Paint(SpineWide, HeldHigh, d =>
    {
        // It is painted as wide as the side is, so that no letters are stretched.
        var wide = HeldHigh * format.Deep / format.High;
        d.PushTransform(new ScaleTransform(SpineWide / wide, 1));
        d.DrawRectangle(B(c), null, new(0, 0, wide, HeldHigh));
        d.PushTransform(new RotateTransform(90));
        var t = Fit(title.Name, wide * 0.62, HeldHigh - 330, Cream, Fat);
        d.DrawText(t, new(70, -wide / 2 - t.Height / 2));
        var year = Text(title.Year?.ToString(CultureInfo.InvariantCulture) ?? "", wide * 0.34, Cream, bold: true, seen: 0.75);
        d.DrawText(year, new(HeldHigh - 235, -wide / 2 - year.Height / 2));
        d.Pop();
        d.DrawRectangle(B(Cream), null, new(0, HeldHigh - 118, wide, 118));
        var kind = Fit(format.Tape ? "VHS" : format.Medium == StoreMedium.Dvd ? "DVD" : format.Medium == StoreMedium.BluRay ? "Blu-ray" : "4K", 60, format.Tape ? wide - 26 : 96, Ink, Fat);
        if (format.Tape) d.DrawText(kind, new((wide - kind.Width) / 2, HeldHigh - 59 - kind.Height / 2));
        else { d.PushTransform(new RotateTransform(90)); kind = Fit(Kind(format.Medium).Split(' ')[0], wide * 0.5, 104, Ink, Fat); d.DrawText(kind, new(HeldHigh - 59 - kind.Width / 2, -wide / 2 - kind.Height / 2)); d.Pop(); }
        d.Pop();
    });

    /// <summary>The back of a box, as they were: a picture, what it is about, who is in it, and a table with the small print.</summary>
    public static Task<StorePainting> Back(StoreTitle title, StoreFormat format, Color c, PlexItem? full, BitmapSource? picture) => Paint(HeldWide, HeldHigh, d =>
    {
        const double w = HeldWide, side = 56, inside = w - 2 * side;
        d.DrawRectangle(B(c), null, new(0, 0, w, HeldHigh));
        d.DrawRectangle(B(Color.FromArgb(70, 0, 0, 0)), null, new(0, 0, w, HeldHigh));
        var y = 0.0;
        if (picture is not null)
        {
            const double high = 380;
            var scale = Math.Max(w / picture.PixelWidth, high / picture.PixelHeight);
            d.PushClip(new RectangleGeometry(new(0, 0, w, high)));
            d.DrawImage(picture, new((w - picture.PixelWidth * scale) / 2, (high - picture.PixelHeight * scale) / 2, picture.PixelWidth * scale, picture.PixelHeight * scale));
            d.Pop();
            y = high;
            d.DrawRectangle(B(Gold), null, new(0, y, w, 8));
        }
        y += 36;
        void Write(FormattedText t, double gap) { d.DrawText(t, new(side, y)); y += t.Height + gap; }
        if (full?.Tagline is { Length: > 0 } line) Write(Text(line, 36, Gold, bold: true, wide: inside, lines: 2), 14);
        else Write(Text(title.Name, 40, Gold, Fat, wide: inside, lines: 2), 14);
        const double table = HeldHigh - 262;
        // The cast is as good as a line or two, and the story gets what is left above it.
        var cast = full?.Role is { Count: > 0 } roles ? Text(string.Join("   ", roles.Take(6).Select(r => r.Tag)), 25, Cream, bold: true, wide: inside, lines: 2) : null;
        if ((full?.Summary ?? title.About) is { Length: > 0 } about)
        {
            var room = table - y - (cast is null ? 24 : cast.Height + 44);
            var t = Text(about, 28, Cream, wide: inside, lines: Math.Max(2, (int)(room / 37.5)));
            Write(t, 18);
        }
        if (cast is not null) Write(cast, 0);
        d.DrawRectangle(B(Cream), null, new(0, table, w, HeldHigh - table));
        d.DrawRectangle(B(Gold), null, new(0, table, w, 5));
        // The small print at the foot: what kind it is, and a code for the till.
        d.DrawRectangle(B(Ink, 0.35), null, new(side, table + 172, inside, 2));
        var kind = Text(Kind(format.Medium), 40, Ink, Fat);
        d.DrawText(kind, new(side, HeldHigh - 44 - kind.Height / 2));
        d.DrawText(Text($"{Name}\n{(format.Tape ? "Be kind, rewind. " : "")}Please return on time.", 15, Ink, seen: 0.8, wide: 330, lines: 2), new(side + kind.Width + 24, HeldHigh - 66));
        const double bar = w - side - 190;
        d.DrawRectangle(Brushes.White, null, new(bar - 12, HeldHigh - 80, 202, 72));
        var code = new Random(title.Id.Aggregate(7, (n, ch) => unchecked(n * 31 + ch)));
        for (var x = bar; x < bar + 176;) { double thick = code.Next(1, 4) * 2; d.DrawRectangle(B(Ink), null, new(x, HeldHigh - 75, thick, 62)); x += thick + code.Next(1, 4) * 2; }
        var media = full?.Media?.FirstOrDefault();
        var facts = new List<(string, string?)>
        {
            (title.Series ? "Episodes" : "Running time", title.Series ? title.Episodes > 0 ? title.Episodes.ToString(CultureInfo.CurrentCulture) : null : title.Minutes > 0 ? $"{title.Minutes} min" : null),
            ("Rated", title.Rated), ("Year", title.Year?.ToString(CultureInfo.InvariantCulture)), ("Directed by", full?.Director?.FirstOrDefault()?.Tag), ("Score", title.Score),
            ("Picture", media?.VideoResolution is { Length: > 0 } v ? v.ToUpperInvariant() is "4K" ? "4K" : v is "sd" ? "SD" : v + "p" : null),
        }.Where(f => f.Item2 is { Length: > 0 }).Take(6).ToList();
        for (var i = 0; i < facts.Count; i++)
        {
            var (x, top) = (side + 24 + i % 3 * (inside - 24) / 3, table + 14 + i / 3 * 78);
            d.DrawText(Text(facts[i].Item1, 18, Ink, seen: 0.75, wide: inside / 3 - 24), new(x, top));
            d.DrawText(Text(facts[i].Item2!, 27, Ink, bold: true, wide: inside / 3 - 24), new(x, top + 24));
        }
    });

    // ---- Over the picture ----

    /// <summary>What a title is, in one line.</summary>
    public static string Facts(StoreTitle t) => string.Join("   ·   ", new[]
    {
        t.Year?.ToString(CultureInfo.InvariantCulture), t.Series ? t.Episodes > 0 ? $"{t.Episodes} episodes" : "Series" : t.Minutes >= 60 ? $"{t.Minutes / 60} h {t.Minutes % 60} min" : t.Minutes > 0 ? $"{t.Minutes} min" : null, t.Rated, t.Score,
    }.OfType<string>());

    /// <summary>Which box one looks at. In units of a page that is 1080 high.</summary>
    public const int PlateWide = 1100, PlateHigh = 170;
    public static Task<StorePainting> Plate(StoreTitle t, string section, double scale) => Paint((int)(PlateWide * scale), (int)(PlateHigh * scale), d =>
    {
        d.PushTransform(new ScaleTransform(scale, scale));
        d.DrawText(Text(section, 23, Gold, bold: true, wide: PlateWide - 10), new(0, 0));
        d.DrawText(Text(t.Name, 52, Colors.White, bold: true, wide: PlateWide - 10), new(-2, 30));
        d.DrawText(Text(Facts(t), 26, Rgb(0xD8D3CB), wide: PlateWide - 10), new(0, 108));
    });

    /// <summary>In the viewing room: what is on, and who has chosen it.</summary>
    public static async Task<StorePainting> Showing(StoreTitle t, string? by, string? part, double scale)
    {
        const int most = 1300;
        FormattedText[] Lines() => [Text("Now showing", 27, Gold, bold: true, wide: most), Text(t.Name, 66, Colors.White, bold: true, wide: most), Text(string.Join("  ·  ", new[] { part ?? (by is null ? Facts(t) : null), by is null ? null : $"Chosen by {by}" }.OfType<string>()), 27, Rgb(0xD8D3CB), wide: most)];
        var (wide, high) = (0.0, 0.0);
        await Paint(8, 8, _ => { var l = Lines(); (wide, high) = (l.Max(x => x.WidthIncludingTrailingWhitespace) + 8, l.Sum(x => x.Height) + 16); });
        return await Paint((int)Math.Ceiling(wide * scale), (int)Math.Ceiling(high * scale), d =>
        {
            d.PushTransform(new ScaleTransform(scale, scale));
            var y = 0.0;
            foreach (var l in Lines()) { d.DrawText(l, new((wide - l.WidthIncludingTrailingWhitespace) / 2, y)); y += l.Height + 6; }
        });
    }

    /// <summary>Beside the box in the hand.</summary>
    public const int AsideWide = 760, AsideHigh = 700;
    public static Task<StorePainting> Aside(StoreTitle t, PlexItem? full, string section, double scale) => Paint((int)(AsideWide * scale), (int)(AsideHigh * scale), d =>
    {
        d.PushTransform(new ScaleTransform(scale, scale));
        var lines = new List<(FormattedText Text, double Gap)> { (Text(section, 24, Gold, bold: true, wide: AsideWide), 4), (Text(t.Name, 64, Colors.White, bold: true, wide: AsideWide, lines: 3), 14), (Text(Facts(t), 27, Rgb(0xD8D3CB), wide: AsideWide), 26) };
        if ((full?.Summary ?? t.About) is { Length: > 0 } about) lines.Add((Text(about, 29, Rgb(0xEFEAE2), wide: AsideWide, lines: 7), 24));
        if (full?.Role is { Count: > 0 } cast) lines.Add((Text("With " + string.Join(", ", cast.Take(3).Select(r => r.Tag)), 25, Rgb(0xD8D3CB), wide: AsideWide, lines: 2), 0));
        var y = Math.Max(0, (AsideHigh - lines.Sum(l => l.Text.Height + l.Gap)) / 2);
        foreach (var (text, gap) in lines) { d.DrawText(text, new(0, y)); y += text.Height + gap; }
    });
}
