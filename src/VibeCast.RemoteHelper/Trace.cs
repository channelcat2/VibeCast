using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace VibeCast.RemoteHelper;

/// <summary>Listens to what Windows' Bluetooth driver says about its packets. Nothing is written to a file.</summary>
public sealed class Trace : IDisposable
{
    private const string Name = "VibeCast remote";
    private static readonly Guid Bluetooth = new("8a1f9517-3a8c-4a9e-a018-4f17a200f277");
    private const ushort Packet = 402;
    private const ulong Invalid = ulong.MaxValue, PacketsOnly = 0x8000000000000000;
    private const int PropertiesSize = 120, LogSize = 448, FlushMs = 15, IdleMs = 250;

    private readonly Action<byte, byte[]> _got;
    private readonly RecordCallback _callback; // Kept, because only Windows holds on to it otherwise.
    private readonly ManualResetEvent _end = new(false);
    private ulong _session, _reader = Invalid;
    private Thread? _reading, _flushing;

    private readonly Func<bool> _busy;

    /// <param name="busy">Presses are expected, so packets should come at once.</param>
    public Trace(Action<byte, byte[]> got, Func<bool> busy) => (_got, _busy, _callback) = (got, busy, OnRecord);

    public void Start()
    {
        var properties = Properties();
        try
        {
            var error = StartTraceW(out _session, Name, properties);
            if (error == 183) // Left behind by one that was ended hard.
            {
                Marshal.FreeHGlobal(properties);
                Control(0, 1);
                properties = Properties();
                error = StartTraceW(out _session, Name, properties);
            }
            if (error != 0) throw new Win32Exception((int)error);
        }
        finally { Marshal.FreeHGlobal(properties); }
        var provider = Bluetooth;
        var enabled = EnableTraceEx2(_session, ref provider, 1, 4, PacketsOnly, 0, 0, IntPtr.Zero);
        if (enabled != 0) { Dispose(); throw new Win32Exception((int)enabled); }
        _reader = Open(Name, 8, 0x100 | 0x10000000);
        if (_reader == Invalid) { var e = new Win32Exception(); Dispose(); throw e; }
        (_reading = new Thread(() => ProcessTrace(new[] { _reader }, 1, IntPtr.Zero, IntPtr.Zero)) { IsBackground = true, Priority = ThreadPriority.AboveNormal }).Start();
        // Windows hands events over once a second at best, unless it is told to.
        (_flushing = new Thread(() => { while (!_end.WaitOne(_busy() ? FlushMs : IdleMs)) Control(_session, 3); }) { IsBackground = true }).Start();
    }

    private static IntPtr Properties()
    {
        var size = PropertiesSize + (Name.Length + 1) * 2;
        var p = Zeroed(size);
        Marshal.WriteInt32(p, 0, size);
        Marshal.WriteInt32(p, 40, 1); // The precise clock.
        Marshal.WriteInt32(p, 44, 0x20000);
        Marshal.WriteInt32(p, 48, 64); // KB for each buffer.
        Marshal.WriteInt32(p, 52, 4);
        Marshal.WriteInt32(p, 56, 32);
        Marshal.WriteInt32(p, 64, 0x100 | 0x10000000); // Live, and in one row instead of one for each processor.
        Marshal.WriteInt32(p, 68, 1);
        Marshal.WriteInt32(p, 116, PropertiesSize);
        return p;
    }

    private static IntPtr Zeroed(int size)
    {
        var p = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, p, size);
        return p;
    }

    private static void Control(ulong session, uint what)
    {
        var p = Properties();
        try { ControlTraceW(session, session == 0 ? Name : null, p, what); }
        finally { Marshal.FreeHGlobal(p); }
    }

    private ulong Open(string name, int nameAt, uint mode)
    {
        var log = Zeroed(LogSize);
        var text = Marshal.StringToHGlobalUni(name);
        try
        {
            Marshal.WriteIntPtr(log, nameAt, text);
            Marshal.WriteInt32(log, 28, (int)mode);
            Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(_callback));
            return OpenTraceW(log);
        }
        finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(log); }
    }

    private void OnRecord(IntPtr r)
    {
        try
        {
            if ((ushort)Marshal.ReadInt16(r, 40) != Packet || Marshal.PtrToStructure<Guid>(r + 24) != Bluetooth) return;
            int size = (ushort)Marshal.ReadInt16(r, 86);
            var data = Marshal.ReadIntPtr(r, 96);
            // Two counters, the kind of packet, its length, and the packet.
            if (size < 8 || data == IntPtr.Zero) return;
            var length = Math.Min(Marshal.ReadInt32(data, 4), size - 8);
            if (length is <= 0 or > 64) return; // Presses are short, and this skips most of everything else.
            var packet = new byte[length];
            Marshal.Copy(data + 8, packet, 0, length);
            _got(Marshal.ReadByte(data, 3), packet);
        }
        catch (Exception) { /* One packet less. Windows must not see this. */ }
    }

#if DEBUG
    /// <summary>Reads a file with events, to check that the structures are right without being an administrator. Says how many had a provider and a number.</summary>
    public static string ReadFile(string file)
    {
        int all = 0, sane = 0;
        RecordCallback count = r => { all++; if (Marshal.PtrToStructure<Guid>(r + 24) != Guid.Empty && (Marshal.ReadInt16(r, 86) == 0 || Marshal.ReadIntPtr(r, 96) != IntPtr.Zero)) sane++; };
        using var t = new Trace((_, _) => { }, () => false);
        var log = Zeroed(LogSize);
        var text = Marshal.StringToHGlobalUni(file);
        Marshal.WriteIntPtr(log, 0, text);
        Marshal.WriteInt32(log, 28, 0x10000000);
        Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(count));
        var reader = OpenTraceW(log);
        var opened = Marshal.GetLastWin32Error();
        var result = reader == Invalid ? $"open failed {opened}" : $"process {ProcessTrace(new[] { reader }, 1, IntPtr.Zero, IntPtr.Zero)}";
        GC.KeepAlive(count);
        return $"{result}, {all} events, {sane} sane";
    }
#endif

    public void Dispose()
    {
        _end.Set();
        _flushing?.Join(1000);
        if (_session != 0) Control(_session, 1);
        _session = 0;
        if (_reader != Invalid) CloseTrace(_reader);
        _reader = Invalid;
        _reading?.Join(2000);
        GC.KeepAlive(_callback);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void RecordCallback(IntPtr record);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint StartTraceW(out ulong session, string name, IntPtr properties);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint ControlTraceW(ulong session, string? name, IntPtr properties, uint what);
    [DllImport("advapi32")] private static extern uint EnableTraceEx2(ulong session, ref Guid provider, uint what, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
    [DllImport("advapi32", SetLastError = true)] private static extern ulong OpenTraceW(IntPtr log);
    [DllImport("advapi32")] private static extern uint ProcessTrace(ulong[] readers, uint count, IntPtr from, IntPtr to);
    [DllImport("advapi32")] private static extern uint CloseTrace(ulong reader);
}
