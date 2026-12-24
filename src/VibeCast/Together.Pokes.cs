using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

// What people in the party do to each other, from a slap to popcorn, and who is muted: here by whoever sits here, or for everybody by the host.
public sealed partial class Together
{
    // ---- Muted ----

    /// <summary>Whoever sits here wants to hear and see nothing of them.</summary>
    internal bool Silenced(string id) => _window.Settings.MutedPeople.Contains(id);
    /// <summary>The host muted them for everybody.</summary>
    internal bool HostMuted(string id) => Party?.Muted?.Contains(id) == true;
    internal bool Muted(string id) => HostMuted(id) || Silenced(id);

    private void Silence(string id)
    {
        var all = _window.Settings.MutedPeople;
        if (!all.Remove(id)) { all.Add(id); if (all.Count > 200) all.RemoveAt(0); }
        _window.Settings.Save();
        _window.PartyLog(Silenced(id) ? "somebody was muted here" : "somebody is not muted here any more");
        if (Silenced(id)) { _unread.Remove(id); Faces.Hush(id); _across.Hush(id); }
        Quick.Last();
        if (Faces.IsOpen || _across.IsOpen) ShowFaces(); // With the sign at the name.
        Changed?.Invoke();
    }

    /// <summary>Whoever sits here was muted by the host, and is told so once in a while. The server would only drop what they send.</summary>
    private bool Hushed()
    {
        if (!HostMuted(Me)) return false;
        var time = Environment.TickCount64;
        if (time - _hushedAt > 2500) { _hushedAt = time; Tell(Party!.Host, $"{Name(Party.Host)} muted you", "You can't react or send messages to the party."); }
        return true;
    }
    private long _hushedAt = -10_000;

    /// <summary>Tells whom the host muted, or not any more.</summary>
    private void SayMuted(Party was, Party now)
    {
        if (was.Muted is not { } before || now.Muted is not { } after) return;
        foreach (var m in after.Except(before))
            if (m == Me) Tell(now.Host, $"{Name(now.Host)} muted you", "You can't react or send messages to the party.");
            else Tell(m, $"{Name(m)} is muted for everyone", now.Host == Me ? "" : $"By {Name(now.Host)}.");
        foreach (var m in before.Except(after))
            if (m == Me) Tell(now.Host, $"{Name(now.Host)} unmuted you", "You can react and send messages again.");
            else if (now.Members.Contains(m) || IsGuest(m)) Tell(m, $"{Name(m)} is no longer muted", "");
    }

    // ---- What can be done to somebody ----

    /// <summary>They are in the party, and the server passes it on.</summary>
    internal bool MayPoke(string id) => CanReact && id != Me && Party is { Muted: not null } p && (p.Members.Contains(id) || IsGuest(id)) && !HostMuted(Me);

    /// <summary>The first lines about somebody in the party.</summary>
    private IEnumerable<MenuItem> WithPerson(string id)
    {
        if (id == Me || Party is not { } party || !party.Members.Contains(id) && !IsGuest(id)) yield break;
        if (MayPoke(id)) yield return new("React", () => OpenQuick(to: id), Then.Leave) { Icon = MenuIcons.Person, Help = $"Send {Name(id)} an emoji, throw something, slap or hug them. Everyone in the party sees it." };
        yield return new("Mute", () => Silence(id), Then.Stay) { Icon = MenuIcons.Muted, On = () => Silenced(id), Help = $"Hides {Name(id)}'s messages, reactions and interactions. Only affects you." };
        if (Host && party.Muted is not null)
            yield return new("Mute for everyone", () => Ask(new(PartyDo.Mute, id, On: !HostMuted(id))), Then.Stay) { Icon = MenuIcons.Muted, On = () => HostMuted(id), Help = $"{Name(id)} can't react, interact or send messages to the party until you turn this off." };
    }

    private readonly Patience _pokes = new(Core.Poke.Most, Core.Poke.EveryMs), _throws = new(Core.Poke.MostThrown, Core.Poke.ThrownMs);
    private readonly Queue<long> _poked = [];

    /// <summary>Does it at once, and not only when the server says so.</summary>
    internal async void Poke(PokeKind kind, string to)
    {
        if (Hushed() || !MayPoke(to) || !(kind.Thrown ? _throws : _pokes).Take(Environment.TickCount64)) return;
        var poke = new Poke(Me, to, kind.Id);
        _poked.Enqueue(Environment.TickCount64);
        Keep(Entry(kind, to));
        Show(poke, kind);
        if (await _link.Send(new Live(Core.Poke.Kind) { Data = JsonSerializer.SerializeToElement(poke, ServerClient.Json) })) return;
        _window.PartyLog("an interaction couldn't be sent");
        Tell(null, "Interaction not sent", "The server isn't responding.");
    }

    private void Poked(Live live)
    {
        if (live.Data is not { } data || Core.Poke.Read(data) is not { } p || !CanReact || Pokes.Of(p.What) is not { } kind) return;
        bool Here(string id) => Party!.Members.Contains(id) || IsGuest(id);
        if (!Here(p.From) || !Here(p.To) || Silenced(p.From)) return;
        while (_poked.TryPeek(out var at) && Environment.TickCount64 - at > 5000) _poked.Dequeue();
        if (p.From == Me && _poked.TryDequeue(out _)) return; // It was shown when it was chosen.
        Show(p, kind);
    }

    /// <summary>The middle of somebody's head wherever they are seen now, on the page of the shots.</summary>
    private Point? Where(string who) => (Panel.IsOpen ? Panel.HeadOf(who) : null) ?? (PageShown ? Page!.FaceOf(who) is { } face ? Middle(face) : null : Faces.Stage?.FaceOf(who) is { } head ? OnPage(head) : Head(who));

    private readonly Dictionary<string, long> _toldOf = [];

    private async void Show(Poke p, PokeKind kind)
    {
        if (_window.WindowState == WindowState.Minimized) return;
        var shown = p.From == Me || _window.Settings.PartyFaces;
        if (shown && !PageShown)
        {
            var up = Faces.IsOpen;
            ShowFaces(p.To);
            if (!up && Faces.IsOpen) await Task.Delay(550); // They come up first.
        }
        if (!CanReact) return;
        if (!shown || Where(p.To) is null)
        {
            // Nobody is seen, so it is said instead.
            var now = Environment.TickCount64;
            if (p.To == Me && now - _toldOf.GetValueOrDefault(p.From, -60_000) > 8000) { _toldOf[p.From] = now; Tell(p.From, $"{Name(p.From)} {kind.Did} you", "", new("Respond", () => OpenPerson(p.From), () => MayPoke(p.From))); }
            if (!shown) return;
        }
        // Towards the other one, or into the picture while that one isn't seen.
        var side = Where(p.From) is { } a && (Where(p.To) is { } b ? a.X > b.X : AtRight(a)) ? -1 : 1;
        var began = Stopwatch.GetTimestamp();
        async Task<bool> Until(double seconds)
        {
            var wait = seconds * 1000 - Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            if (wait > 1) await Task.Delay((int)wait);
            return CanReact;
        }
#if DEBUG
        Dev.Mark($"poke {p.What}");
#endif
        AvatarView.TellAll(p.From, v => v.Does(kind, side));
        var visits = Faces.Does(p.From, p.To, kind, side) && kind.How == PokeWay.Near && !Panel.IsOpen;
        var starts = kind.How switch { PokeWay.Thrown => 0.30, PokeWay.Sent => 0.60, _ => kind.Hits - 0.35 };
        if (!visits)
        {
            if (!await Until(starts)) return;
            if (kind.How != PokeWay.Near) Toys.Cue("whoosh", Where(p.From) is { } h ? Side(h) : 0.5, p.From == Me);
            if (Where(p.From) is { } from && Where(p.To) is { } to && Stage(kind.Id)) Shots.Throw(kind.Id, new(from.X + side * 24, from.Y - 6), to, kind.Hits - starts);
        }
        if (!await Until(kind.Hits)) return;
        AvatarView.TellAll(p.To, v => v.Gets(kind, -side));
        Faces.Gets(p.To, kind, -side);
        var at = Where(p.To);
        Toys.Cue(kind.Sound, at is { } there ? Side(there) : 0.5, p.From == Me);
        if (at is { } head && Stage(kind.Id)) Shots.Land(kind.Id, head, -side);
    }

    /// <summary>Has the window for what flies ready.</summary>
    private bool Stage(string what)
    {
        var dots = System.Windows.Media.VisualTreeHelper.GetDpi(_window).DpiScaleX;
        if (_window.WindowState == WindowState.Minimized || !Shots.ReadyFor(what, _window.UiScale * dots)) return false;
        var above = Panel.IsOpen || Quick.IsOpen || Aim.IsOn;
        if (Shots.Hidden || above != _shotsAbove || Environment.TickCount64 - _shotsAt > 400) Show(Shots, 0, above);
        return true;
    }

    // ---- An emoji for one person ----

    /// <summary>
    /// Whoever sends it turns to the other one, and it flies over there. That one feels it too when it arrives. True when both are seen, and
    /// otherwise it is shown like one for everybody.
    /// </summary>
    private async void Give(Reaction r, EmojiAct? act, string to)
    {
        if (_window.WindowState == WindowState.Minimized) return;
        var shown = r.From == Me || _window.Settings.PartyFaces;
        if (shown && !PageShown)
        {
            var up = Faces.IsOpen;
            ShowFaces(to);
            if (!up && Faces.IsOpen) await Task.Delay(550); // They come up first.
        }
        if (!CanReact) return;
        if (!shown || Where(r.From) is not { } a || Where(to) is not { } b) { ToAll(r, act); return; }
        var side = a.X > b.X ? -1 : 1;
        _toLeft[r.From] = side < 0;
        Feels(r.From, r.What, side < 0);
        if (act is not null && (PageShown || !Faces.Plays(r.From, r.What))) Cues(r.From, act);
        // Money comes in bills, and everything else once.
        double[] when = r.What == EmojiAct.Cash ? [0.5, 0.85, 1.2, 1.55, 1.9] : act is null ? [0.12] : [0.9];
        const double takes = 0.6;
        var began = Stopwatch.GetTimestamp();
        async Task<bool> Until(double seconds)
        {
            var wait = seconds * 1000 - Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            if (wait > 1) await Task.Delay((int)wait);
            return CanReact;
        }
        async void Fly(double at)
        {
            if (!await Until(at)) return;
            Toys.Cue("whoosh", Where(r.From) is { } h ? Side(h) : 0.5, r.From == Me);
            if (Where(r.From) is { } from && Where(to) is { } there && Stage(r.What)) Shots.Throw(r.What, new(from.X + side * 24, from.Y - 6), there, takes);
        }
        foreach (var at in when) Fly(at);
        foreach (var (i, at) in when.Index())
        {
            if (!await Until(at + takes)) return;
            // What it does to them: the same feeling, or what one feels when that is thrown at one.
            if (i == 0) Feels(to, act is null ? r.What : r.What is EmojiAct.Cash or EmojiAct.Crown ? "\U0001F929" : act.Cues.Any(c => c.What is "bang" or "boom" or "spray" or "spit" or "shout") ? "\U0001F62E" : "\U0001F602", side > 0);
            if (Where(to) is { } head && Stage(r.What)) Shots.Land(r.What, head, -side);
        }
    }

    // ---- Among the last emojis ----

    /// <summary>What was sent to one person, as a word in the list of the last emojis: something that is done, or an emoji.</summary>
    internal sealed record Given(PokeKind? Kind, string Emoji, string To);
    private const string Entries = "poke", Emojis = "at";
    private static string Entry(PokeKind kind, string to) => $"{Entries}/{kind.Id}/{to}";
    /// <summary>Null for an emoji that was for everybody.</summary>
    internal static Given? Done(string entry) => entry.Split('/', 3) switch
    {
        [Entries, var what, { Length: > 0 } to] when Pokes.Of(what) is { } kind => new(kind, kind.Id, to),
        [Emojis, var emoji, { Length: > 0 } to] when Reaction.All.Contains(emoji) => new(null, emoji, to),
        _ => null,
    };

    /// <summary>Whom something can be done to.</summary>
    internal List<Person> Others => [.. Crowd().Where(p => MayPoke(p.Id))];

    private bool Shows(string entry) => Done(entry) is not null && Others.Count > 0;

    /// <summary>What an entry shows, without whom it is for.</summary>
    internal string SignOf(string entry) => Done(entry)?.Emoji ?? entry;
    internal string TitleOf(string entry) => Done(entry) is not { } done ? EmojiGroup.NameOf(entry) : done.Kind?.Name ?? EmojiGroup.NameOf(done.Emoji);
    /// <summary>Whom it is for, when that isn't everybody. An entry knows it itself.</summary>
    internal string PersonOf(string entry, string? to) => (Done(entry) is { } done && MayPoke(done.To) ? done.To : to) is { } who ? Name(who) : "";

    /// <summary>The thing, with the face of whom it goes to.</summary>
    internal FrameworkElement Picture(string entry, double size)
    {
        if (Done(entry) is not { } done) return Emoji.Draw(entry, size, 3);
        var thing = Emoji.Draw(done.Emoji, size, 3);
        if (!MayPoke(done.To) || Who(done.To) is not { } who) return thing;
        var face = Small(who, size * 0.52);
        return new Grid { Width = size, Height = size, Children = { thing, face } };
    }

    private static FrameworkElement Small(Person who, double size) => new Border
    {
        Width = size + 4, Height = size + 4, CornerRadius = new CornerRadius(size), Background = Ui.Background, Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -size * 0.3, -size * 0.3),
        Child = VibeCast.Faces.Icon(Avatar.IdOf(who.Avatar, who.Face), who.Colour, size),
    };

    /// <param name="to">Whom an emoji is for. Null for everybody.</param>
    internal void Use(string entry, string? to = null)
    {
        if (Done(entry) is not { } done) { Send(entry, to); return; }
        if (MayPoke(done.To)) { Again(done.To); return; }
        // They are gone, so it goes to somebody else, and the old one leaves the list.
        void Again(string who) { if (done.Kind is { } kind) Poke(kind, who); else Send(done.Emoji, who); }
        void To(string who) { _window.Settings.RecentEmojis.Remove(entry); Again(who); }
        var others = Others;
        if (to is not null && MayPoke(to)) { To(to); return; }
        if (others.Count == 1) { To(others[0].Id); return; }
        if (others.Count == 0) return;
        Quick.Close();
        Over(() => Others.Select(p => new MenuItem(p.Name, () => To(p.Id), Then.Stay) { Icon = MenuIcons.Person }), TitleOf(entry));
    }
}
