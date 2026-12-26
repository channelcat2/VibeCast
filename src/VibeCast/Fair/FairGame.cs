using VibeCast.Core;

namespace VibeCast;

/// <summary>One way to win something in Play for it.</summary>
/// <param name="Mark">On a 24 by 24 square.</param>
/// <param name="Tries">How many there are, each with this drawing and this name.</param>
/// <param name="Places">How many prizes hang in it.</param>
internal sealed record FairGame(string Id, string Name, string About, string Mark, (int Many, string Mark, string One, string More) Tries, int Needs, int Places, Func<IReadOnlyList<Prize>, FairScene>? Begin)
{
    private const string
        CardShape = "M7 2.5h10a2 2 0 0 1 2 2v15a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2v-15a2 2 0 0 1 2-2zM12 7.600l1.300 2.800 3 .4-2.200 2.100.55 3-2.650-1.450-2.650 1.450.55-3L7.700 10.800l3-.4z",
        DartShape = "M17.300 1.200l1 3.500 4.500 1-4.300 4.300-3.300-.4-5.600 5.600.9 1.900-1.900 1.900-1.900-.5-4.800 4.300-.5-.5 4.300-4.800-.5-1.900 1.900-1.900 1.900.9 5.600-5.600-.4-3.300z",
        BallShape = "M12 3a9 9 0 1 1 0 18 9 9 0 0 1 0-18zM6.200 7.400c2.300 2.600 2.300 6.600 0 9.200l1.200 1c2.900-3.200 2.900-8 0-11.200zM17.800 7.400c-2.300 2.600-2.300 6.600 0 9.200l-1.200 1c-2.900-3.200-2.900-8 0-11.200z",
        DiscShape = "M12 3a9 9 0 1 1 0 18 9 9 0 0 1 0-18zM12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z",
        HammerShape = "M7 3h10a1.500 1.500 0 0 1 1.500 1.500v5A1.500 1.500 0 0 1 17 11h-3.600v10a1.400 1.400 0 0 1-2.800 0V11H7a1.500 1.500 0 0 1-1.500-1.500v-5A1.500 1.500 0 0 1 7 3z",
        SpinShape = "M12 3.500a8.500 8.500 0 0 1 7.600 4.700L21.800 7v6.200h-6.200l1.900-2A5.800 5.800 0 1 0 17.300 14.500l2.500 1.100A8.500 8.500 0 1 1 12 3.500z";

    public static readonly FairGame[] All =
    [
        new("packs", "Rip a pack", "Tear a card pack open and turn the cards. Five prizes, from common to legendary.", CardShape, (PrizeOdds.PackSize, CardShape, "card", "cards"), 1, 0, null),
        new("crane", "Crane games", "Choose one of the real machines, then grab what you can.", ArcadeScreen.Shape, (FairCranes.Most, ArcadeScreen.Shape, "try", "tries"), 5, 24, null),
        new("darts", "Balloon darts", "Pop a balloon to win what is on it. The rare ones never hold still.", "M12 2.500a6 6.800 0 0 1 1.200 13.500l.8 1.500h-4l.8-1.500A6 6.800 0 0 1 12 2.500zM11.400 18.200h1.200V22h-1.200z", (3, DartShape, "dart", "darts"), 6, 15, p => new DartScene(p)),
        new("bottles", "Bottle toss", "Knock down a stack to win what hangs above it.", "M10.200 2h3.600v5l2 3.200V21a1 1 0 0 1-1 1H9.200a1 1 0 0 1-1-1V10.200l2-3.200z", (5, BallShape, "ball", "balls"), 3, 3, p => new BottleScene(p)),
        new("wheel", "Prize wheel", "Press when the lamps are full, and let it spin.", "M12 2a10 10 0 1 1 0 20 10 10 0 0 1 0-20zM12.900 4.500v5.300l4.600-2.700a8 8 0 0 0-4.600-2.600zM6.500 7.100l4.600 2.700V4.500a8 8 0 0 0-4.600 2.600zM5.600 15.300l4.600-2.700-4.600-2.700a8 8 0 0 0 0 5.400zM11.100 19.500v-5.300l-4.600 2.700a8 8 0 0 0 4.600 2.600zM17.500 16.900l-4.600-2.700v5.300a8 8 0 0 0 4.600-2.600zM18.400 9.900l-4.600 2.700 4.600 2.700a8 8 0 0 0 0-5.400z", (1, SpinShape, "spin", "spins"), 4, 12, p => new WheelScene(p)),
        new("drop", "Prize drop", "Let the discs fall through the pegs onto a prize.", "M12 2.500a2.500 2.500 0 1 1 0 5 2.500 2.500 0 0 1 0-5zM6 9.500a1.400 1.400 0 1 1 0 2.800 1.400 1.400 0 0 1 0-2.800zM18 9.500a1.400 1.400 0 1 1 0 2.800 1.400 1.400 0 0 1 0-2.800zM12 12a1.400 1.400 0 1 1 0 2.800A1.400 1.400 0 0 1 12 12zM3 16.500h2V20h3.500v-3.500h2V20h3v-3.500h2V20H19v-3.500h2V22H3z", (3, DiscShape, "disc", "discs"), 4, 9, p => new DropScene(p)),
        new("striker", "High striker", "Hit in the green and ring the bell for the best prize.", "M12 1.500a2.600 2.600 0 0 1 2.600 2.600H9.400A2.600 2.600 0 0 1 12 1.500zM10.600 5.200h2.800v12h-2.800zM7 18.400h10V22H7z", (3, HammerShape, "swing", "swings"), 4, 6, p => new StrikerScene(p)),
    ];
}
