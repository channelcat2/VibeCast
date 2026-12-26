using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// Themes whose light was worked out ahead of time: tools/HolidayTown builds Holiday town and follows the light in it, tools/NorthernTrees grows the trees of Northern lights, tools/Rooms does so for Fireside, Neon drive
/// and Arcade, and here come the pictures of that light. The graphics card only puts them together and moves what is alive, so even a slow one has time left.
/// All of it runs on the thread that draws.
/// </summary>
internal sealed unsafe partial class ThemePainter
{
    /// <summary>The days of Holiday town, by the number of the holiday, or 10 and more for spring, summer, autumn and winter.</summary>
    private static readonly Dictionary<int, string> Dressed = new() { [1] = "newyear", [2] = "lunarnewyear", [3] = "valentines", [4] = "stpatricks", [5] = "easter", [6] = "independence", [7] = "halloween", [8] = "thanksgiving", [9] = "christmas", [10] = "spring", [11] = "summer", [12] = "autumn", [13] = "winter" };

    /// <summary>Where the windows and garlands of Holiday town are, the same on every day.</summary>
    private const string Rooms = "town-rooms.png";

    /// <summary>What a theme with pictures wears, in the order of the pictures its program reads from t1 on. Cover is a picture as large, of which one colour goes into the
    /// fourth number of each dot. Blue comes first in a picture: 0 is blue, 1 green and 2 red.</summary>
    private static readonly Dictionary<string, (string Name, string? Cover, int Colour)[]> Worn = new()
    {
        ["holidays"] = [("sky", "about", 0), ("warm", "about", 1), ("bulbs", "about", 2), ("marks", null, 0), ("glow", null, 0), ("shine", null, 0), (Rooms, null, 0)],
        ["fireside"] = [("fire", "about", 2), ("lamps", "about", 1), ("bulbs", null, 0), ("day", null, 0), ("flames", null, 0), ("view", null, 0), ("cat", null, 0)],
        ["neon"] = [("far", "far-cover", 1), ("walls", null, 0)],
        ["lights"] = [("trees", "cover", 1), ("range", "air", 1), ("air", null, 0), ("stars", "milky", 1)],
        ["arcade"] = [("still", "about", 2), ("neon", "about", 1), ("glow", null, 0), ("cranes", "shape", 2), ("chase", null, 0)],
    };

    /// <summary>The pictures that are on the graphics card.</summary>
    private sealed class Clothes((string Name, string? Cover, int Colour)[] parts, string of)
    {
        /// <summary>What their files are called before the part: the name of the theme, or the town and the day.</summary>
        public readonly string Of = of;
        public readonly (string Name, string? Cover, int Colour)[] Names = parts;
        public readonly Layer?[] Parts = new Layer?[parts.Length];
        public void Free() { foreach (var p in Parts) p?.Free(); Array.Clear(Parts); }
    }
    private Clothes? _town;
    /// <summary>The theme that is on, if it has pictures.</summary>
    private string? _dresses;

    /// <summary>Another theme was taken. One that has pictures gets them with the first picture it draws.</summary>
    private void TakeTown(string name)
    {
        _town?.Free();
        _town = null;
        _dresses = Worn.ContainsKey(name) ? name : null;
    }

    /// <summary>Puts the pictures where the program of the theme reads them. Holiday town has some of its own for each day.</summary>
    private void Dress(in ThemeMoment now)
    {
        if (_dresses is not { } theme) return;
        var of = theme;
        if (theme == "holidays")
        {
            var k = (int)(now.Holiday.X + 0.5f);
            if (k == 0) k = 10 + Math.Clamp((int)now.Time.Z, 0, 3);
            of = "town-" + Dressed.GetValueOrDefault(k, "winter");
        }
        if (_town?.Of != of)
        {
            _town?.Free();
            _town = null;
            var t = new Clothes(Worn[theme], of);
            try { Fill(t); } catch { t.Free(); throw; }
            _town = t;
        }
        var parts = _town.Parts;
        var views = stackalloc nint[parts.Length];
        for (var i = 0; i < parts.Length; i++) views[i] = parts[i]!.View;
        ((delegate* unmanaged<nint, uint, uint, nint*, void>)At(_context, 8))(_context, 1, (uint)parts.Length, views);
    }

    private void Fill(Clothes t)
    {
        // Reading them takes longest, and each can be read by itself.
        var names = t.Names.Select(p => p.Name).Concat(t.Names.Select(p => p.Cover).OfType<string>()).Distinct().ToArray();
        var all = new (nint Dots, int Width, int Height)[names.Length];
        try
        {
            Parallel.For(0, names.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => all[i] = Dots(names[i] == Rooms ? Rooms : $"{t.Of}-{names[i]}.jpg"));
            for (var i = 0; i < t.Names.Length; i++)
            {
                var (name, cover, colour) = t.Names[i];
                var one = all[Array.IndexOf(names, name)];
                if (cover is not null)
                {
                    var over = all[Array.IndexOf(names, cover)];
                    byte* from = (byte*)over.Dots, dots = (byte*)one.Dots;
                    for (long p = 3, n = Math.Min(Bytes(one), Bytes(over)); p < n; p += 4) dots[p] = from[p - 3 + colour];
                }
                var (data, w, h) = one;
                var l = t.Parts[i] = new Layer { Width = w, Height = h };
                nint made;
                // What comes nearer from far away needs its light in every size.
                var sizes = t.Of == "neon";
                var f = new Filling { Data = data, Line = (uint)w * 4 };
                var d = new TextureDesc { Width = (uint)w, Height = (uint)h, Mips = sizes ? 0u : 1, Array = 1, Format = Bgra, Samples = 1, Usage = sizes ? 0u : 1, Bind = sizes ? 0x28u : 8, Misc = sizes ? 1u : 0 };
                Check(((delegate* unmanaged<nint, TextureDesc*, Filling*, nint*, int>)At(_device, 5))(_device, &d, sizes ? null : &f, &made)); l.Texture = made;
                Check(((delegate* unmanaged<nint, nint, nint, nint*, int>)At(_device, 7))(_device, l.Texture, 0, &made)); l.View = made;
                if (sizes)
                {
                    ((delegate* unmanaged<nint, nint, uint, nint, void*, uint, uint, void>)At(_context, 48))(_context, l.Texture, 0, 0, (void*)data, (uint)w * 4, 0);
                    ((delegate* unmanaged<nint, nint, void>)At(_context, 54))(_context, l.View);
                }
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
