using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Whoever chooses something in a party is asked whether it plays now or goes into the queue, and what comes on after what.</summary>
public sealed partial class Together
{
    // ---- Play now, or later ----

    /// <summary>
    /// In a party, asks what to do with something the person here chose. The host plays it for everybody. The others can do that when the host lets them, and
    /// otherwise only play it for themselves. False when there is nothing to ask, and then it plays as always: outside a party, for what the party has on already,
    /// and for what can't be shared.
    /// </summary>
    /// <param name="at">Where the small menu comes up, in the window. Null brings it up at the side.</param>
    /// <param name="play">Plays it here, as without a party.</param>
    /// <param name="closed">After everything else that was chosen, and after Back.</param>
    /// <param name="from">Where it goes on, in milliseconds.</param>
    internal bool Offer(PartyItem? item, Point? at, Action play, Action? closed = null, long from = 0)
    {
        if (item is null || !Asks || Party!.Now?.Item is { } on && Same(on, item)) return false;
        System.Windows.Input.Keyboard.Focus(_window); // The key that is still held must not reach the page of a service any more.
        _window.Escape.Open(at, closed ?? (() => { }), () => Choices(item, play, from), item.Title);
        return true;
    }

    /// <summary>The same for the next or previous episode, from the one that the party watches. The host just goes on, and everybody with them.</summary>
    internal void AddToQueue(PartyItem item) => Add(item);
    internal async Task<bool> OfferNext(PlexItem next, Action play) => !Host && With && Offer(await Named(next), null, play);

    /// <summary>The person here is in a party, and it isn't the party itself that opens something now.</summary>
    internal bool Asks => Party is not null && !_opens && !_moving;

    private static bool Same(PartyItem a, PartyItem b) => a.App == b.App && a.Key == b.Key;
    private PartyItem? Queued(PartyItem item) => Party?.Queue.Find(i => Same(i, item));

    private IEnumerable<MenuItem> Choices(PartyItem item, Action play, long from)
    {
        var queued = Queued(item);
        if (queued is not null) yield return MenuItem.Heading("Already in the queue");
        if (Party?.Apart == true)
        {
            yield return new("Play only for me", play, Then.Leave) { Icon = MenuIcons.Person, Help = "The others go on with what they do." };
            if (queued is null && MayAdd) yield return Later();
            if (MayPut(item)) yield return new("Play with the party", () => Staged(() => { PlayThis(item, from); if (Queued(item) is { } old && (Host || old.By == Me)) Ask(new(PartyDo.Drop, old.Id)); }), Then.Leave) { Icon = MenuIcons.People, Help = "Starts it for you, and everyone else can join with one press." };
            if (queued is not null && (Host || queued.By == Me)) yield return new("Remove from queue", () => Ask(new(PartyDo.Drop, queued.Id))) { Icon = MenuIcons.Minus };
            yield break;
        }
        if (Host)
        {
            yield return new("Play now", () => { play(); if (Queued(item) is { } old) Ask(new(PartyDo.Drop, old.Id)); }, Then.Leave) { Icon = MenuIcons.Play, Help = "Opens it for everyone in the party." };
            if (queued is null) yield return Later();
            else if (Party!.Queue[0].Id != queued.Id) yield return new("Play next", () => Ask(new(PartyDo.First, queued.Id))) { Icon = MenuIcons.Next, Help = "Moves it to the top of the queue." };
            yield break;
        }
        if (queued is null && MayAdd) yield return Later();
        else if (queued is null && !MayPut(item)) yield return MenuItem.Heading($"Only {Name(Party?.Host ?? "")} can add to the queue");
        if (MayPut(item)) yield return new("Play now", () => Staged(() => { PlayThis(item, from); if (Queued(item) is { } old && old.By == Me) Ask(new(PartyDo.Drop, old.Id)); }), Then.Leave) { Icon = MenuIcons.Play, Help = "Opens it for everyone in the party." };
        if (!Held) yield return new("Play only for me", play, Then.Leave) { Icon = MenuIcons.Person, Help = MayPut(item) ? "The others continue with what is on." : $"{Name(Party?.Host ?? "")} picks what plays for everyone." };
        if (queued?.By == Me) yield return new("Remove from queue", () => Ask(new(PartyDo.Drop, queued.Id))) { Icon = MenuIcons.Minus };
        if (Held) yield return new("Cancel", () => { }) { Icon = MenuIcons.Previous };

        MenuItem Later() => new("Add to queue", () => Add(item)) { Icon = MenuIcons.Plus, Help = "Plays after everything that is in the queue already." };
    }

    /// <summary>What was chosen in the video store goes into its player before it is on for everybody.</summary>
    private void Staged(Action go) { if (!_window.Stages(null, Party?.Apart != true, go)) go(); }
    /// <summary>What the host starts is for everybody.</summary>
    internal bool ForAll => Host && Party is { Apart: false, Members.Count: > 1 };
    /// <summary>The time of the server, by which everybody sees the same. Null before it is known.</summary>
    internal long? Time => _clock.Known ? _clock.At(Environment.TickCount64) : null;

    /// <summary>The host has locked the party, so nobody else goes anywhere on their own.</summary>
    internal bool Held => !_moving && !_opens && Following && Locked && (Party?.Now is not null || Along);

    /// <summary>A film of Plex, with the name that every server knows it by.</summary>
    internal async Task<PartyItem?> Named(PlexItem film) => Of(film) is null ? null : Of(await Whole(film));
    internal static PartyItem? Of(WebPlace p) => PartyPlaces.Key(p.App, p.Url) is { } key ? new("", p.App, key, p.Title, p.Image, "") : null;
    /// <summary>The film at this address of a service.</summary>
    internal static PartyItem? Of(string app, string address, string title) => PartyPlaces.Key(app, address) is { } key ? new("", app, key, title, null, "") : null;

    // ---- Services whose films only start on their own pages ----

    /// <summary>There VibeCast sees a film only once it runs. It is paused then, and the question comes over it.</summary>
    private static readonly string[] Late = ["disney", "hulu", "max"];
    private const int BareMs = 2500;
    private long _bare; // Since when no film is on. After one that was, the next one comes by itself and is no choice of anybody.
    private (string? On, bool Asks) _late;

    /// <summary>True while the question about such a film is open.</summary>
    private bool AsksLate(Seen here)
    {
        var (time, on) = (Environment.TickCount64, Party?.Now?.Item.Id);
        if (_late.Asks)
        {
            if (_window.Escape.IsOpen && _late.On == on) return true;
            _late.Asks = false;
            if (_window.Escape.IsOpen) _window.Escape.Drop(); // The party has something else on now, which opens here.
            return false;
        }
        if (here.Key is null) { if (_bare == 0) _bare = time; return false; }
        if (!Late.Contains(here.App) || here.Player is { Busy: true } or { Paused: true }) return false;
        var chosen = _bare != 0 && time - _bare > BareMs;
        _bare = 0;
        if (!chosen || _window.Escape.IsOpen || Item() is not { } item) return false;
        var at = here.Player.At;
        if (!Offer(item, null, () => { _late.Asks = false; Put(false, at); }, () => { _late.Asks = false; _window.Web.OnNav(Nav.Back); })) return false;
        _late = (on, true);
        Put(true, at);
        return true;
    }

    // ---- One after the other ----

    /// <summary>How long the host's VibeCast has to start a game before the others go on without it.</summary>
    private const int GameMs = 60_000;

    /// <summary>What was on is over. The next one comes from the server, but a game has to be started by the host, where it runs.</summary>
    private async Task Next(PartyPlay over)
    {
        if (Party?.Next() is not { App: PartyItem.Game } game) { await Try(new(PartyDo.Next, over.Item.Id, On: true)); return; }
        if (Host) Start(game);
        Skip(over.Item.Id);
    }

    /// <summary>The game didn't come, so the first film of the queue is next.</summary>
    private async void Skip(string over)
    {
        await Task.Delay(GameMs);
        if (Party?.Now?.Item.Id == over && !_window.InGame) await Try(new(PartyDo.Next, over, On: true));
    }

    /// <summary>The host's game is over. Perhaps another one starts, and otherwise the queue can go on. Nobody is pulled out of the games, so it asks.</summary>
    private async void AfterGame()
    {
        var party = Party?.Id;
        await Task.Delay(1500);
        for (var i = 0; i < 40 && _window.InGame && Party?.Now is null; i++) await Task.Delay(250); // The game room takes the game out of its console first.
        if (Party is not { Now: null, Queue: [var first, ..] } now || now.Id != party || !Host || _window.InGame || _window.Escape.IsOpen) return;
        _window.Escape.Open(null, () => { }, () =>
        [
            new("Play now", () => Start(first), Then.Leave) { Icon = MenuIcons.Play, Help = "Opens it for everyone in the party." },
            new("Not now", () => { }) { Icon = MenuIcons.Previous, Help = "The queue stays. Open Party to continue it at any time." },
        ], $"Up next: {TitleMenus.Short(first.Title)}");
    }

    // ---- The order ----

    private MenuItem Shift(PartyItem item, int by) => new(by < 0 ? "Move up" : "Move down", () =>
    {
        if (Party?.Queue is not { } queue || queue.FindIndex(i => i.Id == item.Id) is not (>= 0 and var at) || at + by < 0 || at + by >= queue.Count) return;
        Ask(new(PartyDo.Move, item.Id, At: at + by));
    }, Then.Stay)
    {
        Icon = by < 0 ? Up : Down, Help = "Changes the order of the queue.",
        Value = () => Party?.Queue is { } queue && queue.FindIndex(i => i.Id == item.Id) is >= 0 and var at ? $"{at + 1} of {queue.Count}" : "",
    };
    private const string Up = "M12 20V4.5M5.5 11L12 4.5 18.5 11", Down = "M12 4V19.5M5.5 13L12 19.5 18.5 13";
}
