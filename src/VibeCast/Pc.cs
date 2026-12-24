namespace VibeCast;

/// <summary>What a PC has of memory, and how much of it VibeCast may keep for being quick, see Lean.</summary>
/// <param name="Memory">Of the PC, in megabytes.</param>
/// <param name="Promised">The part of all that Windows can promise to programs that it has promised, from 0 to 1. Once it is all of it, programs crash.</param>
internal readonly record struct Pc(long Memory, double Promised)
{
    public bool Tight => Memory < 10_000 || Promised > 0.8;
    public bool Roomy => Memory > 30_000 && Promised < 0.6;

    /// <summary>For the pictures of films in memory, of each of the two kinds. All of them are on the disk as well.</summary>
    public long Pictures => (Tight ? 96L : Roomy ? 512 : 256) << 20;

    /// <summary>So much that .NET only keeps is worth that everything stands still for a moment, about 40 ms.</summary>
    public long Worth => (Tight ? 32L : Roomy ? 512 : 64) << 20;

    /// <summary>How many apps stay open behind the others, and how long the ones after those do. They open again at the same page, only not at once.</summary>
    public (int Kept, TimeSpan Others, TimeSpan All) Apps => Tight ? (1, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(20))
        : Roomy ? (int.MaxValue, TimeSpan.MaxValue, TimeSpan.MaxValue) : (2, TimeSpan.FromMinutes(20), TimeSpan.FromHours(2));

    /// <param name="open">The apps in the background, and how long ago each was left.</param>
    /// <returns>Those to close.</returns>
    public List<string> Old(IEnumerable<(string Id, TimeSpan Left)> open)
    {
        var (kept, others, all) = Apps;
        return [.. open.OrderBy(o => o.Left).Where((o, i) => o.Left > (i < kept ? all : others)).Select(o => o.Id)];
    }
}
