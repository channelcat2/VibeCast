using System.Numerics;

namespace VibeCast.Core;

/// <summary>
/// Where a crosshair is while somebody moves it with buttons, a stick or the mouse, on a page that is 1080 high. It always glides: as fast as the stick
/// is far, and with a button from the first moment on, a little faster the longer that is held.
/// </summary>
public sealed class AimPoint(double wide, double high)
{
    /// <summary>A remote that only says presses repeats a held one after about this long, and until then the first one has to do.</summary>
    public const int RepeatMs = 600;
    private const double Slow = 620, Fast = 1700, Until = 0.7, Stick = 1900, Dead = 0.12, Tap = 460, TapFades = 0.24;

    public double X { get; private set; } = wide / 2;
    public double Y { get; private set; } = high / 2;
    private double _held, _vx, _vy;
    private Vector2 _pressed;
    private long _pressedAt = -RepeatMs, _goesOnUntil;

    /// <summary>The mouse says where it is.</summary>
    public void Put(double x, double y) => (X, Y, _vx, _vy, _pressedAt, _goesOnUntil) = (Math.Clamp(x, 0, wide), Math.Clamp(y, 0, high), 0, 0, -RepeatMs, 0);

    /// <summary>A press of a direction from something that doesn't say when it is let go. The same one again soon after means that it is held.</summary>
    public void Press(int x, int y, long now)
    {
        var way = new Vector2(x, y);
        if (way == _pressed && now - _pressedAt < RepeatMs) _goesOnUntil = now + 220;
        (_pressed, _pressedAt) = (way, now);
    }

    /// <summary>Goes on by so many seconds.</summary>
    /// <param name="held">The directions that are held, each from -1 to 1. Down and right are more than 0.</param>
    /// <param name="stick">How far the stick is.</param>
    public void Step(double seconds, long now, Vector2 held, Vector2 stick)
    {
        var (x, y) = (0.0, 0.0);
        if (held != default) (_pressedAt, _goesOnUntil) = (-RepeatMs, 0); // It is known when that ends.
        else if (now < _goesOnUntil) held = _pressed;
        if (held != default)
        {
            var speed = Slow + (Fast - Slow) * Math.Min(1, _held / Until);
            _held += seconds;
            var way = Vector2.Normalize(held);
            (x, y) = (way.X * speed, way.Y * speed);
        }
        else
        {
            _held = 0;
            if (now - _pressedAt is >= 0 and < RepeatMs and var since)
            {
                var speed = Tap * Math.Exp(-since / 1000.0 / TapFades);
                (x, y) = (_pressed.X * speed, _pressed.Y * speed);
            }
        }
        if (stick.Length() is var far && far > Dead)
        {
            // Fine near the middle, for aiming, and quick at the edge.
            var speed = Math.Pow(Math.Min(1, (far - Dead) / (1 - Dead)), 1.4) * Stick;
            (x, y) = (x + stick.X / far * speed, y + stick.Y / far * speed);
        }
        var soft = 1 - Math.Exp(-30 * seconds);
        (_vx, _vy) = (_vx + (x - _vx) * soft, _vy + (y - _vy) * soft);
        (X, Y) = (Math.Clamp(X + _vx * seconds, 0, wide), Math.Clamp(Y + _vy * seconds, 0, high));
    }
}
