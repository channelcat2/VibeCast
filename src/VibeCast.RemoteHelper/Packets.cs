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
    private const long PatienceMs = 5000, KeepMs = 2500;
    private const int MostKept = 12;

    private readonly Action<string> _say;
    private readonly Dictionary<int, Remote> _remotes = new();
    private readonly Dictionary<int, string> _addresses = new(); // Of connections that began while this listened.
    private readonly Dictionary<string, Remote> _known = new(); // Remotes that answered before, by address.
    private readonly List<(int Connection, long At, byte[] Value)> _kept = new();
    private int _count;
    private int _first, _last;
    private long _asked = -PatienceMs - 1;

    private sealed class Remote { public int Id, First, Last; public bool Hidden; public string Label = ""; }
    private string _label = "";

    private readonly Action<KnownRemote>? _learned;

    /// <param name="learned">A remote answered whose address is known, so it can be followed from its first press on, also after a restart.</param>
    public Packets(Action<string> say, Action<KnownRemote>? learned = null) => (_say, _learned) = (say, learned);

    /// <summary>A remote that answered before this program started.</summary>
    public void Remember(KnownRemote r) => _known[r.Address] = new Remote { Id = ++_count, First = r.First, Last = r.Last, Label = r.Label };

    /// <summary>The remote was removed from this PC.</summary>
    public void Drop(string label)
    {
        foreach (var address in _known.Where(k => k.Value.Label == label).Select(k => k.Key).ToList()) _known.Remove(address);
        foreach (var connection in _remotes.Where(r => r.Value.Label == label).Select(r => r.Key).ToList()) Lose(connection);
    }

    /// <summary>Whether a line this said is a press of Home: its number among the remote's buttons, or its usage in the HID tables.</summary>
    public static bool IsHome(string line) => line.Split(' ') is { Length: 3 } w && w[0] == "button"
        && (w[2].StartsWith("0A") && w[2].Substring(2).All(c => c == '0') || w[2] is "2302" or "230200");


    /// <summary>VibeCast is about to greet a remote whose buttons are in this range of attributes. The answer tells which connection it has.</summary>
    /// <param name="label">VibeCast's name for the remote. It is said back, and tells the address of one that was connected already. Only a remote that answers is followed.</param>
    public void Expect(int first, int last, long now, string label = "") => (_first, _last, _asked, _label) = (first, last, now, label);

    /// <summary>The remotes that are followed now, for a VibeCast that has just started and would have to greet them again.</summary>
    public IEnumerable<string> Followed() => _remotes.Select(r => Found(r.Key, r.Value)).ToList();

    private static string Found(int connection, Remote remote) => $"found {connection:X3} {remote.Id} {remote.Label}".TrimEnd();

    /// <summary>There is a remote, or there may be one in a moment.</summary>
    public bool Busy(long now) => _remotes.Count > 0 || _known.Count > 0 || now - _asked <= PatienceMs;

    /// <summary>Nobody listens any more. Who is connected is not followed from here on.</summary>
    public void Forget() { _remotes.Clear(); _addresses.Clear(); _kept.Clear(); _asked = -PatienceMs - 1; }

    public void Read(byte kind, byte[] data, long now)
    {
        if (kind == Events) ReadEvent(data);
        else if (kind == Received) ReadMessage(data, now);
    }

    /// <summary>The number of a connection is used again for another device, so it must be forgotten in time.</summary>
    private void ReadEvent(byte[] d)
    {
        if (d.Length >= 5 && d[0] == 0x05 && d[2] == 0) Lose(Number(d, 3)); // Ended.
        else if (d.Length >= 14 && d[0] == 0x3E && d[2] is 0x01 or 0x0A or 0x29 && d[3] == 0) // Begun, and not just tried.
        {
            var connection = Number(d, 4);
            Lose(connection);
            var address = _addresses[connection] = string.Concat(d.Skip(8).Take(6).Reverse().Select(b => b.ToString("x2"))); // Written like VibeCast's names for remotes.
            // Back from its sleep. The press that woke it comes right after this, too soon for another greeting.
            if (_known.TryGetValue(address, out var remote)) Follow(connection, remote);
        }
    }

    private void Follow(int connection, Remote remote)
    {
        remote.Hidden = false;
        _remotes[connection] = remote;
        _say(Found(connection, remote));
    }

    private void Lose(int connection)
    {
        _addresses.Remove(connection);
        _kept.RemoveAll(k => k.Connection == connection);
        if (_remotes.Remove(connection)) _say($"lost {connection:X3}");
    }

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
            if (IsButton(value)) Press(connection, value);
            return;
        }
        // Maybe the press that woke a remote, which has not answered yet. Kept for a moment in memory, and only passed on if this connection answers.
        if (remote is null && _first > 0 && attribute >= _first && attribute <= _last)
        {
            _kept.RemoveAll(k => now - k.At > KeepMs);
            if (here < length || length > 8) return;
            var value = d.Skip(11).Take(length).ToArray();
            if (IsButton(value) && _kept.Count < MostKept) _kept.Add((connection, now, value));
            return;
        }
        // The answer of a remote's microphone to the greeting: what it can do, for version 1.0 or 0.4.
        if (now - _asked > PatienceMs || here < length || length < 9 || attribute >= _first && attribute <= _last) return;
        if (d[11] != 0x0B || !(d[12] == 1 && d[13] == 0 || d[12] == 0 && d[13] == 4)) return;
        _asked = now - PatienceMs - 1;
        // It may have been connected before this listened. VibeCast's name for it is its address then.
        if (!_addresses.TryGetValue(connection, out var at) && Keep.IsLabel(_label)) at = _label;
        if ((at is null || !_known.TryGetValue(at, out var known)) && !_remotes.TryGetValue(connection, out known)) known = new Remote { Id = ++_count };
        (known.First, known.Last, known.Label) = (_first, _last, _label);
        if (at is not null)
        {
            _known[at] = known;
            _learned?.Invoke(new KnownRemote { Address = at, First = _first, Last = _last, Label = _label });
        }
        if (_remotes.ContainsKey(connection)) { _say(Found(connection, known)); return; } // Whoever asked may not know yet.
        Follow(connection, known);
        foreach (var k in _kept.Where(k => k.Connection == connection && now - k.At <= KeepMs)) Press(connection, k.Value);
        _kept.RemoveAll(k => k.Connection == connection);
    }

    private void Press(int connection, byte[] value) => _say($"button {connection:X3} {BitConverter.ToString(value).Replace("-", "")}");

    /// <summary>One or two numbers of buttons, or one usage of two bytes. The report of a keyboard has its keys from the third byte on, so it never passes.</summary>
    private static bool IsButton(byte[] v) => v.Length is 1 or 2 or 3 or 8 && v.Skip(2).All(b => b == 0) && (v[0] <= 0x11 || v.Length > 1 && v[1] <= 0x02);
}
