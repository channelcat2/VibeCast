using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The app Cable TV: the guide, with every channel and what is on now and later. The programme in focus is above it, with a little of its picture.</summary>
internal sealed class CableScreen : Screen, IWheeled
{
    public const string AppId = CableTv.AppId;
    public static readonly Look Card = new("Cable TV", "Channels from your library, on all day", Look.Rgb(0x06182B), Look.Rgb(0x1F6FB8), Look.Rgb(0xF2B233),
        [("M7.6 1.6a1.1 1.1 0 0 1 1.5.2L12 5.3l2.9-3.5a1.1 1.1 0 1 1 1.7 1.4L14.3 6H20a2.5 2.5 0 0 1 2.5 2.5v10A2.5 2.5 0 0 1 20 21H4a2.5 2.5 0 0 1-2.5-2.5v-10A2.5 2.5 0 0 1 4 6h5.7L7.4 3.2a1.1 1.1 0 0 1 .2-1.6zM5 8.4A1.1 1.1 0 0 0 3.9 9.5v8A1.1 1.1 0 0 0 5 18.6h10.4a1.1 1.1 0 0 0 1.1-1.1v-8a1.1 1.1 0 0 0-1.1-1.1zM19.4 9a1.2 1.2 0 1 0 0 2.4 1.2 1.2 0 0 0 0-2.4zm0 4a1.2 1.2 0 1 0 0 2.4 1.2 1.2 0 0 0 0-2.4z", 1)]);

    private const double Side = 70, ArtWide = 624, ArtHigh = 351, ArtTop = 56, GridTop = 452;

    private readonly MainWindow _window;
    private readonly CableGrid _grid = new() { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Side, GridTop, Side, 0) };
    private readonly OneRating _rating = new(29, 48);
    private readonly TextBlock _channel = Ui.Label("", 24, Ui.Accent, true), _title = Ui.Label("", 48, bold: true, maxWidth: 1080), _meta = Ui.Label("", 22, Showcase.Soft, maxWidth: 1080), _times = Ui.Label("", 22, bold: true), _summary = Ui.Label("", 22, maxWidth: 1060),
        _clock = Ui.Label("", 22, Showcase.Soft), _digits = Ui.Label("", 44, bold: true), _hint = Ui.Label("", 19, Ui.Dim), _provider = Ui.Label("", 21, bold: true), _breaks = Ui.Label("", 19, Ui.Dim);
    private readonly CableDrawing _emblem = CableDrawing.Emblem(CableProvider.Usual, 46);
    private readonly System.Windows.Shapes.Path _sort = MenuIcons.Draw(CableIcons.Tv, 28, Ui.Accent, 2.1), _breaksMark = MenuIcons.Draw(CableIcons.Horn, 24, Ui.Dim);
    private readonly ImageBrush _print = new() { Stretch = Stretch.UniformToFill };
    private readonly System.Windows.Shapes.Rectangle _art = new() { Width = ArtWide, Height = ArtHigh, RadiusX = 10, RadiusY = 10, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, ArtTop, Side, 0) };
    private readonly Grid _all = new() { Visibility = Visibility.Collapsed };
    private readonly Border _typed;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(5) }, _number = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private MessageScreen? _message;
    private CableProviderPage? _choice;
    private string? _shownArt, _shownItem;
    private int _turn;
    private bool _closed;

    private CableTv Tv => _window.Tv;

    public CableScreen(MainWindow window)
    {
        _window = window;
        _title.MaxHeight = 118;
        _summary.MaxHeight = 122;
        _art.Fill = _print;
        var words = Ui.Stack(new StackPanel { Orientation = Orientation.Horizontal, Children = { _sort.Margin(0, 3, 12, 0), _channel } }, RatingMarks.Beside(_title, _rating).Margin(0, 6, 0, 6), _meta, _times.Margin(0, 10, 0, 0), _summary.Margin(0, 12, 0, 0)).Margin(Side, ArtTop - 6, 0, 0);
        (words.HorizontalAlignment, words.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        _typed = new Border { Background = Ui.PanelHigh, CornerRadius = new CornerRadius(14), Padding = new Thickness(26, 4, 26, 10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = _digits, Visibility = Visibility.Collapsed };
        (_clock.VerticalAlignment, _hint.VerticalAlignment, _hint.HorizontalAlignment) = (VerticalAlignment.Top, VerticalAlignment.Bottom, HorizontalAlignment.Center);
        _provider.VerticalAlignment = _breaks.VerticalAlignment = VerticalAlignment.Center;
        var whose = new StackPanel { Orientation = Orientation.Horizontal, Children = { _emblem, _provider.Margin(14, 0, 0, 2) }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Side + 2, 0, 0, 14) };
        var ads = new StackPanel { Orientation = Orientation.Horizontal, Children = { _breaksMark, _breaks.Margin(10, 0, 0, 1) }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, Side, 24) };
        foreach (var e in new UIElement[] { words, _art, _grid, whose, ads, _clock.Margin(Side + 4, GridTop + 9, 0, 0), _hint.Margin(0, 0, 0, 24), _typed.Margin(0, ArtTop + 18, Side + 18, 0) }) _all.Children.Add(e);
        Children.Add(_all);
        _grid.Focused += Follow;
        _grid.Pressed += Choose;
        _tick.Tick += (_, _) => Tick();
        _number.Tick += (_, _) => ToNumber();
        InHand.While(this, () => _hint.Text = InHand.Say("Press OK to watch") + (InHand.Name(Nav.Menu) is { } menu ? $"        {menu}  More options" : "") + (InHand.With == Hand.Controller ? "" : "        0-9  Channel number"));
        IsVisibleChanged += (_, _) => _tick.IsEnabled = IsVisible && !_closed;
        Load();
    }

    private async void Load()
    {
        if (_grid.Guide is null) Say("Loading channels…");
        for (var i = 0; i < 100 && !_window.HasPlex && !_closed; i++) await Task.Delay(100);
        if (_closed) return;
        if (!_window.HasPlex) { Say("Cable TV plays from your Plex library", "Open Plex to sign in, then come back.", ("Try again", Load)); return; }
        try
        {
            var channels = await Tv.Channels();
            if (_closed) return;
            if (channels.Count == 0 && Tv.Guide.Provider.Id != CableProvider.Usual)
            {
                Say($"{Tv.Guide.Provider.Name} has no channels for your library", "It needs series and films of its time. Another provider may have more.", ("Choose another provider", Providers));
                return;
            }
            if (channels.Count == 0) { Say("No channels yet", $"Channels are made from your library. A channel needs at least {Cable.FewestFilms} films, or a series with 8 episodes."); return; }
            if (_window.Settings.CableProvider is null && _choice is null) Providers(); // The first time one chooses.
            _grid.Guide = Tv.Guide;
            _grid.Skin(Tv.Guide.Provider);
            _channel.Foreground = _sort.Stroke = _grid.Accent;
            (_emblem.Drawing, _provider.Text) = (CableArt.EmblemOf(Tv.Guide.Provider.Id), Tv.Guide.Provider.Name);
            (_breaks.Text, _breaksMark.Opacity) = (_window.Settings.CableBreaks == CableBreaks.Off ? "No commercials" : "Commercials", _window.Settings.CableBreaks == CableBreaks.Off ? 0.6 : 1);
            _grid.Take(channels, Tv.Channel?.Id);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { if (!_closed) Say("Can't reach the server.", null, ("Try again", Load)); return; }
        Children.Remove(_message);
        _message = null;
        if (_all.Visibility != Visibility.Visible) Ui.Animate(_all, OpacityProperty, 1, 260, 0);
        _all.Visibility = _choice is null ? Visibility.Visible : Visibility.Collapsed;
        Tick();
        Tv.Warm();
    }

    /// <summary>The page where one chooses the provider.</summary>
    private void Providers()
    {
        var left = _all.Visibility == Visibility.Visible || _message is not null; // It comes out of what was there.
        if (_choice is not null) { _choice.Close(); Children.Remove(_choice); }
        Children.Remove(_message);
        _message = null;
        _turn++;
        _window.Preview.Stop();
        var s = _window.Settings;
        _choice = new(s.CableProvider, s.CableBreaks, _window.Images, left, (id, breaks) =>
        {
            (s.CableProvider, s.CableBreaks) = (id, breaks);
            _window.SaveSoon();
            Ahead();
        }, _ => Done());
        Children.Add(_choice);
        _all.Visibility = Visibility.Collapsed;
        _choice.Count(Tv.Guide);
    }

    /// <summary>Its page is up, whose picture goes on beside it on a wide screen.</summary>
    internal bool Choosing => _choice is not null;

    /// <summary>Reads the channels while the page still goes into the set. Load says what went wrong, if anything did.</summary>
    private async void Ahead()
    {
        try { await Tv.Channels(); }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
    }

    private void Done()
    {
        Children.Remove(_choice);
        _choice = null;
        Load();
    }

    private void Breaks(CableBreaks breaks)
    {
        if (_window.Settings.CableBreaks == breaks) return;
        _window.Settings.CableBreaks = breaks;
        _window.SaveSoon();
        Load();
    }

    private void Say(string title, string? detail = null, params (string, Action)[] actions)
    {
        Children.Remove(_message);
        Children.Add(_message = new MessageScreen(title, detail, actions));
        _all.Visibility = Visibility.Collapsed;
    }

    public override void OnShown()
    {
        if (_message is not null || _choice is not null || _grid.Guide is null) return;
        Load(); // Another day may have begun, or another library is in use.
    }

    public override void Close()
    {
        _closed = true;
        _choice?.Close();
        _turn++;
        _tick.Stop();
        _number.Stop();
        _window.Preview.Stop();
        Tv.Cool();
    }

    private void Tick()
    {
        _clock.Text = DateTime.Now.ToString("t");
        _grid.Pass();
        if (_grid.Now is { } now) SayTimes(now);
    }

    // ---- The programme in focus ----

    public override (Rect Area, ImageSource? Image)? Picture => TitleMenus.InWindow(_art, new Rect(0, 0, ArtWide, ArtHigh)) is { } r ? (r, _print.ImageSource) : null;
    private Rect? Place() => _all.IsVisible ? TitleMenus.InWindow(_art, new Rect(0, 0, ArtWide, ArtHigh)) : null;

    private void SayTimes(Airing on)
    {
        var now = DateTime.UtcNow;
        _times.Text = $"{CableBanner.Clock(on.Start)} – {CableBanner.Clock(on.End)}" + (on.Start > now ? "" : now < on.End ? $"   ·   {Cable.Left(on.End - now)}" : "   ·   Ended");
    }

    private async void Follow()
    {
        var turn = ++_turn;
        _window.Preview.Stop();
        if (_grid.Channel is not { } channel || _choice is not null) return;
        _channel.Text = $"{channel.Number}   {channel.Name}";
        _sort.Data = Geometry.Parse(CableIcons.Of(channel));
        if (_grid.Now is not { } on) { _rating.Of(null); (_title.Text, _meta.Text, _times.Text, _summary.Text) = ("", "", "", ""); return; }
        var item = on.Item;
        _title.Text = item.DisplayTitle;
        if (item.Type == "episode") _meta.Text = item.DisplaySubtitle; else _meta.Text = Showcase.Meta(item);
        _rating.Of(item);
        SayTimes(on);
        if (_shownItem != item.RatingKey) _summary.Text = item.Summary ?? "";
        ShowArt(item.Art ?? item.Thumb);
        await Task.Delay(140); // Not for everything that is passed by.
        if (turn != _turn || _closed) return;
        PlexItem? full;
        try { full = await _window.Titles.Get(item.RatingKey); }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        if (turn != _turn || _closed || full is null) return;
        (_shownItem, _summary.Text) = (item.RatingKey, full.Summary ?? "");
        if (item.Type != "episode") _meta.Text = Showcase.Meta(full);
        if (on.IsOn(DateTime.UtcNow)) _window.Preview.Start(full, Math.Max(1, on.At(DateTime.UtcNow.AddSeconds(1.5))), Place, null);
    }

    private async void ShowArt(string? art)
    {
        if (art == _shownArt) return;
        _shownArt = art;
        var picture = art is null ? null : await _window.Images.LoadAsync(PlexServer.ImagePath(art, 1280, 720), 1280, CancellationToken.None);
        if (_shownArt != art || _closed) return;
        _print.ImageSource = picture;
        Ui.Animate(_print, Brush.OpacityProperty, 1, 260, 0.3);
    }

    // ---- What one does ----

    private void Choose()
    {
        if (_grid.Channel is not { } channel || _grid.Now is not { } on) return;
        if (on.Start > DateTime.UtcNow) More(); else Tv.Tune(channel);
    }

    private void More()
    {
        if (_grid.Channel is not { } channel || _grid.Now is not { } on) return;
        _window.ShowMenu(null, () => Lines(channel, on), on.Item.DisplayTitle);
    }

    private IEnumerable<MenuItem> Lines(CableChannel channel, Airing on)
    {
        yield return new($"Watch channel {channel.Number}", () => Tv.Tune(channel)) { Icon = MenuIcons.Play, Help = on.Start > DateTime.UtcNow ? $"{channel.Name}, with what is on now. This title starts at {CableBanner.Clock(on.Start)}." : $"{channel.Name}, where the program is now." };
        yield return new("Watch from the beginning", () => _window.Play(on.Item, true)) { Icon = MenuIcons.Restart, Help = "Plays this title as in Plex, not as part of the channel. Plex saves your position." };
        if (on.Item.Type == "movie") yield return new("Details", () => Details.Open(_window, on.Item)) { Icon = MenuIcons.About };
        yield return new("TV provider", Providers) { Icon = CableIcons.Dish, Value = () => Tv.Guide.Provider.Name, Help = "Each provider has its own channels and schedule, such as cable of the 90s or whole series in order." };
        yield return new("Commercials", () => { }) { Icon = CableIcons.Horn, Value = () => _window.Settings.CableBreaks switch { CableBreaks.Off => "Off", CableBreaks.Short => "Short breaks", _ => "Like real TV" }, Sub = Kinds, Help = "Breaks with commercials that fit the channel and its time. They come from YouTube." };
    }

    private IEnumerable<MenuItem> Kinds()
    {
        MenuItem One(CableBreaks kind, string name, string help) => new(name, () => Breaks(kind), Current: _window.Settings.CableBreaks == kind) { Radio = true, Icon = CableIcons.Of(kind), Help = help };
        yield return One(CableBreaks.Off, "Off", "Programs follow each other closely.");
        yield return One(CableBreaks.Short, "Short breaks", "A short break now and then.");
        yield return One(CableBreaks.Real, "Like real TV", "A half hour show takes half an hour, and programs begin on time.");
    }

    /// <summary>What is in focus in the guide, for those who follow the host of a party.</summary>
    internal Browsing Looks()
    {
        if (_message is not null || _choice is not null || _grid.Channel is not { } channel || _grid.Now is not { } on) return new(AppId) { Name = Card.Name };
        return new(AppId) { Name = Card.Name, Title = on.Item.DisplayTitle, Detail = $"{channel.Number}  {channel.Name}" };
    }

    /// <summary>In the menu of VibeCast.</summary>
    public IEnumerable<MenuItem> Items()
    {
        if (_message is not null || _choice is not null || _grid.Channel is not { } channel || _grid.Now is not { } on) yield break;
        foreach (var line in Lines(channel, on)) yield return line;
    }

    public override bool OnNav(Nav key)
    {
        Tv.Stirs();
        if (_message is not null) return _message.OnNav(key);
        if (_choice is not null)
        {
            if (_choice.OnNav(key)) return true;
            if (key != Nav.Back || _window.Settings.CableProvider is null) return false;
            _choice.Leave(false);
            return true;
        }
        switch (key)
        {
            case Nav.Up: _grid.Row(-1); return true;
            case Nav.Down: _grid.Row(1); return true;
            case Nav.PageUp: _grid.Row(-CableGrid.Rows, true); return true;
            case Nav.PageDown: _grid.Row(CableGrid.Rows, true); return true;
            case Nav.Left or Nav.Rewind: _grid.Along(-1); return true;
            case Nav.Right or Nav.Forward: _grid.Along(1); return true;
            case Nav.Select when _digits.Text.Length > 0 && _typed.Visibility == Visibility.Visible: ToNumber(); return true;
            case Nav.Select or Nav.Play or Nav.PlayPause: Choose(); return true;
            case Nav.Menu: More(); return true;
            case Nav.Back when _typed.Visibility == Visibility.Visible: Type(""); return true;
            case Nav.Back when _grid.ToNow(): return true;
        }
        return false;
    }

    void IWheeled.Wheel(Nav way)
    {
        if (_message is not null) return;
        if (_choice is not null && way is Nav.Up or Nav.Down) way = way == Nav.Up ? Nav.Left : Nav.Right; // The providers are beside each other.
        if (_choice is null && way is (Nav.Up or Nav.Down)) { Tv.Stirs(); _grid.Row(way == Nav.Up ? -1 : 1, true); return; } // It ends at the first and the last channel.
        OnNav(way);
    }

    public override bool OnText(string text)
    {
        if (_message is not null || _choice is not null || text.Length != 1 || !char.IsAsciiDigit(text[0])) return false;
        Type(_digits.Text.Length >= 3 ? text : _digits.Text + text);
        if (_digits.Text.Length == 3) ToNumber();
        return true;
    }

    private void Type(string digits)
    {
        _digits.Text = digits;
        _typed.Visibility = digits.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (digits.Length > 0) _window.Preview.Stop(); // It would lie over the number.
        _number.Stop();
        if (digits.Length > 0) _number.Start();
    }

    private void ToNumber()
    {
        if (int.TryParse(_digits.Text, out var number)) _grid.To(number);
        Type("");
        Follow();
    }

    internal string Describe() => $"guide {(_message is not null ? "message" : "")}{_choice?.Describe()} {_channel.Text} | {_title.Text} | {_meta.Text} | {_times.Text} | {_grid.Describe()}";
}

/// <summary>
/// The table of the guide: a line for each channel, and half an hour for each step to the right. It is drawn as one picture, so that dozens of programmes
/// cost no layout, and moving to the next line only shifts it.
/// </summary>
internal sealed class CableGrid : FrameworkElement
{
    public const int Rows = 7;
    private const double Names = 336, Head = 48, High = 72, Gap = 5, Minutes = 120;
    /// <summary>A screen that is not as wide as 16:9 has less room.</summary>
    private double Wide => ActualWidth;
    private double PerMinute => Math.Max(1, Wide - Names) / Minutes;
    private static readonly Typeface Plain = new(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Bold = new(Ui.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Brush Over = Fill(0x24FFFFFF), Ink = Fill(0xCC14110A);
    private Brush _films = Fill(0xFF1C2838), _series = Fill(0xFF1D2C2C);
    /// <summary>What stands out in the guide of this provider.</summary>
    public Brush Accent { get; private set; } = Ui.Accent;

    public void Skin(CableProvider p) => (_films, _series, Accent) = (Fill(0xFF000000 | p.Colors.Films), Fill(0xFF000000 | p.Colors.Series), Fill(0xFF000000 | p.Colors.Accent));

    private static Brush Fill(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    private readonly DrawingVisual _head = new(), _lines = new();
    private readonly ContainerVisual _clip = new();
    private readonly TranslateTransform _shift = new();
    private readonly Dictionary<(string Channel, int Day), IReadOnlyList<Airing>> _days = [];
    private readonly HashSet<(string Channel, int Day)> _asked = [];
    private IReadOnlyList<CableChannel> _channels = [];
    private int _row, _top;
    private DateTime _at = DateTime.UtcNow, _from = Half(DateTime.UtcNow);
    private bool _drawing;

    public CableGuide? Guide { get; set; }
    /// <summary>Another programme is in focus, or it became known what that is.</summary>
    public event Action? Focused;
    /// <summary>The programme in focus was clicked.</summary>
    public event Action? Pressed;

    public CableGrid()
    {
        Height = Head + Rows * High;
        SizeChanged += (_, _) => { _clip.Clip = new RectangleGeometry(new Rect(0, Head, Wide, Rows * High)); Draw(); };
        _lines.Transform = _shift;
        _clip.Children.Add(_lines);
        AddVisualChild(_clip);
        AddVisualChild(_head);
    }

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? _clip : _head;
    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // For the mouse.

    private static DateTime Half(DateTime utc) => new(utc.Ticks - utc.Ticks % TimeSpan.FromMinutes(30).Ticks, DateTimeKind.Utc);

    public CableChannel? Channel => _row < _channels.Count ? _channels[_row] : null;
    /// <summary>The programme in focus.</summary>
    public Airing? Now => Channel is { } c ? On(c, _at) : null;

    public void Take(IReadOnlyList<CableChannel> channels, string? id)
    {
        if (!ReferenceEquals(channels, _channels)) { _days.Clear(); _asked.Clear(); }
        _channels = channels;
        var at = channels.ToList().FindIndex(c => c.Id == id);
        _row = at >= 0 ? at : Math.Min(_row, channels.Count - 1);
        (_at, _from) = (DateTime.UtcNow, Half(DateTime.UtcNow));
        _top = Math.Clamp(_row - Rows / 2, 0, Math.Max(0, channels.Count - Rows));
        Draw();
        Focused?.Invoke();
    }

    /// <summary>Time went on. What is over leaves at the left.</summary>
    public void Pass()
    {
        var now = DateTime.UtcNow;
        var half = Half(now);
        if (_from < half) _from = half;
        var before = Now;
        if (before is not null && before.Next <= now || _at < now && before is null) _at = now;
        Draw();
        if (Now != before) Focused?.Invoke();
    }

    // ---- Moving ----

    public void Row(int by, bool page = false)
    {
        if (_channels.Count == 0) return;
        var to = _row + by;
        // From one end it goes on at the other, but a page stops there first.
        if (page) to = Math.Clamp(to, 0, _channels.Count - 1);
        Go((to % _channels.Count + _channels.Count) % _channels.Count);
    }

    private void Go(int row)
    {
        if (row == _row) return;
        var top = _top;
        _row = row;
        _top = Math.Clamp(_top, Math.Max(0, Math.Min(row - Rows + 2, _channels.Count - Rows)), Math.Max(0, Math.Min(row - 1, _channels.Count - Rows)));
        if (_at < DateTime.UtcNow) _at = DateTime.UtcNow;
        Sounds.Play(Cue.Move);
        Draw();
        if (top != _top && Math.Abs(top - _top) == 1) Ui.Animate(_shift, TranslateTransform.YProperty, 0, 170, (_top - top) * High);
        else _shift.BeginAnimation(TranslateTransform.YProperty, null);
        Focused?.Invoke();
    }

    public void To(int number)
    {
        var i = _channels.ToList().FindIndex(c => c.Number >= number); // Or the next one there is.
        Go(i < 0 ? _channels.Count - 1 : i);
    }

    public void Along(int by)
    {
        if (Channel is not { } channel || Now is not { } on) return;
        var now = DateTime.UtcNow;
        var to = by > 0 ? on.Next : on.Start > now ? on.Start.AddSeconds(-1) : on.Start;
        // Two days are known: this one and the next.
        if (by < 0 && on.Start <= now || On(channel, to) is not { } next || to > now.AddHours(24)) return;
        _at = next.Start > now ? next.Start : now;
        var from = Half(_at);
        if (_at >= _from.AddMinutes(Minutes - 30)) _from = from.AddMinutes(-30);
        else if (_at < _from) _from = from;
        if (_from < Half(now)) _from = Half(now);
        Sounds.Play(Cue.Move);
        Draw();
        Focused?.Invoke();
    }

    /// <summary>Back to what is on now. False when it is there already.</summary>
    public bool ToNow()
    {
        var now = DateTime.UtcNow;
        if (Now is null || Now.Start <= now) return false;
        (_at, _from) = (now, Half(now));
        Draw();
        Focused?.Invoke();
        return true;
    }

    // ---- What is on ----

    private IReadOnlyList<Airing>? Day(CableChannel channel, int day)
    {
        if (_days.TryGetValue((channel.Id, day), out var there)) return there;
        if (Guide is { } guide && _asked.Add((channel.Id, day))) Ask(guide, channel, day);
        return null;
    }

    private async void Ask(CableGuide guide, CableChannel channel, int day)
    {
        try
        {
            var list = await guide.Day(channel, day);
            if (guide != Guide || !_asked.Contains((channel.Id, day))) return;
            _days[(channel.Id, day)] = list;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { await Task.Delay(5000); _asked.Remove((channel.Id, day)); return; }
        Draw();
        if (channel == Channel) Focused?.Invoke();
    }

    private Airing? On(CableChannel channel, DateTime utc) => Day(channel, Cable.DayOf(channel, utc))?.FirstOrDefault(a => a.IsOn(utc));

    private IEnumerable<Airing> Seen(CableChannel channel)
    {
        var to = _from.AddMinutes(Minutes);
        var known = DateTime.MinValue;
        for (var day = Cable.DayOf(channel, _from); day <= Cable.DayOf(channel, to); day++)
            foreach (var a in Day(channel, day) ?? [])
                if (a.Next > _from && a.Start < to && a.Start >= known) { known = a.Next; yield return a; } // One can be in two days.
    }

    // ---- Drawing ----

    /// <summary>Soon, and once for all changes until then.</summary>
    private void Draw()
    {
        if (_drawing) return;
        _drawing = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, () => { _drawing = false; DrawHead(); DrawLines(); });
    }

    private double X(DateTime t) => Names + (t - _from).TotalMinutes * PerMinute;

    private void DrawHead()
    {
        using var dc = _head.RenderOpen();
        for (var i = 0; i < Minutes / 30; i++)
        {
            var x = Names + i * 30 * PerMinute;
            dc.DrawText(Text(CableBanner.Clock(_from.AddMinutes(i * 30)), 20, Ui.Dim, 200), new Point(x + 14, 10));
        }
        var now = X(DateTime.UtcNow);
        if (now < Names || now > Wide) return;
        dc.DrawRoundedRectangle(Accent, null, new Rect(now - 1.5, Head - 9, 3, 9), 1.5, 1.5);
    }

    private void DrawLines()
    {
        using var dc = _lines.RenderOpen();
        var now = DateTime.UtcNow;
        for (var i = Math.Max(0, _top - 1); i <= Math.Min(_channels.Count - 1, _top + Rows); i++)
        {
            var (c, y, mine) = (_channels[i], Head + (i - _top) * High, i == _row);
            dc.DrawRoundedRectangle(mine ? Ui.PanelHigh : Ui.Panel, null, new Rect(0, y, Names - Gap, High - Gap), 8, 8);
            var number = Text($"{c.Number}", 25, mine ? Accent : Ui.Text, 60, true);
            dc.DrawText(number, new Point(18, y + (High - Gap - number.Height) / 2 - 1));
            var name = Text(c.Name, 19, mine ? Ui.Text : Showcase.Soft, Names - Gap - 134, lines: 2);
            CableIcons.Draw(dc, CableIcons.Of(c), new Point(76, y + (High - Gap - 30) / 2), 30, mine ? Accent : Ui.Dim);
            if (c.Color is { } own) dc.DrawRoundedRectangle(Fill(0xFF000000 | own), null, new Rect(0, y + 12, 5, High - Gap - 24), 2.5, 2.5);
            dc.DrawText(name, new Point(122, y + (High - Gap - name.Height) / 2 - 1));
            foreach (var a in Seen(c))
            {
                var (l, r) = (Math.Max(Names, X(a.Start)), Math.Min(Wide, X(a.Next)));
                if (r - l < Gap + 3) continue;
                var here = mine && a.IsOn(_at);
                var box = new Rect(l, y, r - l - Gap, High - Gap);
                dc.DrawRoundedRectangle(here ? Accent : a.Item.Type != "episode" ? _films : _series, null, box, 8, 8);
                if (!here && a.Start <= now && X(now) is var done && done > l + 8) dc.DrawRoundedRectangle(Over, null, new Rect(l, y, Math.Min(done, box.Right) - l, box.Height), 8, 8);
                if (X(now) is var at && at >= box.Left && at < box.Right) dc.DrawRectangle(here ? Ink : Accent, null, new Rect(at - 1.5, y, 3, box.Height)); // Under the words.
                if (box.Width < 46) continue;
                var early = a.Start < _from ? "‹ " : "";
                var title = Text(early + a.Item.DisplayTitle, 20, here ? Ui.OnAccent : Ui.Text, box.Width - 26, true);
                var sub = Text(a.Item.Type == "episode" ? a.Item.Title : $"{a.Item.Year}", 16, here ? Ink : Ui.Dim, box.Width - (box.Width < 110 ? 26 : 50));
                dc.DrawText(title, new Point(l + 14, y + 9));
                if (box.Width >= 110) CableIcons.Draw(dc, a.Item.Type == "episode" ? CableIcons.Tv : CableIcons.Film, new Point(l + 14, y + 40), 17, here ? Ink : Ui.Dim);
                dc.DrawText(sub, new Point(l + (box.Width < 110 ? 14 : 38), y + 37));
            }
        }
    }

    private FormattedText Text(string text, double size, Brush color, double width, bool bold = false, int lines = 1) =>
        new(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Bold : Plain, size, color, 1.5) { MaxTextWidth = Math.Max(1, width), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis };

    // ---- The mouse ----

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var at = e.GetPosition(this);
        var row = _top + (int)Math.Floor((at.Y - Head) / High);
        if (at.Y < Head || row >= _channels.Count) return;
        e.Handled = true;
        var now = DateTime.UtcNow;
        var time = at.X < Names ? now : _from.AddMinutes((at.X - Names) / PerMinute);
        if (On(_channels[row], time) is not { } on) return;
        if (on.Next <= now) (on, time) = (On(_channels[row], now) ?? on, now);
        (_row, _at) = (row, on.Start > now ? on.Start : now);
        Draw();
        Focused?.Invoke();
        Pressed?.Invoke();
    }

    internal string Describe() => $"channels={_channels.Count} row={_row} top={_top} from={CableBanner.Clock(_from)} known={_days.Count}";
}
