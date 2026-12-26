using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace VibeCast;

/// <summary>
/// How the large cards look that stand in the Discover row of the home page. An app gets one there with a line in <see cref="MainWindow.DoorApps"/>
/// and a line here. Its pictures are tiles/&lt;id&gt;-door.jpg and, for what stands in front, tiles/&lt;id&gt;-door.png, both 1200 x 460 with a calm left third.
/// </summary>
internal static class DoorLook
{
    public static readonly (string Id, Look Look)[] All = [(DiscoverScreen.AppId, DiscoverScreen.Card), (FairScreen.AppId, FairScreen.Card), (StoreScreen.AppId, StoreScreen.Card), (CableScreen.AppId, CableScreen.Card)];
    private static readonly ConcurrentDictionary<(string, int), Task<(BitmapSource?, BitmapSource?)>> Kept = [];

    public static Look? Of(string id) => All.FirstOrDefault(d => d.Id == id).Look;

    public static Task<(BitmapSource? Back, BitmapSource? Front)> Art(string id, int width) => Kept.GetOrAdd((id, width), static k =>
    {
        static System.IO.Stream? Open(string file) => typeof(DoorLook).Assembly.GetManifestResourceStream("tiles/" + file);
        return new TileArt(() => Open(k.Item1 + "-door.jpg"), () => Open(k.Item1 + "-door.png")).Load(k.Item2);
    });
}
