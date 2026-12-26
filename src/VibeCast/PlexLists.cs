using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The playlists of whoever is signed in, and the collections of each library.</summary>
public sealed class PlexListsScreen : BoardScreen
{
    private readonly Waiting _waiting = new(new Size(210, 315)) { Margin = new Thickness(0, Showcase.WordsHeight + 110, 0, 0) };

    public PlexListsScreen(IShell shell) : base(shell, false, 40, Showcase.WordsHeight + 50, false)
    {
        Children.Add(_waiting);
        Status.Text = "";
        Board.Active = true;
        Board.Activated += i => Details.Open(shell, i);
        Load();
    }

    /// <summary>A list has nothing to preview.</summary>
    protected override void Follow() => Showcase.Show(Board.Selected, null);
    public override void OnShown() => Follow();

    private async void Load()
    {
        _waiting.Start();
        try
        {
            var server = Shell.Server;
            var libraries = await server.GetLibrariesAsync();
            var all = await Task.WhenAll(libraries.Select(l => server.GetCollectionsAsync(l)).Prepend(server.GetPlaylistsAsync()));
            var rows = all.Select((items, i) => (Name: i == 0 ? "Playlists" : libraries.Count == 1 ? "Collections" : $"Collections in {libraries[i - 1].Title}", Items: items)).Where(r => r.Items.Count > 0);
            Board.SetRows(rows.Select(r => new BoardRow(r.Name, TileShape.Poster, r.Items.Count, i => r.Items[i]) { Stays = true }).ToList(), 0, 0);
            if (Board.IsEmpty) Status.Text = "No playlists or collections yet. Create them in Plex.";
            else { Board.Rise(); Follow(); }
        }
        catch (Exception e) when (Errors.IsNetwork(e)) { Status.Text = InHand.Say("Can't reach the server. Press Back and try again."); }
        finally { _waiting.Stop(); }
    }
}

/// <summary>What is in a playlist or a collection.</summary>
public sealed class PlexListScreen(IShell shell, PlexItem list) : TitlesScreen(shell, list, "")
{
    protected override Task<List<PlexItem>> Ask() => Shell.Server.GetGatheredAsync(Of);
    protected override string Empty => Of.Type == "playlist" ? "This playlist has no films or series." : "This collection is empty.";
}
