using System.Diagnostics;
using Windows.Media.Audio;
using Windows.Media.Devices;

namespace VibeCast;

/// <summary>
/// Windows' "Dolby Atmos for home theater". A browser cannot send Dolby to a receiver untouched, as VLC does. Its sound goes through
/// Windows' mixer, and only leaves as Atmos while this is on. Everything else then leaves as Atmos too, so it is on only where it helps.
/// </summary>
internal static class SpatialSound
{
    private static readonly string Atmos = SpatialAudioFormatSubtype.DolbyAtmosForHomeTheater;

    /// <summary>The output websites play through, or null without one.</summary>
    public static string? Output() => Try(() => MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default)) is { Length: > 0 } id ? id : null;

    /// <summary>Whether an output can send Atmos, and whether it is set to. It needs a TV or receiver that says it can, and Dolby Access.</summary>
    public static (bool Supported, bool On) Read(string output) =>
#if DEBUG
        Dev.Atmos is { } fake ? (true, fake.On) :
#endif
        Try(() =>
        {
            var c = SpatialAudioDeviceConfiguration.GetForDeviceId(output);
            return (c.IsSpatialAudioSupported && c.IsSpatialAudioFormatSupported(Atmos), Same(c.DefaultSpatialAudioFormat, Atmos));
        });

    /// <summary>Turns it on, or puts back what was there before. False when Windows refused.</summary>
    public static bool Write(string output, bool on, Settings settings)
    {
#if DEBUG
        if (Dev.Atmos is { } fake) return fake.Set(on);
#endif
        return Try(() =>
        {
            var c = SpatialAudioDeviceConfiguration.GetForDeviceId(output);
            if (on && !Same(c.DefaultSpatialAudioFormat, Atmos))
            {
                settings.SoundFormatBefore = c.DefaultSpatialAudioFormat;
                settings.Save();
            }
            var format = on ? Atmos : settings.SoundFormatBefore is { Length: > 0 } before && !Same(before, Atmos) ? before : Guid.Empty.ToString("B");
            return c.SetDefaultSpatialAudioFormatAsync(format).AsTask().GetAwaiter().GetResult().Status == SetDefaultSpatialAudioFormatStatus.Succeeded;
        });
    }

    private static bool Same(string? a, string b) => Guid.TryParse(a, out var x) && Guid.TryParse(b, out var y) && x == y;

    /// <summary>An output can disappear at any moment, for example with the TV that was switched off.</summary>
    private static T? Try<T>(Func<T> ask)
    {
        try { return ask(); }
        catch (Exception e) { Debug.WriteLine(e); return default; }
    }
}
