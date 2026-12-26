using System.IO;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The video store in a party. Everybody walks through the one of the host: their VibeCast brings the server what is on the shelves, and each poster when
/// somebody comes near it. What the host is in the middle of watching stays out of it.
/// </summary>
internal sealed class StoreParty
{
    private readonly MainWindow _window;
    private readonly SemaphoreSlim _few = new(4);
    private Dictionary<string, string?>? _posters; // Of what is on the shelves, by the number of the title.
    private string? _brought;

    public StoreParty(MainWindow window)
    {
        _window = window;
        window.Link.Heard += m => { if (m.Kind == StoreShare.Kind && m.Text is { } what) _ = Bring(what); };
    }

    private Together Together => _window.Together;

    /// <summary>In whose store the person here is, when that is somebody else's. An older server can't pass one on.</summary>
    public string? Host => Together.Party is { Shops: true } p && p.Host != Together.Me ? p.Host : null;
    private bool Hosts => Together.Party is { Shops: true } p && p.Host == Together.Me;

    // ---- As the host ----

    private async Task Bring(string what)
    {
        if (!Hosts || _window.Link.Client is not { } client) return;
        await _few.WaitAsync();
        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            if (what == StoreShare.Stock || _posters is null)
            {
                if (!_window.HasPlex) { if (what == StoreShare.Stock) await client.Write(StoreShare.Path, new MemoryStream(), wait.Token); return; }
                var library = await StoreLibrary.Get(_window.Server, _window.PlexId + "|" + _window.PlexAccountName);
                if (what == StoreShare.Stock) { await Bring(client, library, wait.Token); return; }
                Know(StoreShare.Of(_window.PlexId ?? "", library.Sections));
            }
            // Only what is on the shelves, whatever is asked for.
            if (StoreShare.Read(what) is not { } p || !_posters!.TryGetValue(p.Title, out var poster) || !Hosts) return;
            var picture = poster is null ? [] : await _window.Server.GetImageAsync(PlexServer.ImagePath(poster, p.Large ? StoreShare.LargeWide : StoreShare.SmallWide, p.Large ? StoreShare.LargeHigh : StoreShare.SmallHigh), wait.Token);
            await client.Write($"{StoreShare.Path}/{what}", new MemoryStream(picture.Length > StoreShare.MostPoster ? [] : picture), wait.Token);
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { PluginManager.Log(StoreScreen.AppId, $"could not bring {what} to the party: {e.Message}"); }
        finally { _few.Release(); }
    }

    private async Task Bring(ServerClient client, StoreLibrary library, CancellationToken ct)
    {
        var share = StoreShare.Of(_window.PlexId ?? "", library.Sections);
        var (packed, mark) = await Task.Run(() => (share.Pack(), share.Mark), ct);
        if (!Hosts) return;
        Know(share);
        await client.Write(StoreShare.Path, new MemoryStream(share.Sections.Count == 0 || packed.Length > StoreShare.Most ? [] : packed), ct);
        _brought = mark;
        PluginManager.Log(StoreScreen.AppId, $"brought the store to the party: {_posters!.Count} titles, {packed.Length / 1024} KB");
    }

    private void Know(StoreShare share) => _posters = share.Sections.SelectMany(s => s.Titles).DistinctBy(t => t.Id).ToDictionary(t => t.Id, t => t.Poster);

    /// <summary>The host is in the store. Whoever comes from now on gets these shelves, also when the server still has others from before VibeCast was started again.</summary>
    public async void Renew(StoreLibrary library)
    {
        if (!Hosts || _window.Link.Client is not { } client) return;
        try
        {
            if (await Task.Run(() => StoreShare.Of(_window.PlexId ?? "", library.Sections).Mark) == _brought) return;
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await Bring(client, library, wait.Token);
        }
        catch (Exception e) when (ServerLink.IsNetwork(e)) { }
    }

    // ---- As a guest ----

    /// <summary>The store of the host. Null when it doesn't come, and then everybody has their own.</summary>
    public async Task<StoreShare?> Get(CancellationToken ct)
    {
        if (_window.Link.Client is not { } client) return null;
        try
        {
            var packed = await Read(client, StoreShare.Path, StoreShare.Most, ct);
            return await Task.Run(() => StoreShare.Unpack(packed), ct) is { Sections.Count: > 0 } share ? share : null;
        }
        catch (Exception e) when (ServerLink.IsNetwork(e) && !ct.IsCancellationRequested) { PluginManager.Log(StoreScreen.AppId, $"no store from the host: {e.Message}"); return null; }
    }

    private static async Task<byte[]> Read(ServerClient client, string path, int most, CancellationToken ct)
    {
        await using var from = await client.Read(path, ct: ct).ConfigureAwait(false);
        var (all, part) = (new MemoryStream(), new byte[1 << 16]);
        for (int n; (n = await from.ReadAsync(part, ct).ConfigureAwait(false)) > 0; all.Write(part, 0, n)) if (all.Length > most) throw new IOException("Too much.");
        return all.ToArray();
    }

    /// <summary>A poster from the shelves of the host.</summary>
    public async Task<BitmapSource?> Poster(string title, int width, CancellationToken ct)
    {
        if (_window.Link.Client is not { } client) return null;
        try
        {
            var data = await Read(client, $"{StoreShare.Path}/{StoreShare.Poster(title, width > StoreShare.SmallWide)}", StoreShare.MostPoster, ct).ConfigureAwait(false);
            return await Task.Run(() =>
            {
                var b = new BitmapImage();
                b.BeginInit();
                (b.CacheOption, b.CreateOptions, b.DecodePixelWidth, b.StreamSource) = (BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, width, new MemoryStream(data, false));
                b.EndInit();
                b.Freeze();
                return b;
            }, ct).ConfigureAwait(false);
        }
        catch (Exception e) when ((ServerLink.IsNetwork(e) || e is NotSupportedException or FileFormatException or ArgumentException) && !ct.IsCancellationRequested) { return null; }
    }

    // ---- Who is where ----

    /// <summary>The box somebody stands before, for the others: in which library, in which section, and which title.</summary>
    public static Browsing At(string server, int section, StoreTitle title, string sign, bool held, StorePose? walks = null, bool shows = false) =>
        new(StoreScreen.AppId) { Name = StoreScreen.Card.Name, Place = shows ? StoreShow.Place : held ? "held" : walks?.Say() ?? "shelf", Item = $"{server}/{section}/{title.Id}", Title = title.Name, Detail = sign };

    /// <summary>What such a message says, or null when it is about another store than this.</summary>
    public static (int Section, string Title, bool Held, StorePose? Walks)? Read(Browsing? b, string server) =>
        b is { App: StoreScreen.AppId } && b.Item?.Split('/') is [var s, var section, var id] && s == server && int.TryParse(section, out var n) ? (n, id, b.Place is "held" or StoreShow.Place, StorePose.Read(b.Place)) : null;

    /// <summary>Everybody else of the party who is in this store, and where.</summary>
    public IEnumerable<(Person Who, Browsing Sees, int Section, string Title, bool Held, StorePose? Walks)> Others(string server) =>
        from id in Together.Party?.Members ?? [] where id != Together.Me
        let sees = _window.Link.BrowsingOf(id)
        let at = Read(sees, server)
        let who = Together.Who(id)
        where at is not null && who is not null
        select (who, sees, at.Value.Section, at.Value.Title, at.Value.Held, at.Value.Walks);
}
