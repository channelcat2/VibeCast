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
    private readonly Lock _gate = new();
    private readonly List<(string Id, TaskCompletionSource<string?> Answer)> _asked = [];
    private bool _asking;

    public async Task<BitmapSource?> LoadAsync(int title, bool large, CancellationToken ct)
    {
#if DEBUG
        if (MadeUp.On) return MadeUp.Poster(finds[title], large);
#endif
        var f = finds[title];
        var address = f.Found is { } found ? found.PosterUrl ?? FoundTitle.Picture(found.Poster, "original") : null;
        address ??= await AddressAsync(f.PlexId, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(address)) return null;
        var (w, h) = large ? (SpacePainter.LargeWide, SpacePainter.LargeHigh) : (SpacePainter.SmallWide, SpacePainter.SmallHigh);
        return PlexOnline.Picture(address, w, h) is { } url ? await ImageLoader.Web.LoadAsync(url, w, ct).ConfigureAwait(false) : null;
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
            try { found = await online.PostersAsync(now.Select(a => a.Id).Distinct().ToList()).ConfigureAwait(false); }
            catch (Exception e) when (Errors.IsNetwork(e)) { }
            foreach (var (id, address) in found) Known.Value[id] = address ?? "";
            foreach (var (id, answer) in now) answer.TrySetResult(found.GetValueOrDefault(id));
            if (found.Count == 0) continue;
            try { await File.AppendAllLinesAsync(FilePath, found.Select(f => $"{f.Key}\t{f.Value}")).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Asked for again next time.
        }
    }
}
