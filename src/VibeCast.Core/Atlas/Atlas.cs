using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace VibeCast.Core;

/// <summary>
/// A map of well known films and series, by how alike they are. It comes with VibeCast and is made by tools/atlas from Wikidata, whose facts belong to
/// everybody (CC0). There are no pictures in it: those come from Plex's catalog, for what is on the screen.
/// </summary>
public sealed class Atlas
{
    /// <summary>How many titles like it each one knows.</summary>
    public const int Likes = 14;

    public required AtlasTitle[] Titles { get; init; }
    public required string[] People { get; init; }
    public required string[] Subjects { get; init; }
    public required string[] Genres { get; init; }
    /// <summary>What parts of the map are about: large ones, and smaller ones to read from closer by.</summary>
    public required AtlasRegion[] Regions { get; init; }
    /// <summary>The size of the map, in posters.</summary>
    public int Columns { get; init; }
    public int Rows { get; init; }
    /// <summary>Which title is at each place, row by row. -1 is an empty one.</summary>
    public required int[] Places { get; init; }
    private readonly Dictionary<string, int> _byPlex = [];
    private readonly Dictionary<(bool Series, int Tmdb), int> _byTmdb = [];
    private readonly Dictionary<string, int> _byName = new(StringComparer.Ordinal);

    private static readonly Lazy<Atlas> Read = new(() =>
    {
        using var s = typeof(Atlas).Assembly.GetManifestResourceStream("atlas.br") ?? throw new FileNotFoundException("atlas.br");
        return From(s);
    });
    /// <summary>Reading it takes some 50 ms the first time, so not on the thread of a page.</summary>
    public static Atlas Shipped => Read.Value;

    public int At(int column, int row) => column < 0 || row < 0 || column >= Columns || row >= Rows ? -1 : Places[row * Columns + column];
    public int OfPlex(string? id) => id is not null && _byPlex.TryGetValue(id, out var i) ? i : -1;
    public int OfTmdb(bool series, int id) => _byTmdb.TryGetValue((series, id), out var i) ? i : -1;

    /// <summary>A title by its name. The year may be one off, because countries get a film at different times.</summary>
    public int OfName(string name, int? year, bool? series)
    {
        foreach (var kind in series is { } known ? new[] { known } : [false, true])
            foreach (var off in year is null ? new[] { 0 } : [0, -1, 1])
                if (_byName.TryGetValue(Key(name, kind, year + off), out var i)) return i;
        return -1;
    }

    private static string Key(string name, bool series, int? year)
    {
        var b = new StringBuilder(series ? "s" : "f");
        foreach (var c in name.Normalize(NormalizationForm.FormD)) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
        return b.Append('|').Append(year?.ToString() ?? "").ToString();
    }

    /// <summary>What two titles have in common, the most telling first, such as a director. Null when only their kind is alike.</summary>
    public string? Common(AtlasTitle a, AtlasTitle b)
    {
        foreach (var p in a.Makers) if (b.Makers.Contains(p)) return $"Also by {People[p]}";
        foreach (var p in a.Makers) if (b.Cast.Contains(p)) return $"With {People[p]}";
        foreach (var p in a.Cast) if (b.Cast.Contains(p)) return $"Also with {People[p]}";
        foreach (var p in a.Cast) if (b.Makers.Contains(p)) return $"By {People[p]}";
        foreach (var s in a.About) if (b.About.Contains(s)) return $"Also about {Lower(Subjects[s])}";
        return null;
    }

    /// <summary>A subject in the middle of a sentence. Names keep their capitals.</summary>
    private static string Lower(string s) => s.Skip(1).Any(char.IsUpper) || s.Contains(' ') && char.IsUpper(s[s.LastIndexOf(' ') + 1]) ? s : char.ToLowerInvariant(s[0]) + s[1..];

    public int Genre(string name) => Array.IndexOf(Genres, name);

    internal static Atlas From(Stream packed)
    {
        using var open = new BrotliStream(packed, CompressionMode.Decompress);
        using var all = new MemoryStream();
        open.CopyTo(all);
        var r = new Reader(all.GetBuffer().AsMemory(0, (int)all.Length));
        if (Encoding.ASCII.GetString(r.Take(8)) != "VATLAS1\0") throw new InvalidDataException("Not a map of titles.");
        var n = (int)r.U4();
        var (columns, rows) = (r.U2(), r.U2());
        string[] Names(int count) { var a = new string[count]; for (var i = 0; i < count; i++) a[i] = r.Text(); return a; }
        var people = Names(r.U2());
        var subjects = Names(r.U2());
        var genres = Names(r.U1());
        var regions = new List<AtlasRegion>();
        foreach (var large in new[] { true, false })
            for (var left = r.U2(); left > 0; left--) regions.Add(new(r.Text(), r.F4(), r.F4(), r.U2(), large));
        var t = new AtlasTitle[n];
        for (var i = 0; i < n; i++) t[i] = new() { Index = i, PlexId = Convert.ToHexStringLower(r.Take(12)) };
        for (var i = 0; i < n; i++) t[i].Tmdb = (int)r.U4();
        for (var i = 0; i < n; i++) t[i].Series = r.U1() == 1;
        for (var i = 0; i < n; i++) t[i].Year = r.U2();
        for (var i = 0; i < n; i++) t[i].End = r.U2();
        for (var i = 0; i < n; i++) t[i].Minutes = r.U2();
        for (var i = 0; i < n; i++) t[i].Genres = r.U8();
        for (var i = 0; i < n; i++) t[i].Main = r.U1();
        for (var i = 0; i < n; i++) t[i].Light = (sbyte)r.U1() / 100f;
        for (var i = 0; i < n; i++) t[i].Tense = (sbyte)r.U1() / 100f;
        for (var i = 0; i < n; i++) t[i].Fame = r.U2() / 65535f;
        for (var i = 0; i < n; i++) t[i].Awards = r.U1();
        for (var i = 0; i < n; i++) t[i].Column = r.U2();
        for (var i = 0; i < n; i++) t[i].Row = r.U2();
        foreach (var x in t) x.Like = new int[Likes];
        for (var k = 0; k < Likes; k++) for (var i = 0; i < n; i++) t[i].Like[k] = r.U2();
        int[][] Lists()
        {
            var a = new int[n][];
            for (var i = 0; i < n; i++) a[i] = new int[r.U1()];
            foreach (var one in a) for (var i = 0; i < one.Length; i++) one[i] = r.U2();
            return a;
        }
        var (makers, cast, about) = (Lists(), Lists(), Lists());
        for (var i = 0; i < n; i++) (t[i].Makers, t[i].Cast, t[i].About, t[i].Name) = (makers[i], cast[i], about[i], r.Text());

        var places = new int[columns * rows];
        Array.Fill(places, -1);
        foreach (var x in t) places[x.Row * columns + x.Column] = x.Index;
        var atlas = new Atlas { Titles = t, People = people, Subjects = subjects, Genres = genres, Regions = [.. regions], Columns = columns, Rows = rows, Places = places };
        // The best known one first, so that it is the one a name stands for.
        foreach (var x in t.OrderByDescending(x => x.Fame))
        {
            atlas._byPlex.TryAdd(x.PlexId, x.Index);
            atlas._byTmdb.TryAdd((x.Series, x.Tmdb), x.Index);
            atlas._byName.TryAdd(Key(x.Name, x.Series, x.Year), x.Index);
            atlas._byName.TryAdd(Key(x.Name, x.Series, null), x.Index);
        }
        return atlas;
    }

    private sealed class Reader(ReadOnlyMemory<byte> all)
    {
        private int _at;
        public ReadOnlySpan<byte> Take(int n) => all.Span.Slice((_at += n) - n, n);
        public byte U1() => Take(1)[0];
        public ushort U2() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public uint U4() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public ulong U8() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
        public float F4() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
        public string Text() => Encoding.UTF8.GetString(Take(U1()));
    }
}

/// <summary>A part of the map, with its middle in posters.</summary>
public sealed record AtlasRegion(string Name, float X, float Y, int Size, bool Large);

/// <summary>A film or series on the map.</summary>
public sealed class AtlasTitle
{
    public int Index { get; init; }
    /// <summary>Its number in Plex's catalog online.</summary>
    public string PlexId { get; init; } = "";
    public int Tmdb { get; internal set; }
    public bool Series { get; internal set; }
    public string Name { get; internal set; } = "";
    public int Year { get; internal set; }
    /// <summary>The year a series ended, or 0.</summary>
    public int End { get; internal set; }
    public int Minutes { get; internal set; }
    /// <summary>One bit for each of <see cref="Atlas.Genres"/>.</summary>
    public ulong Genres { get; internal set; }
    /// <summary>The genre it is coloured by, or 255.</summary>
    public int Main { get; internal set; }
    /// <summary>From -1 to 1: from dark to light, and from calm to intense.</summary>
    public float Light { get; internal set; }
    public float Tense { get; internal set; }
    /// <summary>From 0 to 1, how well known it is among all on the map.</summary>
    public float Fame { get; internal set; }
    public int Awards { get; internal set; }
    public int Column { get; internal set; }
    public int Row { get; internal set; }
    /// <summary>The titles most like it, the nearest first.</summary>
    public int[] Like { get; internal set; } = [];
    public int[] Makers { get; internal set; } = [];
    public int[] Cast { get; internal set; } = [];
    public int[] About { get; internal set; } = [];
}
