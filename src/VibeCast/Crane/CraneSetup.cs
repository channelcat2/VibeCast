using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// One crane machine and what is in it, for anybody who wants somebody to play for something:
/// <code>
/// window.Open(new CraneScreen(window, new CraneSetup(CraneKind.Bridge, prizes)
/// {
///     Picture = (prize, ct) => images.Poster(prize.Id, ct),
///     Won = prize => Watch(prize.Id),
/// }));
/// </code>
/// All of its events come on the thread of the pages.
/// </summary>
/// <param name="Prizes">What can be won. From one to some 40. A machine that needs more of them to be full uses each several times, one with room for few takes the next ones when some are won.</param>
internal sealed record CraneSetup(CraneKind Kind, IReadOnlyList<CranePrize> Prizes)
{
    /// <summary>The picture of a prize, as the bytes of a JPEG or PNG file, upright like a poster. Null when there is none: then its title is painted on the box. Asked on any thread.</summary>
    public Func<CranePrize, CancellationToken, Task<byte[]?>>? Picture { get; init; }
    /// <summary>A prize fell into the chute, and was shown for a moment. The page stays open: whoever opened it closes it, or goes on.</summary>
    public Action<CranePrize>? Won { get; init; }
    /// <summary>A prize fell into the chute and begins to be held up. That can be before the try has ended, so whoever lets people leave early counts it from here.</summary>
    public Action<CranePrize>? Shows { get; init; }
    /// <summary>A try has ended, with what was won in it. It comes before <see cref="Won"/>.</summary>
    public Action<IReadOnlyList<CranePrize>>? Played { get; init; }
    /// <summary>How many tries there are, or null for as many as one likes. After the last one <see cref="Ended"/> is called.</summary>
    public int? Tries { get; init; }
    public Action? Ended { get; init; }
    /// <summary>From 0 for a machine as it stands in an arcade to 1 for one where hardly anybody goes away with nothing. It also gets easier by itself with each try that wins nothing.</summary>
    public float Help { get; init; } = 0.35f;
    /// <summary>Whose turn it is, for a group. Asked before each try.</summary>
    public Func<string?>? Player { get; init; }
}
