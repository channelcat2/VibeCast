using System.Windows;

namespace VibeCast;

/// <summary>
/// The film on the television of the viewing room. Windows draws the window of the film over the room, at the place that the television has in each
/// picture of it, so it goes on without a stop from there until it fills the window, and in its own colours.
/// </summary>
/// <param name="shape">How wide the picture of the film is for its height.</param>
/// <param name="window">The window of the film, which is as large as VibeCast's own.</param>
internal sealed class StoreFilm(Glide glide, double shape, Size window)
{
    private readonly Lock _lock = new();
    private bool _over;
    private Glide.Look? _last;

    public double Shape => shape;
    /// <summary>How much of the width of the window the film has when it fills it.</summary>
    public double Wide => Math.Min(1, shape * window.Height / window.Width);

    /// <summary>For the picture that comes next. From the thread that draws the room.</summary>
    /// <param name="tv">Where the television is in it.</param>
    /// <param name="wide">How large that picture is.</param>
    public void Put(Rect tv, double seen, bool tube, double wide, double high)
    {
        var (x, y) = (window.Width / wide, window.Height / high);
        tv.Scale(x, y);
        // As large as it fits on the television. What stays black beside it is cut off with it.
        var w = Math.Min(tv.Width, tv.Height * shape) / Wide;
        var h = w * window.Height / window.Width;
        var all = new Rect(tv.X + (tv.Width - w) / 2, tv.Y + (tv.Height - h) / 2, w, h);
        var look = new Glide.Look(all, tv, tube ? tv.Height * 0.05 : 0, seen);
        lock (_lock) if (!_over) { glide.Move(look, look, 0); _last = look; }
    }

    /// <summary>The room does nothing more with it from here on.</summary>
    /// <returns>Where it was last.</returns>
    public Glide.Look? Let() { lock (_lock) { _over = true; return _last; } }
}
