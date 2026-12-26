using System.Collections.Concurrent;
using System.Numerics;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A picture for the graphics card that is loaded when something shows it.</summary>
/// <param name="load">Gives <see cref="FairPainter.Wide"/> by <see cref="FairPainter.High"/> points of blue, green, red and cover.</param>
internal sealed class FairPicture(Func<CancellationToken, Task<byte[]?>> load) { public Task<byte[]?> LoadAsync(CancellationToken ct) => load(ct); }

/// <summary>Something that can be won: a film, a series or a video.</summary>
internal sealed class Prize
{
    /// <summary>Stays the same for the same title.</summary>
    public required string Key { get; init; }
    public required string Name { get; init; }
    /// <summary>Such as "Film · 1995 · Crime".</summary>
    public string Detail { get; init; } = "";
    /// <summary>Why it is among them, when somebody said it.</summary>
    public string Why { get; init; } = "";
    /// <summary>What makes it as rare as it is.</summary>
    public string Reason { get; set; } = "";
    /// <summary>The app or service it is in, or empty.</summary>
    public string App { get; init; } = "";
    /// <summary>By which another VibeCast finds the same one, or empty.</summary>
    public string Code { get; init; } = "";
    public CraneKindOf Kind { get; init; }
    public int? Year { get; init; }
    /// <summary>What it is about. Empty when that isn't known here.</summary>
    public string Story { get; init; } = "";
    /// <summary>Whom to thank for the story.</summary>
    public string Credit { get; init; } = "";
    /// <summary>What others think of it. It may have to be looked up, so it is asked for only while somebody looks at this one.</summary>
    public Func<CancellationToken, Task<string?>>? Rating { get; init; }
    /// <summary>Such as "2 h 5 min · Crime · Drama", for the back of its case.</summary>
    public string Line { get; init; } = "";
    public Rarity Rarity { get; set; }
    /// <summary>The part of the wish it belongs to, where it comes in what the assistant chose, and what that said about it.</summary>
    public int Group { get; set; }
    public int Place { get; set; }
    public string Note { get; set; } = "";
    public Vector3 Colour { get; init; } = new(0.3f, 0.3f, 0.5f);
    /// <summary>Its number in Discover, or -1 for a video or game.</summary>
    public int Title { get; init; } = -1;
    public Pick? Video { get; init; }
    /// <summary>Plays the video or starts the game. It is kept from when it was found, so that it works however much was looked for since.</summary>
    public Func<Task<string?>>? Start { get; init; }
    public required FairPicture Picture { get; init; }
    /// <summary>The same for a piece of the wheel, which shows only the middle of it.</summary>
    public FairPicture? Middle { get; init; }
    /// <summary>The sign of its app or its console. Null when it isn't in any one place.</summary>
    public FairMark? Mark { get; init; }
    /// <summary>A picture for the page.</summary>
    public required Func<CancellationToken, Task<BitmapSource?>> Poster { get; init; }
    /// <summary>The front of a game's box as it is, for its case in a machine. Null for everything whose picture is a poster.</summary>
    public Func<CancellationToken, Task<byte[]?>>? Box { get; init; }
    public static string Called(Rarity r) => r.ToString();
}

/// <summary>Which picture is in which slot of the painter. The one that was not shown for the longest time makes room. Belongs to the painter's thread.</summary>
internal sealed class FairShelf : IDisposable
{
    private sealed class Slot { public FairPicture? Of; public long Used; public float Seen; public bool There; public CancellationTokenSource? Loads; }
    private readonly Slot[] _slots = [.. Enumerable.Range(0, FairPainter.Slots).Select(_ => new Slot())];
    private readonly Dictionary<FairPicture, int> _where = [];
    private readonly ConcurrentQueue<(FairPicture Of, byte[]? Pixels)> _came = new();
    private long _now;
    public int There => _slots.Count(s => s.There);

    public (int Slot, float Seen) Of(FairPicture p)
    {
        if (_where.TryGetValue(p, out var i)) { _slots[i].Used = _now; return _slots[i].There ? (i, _slots[i].Seen) : (-1, 0); }
        var free = -1;
        for (var k = 0; k < _slots.Length; k++) if (_slots[k].Used < _now - 1 && (free < 0 || _slots[k].Of is null || _slots[k].Used < _slots[free].Used)) { free = k; if (_slots[k].Of is null) break; }
        if (free < 0) return (-1, 0);
        var s = _slots[free];
        s.Loads?.Cancel();
        if (s.Of is { } old) _where.Remove(old);
        (s.Of, s.Used, s.Seen, s.There, s.Loads) = (p, _now, 0, false, new());
        _where[p] = free;
        _ = Load(p, s.Loads.Token);
        return (-1, 0);
    }

    private async Task Load(FairPicture p, CancellationToken ct)
    {
        byte[]? pixels = null;
        try { pixels = await Task.Run(() => p.LoadAsync(ct), ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (Errors.IsNetwork(e) || e is InvalidOperationException or NotSupportedException or System.IO.IOException) { }
        _came.Enqueue((p, pixels));
    }

    public void Step(FairPainter painter, float dt)
    {
        _now++;
        for (var n = 0; n < 2 && _came.TryDequeue(out var c); n++)
            if (c.Pixels is not null && _where.TryGetValue(c.Of, out var i)) { painter.Put(i, c.Pixels); _slots[i].There = true; }
        foreach (var s in _slots) if (s.There) s.Seen = Math.Min(1, s.Seen + dt * 3);
    }

    public void Dispose() { foreach (var s in _slots) s.Loads?.Cancel(); }
}
