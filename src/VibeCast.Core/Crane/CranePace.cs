namespace VibeCast.Core;

/// <summary>
/// How finely the crane machines are drawn, so that every picture of the screen gets a new one. A graphics card with little to do runs slowly to save power, and
/// the same picture takes it several times as long then. So how long one takes is no reason to draw less by itself: only pictures that keep coming too late are.
/// That also gives the card the time to speed up. When all goes well, it tries more again.
/// </summary>
public sealed class CranePace(int start = 0)
{
    /// <summary>The size as a share of the window, and the layers of fur.</summary>
    public static readonly (float Size, int Layers)[] Levels = [(1, 14), (1, 11), (1, 8), (0.84f, 8), (0.71f, 8), (0.59f, 8), (0.50f, 8), (0.45f, 8)];
    /// <summary>What is used now, as a place in <see cref="Levels"/>: 0 is the finest.</summary>
    public int Level { get; private set; } = Math.Clamp(start, 0, Levels.Length - 1);
    public float Size => Levels[Level].Size;
    public int Layers => Levels[Level].Layers;

    private readonly int[] _failed = new int[Levels.Length]; // How often it was too much, for each level.
    private double _share, _bad, _good, _since;
    private const double Settles = 0.4; // The first ones after a change say nothing.

    /// <summary>One more picture is on the screen. True when the next one is drawn at another level.</summary>
    /// <param name="gone">Seconds since the one before.</param>
    /// <param name="late">At least one picture of the screen got no new one.</param>
    /// <param name="took">What the card took for it, as a share of the time there is.</param>
    /// <param name="calm">Nobody is steering, so this is a good moment to try more.</param>
    public bool Shown(double gone, bool late, double took, bool calm)
    {
        if (gone is <= 0 or > 0.25) return false; // Something else held it up.
        _since += gone;
        if (_since < Settles) return false;
        _share += ((late ? 1 : 0) - _share) * Math.Min(1, gone / 0.3);
        // When the card takes less than half of the time, others make them late, and drawing less would not help.
        _bad = _share > 0.2 && took > 0.5 ? _bad + gone : Math.Max(0, _bad - gone * 0.5);
        _good = _share < 0.02 ? _good + gone : 0;
        if (Level < Levels.Length - 1 && _bad > (took > 2 ? 0.25 : 0.7))
        {
            // Far too much: at once to what may fit, instead of step by step.
            var to = Level;
            do _failed[to++]++; while (to < Levels.Length - 1 && took * Cost(to) / Cost(Level) > 1.2);
            return Go(to);
        }
        // Each time it was too much there it waits longer, and after three times it lets it be.
        if (Level > 0 && calm && _failed[Level - 1] < 3 && _good > (_failed[Level - 1] == 0 ? 2 : 15 * _failed[Level - 1])) return Go(Level - 1);
        return false;
    }
    private static double Cost(int level) => Levels[level].Size * Levels[level].Size * (0.5 + Levels[level].Layers / 28.0);
    private bool Go(int to) { (Level, _share, _bad, _good, _since) = (to, 0, 0, 0, 0); return true; }
    /// <summary>Somebody comes back. The card may have more time now, so what failed counts no more.</summary>
    public void Again() { (_share, _bad, _good, _since) = (0, 0, 0, 0); Array.Clear(_failed); }
}
