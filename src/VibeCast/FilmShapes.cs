using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using LibVLCSharp.Shared;
using VibeCast.Core;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace VibeCast;

/// <summary>
/// Looks through a film for black bars that are part of the video. Silent VLC players of their own hand over single pictures
/// of it, 240 pixels wide but with every row. What was found is kept, so each film is looked through once.
/// </summary>
internal sealed class FilmShapes
{
    /// <param name="Done">Looked through from start to end. Otherwise only a few pictures were seen.</param>
    /// <param name="Height">The rows the video really has. What Plex says is sometimes wrong.</param>
    public sealed record Known(double Top, double Bottom, int Height, bool Done, long Seen)
    {
        [System.Text.Json.Serialization.JsonIgnore] public FilmPicture Picture => new(Top, Bottom);
    }

    private const int Width = 240, Most = 2000;
#if DEBUG
    /// <summary>For checks: how much of films was loaded for this, in bytes.</summary>
    internal static long Loaded;
#endif
    private readonly string _file = Path.Combine(Settings.Folder, "film-shapes.json");
    private readonly Lock _lock = new();
    private Dictionary<string, Known>? _known;

    private Dictionary<string, Known> All()
    {
        if (_known is not null) return _known;
        try { return _known = JsonSerializer.Deserialize<Dictionary<string, Known>>(File.ReadAllText(_file)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return _known = []; }
    }

    /// <param name="part">The address of the file in Plex. It changes with the file.</param>
    public Known? Of(string part) { lock (_lock) return All().GetValueOrDefault(part); }

    public void Keep(string part, FilmPicture picture, int height, bool done)
    {
        lock (_lock)
        {
            var all = All();
            all[part] = new(picture.Top, picture.Bottom, height, done, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            foreach (var old in all.OrderBy(k => k.Value.Seen).Take(all.Count - Most).Select(k => k.Key).ToList()) all.Remove(old);
            try
            {
                File.WriteAllText(_file + ".new", JsonSerializer.Serialize(all));
                File.Move(_file + ".new", _file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The black rows of the film's picture at this place. Null when there was none to be had. Each place has a player of its own, so that a picture can't be from anywhere else.</summary>
    /// <param name="height">The rows of the video, as Plex says. The answer is in these, and with it come the rows it really has.</param>
    public static async Task<(int Top, int Bottom, int Real)?> Look(LibVLC lib, string url, int height, long place, CancellationToken stop)
    {
        height += height & 1;
        var real = height;
        var memory = Marshal.AllocHGlobal(Width * height * 2);
        var player = new MediaPlayer(lib) { EnableKeyInput = false, EnableMouseInput = false };
        // Kept in variables, because VLC calls them until the player is gone.
        var shown = new TaskCompletionSource<(int, int, int)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        MediaPlayer.LibVLCVideoFormatCb format = (ref nint _, nint chroma, ref uint w, ref uint h, ref uint pitches, ref uint lines) =>
        {
            Marshal.Copy("I420"u8.ToArray(), 0, chroma, 4);
            if (Math.Abs((int)h - height) > 16) real = (int)h; // It may count a few rows that are only there to fill up a block.
            (w, h) = (Width, (uint)height); // VLC makes the picture as small as this. Every row is there, but not every column.
            unsafe
            {
                fixed (uint* p = &pitches, l = &lines) (p[0], p[1], p[2], l[0], l[1], l[2]) = (Width, Width / 2, Width / 2, (uint)height, (uint)height / 2, (uint)height / 2);
            }
            return 1;
        };
        MediaPlayer.LibVLCVideoLockCb take = (_, planes) =>
        {
            Marshal.WriteIntPtr(planes, 0, memory);
            Marshal.WriteIntPtr(planes, nint.Size, memory + Width * height);
            Marshal.WriteIntPtr(planes, nint.Size * 2, memory + Width * height + Width / 2 * (height / 2));
            return 0;
        };
        var empty = 0;
        MediaPlayer.LibVLCVideoDisplayCb display = (_, _) =>
        {
            if (shown.Task.IsCompleted) return;
            (int Top, int Bottom)? rows;
            unsafe { rows = BlackBars.Of(new ReadOnlySpan<byte>((void*)memory, Width * height), Width, height); }
            // Decoders often begin with pictures that are empty. A place that is really black gives the same for a second, and then says nothing about the film.
            if ((rows is null || rows.Value.Top == height) && ++empty < 24) return;
            shown.TrySetResult(rows is var (top, bottom) ? (top, bottom, real) : null);
        };
        try
        {
            player.EncounteredError += (_, _) => shown.TrySetResult(null);
            player.EndReached += (_, _) => shown.TrySetResult(null);
            player.SetVideoFormatCallbacks(format, null);
            player.SetVideoCallbacks(take, null, display);
            using var media = new Media(lib, new Uri(url));
            media.AddOption(string.Create(System.Globalization.CultureInfo.InvariantCulture, $":start-time={place / 1000.0:0.###}"));
            // It decodes on the processor, a picture here and there, and leaves the graphics card to the film.
            foreach (var o in new[] { ":no-audio", ":no-spu", ":sub-track=999", ":input-fast-seek", ":network-caching=100", ":avcodec-hw=none" }) media.AddOption(o);
            if (!player.Play(media)) return null;
#if DEBUG
            try { return await shown.Task.WaitAsync(TimeSpan.FromSeconds(10), stop); }
            finally { Interlocked.Add(ref Loaded, media.Statistics.ReadBytes); }
#else
            return await shown.Task.WaitAsync(TimeSpan.FromSeconds(10), stop);
#endif
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException) { return null; }
        finally
        {
            await Task.Run(() => { player.Stop(); player.Dispose(); });
            Marshal.FreeHGlobal(memory);
            GC.KeepAlive(format);
            GC.KeepAlive(take);
            GC.KeepAlive(display);
        }
    }
}
