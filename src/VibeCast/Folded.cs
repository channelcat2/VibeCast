using System.IO;
using System.IO.Compression;

namespace VibeCast;

/// <summary>
/// Pictures that take a while to make and are only needed for a moment now and then, such as when a graphics device is new. After that moment they are kept
/// folded, in a small part of their room. Unfolding them takes some thousandths of a second.
/// </summary>
/// <param name="make">Makes them, the first time somebody asks.</param>
/// <param name="ms">So long after somebody last asked for them they are folded.</param>
internal sealed class Folded(Func<byte[][]> make, int ms = 15_000)
{
    private readonly Lock _lock = new();
    private byte[][]? _open;
    private (byte[] Bytes, int Length)[]? _small;
    private long _asked;
    private bool _waits;

    /// <summary>All of them. Whoever has them may go on using them, but must not change them.</summary>
    public byte[][] Value
    {
        get
        {
            lock (_lock)
            {
                _asked = Environment.TickCount64;
                _open ??= _small is { } s ? [.. s.AsParallel().AsOrdered().Select(Unfold)] : make();
                if (!_waits) { _waits = true; _ = Wait(); }
                return _open;
            }
        }
    }

    /// <summary>What it takes just now.</summary>
    internal long Bytes { get { lock (_lock) return (_open?.Sum(b => (long)b.Length) ?? 0) + (_small?.Sum(b => (long)b.Bytes.Length) ?? 0); } }

    private async Task Wait()
    {
        while (true)
        {
            await Task.Delay(ms).ConfigureAwait(false);
            byte[][] open;
            lock (_lock)
            {
                if (Environment.TickCount64 - _asked < ms) continue;
                if (_small is not null) { (_open, _waits) = (null, false); return; } // They are always the same ones.
                open = _open!;
            }
            var small = open.Select(Fold).ToArray(); // Whoever asks meanwhile does not wait for this.
            lock (_lock) _small = small;
        }
    }

    private static (byte[], int) Fold(byte[] b)
    {
        var to = new MemoryStream();
        using (var z = new BrotliStream(to, CompressionLevel.Fastest, true)) z.Write(b);
        return (to.ToArray(), b.Length);
    }

    private static byte[] Unfold((byte[] Bytes, int Length) s)
    {
        var b = new byte[s.Length];
        if (!BrotliDecoder.TryDecompress(s.Bytes, b, out var size) || size != b.Length) throw new InvalidDataException("It is not as long as it was.");
        return b;
    }
}
