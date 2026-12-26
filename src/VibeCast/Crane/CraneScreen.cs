using System.IO;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast;

/// <summary>A page with one crane machine that somebody else filled, see <see cref="CraneSetup"/>.</summary>
internal sealed class CraneScreen(MainWindow window, CraneSetup setup) : CranePage(window, [setup.Kind], setup.Prizes, setup.Picture is not null, setup.Help, 0, true)
{
    private int _begun;

    protected override int? Tries => setup.Tries;
    protected override string? Standing
    {
        get
        {
            var left = setup.Tries is { } most ? Math.Max(0, most - _begun) : (int?)null;
            var words = new[] { setup.Player?.Invoke() is { Length: > 0 } who ? $"{who}'s turn" : null, left switch { null => null, 1 => "1 try left", { } n => $"{n} tries left" } }.OfType<string>().ToList();
            return words.Count == 0 ? null : string.Join("  ·  ", words);
        }
    }

    protected override void OnBegan() => _begun++;
    protected override void OnPlayed(IReadOnlyList<CranePrize> got) => setup.Played?.Invoke(got);
    protected override void OnShows(CranePrize prize) => setup.Shows?.Invoke(prize);
    protected override void OnWon(CranePrize prize) => setup.Won?.Invoke(prize);
    protected override void OnEnded() => setup.Ended?.Invoke();

    protected override async Task<BitmapSource?> Front(CranePrize prize)
    {
        if (setup.Picture is not { } get || await Task.Run(() => get(prize, End), End) is not { Length: > 0 } bytes) return null;
        return await Task.Run(() =>
        {
            var b = new BitmapImage();
            b.BeginInit();
            // No larger than it can be seen, whatever comes.
            (b.StreamSource, b.CacheOption, b.DecodePixelWidth) = (new MemoryStream(bytes), BitmapCacheOption.OnLoad, CranePainter.CoverWide);
            b.EndInit();
            b.Freeze();
            return (BitmapSource)b;
        });
    }
}
