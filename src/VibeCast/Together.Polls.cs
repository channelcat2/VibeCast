using VibeCast.Core;

namespace VibeCast;

/// <summary>What the party votes on: thumbs for the queue, and polls while something is on.</summary>
public sealed partial class Together
{
    private const int AskedMs = 25_000, VotedMs = 6000, ResultMs = 10_000;
    private const int MostRecent = 6;
    internal PollCard Polls { get; }

    // ---- The queue ----

    /// <summary>There is somebody to vote with, and the server counts it.</summary>
    internal bool MayVote => CanReact && Party?.Votes is not null;
    /// <summary>A thumb for something in the queue. The same one again takes it back.</summary>
    internal void Vote(string item, bool up)
    {
        if (Party is { } p) Ask(new(PartyDo.Vote, item, At: p.ThumbOf(item, Me) == up ? 0 : up ? 1 : -1));
    }

    /// <summary>Such as "You, Bo and Cy". Oneself comes first.</summary>
    internal string Names(IEnumerable<string> who)
    {
        var all = who.OrderByDescending(w => w == Me).Select(Name).ToList();
        return all.Count < 2 ? string.Concat(all) : $"{string.Join(", ", all[..^1])} and {all[^1]}";
    }

    /// <summary>The thumbs for something in the queue as lines of a menu.</summary>
    private IEnumerable<MenuItem> Thumbs(PartyItem i)
    {
        if (!MayVote) yield break;
        foreach (var up in new[] { true, false })
        {
            string Count() => Party?.Thumbs(i.Id, up).Count() is > 0 and var n ? $"{n}" : "";
            var who = Names(Party!.Thumbs(i.Id, up));
            yield return new(up ? "Thumbs up" : "Thumbs down", () => Vote(i.Id, up), Then.Stay, Party.ThumbOf(i.Id, Me) == up)
            {
                Icon = up ? PartyLook.Up : PartyLook.Down, Value = Count, Relists = true, Help = who.Length > 0 ? $"From {who}." : up ? "What more people like plays sooner." : "What fewer people like plays later.",
            };
        }
    }

    // ---- Polls ----

    internal bool MayPoll => CanReact && Party?.Polls is not null;
    /// <summary>The one that somebody was just asked and closed without an answer. Its card no longer takes the button of the reactions.</summary>
    private string? _passed;
    private Poll? PollOf(string id) => Party?.Polls?.Find(p => p.Id == id);
    /// <summary>The newest that is still open and has no answer from here.</summary>
    private Poll? Unanswered => Party?.Polls?.FindLast(p => !p.Ended && p.VoteOf(Me) is null && !Silenced(p.By));

    /// <summary>Shows what is new about the polls.</summary>
    private void OnPolls(Party? old, Party? now)
    {
        if (now is null || !MayPoll) { Polls.Close(); return; }
        if (old?.Id != now.Id)
        {
            if (Unanswered is { } waits) Polls.Show(waits.Id, AskedMs);
            return;
        }
        foreach (var p in now.Polls!.Where(p => !Silenced(p.By)))
        {
            var was = old.Polls?.Find(o => o.Id == p.Id);
            if (was is null) { if (!p.Ended) Polls.Show(p.Id, AskedMs); continue; }
            if (p.Right is not null && p.Right != was.Right)
            {
                Polls.Show(p.Id, ResultMs);
                foreach (var who in p.Called.Where(w => !Muted(w) && (now.Members.Contains(w) || IsGuest(w))).Take(4)) Show(new Reaction(who, "\U0001F389"));
            }
            else if (p.Ended && !was.Ended) { if (p.Votes.Count > 0 && now.Polls!.TrueForAll(q => q.Ended || q.By != p.By)) Polls.Show(p.Id, ResultMs); }
            else if (!p.Ended && Everyone(p) && !Everyone(was)) Polls.Show(p.Id, ResultMs);
        }
        Polls.Fill();
    }

    /// <summary>All who are there have voted.</summary>
    private bool Everyone(Poll p) => Party!.Members.Where(Here).Concat(Guests(Party).Where(g => g.Online).Select(g => g.Id)).All(m => p.VoteOf(m) is not null);

    internal void Vote(Poll p, int option)
    {
        if (PollOf(p.Id) is { Ended: false }) Ask(new(PartyDo.PollVote, p.Id, At: option)); // It may have ended while the answers were open. Then its result shows.
        Polls.Show(p.Id, VotedMs);
    }

    /// <summary>The card of a poll waits for an answer, so the button of the reactions brings up its answers. False when there is none.</summary>
    internal bool Answer()
    {
        if (!Polls.IsOpen || Polls.Of is not { } id || PollOf(id) is not { Ended: false } p || p.VoteOf(Me) is not null || _passed == id) return false;
        var place = Polls.Place;
        Polls.Close();
        Volatile.Write(ref _answers, true);
        _window.Escape.Open(place, () =>
        {
            Volatile.Write(ref _answers, false);
            Volatile.Write(ref _answered, Environment.TickCount64);
            // Somebody who wants to look first still sees it, and the button is for reactions again.
            if (PollOf(id) is { Ended: false }) { _passed = id; Polls.Show(id, VotedMs); }
        }, () => PollOf(id) is { } now ? Answers(now).Prepend(MenuItem.Heading(p.Question)) : [], p.Question);
        return true;
    }
    private bool _answers;
    private long _answered = -10_000;
    /// <summary>Its buttons are not for a game, also not the one that closed it. Asked from the thread of the game.</summary>
    internal bool Answering => Volatile.Read(ref _answers) || Environment.TickCount64 - Volatile.Read(ref _answered) < 250;

    private IEnumerable<MenuItem> Answers(Poll p) => p.Options.Select((o, i) => new MenuItem(o, () => Vote(p, i), Current: p.VoteOf(Me) == i)
    {
        Value = () => PollOf(p.Id)?.Count(i) is > 0 and var n ? $"{n}" : "", Help = p.Count(i) > 0 ? $"{Names(p.Votes.Where(v => v.Option == i).Select(v => v.Person))} voted for this." : null,
    });

    /// <summary>For a remote that can't hold a button: the poll is in the menu until it has an answer.</summary>
    private IEnumerable<MenuItem> PollWaits()
    {
        if (MayPoll && Unanswered is { } p) yield return new("Vote", () => { }) { Icon = PartyLook.Poll, Value = () => TitleMenus.Short(p.Question), Help = p.Question, Sub = () => PollOf(p.Id) is { Ended: false } now ? Answers(now) : [] };
    }

    internal void OpenPolls() => Over(PollItems, "Polls");

    private IEnumerable<MenuItem> PollItems()
    {
        if (!MayPoll) yield break;
        var (open, ended) = (Party!.Polls!.Where(p => !p.Ended).Reverse().ToList(), Party.Polls!.Where(p => p.Ended).Reverse().ToList());
        foreach (var p in open) yield return Line(p);
        if (open.Count > 0 && !HostMuted(Me)) yield return MenuItem.Heading("New poll");
        foreach (var line in HostMuted(Me) ? [] : NewLines()) yield return line;
        if (ended.Count > 0) yield return MenuItem.Heading("Ended polls");
        foreach (var p in ended) yield return Line(p);
    }

    private IEnumerable<MenuItem> NewLines()
    {
        yield return new("Write a poll", () => { }) { Icon = PartyLook.Poll, Help = "Type or say a question and its answers in one line.", Write = () => new("Such as: Who gets voted off? Rob, Sandra, Parvati", "", AskLine) { Empty = "Question? Answer, answer", Enter = "Ask", Most = 300, Backs = 99 } };
        foreach (var q in new[] { "Who gets voted off?", "Who wins?", "Who did it?", "What happens next?" })
            yield return new(q, () => { }) { Icon = MenuIcons.People, Help = "Choose the answers next.", Sub = () => AnswersFor(q) };
        foreach (var q in new[] { "Is it a good one?", "One more after this?", "Take a break?" })
            yield return new(q, () => NewPoll(q, Poll.YesNo)) { Icon = MenuIcons.Check, Help = "Asks everyone, with Yes and No as the answers." };
    }

    private MenuItem Line(Poll p) => new(p.Question, () => { })
    {
        Icon = PartyLook.Poll, Value = () => PollOf(p.Id) is not { } n ? "" : n.Right is { } r ? n.Options[r] : n.Ended ? "Ended" : n.VoteOf(Me) is null ? "Vote" : n.Votes.Count == 1 ? "1 vote" : $"{n.Votes.Count} votes",
        Help = $"Asked by {(p.By == Me ? "you" : Name(p.By))}.", Sub = () => PollOf(p.Id) is { } now ? About(now) : [],
    };

    private IEnumerable<MenuItem> About(Poll p)
    {
        if (!p.Ended) foreach (var a in Answers(p)) yield return a;
        yield return new("Show results", () => { if (PollOf(p.Id) is not null) { Panel.Close(); Polls.Show(p.Id, ResultMs); } }) { Icon = MenuIcons.Screen, Help = "Shows them over the video, only on this screen." };
        if (p.By != Me && !Host) yield break;
        yield return new("Mark the right answer", () => { })
        {
            Icon = MenuIcons.Check, Value = () => PollOf(p.Id)?.Right is { } r ? p.Options[r] : "", Help = "Ends the poll and shows everyone who called it.",
            Sub = () => p.Options.Select((o, i) => new MenuItem(o, () => Ask(new(PartyDo.PollRight, p.Id, At: PollOf(p.Id)?.Right == i ? -1 : i)), Current: PollOf(p.Id)?.Right == i) { Help = PollOf(p.Id)?.Right == i ? "Choose it again to remove the mark." : null }),
        };
        if (!p.Ended) yield return new("End poll", () => Ask(new(PartyDo.PollEnd, p.Id))) { Icon = MenuIcons.Stop, Help = "Nobody can vote any more. You can still mark the right answer later." };
        yield return new("Remove poll", () => Ask(new(PartyDo.PollDrop, p.Id))) { Icon = MenuIcons.Trash };
    }

    /// <summary>Answers for a question, without having to write them: those used before are often the ones of the next episode too.</summary>
    private IEnumerable<MenuItem> AnswersFor(string question)
    {
        yield return new("Write the answers", () => { }) { Icon = PartyLook.Poll, Help = "Type or say them, with commas in between.", Write = () => new("With commas between them, such as: Rob, Sandra, Parvati", "", line => AskAnswers(question, line)) { Empty = "Answer, answer", Enter = "Ask", Most = 300, Backs = 99 } };
        foreach (var line in _window.Settings.RecentAnswers)
            yield return new(line, () => NewPoll(question, Poll.Answers(line))) { Icon = MenuIcons.Clock, Help = "Answers you used before." };
        var people = Crowd().Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(Poll.MostOptions).ToList();
        if (people.Count > 1) yield return new("People in the party", () => NewPoll(question, people)) { Icon = MenuIcons.People, Help = string.Join(", ", people) };
        yield return new("Yes or No", () => NewPoll(question, Poll.YesNo)) { Icon = MenuIcons.Check };
    }

    /// <summary>What is wrong with the line, or null once it is asked.</summary>
    private string? AskLine(string line)
    {
        if (Poll.NeedsAnswers(line)) return "Add the answers after the question mark, such as: Rob, Sandra, Parvati";
        if (Poll.Read(line) is not var (question, options)) return $"Write a question and up to {Poll.MostOptions} different answers, with commas between them.";
        NewPoll(question, options, true);
        return null;
    }
    private string? AskAnswers(string question, string line)
    {
        if (Poll.Clean(question, Poll.Answers(line)) is not var (_, options)) return $"Write 2 to {Poll.MostOptions} different answers, with commas between them.";
        NewPoll(question, options, true);
        return null;
    }

    /// <summary>Asks everyone, with answers from a page such as titles. They are cut to the length that fits.</summary>
    internal void PollOn(string question, IEnumerable<string> options)
    {
        static string Cut(string s, int most) => s.Length > most ? s[..(most - 1)].TrimEnd() + "…" : s;
        if (MayPoll && Poll.Clean(Cut(question, Poll.MostQuestion), options.Select(o => Cut(o, Poll.MostOption)).Distinct(StringComparer.OrdinalIgnoreCase)) is var (q, all)) NewPoll(q, all);
    }

    private async void NewPoll(string question, IReadOnlyList<string> options, bool written = false)
    {
        Panel.Close(); // To see it over the video.
        if (!await Try(new(PartyDo.Poll) { Text = question, Options = [.. options] }) || !written || options.SequenceEqual(Poll.YesNo)) return;
        var line = string.Join(", ", options);
        _window.Settings.RecentAnswers = [line, .. _window.Settings.RecentAnswers.Where(l => l != line).Take(MostRecent - 1)];
        _window.Settings.Save();
    }
}
