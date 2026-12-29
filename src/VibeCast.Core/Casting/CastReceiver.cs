using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace VibeCast.Core;

/// <summary>The video of YouTube that is on here. Its place and length are in seconds.</summary>
/// <param name="Busy">It loads, or an ad is on.</param>
public sealed record CastShown(string Id, bool Paused, bool Ended, bool Busy, double At, double Length);

/// <summary>What plays the videos. It is only ever asked for one thing at a time.</summary>
public interface ICastPlayer
{
    /// <summary>What YouTube shows here now, or null when it isn't in front or has no video on.</summary>
    /// <param name="more">Another one comes after it, so nothing else may go on when it ends.</param>
    Task<CastShown?> Shown(bool more);
    /// <summary>Opens a video. False when that isn't possible now, which the player has said to the people here.</summary>
    Task<bool> Play(string id, double at);
    Task Pause(bool paused);
    Task Seek(double at);
    /// <summary>Goes back to what was on before the first video.</summary>
    Task Stop();
    /// <summary>From 0 to 100.</summary>
    Task<(int Level, bool Muted)> Volume();
    Task SetVolume(int level, bool muted);
    void Joined(string phone, bool music);
}

/// <summary>
/// The screen that phones cast to: does what they ask, and tells them what is on. Everything happens one after the other, whoever asks for it.
/// It is connected to YouTube only from when a phone chooses this screen until some minutes after the last one has gone.
/// </summary>
/// <param name="screens">What was kept about casting the last time.</param>
/// <param name="keep">Keeps it for the next time.</param>
/// <param name="second">How long a second is. Tests have no time.</param>
public sealed class CastReceiver(Uri api, HttpClient http, ICastPlayer player, CastScreens screens, Action<CastScreens> keep, Action<string> log, int second = 1000) : IAsyncDisposable
{
    /// <summary>What YouTube is told. The name of the PC stays at home.</summary>
    private const string Name = "VibeCast";
    /// <summary>In seconds.</summary>
    private const int OpensWithin = 30, GoneAfter = 4, ClosesAfter = 600, SaysAgain = 30;
    private const int MostPhones = 50;
    private enum Is { Idle = -1, Playing = 1, Paused = 2, Loading = 3, Stopped = 4 }

    private readonly Channel<Func<Task>> _jobs = Channel.CreateBounded<Func<Task>>(1000);
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<string, string> _phones = [];
    private readonly CastQueue _queue = new();
    private CastScreens _screens = screens;
    private LoungeSession? _session;
    private Task _works = Task.CompletedTask, _ticks = Task.CompletedTask;
    private int _looks;

    // What a phone plays here. All times are of Environment.TickCount64.
    private bool _casting;
    private long? _opened, _missed;
    private long _used;
    private double _at, _length;
    private string _once = ""; // Tells one playback from the next.
    // What the phones were told last.
    private (string Id, Is State, double At, long When)? _told;
    private (bool, bool)? _ways;
    private (int Level, bool Muted)? _loud;
    private long _turned;

    private static long Now => Environment.TickCount64;
    private bool Past(long since, int seconds) => Now - since >= (long)seconds * second;

    /// <summary>A phone is connected, or could be again at any moment.</summary>
    public bool Running => Volatile.Read(ref _session) is not null;
    public int Phones { get; private set; }
    /// <summary>For checks.</summary>
    public string Describe() => $"casting: {(_session is { } s ? s.Music ? "music" : "video" : "closed")} phones={Phones} plays={_casting} id={_queue.Current} {_queue.Index + 1} of {_queue.Count} state={_told?.State}";

    public void Start()
    {
        _works = Task.Run(Work);
        _ticks = Task.Run(async () =>
        {
            try { while (true) { await Task.Delay(second, _stop.Token).ConfigureAwait(false); Look(); } }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>Something has changed in the player, so the phones should know at once.</summary>
    public void Look() { if (Running && Interlocked.Exchange(ref _looks, 1) == 0 && !Do(Tick)) _looks = 0; }

    /// <summary>A phone at home has chosen this screen, and shows this code to be let in. False when YouTube can't be reached.</summary>
    public async Task<bool> Launch(string code, bool music)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Do(async () => { try { done.SetResult(await Let(code, music).ConfigureAwait(false)); } finally { done.TrySetResult(false); } })) return false;
        using var end = _stop.Token.Register(() => done.TrySetResult(false));
        return await done.Task.ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        _jobs.Writer.TryComplete();
        await _stop.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(_works, _ticks).ConfigureAwait(false);
        await Close().ConfigureAwait(false);
    }

    private bool Do(Func<Task> job) => _jobs.Writer.TryWrite(job);

    private async Task Work()
    {
        try
        {
            await foreach (var job in _jobs.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
                try { await job().ConfigureAwait(false); }
                catch (Exception e) when (e is not OperationCanceledException || !_stop.IsCancellationRequested) { log($"casting: {e.GetType().Name}: {e.Message}"); }
        }
        catch (OperationCanceledException) { }
    }

    // ---- The connection ----

    private long _failed = long.MinValue / 2;

    private async Task<bool> Let(string code, bool music)
    {
        if (_session is null && !Past(_failed, 10)) return false; // The phone may try again and again.
        try
        {
            if (_session is { } other && other.Music != music) await Close().ConfigureAwait(false); // YouTube and YouTube Music can't share one. What is on stays until something new comes.
            var session = _session ?? await Connect(music).ConfigureAwait(false);
            await session.Pair(code).ConfigureAwait(false);
            _used = Now;
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or IOException or OperationCanceledException)
        {
            log($"casting: a phone could not be connected. {e.Message}");
            _failed = Now;
            await Close().ConfigureAwait(false);
            return false;
        }
    }

    private async Task<LoungeSession> Connect(bool music)
    {
        while (true)
        {
            var (known, fresh) = (_screens.Of(music), false);
            if (known?.Good(DateTimeOffset.UtcNow) != true)
            {
                (known, fresh) = (await LoungeSession.NewScreen(api, http, _stop.Token).ConfigureAwait(false), true);
                keep(_screens = _screens.With(music, known));
            }
            LoungeSession session = null!;
            session = new LoungeSession(api, http, music, _screens.Device, Name, m => Do(() => Hear(session, m)), why => Do(() => Ended(session, why)), log, second);
            try
            {
                await session.Open(known).ConfigureAwait(false);
                _session = session;
                _used = Now;
                log($"casting: connected for {(music ? "YouTube Music" : "YouTube")}");
                return session;
            }
            catch (Exception e)
            {
                await session.DisposeAsync().ConfigureAwait(false);
                // YouTube may not know the old one any more. A new one is tried once.
                if (fresh || !(e is InvalidDataException || e is HttpRequestException { StatusCode: { } code } && (int)code is >= 400 and < 500 and not 429)) throw;
                _screens = _screens.With(music, null);
            }
        }
    }

    private async Task Ended(LoungeSession session, string why)
    {
        if (session != _session) return;
        log($"casting: ended. {why}");
        await Close().ConfigureAwait(false);
    }

    /// <summary>The phones are let go. What they play stays on, and is not theirs any more.</summary>
    private async Task Close()
    {
        if (_session is not { } session) return;
        Volatile.Write(ref _session, null);
        _phones.Clear();
        Phones = 0;
        _queue.Clear();
        (_casting, _opened, _missed, _told, _ways, _loud) = (false, null, null, null, null, null);
        await session.DisposeAsync().ConfigureAwait(false);
        log("casting: closed");
    }

    // ---- What phones ask for ----

    private async Task Hear(LoungeSession from, LoungeMessage m)
    {
        if (from != _session) return;
        _used = Now;
        switch (m.Name)
        {
            case "loungeStatus": await Status(m).ConfigureAwait(false); break;
            case "getNowPlaying": SayAll(); break;
            case "getVolume": _loud = null; await TellVolume().ConfigureAwait(false); break;
            case "setPlaylist":
                if (_queue.Set(m)) await Play(Math.Max(0, m.Number("currentTime") ?? 0)).ConfigureAwait(false);
                else await End().ConfigureAwait(false);
                break;
            case "updatePlaylist":
                if (!_queue.Update(m) && _casting) await End().ConfigureAwait(false);
                else TellWays();
                break;
            case "play":
                if (_casting) { await player.Pause(false).ConfigureAwait(false); Look(); }
                else if (_queue.Current is not null) await Play(_at).ConfigureAwait(false);
                break;
            case "pause": if (_casting) { await player.Pause(true).ConfigureAwait(false); Look(); } break;
            case "seekTo":
                if (_casting && m.Number("newTime") is >= 0 and var to) { await player.Seek(to).ConfigureAwait(false); Look(); }
                break;
            case "next": if (_queue.Go(1) is not null) await Play(0).ConfigureAwait(false); break;
            case "previous":
                if (_queue.Go(-1) is not null) await Play(0).ConfigureAwait(false);
                else if (_casting) { await player.Seek(0).ConfigureAwait(false); Look(); }
                break;
            case "stopVideo": await End().ConfigureAwait(false); break;
            case "setVolume":
                if (m.Number("volume") is not { } level) break;
                _turned = Now;
                var loud = ((int)Math.Clamp(Math.Round(level), 0, 100), m.Is("muted"));
                await player.SetVolume(loud.Item1, loud.Item2).ConfigureAwait(false);
                _loud = loud; // It knows. When it became something else here, the next look tells.
                break;
            case "setAutoplayMode": SayAutoplay(); break;
        }
    }

    private async Task Status(LoungeMessage m)
    {
        var here = new Dictionary<string, string>();
        if (m.Inner("devices") is { ValueKind: JsonValueKind.Array } devices)
            foreach (var d in devices.EnumerateArray().Take(MostPhones).Select(d => new LoungeMessage("", d)))
                if (d.Text("type") == "REMOTE_CONTROL" && d.Text("id") is { Length: > 0 } id) here[id] = Called(d);
        var about = m.Inner("connectionEventDetails") is { } e ? new LoungeMessage("", e) : null;
        var left = _phones.Keys.Except(here.Keys).ToList();
        var came = here.Where(p => !_phones.ContainsKey(p.Key)).ToList();
        _phones.Clear();
        foreach (var (id, name) in here) _phones[id] = name;
        Phones = _phones.Count;
        foreach (var (_, name) in came) { log("casting: a phone connected"); player.Joined(name, _session!.Music); }
        if (left.Count > 0) log($"casting: {left.Count} phones left, {_phones.Count} are here");
        // Somebody pressed Disconnect. One that only went out of reach lets the video play on.
        if (_phones.Count == 0 && about is not null && left.Contains(about.Text("deviceId")) && about.Is("ui")) { await End().ConfigureAwait(false); return; }
        if (_phones.Count == 0) return;
        SayAll();
        SayAutoplay();
        _loud = null;
        await TellVolume().ConfigureAwait(false);
    }

    private static string Called(LoungeMessage d)
    {
        var name = new string([.. (d.Text("name") is { Length: > 0 } n ? n : d.Text("clientName")).Where(c => !char.IsControl(c))]).Trim();
        return name.Length > 40 ? name[..40].TrimEnd() + "…" : name;
    }

    // ---- Playing ----

    private async Task Play(double at)
    {
        var id = _queue.Current!;
        (_casting, _missed, _at, _length, _once) = (true, null, at, 0, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)));
        Tell(id, Is.Loading, at, true);
        if (await player.Shown(_queue.Next is not null).ConfigureAwait(false) is { Ended: false } on && on.Id == id)
        {
            // It is on already.
            await player.Seek(at).ConfigureAwait(false);
            await player.Pause(false).ConfigureAwait(false);
        }
        else if (!await player.Play(id, at).ConfigureAwait(false)) { Gone(); return; }
        _opened = Now;
        Look();
    }

    /// <summary>A phone has stopped it.</summary>
    private async Task End()
    {
        var plays = _casting;
        Gone();
        _queue.Clear();
        if (plays) await player.Stop().ConfigureAwait(false);
    }

    /// <summary>It is not on any more. The phones keep their list, and can start it again.</summary>
    private void Gone()
    {
        (_casting, _opened, _missed, _used) = (false, null, null, Now);
        _told = null;
        SayAll();
    }

    private async Task Tick()
    {
        Volatile.Write(ref _looks, 0);
        if (_session is null) return;
        if (!_casting)
        {
            if (_phones.Count == 0 && Past(_used, ClosesAfter)) await Close().ConfigureAwait(false);
            else if (Past(_turned, 1)) await TellVolume().ConfigureAwait(false);
            return;
        }
        var on = await player.Shown(_queue.Next is not null).ConfigureAwait(false);
        if (_opened is { } since)
        {
            if (on is not null && on.Id == _queue.Current && !on.Ended && (!on.Busy && on.At > 0 || Past(since, OpensWithin))) _opened = null;
            else if (!Past(since, OpensWithin)) return;
            else { log("casting: the video did not start"); Gone(); return; }
        }
        if (on is null)
        {
            // Between two pages there is none for a moment.
            _missed ??= Now;
            if (Past(_missed.Value, GoneAfter)) { log("casting: the video was left"); Gone(); }
            return;
        }
        _missed = null;
        _queue.Saw(on.Id);
        (_at, _length) = (on.At, on.Length);
        if (on.Ended && _queue.Go(1) is not null) { await Play(0).ConfigureAwait(false); return; }
        Tell(on.Id, on.Ended ? Is.Stopped : on.Busy ? Is.Loading : on.Paused ? Is.Paused : Is.Playing, on.At);
        TellWays();
        if (Past(_turned, 1)) await TellVolume().ConfigureAwait(false);
    }

    // ---- What phones are told ----

    /// <summary>Only when it is something they don't expect: their own clocks go on while it plays.</summary>
    private void Tell(string id, Is state, double at, bool anew = false)
    {
        if (!anew && _told is { } t && t.Id == id && t.State == state && Math.Abs(t.At + (state == Is.Playing ? (Now - t.When) / (double)second : 0) - at) < 1.5 && !Past(t.When, SaysAgain)) return;
        var other = anew || _told is not { } was || was.Id != id;
        _told = (id, state, at, Now);
        if (other) { _ways = null; Say(NowPlaying()); TellWays(); }
        Say(new LoungeWord("onStateChange", [.. Place()]));
    }

    private void TellWays()
    {
        var now = (_casting && _queue.Previous is not null, _casting && _queue.Next is not null);
        if (_ways == now) return;
        _ways = now;
        Say(new LoungeWord("onHasPreviousNextChanged", ("hasPrevious", Word(now.Item1)), ("hasNext", Word(now.Item2))));
    }

    private async Task TellVolume()
    {
        var now = await player.Volume().ConfigureAwait(false);
        if (_loud == now) return;
        _loud = now;
        Say(new LoungeWord("onVolumeChanged", ("volume", $"{now.Level}"), ("muted", Word(now.Muted))));
    }

    private void SayAll()
    {
        _ways = null;
        TellWays();
        Say(NowPlaying(), new LoungeWord("onStateChange", [.. Place()]));
    }

    /// <summary>What comes after the list is a matter of YouTube's own setting here, so the phones show no switch for it.</summary>
    private void SayAutoplay() => Say(new LoungeWord("onAutoplayModeChanged", ("autoplayMode", "UNSUPPORTED")));

    private LoungeWord NowPlaying()
    {
        if (_told is not { } t) return new("nowPlaying");
        var all = new List<(string, string)> { ("videoId", t.Id) };
        if (_queue.List != "") all.Add(("listId", _queue.List));
        if (_queue.Index >= 0) all.Add(("currentIndex", $"{_queue.Index}"));
        if (_queue.Token != "") all.Add(("ctt", _queue.Token));
        if (_queue.Params != "") all.Add(("params", _queue.Params));
        return new("nowPlaying", [.. all, .. Place()]);
    }

    private IEnumerable<(string, string)> Place()
    {
        var (state, at) = _told is { } t ? (t.State, t.At + (t.State == Is.Playing ? (Now - t.When) / (double)second : 0)) : (_queue.Current is null ? Is.Idle : Is.Stopped, 0);
        return [("state", $"{(int)state}"), ("currentTime", Seconds(at)), ("duration", Seconds(_length)), ("loadedTime", Seconds(state is Is.Stopped or Is.Idle ? 0 : _length)), ("seekableStartTime", "0"), ("seekableEndTime", Seconds(_length)), ("cpn", _once)];
    }

    private void Say(params IEnumerable<LoungeWord> words) => _session?.Send(words);
    private static string Word(bool on) => on ? "true" : "false";
    private static string Seconds(double s) => s.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}
