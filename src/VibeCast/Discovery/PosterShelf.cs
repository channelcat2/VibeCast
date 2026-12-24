using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// Which posters are on the graphics card. It is told what can be seen, has the pictures fetched and made ready beside, and lets go of those that nobody has
/// looked at for the longest time. The thread that draws uses it.
/// </summary>
internal sealed class PosterShelf(int most, Func<int, bool, CancellationToken, Task<BitmapSource?>> load) : IPictures, IDisposable
{
    /// <summary>How many are fetched and made ready at the same time.</summary>
    private const int Together = 10;
    private sealed class Slots(int count)
    {
        public readonly int[] Title = [.. Enumerable.Repeat(-1, count)];
        public readonly long[] Used = new long[count];
        public readonly float[] Shows = new float[count];
    }
    private readonly Slots _small = new(SpacePainter.SmallSlots), _large = new(SpacePainter.LargeSlots);
    private readonly int[] _smallOf = [.. Enumerable.Repeat(-1, most)], _largeOf = [.. Enumerable.Repeat(-1, most)];
    private readonly ConcurrentQueue<PosterPixels> _ready = new();
    private readonly ConcurrentDictionary<(int, bool), byte> _coming = new();
    /// <summary>Those without a picture, with when to ask again.</summary>
    private readonly ConcurrentDictionary<(int, bool), long> _none = new();
    private readonly ConcurrentDictionary<(int, bool), int> _tries = new();
    private readonly CancellationTokenSource _stop = new();
    private int _busy;
    private long _turn;

    public int Coming => _coming.Count;
    public int There => _small.Title.Count(t => t >= 0);

    public PictureSlots Of(int title)
    {
        var (s, l) = (_smallOf[title], _largeOf[title]);
        return new(Math.Max(s, 0), Math.Max(l, 0), s < 0 ? 0 : _small.Shows[s], l < 0 ? 0 : _large.Shows[l]);
    }

    /// <summary>For each picture that is drawn: puts what is ready on the graphics card, and fetches what is wanted most.</summary>
    public void Step(SpacePainter painter, List<Wanted> wants, float gone)
    {
        _turn++;
        for (int put = 0; put < 6 && _ready.TryDequeue(out var p);)
        {
            _coming.TryRemove((p.Title, p.Large), out _);
            var (slots, of) = p.Large ? (_large, _largeOf) : (_small, _smallOf);
            if (of[p.Title] >= 0) continue;
            var slot = 0;
            for (var i = 0; i < slots.Title.Length; i++)
            {
                if (slots.Title[i] < 0) { slot = i; break; }
                if (slots.Used[i] < slots.Used[slot]) slot = i;
            }
            // Everything on the shelf is being looked at.
            if (slots.Title[slot] >= 0 && slots.Used[slot] >= _turn - 1) continue;
            if (slots.Title[slot] is var old and >= 0) of[old] = -1;
            painter.Put(p, slot);
            (slots.Title[slot], slots.Used[slot], slots.Shows[slot], of[p.Title]) = (p.Title, _turn, 0, slot);
            put += p.Large ? 4 : 1;
        }
        foreach (var w in wants)
        {
            var slot = (w.Large ? _largeOf : _smallOf)[w.Title];
            if (slot < 0) continue;
            var slots = w.Large ? _large : _small;
            slots.Used[slot] = _turn;
            slots.Shows[slot] = MathF.Min(1, slots.Shows[slot] + gone / 0.35f);
        }
        if (_turn % 6 != 1 || _stop.IsCancellationRequested) return;
        var free = Together - Volatile.Read(ref _busy);
        if (free <= 0) return;
        var now = Environment.TickCount64;
        foreach (var w in wants.Where(w => (w.Large ? _largeOf : _smallOf)[w.Title] < 0 && !_coming.ContainsKey((w.Title, w.Large)) && !(_none.TryGetValue((w.Title, w.Large), out var until) && until > now))
                     .OrderByDescending(w => w.Large ? w.Weight * 0.3f : w.Weight).Take(free))
        {
            _coming[(w.Title, w.Large)] = 0;
            Interlocked.Increment(ref _busy);
            _ = Fetch(w.Title, w.Large);
        }
    }

    private async Task Fetch(int title, bool large)
    {
        try
        {
            var picture = await Task.Run(() => load(title, large, _stop.Token)).ConfigureAwait(false);
            if (picture is not null) { _ready.Enqueue(await Task.Run(() => PosterPixels.From(picture, title, large)).ConfigureAwait(false)); return; }
        }
        catch (Exception e) when (e is OperationCanceledException or ArgumentException or NotSupportedException or System.IO.IOException or System.Runtime.InteropServices.COMException) { }
        finally { Interlocked.Decrement(ref _busy); }
        // Twice more, two minutes apart, and then no more while the page is open.
        var tries = _tries.AddOrUpdate((title, large), 1, (_, n) => n + 1);
        _none[(title, large)] = tries > 2 ? long.MaxValue : Environment.TickCount64 + 120_000;
        _coming.TryRemove((title, large), out _);
    }

    public void Dispose() => _stop.Cancel();
}
