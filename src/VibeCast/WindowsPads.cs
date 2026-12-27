using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>What Windows itself says is held on Xbox controllers and those that pass for one. Only read on the thread of <see cref="Controllers"/>.</summary>
internal sealed class WindowsPads
{
#if DEBUG
    /// <summary>For checks: these are held, as far as Windows says.</summary>
    internal static volatile uint Pretend;
    /// <summary>How often it was asked. A press that ends before anybody has looked, as on a busy PC, is none.</summary>
    internal static volatile int Asked;
#endif
    private const int Slots = 4, LookMs = 3000; // Asking about a place where nothing is connected makes Windows search.
    private readonly bool[] _there = new bool[Slots];
    private long _looked = long.MinValue / 2;
    private bool _none;

    // The bits of XInput, from the lowest on.
    private static readonly PadButton?[] Bits = [PadButton.Up, PadButton.Down, PadButton.Left, PadButton.Right, PadButton.Menu, PadButton.View, PadButton.LeftStick, PadButton.RightStick,
        PadButton.LeftShoulder, PadButton.RightShoulder, null, null, PadButton.South, PadButton.East, PadButton.West, PadButton.North];

    /// <summary>Windows knows of one.</summary>
    public bool Any => _there.Contains(true);

    /// <summary>A bit for each button that is held on any of them.</summary>
    public uint Held()
    {
#if DEBUG
        if (Dev.Size is not null) { var now = Pretend; _there[0] = now != 0; Asked++; return now; } // A check hears nothing of the controller of whoever uses the PC.
#endif
        if (_none) return 0;
        var held = 0u;
        try
        {
            var look = Environment.TickCount64 - _looked > LookMs;
            if (look) _looked = Environment.TickCount64;
            for (var i = 0; i < Slots; i++)
            {
                if (!_there[i] && !look) continue;
                if (!(_there[i] = XInputGetState(i, out var s) == 0)) continue;
                for (var b = 0; b < Bits.Length; b++) if ((s.Buttons & 1 << b) != 0 && Bits[b] is { } is1) held |= 1u << (int)is1;
                held |= PadPresses.Tilt(s.LeftX / 36000f, -s.LeftY / 36000f); // Up is more than 0 there. It has to lean a little further than for SDL, which hears it first that way.
                if (s.LeftTrigger > 200) held |= 1u << (int)PadButton.LeftTrigger;
                if (s.RightTrigger > 200) held |= 1u << (int)PadButton.RightTrigger;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _none = true; Array.Clear(_there); }
        return held;
    }

    [StructLayout(LayoutKind.Sequential)] private struct State { public uint Packet; public ushort Buttons; public byte LeftTrigger, RightTrigger; public short LeftX, LeftY, RightX, RightY; }
    [DllImport("xinput1_4"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern uint XInputGetState(int index, out State state);
}
