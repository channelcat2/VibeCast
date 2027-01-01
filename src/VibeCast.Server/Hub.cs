using System.Collections.Concurrent;
using System.Net.WebSockets;
using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>Every VibeCast that is connected right now, and what each is told as it happens.</summary>
internal sealed class Hub(Store store, Parties parties, Tips tips, Func<string> title, Func<string?> outside, Connections connections)
{
    private sealed class Line(string device, LiveSocket socket, CancellationTokenSource stop)
    {
        public string Device { get; } = device;
        public LiveSocket Socket { get; } = socket;
        public CancellationTokenSource Stop { get; } = stop;
        /// <summary>What they watch or play there, while they share it.</summary>
        public Activity? Doing { get; set; }
        /// <summary>Each goes to everybody, so somebody who runs through a list must not keep the server busy.</summary>
        public Patience Doings { get; } = new(10, 1000);
        public Patience Reactions { get; } = new(6, 350);
        /// <summary>Shots come quickly, so there may be a few more than VibeCast sends.</summary>
        public Patience Shots { get; } = new(Shot.Most + 4, Shot.EveryMs - 10);
        public Patience Pokes { get; } = new(Poke.Most, Poke.EveryMs - 100);
        public Patience Throws { get; } = new(Poke.MostThrown, Poke.ThrownMs - 50);
        public Patience Popups { get; } = new(PartyPopup.Most, PartyPopup.EveryMs - 500);
        public Patience Lasers { get; } = new(12, Laser.MoveMs - 10);
        /// <summary>Their laser pointer shines for the others, so they have to hear when it goes out.</summary>
        public Laser? Shines { get; set; }
        public Patience Aims { get; } = new(8, Shot.AimMs - 30);
        /// <summary>A VibeCast says how it goes at most every second or so, and at once when something is on its way.</summary>
        public Patience Heres { get; } = new(12, 300);
        /// <summary>The focus moves quickly while somebody holds a key, so VibeCast says it only a few times a second.</summary>
        public Patience Looks { get; } = new(12, 150);
        /// <summary>What waits to be sent. One that takes nothing for long is dropped, so that it holds up nobody else.</summary>
        public System.Threading.Channels.Channel<Live> Out { get; } = System.Threading.Channels.Channel.CreateBounded<Live>(256);
    }

    private readonly ConcurrentDictionary<string, Line> _lines = []; // By device. A new connection of the same one takes over.

    /// <summary>Nobody would notice if the server were away for a few seconds.</summary>
    public bool Quiet => !parties.Any;

    public bool Online(string person) => _lines.Keys.Any(d => store.Device(d)?.Person == person);

    public ServerState State(string device)
    {
        var here = _lines.Values.Select(l => (store.Device(l.Device)?.Person, l.Doing)).Where(l => l.Person is not null).ToLookup(l => l.Person!, l => l.Doing);
        var me = store.Device(device)?.Person;
        var (party, calls) = parties.For(me);
        var (may, closed) = (store.May(device), store.Closed(device));
        var hosts = parties.Hosts;
        // Whoever can't use the server sees only themselves and who else uses this VibeCast, and why.
        return new(title(), device, me,
            [.. store.People.Where(p => closed is null || p.Id == me || store.Device(device)?.Mine.Contains(p.Id) == true).Select(p => store.Shown(me, store.Device(device)?.Mine ?? [], p, here.Contains(p.Id), here[p.Id].FirstOrDefault(d => d is not null), hosts.TryGetValue(p.Id, out var host) ? (host, party?.Members.Contains(p.Id) == true) : null, may.Manage && closed is null))]) { Outside = outside(), Party = closed is null ? party : null, Calls = closed is null ? calls : [], Closed = closed, Login = store.LoginOf(device), Clock = Parties.Clock, Prepares = true, Connect = closed is null ? connections.For(device) : new([], 0), Social = closed is null ? store.SocialOf(me) : null, Recommended = me is null || closed is not null ? 0 : tips.Count(me), May = closed is null ? may : new(false, false, false, false, false, may.AddPerson) { All = [], Known = may.Known }, Mine = store.Device(device)?.Mine };
    }

    /// <summary>This VibeCast is connected right now.</summary>
    public bool Here(string device) => _lines.ContainsKey(device);

    private readonly Lock _telling = new();
    /// <summary>
    /// Tells everybody how things are now. One after the other: with two at once, the one that had looked first could be heard last, and somebody who had
    /// just come was shown as offline until something else happened.
    /// </summary>
    public void Tell()
    {
        lock (_telling)
        {
            foreach (var l in _lines.Values) Say(l, new Live("state") { State = State(l.Device) });
            parties.TellPhones(store.People, Online);
        }
    }

    /// <summary>The same for everybody.</summary>
    public void All(Live message) { foreach (var l in _lines.Values) if (store.Closed(l.Device) is null) Say(l, message); }

    /// <summary>They share less or more now. What was on is only known again once their VibeCast says it.</summary>
    public void Rethink(string person) { foreach (var l in _lines.Values) if (store.Device(l.Device)?.Person == person) l.Doing = store.Kept(l.Device, l.Doing); }

    /// <summary>For every VibeCast that a person uses.</summary>
    public void To(string? person, Live message) { foreach (var l in _lines.Values) if (person is not null && store.Device(l.Device)?.Person == person && store.Closed(l.Device) is null) Say(l, message); }

    private static void Say(Line l, Live message) { if (!l.Out.Writer.TryWrite(message)) l.Stop.Cancel(); }

    /// <summary>For everybody in the party of somebody who has it on a screen, except those who want nothing from them.</summary>
    public void Party(string member, Live message, bool others = false) { foreach (var m in parties.For(member).Mine?.Members ?? []) if (!(others && m == member) && !store.Blocks(m, member)) To(m, message); }

    /// <summary>Every VibeCast has to come in anew.</summary>
    public void DropAll() { foreach (var l in _lines.Values) l.Stop.Cancel(); }

    public void Drop(string device) { if (_lines.TryGetValue(device, out var l)) l.Stop.Cancel(); }

    public async Task Serve(string device, WebSocket socket, CancellationToken stopping)
    {
        using var live = new LiveSocket(socket);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var line = new Line(device, live, stop);
        _lines.AddOrUpdate(device, line, (_, old) => { old.Stop.Cancel(); return line; });
        // It may have been removed while it was connecting, when there was nothing yet to drop.
        if (store.Device(device) is null) stop.Cancel();
        Tell();
        var sending = Task.Run(async () =>
        {
            try
            {
                await foreach (var m in line.Out.Reader.ReadAllAsync(stop.Token))
                {
                    using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                    slow.CancelAfter(10_000);
                    await live.Send(m, slow.Token);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { stop.Cancel(); }
        }, CancellationToken.None);
        try { while (await live.Receive(stop.Token) is { } message) Heard(line, message); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or System.Text.Json.JsonException) { }
        finally
        {
            _lines.TryRemove(new(device, line));
            stop.Cancel();
            if (line.Shines is { } left) Shine(left with { On = false }); // Whoever held it is gone.
            await sending;
            await live.Close();
            Tell();
        }
    }

    /// <summary>To the others in the party. Whoever holds it sees it already.</summary>
    private void Shine(Laser laser)
    {
        var told = new Live(Laser.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(laser, ServerClient.Json) };
        Party(laser.From, told, true);
    }

    private void Heard(Line from, Live message)
    {
        if (message.Kind != "ping" && store.Closed(from.Device) is not null) return;
        switch (message.Kind)
        {
            case "ping": Say(from, new Live("pong") { Text = $"{message.Text}/{Parties.Clock}" }); break;
            case Activity.Kind when store.Kept(from.Device, message.Data is { } on ? Activity.Read(on) : null) is var doing && doing != from.Doing && from.Doings.Take(Environment.TickCount64): from.Doing = doing; Tell(); break;
            case Reaction.Kind when message.Text is { } what && Reaction.Is(what) && store.Device(from.Device)?.Person is { } me && !parties.Muted(me) && (what == Reaction.Gun ? from.Shots : from.Reactions).Take(Environment.TickCount64):
                var meant = Reaction.For(message.Data) is { } single && parties.Reaches(me, single) ? single : null;
                var told = new Live(Reaction.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(new Reaction(me, what, meant), ServerClient.Json) };
                Party(me, told);
                parties.ToPhones(me, new { kind = Reaction.Kind, from = me, what, to = meant });
                break;
            case Shot.Kind when message.Data is { } aimed && Shot.Read(aimed) is { } shot && store.Device(from.Device)?.Person is { } shooter && !parties.Muted(shooter) && from.Shots.Take(Environment.TickCount64):
                var hit = new Live(Shot.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(shot with { From = shooter }, ServerClient.Json) };
                Party(shooter, hit);
                break;
            case Shot.Aiming when message.Data is { } pointed && Shot.Read(pointed) is { } aim && store.Device(from.Device)?.Person is { } aimer && !parties.Muted(aimer) && from.Aims.Take(Environment.TickCount64):
                var points = new Live(Shot.Aiming) { Data = System.Text.Json.JsonSerializer.SerializeToElement(aim with { From = aimer }, ServerClient.Json) };
                Party(aimer, points, true);
                break;
            case Laser.Kind when message.Data is { } light && Laser.Read(light) is { } laser && store.Device(from.Device)?.Person is { } holder:
                // That it goes out is always passed on, or it would shine on for the others.
                if (laser.On ? parties.Muted(holder) || !from.Lasers.Take(Environment.TickCount64) : from.Shines is null) break;
                laser = laser with { From = holder };
                from.Shines = laser.On ? laser : null;
                Shine(laser);
                break;
            case PartyPopup.Kind when message.Data is { } card && PartyPopup.Read(card) is { } popup && store.Device(from.Device)?.Person is { } brings && !parties.Muted(brings) && from.Popups.Take(Environment.TickCount64):
                var pops = new Live(PartyPopup.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(popup with { From = brings }, ServerClient.Json) };
                Party(brings, pops, true);
                break;
            case Poke.Kind when message.Data is { } touch && Poke.Read(touch) is { } poke && store.Device(from.Device)?.Person is { } hand && parties.Reaches(hand, poke.To) && !store.Blocks(poke.To, hand) && (Pokes.Of(poke.What)?.Thrown == true ? from.Throws : from.Pokes).Take(Environment.TickCount64):
                poke = poke with { From = hand };
                Party(hand, new Live(Poke.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(poke, ServerClient.Json) });
                if (Pokes.Of(poke.What) is { } done) parties.ToPhones(hand, new { kind = Poke.Kind, poke.From, poke.To, done.Id, done.Emoji, done.Did });
                break;
            case PartyHere.Kind when message.Data is { } data && store.Device(from.Device)?.Person is { } who && from.Heres.Take(Environment.TickCount64):
                if (PartyHere.Read(data) is not { } said || parties.Here(who, said, out var moved) is not { } here) break;
                var how = new Live(PartyHere.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(here, ServerClient.Json) };
                foreach (var m in parties.For(who).Mine?.Members ?? []) To(m, how);
                if (moved) Tell();
                break;
            case Browsing.Kind when store.Device(from.Device)?.Person is { } one && from.Looks.Take(Environment.TickCount64):
                if (parties.Browses(one, message.Data is { } looks ? Browsed.Read(looks)?.Now : null) is not { } sees) break;
                var seen = new Live(Browsing.Kind) { Data = System.Text.Json.JsonSerializer.SerializeToElement(sees, ServerClient.Json) };
                foreach (var m in parties.For(one).Mine?.Members ?? []) if (m != one) To(m, seen);
                break;
        }
    }
}
