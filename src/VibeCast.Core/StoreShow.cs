namespace VibeCast.Core;

/// <summary>What happens from the shelf to the film: one leaves the store, everybody sits down in the viewing room, the film goes into its player, and the television goes on.</summary>
public enum StoreAct { Leave, Sit, Insert, Watch }

/// <summary>When each part of it begins and how long it takes, in seconds. The same for everybody in a party, so that they see it together.</summary>
/// <param name="Medium">What the film is on.</param>
/// <param name="People">How many characters there are. Nobody has one without a party.</param>
public sealed record StoreShow(StoreMedium Medium, int People)
{
    /// <summary>What somebody who chose a film says about where they are, in <see cref="Browsing.Place"/>.</summary>
    public const string Place = "show";

    public const float Leave = 0.55f, Watch = 2.7f;
    public float Sit => People > 0 ? 2.5f : 1.5f;
    public float Insert => Medium == StoreMedium.Vhs ? 3.2f : 3.5f;
    /// <summary>The picture of the television fills the screen. From here on it only waits for the film.</summary>
    public float Whole => Leave + Sit + Insert + Watch;

    /// <summary>What happens then, and for how long it has. The last act goes on until the film is there.</summary>
    public (StoreAct Act, float For) At(float seconds)
    {
        foreach (var (act, takes) in new[] { (StoreAct.Leave, Leave), (StoreAct.Sit, Sit), (StoreAct.Insert, Insert) })
            if (seconds < takes) return (act, Math.Max(0, seconds)); else seconds -= takes;
        return (StoreAct.Watch, seconds);
    }

    /// <summary>Somebody who hears of it this late only joins when enough of it is left. In ms of the server.</summary>
    public bool Joins(long since, long now) => (now - since) / 1000f < Whole - 1;

    /// <summary>Where they sit: beside each other in the middle of the room, and in two rows when there are many. From the middle to the right, and from the front row to the back.</summary>
    public static (float Right, float Back) Seat(int which, int of)
    {
        const int row = 6;
        var front = of <= row ? of : (of + 1) / 2;
        var (here, i) = which < front ? (front, which) : (of - front, which - front);
        var step = Math.Min(0.86f, 4.6f / Math.Max(1, here));
        var right = (i - (here - 1) / 2f) * step;
        // In a slight curve around the television.
        return (right, (which < front ? 0 : 1.15f) - right * right * 0.07f);
    }
}
