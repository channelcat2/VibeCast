using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What the pages may ask the window to do.</summary>
public interface IShell
{
    Settings Settings { get; }
    PlexServer Server { get; }
    ImageLoader Images { get; }
    void Open(Screen screen);
    void Play(PlexItem item, bool fromStart = false);
    void FocusContent();
    void SettingsChanged();
    string CecStatus { get; }
    Updates Updates { get; }
    void RestartToUpdate();
    void SignOut();
    List<(string Id, string Name)> AudioDevices();
}

public static class Errors
{
    public static bool IsNetwork(Exception e) =>
        e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or System.IO.IOException;
}

public sealed class MessageScreen : Screen
{
    private readonly ChipRow _chips = new() { Margin = new Thickness(0, 36, 0, 0), Active = true, HorizontalAlignment = HorizontalAlignment.Center };

    public MessageScreen(string title, string? detail = null, params (string Label, Action Do)[] actions)
    {
        var t = Ui.Label(title, 42, bold: true, maxWidth: 1100);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var s = Ui.Stack(t);
        if (detail is not null)
        {
            var d = Ui.Label(detail, 24, Ui.Dim, maxWidth: 1000).Margin(0, 14, 0, 0);
            d.HorizontalAlignment = HorizontalAlignment.Center;
            d.TextAlignment = TextAlignment.Center;
            s.Children.Add(d);
        }
        foreach (var (label, act) in actions) _chips.Add(label, act);
        s.Children.Add(_chips);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
    }

    public override bool OnNav(Nav key) => _chips.OnNav(key);
}

public sealed class SignInScreen : Screen
{
    private readonly TextBlock _code = Ui.Label("····", 130, Ui.Accent, true);
    private readonly TextBlock _status = Ui.Label("Getting a code…", 24, Ui.Dim, maxWidth: 1000);
    private readonly PlexAccount _account;
    private readonly Action<string> _signedIn;
    private readonly CancellationTokenSource _cts = new();

    public SignInScreen(PlexAccount account, Action<string> signedIn)
    {
        (_account, _signedIn) = (account, signedIn);
        var s = Ui.Stack(
            Ui.Label("Sign in to Plex", 46, bold: true),
            Ui.Label("On your phone or computer, open plex.tv/link and enter this code.", 28, Ui.Dim).Margin(0, 12, 0, 20),
            _code, _status);
        s.HorizontalAlignment = HorizontalAlignment.Center;
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
        Run();
    }

    private async void Run()
    {
        try
        {
            while (true)
            {
                try
                {
                    var pin = await _account.CreatePinAsync(_cts.Token);
                    _code.Text = pin.Code;
                    _status.Text = "Waiting for you to enter the code. This page continues by itself.";
                    if (await _account.WaitForTokenAsync(pin, TimeSpan.FromSeconds(2), _cts.Token) is { } token)
                    {
                        _signedIn(token);
                        return;
                    }
                }
                catch (Exception e) when (Errors.IsNetwork(e) && !_cts.IsCancellationRequested)
                {
                    _status.Text = "Can't reach plex.tv. Check the internet connection. Trying again…";
                    await Task.Delay(4000, _cts.Token);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public override void Close() => _cts.Cancel();
    public override bool OnNav(Nav key) => false;
}

public sealed class HomeScreen : Screen
{
    private readonly IShell _shell;
    private readonly TileBoard _board;
    private readonly TextBlock _status = Ui.Label("Loading…", 26, Ui.Dim).Margin(70, 40, 0, 0);
    private HashSet<PlexItem> _resume = [];
    private bool _failed;

    public HomeScreen(IShell shell)
    {
        _shell = shell;
        Children.Add(_board = new TileBoard(shell.Images, false));
        Children.Add(_status);
        _board.Clicked += shell.FocusContent;
        _board.Activated += item =>
        {
            if (_resume.Contains(item) && item.IsPlayable) shell.Play(item);
            else Details.Open(shell, item);
        };
    }

    public override async void OnShown()
    {
        try
        {
            var hubs = await _shell.Server.GetHomeAsync();
            _resume = hubs.Where(h => h.IsResume).SelectMany(h => h.Metadata!).ToHashSet();
            _board.SetRows(hubs.Select(h => new BoardRow(h.Title, TileShape.Poster, h.Metadata!.Count, i => h.Metadata[i])).ToList(),
                _board.Row, _board.Column);
            _failed = false;
            _status.Text = hubs.Count == 0 ? "Nothing here yet. Choose a library above." : "";
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            _failed = true;
            _status.Text = _board.IsEmpty ? "Can't reach the server. Press OK to try again." : "";
        }
    }

    public override void SetActive(bool active) => _board.Active = active;

    public override bool OnNav(Nav key)
    {
        if (key == Nav.Select && _failed && _board.IsEmpty)
        {
            _status.Text = "Loading…";
            OnShown();
            return true;
        }
        return _board.OnNav(key);
    }
}

public sealed class LibraryScreen : Screen
{
    private const int PageSize = 120;
    private readonly IShell _shell;
    private readonly PlexDirectory _library;
    private readonly TileBoard _board;
    private readonly TextBlock _status = Ui.Label("Loading…", 26, Ui.Dim).Margin(70, 40, 0, 0);
    private readonly Dictionary<int, PlexItem> _items = [];
    private readonly HashSet<int> _asked = [];
    private readonly CancellationTokenSource _cts = new();
    private List<PlexDirectory>? _letters;
    private int _total = -1, _columns;

    public LibraryScreen(IShell shell, PlexDirectory library)
    {
        (_shell, _library) = (shell, library);
        Children.Add(_board = new TileBoard(shell.Images, true));
        Children.Add(_status);
        _board.Clicked += shell.FocusContent;
        _board.Activated += item => Details.Open(shell, item);
        _board.SizeChanged += (_, _) => Build();
        LoadPage(0);
        LoadLetters();
    }

    private async void LoadLetters()
    {
        try { _letters = await _shell.Server.GetFirstCharactersAsync(_library, _cts.Token); }
        catch (Exception e) when (Errors.IsNetwork(e)) { /* letter jump is a convenience */ }
    }

    private async void LoadPage(int page)
    {
        if (!_asked.Add(page)) return;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var (items, total) = await _shell.Server.GetLibraryPageAsync(_library, page * PageSize, PageSize, _cts.Token);
                for (var i = 0; i < items.Count; i++) _items[page * PageSize + i] = items[i];
                if (total != _total) { _total = total; Build(true); }
                else _board.FillMissing();
                _status.Text = total == 0 ? "This library is empty." : "";
                return;
            }
            catch (Exception e) when (Errors.IsNetwork(e))
            {
                if (_total < 0) _status.Text = "Can't reach the server. Trying again…";
                await Task.Delay(3000);
            }
        }
    }

    private void Build(bool force = false)
    {
        var columns = TileBoard.ColumnsFor(_board.ActualWidth);
        if (_total < 0 || _board.ActualWidth < 1 || (columns == _columns && !force)) return;
        var index = _board.Row * _columns + _board.Column;
        _columns = columns;
        var rows = new List<BoardRow>((_total + columns - 1) / columns);
        for (var start = 0; start < _total; start += columns)
        {
            var s = start;
            rows.Add(new BoardRow(null, TileShape.Poster, Math.Min(columns, _total - s), i => Item(s + i)));
        }
        _board.SetRows(rows, index / columns, index % columns);
    }

    private PlexItem? Item(int i)
    {
        if (_items.TryGetValue(i, out var item)) return item;
        LoadPage(i / PageSize);
        return null;
    }

    public override void OnLetter(char c)
    {
        if (_letters is null || _columns == 0) return;
        var index = 0;
        foreach (var l in _letters)
        {
            if (l.Title.Length > 0 && char.ToUpperInvariant(l.Title[0]) == char.ToUpperInvariant(c))
            {
                _board.Select(index / _columns, index % _columns);
                return;
            }
            index += l.Size;
        }
    }

    public override void Close() => _cts.Cancel();
    public override void SetActive(bool active) => _board.Active = active;
    public override bool OnNav(Nav key) => _board.OnNav(key);
}

public static class Details
{
    public static void Open(IShell shell, PlexItem item)
    {
        switch (item.Type)
        {
            case "movie": shell.Open(new MovieScreen(shell, item)); break;
            case "show": shell.Open(new ShowScreen(shell, item.RatingKey, item.Title, null)); break;
            case "season": shell.Open(new ShowScreen(shell, item.ParentRatingKey ?? item.RatingKey, item.ParentTitle ?? item.Title, item.Index)); break;
            case "episode": shell.Play(item); break;
        }
    }

    /// <summary>Artwork on the right that fades into the page.</summary>
    public static async void Backdrop(IShell shell, Image target, string? art, Screen owner)
    {
        if (art is null) return;
        var image = await shell.Images.LoadAsync(PlexServer.ImagePath(art, 1920, 1080), 1920, CancellationToken.None);
        if (image is null || !owner.IsLoaded) return;
        target.Source = image;
        target.BeginAnimation(UIElement.OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 0.5, TimeSpan.FromMilliseconds(300)));
    }

    public static Image BackdropImage()
    {
        var mask = new LinearGradientBrush(Colors.Transparent, Colors.Black, new Point(0, 0), new Point(0.7, 0));
        mask.Freeze();
        return new Image
        {
            Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            OpacityMask = mask, Opacity = 0, MaxWidth = 1920,
        };
    }
}

public sealed class MovieScreen : Screen
{
    private readonly IShell _shell;
    private readonly TextBlock _meta, _summary, _note = Ui.Label("", 20, Ui.Danger, maxWidth: 900).Margin(0, 18, 0, 0);
    private readonly WrapPanel _badges = new() { Margin = new Thickness(0, 20, 0, 0) };
    private readonly ChipRow _chips = new() { Margin = new Thickness(0, 34, 0, 0), Active = true };
    private PlexItem _item;

    public MovieScreen(IShell shell, PlexItem item)
    {
        (_shell, _item) = (shell, item);
        var art = Details.BackdropImage();
        Children.Add(art);
        _meta = Ui.Label(Meta(item), 24, Ui.Dim).Margin(0, 10, 0, 0);
        _summary = Ui.Label("", 24, maxWidth: 900).Margin(0, 26, 0, 0);
        _summary.MaxHeight = 330;
        var s = Ui.Stack(Ui.Label(item.Title, 58, bold: true, maxWidth: 1200), _meta, _badges, _summary, _chips, _note);
        s.Margin = new Thickness(70, 0, 70, 0);
        s.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(s);
        BuildChips();
        Loaded += (_, _) => { if (art.Source is null) Details.Backdrop(shell, art, item.Art, this); };
    }

    private static string Meta(PlexItem i) => string.Join("   ·   ", new[]
    {
        i.Year?.ToString(), i.Duration > 0 ? Ui.Duration(i.Duration) : null, i.ContentRating,
    }.Concat(i.Ratings).Where(x => x is not null));

    public override async void OnShown()
    {
        try
        {
            if (await _shell.Server.GetItemAsync(_item.RatingKey) is not { } full) return;
            _item = full;
            _meta.Text = Meta(full);
            _summary.Text = full.Summary ?? "";
            _badges.Children.Clear();
            var media = MediaChoice.Best(full);
            foreach (var b in media?.Badges() ?? [])
                _badges.Children.Add(new Border
                {
                    BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 4, 12, 6), Margin = new Thickness(0, 0, 12, 0), Child = Ui.Label(b, 19, bold: true),
                });
            _note.Text = media?.Hdr == HdrKind.DolbyVisionOnly
                ? "This file only has a Dolby Vision (profile 5) picture. VLC can't decode that, so colours will look wrong." : "";
            BuildChips();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _note.Text = "Can't reach the server."; }
    }

    private void BuildChips()
    {
        var index = _chips.Index;
        _chips.Clear();
        if (_item.ViewOffset > 0)
        {
            _chips.Add($"Resume from {Ui.Time(_item.ViewOffset)}", () => _shell.Play(_item));
            _chips.Add("Play from start", () => _shell.Play(_item, true));
        }
        else _chips.Add("Play", () => _shell.Play(_item));
        _chips.Add(_item.ViewCount > 0 ? "Mark unwatched" : "Mark watched", ToggleWatched);
        _chips.Focus(index);
    }

    private async void ToggleWatched()
    {
        try
        {
            await _shell.Server.SetWatchedAsync(_item, _item.ViewCount == 0);
            OnShown();
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { _note.Text = "Can't reach the server."; }
    }

    public override bool OnNav(Nav key)
    {
        if (key is Nav.PlayPause or Nav.Play) { _shell.Play(_item); return true; }
        return _chips.OnNav(key);
    }
}

public sealed class ShowScreen : Screen
{
    private readonly IShell _shell;
    private readonly string _showKey;
    private readonly int? _season;
    private readonly TileBoard _board;
    private readonly TextBlock _summary, _status = Ui.Label("Loading…", 26, Ui.Dim).Margin(70, 20, 0, 0);
    private readonly Image _art = Details.BackdropImage();
    private bool _built;

    public ShowScreen(IShell shell, string showKey, string title, int? season)
    {
        (_shell, _showKey, _season) = (shell, showKey, season);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        // On a canvas, so a tall picture cannot stretch the header row.
        var back = new Canvas { ClipToBounds = true };
        SetRowSpan(back, 2);
        _art.Width = 1400;
        Canvas.SetRight(_art, 0);
        back.Children.Add(_art);
        Children.Add(back);
        _summary = Ui.Label("", 21, Ui.Dim, maxWidth: 1100).Margin(0, 10, 0, 0);
        _summary.MaxHeight = 92;
        var head = Ui.Stack(Ui.Label(title, 50, bold: true, maxWidth: 1400), _summary);
        head.Margin = new Thickness(70, 46, 70, 16);
        Children.Add(head);
        _board = new TileBoard(shell.Images, false) { Active = true };
        _board.Activated += e => shell.Play(e);
        SetRow(_board, 1);
        SetRow(_status, 1);
        Children.Add(_board);
        Children.Add(_status);
    }

    public override async void OnShown()
    {
        try
        {
            var episodes = _shell.Server.GetEpisodesAsync(_showKey);
            var show = _shell.Server.GetItemAsync(_showKey);
            await Task.WhenAll(episodes, show);
            var seasons = (await episodes).GroupBy(e => e.ParentIndex ?? 0)
                .OrderBy(g => g.Key == 0 ? int.MaxValue : g.Key) // specials last
                .Select(g => (Number: g.Key, Title: g.First().ParentTitle ?? $"Season {g.Key}", Episodes: g.ToList())).ToList();
            var (row, col) = (_board.Row, _board.Column);
            if (!_built) (row, col) = Start(seasons.Select(s => (s.Number, s.Episodes)).ToList());
            _built = true;
            if (await show is { } full && _art.Source is null)
            {
                _summary.Text = full.Summary ?? "";
                Details.Backdrop(_shell, _art, full.Art, this);
            }
            _board.SetRows(seasons.Select(s => new BoardRow(s.Title, TileShape.Landscape, s.Episodes.Count, i => s.Episodes[i])).ToList(), row, col);
            _status.Text = seasons.Count == 0 ? "No episodes." : "";
        }
        catch (Exception e) when (Errors.IsNetwork(e))
        {
            if (!_built) _status.Text = "Can't reach the server. Press Back and try again.";
        }
    }

    /// <summary>Opens on the chosen season, or on the first episode not yet watched.</summary>
    private (int, int) Start(List<(int Number, List<PlexItem> Episodes)> seasons)
    {
        for (var r = 0; r < seasons.Count; r++)
        {
            if (_season is { } wanted && seasons[r].Number != wanted) continue;
            var c = seasons[r].Episodes.FindIndex(e => !e.IsWatched);
            if (c >= 0) return (r, c);
            if (_season is not null) return (r, 0);
        }
        return (0, 0);
    }

    public override bool OnNav(Nav key) => _board.OnNav(key);
}

public sealed class SettingsScreen : Screen
{
    /// <summary>Change gets -1 or 1. A setting with no value is a plain action, and so is a button, whose value only informs.</summary>
    private sealed record Option(string Name, string Help, Func<string>? Value, Action<int> Change, bool Button = false, Func<string>? LiveHelp = null);

    private readonly List<Option> _options;
    private readonly List<(Border Box, TextBlock Name, TextBlock Value)> _rows = [];
    private readonly TextBlock _help = Ui.Label("", 22, Ui.Dim, maxWidth: 1180).Margin(70, 14, 0, 0);
    private int _index;
    private readonly IShell _shell;
    private bool _active;

    public SettingsScreen(IShell shell)
    {
        _shell = shell;
        var s = shell.Settings;
        Action<int> Set(Action<int> change) => by => { change(by); s.Save(); shell.SettingsChanged(); };
        static T Step<T>(List<T> all, T now, int by) => all[(Math.Max(0, all.IndexOf(now)) + by + all.Count) % all.Count];
        static string OnOff(bool b) => b ? "On" : "Off";

        var devices = shell.AudioDevices();
        devices.Insert(0, ("", "Windows default"));
        var displays = Displays.All();
        var display = Displays.Choose(s.Display);

        _options =
        [
            new("Dolby Atmos and surround", "Sends Dolby and DTS sound untouched to a TV, soundbar or receiver over HDMI. Turn this on for Atmos. "
                + "Leave it off for headphones, a DAC or PC speakers. While it is on, set the volume on the receiver.",
                () => s.Passthrough ? "Send to receiver" : "Decode on this PC", Set(_ => s.Passthrough = !s.Passthrough)),
            new("Sound output", "Where the sound goes. For Atmos, choose the HDMI output your TV or receiver is on.",
                () => devices.FirstOrDefault(d => d.Id == (s.AudioDevice ?? "")).Name ?? "Not connected",
                Set(by => s.AudioDevice = Step(devices.Select(d => d.Id).ToList(), s.AudioDevice ?? "", by) is { Length: > 0 } id ? id : null)),
            new("Automatic HDR", "Turns Windows HDR on for HDR films and off again afterwards. "
                + (Displays.GetHdr(display.Device).Supported ? "This display supports HDR."
                    : "This display does not report HDR support, so HDR films are converted to normal colour."),
                () => OnOff(s.AutoHdr), Set(_ => s.AutoHdr = !s.AutoHdr)),
            new("HDR in YouTube and Netflix", "Turns Windows HDR on while YouTube or Netflix is open, because they only offer HDR films when it is already on. "
                + "The whole screen changes to HDR, so menus and ordinary videos can look a little different.",
                () => OnOff(s.StreamingHdr), Set(_ => s.StreamingHdr = !s.StreamingHdr)),
            new("Simple YouTube", "Shows YouTube as rows of large pictures, with a preview of the highlighted video. Off shows YouTube's own website.",
                () => OnOff(s.SimpleYouTube), Set(_ => s.SimpleYouTube = !s.SimpleYouTube)),
            new("Simple Crunchyroll", "Shows Crunchyroll as rows of large pictures, with a description of the highlighted series. Off shows Crunchyroll's own website.",
                () => OnOff(s.SimpleCrunchyroll), Set(_ => s.SimpleCrunchyroll = !s.SimpleCrunchyroll)),
            new("Simple Twitch", "Shows Twitch as rows of large pictures, with a preview of the highlighted stream. Off shows Twitch's own website.",
                () => OnOff(s.SimpleTwitch), Set(_ => s.SimpleTwitch = !s.SimpleTwitch)),
            new("Match refresh rate", $"Switches the screen to a rate that shows each film frame evenly. It is at {Displays.CurrentHz(display.Device)} Hz now. "
                + "The screen may go black for a moment when a film starts and ends.",
                () => OnOff(s.MatchRefreshRate), Set(_ => s.MatchRefreshRate = !s.MatchRefreshRate)),
            new("Hardware decoding", "Uses the graphics card to decode video. Turn it off only if a film shows picture errors.",
                () => OnOff(s.HardwareDecoding), Set(_ => s.HardwareDecoding = !s.HardwareDecoding)),
            new("Network buffer", "A larger buffer starts a little slower but rides out a weak Wi-Fi connection.",
                () => s.BufferMs switch { <= 1500 => "Normal", <= 4000 => "Large", _ => "Very large" },
                Set(by => s.BufferMs = Step([1500, 4000, 10000], s.BufferMs, by))),
            new("Skip length", "How far Left and Right jump during playback.",
                () => $"{s.SkipSeconds} seconds", Set(by => s.SkipSeconds = Step([5, 10, 15, 30], s.SkipSeconds, by))),
            new("Play next episode", "Starts the next episode when one ends.",
                () => OnOff(s.AutoplayNext), Set(_ => s.AutoplayNext = !s.AutoplayNext)),
            new("Menu sounds", "Plays quiet sounds as you move around the menus, through the sound output Windows uses. Films and websites are not affected.",
                () => OnOff(s.Sounds), Set(_ => s.Sounds = !s.Sounds)),
            new("Screen", "Which display VibeCast uses. Takes effect the next time VibeCast starts.",
                () => Displays.Choose(s.Display) is var d ? $"{d.Name} ({d.Width}×{d.Height})" : "",
                Set(by => s.Display = Step(displays.Select(d => d.Device).ToList(), Displays.Choose(s.Display).Device, by))),
            new("TV remote (HDMI-CEC)", "Uses the TV's own remote. If the adapter is on a different TV input than the picture, choose the input that shows VibeCast. "
                + shell.CecStatus,
                () => s.CecInput switch { < 0 => "Off", 0 => "Automatic", var n => $"HDMI {n}" },
                Set(by => s.CecInput = Step([Cec.Off, Cec.Automatic, 1, 2, 3, 4], s.CecInput, by))),
            new("Automatic updates", "Fetches new versions of VibeCast when nothing is playing, and puts them in when you exit.",
                () => OnOff(s.AutoUpdate), Set(_ => s.AutoUpdate = !s.AutoUpdate)),
            new("Version", "", () => shell.Updates.Status,
                _ => { if (shell.Updates.Ready) shell.RestartToUpdate(); else shell.Updates.Check(); }, true, () => shell.Updates.Help),
            new("Sign out", "Removes your Plex sign-in from this PC.", null, _ => shell.SignOut()),
        ];

        var list = new StackPanel { Margin = new Thickness(70, 20, 70, 0), Width = 1180, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 0; i < _options.Count; i++)
        {
            var index = i;
            var name = Ui.Label(_options[i].Name, 25, bold: true);
            var value = Ui.Label("", 25, maxWidth: 700);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.TextWrapping = TextWrapping.NoWrap;
            var box = new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(26, 14, 26, 16), Margin = new Thickness(0, 0, 0, 8),
                Child = new Grid { Children = { name, value } },
            };
            box.MouseLeftButtonUp += (_, _) => { shell.FocusContent(); _index = index; OnNav(Nav.Select); };
            list.Children.Add(box);
            _rows.Add((box, name, value));
        }
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(120) });
        Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        SetRow(_help, 1);
        Children.Add(_help);
        Paint();
        shell.Updates.Changed += Paint;
    }

    public override void Close() => _shell.Updates.Changed -= Paint;

    private void Paint()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var on = _active && i == _index;
            var (box, name, value) = _rows[i];
            box.Background = on ? Ui.Accent : Ui.Panel;
            name.Foreground = on ? Ui.OnAccent : Ui.Text;
            value.Foreground = on ? Ui.OnAccent : Ui.Dim;
            var v = _options[i].Value?.Invoke();
            value.Text = on && v is not null && !_options[i].Button ? $"‹  {v}  ›" : v ?? "";
        }
        _help.Text = _options[_index].LiveHelp?.Invoke() ?? _options[_index].Help;
        _rows[_index].Box.BringIntoView();
    }

    public override void SetActive(bool active) { _active = active; Paint(); }

    public override bool OnNav(Nav key)
    {
        var o = _options[_index];
        switch (key)
        {
            case Nav.Up when _index > 0: _index--; Sounds.Play(Cue.Move); break;
            case Nav.Down when _index < _options.Count - 1: _index++; Sounds.Play(Cue.Move); break;
            case Nav.Left or Nav.Right when o.Value is null || o.Button: return true;
            case Nav.Left: o.Change(-1); Sounds.Play(Cue.Move); break;
            case Nav.Right or Nav.Select: o.Change(1); break;
            default: return false;
        }
        Paint();
        return true;
    }
}
