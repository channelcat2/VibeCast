using System.Globalization;
using System.Windows;
using System.Windows.Input;
using VibeCast.Core;

namespace VibeCast;

/// <summary>One anime: where to watch it, what else there is about it, and what its fans also like.</summary>
internal sealed class AnimeTitleScreen : Screen
{
    private readonly MainWindow _window;
    private readonly AnimeLists _lists;
    private readonly AnimeTaste _taste;
    private readonly AnimeTitle _title;
    private readonly AnimeStage _stage = new();
    private readonly AnimeRows _rows;
    private readonly System.Windows.Controls.TextBlock _note = Ui.Label("", 18, Showcase.Soft, maxWidth: 1000);
    private CatalogTitle? _catalog;
    private PlexItem? _own;
    private bool _looked, _closed;
    private int _wheel;

    public AnimeTitleScreen(MainWindow window, AnimeLists lists, AnimeTaste taste, AnimeTitle title)
    {
        (_window, _lists, _taste, _title) = (window, lists, taste, title);
        Background = _stage.Colours.Deep;
        _rows = new(_stage.Colours) { Margin = new Thickness(0, 642, 0, 0) };
        (_note.VerticalAlignment, _note.HorizontalAlignment, _note.Margin, _note.IsHitTestVisible) = (VerticalAlignment.Top, HorizontalAlignment.Left, new Thickness(76, 572, 0, 0), false);
        foreach (var e in new UIElement[] { _stage, _rows, _note }) Children.Add(e);
        _stage.Show(title, taste.SeenOf(title) is { } s ? Watched(s) : taste.Why(title));
        Fill();
        Look();
    }

    private static string Watched(SeenTitle s) => $"You watched it {(s.App == "plex" ? "in Plex" : $"on {ServiceName.Of(s.App).Name}")}";

    private void Fill()
    {
        var first = new List<GlideItem>();
        if (_own is { } own) first.Add(new ServiceCard("own", "plex", "Your Plex", null, [(MenuIcons.Check, "In your library")], "", () => OpenInPlex(own)));
        if (_catalog is { Platforms.Count: > 0 } known)
            foreach (var p in known.Platforms)
            {
                var service = ServiceName.Of(p.Service);
                first.Add(new ServiceCard($"{p.ServiceId}|{p.Detail}", service.Id, service.Name, service.Within, [.. p.Ways.Take(2).Select(w => (w.Kind is "rent" ? MenuIcons.Clock : MenuIcons.Check, w.Kind switch { "subscription" => "Included", "free" => "Free", "ads" => "Free with ads", "rent" => $"Rent {w.Price}", _ => $"Buy {w.Price}" }))], p.Quality, () => Go(p.Url, p.Service)));
            }
        else if (_looked && _catalog is null)
            foreach (var p in _title.Places)
            {
                var service = ServiceName.Of(p.Site);
                first.Add(new ServiceCard(p.Url, service.Id, service.Name, service.Within, [(MenuIcons.About, "On AniList's list")], "", () => Go(p.Url, p.Site)));
            }
        GlideButton Button(string key, string label, string icon, Action act) => new(key, label, ink => MenuIcons.Draw(icon, 29, ink, 2.3), new(System.Windows.Media.Color.FromRgb(0x15, 0x16, 0x1C)), act);
        var more = new List<GlideItem>();
        if (_title.Trailer is { } clip) more.Add(new GlideButton("trailer", "Trailer", ink => ServiceMark.Of("youtube")!.Draw(32, 28, ink), new(System.Windows.Media.Color.FromRgb(0x15, 0x16, 0x1C)), () => _window.Watch(new WebPlace("youtube", clip, $"{_title.Name}: Trailer", "", null, 0, 0, 0))));
        if (_window.Together.MayPoll) more.Add(Button("ask", "Ask the party", PartyLook.Poll, () => _window.Together.PollOn($"Watch {_title.Series}?", Poll.YesNo)));
        more.Add(Button("about", "Reviews and more", MenuIcons.About, More));

        var now = DateTimeOffset.Now;
        List<GlideItem> Cards(IEnumerable<AnimeTitle> titles) => [.. titles.Where(t => t.Cover is not null).Select(t => (GlideItem)new AnimeCard(t, t.NextShort(now), false, _taste.SeenOf(t) is not null, o => _window.Open(new AnimeTitleScreen(_window, _lists, _taste, o))))];
        var family = Cards(_lists.Titles.Values.Where(t => t.Id != _title.Id && AnimeTitle.Plain(t.Series) == AnimeTitle.Plain(_title.Series)).OrderBy(t => t.Year).Take(20));
        var like = Cards(_title.Likes.Where(l => _lists.Titles.ContainsKey(l.Id)).Select(l => _lists.Titles[l.Id]));
        var rows = new List<(string, string?, double, double, IReadOnlyList<GlideItem>)>();
        if (first.Count > 0) rows.Add(("where", "Where to watch", ServiceCard.High, 24, first));
        rows.Add(("more", first.Count > 0 ? null : !_looked ? "Looking for where to watch it…" : "Where to watch isn't known", 64, 16, more));
        if (like.Count > 0) rows.Add(("like", "Fans of it also like", AnimeCard.High, -14, like));
        if (family.Count > 0) rows.Add(("family", "Other seasons", AnimeCard.High, -14, family));
        _rows.Set(rows);
    }

    /// <summary>Whether it is in this Plex server, and where else it can be watched in this country. Only now that somebody opened it, and only for this one.</summary>
    private async void Look()
    {
        var plex = Quietly(InPlex);
        var where = Quietly(async () =>
        {
            if (Pick(await _window.Catalog.SearchAsync(_title.Series), _title.Names.Select(AnimeTitle.SeriesOf).Prepend(_title.Series)) is { } found) return found;
            // A later part with a name of its own is a season of the series everywhere else, such as "Tokyo Revengers: War of the Three Titans Arc".
            return _title is { Film: false, After.Length: > 0 } && _title.Series.IndexOf(": ", StringComparison.Ordinal) is > 2 and var end ? Pick(await _window.Catalog.SearchAsync(_title.Series[..end]), [_title.Series[..end]]) : null;
        });
        _own = await plex;
        if (_closed) return;
        if (_own is not null) Fill();
        _catalog = await where;
        if (_closed) return;
        _looked = true;
        var country = new RegionInfo(_window.Catalog.Country).EnglishName;
        _note.Text = _catalog is null ? _title.Places.Length > 0 ? "These services are listed on AniList. Not all of them have it in every country." : ""
            : _catalog.Platforms.Count == 0 ? $"Not available on any service in {country} right now, says JustWatch." : "";
        Fill();
    }

    private CatalogTitle? Pick(List<CatalogTitle> found, IEnumerable<string> names)
    {
        var type = _title.Film ? "movie" : "tv";
        foreach (var name in names.Distinct())
            // The year of a later season is not that of the series.
            if (Catalog.Same(found, type, name, _title.Later ? null : _title.Year, null) is { } same) return same;
        return null;
    }

    private async Task<PlexItem?> InPlex()
    {
        if (!_window.HasPlex || _window.Server is not { } server) return null;
        var names = _title.Names.Append(_title.Series).Select(AnimeTitle.Plain).ToHashSet();
        return (await server.SearchAsync(_title.Series)).SelectMany(h => h.Metadata ?? []).FirstOrDefault(i => i.Type == (_title.Film ? "movie" : "show") && names.Contains(AnimeTitle.Plain(i.Title))
            && (_title.Later || i.Year is null || _title.Year is null || Math.Abs(i.Year.Value - _title.Year.Value) <= 1));
    }

    private static async Task<T?> Quietly<T>(Func<Task<T?>> ask) where T : class
    {
        try { return await ask(); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return null; }
    }

    private void OpenInPlex(PlexItem own)
    {
        if (own.Type == "show") _window.Open(new ShowScreen(_window, own.RatingKey, own.Title, null));
        else Details.Open(_window, own);
    }

    private void Go(string url, string service) { if (_window.OpenOffer(url, _title.Series, service) is { } said) _note.Text = said; }

    /// <summary>The page that every film and series has, with critics, Reddit and the watchlist.</summary>
    private void More() => Discover.Open(_window, new FoundTitle
    {
        Type = _title.Film ? "movie" : "tv", Title = _title.Series, Year = _title.Later ? "" : _title.Year?.ToString(CultureInfo.InvariantCulture) ?? "", PosterUrl = _title.Cover, BackdropUrl = _title.Banner, Genres = [.. _title.Genres.Take(3)],
    }.ToItem(), false);

    public override bool OnNav(Nav key)
    {
        _stage.Awake();
        return _rows.OnNav(key);
    }

    public override void SetActive(bool active) => _rows.Active = active;
    public override void OnShown() { if (_looked) Fill(); } // A party may have begun or ended.
    public override void Close() { _closed = true; _rows.Close(); _stage.Close(); }
    internal override FrameworkElement? Pressed => _rows.Current;

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (!Pointer.Hidden) _stage.Awake(); }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled = true;
        if (Math.Abs(_wheel += e.Delta) < 120) return;
        _wheel = 0;
        _rows.Wheel(e.Delta);
    }

    internal Browsing Looks() => new(DiscoverScreen.AppId) { Name = "Discover", Title = _title.Name, Detail = "Anime", Picture = _title.Cover };
    internal string Describe() => $"anime title: at {_rows.Id} {_rows.Row?.Index}/{_rows.Row?.Items.Count} of {_rows.Count} rows, looked {_looked}, catalogue {_catalog?.Title ?? "none"}, plex {_own?.Title ?? "none"}, note \"{_note.Text}\", stage {_stage.Describe()}";
}
