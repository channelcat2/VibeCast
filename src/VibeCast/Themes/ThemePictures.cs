using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// Themes whose light was worked out ahead of time, as Holiday town: tools/HolidayTown builds the town and follows the light in it, and here come the pictures
/// of that light. The graphics card only puts them together and moves what is alive, so even a slow one has time left. All of it runs on the thread that draws.
/// </summary>
internal sealed unsafe partial class ThemePainter
{
    /// <summary>The days that have pictures, by the number of the holiday, or 10 and more for spring, summer, autumn and winter.</summary>
    private static readonly Dictionary<int, string> Dressed = new() { [1] = "newyear", [9] = "christmas", [13] = "winter" };

    private sealed class Town
    {
        public string Day = "";
        public nint Program;
        /// <summary>Light of the sky and where no sky is; warm light and how near; bulbs in four groups; marks; and what shines around both.</summary>
        public readonly Layer?[] Parts = new Layer?[6];
        public void Free() { foreach (var p in Parts) p?.Free(); Array.Clear(Parts); if (Program != 0) Marshal.Release(Program); Program = 0; }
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

    /// <summary>Puts the pictures of the day where the program reads them. Gives the program, or 0 when this day has none.</summary>
    private nint Dress(in ThemeMoment now)
    {
        if (!_dresses) return 0;
        var k = (int)(now.Holiday.X + 0.5f);
        if (k == 0) k = 10 + Math.Clamp((int)now.Time.Z, 0, 3);
        if (!Dressed.TryGetValue(k, out var day)) { if (_town is not null) { _town.Free(); _town = null; } return 0; }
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
        return _town.Program;
    }

    private void Fill(Town t)
    {
        // Reading them takes longest, and each can be read by itself.
        var names = new[] { "sky", "warm", "bulbs", "about", "marks", "glow", "shine" };
        var all = new (byte[] Dots, int Width, int Height)[names.Length];
        Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => all[i] = Dots($"town-{t.Day}-{names[i]}.jpg"));
        // About goes into the fourth numbers of the first three: 2 is where no sky is, 1 how near, 0 the fourth group. Blue comes first in a picture.
        var about = all[3].Dots;
        for (var i = 0; i < 3; i++)
        {
            var (dots, from) = (all[i].Dots, i switch { 0 => 0, 1 => 1, _ => 2 });
            for (int p = 3, n = Math.Min(dots.Length, about.Length); p < n; p += 4) dots[p] = about[p - 3 + from];
        }
        var made = Code("town.hlsl", "Show", "ps_5_0");
        nint program;
        fixed (byte* code = made) Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, int>)At(_device, 15))(_device, code, (nuint)made.Length, 0, &program));
        t.Program = program;
        var part = 0;
        foreach (var i in new[] { 0, 1, 2, 4, 5, 6 })
        {
            var (dots, w, h) = all[i];
            var l = t.Parts[part++] = new Layer { Width = w, Height = h };
            nint p;
            fixed (byte* bytes = dots)
            {
                var f = new Filling { Data = (nint)bytes, Line = (uint)w * 4 };
                var d = new TextureDesc { Width = (uint)w, Height = (uint)h, Mips = 1, Array = 1, Format = Bgra, Samples = 1, Usage = 1, Bind = 8 };
                Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &d, &f, &p)); l.Texture = p;
            }
            Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, l.Texture, 0, &p)); l.View = p;
        }
    }

    private static (byte[] Dots, int Width, int Height) Dots(string name)
    {
        using var s = Picture(name);
        var frame = BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
        var plain = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
        var dots = new byte[plain.PixelWidth * plain.PixelHeight * 4];
        plain.CopyPixels(dots, plain.PixelWidth * 4, 0);
        return (dots, plain.PixelWidth, plain.PixelHeight);
    }

    /// <summary>A picture among the files of the themes.</summary>
    public static Func<string, Stream> Picture { get; set; } = name => typeof(ThemePainter).Assembly.GetManifestResourceStream("themes/" + name) ?? throw new FileNotFoundException(name);
}
