using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// Which controller it really is, where somebody said so in the settings. An adapter pretends to be a controller of its own, whatever is paired with it.
/// Since version 5.
/// </summary>
public static class PadLooks
{
    private static volatile Dictionary<string, PadStyle> _chosen = [];

    /// <summary>On the interface thread.</summary>
    public static event Action? Changed;

    /// <param name="kind">SDL's GUID of it, in capital hex digits.</param>
    /// <param name="own">What it says it is.</param>
    public static PadStyle Of(string kind, PadStyle own) => _chosen.TryGetValue(kind, out var s) ? s : own;
    public static bool Chosen(string kind) => _chosen.ContainsKey(kind);

    internal static void Set(Dictionary<string, PadStyle> chosen)
    {
        _chosen = new(chosen);
        Changed?.Invoke();
    }
}
