using System.Globalization;
using System.Text;
using System.Text.Json;

namespace VibeCast.Core;

/// <summary>One message between a phone and the screen it casts to. YouTube passes them on, in both directions.</summary>
/// <param name="Aid">Its number in the stream, which only those that come in have.</param>
public sealed record LoungeMessage(string Name, JsonElement? Data = null, int Aid = -1)
{
    /// <summary>A value in it, whatever its type. Empty when it isn't there.</summary>
    public string Text(string key)
    {
        if (Data is not { ValueKind: JsonValueKind.Object } d || !d.TryGetProperty(key, out var v)) return "";
        return v.ValueKind switch { JsonValueKind.String => v.GetString()!, JsonValueKind.Null => "", _ => v.GetRawText() };
    }

    public double? Number(string key) => double.TryParse(Text(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
    public bool Is(string key) => Text(key).Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Something that is JSON once more inside a text. Null when it is not.</summary>
    public JsonElement? Inner(string key)
    {
        if (Text(key) is not { Length: > 0 } t) return null;
        try { using var d = JsonDocument.Parse(t); return d.RootElement.Clone(); }
        catch (JsonException) { return null; }
    }
}

/// <summary>What the screen says, as the fields of a form.</summary>
public sealed record LoungeWord(string Name, params (string Key, string Value)[] Fields);

/// <summary>
/// Takes the messages out of the stream. It is made of pieces, each a length and then "[[7,["pause"]],[8,["seekTo",{"newTime":"12"}]]]", and arrives cut anywhere. Only the
/// brackets count here, since the lengths are in units that not everybody agrees on.
/// </summary>
public sealed class LoungeReader
{
    private const int Most = 2_000_000;
    private readonly StringBuilder _piece = new();
    private int _depth;
    private bool _text, _escaped;

    public List<LoungeMessage> Read(ReadOnlySpan<char> more)
    {
        var all = new List<LoungeMessage>();
        foreach (var c in more)
        {
            if (_depth == 0 && c != '[') continue;
            if (_piece.Length >= Most) throw new InvalidDataException("A message was too long.");
            _piece.Append(c);
            if (_text)
            {
                if (_escaped) _escaped = false;
                else if (c == '\\') _escaped = true;
                else if (c == '"') _text = false;
            }
            else if (c == '"') _text = true;
            else if (c is '[' or '{') _depth++;
            else if (c is ']' or '}' && --_depth == 0) { Take(_piece.ToString(), all); _piece.Clear(); }
        }
        return all;
    }

    private static void Take(string piece, List<LoungeMessage> all)
    {
        try
        {
            using var d = JsonDocument.Parse(piece);
            foreach (var one in d.RootElement.EnumerateArray())
                if (one.ValueKind == JsonValueKind.Array && one.GetArrayLength() == 2 && one[0].TryGetInt32(out var aid) && one[1] is { ValueKind: JsonValueKind.Array } what
                    && what.GetArrayLength() > 0 && what[0].ValueKind == JsonValueKind.String)
                    all.Add(new(what[0].GetString()!, what.GetArrayLength() > 1 ? what[1].Clone() : null, aid));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { } // Something else was sent. The next one counts.
    }
}
