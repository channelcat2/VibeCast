using System.Windows;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Moves up and down between the rows of an on-screen keyboard. It keeps its place across, so that down and up again leads back to the same key.</summary>
internal sealed class KeyRows
{
    private double _across; // Where the focus last went by itself, and not because the row had no key there.
    private (ChipRow Row, int Index)? _led;

    /// <summary>The key above or below, in the row it goes to.</summary>
    public int Lead(ChipRow from, ChipRow to)
    {
        if (_led != (from, from.Index)) _across = KeyPlaces.Middle(Widths(from), from.Index);
        var index = KeyPlaces.At(Widths(to), _across);
        _led = (to, index);
        return index;
    }

    private static List<double> Widths(ChipRow row) => row.Children.Cast<Chip>().Select(c => (double.IsNaN(c.Width) ? c.ActualWidth : c.Width) + c.Margin.Left + c.Margin.Right).ToList();

    /// <summary>Lights one key of all rows. The row learns which one before it lights up, or the light would run there from the key it had last.</summary>
    public static void Light(IEnumerable<ChipRow> rows, int row, int column, bool active = true)
    {
        foreach (var (i, r) in rows.Index())
        {
            if (i == row) r.Focus(column);
            r.Active = active && i == row;
        }
    }
}
