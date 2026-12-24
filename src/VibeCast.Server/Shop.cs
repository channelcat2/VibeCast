using VibeCast.Core;

namespace VibeCast.Server;

/// <summary>
/// The video store of one party. Its host's VibeCast is asked for the shelves and for posters when somebody wants to see them, and each is kept for the
/// others, as long as the party has the same host. What is in it is between the VibeCasts.
/// </summary>
internal sealed class Shop
{
    private const long Room = 64 << 20;
    private const int MostWaited = 600;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, byte[]> _all = [];
    private readonly Queue<string> _order = []; // The posters, the oldest first.
    private readonly Dictionary<string, (TaskCompletionSource<byte[]?> Comes, long Asked)> _asked = [];
    private long _used;

    /// <summary>What the host brought. Empty when there is none, which is also worth knowing.</summary>
    public void Put(string name, byte[] what)
    {
        lock (_gate)
        {
            // The same shelves again, as after a start of the host's VibeCast. The posters are still right.
            if (name == StoreShare.Stock && _all.TryGetValue(name, out var had) && had.AsSpan().SequenceEqual(what)) { }
            // Other shelves may have other titles under the same numbers.
            else if (name == StoreShare.Stock) { foreach (var p in _order) _all.Remove(p); _order.Clear(); _used = 0; }
            else if (!_all.ContainsKey(name))
            {
                while (_used + what.Length > Room && _order.TryDequeue(out var old)) if (_all.Remove(old, out var was)) _used -= was.Length;
                _order.Enqueue(name);
                _used += what.Length;
            }
            else _used += what.Length - _all[name].Length;
            _all[name] = what;
            if (_asked.Remove(name, out var a)) a.Comes.TrySetResult(what);
        }
    }

    /// <summary>What is here, or what the host brings within that time. Null when nothing comes.</summary>
    /// <param name="ask">Asks the host. Only for the first who wants it, and again when nothing came for a while.</param>
    public async Task<byte[]?> Get(string name, Action ask, TimeSpan most, CancellationToken ct)
    {
        Task<byte[]?> comes;
        var first = false;
        lock (_gate)
        {
            if (_all.TryGetValue(name, out var here)) return here;
            var now = Environment.TickCount64;
            if (!_asked.TryGetValue(name, out var a))
            {
                if (_asked.Count >= MostWaited) foreach (var old in _asked.Where(o => now - o.Value.Asked > 60_000).Select(o => o.Key).ToList()) _asked.Remove(old);
                if (_asked.Count >= MostWaited) return null;
                (a, first) = ((new(TaskCreationOptions.RunContinuationsAsynchronously), now), true);
                _asked[name] = a;
            }
            else if (now - a.Asked > 10_000) { first = true; _asked[name] = a with { Asked = now }; }
            comes = a.Comes.Task;
        }
        if (first) ask();
        try { return await comes.WaitAsync(most, ct); }
        catch (TimeoutException) { return null; }
    }
}
