using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The posters of Discover. Where a poster is comes from Plex's catalog online, for what is on the screen only, and is remembered on this PC. The picture
/// itself comes in the size it is needed.
/// </summary>
internal sealed class Posters(Finds finds, PlexOnline online)
{
    private static string FilePath => Path.Combine(Settings.Folder, "discover-posters.txt");
    /// <summary>For each number in Plex's catalog the address of its poster, empty when it has none.</summary>
    private static readonly Lazy<ConcurrentDictionary<string, string>> Known = new(() =>
    {
        var all = new ConcurrentDictionary<string, string>();
        try { foreach (var line in File.ReadLines(FilePath)) if (line.Split('\t') is [var id, var address]) all[id] = address; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return all;
    });
    /// <summary>Where the poster of a title is, when that is known already.</summary>
    public static string? Address(string id) => Known.Value.TryGetValue(id, out var a) && a.Length > 0 ? a : null;
    private readonly Lock _gate = new();
    private readonly List<(string Id, TaskCompletionSource<string?> Answer)> _asked = [];
    private bool _asking;

    public async Task<BitmapSource?> LoadAsync(int title, bool large, CancellationToken ct)
    {
#if DEBUG
        if (MadeUp.On) return await DrawnPoster.Of(finds[title], large, ct).ConfigureAwait(false);
#endif
        var f = finds[title];
        var address = f.Found is { } found ? found.PosterUrl ?? FoundTitle.Picture(found.Poster, "original") : null;
        address ??= await AddressAsync(f.PlexId, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(address)) return await DrawnPoster.Of(f, large, ct).ConfigureAwait(false);
        var (w, h) = large ? (SpacePainter.LargeWide, SpacePainter.LargeHigh) : (SpacePainter.SmallWide, SpacePainter.SmallHigh);
        var picture = await PictureAsync(PlexOnline.Picture(address, w, h), w, ct).ConfigureAwait(false);
        // A small one that is there already is better than a large one that is drawn.
        return picture ?? (large ? null : await DrawnPoster.Of(f, false, ct).ConfigureAwait(false));
    }

    private readonly Pauses _pictures = new(), _catalog = new();

    private async Task<BitmapSource?> PictureAsync(string? url, int wide, CancellationToken ct)
    {
        if (url is null || _pictures.Now) return null;
        BitmapSource? picture = null;
        try { picture = await ImageLoader.Web.LoadAsync(url, wide, ct).ConfigureAwait(false); }
        catch (Exception e) when (Errors.IsNetwork(e) && !ct.IsCancellationRequested) { }
        _pictures.Say(picture is not null);
        return picture;
    }

    /// <summary>Those asked for within a moment go to Plex together.</summary>
    private Task<string?> AddressAsync(string id, CancellationToken ct)
    {
        if (id.Length == 0) return Task.FromResult<string?>(null);
        if (Known.Value.TryGetValue(id, out var known)) return Task.FromResult<string?>(known);
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _asked.Add((id, answer));
            if (!_asking) { _asking = true; _ = Ask(); }
        }
        return answer.Task.WaitAsync(ct);
    }

    private async Task Ask()
    {
        while (true)
        {
            await Task.Delay(30).ConfigureAwait(false);
            List<(string Id, TaskCompletionSource<string?> Answer)> now;
            lock (_gate)
            {
                if (_asked.Count == 0) { _asking = false; return; }
                now = _asked.Take(24).ToList();
                _asked.RemoveRange(0, now.Count);
            }
            Dictionary<string, string?> found = [];
            if (!_catalog.Now)
            {
                try { found = await online.PostersAsync(now.Select(a => a.Id).Distinct().ToList()).ConfigureAwait(false); }
                catch (Exception e) when (Errors.IsNetwork(e)) { }
                _catalog.Say(found.Count > 0);
            }
            foreach (var (id, address) in found) Known.Value[id] = address ?? "";
            foreach (var (id, answer) in now) answer.TrySetResult(found.GetValueOrDefault(id));
            if (found.Count == 0) continue;
            try { await File.AppendAllLinesAsync(FilePath, found.Select(f => $"{f.Key}\t{f.Value}")).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Asked for again next time.
        }
    }
}
