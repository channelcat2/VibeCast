namespace VibeCast;

/// <summary>Stands for the painter of the video store, whose words and colours the cases of films have. Nothing of it is used here but its sizes.</summary>
internal sealed class StorePainter
{
    public const int NearWide = 256, NearHigh = 384, NearSlots = 1, NearLevels = 7, FarWide = 64, FarHigh = 96, FarSlots = 1, FarLevels = 5, SignWide = 1024, SignHigh = 256;
    public void Far(int slot, byte[][] sizes) { }
    public void Near(int slot, byte[][] sizes) { }
}
