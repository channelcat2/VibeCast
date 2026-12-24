using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Something to wear, on whoever would wear it, for choosing it on the page of a profile and in a party.</summary>
internal static class WardrobeTile
{
    private const string Nothing = "M12 3.500A8.500 8.500 0 1 0 12 20.500A8.500 8.500 0 1 0 12 3.500M6 6L18 18";

    /// <param name="garment">Null for nothing.</param>
    public static Border Of(string who, int colour, Garment? garment, double size, bool worn)
    {
        FrameworkElement what;
        if (garment is null) what = MenuIcons.Draw(Nothing, size * 0.42, Ui.Dim, 2.2);
        else
        {
            var view = View(who, colour, garment, size);
            // Nobody has to move in all of these at once, and they cost nothing after that.
            view.Still = true;
            what = view;
        }
        (what.HorizontalAlignment, what.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(16), Background = Ui.Panel, BorderThickness = new Thickness(3), Child = what, Tag = garment, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Mark(tile, worn);
        return tile;
    }

    public static AvatarView View(string who, int colour, Garment garment, double size)
    {
        var view = new AvatarView(Wardrobe.With(who, garment.On, garment.Id), colour, size - 8, size - 8) { Frame = garment.On == WearOn.Body ? AvatarFrame.Whole : AvatarFrame.Head };
        view.Tell(a => a.Seated = false);
        return view;
    }

    /// <summary>It is worn now.</summary>
    public static void Mark(Border tile, bool worn) => tile.BorderBrush = worn ? Ui.Accent : Brushes.Transparent;
}
