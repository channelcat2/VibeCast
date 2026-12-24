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
        window.Playback.PictureReady += () => { if (window.Playback.OnAir) _veil.Vanish(260); };
    }

    private Playback Player => _window.Playback;
    private Together Party => _window.Together;

    /// <summary>The channels and what is on, for the Plex server in use.</summary>
    public CableGuide Guide
    {
        get
        {
            if (_guide is null || _of != _window.Server) (_guide, _of, _channels) = (new(_of = _window.Server), _window.Server, []);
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
    public TimeSpan Behind => Player is { Air: { } air, Started: true, Waits: false } ? TimeSpan.FromMilliseconds(Math.Max(0, (DateTime.UtcNow - air.Start).TotalMilliseconds - Player.Time.At)) : default;
    public void ToLive() { if (Player.Air is not null) _ = Go(++_turn); }

    // ---- What the player says ----

    /// <summary>It is about to play, now or after a break. The party hears of it, first that it is from a channel.</summary>
    public void Begins(PlexItem item, Airing air, bool aside = false)
    {
        _party = PartyPlaces.PlexKey(item, _window.PlexId) ?? "";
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
        Name = CableScreen.Card.Name, Place = $"{channel.Number}", Item = _party.Length > 0 ? _party : null, Title = channel.Name, Detail = On is { } on ? (Player.Waits ? "Up next: " : "") + Named(on.Item) : null,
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
        if (corner is not null && Party.InOne && Party.IsHost) { _beside = corner; _besideTick.Start(); }
        _settle.Stop();
        _tick.Stop();
        Type("");
        _banner.Hide(0);
        _veil.Hide();
    }

    public void Reposition() { _banner.Reposition(); _veil.Reposition(); }

    /// <summary>Covers the picture with what comes next.</summary>
    private void Cover()
    {
        _veil.Show();
        ShowBanner();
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
            _veil.Say(host.Place ?? "", host.Title ?? "", null, over ? host.Detail ?? "The next programme starts soon" : "", "", _window);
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
        var state = _wrong ?? (ahead > 0 || starts.Length > 0 ? starts : Player.Paused ? "Paused" : Behind.TotalSeconds > 15 ? $"{Ui.Duration((long)Behind.TotalMilliseconds)} behind live" : "");
        _banner.Say(new($"{channel.Number}", channel.Name, on?.Item, on, next, ahead > 0 ? "Later on this channel" : null, state, Player.Paused));
        if (ahead == 0) _veil.Say($"{channel.Number}", channel.Name, on?.Item, _wrong ?? starts, _wrong is null ? "" : "The next programme starts at " + on?.Next.ToLocalTime().ToString("t"), _window);
    }

    internal IEnumerable<System.Windows.Window> Windows => [_veil.Window, .. _banner.Windows];

    internal string Describe() => $"cable channel={Channel?.Number} {Channel?.Name} on={On?.Item.DisplayTitle} at={(On is { } on ? Ui.Time(on.At(DateTime.UtcNow)) : "")} air={Player.Air is not null} host={FromHost} waits={Player.Waits} behind={Behind.TotalSeconds:0} veil={_veil.Open} wrong={_wrong} {_banner.Describe()}";
}
