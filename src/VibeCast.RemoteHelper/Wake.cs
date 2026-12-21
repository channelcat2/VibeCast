using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast.RemoteHelper;

/// <summary>
/// Lets a remote wake the PC from sleep: the same switch as "Allow this device to wake the computer" in Device Manager, for the remote and for everything between it and the processor.
/// Whether it then works is up to the Bluetooth adapter, which must have power while the PC sleeps.
/// </summary>
public static class Wake
{
    private static Guid _switch = new("A9546A82-FEB0-11D0-BD26-00AA00B7B32A"); // Windows' "device wake enable".
    private const int Read = 1, Write = 2, DataAt = 56;

    /// <summary>Turns it on for the remotes with these addresses, as 12 digits. Returns how many of their devices can wake a PC at all.</summary>
    /// <param name="changed">Told which devices had it off, before that changes.</param>
    public static int Allow(IReadOnlyCollection<string> addresses, Action<string> changed)
    {
        if (addresses.Count == 0) return 0;
        var own = Present().Where(id => addresses.Any(a => id.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
        var can = own.Count(id => Get(id) is not null);
        if (can == 0) return 0;
        foreach (var id in own.Concat(own.SelectMany(Above)).Distinct(StringComparer.OrdinalIgnoreCase))
            if (Get(id) == false) { changed(id); Set(id, true); }
        return can;
    }

    /// <summary>Null when the device has no such switch.</summary>
    public static bool? Get(string id)
    {
        if (WmiOpenBlock(ref _switch, Read, out var block) != 0) return null;
        try
        {
            var size = 4096u;
            var answer = new byte[size];
            if (WmiQuerySingleInstanceW(block, id + "_0", ref size, answer) != 0 || size < DataAt + 8) return null;
            var at = BitConverter.ToInt32(answer, DataAt);
            return at > 0 && at < size ? answer[at] != 0 : null;
        }
        finally { WmiCloseBlock(block); }
    }

    /// <summary>Takes an administrator.</summary>
    public static bool Set(string id, bool on)
    {
        if (WmiOpenBlock(ref _switch, Write, out var block) != 0) return false;
        try { return WmiSetSingleInstanceW(block, id + "_0", 1, 1, new[] { (byte)(on ? 1 : 0) }) == 0; }
        finally { WmiCloseBlock(block); }
    }

    /// <summary>Every device that is there now.</summary>
    public static List<string> Present()
    {
        const uint present = 0x100;
        if (CM_Get_Device_ID_List_SizeW(out var length, null, present) != 0) return new();
        var all = new char[length];
        return CM_Get_Device_ID_ListW(null, all, length, present) != 0 ? new() : new string(all).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    /// <summary>What the device hangs on: the Bluetooth adapter, the USB hubs and so on.</summary>
    public static IEnumerable<string> Above(string id)
    {
        if (CM_Locate_DevNodeW(out var node, id, 0) != 0) yield break;
        var name = new StringBuilder(201);
        while (CM_Get_Parent(out node, node, 0) == 0 && CM_Get_Device_IDW(node, name, name.Capacity, 0) == 0) yield return name.ToString();
    }

    [DllImport("advapi32")] private static extern uint WmiOpenBlock(ref Guid what, uint access, out IntPtr block);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint WmiQuerySingleInstanceW(IntPtr block, string name, ref uint size, byte[] answer);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint WmiSetSingleInstanceW(IntPtr block, string name, uint version, uint size, byte[] value);
    [DllImport("advapi32")] private static extern uint WmiCloseBlock(IntPtr block);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_ID_ListW(string? filter, char[] ids, uint length, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32")] private static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_IDW(uint node, StringBuilder id, int length, uint flags);
}
