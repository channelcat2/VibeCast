using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace VibeCast.Core;

/// <summary>
/// Reads the subtitles inside a Matroska film without reading the film: its index says where each line is, so only the lines themselves are
/// fetched. Files are made that way by nearly every program. One whose index leaves the lines out has none here.
/// </summary>
public static class MkvSubtitles
{
    /// <summary>Gives these bytes of the file, or fewer at its end.</summary>
    public delegate Task<byte[]> Fetch(long from, int count, CancellationToken ct);

    private const int Head = 1 << 18, MostIndex = 64 << 20, Piece = 1024, MostLine = 1 << 16, MostPicture = 1 << 20, PicturePiece = 24 << 10, MostLines = 20_000;
    private const uint Tracks = 0x1654AE6B, Cues = 0x1C53BB6B, Cluster = 0x1F43B675;
    private sealed record Track(ulong Number, bool Styled, bool Pictures, bool Packed, byte[] Stripped);

    /// <param name="stream">Its number among all the tracks of the file, from 0.</param>
    /// <param name="patience">For so long it fetches lines. They come from all over the film, so that when time is up some of every part are there.</param>
    /// <param name="see">Reads a subtitle that is a picture. Without it only those that are text have lines.</param>
    /// <returns>The lines, the earliest first, and whether they are all there. Null when they can't be read this way.</returns>
    public static async Task<(List<SubtitleLine> Lines, bool Whole)?> Read(Fetch fetch, int stream, TimeSpan patience, CancellationToken ct, Func<PgsPicture, Task<string>>? see = null)
    {
        try { return await Inside(fetch, stream, patience, see, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException) { return null; } // Not such a file, or a broken one.
    }

    private static async Task<(List<SubtitleLine>, bool)?> Inside(Fetch fetch, int stream, TimeSpan patience, Func<PgsPicture, Task<string>>? see, CancellationToken ct)
    {
        var head = await fetch(0, Head, ct).ConfigureAwait(false);
        var at = 0;
        if (Next(head, ref at) is not { Id: 0x1A45DFA3 } first) return null;
        at = first.To;
        if (Next(head, ref at) is not { Id: 0x18538067 }) return null;
        var start = at; // Places in the file are counted from here.
        var (scale, tracks, index) = (1_000_000L, -1L, -1L);
        while (at < head.Length)
        {
            var from = at;
            if (Next(head, ref at) is not { } e || e.Id == Cluster) break;
            if (e.Id == Tracks) tracks = from;
            else if (e.Id == Cues) index = from;
            else if (e.To <= head.Length && e.Id == 0x1549A966) scale = (long)(Number(head[at..e.To], 0x2AD7B1) ?? 1_000_000);
            else if (e.To <= head.Length && e.Id == 0x114D9B74) // Says where the others are.
                foreach (var seek in All(head[at..e.To], 0x4DBB))
                    if (Bytes(seek, 0x53AB) is { Length: 4 } id && Number(seek, 0x53AC) is { } where)
                        switch (BinaryPrimitives.ReadUInt32BigEndian(id)) { case Tracks: tracks = start + (long)where; break; case Cues: index = start + (long)where; break; }
            at = e.To;
        }
        if (tracks < 0 || index < 0 || scale <= 0 || TrackOf(await Part(tracks, Tracks).ConfigureAwait(false), stream) is not { } track || track.Pictures && see is null) return null;

        var places = new List<(long Time, long At)>();
        foreach (var point in All(await Part(index, Cues).ConfigureAwait(false), 0xBB))
            foreach (var p in All(point, 0xB7))
                if (Number(p, 0xF7) == track.Number && Number(p, 0xF1) is { } cluster && Number(p, 0xF0) is { } within && Number(point, 0xB3) is { } time)
                    places.Add(((long)time * scale / 1_000_000, start + (long)cluster + (long)within));
        if (places.Count is 0 or > MostLines) return null;

        var lines = new List<SubtitleLine>();
        using var late = CancellationTokenSource.CreateLinkedTokenSource(ct);
        late.CancelAfter(patience);
        var missed = 0;
        // Every 16th first, then those between them.
        var order = Enumerable.Range(0, 16).Select(k => (k * 7) % 16).SelectMany(k => Enumerable.Range(0, places.Count).Where(i => i % 16 == k)).ToList();
        try
        {
            await Parallel.ForEachAsync(order, new ParallelOptions { MaxDegreeOfParallelism = track.Pictures ? 8 : 6, CancellationToken = late.Token }, async (i, stop) =>
            {
                var words = await Line(places[i].At, track, stop).ConfigureAwait(false);
                if (words is null) { Interlocked.Increment(ref missed); return; }
                if (words.Length > 0) lock (lines) lines.Add(new(TimeSpan.FromMilliseconds(places[i].Time), words));
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { missed++; }
        List<SubtitleLine> all;
        lock (lines) all = [.. lines.OrderBy(l => l.At)];
        return all.Count == 0 ? null : (all, missed == 0);

        // What is in the part with this name, which begins there.
        async Task<byte[]> Part(long from, uint id)
        {
            var top = await fetch(from, 16, ct).ConfigureAwait(false);
            var n = 0;
            if (Next(top, ref n) is not { Size: > 0 and < MostIndex } e || e.Id != id) throw new InvalidDataException();
            var got = await fetch(from + n, (int)e.Size, ct).ConfigureAwait(false);
            return got.Length == e.Size ? got : throw new InvalidDataException();
        }

        async Task<string?> Line(long place, Track of, CancellationToken stop)
        {
            // Around the place, for the name and size of the cluster are 5 to 12 bytes long and not counted. What is there says itself where it begins.
            var got = await fetch(place, of.Pictures ? PicturePiece : Piece, stop).ConfigureAwait(false);
            for (var skip = 5; skip <= 12; skip++)
            {
                var n = skip;
                if (n >= got.Length || got[n] is not (0xA0 or 0xA3) || Next(got, ref n) is not { Size: > 4 and < MostPicture } e || !of.Pictures && e.Size >= MostLine) continue;
                if (e.To > got.Length)
                {
                    got = await fetch(place, e.To, stop).ConfigureAwait(false);
                    if (e.To > got.Length) return null;
                }
                var block = got[n..e.To];
                try { if (e.Id == 0xA0) block = Bytes(block, 0xA1); }
                catch (InvalidDataException) { continue; }
                if (block is null) continue;
                var b = 0;
                if (Size(block, ref b) != (long)of.Number || b + 3 > block.Length || (block[b + 2] & 6) != 0) continue;
                if (!of.Pictures) return Words(block[(b + 3)..], of);
                return PgsPicture.Read(Data(block[(b + 3)..], of)) is { } picture ? await see!(picture).ConfigureAwait(false) : "";
            }
            return null;
        }
    }

    private static byte[] Data(byte[] data, Track of)
    {
        if (of.Packed)
        {
            using var from = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
            var all = new byte[of.Pictures ? MostPicture : MostLine];
            data = all[..from.ReadAtLeast(all, all.Length, false)];
        }
        return of.Stripped.Length == 0 ? data : [.. of.Stripped, .. data];
    }

    private static string Words(byte[] data, Track of)
    {
        var text = Encoding.UTF8.GetString(Data(data, of));
        // ReadOrder, Layer, Style, Name, three margins, Effect, and then the words.
        if (of.Styled) text = text.Split(',', 9) is { Length: 9 } parts && !parts[8].Contains(@"\p1", StringComparison.Ordinal) ? parts[8].Replace("\\N", " ").Replace("\\n", " ").Replace("\\h", " ") : "";
        return SubtitleLines.Plain(text);
    }

    private static Track? TrackOf(byte[] all, int stream)
    {
        if (All(all, 0xAE).ElementAtOrDefault(stream) is not { } t || Number(t, 0x83) != 17 || Number(t, 0xD7) is not { } number || Bytes(t, 0x86) is not { } codec) return null;
        var name = Encoding.ASCII.GetString(codec).TrimEnd('\0');
        if (name is not ("S_TEXT/UTF8" or "S_TEXT/ASCII" or "S_TEXT/ASS" or "S_TEXT/SSA" or "S_ASS" or "S_SSA" or "S_HDMV/PGS")) return null;
        var (packed, stripped) = (false, Array.Empty<byte>());
        if (Bytes(t, 0x6D80) is { } codings)
            foreach (var one in All(codings, 0x6240))
            {
                if (Bytes(one, 0x5034) is not { } how) return null; // Encrypted.
                switch (Number(how, 0x4254) ?? 0)
                {
                    case 0: packed = true; break;
                    case 3: stripped = Bytes(how, 0x4255) ?? []; break;
                    default: return null;
                }
            }
        return new(number, name.EndsWith("SS", StringComparison.Ordinal) || name.EndsWith("SSA", StringComparison.Ordinal), name == "S_HDMV/PGS", packed, stripped);
    }

    // ---- The pieces that such a file is made of: a name, a size, and what is in it ----

    private readonly record struct Element(uint Id, long Size, int To);

    /// <summary>The one that begins here, and moves to what is in it. The size is -1 when the file doesn't say.</summary>
    private static Element? Next(byte[] from, ref int at)
    {
        if (at >= from.Length) return null;
        var length = LengthOf(from[at]);
        if (length > 4 || at + length > from.Length) return null;
        uint id = 0;
        for (var i = 0; i < length; i++) id = id << 8 | from[at++];
        if (at >= from.Length) return null;
        var size = Size(from, ref at);
        return new(id, size, size < 0 || at + size > int.MaxValue ? int.MaxValue : at + (int)size);
    }
    private static int LengthOf(byte first) => System.Numerics.BitOperations.LeadingZeroCount(first) - 24 + 1;

    private static long Size(byte[] from, ref int at)
    {
        var length = LengthOf(from[at]);
        if (length > 8 || at + length > from.Length) throw new InvalidDataException();
        long n = from[at++] & (0xFF >> length);
        var unknown = n == 0xFF >> length;
        for (var i = 1; i < length; i++) { unknown &= from[at] == 0xFF; n = n << 8 | from[at++]; }
        return unknown ? -1 : n;
    }

    private static IEnumerable<byte[]> All(byte[] within, uint id)
    {
        var at = 0;
        while (Next(within, ref at) is { } e)
        {
            if (e.To > within.Length) throw new InvalidDataException();
            if (e.Id == id) yield return within[at..e.To];
            at = e.To;
        }
    }
    private static byte[]? Bytes(byte[] within, uint id) => All(within, id).FirstOrDefault();
    private static ulong? Number(byte[] within, uint id)
    {
        if (Bytes(within, id) is not { Length: <= 8 } b) return null;
        Span<byte> all = stackalloc byte[8];
        all.Clear();
        b.CopyTo(all[(8 - b.Length)..]);
        return BinaryPrimitives.ReadUInt64BigEndian(all);
    }
}
