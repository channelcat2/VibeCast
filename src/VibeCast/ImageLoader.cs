using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Artwork: memory first, then disk, then the server. Decoding never touches the UI thread.</summary>
public sealed class ImageLoader(PlexServer? server, string serverId)
{
    /// <summary>For artwork of the streaming services. Their addresses are whole ones, and Plex and its token have no part in it.</summary>
    public static ImageLoader Web { get; } = new(null, "web");
    private static readonly System.Net.Http.HttpClient WebClient = new() { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 20 << 20 };

    private static async Task<byte[]> FetchAsync(string url, CancellationToken ct)
    {
        try { return await WebClient.GetByteArrayAsync(url, ct).ConfigureAwait(false); }
        // Not every YouTube video has a large picture.
        catch (System.Net.Http.HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound && url.EndsWith("/hq720.jpg"))
        {
            return await WebClient.GetByteArrayAsync(url.Replace("/hq720.jpg", "/hqdefault.jpg"), ct).ConfigureAwait(false);
        }
    }

    /// <summary>The loader for a title, and the address of one of its pictures.</summary>
    public static (ImageLoader From, string Key) For(PlexItem item, string picture, int width, int height, ImageLoader plex) =>
        item.Web is null && item.Found is null && item.Catalog is null ? (plex, PlexServer.ImagePath(picture, width, height)) : (Web, picture);

    private const long MemoryLimit = 256L << 20, DiskLimit = 512L << 20;
    private static readonly string Folder = Path.Combine(Settings.Folder, "images");

    private readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource Image, long Bytes)>> _map = [];
    private readonly LinkedList<(string Key, BitmapSource Image, long Bytes)> _recent = [];
    private readonly SemaphoreSlim _gate = new(8);
    private long _bytes;

    public BitmapSource? TryGet(string key)
    {
        lock (_map)
        {
            if (!_map.TryGetValue(key, out var node)) return null;
            _recent.Remove(node);
            _recent.AddFirst(node);
            return node.Value.Image;
        }
    }

    /// <summary>Returns null when there is no such artwork or the server cannot be reached.</summary>
    /// <param name="keep">False for one that is put somewhere else at once, so that it takes no room in memory from others.</param>
    public async Task<BitmapSource?> LoadAsync(string key, int decodeWidth, CancellationToken ct, bool keep = true)
    {
        if (TryGet(key) is { } hit) return hit;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                ct.ThrowIfCancellationRequested();
                var file = Path.Combine(Folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serverId + key)), 0, 16));
                byte[] data;
                if (File.Exists(file)) data = await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false);
                else
                {
                    data = await (server is null ? FetchAsync(key, ct) : server.GetImageAsync(key, ct)).ConfigureAwait(false);
                    try
                    {
                        Directory.CreateDirectory(Folder);
                        var tmp = $"{file}.{Guid.NewGuid():N}";
                        await File.WriteAllBytesAsync(tmp, data, CancellationToken.None).ConfigureAwait(false);
                        File.Move(tmp, file, true);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the cache is optional */ }
                }
                try { var image = Decode(data, decodeWidth); return keep ? Store(key, image) : image; }
                catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException)
                {
                    try { File.Delete(file); } catch (IOException) { }
                    return null;
                }
            }, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
        finally { _gate.Release(); }
    }

    private static BitmapImage Decode(byte[] data, int width)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width > 0) b.DecodePixelWidth = width;
        b.StreamSource = new MemoryStream(data, false);
        b.EndInit();
        b.Freeze();
        return b;
    }

    private BitmapSource Store(string key, BitmapSource image)
    {
        var bytes = (long)image.PixelWidth * image.PixelHeight * 4;
        lock (_map)
        {
            if (_map.TryGetValue(key, out var old)) return old.Value.Image;
            _map[key] = _recent.AddFirst((key, image, bytes));
            _bytes += bytes;
            while (_bytes > MemoryLimit && _recent.Last is { } last)
            {
                _recent.RemoveLast();
                _map.Remove(last.Value.Key);
                _bytes -= last.Value.Bytes;
            }
        }
        return image;
    }

    public static void TrimDisk()
    {
        try
        {
            long total = 0;
            foreach (var f in new DirectoryInfo(Folder).EnumerateFiles().OrderByDescending(f => f.LastWriteTimeUtc))
                if ((total += f.Length) > DiskLimit) f.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
