namespace VibeCast.Core;

/// <summary>The buttons of a game controller, by where they lie and not by what is printed on them. The first 15 have the numbers SDL gives them.</summary>
public enum PadButton
{
    South, East, West, North, View, Guide, Menu, LeftStick, RightStick, LeftShoulder, RightShoulder, Up, Down, Left, Right, LeftTrigger, RightTrigger,
}

/// <summary>Whose names a controller has on its buttons. The numbers are saved.</summary>
public enum PadStyle { Other = 0, Xbox = 1, Xbox360 = 2, PlayStation5 = 3, PlayStation4 = 4, PlayStation3 = 5, Switch = 6 }

/// <summary>What is printed on the buttons of each kind of controller.</summary>
public static class PadNames
{
    private static bool IsPlayStation(PadStyle s) => s is PadStyle.PlayStation5 or PadStyle.PlayStation4 or PadStyle.PlayStation3;

    /// <summary>In words, for a sentence such as "Press ✕".</summary>
    public static string Of(PadStyle s, PadButton b) => b switch
    {
        PadButton.South => IsPlayStation(s) ? "✕" : s == PadStyle.Switch ? "B" : "A",
        PadButton.East => IsPlayStation(s) ? "○" : s == PadStyle.Switch ? "A" : "B",
        PadButton.West => IsPlayStation(s) ? "□" : s == PadStyle.Switch ? "Y" : "X",
        PadButton.North => IsPlayStation(s) ? "△" : s == PadStyle.Switch ? "X" : "Y",
        PadButton.View => s switch { PadStyle.Xbox => "View", PadStyle.PlayStation5 => "Create", PadStyle.PlayStation4 => "Share", PadStyle.PlayStation3 => "Select", PadStyle.Switch => "−", _ => "Back" },
        PadButton.Menu => s switch { PadStyle.Xbox => "Menu", PadStyle.PlayStation5 or PadStyle.PlayStation4 => "Options", PadStyle.Switch => "+", _ => "Start" },
        PadButton.Guide => IsPlayStation(s) ? "PS" : s == PadStyle.Switch ? "Home" : "Xbox",
        PadButton.LeftShoulder => IsPlayStation(s) ? "L1" : s == PadStyle.Switch ? "L" : "LB",
        PadButton.RightShoulder => IsPlayStation(s) ? "R1" : s == PadStyle.Switch ? "R" : "RB",
        PadButton.LeftTrigger => IsPlayStation(s) ? "L2" : s == PadStyle.Switch ? "ZL" : "LT",
        PadButton.RightTrigger => IsPlayStation(s) ? "R2" : s == PadStyle.Switch ? "ZR" : "RT",
        PadButton.LeftStick => IsPlayStation(s) ? "L3" : "Left stick",
        PadButton.RightStick => IsPlayStation(s) ? "R3" : "Right stick",
        _ => b.ToString(),
    };

    /// <summary>A sentence that was written for a remote, with the buttons of this controller. Null for a remote.</summary>
    public static string Say(PadStyle? s, string text) => ButtonNames.Say(s is null ? Hand.Remote : Hand.Controller, s ?? PadStyle.Other, false, text);
}

/// <summary>What a controller holds now: a bit for each <see cref="PadButton"/>, and the left stick from -1 to 1, down and right being more than 0.</summary>
public readonly record struct PadState(uint Buttons, float X = 0, float Y = 0);

/// <summary>
/// Makes single presses of what controllers hold. A direction held down repeats, and so do the shoulders and triggers. The left stick does what the
/// cross does, one direction at a time.
/// </summary>
public sealed class PadPresses
{
    private const int RepeatAfterMs = 380, RepeatMs = 95, Buttons = (int)PadButton.RightTrigger + 1;
    private const float Tilted = 0.6f, Straight = 0.4f;
    private const uint Directions = 15u << (int)PadButton.Up;
    private const uint Repeating = Directions | 1u << (int)PadButton.LeftShoulder | 1u << (int)PadButton.RightShoulder | 1u << (int)PadButton.LeftTrigger | 1u << (int)PadButton.RightTrigger;

    private readonly long[] _next = new long[Buttons]; // 0 while it is up.
    private uint _stick;

    /// <param name="wanted">Without it nothing is pressed, and what is held now only counts once it was let go.</param>
    /// <param name="behind">Whoever gets the presses has not come to the last ones yet. Nothing repeats until then, or it would all happen at once and go too far.</param>
    public List<PadButton> Next(PadState pad, long now, bool wanted = true, bool behind = false)
    {
        _stick = Stick(pad.X, pad.Y, _stick);
        var held = pad.Buttons | _stick;
        var pressed = new List<PadButton>();
        for (var i = 0; i < Buttons; i++)
        {
            if ((held & 1u << i) == 0) { _next[i] = 0; continue; }
            if (!wanted) { _next[i] = long.MaxValue; continue; }
            if (_next[i] != 0 && (now < _next[i] || behind)) continue;
            pressed.Add((PadButton)i);
            _next[i] = (Repeating & 1u << i) == 0 ? long.MaxValue : now + (_next[i] == 0 ? RepeatAfterMs : RepeatMs);
        }
        return pressed;
    }

    /// <summary>The direction a stick that was at rest leans to, as the bit of a button.</summary>
    public static uint Tilt(float x, float y) => Stick(x, y, 0);

    /// <summary>The direction it leans to. It has to come back further than it had to go, or a trembling hand would press twice.</summary>
    private static uint Stick(float x, float y, uint was)
    {
        var (ax, ay) = (Math.Abs(x), Math.Abs(y));
        // It stays with the direction it has, up to well past the diagonal: a thumb that holds it to the right rarely holds it straight.
        var across = (was & (1u << (int)PadButton.Left | 1u << (int)PadButton.Right)) != 0 ? ax * 1.9f > ay : (was & Directions) != 0 ? ax > ay * 1.9f : ax > ay;
        if ((across ? ax : ay) < (was != 0 ? Straight : Tilted)) return 0;
        return 1u << (int)(across ? x < 0 ? PadButton.Left : PadButton.Right : y < 0 ? PadButton.Up : PadButton.Down);
    }
}
