namespace VibeCast.Core;

/// <summary>What happens from the shelf to the film: one leaves the store, everybody sits down in the viewing room, the film goes into its player, and the television goes on. After the film the television goes off.</summary>
public enum StoreAct { Leave, Sit, Insert, Watch, Over }

/// <summary>When each part of it begins and how long it takes, in seconds. The same for everybody in a party, so that they see it together.</summary>
/// <param name="Medium">What the film is on.</param>
/// <param name="People">How many characters there are. Nobody has one without a party.</param>
public sealed record StoreShow(StoreMedium Medium, int People)
{
    /// <summary>What somebody who chose a film says about where they are, in <see cref="Browsing.Place"/>.</summary>
    public const string Place = "show";

    /// <summary>How long one is on the way out of the store, and how long the player reads before the film opens.</summary>
    public const float Leave = 0.55f, Reads = 0.1f;
    /// <summary>How long the film plays on the television before the view moves in, and how long that takes.</summary>
    public const float Stays = 1.3f, Moves = 1.9f;
    public float Sit => People > 0 ? 2.5f : 1.5f;
    public float Insert => Medium == StoreMedium.Vhs ? 3.2f : 3.5f;
    /// <summary>All is in the player, so the film can open. From here on they only wait for it.</summary>
    public float Whole => Leave + Sit + Insert + Reads;

    /// <summary>What happens then, and for how long it has. The last act goes on until the film is there.</summary>
    public (StoreAct Act, float For) At(float seconds)
    {
        foreach (var (act, takes) in new[] { (StoreAct.Leave, Leave), (StoreAct.Sit, Sit), (StoreAct.Insert, Insert) })
            if (seconds < takes) return (act, Math.Max(0, seconds)); else seconds -= takes;
        return (StoreAct.Watch, seconds);
    }

    /// <summary>After the film: the view moves back out of the television, which goes off, and one goes to the player. Then all goes back into the box, faster than it came out.</summary>
    public const float Lands = 0.70f, Over = 1.55f, Faster = 2.2f;
    /// <summary>How long that takes.</summary>
    public float Home => Over + Insert / Faster;

    /// <summary>What happens then. The film comes out of its player as it went in, but backwards.</summary>
    public (StoreAct Act, float For) Back(float seconds) => seconds < Over ? (StoreAct.Over, Math.Max(0, seconds)) : (StoreAct.Insert, Math.Max(0, Insert - (seconds - Over) * Faster));
    /// <summary>When something is undone that happened this long after the film was taken in the hand.</summary>
    public float Undone(float insert) => Over + (Insert - insert) / Faster;

    /// <summary>Somebody who hears of it this late only joins when enough of it is left. In ms of the server.</summary>
    public bool Joins(long since, long now) => (now - since) / 1000f < Whole - 1.2f;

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
