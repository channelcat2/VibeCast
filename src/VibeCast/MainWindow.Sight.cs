using System.Windows.Interop;
using VibeCast.Mirror;

namespace VibeCast;

public partial class MainWindow
{
    /// <summary>
    /// The pages of plugins that others may see. A page that isn't named here isn't shown, for it may hold an account, an address or a folder. By the
    /// end of its namespace and its name.
    /// </summary>
    private static readonly HashSet<string> OpenPages =
    [
        "VibeCast.Retro.GamesScreen", "VibeCast.Retro.Room.RoomScreen", "VibeCast.Retro.LibraryScreen", "VibeCast.Retro.GameScreen", "VibeCast.Retro.BoxScreen", "VibeCast.Retro.PlayScreen",
        "VibeCast.Shelf.ShelfScreen", "VibeCast.Shelf.SearchScreen", "VibeCast.Shelf.DetailScreen",
    ];

    /// <summary>
    /// What those who are locked to the host see of this window: it, and the menu over it. Null while something is there that is only for the person
    /// here, such as a sign-in, the settings or what they write, and while a film is on, which everybody has in their own app. The panel of the party, its
    /// messages and notes lie in windows that are never among these.
    /// </summary>
    internal HostView? Sight()
    {
        if (!MaySee) return null;
        List<WindowEye.Pane> panes = [new(new WindowInteropHelper(this).Handle)];
        if (_escape.ForAll) panes.Add(new(new WindowInteropHelper(_escape.Window).Handle, (float)_escape.Dim));
        if (_keyboard.IsOpen) panes.Add(new(new WindowInteropHelper(_keyboard.Window).Handle));
        var hdr = Displays.GetHdr(Display.Device).On;
        return new(panes, hdr, hdr ? Displays.White(Display.Device) : 80);
    }

    private bool MaySee
    {
        get
        {
            if (_closing || Over.IsOpen || Aside || Saver.On || _opening.Arriving || Carded || _playback.Active || _playback.Ending) return false;
            if (_keyboard.IsOpen && _keyboard.Kind is not ("" or "search" or "url")) return false;
            if (_home.Covering) return _home.Sheet is null or PlanesScreen;
            if (_web.Active) return _web.ShowsOwn;
            if (_atHome) return _home.Sheet is null or PlanesScreen;
            return Page switch
            {
                BoardScreen or FoundScreen or AboutScreen or DiscoverScreen or FairScreen or AnimeScreen or AnimeTitleScreen or CableScreen or StoreScreen or CranePage or CraneShelf => true,
                { } page when _plugin is not null => OpenPages.Contains(page.GetType().FullName ?? ""),
                _ => false,
            };
        }
    }
}
