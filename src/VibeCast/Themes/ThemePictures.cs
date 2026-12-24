using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// Themes whose light was worked out ahead of time, as Holiday town: tools/HolidayTown builds the town and follows the light in it, and here come the pictures
/// of that light. The graphics card only puts them together and moves what is alive, so even a slow one has time left. All of it runs on the thread that draws.
/// </summary>
internal sealed unsafe partial class ThemePainter
{
    /// <summary>The days, by the number of the holiday, or 10 and more for spring, summer, autumn and winter.</summary>
    private static readonly Dictionary<int, string> Dressed = new() { [1] = "newyear", [2] = "lunarnewyear", [3] = "valentines", [4] = "stpatricks", [5] = "easter", [6] = "independence", [7] = "halloween", [8] = "thanksgiving", [9] = "christmas", [10] = "spring", [11] = "summer", [12] = "autumn", [13] = "winter" };

    private sealed class Town
    {
        public string Day = "";
        /// <summary>Light of the sky and where no sky is; warm light and how near; bulbs in four groups; marks; and what shines around both.</summary>
        public readonly Layer?[] Parts = new Layer?[6];
        public void Free() { foreach (var p in Parts) p?.Free(); Array.Clear(Parts); }
    }
    private Town? _town;
    private bool _dresses;

    /// <summary>Another theme was taken. One that has pictures gets them with the first picture it draws.</summary>
    private void TakeTown(string name)
    {
        _town?.Free();
        _town = null;
        _dresses = name == "holidays";
    }

    /// <summary>Puts the pictures of the day where the program of Holiday town reads them.</summary>
    private void Dress(in ThemeMoment now)
    {
        if (!_dresses) return;
        var k = (int)(now.Holiday.X + 0.5f);
        if (k == 0) k = 10 + Math.Clamp((int)now.Time.Z, 0, 3);
        var day = Dressed.GetValueOrDefault(k, "winter");
        if (_town?.Day != day)
        {
            _town?.Free();
            _town = null;
            var t = new Town { Day = day };
            try { Fill(t); } catch { t.Free(); throw; }
            _town = t;
        }
        var views = stackalloc nint[6];
        for (var i = 0; i < 6; i++) views[i] = _town.Parts[i]!.View;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 8))(_context, 1, 6, views);
    }

    private void Fill(Town t)
    {
        // Reading them takes longest, and each can be read by itself.
        var names = new[] { "sky", "warm", "bulbs", "about", "marks", "glow", "shine" };
        var all = new (nint Dots, int Width, int Height)[names.Length];
        try
        {
            Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => all[i] = Dots($"town-{t.Day}-{names[i]}.jpg"));
            // About goes into the fourth numbers of the first three: 2 is where no sky is, 1 how near, 0 the fourth group. Blue comes first in a picture.
            var about = (byte*)all[3].Dots;
            for (var i = 0; i < 3; i++)
            {
                var dots = (byte*)all[i].Dots;
                var from = i switch { 0 => 0, 1 => 1, _ => 2 };
                for (long p = 3, n = Math.Min(Bytes(all[i]), Bytes(all[3])); p < n; p += 4) dots[p] = about[p - 3 + from];
            }
            var part = 0;
            foreach (var i in new[] { 0, 1, 2, 4, 5, 6 })
            {
                var (dots, w, h) = all[i];
                var l = t.Parts[part++] = new Layer { Width = w, Height = h };
                nint p;
                var f = new Filling { Data = dots, Line = (uint)w * 4 };
                var d = new TextureDesc { Width = (uint)w, Height = (uint)h, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Usage = 1, Bind = 8 };
                Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &d, &f, &p)); l.Texture = p;
                Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, l.Texture, 0, &p)); l.View = p;
            }
        }
        finally
        {
            foreach (var (dots, _, _) in all) NativeMemory.Free((void*)dots);
        }

        static long Bytes((nint, int Width, int Height) one) => one.Width * 4L * one.Height;
    }

    /// <summary>The dots of a picture, in memory that whoever asks frees. In memory of .NET, a day would keep some 100 MB long after the graphics card has them.</summary>
    private static (nint Dots, int Width, int Height) Dots(string name)
    {
        using var s = Picture(name);
        // Decoded only while it is copied, so that nothing else keeps the dots.
        var frame = BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        var plain = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
        int w = plain.PixelWidth, h = plain.PixelHeight, line = w * 4;
        var dots = (nint)NativeMemory.Alloc((nuint)line * (nuint)h);
        try { plain.CopyPixels(new Int32Rect(0, 0, w, h), dots, line * h, line); }
        catch { NativeMemory.Free((void*)dots); throw; }
        return (dots, w, h);
    }

    /// <summary>A picture among the files of the themes.</summary>
    public static Func<string, Stream> Picture { get; set; } = name => typeof(ThemePainter).Assembly.GetManifestResourceStream("themes/" + name) ?? throw new FileNotFoundException(name);
}
