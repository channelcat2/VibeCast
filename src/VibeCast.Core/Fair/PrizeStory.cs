namespace VibeCast.Core;

/// <summary>A part of a wish that somebody named, such as the ten percent of celebrated short films among terrible videos.</summary>
/// <param name="Share">Of all cards that come out, from 0 to 1.</param>
/// <param name="From">The commonest that one of these should be.</param>
/// <param name="To">The rarest.</param>
public sealed record PrizeGroup(string Name, float Share, Rarity From = Rarity.Common, Rarity To = Rarity.Legendary);

/// <summary>
/// Rarity that tells the story of a wish: the parts of it keep their shares, and in each the find that is the greatest thrill to pull is the rarest. What a
/// thrill is says somebody who understands the wish. Without them, <see cref="PrizeOdds"/> goes by numbers alone.
/// </summary>
public static class PrizeStory
{
    /// <param name="finds">Of each its group, and how great a thrill it is within that group, from 0 to 1.</param>
    public static Rarity[] Rate(IReadOnlyList<PrizeGroup> groups, IReadOnlyList<(int Group, float Thrill)> finds)
    {
        if (finds.Count == 0) return [];
        var (shares, many) = (Shares(groups, finds.Select(f => f.Group)), new int[groups.Count]);
        foreach (var f in finds) many[f.Group]++;
        var there = shares.Count(s => s > 0);
        var largest = Array.IndexOf(shares, shares.Max());
        var range = groups.Select((g, i) =>
        {
            // Alone, it has everything from common to legendary, whatever it is.
            if (there < 2) return (From: Rarity.Common, To: Rarity.Legendary);
            var (from, to) = g.From <= g.To ? (g.From, g.To) : (g.To, g.From);
            // What is half of a pack can't all be great, or nothing would be.
            if (shares[i] > 0.5f) from = Rarity.Common; else if (shares[i] > 0.25f && from > Rarity.Uncommon) from = Rarity.Uncommon;
            // A pack can be all of the largest, and has one rare card in any case.
            if (i == largest && to < Rarity.Rare) to = Rarity.Rare;
            return (From: from, To: to);
        }).ToArray();

        var result = new Rarity[finds.Count];
        var (at, first) = (0f, true);
        foreach (var i in Enumerable.Range(0, finds.Count).OrderByDescending(i => (float)range[finds[i].Group].From + Math.Clamp(finds[i].Thrill, 0, 1) * (range[finds[i].Group].To - range[finds[i].Group].From)))
        {
            // Not how many were found counts, but how often they come.
            var g = finds[i].Group;
            var part = shares[g] / many[g];
            result[i] = first ? Rarity.Legendary : (Rarity)Math.Clamp((int)PrizeOdds.At(at + part / 2), (int)range[g].From, (int)range[g].To);
            (at, first) = (at + part, false);
        }
        return result;
    }

    /// <summary>The shares of those groups of which something was found. Together they are 1.</summary>
    public static float[] Shares(IReadOnlyList<PrizeGroup> groups, IEnumerable<int> found)
    {
        var there = found.ToHashSet();
        float[] shares = [.. groups.Select((g, i) => there.Contains(i) ? Math.Max(0.01f, g.Share) : 0)];
        var all = shares.Sum();
        return all > 0 ? [.. shares.Select(s => s / all)] : shares;
    }
}

/// <summary>Deals packs that keep the shares of a wish. One in ten can't be in each pack of five, so it remembers what is owed from one to the next.</summary>
public sealed class PackDealer
{
    private readonly int[] _group;
    private readonly float[] _shares, _owed;

    /// <param name="group">Of everything that can be won.</param>
    /// <param name="shares">Of each group, together 1.</param>
    public PackDealer(IReadOnlyList<int> group, IReadOnlyList<float> shares, Random chance)
    {
        (_group, _shares) = ([.. group], [.. shares]);
        _owed = [.. shares.Select(s => (chance.NextSingle() - 0.5f) * Math.Min(1, s * PrizeOdds.PackSize))];
    }

    /// <summary>As <see cref="PrizeOdds.Open"/>: five places in the list, the best one last. At most one of them is epic or legendary, if that can be had.</summary>
    public List<int> Open(IReadOnlyList<Rarity> rarity, Random chance, IReadOnlySet<int>? taken = null, PrizeLuck luck = PrizeLuck.Normal)
    {
        var slots = PrizeOdds.Slots(luck);
        var turns = Turns(Math.Min(PrizeOdds.PackSize, rarity.Count)).OrderBy(g => Members(g).Average(i => (int)rarity[i])).ToList();
        List<int> pack = [];
        var great = false;
        for (var k = turns.Count - 1; k >= 0; k--)
        {
            var slot = slots[k + slots.Length - turns.Count];
            var free = Members(turns[k]).Where(i => !pack.Contains(i)).ToList();
            var fresh = free.Where(i => taken?.Contains(i) != true).ToList();
            if (fresh.Count > 0) free = fresh;
            if (great && free.Where(i => rarity[i] < Rarity.Epic).ToList() is { Count: > 0 } plain) free = plain;
            var weight = Enumerable.Range(0, 5).Select(r => free.Any(i => (int)rarity[i] == r) ? slot[r] : 0).ToArray();
            var want = 0;
            if (weight.Sum() is > 0 and var sum) { var roll = chance.NextSingle() * sum; while (want < 4 && (weight[want] <= 0 || (roll -= weight[want]) >= 0)) want++; while (weight[want] <= 0) want--; }
            else
            {
                // Nothing of what this place holds: the nearest to it.
                var most = Array.IndexOf(slot, slot.Max());
                want = free.Select(i => (int)rarity[i]).MinBy(r => Math.Abs(r - most));
            }
            var fits = free.Where(i => (int)rarity[i] == want).ToList();
            pack.Add(fits[chance.Next(fits.Count)]);
            great |= want >= (int)Rarity.Epic;
        }
        return [.. pack.OrderBy(i => rarity[i])];
    }

    /// <summary>As <see cref="PrizeOdds.Some"/>, for a game with so many places. Every group is in it.</summary>
    public List<int> Some(IReadOnlyList<Rarity> rarity, int count, Random chance, IReadOnlySet<int>? taken = null, PrizeLuck luck = PrizeLuck.Normal)
    {
        count = Math.Min(count, rarity.Count);
        var many = new int[_shares.Length];
        for (var n = 0; n < count; n++)
        {
            var g = Enumerable.Range(0, many.Length).Where(g => many[g] < Members(g).Count()).MaxBy(g => many[g] == 0 ? 1000 + _shares[g] : _shares[g] * count - many[g]);
            many[g]++;
        }
        List<int> some = [];
        for (var g = 0; g < many.Length; g++)
        {
            List<int> of = [.. Members(g)];
            var gone = taken is null ? null : Enumerable.Range(0, of.Count).Where(i => taken.Contains(of[i])).ToHashSet();
            some.AddRange(PrizeOdds.Some([.. of.Select(i => rarity[i])], many[g], chance, gone, luck).Select(i => of[i]));
        }
        return [.. some.OrderBy(i => rarity[i])];
    }

    private IEnumerable<int> Members(int g) => Enumerable.Range(0, _group.Length).Where(i => _group[i] == g);

    /// <summary>Which group each card of the next pack is from.</summary>
    private List<int> Turns(int count)
    {
        List<int> turns = [];
        for (var g = 0; g < _owed.Length; g++) _owed[g] = Math.Clamp(_owed[g] + _shares[g] * count, -PrizeOdds.PackSize, PrizeOdds.PackSize * 2);
        while (turns.Count < count)
        {
            var next = Enumerable.Range(0, _owed.Length).Where(g => turns.Count(t => t == g) < Members(g).Count()).MaxBy(g => _owed[g]);
            _owed[next]--;
            turns.Add(next);
        }
        return turns;
    }
}
