namespace System.Windows.Media;

/// <summary>Stands in for the colour of WPF, which these tests do without.</summary>
public readonly record struct Color(byte A, byte R, byte G, byte B)
{
    public static Color FromArgb(byte a, byte r, byte g, byte b) => new(a, r, g, b);
    public static Color FromRgb(byte r, byte g, byte b) => new(255, r, g, b);
}

public static class Colors
{
    public static Color White => new(255, 255, 255, 255);
    public static Color Black => new(255, 0, 0, 0);
}
