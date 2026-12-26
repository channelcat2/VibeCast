using System.Collections.Concurrent;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Gets a poster in about this size. Null when there is none.</summary>
internal delegate Task<BitmapSource?> StorePosterLoad(string poster, int width, int height, CancellationToken ct);

/// <summary>
/// The fronts of the boxes. The nearest ones have a sharp picture on the graphics card, and very many a small one, so that the shelves are full of
/// colour also from far away. Except for <see cref="Fetch"/>, it belongs to the thread that draws.
/// </summary>
internal sealed class StorePictures : IDisposable
{
    private sealed class Entry(StoreTitle of)
    {
        public readonly StoreTitle Of = of;
        public byte[][]? Small;
        public int Near = -1, Far = -1;
        public float NearIn, FarIn;
        public Vector3? Tone;
        public long NearSeen, FarSeen;
        public volatile bool Busy;
        public int Failed;
    }

    private const int Sharp = StorePainter.NearSlots - 24, Workers = 6;
    private readonly StorePosterLoad _load;
    private readonly Entry[] _all;
    private readonly int[] _of; // Of each place.
    private readonly Entry?[] _near = new Entry?[StorePainter.NearSlots], _far = new Entry?[StorePainter.FarSlots];
    private readonly ConcurrentQueue<(Entry Of, byte[][]? Sharp, byte[][]? Small)> _done = [];
    private readonly CancellationTokenSource _end = new();
    private readonly SemaphoreSlim _more = new(0);
    private volatile Entry[] _wanted = [];
    private long _turn;
    private readonly List<Entry> _coming = [];

    /// <summary>Runs after something came, so that whoever sleeps draws it.</summary>
    public event Action? Came;

    public StorePictures(StorePlan plan, StorePosterLoad load)
    {
        _load = load;
        var known = new Dictionary<string, int>();
        var all = new List<Entry>();
        _of = [.. plan.Places.Select(p =>
        {
            var t = plan.Sections[p.Section].Titles[p.Title];
            if (!known.TryGetValue(t.Id, out var i)) { known[t.Id] = i = all.Count; all.Add(new(t)); }
            return i;
        })];
        _all = [.. all];
        for (var i = 0; i < Workers; i++) _ = Task.Run(Work);
    }

    /// <summary>Its places on the graphics card, and how far it has come in.</summary>
    public (int Near, int Far, float NearIn, float FarIn) Of(int place) { var e = _all[_of[place]]; return (e.Near, e.Far, e.NearIn, e.FarIn); }

    /// <summary>The colour that goes with its picture, see <see cref="ToneOf"/>, when that is known.</summary>
    public Vector3? Tone(int place) => _all[_of[place]].Tone;

    /// <summary>What a picture has most of, dark enough for light words: the colour for the sides of a box. In linear light.</summary>
    public static Vector3 ToneOf(byte[] pixels)
    {
        var (sum, all) = (Vector3.Zero, 0f);
        for (var i = 0; i + 3 < pixels.Length; i += 4 * 61)
        {
            static float L(byte v) => MathF.Pow(v / 255f, 2.2f);
            var c = new Vector3(L(pixels[i + 2]), L(pixels[i + 1]), L(pixels[i]));
            var (most, least) = (Math.Max(c.X, Math.Max(c.Y, c.Z)), Math.Min(c.X, Math.Min(c.Y, c.Z)));
            var much = 0.04f + (most - least) * (most - least) / (most + 0.02f);
            (sum, all) = (sum + c * much, all + much);
        }
        if (all <= 0) return new(0.02f);
        sum /= all;
        var peak = Math.Max(sum.X, Math.Max(sum.Y, sum.Z));
        return peak < 1e-4f ? new(0.012f) : sum * (Math.Clamp(peak * 0.7f, 0.016f, 0.16f) / peak);
    }

    /// <summary>What can be seen, the nearest first.</summary>
    public void Want(IReadOnlyList<int> places)
    {
        _turn++;
        var (wanted, sharp, small) = (new List<Entry>(), 0, 0);
        foreach (var p in places)
        {
            var e = _all[_of[p]];
            if (e.FarSeen == _turn) continue;
            if (small++ >= StorePainter.FarSlots) break;
            e.FarSeen = _turn;
            if (sharp++ < Sharp) e.NearSeen = _turn;
            if (e.Failed < 3 && !e.Busy && (e.Small is null || e.NearSeen == _turn && e.Near < 0)) wanted.Add(e);
        }
        _wanted = [.. wanted];
        if (wanted.Count > 0 && _more.CurrentCount < Workers) _more.Release(Workers);
        // One that was seen before, and lost its place since.
        foreach (var e in _all) if (e.FarSeen == _turn && e.Far < 0 && e.Small is { } small2 && !e.Busy) _done.Enqueue((e, null, small2));
    }

    private async Task Work()
    {
        try
        {
            while (!_end.IsCancellationRequested)
            {
                await _more.WaitAsync(_end.Token).ConfigureAwait(false);
                while (Next() is { } e)
                {
                    try
                    {
                        var made = e.Of.Poster is { } poster ? await Fetch(poster, StorePainter.NearWide, StorePainter.NearHigh).ConfigureAwait(false) : null;
                        made ??= StoreWords.Cover(e.Of, StorePainter.NearWide, StorePainter.NearHigh);
                        if (made is null) { e.Failed++; continue; }
                        e.Tone ??= ToneOf(made);
                        var half = StoreBlocks.Half(StoreBlocks.Half(made, StorePainter.NearWide, StorePainter.NearHigh), StorePainter.NearWide / 2, StorePainter.NearHigh / 2);
                        _done.Enqueue((e, StoreBlocks.Pack(made, StorePainter.NearWide, StorePainter.NearHigh, StorePainter.NearLevels), StoreBlocks.Pack(half, StorePainter.FarWide, StorePainter.FarHigh, StorePainter.FarLevels)));
                        Came?.Invoke();
                    }
                    catch (Exception x) when (x is not OperationCanceledException) { e.Failed++; }
                    finally { e.Busy = false; }
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private Entry? Next()
    {
        if (_end.IsCancellationRequested) return null;
        lock (_done)
            foreach (var e in _wanted)
                if (!e.Busy && e.Failed < 3 && (e.Small is null || e.Near < 0 && e.NearSeen >= _turn)) { e.Busy = true; return e; }
        return null;
    }

    /// <summary>A poster as pixels, exactly this large.</summary>
    public async Task<byte[]?> Fetch(string poster, int width, int height) => await _load(poster, width, height, _end.Token).ConfigureAwait(false) is { } b ? Pixels(b, width, height) : null;

    /// <summary>Fills the size, and cuts off what is too much of it.</summary>
    internal static byte[] Pixels(BitmapSource b, int width, int height)
    {
        BitmapSource from = b;
        var scale = Math.Max((double)width / b.PixelWidth, (double)height / b.PixelHeight);
        if (Math.Abs(scale - 1) > 0.001) from = new TransformedBitmap(from, new ScaleTransform(scale, scale));
        if (from.Format != PixelFormats.Bgra32) from = new FormatConvertedBitmap(from, PixelFormats.Bgra32, null, 0);
        var (w, h) = (Math.Min(width, from.PixelWidth), Math.Min(height, from.PixelHeight));
        var all = new byte[width * height * 4];
        from.CopyPixels(new Int32Rect((from.PixelWidth - w) / 2, (from.PixelHeight - h) / 2, w, h), all, width * 4, 0);
        // It may be a dot too small after the scaling.
        for (var x = w; x < width; x++) for (var y = 0; y < h; y++) Array.Copy(all, (y * width + w - 1) * 4, all, (y * width + x) * 4, 4);
        for (var y = h; y < height; y++) Array.Copy(all, (h - 1) * width * 4, all, y * width * 4, width * 4);
        return all;
    }

    /// <summary>Something came that is not shown yet.</summary>
    public bool Waiting => !_done.IsEmpty;

    /// <summary>Puts what came onto the graphics card, a few at a time, and lets it come in. True while there is something to see.</summary>
    public bool Give(StorePainter painter, float seconds, int most)
    {
        var moved = false;
        while (most > 0 && _done.TryDequeue(out var d))
        {
            var e = d.Of;
            e.Small ??= d.Small;
            if (e.Far < 0 && e.Small is not null && Slot(_far, x => x.FarSeen) is var f and >= 0)
            {
                if (_far[f] is { } old) (old.Far, old.FarIn) = (-1, 0);
                (_far[f], e.Far) = (e, f);
                painter.Far(f, e.Small);
                Start(e);
            }
            if (d.Sharp is null) continue;
            if (e.Near < 0 && e.NearSeen >= _turn - 1 && Slot(_near, x => x.NearSeen) is var n and >= 0)
            {
                if (_near[n] is { } old) (old.Near, old.NearIn) = (-1, 0);
                (_near[n], e.Near) = (e, n);
                painter.Near(n, d.Sharp);
                Start(e);
                most--;
            }
            moved = true;
        }
        for (var i = _coming.Count - 1; i >= 0; i--)
        {
            var e = _coming[i];
            if (e.Far >= 0) e.FarIn = Math.Min(1, e.FarIn + seconds / 0.35f);
            if (e.Near >= 0) e.NearIn = Math.Min(1, e.NearIn + seconds / 0.35f);
            moved = true;
            if ((e.Far < 0 || e.FarIn >= 1) && (e.Near < 0 || e.NearIn >= 1)) _coming.RemoveAt(i);
        }
        return moved || !_done.IsEmpty;
    }

    private void Start(Entry e) { if (!_coming.Contains(e)) _coming.Add(e); }

    /// <summary>A free place, or that of what was not seen for longest. -1 when all are seen now.</summary>
    private int Slot(Entry?[] places, Func<Entry, long> seen)
    {
        var (best, at) = (_turn, -1);
        for (var i = 0; i < places.Length; i++)
        {
            if (places[i] is not { } e) return i;
            if (seen(e) < best) (best, at) = (seen(e), i);
        }
        return at;
    }

    /// <summary>How many of those that are wanted sharp are there.</summary>
    public (int There, int Wanted) Ready { get { var w = _all.Where(e => e.NearSeen == _turn).ToList(); return (w.Count(e => e.Near >= 0 || e.Failed >= 3), w.Count); } }

    /// <summary>The graphics card is a new one, and has nothing of it.</summary>
    public void Forget()
    {
        foreach (var e in _all) (e.Near, e.Far, e.NearIn, e.FarIn) = (-1, -1, 0, 0);
        Array.Clear(_near);
        Array.Clear(_far);
    }

    public void Dispose() => _end.Cancel();
}
