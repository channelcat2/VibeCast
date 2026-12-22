using System.IO;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// The picture on an app's tile, in two layers: what is far away, and what stands in front of it and moves a little more. tools/tiles draws them.
/// A plugin brings its own as files beside its library, named after its app: retro-back.jpg and retro-front.png.
/// </summary>
internal sealed record TileArt(Func<Stream?> Back, Func<Stream?> Front)
{
    /// <summary>Of an app that comes with VibeCast.</summary>
    public static TileArt Own(string name)
    {
        static Stream? Open(string file) => typeof(TileArt).Assembly.GetManifestResourceStream("tiles/" + file);
        return new(() => Open(name + "-back.jpg"), () => Open(name + "-front.png"));
    }

    /// <summary>Of a plugin. Null when it has none, or a name that leads somewhere else.</summary>
    public static TileArt? In(string folder, string app)
    {
        if (app.Length == 0 || app.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        string? Find(string layer) => new[] { ".jpg", ".png" }.Select(end => Path.Combine(folder, $"{app}-{layer}{end}")).FirstOrDefault(File.Exists);
        if (Find("back") is not { } back) return null;
        var front = Find("front");
        return new(() => File.OpenRead(back), () => front is null ? null : File.OpenRead(front));
    }

    /// <summary>Reads both on another thread, no larger than they are shown. A picture that cannot be read is left out.</summary>
    public Task<(BitmapSource? Back, BitmapSource? Front)> Load(int width) => Task.Run(() => (Read(Back, width), Read(Front, width)));

    private static BitmapSource? Read(Func<Stream?> open, int width)
    {
        try
        {
            using var s = open();
            if (s is null) return null;
            var b = new BitmapImage();
            b.BeginInit();
            (b.CacheOption, b.CreateOptions, b.DecodePixelWidth, b.StreamSource) = (BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, width, s);
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
