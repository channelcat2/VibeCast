using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace VibeCast.Core;

/// <summary>
/// Puts the package of a new version together from the installed one and the changes. The updater's own way unpacks everything and
/// packs all of it again, which takes nearly the whole time, though only a few files differ. Here only those are worked on, and the
/// rest is copied as it is, still packed. Everything is checked, and whatever does not fit throws, so that the whole version is
/// fetched instead.
/// </summary>
public static class QuickPackage
{
    private const string Same = ".diff", Differs = ".zsdiff", Sum = ".shasum";
    /// <summary>The checksum of every file of a version, made by tools/release.ps1. It travels in the package itself.</summary>
    private const string App = "lib/app/", Sums = App + "files.sha256";

    /// <param name="old">The package of the installed version.</param>
    /// <param name="changes">The packages with the changes, from the oldest to the newest.</param>
    /// <param name="result">Where the package of the new version goes. Only complete once this returns.</param>
    /// <param name="apply">Makes the new file from the old one and the difference.</param>
    public static void Build(string old, IReadOnlyList<string> changes, string result, Func<byte[], byte[], byte[]> apply)
    {
        using var before = new Packed(old);
        Dictionary<string, byte[]> made = [];
        List<string> names = [];
        foreach (var path in changes)
        {
            using var change = new Packed(path);
            names = []; // Every one lists all files of its version, also those that stay the same.
            foreach (var (name, file) in change.Files)
            {
                if (name.EndsWith(Sum, StringComparison.Ordinal)) continue;
                if (name.EndsWith(".bsdiff", StringComparison.Ordinal)) throw new InvalidDataException("An older kind of change.");
                if (name.EndsWith(Same, StringComparison.Ordinal) && file.Length == 0) { names.Add(name[..^Same.Length]); continue; }
                if (!name.EndsWith(Differs, StringComparison.Ordinal)) { names.Add(name); made[name] = change.Read(file); continue; }
                var of = name[..^Differs.Length];
                names.Add(of);
                var was = made.GetValueOrDefault(of) ?? before.Read(before.Files.GetValueOrDefault(of) ?? throw new InvalidDataException($"{of} is missing."));
                var now = apply(was, change.Read(file));
                // A line with checksum, name and length.
                var sum = Encoding.UTF8.GetString(change.Read(change.Files.GetValueOrDefault(of + Sum) ?? throw new InvalidDataException($"{of} has no checksum."))).Trim('\ufeff', ' ', '\r', '\n').Split(' ');
                if (sum[^1] != $"{now.Length}" || !sum[0].Equals(Convert.ToHexString(SHA1.HashData(now)), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{of} did not become what it should be.");
                made[of] = now;
            }
        }
        var kept = names.Where(n => !made.ContainsKey(n)).ToDictionary(n => n, n => before.Files.GetValueOrDefault(n) ?? throw new InvalidDataException($"{n} is missing."));
        // The installed package may have been damaged since. Some files take much longer than others, so each thread takes the next one.
        var damaged = Partitioner.Create(kept.Values.OrderByDescending(f => f.Length), EnumerablePartitionerOptions.NoBuffering).AsParallel()
            .WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount / 2, 1, 4)).FirstOrDefault(f => !before.IsWhole(f));
        if (damaged is not null) throw new InvalidDataException($"{damaged.Name} is damaged.");
        Compare(names, made, kept, before);

        using var output = File.Create(result);
        var writer = new Writer(output);
        foreach (var name in names)
            if (kept.TryGetValue(name, out var file)) writer.Copy(before, file);
            else writer.Add(name, made[name]);
        writer.End();
        output.Flush(true); // On the disk before it gets its real name, should the power fail.
    }

    /// <summary>
    /// A file that stays the same is taken from the installed package, and the changes say nothing about what is in it. With the wrong package there, such as
    /// of a version that was withdrawn, everything would fit and the result still not be the new version.
    /// </summary>
    private static void Compare(List<string> names, Dictionary<string, byte[]> made, Dictionary<string, Entry> kept, Packed before)
    {
        if (!names.Contains(Sums)) return; // Versions up to 0.1.325 have no list.
        var list = Encoding.UTF8.GetString(made.TryGetValue(Sums, out var bytes) ? bytes : before.Read(kept[Sums])).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Split(' ', 2)).ToDictionary(l => App + l[1].Trim('\r'), l => l[0]);
        if (list.Keys.Except(names).FirstOrDefault() is { } missing) throw new InvalidDataException($"{missing} is missing.");
        var wrong = Partitioner.Create(list, EnumerablePartitionerOptions.NoBuffering).AsParallel().WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount / 2, 1, 4))
            .Where(f => !Convert.ToHexString(SHA256.HashData(made.TryGetValue(f.Key, out var now) ? now : before.Read(kept[f.Key]))).Equals(f.Value, StringComparison.OrdinalIgnoreCase)).Select(f => f.Key).FirstOrDefault();
        if (wrong is not null) throw new InvalidDataException($"{wrong} is not the one of the new version.");
    }

    /// <summary>Throws when a file in the package of a version is not what its list says. One without a list only has to be whole.</summary>
    public static void Check(string package)
    {
        using var all = new Packed(package);
        var damaged = all.Files.Values.AsParallel().WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount / 2, 1, 4)).FirstOrDefault(f => !all.IsWhole(f));
        if (damaged is not null) throw new InvalidDataException($"{damaged.Name} is damaged.");
        Compare([.. all.Files.Keys], [], all.Files.ToDictionary(f => f.Key, f => f.Value), all);
    }

    private sealed record Entry(string Name, byte[] RawName, ushort Flags, ushort Method, uint Time, uint Crc, uint Size, uint Length, uint Attributes, uint At);

    /// <summary>A zip file whose files can be taken out without unpacking them, which <see cref="ZipArchive"/> does not offer.</summary>
    private sealed class Packed : IDisposable
    {
        private readonly FileStream _file;
        public OrderedDictionary<string, Entry> Files { get; } = [];

        public Packed(string path)
        {
            _file = File.OpenRead(path);
            try { ReadList(); }
            catch { _file.Dispose(); throw; }
        }

        private void ReadList()
        {
            var tail = Bytes(Math.Max(0, _file.Length - 65_557), (int)Math.Min(_file.Length, 65_557));
            var end = tail.Length - 22;
            while (end >= 0 && BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end)) != 0x06054b50) end--;
            if (end < 0) throw new InvalidDataException("Not a zip file.");
            int count = U16(tail, end + 10);
            uint size = U32(tail, end + 12), start = U32(tail, end + 16);
            if (count == 0xffff || size > 64_000_000 || (long)start + size > _file.Length) throw new InvalidDataException("A zip file of a kind that is not read here.");
            var list = Bytes(start, (int)size);
            for (int i = 0, at = 0; i < count; i++)
            {
                if (at + 46 > list.Length || U32(list, at) != 0x02014b50) throw new InvalidDataException("The list of files is damaged.");
                var name = list.AsSpan(at + 46, U16(list, at + 28)).ToArray();
                var e = new Entry(Encoding.UTF8.GetString(name).Replace('\\', '/'), name, U16(list, at + 8), U16(list, at + 10), U32(list, at + 12), U32(list, at + 16),
                    U32(list, at + 20), U32(list, at + 24), U32(list, at + 38), U32(list, at + 42));
                if ((e.Flags & 1) != 0 || e.Method is not (0 or 8) || e.Size == uint.MaxValue || e.Length == uint.MaxValue || e.At == uint.MaxValue)
                    throw new InvalidDataException($"{e.Name} is packed in a way that is not read here.");
                if (!e.Name.EndsWith('/') && !Files.TryAdd(e.Name, e)) throw new InvalidDataException($"{e.Name} is there twice.");
                at += 46 + name.Length + U16(list, at + 30) + U16(list, at + 32);
            }
        }

        /// <summary>The file as it is packed. Several threads may read at once.</summary>
        public Stream Open(Entry e)
        {
            var head = Bytes(e.At, 30);
            if (U32(head, 0) != 0x04034b50) throw new InvalidDataException($"{e.Name} is damaged.");
            return new Part(_file, e.At + 30L + U16(head, 26) + U16(head, 28), e.Size);
        }

        /// <summary>The file, unpacked.</summary>
        public byte[] Read(Entry e)
        {
            var bytes = new byte[e.Length];
            using var plain = Plain(e);
            plain.ReadExactly(bytes);
            if (~Crc(uint.MaxValue, bytes) != e.Crc) throw new InvalidDataException($"{e.Name} is damaged.");
            return bytes;
        }

        /// <summary>Unpacks the file only to see that it is not damaged.</summary>
        public bool IsWhole(Entry e)
        {
            var buffer = new byte[128 * 1024];
            var (crc, length) = (uint.MaxValue, 0L);
            try
            {
                using var plain = Plain(e);
                for (int n; (n = plain.Read(buffer)) > 0; length += n) crc = Crc(crc, buffer.AsSpan(0, n));
            }
            catch (InvalidDataException) { return false; }
            return length == e.Length && ~crc == e.Crc;
        }

        private Stream Plain(Entry e) => e.Method == 0 ? Open(e) : new DeflateStream(Open(e), CompressionMode.Decompress);

        private byte[] Bytes(long at, int count)
        {
            var bytes = new byte[count];
            for (int done = 0, n; done < count; done += n)
                if ((n = RandomAccess.Read(_file.SafeFileHandle, bytes.AsSpan(done), at + done)) == 0) throw new EndOfStreamException();
            return bytes;
        }

        private static ushort U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));
        private static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));
        public void Dispose() => _file.Dispose();
    }

    /// <summary>A part of a file, with a place of its own.</summary>
    private sealed class Part(FileStream file, long at, long length) : Stream
    {
        private long _done;
        public override int Read(Span<byte> buffer)
        {
            var n = RandomAccess.Read(file.SafeFileHandle, buffer[..(int)Math.Min(buffer.Length, length - _done)], at + _done);
            _done += n;
            return n;
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _done; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Writes a zip file from files that are packed already.</summary>
    private sealed class Writer(Stream to)
    {
        private readonly List<Entry> _files = [];

        public void Copy(Packed source, Entry e)
        {
            // The sizes are known here, so the mark for sizes that follow later goes.
            using var packed = source.Open(e);
            Put(e with { Flags = (ushort)(e.Flags & ~8) }, packed);
        }

        /// <summary>Puts a file in without packing it, which would take longer than everything else.</summary>
        public void Add(string name, byte[] bytes)
        {
            const ushort utf8 = 0x800;
            const uint january1980 = 0x00210000;
            Put(new(name, Encoding.UTF8.GetBytes(name), utf8, 0, january1980, ~Crc(uint.MaxValue, bytes), (uint)bytes.Length, (uint)bytes.Length, 0, 0), new MemoryStream(bytes));
        }

        private void Put(Entry e, Stream packed)
        {
            var file = e with { At = checked((uint)to.Position) };
            var head = new byte[30];
            Put(head, 0, 0x04034b50u, (ushort)20, file.Flags, file.Method, file.Time, file.Crc, file.Size, file.Length, (ushort)file.RawName.Length);
            to.Write(head);
            to.Write(file.RawName);
            packed.CopyTo(to, 1024 * 1024);
            if (to.Position != file.At + 30L + file.RawName.Length + file.Size) throw new EndOfStreamException();
            _files.Add(file);
        }

        public void End()
        {
            var start = checked((uint)to.Position);
            foreach (var e in _files)
            {
                var line = new byte[46];
                Put(line, 0, 0x02014b50u, (ushort)20, (ushort)20, e.Flags, e.Method, e.Time, e.Crc, e.Size, e.Length, (ushort)e.RawName.Length);
                Put(line, 38, e.Attributes, e.At);
                to.Write(line);
                to.Write(e.RawName);
            }
            var end = new byte[22];
            Put(end, 0, 0x06054b50u, 0u, checked((ushort)_files.Count), (ushort)_files.Count, checked((uint)to.Position - start), start);
            to.Write(end);
        }

        private static void Put(byte[] into, int at, params object[] values)
        {
            foreach (var value in values)
                if (value is uint u) { BinaryPrimitives.WriteUInt32LittleEndian(into.AsSpan(at), u); at += 4; }
                else { BinaryPrimitives.WriteUInt16LittleEndian(into.AsSpan(at), (ushort)value); at += 2; }
        }
    }

    private static readonly uint[] Table = [.. Enumerable.Range(0, 256).Select(i =>
    {
        var c = (uint)i;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1;
        return c;
    })];

    private static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
    {
        var table = Table;
        foreach (var b in bytes) crc = table[(byte)(crc ^ b)] ^ (crc >> 8);
        return crc;
    }
}
