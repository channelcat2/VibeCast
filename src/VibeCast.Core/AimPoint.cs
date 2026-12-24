using System.Numerics;

namespace VibeCast.Core;

/// <summary>
/// Where a crosshair is while somebody moves it with buttons, a stick or the mouse, on a page that is 1080 high. A short press moves it a little, and
/// the longer a direction is held the faster it goes.
/// </summary>
public sealed class AimPoint(double wide, double high)
{
    /// <summary>A press counts for so long, because a remote repeats it only now and then and doesn't say when it ends.</summary>
    public const int PressMs = 140;
    private const double Slow = 300, Fast = 1700, Stick = 1500, Until = 0.9, Dead = 0.18;

    public double X { get; private set; } = wide / 2;
    public double Y { get; private set; } = high / 2;
    private double _held, _vx, _vy;
    private Vector2 _pressed;
    private long _pressedUntil;

    /// <summary>The mouse says where it is.</summary>
    public void Put(double x, double y) => (X, Y, _vx, _vy) = (Math.Clamp(x, 0, wide), Math.Clamp(y, 0, high), 0, 0);

    /// <summary>A press of a direction that doesn't say how long it lasts.</summary>
    public void Press(int x, int y, long now)
    {
        _pressed = now < _pressedUntil ? new(x != 0 ? x : _pressed.X, y != 0 ? y : _pressed.Y) : new(x, y);
        _pressedUntil = now + PressMs;
    }

    /// <summary>Goes on by so many seconds.</summary>
    /// <param name="held">The directions that are held, each from -1 to 1. Down and right are more than 0.</param>
    /// <param name="stick">How far the stick is.</param>
    public void Step(double seconds, long now, Vector2 held, Vector2 stick)
    {
        if (held == default && now < _pressedUntil) held = _pressed;
        var (x, y) = (0.0, 0.0);
        if (held != default)
        {
            _held += seconds;
            var way = Vector2.Normalize(held);
            var t = Math.Min(1, _held / Until);
            var speed = Slow + (Fast - Slow) * t * t;
            (x, y) = (way.X * speed, way.Y * speed);
        }
        else _held = 0;
        if (stick.Length() is var far && far > Dead)
        {
            // Fine near the middle, for aiming, and quick at the edge.
            var speed = Math.Pow(Math.Min(1, (far - Dead) / (1 - Dead)), 1.8) * Stick;
            (x, y) = (x + stick.X / far * speed, y + stick.Y / far * speed);
        }
        var soft = 1 - Math.Exp(-22 * seconds);
        (_vx, _vy) = (_vx + (x - _vx) * soft, _vy + (y - _vy) * soft);
        (X, Y) = (Math.Clamp(X + _vx * seconds, 0, wide), Math.Clamp(Y + _vy * seconds, 0, high));
    }
}
