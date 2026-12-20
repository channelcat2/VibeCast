using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Artwork: memory first, then disk, then the server. Decoding never touches the UI thread.</summary>
public sealed class ImageLoader(PlexServer server, string serverId)
{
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
    public async Task<BitmapSource?> LoadAsync(string key, int decodeWidth, CancellationToken ct)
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
                    data = await server.GetImageAsync(key, ct).ConfigureAwait(false);
                    try
                    {
                        Directory.CreateDirectory(Folder);
                        var tmp = $"{file}.{Guid.NewGuid():N}";
                        await File.WriteAllBytesAsync(tmp, data, CancellationToken.None).ConfigureAwait(false);
                        File.Move(tmp, file, true);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the cache is optional */ }
                }
                try { return Store(key, Decode(data, decodeWidth)); }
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
        b.DecodePixelWidth = width;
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
