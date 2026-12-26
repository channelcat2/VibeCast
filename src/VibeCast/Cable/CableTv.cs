using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Watching a channel of cable TV: tuning in where it is by now, going from channel to channel, and what comes after a programme. The player plays the
/// film itself from Plex, in full quality, and Plex keeps no place in it. In a party only the host does this, and the others get what is on.
/// </summary>
internal sealed class CableTv
{
    /// <summary>What it is called in messages of a party, and the id of its app.</summary>
    public const string AppId = "cable";
    /// <summary>How long nothing is opened after a press, so that one can run through the channels.</summary>
    private const int SettleMs = 350, NumberMs = 1500;
    /// <summary>Nobody is brought into something that is over in this time.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(8);

    private readonly MainWindow _window;
    private readonly CableBanner _banner;
    private readonly CableVeil _veil;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) }, _settle = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(SettleMs) }, _number = new() { Interval = TimeSpan.FromMilliseconds(NumberMs) };
    private CableGuide? _guide;
    private PlexServer? _of;
    private IReadOnlyList<CableChannel> _channels = [];
    private CableChannel? _last;
    private Task _blank = Task.CompletedTask;
    private string _digits = "", _party = "";
    private string? _wrong;
    private long _hideAt;
    private int _turn, _ahead;

    public CableTv(MainWindow window)
    {
        _window = window;
        (_banner, _veil) = (new(window), new(window));
        _tick.Tick += (_, _) => Tick();
        _settle.Tick += (_, _) => { _settle.Stop(); _ = Go(++_turn); };
        _number.Tick += (_, _) => ToNumber();
        _besideTick.Tick += (_, _) => Beside();
        _watch.Tick += (_, _) => Watch();
        _breaks = new(window, () => _veil.Window);
        _breaks.Playing += Plays;
        _breaks.Failed += (spot, said) =>
        {
            _ads.Bad(spot.Video, said);
            _next = null;
            if (said && _break is { } b && Player.Air is not null && !_again) { _again = true; Commercials(b); } // One more, and then the card stays.
        };
        window.Playback.PictureReady += () => { if (window.Playback.OnAir) _veil.Vanish(260); };
    }

    private Playback Player => _window.Playback;
    private Together Party => _window.Together;

    /// <summary>The channels and what is on, for the Plex server in use.</summary>
    public CableGuide Guide
    {
        get
        {
            var s = _window.Settings;
            if (_guide is null || _of != _window.Server || _guide.Provider != CableProvider.Of(s.CableProvider) || _guide.Breaks != s.CableBreaks)
                (_guide, _of, _channels) = (new(_window.Server, s.CableProvider, s.CableBreaks), _window.Server, []);
            return _guide;
        }
    }

    /// <summary>The channel that is on, or was on last.</summary>
    public CableChannel? Channel { get; private set; }
    /// <summary>What it has on, or is about to.</summary>
    public Airing? On { get; private set; }

    public async Task<IReadOnlyList<CableChannel>> Channels()
    {
        _channels = await Guide.Channels(DateTime.UtcNow);
        var id = Channel?.Id ?? _window.Settings.CableChannel;
        Channel = _channels.FirstOrDefault(c => c.Id == id); // Each day has a list of its own.
        return _channels;
    }

    // ---- Tuning in ----

    /// <summary>Goes to a channel, from the guide or from another one.</summary>
    public void Tune(CableChannel channel)
    {
        if (Party.InOne && !Party.IsHost) { Party.RefusedChannel(); return; }
        Take(channel);
        _settle.Stop();
        _ = Go(++_turn);
    }

    private void Take(CableChannel channel)
    {
        EndBreak(false);
        (_next, _readied) = (null, default);
        _breaks.Stop();
        if (Channel is { } was && was.Id != channel.Id) _last = was;
        (Channel, On, _wrong, _ahead) = (channel, null, null, 0);
        if (_window.Settings.CableChannel == channel.Id) return;
        _window.Settings.CableChannel = channel.Id;
        _window.SaveSoon();
    }

    /// <summary>Opens what the channel in use has on.</summary>
    /// <param name="over">This one is over, even if the clock says otherwise.</param>
    private async Task Go(int turn, Airing? over = null)
    {
        Airing? on;
        try
        {
            await _blank;
            if (turn != _turn) return;
            await Channels();
            if (turn != _turn || Channel is not { } channel) return;
            on = await Soon(channel, over);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { if (turn == _turn) Failed("Can't reach the server."); return; }
        if (turn != _turn) return;
        EndBreak(false);
        if (on is null) { Failed("Nothing is on this channel."); return; }
        (On, _wrong) = (on, null);
        if (Player.Active) { Say(); await Player.GoOnWith(on.Item, air: on); }
        else _window.PlayNow(on.Item, on);
    }

    /// <summary>What is on now, or what comes next when that is almost over.</summary>
    private async Task<Airing?> Soon(CableChannel channel, Airing? over)
    {
        var now = DateTime.UtcNow;
        if (await Guide.On(channel, now) is not { } on) return null;
        return now >= on.End - Late || over is not null && over.Start == on.Start ? await After(channel, on) : on;
    }

    private async Task<Airing?> After(CableChannel channel, Airing one) => (await Guide.Between(channel, one.Next, one.Next.AddSeconds(1))).FirstOrDefault();

    /// <summary>One channel up or down. The banner says at once what is there, and the picture follows when the presses end.</summary>
    public void Step(int by)
    {
        if (_channels.Count == 0) return;
        var i = _channels.ToList().FindIndex(c => c.Id == Channel?.Id);
        Flip(_channels[((i + by) % _channels.Count + _channels.Count) % _channels.Count]);
    }

    private void Flip(CableChannel channel)
    {
        if (channel.Id == Channel?.Id && _wrong is null) { ShowBanner(); return; }
        if (!_settle.IsEnabled) _blank = Player.Blank();
        _turn++;
        Take(channel);
        _settle.Stop();
        _settle.Start();
        Cover();
        Look(channel);
    }

    /// <summary>What is on a channel that was just chosen, as soon as that is known. It mostly is.</summary>
    private async void Look(CableChannel channel)
    {
        try
        {
            var on = await Soon(channel, null);
            if (channel != Channel) return;
            On ??= on;
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { return; }
        Say();
    }

    /// <summary>The channel before this one.</summary>
    public void Last() { if (_last is { } last) Flip(_channels.FirstOrDefault(c => c.Id == last.Id) ?? last); }
    public bool HasLast => _last is not null;

    /// <summary>What is on, from its beginning, as any other film. It is no longer the channel, and Plex keeps the place again.</summary>
    public void FromStart()
    {
        if (Player.Item is not { } item || Player.Air is null) return;
        _turn++;
        Leave();
        Party.Picked(Party.Of(item), 0);
        _ = Player.GoOnWith(item, true);
    }

    /// <summary>How far behind the channel this is, after a pause.</summary>
    public TimeSpan Behind => Player is { Air: { } air, Started: true, Waits: false } && DateTime.UtcNow - air.When(Player.Time.At) is { Ticks: > 0 } late ? late : default;
    public void ToLive() { if (Player.Air is not null) _ = Go(++_turn); }

    // ---- What the player says ----

    /// <summary>It is about to play, now or after a break. The party hears of it, first that it is from a channel.</summary>
    public void Begins(PlexItem item, Airing air, bool aside = false)
    {
        _party = PartyPlaces.PlexKey(item, _window.PlexId) ?? "";
        if (!aside)
        {
            EndBreak(false);
            var at = air.At(DateTime.UtcNow);
            _over.Clear();
            _over.UnionWith(air.Breaks.Where(b => b.At <= at + 500).Select(b => b.At));
        }
        Party.SeeNow();
        Party.Picked(Party.Of(item), air.At(DateTime.UtcNow), aside);
    }

    /// <summary>The programme is over.</summary>
    public void Ended()
    {
        Cover();
        _ = Go(++_turn, On);
    }

    /// <summary>Nothing plays for a while: a break, here or on the channel of the host.</summary>
    public void Rests() => Cover();

    /// <summary>This can't be played here. The channel stays, and goes on with what comes next.</summary>
    public void Failed(string why)
    {
        if (!Player.Active) { Leave(); _window.SayWrong(why); return; }
        _wrong = why;
        Cover();
    }

    /// <summary>What the party is told: which channel this is, and which film belongs to it. Null while no channel is on.</summary>
    public Browsing? Said => Player.Air is null && _beside is null || Channel is not { } channel ? null : new(AppId)
    {
        Name = CableScreen.Card.Name, Place = $"{channel.Number}", Item = _party.Length > 0 ? _party : null, Title = channel.Name, Break = _said, Detail = On is { } on ? (Player.Waits ? "Up next: " : "") + Named(on.Item) : null,
    };

    /// <summary>The host of the party has what is on here from a channel.</summary>
    public bool FromHost
    {
        get
        {
            if (Player.Item is not { } item || PartyPlaces.PlexKey(item, _window.PlexId) is not { } key) return false;
            if (Party.HostSees is { App: AppId, Item: { } on } && on == key) _hosts = key; // It stays so when the host has gone on already.
            return _hosts == key;
        }
    }
    private string? _hosts;

    /// <summary>The player begins with something else. Without a channel the banner goes.</summary>
    public void Opens(Airing? air)
    {
        _hosts = null;
        if (air is null) Leave();
        EndBeside();
        _watch.Start();
    }

    // ---- Commercials ----

    /// <summary>A break of the channel, inside a programme or between two.</summary>
    private sealed record Rest(DateTime Until, bool Inside, long At);

    private readonly CableBreakWindow _breaks;
    /// <summary>The commercials of the next break, loaded ahead, and which break that is.</summary>
    private CableSpot? _next;
    private (DateTime Start, long At) _readied;
    /// <summary>This break had one that did not play.</summary>
    private bool _again;
    private static Func<VideoWish, Task<List<WebPlace>>>? Search()
    {
#if DEBUG
        if (Dev.Size is not null) return _ => Task.FromResult<List<WebPlace>>([]);
#endif
        return null;
    }

    // Scripted checks never ask YouTube. They bring notes of their own.
    private readonly CableAds _ads = new(Search(), System.IO.Path.Combine(Settings.Folder, "cable-ads.json"));
    private readonly DispatcherTimer _watch = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly HashSet<long> _over = []; // The breaks of the programme that have been.
    private Rest? _break;
    private string? _said, _heard;
    private bool _still;
    private const int VeilMs = 240;

    /// <summary>The film stands still, or has not begun, because of commercials here or on the channel of the host.</summary>
    public bool Resting => _break is not null || _heard is not null;

    /// <summary>The programme as it is on, with its breaks where its chapters end.</summary>
    public Airing Fitted(PlexItem full, Airing air)
    {
        var fitted = air.Fitted([.. full.Chapter?.Select(c => c.StartTimeOffset) ?? []]);
        if (On?.Start == air.Start) On = fitted;
        return fitted;
    }

    private void Watch()
    {
        if (!Player.Active) { _watch.Stop(); return; }
        if (Player.Air is not { } air) { Hear(); return; }
        var now = DateTime.UtcNow;
        if (_break is { } on)
        {
            var left = on.Until - now;
            if (left < TimeSpan.FromMilliseconds(1300) && !_veil.Open) Cover(false); // The channel says that it goes on.
            if (left.Ticks <= 0 && on.Inside) EndBreak(true);
            return;
        }
        if (_guide is not { Breaks: not CableBreaks.Off } || _settle.IsEnabled) return;
        if (Player.Waits)
        {
            if (air.Resumes(now) is var until && until - now > TimeSpan.FromSeconds(3)) Begin(new(until, false, 0));
            return;
        }
        if (!Player.Started || Player.Paused) return;
        var at = Player.Time.At;
        LookAhead(air, at, now);
        if (air.Breaks.FirstOrDefault(b => !_over.Contains(b.At) && at >= b.At) is not { Length: > 0 } next) return;
        _over.Add(next.At);
        if (at > next.At + 5000) return; // Passed over, as after a jump.
        // Whoever is behind gets a whole one. The others go on with the channel.
        var over = Behind.TotalSeconds < 20 ? air.When(next.At) : now.AddMilliseconds(next.Length);
        if (over - now > TimeSpan.FromSeconds(3)) Begin(new(over, true, next.At));
    }

    /// <summary>Looks for the commercials of the next break shortly before it, inside the programme or after it.</summary>
    private async void LookAhead(Airing air, long at, DateTime now)
    {
        var next = air.Breaks.FirstOrDefault(b => !_over.Contains(b.At) && b.At > at);
        var (from, length) = next is { Length: > 0 } ? (next.At, next.Length) : (air.Item.Duration, (long)(air.Next - air.End).TotalMilliseconds);
        if (from - at is <= 0 or > 20_000 || length < 15_000 || _readied == (air.Start, from) || Channel is not { } channel) return;
        _readied = (air.Start, from);
        _next = null;
        var begins = now.AddMilliseconds(from - at);
        var spot = await _ads.Pick(CableAds.WishOf(channel, air.Item, DateTime.Now), begins, begins.AddMilliseconds(length));
        if (spot is null || _break is not null || Channel != channel || _readied != (air.Start, from)) return;
        _next = spot;
        _breaks.Prepare(spot);
    }

    private async void Begin(Rest rest)
    {
        (_break, _again) = (rest, false);
        Cover(false);
        if (rest.Inside)
        {
            await Task.Delay(VeilMs);
            if (_break != rest) return;
            Player.Interrupt(true);
            Party.SeeNow();
        }
        Commercials(rest);
    }

    /// <summary>Finds a piece for what is left of the break and plays it. Until then, and when there is none, the channel shows its card.</summary>
    private async void Commercials(Rest rest)
    {
        if (Channel is not { } channel || rest.Until - DateTime.UtcNow < TimeSpan.FromSeconds(12)) return;
        var (spot, now) = (_next, DateTimeOffset.UtcNow);
        _next = null;
        if (spot is not null) spot = spot with { Start = now.ToUnixTimeMilliseconds(), End = new DateTimeOffset(rest.Until).ToUnixTimeMilliseconds() };
        else spot = await _ads.Pick(CableAds.WishOf(channel, On?.Item, DateTime.Now), DateTime.UtcNow, rest.Until);
        if (_break != rest) return;
        if (spot is null) { InputLog.Note($"No commercials for {channel.Name}"); return; }
        _breaks.Play(spot, true);
    }

    /// <summary>There they are, so the card goes.</summary>
    private void Plays(CableSpot spot)
    {
        _ads.Good();
        if (!Resting) { _breaks.Stop(); return; }
        if (_break is not null)
        {
            _said = (spot with { Start = Party.ClockOf(DateTimeOffset.FromUnixTimeMilliseconds(spot.Start).UtcDateTime), End = Party.ClockOf(DateTimeOffset.FromUnixTimeMilliseconds(spot.End).UtcDateTime) }).ToString();
            Party.SeeNow();
        }
        _banner.Hide(200);
        _veil.Vanish(VeilMs);
    }

    /// <summary>The break is over, or somebody went elsewhere.</summary>
    /// <param name="on">The programme goes on.</param>
    private void EndBreak(bool on)
    {
        if (_break is not { } rest) return;
        (_break, _said) = (null, null);
        _breaks.Stop();
        if (on && rest.Inside)
        {
            Player.Interrupt(false);
            _veil.Vanish(VeilMs);
        }
        if (Player.Air is not null) Party.SeeNow();
    }

    /// <summary>The same for those who follow a host: they get the piece that the host has, at the same moment.</summary>
    private void Hear()
    {
        var now = Party.InOne && !Party.IsHost && FromHost && Party.HostSees is { App: AppId, Break: { } b } ? b : null;
        if (now is not null && CableSpot.Parse(now) is { } there && Party.HereAt(there.End) < DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1200) now = null;
        if (now == _heard) return;
        var before = _heard;
        _heard = now;
        if (now is not null && CableSpot.Parse(now) is { } spot)
        {
            Cover(false);
            _still = Player.Started;
            if (_still) Player.Interrupt(true);
            _breaks.Play(spot with { Start = Party.HereAt(spot.Start), End = Party.HereAt(spot.End) }, false);
            return;
        }
        if (before is null) return;
        _ = Back();
    }

    private async Task Back()
    {
        if (!_veil.Open) { Cover(false); await Task.Delay(VeilMs); }
        if (_heard is not null) return;
        _breaks.Stop();
        if (!_still) return; // The next programme takes the card away.
        // The film goes on when that of the host does, which the party tells the player.
        for (var i = 0; i < 40 && Player.Active && Player.Paused && _heard is null; i++) await Task.Delay(100);
        if (_heard is null && _still) { _still = false; Player.Interrupt(false); _veil.Vanish(VeilMs); }
    }

    // ---- The host is elsewhere ----

    // The party watches on while the host looks around with the channel in the corner. So the channel goes on from here, without the player.
    private Airing? _beside;
    private bool _due;
    private readonly DispatcherTimer _besideTick = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>What is on in the corner is followed by the next one of its channel, unless the party has a queue.</summary>
    public bool GoesOnBeside => _beside is not null && !Party.HasQueue;

    private void EndBeside() { _besideTick.Stop(); (_beside, _due) = (null, false); }

    /// <summary>The host comes back to the channel in the corner, which has gone on meanwhile.</summary>
    public Airing? Resumes(PlexItem item) => _beside is { } b && b.Item.RatingKey == item.RatingKey ? On = b : null;

    private async void Beside()
    {
        if (_beside is not { } on || Channel is not { } channel) { EndBeside(); return; }
        if (Player.Small && Player.Air is null || Player.Active || !Party.InOne || !Party.IsHost) { EndBeside(); return; }
        var now = DateTime.UtcNow;
        var theirs = Party.NowKey;
        if (theirs is not null ? theirs != _party : now < on.End - Late) { EndBeside(); return; } // They have something else, or it was ended.
        if (Party.HasQueue || now < on.End || _due) return;
        _due = true;
        Airing? next = null;
        try { next = await After(channel, on); }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        while (next is not null && _beside == on && next.Start > DateTime.UtcNow) await Task.Delay(250);
        if (_beside != on) return;
        _due = false;
        if (next is null) { EndBeside(); return; }
        next = next with { Breaks = [] }; // Nobody is there who could begin them.
        (_beside, On) = (next, next);
        Begins(next.Item, next, true);
    }

    private static string Named(PlexItem i) => i.Type == "episode" ? $"{i.DisplayTitle}, {i.Title}" : i.Title;

    // ---- Keys ----

    /// <returns>False for what is the same as in any film.</returns>
    public bool OnNav(Nav key)
    {
        if (Player.Air is null)
        {
            switch (key)
            {
                case Nav.Up or Nav.Down or Nav.PageUp or Nav.PageDown or Nav.Next or Nav.Previous: Party.RefusedChannel(); return true;
                case Nav.Left or Nav.Right or Nav.Rewind or Nav.Forward: ShowBanner(); return true;
                case Nav.Select: Info(); return true;
            }
            return false;
        }
        switch (key)
        {
            case Nav.Up or Nav.PageUp or Nav.Next: Step(1); return true;
            case Nav.Down or Nav.PageDown: Step(-1); return true;
            case Nav.Previous: if (HasLast) Last(); else Step(-1); return true;
            case Nav.Left or Nav.Right: Peek(key == Nav.Left ? -1 : 1); return true;
            case Nav.Rewind: ShowBanner(); return true;
            case Nav.Forward when _break is { Inside: true } && Behind.TotalSeconds > 15: EndBreak(true); return true; // As with a recorder.
            case Nav.Forward: if (Behind.TotalSeconds > 15) ToLive(); else ShowBanner(); return true;
            case Nav.Select: if (_digits.Length > 0) ToNumber(); else Info(); return true;
            case Nav.Back when _digits.Length > 0: Type(""); return true;
            case Nav.Back when _ahead > 0: _ahead = 0; ShowBanner(); return true;
        }
        return false;
    }

    /// <summary>First the banner, and with a second press all about the film.</summary>
    private void Info()
    {
        if (_banner.Open && Player.Started && _ahead == 0) Player.OpenAbout(); else ShowBanner();
    }

    /// <summary>The numbers of a remote or a keyboard.</summary>
    public bool OnText(string text)
    {
        if (Player.Air is null || text.Length != 1 || !char.IsAsciiDigit(text[0])) return false;
        Type(_digits.Length >= 3 ? text : _digits + text);
        if (_digits.Length == 3) ToNumber();
        return true;
    }

    private void Type(string digits)
    {
        _digits = digits;
        _number.Stop();
        if (digits.Length > 0) _number.Start();
        _banner.Number(digits);
    }

    private void ToNumber()
    {
        _number.Stop();
        if (!int.TryParse(_digits, out var number)) return;
        _digits = "";
        if (_channels.FirstOrDefault(c => c.Number == number) is { } there) { _banner.Number(""); Flip(there); }
        else _banner.Number($"No channel {number}", 1600);
    }

    // ---- What is shown ----

    /// <summary>What comes later on this channel, in the banner.</summary>
    private void Peek(int by)
    {
        _ahead = _banner.Open ? Math.Clamp(_ahead + by, 0, 8) : 0;
        ShowBanner();
    }

    public void ShowBanner()
    {
        _hideAt = Environment.TickCount64 + (_ahead > 0 ? 9000 : 5000);
        if (Player.TracksOpen || !Player.Active) return;
        _banner.Show(Player.Pictured || _veil.Open || _banner.Open ? 0 : Zoom.GrowMs); // Not over the picture while it grows.
        Say();
    }

    public void HideBanner() { _banner.Hide(200); _ahead = 0; if (_digits.Length > 0) Type(""); }

    /// <summary>The player makes way for the pages.</summary>
    /// <param name="corner">The party watches on, and here it goes into the corner.</param>
    public void Leave(Airing? corner = null)
    {
        _turn++;
        var inside = _break is { Inside: true };
        EndBreak(false);
        (_heard, _still) = (null, false);
        _breaks.Close();
        _watch.Stop();
        if (corner is not null && Party.InOne && Party.IsHost)
        {
            // Without anybody here to begin a break, the programme goes on to its end from where it is.
            if (inside) Player.GoOnSmall();
            _beside = corner with { Start = DateTime.UtcNow.AddMilliseconds(-Player.Time.At), Breaks = [] };
            _besideTick.Start();
        }
        _settle.Stop();
        _tick.Stop();
        Type("");
        _banner.Hide(0);
        _veil.Hide();
    }

    public void Reposition() { _banner.Reposition(); _veil.Reposition(); _breaks.Reposition(); }

    /// <summary>Covers the picture with what comes next.</summary>
    private void Cover(bool banner = true)
    {
        _veil.Show();
        if (banner) ShowBanner(); else { HideBanner(); Say(); }
    }

    private void Tick()
    {
        if (!Player.Active) { Leave(); return; }
        // What can't be played is passed over when its time is up.
        if (_wrong is not null && On is { } on && DateTime.UtcNow >= on.Next && !_settle.IsEnabled) { _wrong = null; _ = Go(++_turn); }
        if (_banner.Open && !_veil.Open && !Player.Paused && Environment.TickCount64 > _hideAt) { HideBanner(); _window.HidePointer(); }
        if (_banner.Open || _veil.Open) Say();
        else _tick.Stop();
    }

    /// <summary>Puts into the banner and over the picture what is known now.</summary>
    private async void Say()
    {
        _tick.Start();
        var (turn, ahead) = (_turn, _ahead);
        if (Player.Air is null && !_settle.IsEnabled && Party.HostSees is { App: AppId } host)
        {
            // Of the channel of the host only this is known.
            var over = Player.Over;
            _banner.Say(new(host.Place ?? "", host.Title ?? "", Player.Item, null, null, null, over ? host.Detail ?? "" : "", Player.Paused));
            _veil.Say(host.Place ?? "", host.Title ?? "", Resting || _still ? Player.Item : null, over ? host.Detail ?? "The next program starts soon" : Resting || _still ? "We'll be right back" : "", "", _window, null);
            return;
        }
        if (Channel is not { } channel) return;
        var on = On;
        Airing? next = null;
        try
        {
            for (var i = 0; on is not null && i < ahead; i++) on = await After(channel, on);
            if (on is not null) next = await After(channel, on);
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { }
        if (turn != _turn || ahead != _ahead || channel != Channel) return;
        var now = DateTime.UtcNow;
        var starts = on is not null && on.Start > now ? $"Starts in {Ui.Time((long)(on.Start - now).TotalMilliseconds + 999)}" : "";
        var rest = _break;
        var state = _wrong ?? (rest is not null && ahead == 0 ? $"Commercials   ·   {Ui.Time((long)Math.Max(0, (rest.Until - now).TotalMilliseconds) + 999)}" : ahead > 0 || starts.Length > 0 ? starts : Player.Paused ? "Paused" : Behind.TotalSeconds > 15 ? $"{Ui.Duration((long)Behind.TotalMilliseconds)} behind live" : "");
        _banner.Say(new($"{channel.Number}", channel.Name, on?.Item, on, next, ahead > 0 ? "Later on this channel" : null, state, Player.Paused) { Icon = CableIcons.Of(channel) });
        var back = rest is null ? starts : (rest.Until - now).TotalSeconds < 3 ? rest.Inside ? "And now, back to the program" : "Coming up now" : rest.Inside ? "We'll be right back" : starts.Length > 0 ? starts : "In a moment";
        if (ahead == 0) _veil.Say($"{channel.Number}", channel.Name, on?.Item, _wrong ?? back, _wrong is null ? "" : "The next program starts at " + on?.Next.ToLocalTime().ToString("t"), _window, channel.Color);
    }

    internal IEnumerable<System.Windows.Window> Windows => [_veil.Window, .. _banner.Windows];

    internal Task<bool> Shoot(string file) => _breaks.Shoot(file);
    internal string Describe() => $"cable channel={Channel?.Number} {Channel?.Name} on={On?.Item.DisplayTitle} at={(On is { } on ? Ui.Time(on.At(DateTime.UtcNow)) : "")} air={Player.Air is not null} host={FromHost} waits={Player.Waits} behind={Behind.TotalSeconds:0} veil={_veil.Open} break={(_break is { } b ? $"{(b.Inside ? "inside" : "between")} {(b.Until - DateTime.UtcNow).TotalSeconds:0}s" : "")} breaks={string.Join(",", On?.Breaks.Select(x => $"{x.At / 1000}+{x.Length / 1000}") ?? [])} ad={_breaks.Now} said={_said} heard={_heard} wrong={_wrong} {_banner.Describe()}";
}
