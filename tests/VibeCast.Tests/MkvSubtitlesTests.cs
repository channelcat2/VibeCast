using System.IO.Compression;
using System.Text;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Tests;

/// <summary>Subtitles inside a film, found by its index.</summary>
public class MkvSubtitlesTests
{
    private static byte[] El(string name, params byte[][] inside)
    {
        var data = inside.SelectMany(b => b).ToArray();
        return [.. Convert.FromHexString(name), 0x08, .. BigEndian(data.Length), .. data]; // A size of 5 bytes.
    }
    private static byte[] BigEndian(long n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];
    private static byte[] Text(string t) => Encoding.UTF8.GetBytes(t);
    private static byte[] Packed(string t) { using var to = new MemoryStream(); using (var z = new ZLibStream(to, CompressionMode.Compress)) z.Write(Text(t)); return to.ToArray(); }

    /// <summary>A film with a picture and a track of subtitles, whose index is at the end, as most programs write it.</summary>
    private static byte[] Film(string codec, byte[][] lines, byte[]? codings = null, bool indexed = true, bool groups = true)
    {
        var tracks = El("1654AE6B", El("AE", El("D7", [1]), El("83", [1]), El("86", Text("V_X"))), El("AE", El("D7", [2]), El("83", [17]), El("86", Text(codec)), codings ?? []));
        var info = El("1549A966", El("2AD7B1", BigEndian(1_000_000)));
        byte[] Seek(long at) => El("114D9B74", El("4DBB", El("53AB", Convert.FromHexString("1C53BB6B")), El("53AC", BigEndian(at))));
        var before = Seek(0).Length + info.Length + tracks.Length;
        var (clusters, points, all) = (new List<byte[]>(), new List<byte[]>(), before);
        for (var i = 0; i < lines.Length; i++)
        {
            byte[] block = [0x82, 0, 0, 0, .. lines[i]], start = El("E7", BigEndian(i * 60_000)), picture = El("A3", [0x81, 0, 0, 0x80, .. new byte[5000]]);
            var cluster = El("1F43B675", start, picture, groups ? El("A0", El("A1", block), El("9B", BigEndian(2000))) : El("A3", block));
            if (indexed) points.Add(El("BB", El("B3", BigEndian(i * 60_000)), El("B7", El("F7", [2]), El("F1", BigEndian(all)), El("F0", BigEndian(start.Length + picture.Length)))));
            else points.Add(El("BB", El("B3", BigEndian(i * 60_000)), El("B7", El("F7", [1]), El("F1", BigEndian(all)))));
            clusters.Add(cluster);
            all += cluster.Length;
        }
        return [.. El("1A45DFA3", El("4282", Text("matroska"))), .. El("18538067", [Seek(all), info, tracks, .. clusters, El("1C53BB6B", [.. points])])];
    }

    private static MkvSubtitles.Fetch Of(byte[] film) => (from, count, _) => Task.FromResult(from >= film.Length ? [] : film[(int)from..(int)Math.Min(film.Length, from + count)]);
    private static async Task<string?> Read(byte[] film, int stream = 1) =>
        await MkvSubtitles.Read(Of(film), stream, TimeSpan.FromSeconds(30), default) is { } r ? (r.Whole ? "" : "part: ") + string.Join('|', r.Lines.Select(l => $"{l.At.TotalSeconds:0} {l.Text}")) : null;

    [Fact]
    public async Task PlainLines()
    {
        var film = Film("S_TEXT/UTF8", [.. Enumerable.Range(0, 40).Select(i => Text($"<i>Line</i>\r\n{i}"))]);
        Assert.Equal(string.Join('|', Enumerable.Range(0, 40).Select(i => $"{i * 60} Line {i}")), await Read(film));
        Assert.Null(await Read(film, 0)); // The picture.
        Assert.Null(await Read(film, 7));
    }

    [Fact]
    public async Task SimpleBlocksAndLongLines() => Assert.Equal($"0 {new string('a', 3000)}|60 b", await Read(Film("S_TEXT/UTF8", [Text(new string('a', 3000)), Text("b")], groups: false)));

    [Fact]
    public async Task StyledLines() => Assert.Equal("0 Well, then what", await Read(Film("S_TEXT/ASS", [Text(@"1,0,Main,,0,0,0,,{\i1}Well, then\Nwhat"), Text(@"2,0,Sign,,0,0,0,,{\p1}m 0 0 l 5 5")])));

    [Fact]
    public async Task PackedLines()
    {
        Assert.Equal("0 Hello", await Read(Film("S_TEXT/UTF8", [Packed("Hello")], El("6D80", El("6240", El("5034", El("4254", [0])))))));
        Assert.Equal("0 Hello", await Read(Film("S_TEXT/UTF8", [Text("llo")], El("6D80", El("6240", El("5034", El("4254", [3]), El("4255", Text("He"))))))));
    }

    [Fact]
    public async Task WhatCantBeReadIsSaid()
    {
        Assert.Null(await Read(Film("S_TEXT/UTF8", [Text("a")], indexed: false)));
        Assert.Null(await Read(Film("S_HDMV/PGS", [Text("a")])));
        Assert.Null(await Read(Text("<html>not a film</html>")));
        Assert.Null(await Read([]));
        var film = Film("S_TEXT/UTF8", [Text("a"), Text("b")]);
        for (var n = 1; n < film.Length; n += 97) await Read(film[..n]); // Cut off anywhere, it ends without a word.
        var random = new Random(5);
        for (var n = 0; n < 300; n++) { var broken = (byte[])film.Clone(); for (var k = 0; k < 4; k++) broken[random.Next(200)] = (byte)random.Next(256); await Read(broken); }
    }
}
