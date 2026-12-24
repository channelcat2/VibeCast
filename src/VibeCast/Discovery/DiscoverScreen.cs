using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>The app Discover: ways to find something to watch.</summary>
internal sealed class DiscoverScreen : Screen
{
    public const string AppId = "discover";
    public static readonly Look Card = new("Discover", "Find your next film or series", Look.Rgb(0x120A33), Look.Rgb(0x7A5CFF), Look.Rgb(0xFF6FA8),
        [("M12 1.5C6.2 1.5 1.5 6.2 1.5 12S6.2 22.5 12 22.5 22.5 17.8 22.5 12 17.8 1.5 12 1.5zM12 4a8 8 0 1 1 0 16 8 8 0 0 1 0-16z", 1), ("M16.9 7.1l-3 6.8-6.8 3 3-6.8z", 1)]);

    public DiscoverScreen(MainWindow window) => Children.Add(new MessageScreen("Discover", "Coming."));
    public override bool OnNav(Nav key) => false;
}
