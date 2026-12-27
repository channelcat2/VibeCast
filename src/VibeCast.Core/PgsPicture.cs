using System.Buffers.Binary;

namespace VibeCast.Core;

/// <summary>What one subtitle of a Blu-ray shows: dark writing on white, cut to where there is some, for whoever reads it.</summary>
/// <param name="Pixels">One byte each, row by row. 0 is black.</param>
public sealed record PgsPicture(int Width, int Height, byte[] Pixels)
{
    private const int Most = 4096, Edge = 12;

    /// <summary>Null when it takes the last one away, shows nothing, or is broken.</summary>
    /// <param name="data">All parts of one moment, as they are in a Matroska block.</param>
    public static PgsPicture? Read(ReadOnlySpan<byte> data)
    {
        var shade = new byte[256]; // By number of the colour.
        Array.Fill(shade, (byte)255);
        var pictures = new Dictionary<int, (int W, int H, List<byte> Rows)>();
        var places = new List<(int Id, int X, int Y)>();
        while (data.Length >= 3)
        {
            var (kind, size) = (data[0], BinaryPrimitives.ReadUInt16BigEndian(data[1..]));
            if (3 + size > data.Length) break;
            var part = data.Slice(3, size);
            data = data[(3 + size)..];
            switch (kind)
            {
                case 0x14: // Colours: number, brightness, two for the tint, and how solid it is.
                    for (var i = 2; i + 5 <= part.Length; i += 5) shade[part[i]] = (byte)(255 - Math.Clamp((part[i + 1] - 16) * 255 / 219, 0, 255) * part[i + 4] / 255);
                    break;
                case 0x15 when part.Length >= 4: // A picture, perhaps in several parts.
                    var id = BinaryPrimitives.ReadUInt16BigEndian(part);
                    if ((part[3] & 0x80) != 0)
                    {
                        if (part.Length < 11) return null;
                        pictures[id] = (BinaryPrimitives.ReadUInt16BigEndian(part[7..]), BinaryPrimitives.ReadUInt16BigEndian(part[9..]), [.. part[11..]]);
                    }
                    else if (pictures.TryGetValue(id, out var begun)) begun.Rows.AddRange(part[4..]);
                    break;
                case 0x16 when part.Length >= 11: // What is shown where.
                    places.Clear();
                    var at = 11;
                    for (var n = part[10]; n > 0 && at + 8 <= part.Length; n--)
                    {
                        places.Add((BinaryPrimitives.ReadUInt16BigEndian(part[at..]), BinaryPrimitives.ReadUInt16BigEndian(part[(at + 4)..]), BinaryPrimitives.ReadUInt16BigEndian(part[(at + 6)..])));
                        at += (part[at + 3] & 0x80) != 0 ? 16 : 8;
                    }
                    break;
            }
        }
        var shown = places.Where(p => pictures.TryGetValue(p.Id, out var o) && o.W is > 0 and <= Most && o.H is > 0 and <= Most).Select(p => (p.X, p.Y, Of: pictures[p.Id])).ToList();
        if (shown.Count == 0) return null;
        var (left, top) = (shown.Min(s => s.X), shown.Min(s => s.Y));
        var (width, height) = (shown.Max(s => s.X + s.Of.W) - left, shown.Max(s => s.Y + s.Of.H) - top);
        if (width > Most || height > Most) return null;
        var all = new byte[width * height];
        Array.Fill(all, (byte)255);
        foreach (var (x, y, of) in shown) Draw(of.Rows, of.W, of.H, all.AsSpan((y - top) * width + x - left), width, shade);
        return Cut(all, width, height);
    }

    private static void Draw(List<byte> rows, int w, int h, Span<byte> to, int stride, byte[] shade)
    {
        var (x, y) = (0, 0);
        for (var i = 0; i < rows.Count && y < h;)
        {
            int colour = rows[i++], many = 1;
            if (colour == 0)
            {
                if (i >= rows.Count) return;
                var how = rows[i++];
                if (how == 0) { (x, y) = (0, y + 1); continue; }
                many = how & 0x3F;
                if ((how & 0x40) != 0) { if (i >= rows.Count) return; many = many << 8 | rows[i++]; }
                if ((how & 0x80) != 0) { if (i >= rows.Count) return; colour = rows[i++]; }
            }
            many = Math.Min(many, w - x);
            if (many <= 0) continue;
            to.Slice(y * stride + x, many).Fill(shade[colour]);
            x += many;
        }
    }

    /// <summary>Only where there is writing, with a white edge, which it is read better with.</summary>
    private static PgsPicture? Cut(byte[] all, int width, int height)
    {
        var (left, top, right, bottom) = (width, height, -1, -1);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (all[y * width + x] < 128) (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
        if (right - left < 2 || bottom - top < 2) return null;
        var (w, h) = (right - left + 1 + 2 * Edge, bottom - top + 1 + 2 * Edge);
        var cut = new byte[w * h];
        Array.Fill(cut, (byte)255);
        for (var y = top; y <= bottom; y++) all.AsSpan(y * width + left, right - left + 1).CopyTo(cut.AsSpan((y - top + Edge) * w + Edge));
        return new(w, h, cut);
    }
}
