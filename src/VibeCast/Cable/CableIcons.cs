using System.Windows;
using System.Windows.Media;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Line drawings for what the channels of Cable TV are about, on a 24 by 24 square like those of the menus. All drawn for VibeCast: none is the logo of a network.</summary>
internal static class CableIcons
{
    public const string
        Tv = "M5.500 7.500H18.500A2 2 0 0 1 20.500 9.500V17.500A2 2 0 0 1 18.500 19.500H5.500A2 2 0 0 1 3.500 17.500V9.500A2 2 0 0 1 5.500 7.500M8 3L12 7.500 16 3", Film = MenuIcons.Film,
        Bolt = "M13 3L5 13.5H11.5L10.500 21 19 10H12.5Z", Smile = "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M8.8 9.2V9.8M15.2 9.2V9.8M7.5 13.5C9 17.5 15 17.5 16.5 13.5Z",
        Masks = "M5 4.5C9.500 6 14.500 6 19 4.5V12C19 16.500 16 19.500 12 21C8 19.500 5 16.500 5 12ZM8.300 10H10.300M13.700 10H15.700M9 16C10.500 14.300 13.500 14.300 15 16",
        Rocket = "M12 2.5C15.500 5 16.500 9 16 14.500H8C7.500 9 8.500 5 12 2.5ZM8 11L4.500 15V18.500L8 16.500M16 11L19.500 15V18.500L16 16.500M12 8V8.01M10 18L12 21.500 14 18",
        Eye = "M2.5 12C6.500 5.500 17.500 5.500 21.500 12C17.500 18.500 6.500 18.500 2.5 12ZM12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9", Compass = "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M16 8L13.500 13.500 8 16 10.500 10.500Z",
        Balloon = "M12 2.500C8 2.500 5.500 5.500 5.500 9C5.500 13 9 16 12 16S18.500 13 18.500 9C18.500 5.500 16 2.500 12 2.500M10.500 18H13.500L12 16ZM12 18C10.500 19.500 13.500 20.500 12 22M9 8.500C9 7 10 6 11 5.800",
        Pencil = "M4 20L5 15.500 16 4.500 19.500 8 8.500 19ZM13.500 7L17 10.500", Ghost = "M5.500 20.500V11A6.500 6.500 0 0 1 18.500 11V20.500L16.300 18.500 14.200 20.500 12 18.500 9.800 20.500 7.700 18.500ZM9.700 10V11.200M14.300 10V11.200",
        Shield = "M12 3L19.500 5.500V11.500C19.500 16 16.500 19.500 12 21.500C7.500 19.500 4.500 16 4.500 11.500V5.500ZM12 8.500V12.500M12 15.800V15.810", Glass = "M10.500 4A6.500 6.500 0 1 0 10.500 17A6.500 6.500 0 1 0 10.500 4M15.300 15.300L20.500 20.500",
        Heart = MenuIcons.Heart, Wand = "M4 20L13.500 10.500M17 2.500L18.100 5.900 21.500 7 18.100 8.100 17 11.500 15.900 8.100 12.500 7 15.900 5.900ZM7 4V7M5.500 5.500H8.500M19.500 15V18M18 16.500H21",
        Globe = "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M3 12H21M12 3C7.500 8 7.500 16 12 21C16.500 16 16.500 8 12 3", Hourglass = "M6 3H18M6 21H18M7.500 3C7.500 8 11 10 11 12S7.500 16 7.500 21M16.500 3C16.500 8 13 10 13 12S16.500 16 16.500 21M10.300 18.500H13.700",
        Star = "M12 2.800L14.700 8.700 21 9.400 16.300 13.700 17.600 20 12 16.800 6.400 20 7.700 13.700 3 9.400 9.300 8.700Z", Notes = "M9 17.500V5.500L20 3.500V15.500M9 9L20 7M6.500 15A2.500 2.500 0 1 0 6.500 20A2.500 2.500 0 1 0 6.500 15M17.500 13A2.500 2.500 0 1 0 17.500 18A2.500 2.500 0 1 0 17.500 13",
        Trophy = "M7 4H17V10A5 5 0 0 1 7 10ZM7 6H3.500C3.500 9.500 5 11 7.300 11.300M17 6H20.500C20.500 9.500 19 11 16.700 11.300M12 15V18M8 20.500H16L15 18H9Z", Fork = "M7 3V21M4 3V8A3 3 0 0 0 10 8V3M17 21V3C14 4.500 13.500 9 14 13H17",
        Book = "M12 6C9.500 4 6 4 3 5V19C6 18 9.500 18 12 20C14.500 18 18 18 21 19V5C18 4 14.500 4 12 6V20", Family = MenuIcons.People, Decade = "M12 3A9 9 0 1 1 3.700 8.500M3 4V9H8M12 7.500V12L15 14",
        Dish = "M4.500 7.500A10.500 10.500 0 0 0 16.500 19.500ZM10.500 13.500L15 9M15 7.600A1.400 1.400 0 1 0 15 10.400A1.400 1.400 0 1 0 15 7.600M7.500 17.500L5.500 21.500H13.500L12 19.300M17 3.500A5.500 5.500 0 0 1 20.500 7",
        Horn = "M4 9.500V14.500H7.500L17.500 19V5L7.500 9.500ZM7.500 14.500L9 20H12L10.800 16M20.500 10V14", None = "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3M5.700 5.700L18.300 18.300", Short = MenuIcons.Clock;

    public static string Of(CableChannel channel) => CableSubjects.Of(channel) switch
    {
        CableSubject.Film => Film, CableSubject.Decade => Decade, CableSubject.Action => Bolt, CableSubject.Comedy => Smile, CableSubject.Drama => Masks, CableSubject.Space => Rocket, CableSubject.Suspense => Eye,
        CableSubject.Adventure => Compass, CableSubject.Family => Family, CableSubject.Kids => Balloon, CableSubject.Animation => Pencil, CableSubject.Horror => Ghost, CableSubject.Crime => Shield, CableSubject.Mystery => Glass,
        CableSubject.Romance => Heart, CableSubject.Fantasy => Wand, CableSubject.World => Globe, CableSubject.History => Hourglass, CableSubject.Western => Star, CableSubject.Music => Notes, CableSubject.Contest => Trophy,
        CableSubject.Food => Fork, CableSubject.Learning => Book, _ => Tv,
    };

    public static string Of(CableBreaks breaks) => breaks switch { CableBreaks.Off => None, CableBreaks.Short => Short, _ => Tv };

    private static readonly Dictionary<string, Geometry> Read = [];

    /// <summary>Draws one into a picture, at that place and that high.</summary>
    public static void Draw(DrawingContext dc, string icon, Point at, double size, Brush colour, double thick = 1.9)
    {
        if (!Read.TryGetValue(icon, out var shape)) { shape = Geometry.Parse(icon); shape.Freeze(); Read[icon] = shape; }
        var pen = new Pen(colour, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (colour.IsFrozen) pen.Freeze();
        dc.PushTransform(new MatrixTransform(size / 24, 0, 0, size / 24, at.X, at.Y));
        dc.DrawGeometry(null, pen, shape);
        dc.Pop();
    }
}
