using System.Windows;
using VibeCast.Core;

namespace VibeCast;

public sealed partial class Playback
{
    private readonly SemaphoreSlim _frame = new(1);

    /// <summary>There can be pictures of the film for <see cref="Frames"/>.</summary>
    internal bool HasFrames => Active && _choice is { Part: var part } && (part.HasPictures || MayLookAhead(_server));

    /// <summary>Pictures of the film that is on, as JPEG files, by their times. The film always comes first.</summary>
    /// <param name="sharp">From the film itself, where the server is near. Otherwise the small ones that the server has made.</param>
    internal async Task<IReadOnlyList<FilmFrame>> Frames(IReadOnlyList<TimeSpan> at, bool sharp, CancellationToken stop)
    {
        List<FilmFrame> all = [];
        if (!Active || _choice is not { } choice) return all;
        var (server, length) = (_server, choice.Part.Duration is > 0 and var ms ? ms : _item?.Duration ?? long.MaxValue);
        var own = sharp && MayLookAhead(server);
        if (!own && !choice.Part.HasPictures) return all;
        var lib = own ? (await Engine()).Lib : null;
        await _frame.WaitAsync(stop);
        try
        {
            foreach (var time in at)
            {
                if (_choice != choice) break;
                for (var i = 0; _buffering && i < 40; i++) await Task.Delay(250, stop);
                var place = Math.Clamp((long)time.TotalMilliseconds, 0, Math.Max(0, length - 1000));
                byte[]? jpeg = null;
                if (lib is not null) jpeg = await FilmFrames.Take(lib, server.FileUrl(choice.Part.Key), place, stop);
                else
                    try { jpeg = await server.GetImageAsync(PlexServer.PicturePath(choice.Part, place), stop); }
                    catch (Exception e) when (e is System.Net.Http.HttpRequestException || e is OperationCanceledException && !stop.IsCancellationRequested) { }
                if (jpeg is { Length: > 0 }) all.Add(new(time, jpeg));
            }
        }
        finally { _frame.Release(); }
        return all;
    }

    /// <summary>Where a place of the video is in the window, whose size is given. Both go from 0 to 1 over the whole video, also when its black bars are left out here.</summary>
    internal Point PlaceOf(double x, double y, Size view)
    {
        if (_cropped) y = Math.Clamp((y - _bars.Top) / _bars.Height, 0, 1);
        return Popups.Within(x, y, Shape, view);
    }
}
