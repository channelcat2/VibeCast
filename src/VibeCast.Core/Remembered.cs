namespace VibeCast.Core;

/// <summary>
/// Keeps things by a key and gives each an id that stays the same. When there are too many, those that were not kept anew for the longest time go. What is
/// kept for good never goes and doesn't count, so that a long list of it can't push out the others.
/// </summary>
public sealed class Remembered<T>(int most) where T : notnull
{
    private sealed record One(string Key, string Id, LinkedListNode<string>? Place) { public T? Is { get; set; } }
    private readonly Dictionary<string, One> _byKey = [], _byId = [];
    private readonly LinkedList<string> _order = new();
    private int _last;

    /// <param name="make">Gets the id.</param>
    /// <param name="good">Kept for good.</param>
    public T Keep(string key, Func<string, T> make, bool good = false)
    {
        if (_byKey.TryGetValue(key, out var one))
        {
            if (one.Place is { } place) { _order.Remove(place); _order.AddLast(place); }
        }
        else
        {
            one = new(key, $"v{++_last}", good ? null : _order.AddLast(key));
            (_byKey[key], _byId[one.Id]) = (one, one);
            if (_order.Count > most && _order.First is { } old)
            {
                _order.RemoveFirst();
                if (_byKey.Remove(old.Value, out var gone)) _byId.Remove(gone.Id);
            }
        }
        return one.Is = make(one.Id);
    }

    public bool TryGetValue(string id, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T it)
    {
        if (_byId.TryGetValue(id, out var one) && one.Is is { } there) { it = there; return true; }
        it = default;
        return false;
    }
}
