using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using VibeCast.Core;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace VibeCast;

/// <summary>Reads subtitles that are pictures, with the text recognition that Windows brings. Nothing leaves this PC.</summary>
internal static partial class LineReader
{
    /// <summary>For subtitles in that language. Null when Windows can't read it.</summary>
    /// <param name="tag">Such as "en" or "eng".</param>
    public static Func<PgsPicture, Task<string>>? For(string? tag)
    {
        if (Engine(tag) is not { } first) return null;
        var free = new System.Collections.Concurrent.ConcurrentBag<OcrEngine>([first]); // Each reads one at a time.
        return async picture =>
        {
            if (picture.Width > OcrEngine.MaxImageDimension || picture.Height > OcrEngine.MaxImageDimension) return "";
            using var image = SoftwareBitmap.CreateCopyFromBuffer(picture.Pixels.AsBuffer(), BitmapPixelFormat.Gray8, picture.Width, picture.Height);
            var engine = free.TryTake(out var one) ? one : OcrEngine.TryCreateFromLanguage(first.RecognizerLanguage);
            try { return Tidy(string.Join(' ', (await engine.RecognizeAsync(image)).Lines.Select(l => l.Text))); }
            finally { free.Add(engine); }
        };
    }

    private static OcrEngine? Engine(string? tag)
    {
        var all = OcrEngine.AvailableRecognizerLanguages;
        if (tag is { Length: > 1 })
        {
            // Two letters or three, with or without a country.
            var want = tag.Split('-', '_')[0];
            var one = all.FirstOrDefault(l => Of(l) is { } c && (c.TwoLetterISOLanguageName.Equals(want, StringComparison.OrdinalIgnoreCase) || c.ThreeLetterISOLanguageName.Equals(want, StringComparison.OrdinalIgnoreCase)));
            if (one is not null) return OcrEngine.TryCreateFromLanguage(one);
            // The letters are the same in many languages, but not in all.
            if (want is not ("en" or "eng" or "de" or "deu" or "ger" or "fr" or "fra" or "fre" or "es" or "spa" or "it" or "ita" or "nl" or "nld" or "dut" or "pt" or "por")) return null;
        }
        return OcrEngine.TryCreateFromUserProfileLanguages();
        static System.Globalization.CultureInfo? Of(Language l) { try { return new(l.LanguageTag); } catch (System.Globalization.CultureNotFoundException) { return null; } }
    }

    /// <summary>A stroke by itself is nearly always the word I.</summary>
    internal static string Tidy(string text) => Spaces().Replace(Stroke().Replace(text, "I"), " ").Trim();
    [GeneratedRegex(@"\||(?<![\w'’])l(?=['’](?:m|ll|ve|d)\b|\s)")] private static partial Regex Stroke();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
}
