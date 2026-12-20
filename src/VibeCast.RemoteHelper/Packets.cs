using System;
using System.Collections.Generic;
using System.Linq;

namespace VibeCast.RemoteHelper;

/// <summary>
/// Picks the button presses of one kind of remote out of everything Bluetooth does on this PC, and forgets the rest at once.
/// What comes in may be somebody's typing. So it only follows a connection after the microphone of a remote has answered on it, which no keyboard does,
/// and even there it only lets through what looks like the press of a remote's button.
/// </summary>
public sealed class Packets
{
    private const byte Events = 2, Received = 3; // The kinds of packets, as Windows numbers them.
    private const long PatienceMs = 5000;

    private readonly Action<string> _say;
    private readonly Dictionary<int, Remote> _remotes = new();
    private int _first, _last;
    private long _asked = -PatienceMs - 1;

    private sealed class Remote { public int First, Last; public bool Hidden; }

    public Packets(Action<string> say) => _say = say;

    /// <summary>VibeCast is about to greet a remote whose buttons are in this range of attributes. The answer tells which connection it has.</summary>
    public void Expect(int first, int last, long now) => (_first, _last, _asked) = (first, last, now);

    /// <summary>There is a remote, or there may be one in a moment.</summary>
    public bool Busy(long now) => _remotes.Count > 0 || now - _asked <= PatienceMs;

    public void Forget() { _remotes.Clear(); _asked = -PatienceMs - 1; }

    public void Read(byte kind, byte[] data, long now)
    {
        if (kind == Events) ReadEvent(data);
        else if (kind == Received) ReadMessage(data, now);
    }

    /// <summary>The number of a connection is used again for another device, so it must be forgotten in time.</summary>
    private void ReadEvent(byte[] d)
    {
        if (d.Length >= 5 && d[0] == 0x05) Lose(Number(d, 3)); // Ended.
        else if (d.Length >= 6 && d[0] == 0x3E && d[2] is 0x01 or 0x0A or 0x29) Lose(Number(d, 4)); // Begun.
    }

    private void Lose(int connection) { if (_remotes.Remove(connection)) _say($"lost {connection:X3}"); }

    private static int Number(byte[] d, int at) => (d[at] | d[at + 1] << 8) & 0xFFF;

    private void ReadMessage(byte[] d, long now)
    {
        // Connection and flags, length, length again, channel 4 for attributes, a notification or indication, and the attribute.
        if (d.Length < 11 || (d[1] >> 4 & 3) == 1 || d[6] != 4 || d[7] != 0 || d[8] is not (0x1B or 0x1D)) return;
        var connection = Number(d, 0);
        var attribute = d[9] | d[10] << 8;
        var length = (d[4] | d[5] << 8) - 3;
        if (length < 1) return;
        var here = Math.Min(length, d.Length - 11);

        if (_remotes.TryGetValue(connection, out var remote) && attribute >= remote.First && attribute <= remote.Last)
        {
            if (length > 8) return;
            if (here < length)
            {
                if (!remote.Hidden) _say($"hidden {connection:X3}"); // Windows leaves the content out until it has read its settings again.
                remote.Hidden = true;
                return;
            }
            var value = d.Skip(11).Take(length).ToArray();
            if (IsButton(value)) _say($"button {connection:X3} {BitConverter.ToString(value).Replace("-", "")}");
            return;
        }
        // The answer of a remote's microphone to the greeting: what it can do, for version 1.0 or 0.4.
        if (now - _asked > PatienceMs || here < length || length < 9 || attribute >= _first && attribute <= _last) return;
        if (d[11] != 0x0B || !(d[12] == 1 && d[13] == 0 || d[12] == 0 && d[13] == 4)) return;
        _asked = now - PatienceMs - 1;
        _remotes[connection] = new Remote { First = _first, Last = _last };
        _say($"found {connection:X3}");
    }

    /// <summary>One or two numbers of buttons, or one usage of two bytes. The report of a keyboard has its keys from the third byte on, so it never passes.</summary>
    private static bool IsButton(byte[] v) => v.Length is 1 or 2 or 3 or 8 && v.Skip(2).All(b => b == 0) && (v[0] <= 0x11 || v.Length > 1 && v[1] <= 0x02);
}
