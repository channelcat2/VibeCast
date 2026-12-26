using System.IO;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>All crane machines side by side, filled with what somebody plays for. One walks along them, chooses one, and has some tries at it.</summary>
internal sealed class FairCranes(MainWindow window, IReadOnlyList<CranePrize> prizes, int at) : CranePage(window, [.. CraneLook.All.Select(l => l.Kind)], prizes, true, 0.2f, at, false)
{
    public const int Most = 5;
    private int _begun;
    public required Func<CranePrize, CancellationToken, Task<byte[]?>> Cover { get; init; }
    public required Action<CranePrize> Caught { get; init; }
    public Action? Turned { get; init; }
    /// <summary>Whose turn it is, or null.</summary>
    public string? Player { get; init; }
    public int Left => Math.Max(0, Most - _begun);
    public CraneKind Kind => Kinds[At];
    public bool Playing => Plays;

    protected override int? Tries => Most;
    protected override string? Standing => string.Join("  ·  ", new[] { Player, Plays ? new string('●', Left) + new string('○', Most - Left) + (Left == 1 ? "  1 try left" : $"  {Left} tries left") : $"Choose a machine, {Most} tries" }.OfType<string>());
    protected override void OnBegan() { _begun++; Turned?.Invoke(); }
    protected override void OnPlayed(IReadOnlyList<CranePrize> got) { foreach (var g in got) Caught(g); Turned?.Invoke(); }
    protected override void OnShows(CranePrize prize) => Caught(prize);
    protected override void OnEnded() { if (Window.Page == this) Window.CloseScreen(); }
    /// <summary>Another machine can be chosen until the first try. After that the tries belong to this one.</summary>
    protected override bool Leave() { if (_begun > 0) return false; Play(false); return true; }

    protected override async Task<BitmapSource?> Front(CranePrize prize)
    {
        if (await Task.Run(() => Cover(prize, End), End) is not { Length: > 0 } bytes) return null;
        return await Task.Run(() =>
        {
            var b = new BitmapImage();
            b.BeginInit();
            (b.StreamSource, b.CacheOption, b.DecodePixelWidth) = (new MemoryStream(bytes), BitmapCacheOption.OnLoad, CranePainter.CoverWide);
            b.EndInit();
            b.Freeze();
            return (BitmapSource)b;
        });
    }
}
