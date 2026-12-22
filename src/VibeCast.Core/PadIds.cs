namespace VibeCast.Core;

/// <summary>What the id says that SDL gives to every kind of controller, its GUID in hex.</summary>
public static class PadIds
{
    /// <summary>Who made it and which product it is, as numbers of USB. Both are 0 when the id has none.</summary>
    public static (int Vendor, int Product) Of(string kind)
    {
        // The bus, a checksum of the name, the vendor, 0, the product, 0. Two bytes each, the lower one first. Without numbers there is a name instead.
        if (kind.Length != 32 || Two(6) is not 0 || Two(10) is not 0) return (0, 0);
        return Two(4) is { } v && Two(8) is { } p ? (v, p) : (0, 0);
        int? Two(int at) => int.TryParse(kind.AsSpan(at * 2 + 2, 2).ToString() + kind.Substring(at * 2, 2), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var n) ? n : null;
    }

    /// <summary>
    /// The wireless adapters of 8BitDo. They show Windows a controller of their own, and nothing of the one that is paired with them. 3106 is also an
    /// Ultimate controller on its cable, so this is a reason to ask and no proof.
    /// </summary>
    public static bool MayBeAdapter(string kind) => Of(kind) is (0x2DC8, 0x3100 or 0x3105 or 0x3106 or 0x3107);
}
