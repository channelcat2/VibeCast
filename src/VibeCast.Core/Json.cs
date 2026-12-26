using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VibeCast.Core;

/// <summary>Plex is loose about types: the same field can be 1, "1" or true depending on server version.</summary>
public sealed class LooseBool : JsonConverter<bool>
{
    public override bool Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.Number => r.TryGetInt64(out var n) && n != 0,
        JsonTokenType.String => r.GetString() is "1" or "true" or "True",
        _ => false,
    };
    public override void Write(Utf8JsonWriter w, bool v, JsonSerializerOptions o) => w.WriteBooleanValue(v);
}

public sealed class LooseString : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
    {
        switch (r.TokenType)
        {
            case JsonTokenType.String: return r.GetString();
            case JsonTokenType.Number:
                return r.TryGetInt64(out var n)
                    ? n.ToString(CultureInfo.InvariantCulture)
                    : r.GetDouble().ToString(CultureInfo.InvariantCulture);
            case JsonTokenType.True: return "1";
            case JsonTokenType.False: return "0";
            case JsonTokenType.Null: return null;
            default: r.Skip(); return null;
        }
    }
    public override void Write(Utf8JsonWriter w, string v, JsonSerializerOptions o) => w.WriteStringValue(v);
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    Converters = [typeof(LooseBool), typeof(LooseString)])]
[JsonSerializable(typeof(PlexPin))]
[JsonSerializable(typeof(PlexUser))]
[JsonSerializable(typeof(PlexHome))]
[JsonSerializable(typeof(List<PlexResource>))]
[JsonSerializable(typeof(PlexResponse))]
[JsonSerializable(typeof(ManageResponse))]
public sealed partial class PlexJson : JsonSerializerContext;
