using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LibVLCSharp.Shared;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace VibeCast;

/// <summary>Single pictures of a film of Plex, 640 wide, for a plugin that has to know what is to be seen. A silent VLC player of its own brings each, so that the film goes on as if nothing were.</summary>
internal static class FilmFrames
{
    private const int Width = 640;

    /// <returns>A JPEG file, or null when there was none to be had.</returns>
    public static async Task<byte[]?> Take(LibVLC lib, string url, long place, CancellationToken stop)
    {
        nint memory = 0;
        var height = 0;
        var player = new MediaPlayer(lib) { EnableKeyInput = false, EnableMouseInput = false };
        var shown = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Kept in variables, because VLC calls them until the player is gone.
        MediaPlayer.LibVLCVideoFormatCb format = (ref nint _, nint chroma, ref uint w, ref uint h, ref uint pitches, ref uint lines) =>
        {
            if (w == 0 || h == 0) return 0;
            Marshal.Copy("RV32"u8.ToArray(), 0, chroma, 4);
            height = Math.Clamp((int)(Width * (long)h / w) & ~1, 2, 2 * Width);
            (w, h, pitches, lines) = (Width, (uint)height, Width * 4, (uint)height);
            if (memory == 0) memory = Marshal.AllocHGlobal(Width * 4 * 2 * Width);
            return 1;
        };
        MediaPlayer.LibVLCVideoLockCb take = (_, planes) => { Marshal.WriteIntPtr(planes, memory); return 0; };
        var empty = 0;
        MediaPlayer.LibVLCVideoDisplayCb display = (_, _) =>
        {
            if (shown.Task.IsCompleted) return;
            unsafe
            {
                // Decoders often begin with pictures that are empty.
                var bytes = new ReadOnlySpan<byte>((void*)memory, Width * 4 * height);
                var light = 0;
                for (var i = 1; i < bytes.Length; i += 404) light = Math.Max(light, bytes[i]);
                if (light < 12 && ++empty < 12) return;
                var picture = BitmapSource.Create(Width, height, 96, 96, PixelFormats.Bgr32, null, memory, Width * 4 * height, Width * 4);
                using var into = new MemoryStream();
                var jpeg = new JpegBitmapEncoder { QualityLevel = 80, Frames = { BitmapFrame.Create(picture) } };
                jpeg.Save(into);
                shown.TrySetResult(into.ToArray());
            }
        };
        try
        {
            player.EncounteredError += (_, _) => shown.TrySetResult(null);
            player.EndReached += (_, _) => shown.TrySetResult(null);
            player.SetVideoFormatCallbacks(format, null);
            player.SetVideoCallbacks(take, null, display);
            using var media = new Media(lib, new Uri(url));
            media.AddOption(string.Create(CultureInfo.InvariantCulture, $":start-time={place / 1000.0:0.###}"));
            // On the processor, with half of it at most, and not from the nearest key picture but from that very time.
            foreach (var o in new[] { ":no-audio", ":no-spu", ":sub-track=999", ":network-caching=100", ":avcodec-hw=none", $":avcodec-threads={Math.Clamp(Environment.ProcessorCount / 2, 1, 8)}" }) media.AddOption(o);
            return player.Play(media) ? await shown.Task.WaitAsync(TimeSpan.FromSeconds(12), stop) : null;
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException) { return null; }
        finally
        {
            await Task.Run(() => { player.Stop(); player.Dispose(); });
            if (memory != 0) Marshal.FreeHGlobal(memory);
            GC.KeepAlive(format);
            GC.KeepAlive(take);
            GC.KeepAlive(display);
        }
    }
}
