namespace VibeCast;

/// <summary>The chance that all themes read as a picture of 256 by 256. Paper valley reads it here too, to know how its hills run.</summary>
internal static class ThemeChance
{
    public static readonly ushort[] All = Rolled();

    private static ushort[] Rolled()
    {
        var random = new Random(20261223);
        var all = new ushort[256 * 256];
        for (var i = 0; i < all.Length; i++) all[i] = (ushort)random.Next(65536);
        return all;
    }
}
