using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The land around a place as it really is, for Airplanes: how high it is, what it looks like from above, where water is and where lights shine at night.
/// It is put together once for a place, out of pictures that cost nothing and want no account, and kept on this PC. Everything in it lies as raised() and
/// landuv() in planes.hlsl want it: fine in the middle and ever coarser away from it.
/// <list type="bullet">
/// <item>How it looks: Sentinel-2 cloudless 2016 by EOX (CC BY 4.0), four pictures.</item>
/// <item>How high it is: Terrain Tiles, on the open data of AWS, some 60 to 100 small ones.</item>
/// <item>Its lights: Earth at Night 2012, from NASA's Global Imagery Browse Services, two pictures.</item>
/// </list>
/// They are only told the place to a tenth of a degree, about ten kilometres.
/// </summary>
internal sealed partial class TrueLand
{
    /// <summary>What has to be said wherever it shows.</summary>
    public const string Credits = "Land: EOxCloudless https://cloudless.eox.at by EOX IT Services GmbH\n(Contains modified Copernicus Sentinel data 2016 & 2017),\nheights from Terrain Tiles, night lights from NASA GIBS";

    public const int Looks = 4096, Highs = 2048, Levels = 11;
    /// <summary>How far each of the pictures goes, one within the other.</summary>
    private static readonly double[] Rings = [5.2, 13.5, 35, Reach];
    private const int Small = 512, Kept = 12;
    private static readonly byte[] Sign = "VCLAND03"u8.ToArray();

    /// <summary>Kilometres in one measure of the picture that this land is made for.</summary>
    public float Unit { get; private init; }
    /// <summary>What a kilometre of height is in it. More than along the ground, for from up there mountains look flat, but less than for the planes.</summary>
    public float HighUp => HighUpOf(Unit);
    /// <summary>What counts as the ground here, in metres. Around Denver that is high up, and the planes would seem to fly far over it.</summary>
    public float Floor { get; private init; }
    /// <summary>From where on snow stays all year here, in metres.</summary>
    public float Snow { get; private init; }

    private readonly string _file;
    private readonly short[] _low; // The highest there is in each part, for the camera.
    private Cards? _cards;

    private TrueLand(string file, short[] low) => (_file, _low) = (file, low);

    // ---- For the camera ----

    /// <summary>How high the land is there, in the measure of the picture.</summary>
    public float Height(double x, double z)
    {
        var (u, v) = (Math.Clamp(At(x) * Small - 0.5, 0, Small - 1.001), Math.Clamp(At(z) * Small - 0.5, 0, Small - 1.001));
        var (i, j) = ((int)u, (int)v);
        var (a, b) = (u - i, v - j);
        double H(int k, int l) => _low[l * Small + k];
        var h = (H(i, j) * (1 - a) + H(i + 1, j) * a) * (1 - b) + (H(i, j + 1) * (1 - a) + H(i + 1, j + 1) * a) * b;
        return Math.Max(0, (float)(h - Floor) / 1000 * HighUp);
    }

    // ---- For the graphics card ----

    /// <summary>What goes to the graphics card: the looks in blocks (BC1) with all smaller sizes, and four half numbers for each spot, see Land in planes.hlsl.</summary>
    internal sealed record Cards(byte[] Looks, Half[] Highs);

    /// <summary>Gives it away, for it is large. Whoever asks again gets it out of the file.</summary>
    public Cards? Take()
    {
        var c = Interlocked.Exchange(ref _cards, null);
        try { return c ?? Unpack(_file)?.Cards; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    // ---- What is kept ----

    private static string Name(RoughPlace at, int miles) => string.Create(CultureInfo.InvariantCulture, $"{at.Latitude:0.0}_{at.Longitude:0.0}_{miles}.land");
    public static bool Has(string folder, RoughPlace at, int miles) => File.Exists(Path.Combine(folder, Name(at, miles)));
    /// <summary>Near the poles these maps end.</summary>
    public static bool Can(RoughPlace at) => Math.Abs(at.Latitude) < 66;

    /// <summary>One that is there already.</summary>
    public static TrueLand? Open(string folder, RoughPlace at, int miles)
    {
        var file = Path.Combine(folder, Name(at, miles));
        if (!File.Exists(file)) return null;
        try
        {
            if (Unpack(file) is not { } all) { File.Delete(file); return null; }
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
            return new(file, all.Low) { Unit = all.Unit, Floor = all.Floor, Snow = SnowOf(at.Latitude), _cards = all.Cards };
        }
        catch (InvalidDataException) { try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static (Cards Cards, short[] Low, float Unit, float Floor)? Unpack(string file)
    {
        using var s = File.OpenRead(file);
        using var r = new BinaryReader(s);
        if (!r.ReadBytes(Sign.Length).AsSpan().SequenceEqual(Sign)) return null;
        var (unit, floor) = (r.ReadSingle(), r.ReadSingle());
        using var packed = new BrotliStream(s, CompressionMode.Decompress);
        var looks = new byte[LooksSize];
        var bytes = new byte[Highs * Highs * 2];
        var light = new byte[Highs * Highs / 4];
        try { packed.ReadExactly(looks); packed.ReadExactly(bytes); packed.ReadExactly(light); }
        catch (EndOfStreamException) { return null; }
        var high = new short[Highs * Highs];
        // The upper halves of all numbers come first, as they are packed better that way. Each is how much more it is than the one before it.
        Parallel.For(0, Highs, y => { short h = 0; for (var i = y * Highs; i < (y + 1) * Highs; i++) high[i] = h += (short)(bytes[i] << 8 | bytes[Highs * Highs + i]); });
        return (new(looks, Numbers(high, light, unit, floor)), Lower(high), unit, floor);
    }

    private static void Pack(string file, byte[] looks, short[] high, byte[] light, float unit, float floor)
    {
        var bytes = new byte[Highs * Highs * 2];
        for (var y = 0; y < Highs; y++) { short h = 0; for (var i = y * Highs; i < (y + 1) * Highs; i++) { var d = (short)(high[i] - h); h = high[i]; (bytes[i], bytes[Highs * Highs + i]) = ((byte)(d >> 8), (byte)d); } }
        var part = file + ".part";
        using (var s = File.Create(part))
        {
            using var w = new BinaryWriter(s);
            w.Write(Sign); w.Write(unit); w.Write(floor); w.Flush();
            using var packed = new BrotliStream(s, CompressionLevel.Fastest);
            packed.Write(looks); packed.Write(bytes); packed.Write(light);
        }
        File.Move(part, file, true);
        foreach (var old in new DirectoryInfo(Path.GetDirectoryName(file)!).GetFiles("*.land").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Kept))
            try { old.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Height, how it changes to the east and to the north, and the lights at night.</summary>
    private static Half[] Numbers(short[] high, byte[] light, float unit, float floor)
    {
        var all = new Half[Highs * Highs * 4];
        var up = HighUpOf(unit) / 1000;
        var away = new float[Highs];
        for (var i = 0; i < Highs; i++) away[i] = (float)From((i + 0.5) / Highs);
        Parallel.For(0, Highs, y =>
        {
            var (below, above) = (Math.Max(0, y - 1), Math.Min(Highs - 1, y + 1));
            for (var x = 0; x < Highs; x++)
            {
                var (left, right) = (Math.Max(0, x - 1), Math.Min(Highs - 1, x + 1));
                float H(int i, int j) => Math.Max(0, high[j * Highs + i] - floor) * up;
                var o = (y * Highs + x) * 4;
                all[o] = (Half)((high[y * Highs + x] - floor) * up);
                all[o + 1] = (Half)((H(right, y) - H(left, y)) / (away[right] - away[left]));
                all[o + 2] = (Half)((H(x, above) - H(x, below)) / (away[above] - away[below]));
                all[o + 3] = (Half)(light[y / 2 * (Highs / 2) + x / 2] / 255f);
            }
        });
        return all;
    }

    private static short[] Lower(short[] high)
    {
        const int k = Highs / Small;
        var low = new short[Small * Small];
        for (var y = 0; y < Highs; y++) for (var x = 0; x < Highs; x++) { ref var l = ref low[y / k * Small + x / k]; if (y % k == 0 && x % k == 0 || high[y * Highs + x] > l) l = high[y * Highs + x]; }
        return low;
    }

    // ---- Getting it ----

    private static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10), UseCookies = false, MaxConnectionsPerServer = 4 })
    {
        Timeout = TimeSpan.FromSeconds(100), MaxResponseContentBufferSize = 16 << 20, DefaultRequestHeaders = { { "User-Agent", "VibeCast/1.0" } },
    };

    /// <summary>Where it is on the map that all of them use, in its metres.</summary>

    /// <summary>Part of the map as a picture, blue, green and red, with its first line in the north.</summary>
    private sealed record Sheet(byte[] Bytes, int Width, int Height, double Left, double Bottom, double Right, double Top);
    private sealed record Heights(short[] Metres, int Width, int High, double Left, double Top, double Pixel);

    /// <summary>
    /// Gets what is missing and puts it together, which takes about a minute. What came is kept until all is there, so that nothing is asked for twice when the
    /// network goes away in between.
    /// </summary>
    public static async Task<TrueLand?> Make(string folder, RoughPlace at, int miles, CancellationToken stop = default, bool keep = false)
    {
        var parts = Path.Combine(folder, "parts", Path.GetFileNameWithoutExtension(Name(at, miles)));
        Directory.CreateDirectory(parts);
        var unit = miles * Plane.KmPerNauticalMile / 12;
        var looks = new Sheet[Rings.Length]; var heights = new Heights[Rings.Length]; var lights = new Sheet?[Rings.Length];
        // The large pictures take some twelve seconds each until they are made there, so two are asked for at a time.
        using var two = new SemaphoreSlim(2);
        async Task Ring(int i)
        {
            var ring = Rings[i];
            await two.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                var (l, r) = (Longitude(at, -ring * unit), Longitude(at, ring * unit));
                var (left, right, bottom, top) = (MapX(l), MapX(r), MapY(Latitude(at, -ring * unit)), MapY(Latitude(at, ring * unit)));
                looks[i] = await Picture(parts, left, bottom, right, top, 2048, "https://tiles.maps.eox.at/wms?service=WMS&version=1.1.1&request=GetMap&layers=s2cloudless_3857&styles=&srs=EPSG:3857&format=image/jpeg", stop).ConfigureAwait(false);
                heights[i] = await High(parts, left, bottom, right, top, ring < 20 ? 5 : 3, stop).ConfigureAwait(false);
                if (ring is 13.5 or Reach) lights[i] = await Picture(parts, left, bottom, right, top, 1024, "https://gibs.earthdata.nasa.gov/wms/epsg3857/best/wms.cgi?service=WMS&version=1.1.1&request=GetMap&layers=VIIRS_CityLights_2012&styles=&srs=EPSG:3857&format=image/jpeg", stop).ConfigureAwait(false);
            }
            finally { two.Release(); }
        }
        await Task.WhenAll(Enumerable.Range(0, Rings.Length).Select(Ring)).ConfigureAwait(false);
        return await Task.Factory.StartNew(() =>
        {
            Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
            Compose(Path.Combine(folder, Name(at, miles)), at, (float)unit, looks, heights, [.. lights.OfType<Sheet>()]);
            if (!keep) try { Directory.Delete(parts, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Array.Clear(looks); Array.Clear(heights); Array.Clear(lights);
            GC.Collect(2, GCCollectionMode.Optimized, false); // Some hundred megabytes that nobody needs any more.
            return Open(folder, at, miles);
        }, stop, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
    }

    // The same as in Airspace, so that a plane is over what it is really over.
    private static double Latitude(RoughPlace at, double north) => at.Latitude + north / 110.57;
    private static double Longitude(RoughPlace at, double east) => at.Longitude + east / (111.32 * Math.Cos(at.Latitude * Math.PI / 180));

    private static async Task<byte[]> Get(string parts, string address, CancellationToken stop)
    {
        var file = Path.Combine(parts, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)))[..24]);
        if (File.Exists(file)) return await File.ReadAllBytesAsync(file, stop).ConfigureAwait(false);
        // A server that is busy for a moment is asked once more, and then once again, before all of it has to wait for minutes.
        for (var again = 0; ; again++)
            try { return await Ask(file, address, stop).ConfigureAwait(false); }
            catch (Exception e) when (again < 2 && !stop.IsCancellationRequested && e is HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError } or OperationCanceledException or IOException)
            {
                await Task.Delay(TimeSpan.FromSeconds(again == 0 ? 4 : 15), stop).ConfigureAwait(false);
            }
    }

    private static async Task<byte[]> Ask(string file, string address, CancellationToken stop)
    {
        using var answer = await Http.GetAsync(address, stop).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        // When it is busy it can send a page instead.
        if (answer.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) throw new HttpRequestException("not a picture", null, HttpStatusCode.ServiceUnavailable);
        var bytes = await answer.Content.ReadAsByteArrayAsync(stop).ConfigureAwait(false);
        await File.WriteAllBytesAsync(file + ".part", bytes, stop).ConfigureAwait(false);
        File.Move(file + ".part", file, true);
        return bytes;
    }

    private static (byte[] Bytes, int Width, int Height) Read(byte[] file)
    {
        try
        {
            using var s = new MemoryStream(file);
            var f = new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgr24, null, 0);
            var bytes = new byte[f.PixelWidth * f.PixelHeight * 3];
            f.CopyPixels(bytes, f.PixelWidth * 3, 0);
            return (bytes, f.PixelWidth, f.PixelHeight);
        }
        catch (Exception e) when (e is FileFormatException or NotSupportedException or COMException or ArgumentException or OverflowException) { throw new InvalidDataException("not a picture", e); }
    }

    /// <summary>One picture, or two beside each other where the map ends in the Pacific.</summary>
    private static async Task<Sheet> Picture(string parts, double left, double bottom, double right, double top, int size, string address, CancellationToken stop)
    {
        var all = new byte[size * size * 3];
        var cut = left < -World ? -World : right > World ? World : double.NaN;
        var pieces = double.IsNaN(cut) ? [(left, right)] : new[] { (left, cut), (cut, right) };
        foreach (var (from, to) in pieces)
        {
            var (x0, x1) = ((int)Math.Round((from - left) / (right - left) * size), (int)Math.Round((to - left) / (right - left) * size));
            if (x1 <= x0) continue;
            var turn = from < -World - 1 ? 2 * World : to > World + 1 ? -2 * World : 0;
            var (bytes, w, h) = Read(await Get(parts, string.Create(CultureInfo.InvariantCulture, $"{address}&width={x1 - x0}&height={size}&bbox={from + turn:0},{bottom:0},{to + turn:0},{top:0}"), stop).ConfigureAwait(false));
            if (w != x1 - x0 || h != size) throw new InvalidDataException("a picture of another size");
            for (var y = 0; y < size; y++) Buffer.BlockCopy(bytes, y * w * 3, all, (y * size + x0) * 3, w * 3);
        }
        return new(all, size, size, left, bottom, right, top);
    }

    private static async Task<Heights> High(string parts, double left, double bottom, double right, double top, double across, CancellationToken stop)
    {
        var zoom = Math.Clamp((int)Math.Floor(Math.Log2(2 * World / (right - left) * across)), 1, 13);
        var n = 1 << zoom;
        var one = 2 * World / n;
        var (x0, x1, y0, y1) = ((int)Math.Floor((left + World) / one), (int)Math.Floor((right + World) / one), Math.Max(0, (int)Math.Floor((World - top) / one)), Math.Min(n - 1, (int)Math.Floor((World - bottom) / one)));
        var wide = (x1 - x0 + 1) * 256;
        var metres = new short[wide * (y1 - y0 + 1) * 256];
        var tiles = Enumerable.Range(y0, y1 - y0 + 1).SelectMany(y => Enumerable.Range(x0, x1 - x0 + 1).Select(x => (x, y)));
        await Parallel.ForEachAsync(tiles, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = stop }, async (t, ct) =>
        {
            var (bytes, w, h) = Read(await Get(parts, $"https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{zoom}/{((t.x % n) + n) % n}/{t.y}.png", ct).ConfigureAwait(false));
            if (w != 256 || h != 256) throw new InvalidDataException("a tile of another size");
            for (var y = 0; y < 256; y++)
                for (var x = 0; x < 256; x++)
                {
                    var i = (y * 256 + x) * 3;
                    metres[((t.y - y0) * 256 + y) * wide + (t.x - x0) * 256 + x] = (short)Math.Clamp(Math.Round(bytes[i + 2] * 256 + bytes[i + 1] + bytes[i] / 256.0 - 32768), -12000, 9000);
                }
        }).ConfigureAwait(false);
        return new(metres, wide, (y1 - y0 + 1) * 256, x0 * one - World, World - y0 * one, one / 256);
    }

    // ---- Putting it together ----

    /// <summary>Which of the pictures a spot is taken from, and how much of the next one is in it, so that no edge shows.</summary>
    private static (int Ring, float Next) RingOf(double x, double z, int[]? of = null)
    {
        var r = Math.Max(Math.Abs(x), Math.Abs(z));
        var count = of?.Length ?? Rings.Length;
        for (var i = 0; i < count - 1; i++)
        {
            var edge = Rings[of?[i] ?? i];
            if (r < edge * 0.99) return (i, (float)Math.Clamp((r / edge - 0.80) / 0.18, 0, 1));
        }
        return (count - 1, 0);
    }

    private static int LooksSize { get { var all = 0; for (int i = 0, w = Looks; i < Levels; i++, w /= 2) all += w * w / 2; return all; } }

    private static void Compose(string file, RoughPlace at, float unit, Sheet[] looks, Heights[] heights, Sheet[] lights)
    {
        var how = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 3, 1, 6) };
        // Where each column and each line is on the map.
        static (double[] P, double[] X, double[] Y) Lines(int n, RoughPlace at, double unit)
        {
            var p = new double[n]; var x = new double[n]; var y = new double[n];
            for (var i = 0; i < n; i++) (p[i], x[i], y[i]) = (From((i + 0.5) / n), MapX(Longitude(at, From((i + 0.5) / n) * unit)), MapY(Latitude(at, From((i + 0.5) / n) * unit)));
            return (p, x, y);
        }

        var high = new short[Highs * Highs];
        var (hp, hx, hy) = Lines(Highs, at, unit);
        Parallel.For(0, Highs, how, y =>
        {
            for (var x = 0; x < Highs; x++)
            {
                var (ring, next) = RingOf(hp[x], hp[y]);
                float Metres(Heights h)
                {
                    var (u, v) = (Math.Clamp((hx[x] - h.Left) / h.Pixel - 0.5, 0, h.Width - 1.001), Math.Clamp((h.Top - hy[y]) / h.Pixel - 0.5, 0, h.High - 1.001));
                    var (i, j) = ((int)u, (int)v); var (a, b) = ((float)(u - i), (float)(v - j)); var o = j * h.Width + i;
                    return (h.Metres[o] * (1 - a) + h.Metres[o + 1] * a) * (1 - b) + (h.Metres[o + h.Width] * (1 - a) + h.Metres[o + h.Width + 1] * a) * b;
                }
                var m = Metres(heights[ring]);
                if (next > 0) m += (Metres(heights[ring + 1]) - m) * next;
                high[y * Highs + x] = (short)MathF.Round(m);
            }
        });

        static void Colour(Sheet s, double mx, double my, Span<float> to)
        {
            var (u, v) = (Math.Clamp((mx - s.Left) / (s.Right - s.Left) * s.Width - 0.5, 0, s.Width - 1.001), Math.Clamp((s.Top - my) / (s.Top - s.Bottom) * s.Height - 0.5, 0, s.Height - 1.001));
            var (i, j) = ((int)u, (int)v); var (a, b) = ((float)(u - i), (float)(v - j)); var o = (j * s.Width + i) * 3; var line = s.Width * 3;
            for (var k = 0; k < 3; k++) to[k] = (s.Bytes[o + k] * (1 - a) + s.Bytes[o + 3 + k] * a) * (1 - b) + (s.Bytes[o + line + k] * (1 - a) + s.Bytes[o + line + 3 + k] * a) * b;
        }

        // Blue, green, red, and how much of it is land.
        var all = new byte[Looks * Looks * 4];
        var (lp, lx, ly) = Lines(Looks, at, unit);
        Parallel.For(0, Looks, how, y =>
        {
            Span<float> c = stackalloc float[3], d = stackalloc float[3];
            for (var x = 0; x < Looks; x++)
            {
                var (ring, next) = RingOf(lp[x], lp[y]);
                Colour(looks[ring], lx[x], ly[y], c);
                if (next > 0) { Colour(looks[ring + 1], lx[x], ly[y], d); for (var k = 0; k < 3; k++) c[k] += (d[k] - c[k]) * next; }
                var (i, j) = (Math.Clamp(x / 2, 1, Highs - 2), Math.Clamp(y / 2, 1, Highs - 2));
                var h = j * Highs + i;
                var steep = (Math.Abs(high[h + 1] - high[h - 1]) / Math.Abs(hp[i + 1] - hp[i - 1]) + Math.Abs(high[h + Highs] - high[h - Highs]) / Math.Abs(hp[j + 1] - hp[j - 1])) / (unit * 1000);
                var o = (y * Looks + x) * 4;
                for (var k = 0; k < 3; k++) all[o + k] = (byte)(c[k] + 0.5f);
                all[o + 3] = IsWater(c[2], c[1], c[0], high[h], steep) ? (byte)0 : (byte)255;
            }
        });
        Settle(all, how);

        var light = new byte[Highs * Highs / 4];
        int[] lit = [1, 3];
        Parallel.For(0, Highs / 2, how, y =>
        {
            Span<float> c = stackalloc float[3], d = stackalloc float[3];
            for (var x = 0; x < Highs / 2; x++)
            {
                var (ring, next) = RingOf(hp[x * 2], hp[y * 2], lit);
                Colour(lights[ring], hx[x * 2], hy[y * 2], c);
                if (next > 0) { Colour(lights[ring + 1], hx[x * 2], hy[y * 2], d); for (var k = 0; k < 3; k++) c[k] += (d[k] - c[k]) * next; }
                light[y * (Highs / 2) + x] = (byte)Math.Clamp((c[2] - 34) * 255 / 215, 0, 255); // The land without lights is dark blue.
            }
        });

        // The ground around the place, if it is not near the sea.
        var around = new List<short>();
        for (var y = 0; y < Highs; y += 8) for (var x = 0; x < Highs; x += 8) if (hp[x] * hp[x] + hp[y] * hp[y] < 100) around.Add(high[y * Highs + x]);
        around.Sort();
        float floor = around[around.Count / 12];
        floor = floor < 150 ? 0 : floor - 40;

        Pack(file, Blocks(all, how), high, light, unit, floor);
    }

    /// <summary>Single spots of water in a city are roofs, and those of land in a lake are waves.</summary>
    private static void Settle(byte[] all, ParallelOptions how)
    {
        var was = new byte[Looks * Looks];
        for (var i = 0; i < was.Length; i++) was[i] = all[i * 4 + 3] == 0 ? (byte)0 : (byte)1;
        Parallel.For(2, Looks - 2, how, y =>
        {
            for (var x = 2; x < Looks - 2; x++)
            {
                var o = y * Looks + x;
                var n = 0;
                for (var j = -2; j <= 2; j++) for (var i = -2; i <= 2; i++) n += was[o + j * Looks + i];
                if (was[o] == 0 && n >= 17) all[o * 4 + 3] = 255; else if (was[o] == 1 && n <= 7) all[o * 4 + 3] = 0;
            }
        });
    }

    /// <summary>In blocks of four by four as graphics cards read them (BC1), in all sizes. That is an eighth of the memory. Water is empty.</summary>
    private static byte[] Blocks(byte[] all, ParallelOptions how)
    {
        var to = new byte[LooksSize];
        var start = 0;
        for (int level = 0, w = Looks; level < Levels; level++, w /= 2)
        {
            var (from, wide, begin) = (all, w, start);
            Parallel.For(0, w / 4, how, by => { for (var bx = 0; bx < wide / 4; bx++) Block(from, wide, bx * 4, by * 4, to.AsSpan(begin + (by * (wide / 4) + bx) * 8, 8)); });
            start += w * w / 2;
            if (level < Levels - 1) all = Halve(all, w, how);
        }
        return to;
    }

    private static byte[] Halve(byte[] all, int w, ParallelOptions how)
    {
        var half = w / 2;
        var to = new byte[half * half * 4];
        Parallel.For(0, half, how, y =>
        {
            for (var x = 0; x < half; x++)
            {
                var a = (y * 2 * w + x * 2) * 4;
                ReadOnlySpan<int> four = [a, a + 4, a + w * 4, a + w * 4 + 4];
                int land = 0, r = 0, g = 0, b = 0;
                foreach (var i in four) { var l = all[i + 3]; land += l; b += all[i] * l; g += all[i + 1] * l; r += all[i + 2] * l; }
                var o = (y * half + x) * 4;
                if (land > 0) (to[o], to[o + 1], to[o + 2]) = ((byte)(b / land), (byte)(g / land), (byte)(r / land));
                to[o + 3] = (byte)((land + 2) / 4);
            }
        });
        return to;
    }
}
