using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace VibeCast.RemoteHelper;

/// <summary>Talks to VibeCast, one short line at a time. Windows' Bluetooth is only listened to while VibeCast is there.</summary>
public sealed class Server
{
    /// <summary>Goes up when the lines change. VibeCast then offers to replace an older helper.</summary>
    public const int Version = 1;
    public const string Pipe = "VibeCast.Remote";
    private const int MostClients = 4, LongestLine = 100;

    private readonly SecurityIdentifier _user;
    private readonly object _lock = new();
    private readonly List<BlockingCollection<string>> _clients = new();
    private readonly Packets _packets;
    private readonly Func<Action<byte, byte[]>, Func<bool>, IDisposable> _listen;
    private IDisposable? _trace;
    private volatile bool _closed;

    public Server(SecurityIdentifier user, Func<Action<byte, byte[]>, Func<bool>, IDisposable> listen)
    {
        (_user, _listen) = (user, listen);
        _packets = new Packets(Say);
    }

    private static long Now => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

    public void Start() => new Thread(Accept) { IsBackground = true }.Start();

    public void Stop()
    {
        _closed = true;
        IDisposable? trace;
        lock (_lock) (trace, _trace) = (_trace, null);
        trace?.Dispose();
    }

    private void Accept()
    {
        while (!_closed)
        {
            try
            {
                var rules = new PipeSecurity();
                rules.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
                rules.AddAccessRule(new PipeAccessRule(_user, PipeAccessRights.ReadWrite, AccessControlType.Allow));
                rules.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
                var pipe = new NamedPipeServerStream(Pipe, PipeDirection.InOut, MostClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, rules);
                try { pipe.WaitForConnection(); }
                catch (IOException) { pipe.Dispose(); continue; }
                new Thread(() => Serve(pipe)) { IsBackground = true }.Start();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(1000); } // All places are taken.
        }
    }

    private void Serve(NamedPipeServerStream pipe)
    {
        var lines = new BlockingCollection<string>(200);
        try
        {
            lines.Add($"helper {Version}");
            new Thread(() => Write(pipe, lines)) { IsBackground = true }.Start();
            Join(lines);
            var line = new StringBuilder();
            for (int b; (b = pipe.ReadByte()) >= 0;)
            {
                if (b != '\n') { if (line.Append((char)b).Length > LongestLine) return; continue; }
                Obey(line.ToString().Trim());
                line.Clear();
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { /* VibeCast is gone. */ }
        finally
        {
            Leave(lines);
            lines.CompleteAdding();
            pipe.Dispose();
        }
    }

    private static void Write(Stream pipe, BlockingCollection<string> lines)
    {
        try
        {
            foreach (var line in lines.GetConsumingEnumerable())
            {
                var bytes = Encoding.ASCII.GetBytes(line + "\n");
                pipe.Write(bytes, 0, bytes.Length);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { pipe.Dispose(); }
    }

    private void Join(BlockingCollection<string> lines)
    {
        lock (_lock)
        {
            _clients.Add(lines);
            if (_trace is null && !_closed)
                try { _trace = _listen((kind, data) => { lock (_packets) _packets.Read(kind, data, Now); }, () => { lock (_packets) return _packets.Busy(Now); }); }
                catch (Win32Exception e) { lines.TryAdd($"error {e.NativeErrorCode}"); return; }
            lines.TryAdd("ready");
        }
    }

    private void Leave(BlockingCollection<string> lines)
    {
        IDisposable? trace = null;
        lock (_lock)
        {
            _clients.Remove(lines);
            if (_clients.Count == 0) (trace, _trace) = (_trace, null);
        }
        if (trace is null) return;
        trace.Dispose(); // Outside the lock, because it waits for the last packet, which may want to say something.
        lock (_packets) _packets.Forget();
    }

    private void Obey(string line)
    {
        // The only thing it can be asked: "remote 003B 0048", the range of attributes with the buttons of the remote that is about to be greeted.
        var words = line.Split(' ');
        if (words.Length != 3 || words[0] != "remote") return;
        if (!int.TryParse(words[1], NumberStyles.HexNumber, null, out var first) || !int.TryParse(words[2], NumberStyles.HexNumber, null, out var last) || first < 1 || last < first) return;
        lock (_packets) _packets.Expect(first, last, Now);
    }

    private void Say(string line)
    {
        BlockingCollection<string>[] all;
        lock (_lock) all = _clients.ToArray();
        foreach (var c in all)
            try { c.TryAdd(line); }
            catch (InvalidOperationException) { /* Just left. */ }
    }
}
