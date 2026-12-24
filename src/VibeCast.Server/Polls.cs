using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>What the people of a party vote on: polls, and what comes next in the queue.</summary>
internal sealed partial class Parties
{
    private const int MostPolls = 20;

    private static (int Status, string Why)? DoPoll(Room room, string me, PartyAsk ask)
    {
        if (ask.Do == PartyDo.Vote)
        {
            if (!room.Queue.Exists(i => i.Id == ask.Id)) return (404, "It's no longer in the queue.");
            room.Votes.RemoveAll(v => v.Item == ask.Id && v.Person == me || !room.Queue.Exists(i => i.Id == v.Item));
            if (ask.At != 0) room.Votes.Add(new(ask.Id!, me, ask.At > 0));
            Rise(room, ask.Id!);
            return null;
        }
        if (ask.Do == PartyDo.Poll)
        {
            if (room.Mutes.Contains(me)) return (403, MutedYou);
            if (Poll.Clean(ask.Text, ask.Options) is not var (question, options)) return (400, $"A poll needs a question and 2 to {Poll.MostOptions} different answers.");
            // Everybody has one that others can vote in. Asking again ends the one before.
            for (var i = 0; i < room.Polls.Count; i++) if (room.Polls[i] is { Ended: false } old && old.By == me) room.Polls[i] = old with { Ended = true };
            if (room.Polls.Count >= MostPolls) room.Polls.Remove(room.Polls.Find(p => p.Ended) ?? room.Polls[0]);
            room.Polls.Add(new(Store.NewId(), me, question, options, [], Clock));
            return null;
        }
        var at = room.Polls.FindIndex(p => p.Id == ask.Id);
        if (at < 0) return (404, "This poll is no longer there.");
        var poll = room.Polls[at];
        if (ask.At < -1 || ask.At >= poll.Options.Count) return (400, "That answer isn't there.");
        if (ask.Do == PartyDo.PollVote)
        {
            if (poll.Ended) return (409, "This poll has ended.");
            List<PollVote> votes = [.. poll.Votes.Where(v => v.Person != me)];
            if (ask.At >= 0) votes.Add(new(me, (int)ask.At));
            room.Polls[at] = poll with { Votes = votes };
            return null;
        }
        if (poll.By != me && room.Host != me) return (403, "Only the host or the person who asked can do that.");
        if (ask.Do == PartyDo.PollDrop) room.Polls.RemoveAt(at);
        else if (ask.Do == PartyDo.PollEnd) room.Polls[at] = poll with { Ended = true };
        else room.Polls[at] = poll with { Ended = true, Right = ask.At < 0 ? null : (int)ask.At };
        return null;
    }

    /// <summary>
    /// Puts something in the queue where its thumbs belong: before what is liked less and after what is liked more. Everything else keeps its order, and
    /// what the host put somewhere by hand stays and is not passed.
    /// </summary>
    private static void Rise(Room room, string id)
    {
        room.Placed.RemoveWhere(p => !room.Queue.Exists(i => i.Id == p));
        if (room.Placed.Contains(id)) return;
        int Liked(string item) => room.Votes.Where(v => v.Item == item).Sum(v => v.Up ? 1 : -1);
        var (queue, mine) = (room.Queue, Liked(id));
        var at = queue.FindIndex(i => i.Id == id);
        for (; at > 0 && !room.Placed.Contains(queue[at - 1].Id) && Liked(queue[at - 1].Id) < mine; at--) (queue[at - 1], queue[at]) = (queue[at], queue[at - 1]);
        for (; at < queue.Count - 1 && !room.Placed.Contains(queue[at + 1].Id) && Liked(queue[at + 1].Id) > mine; at++) (queue[at + 1], queue[at]) = (queue[at], queue[at + 1]);
    }
}
