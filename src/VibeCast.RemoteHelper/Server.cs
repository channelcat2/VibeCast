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

/// <summary>Talks to VibeCast, one short line at a time. Windows' Bluetooth is only listened to while VibeCast is there, and for a moment after, because it may be restarting into a new version.</summary>
public sealed class Server
{
    /// <summary>Goes up when the lines change. VibeCast then offers to replace an older helper.</summary>
    public const int Version = 3;
    public const string Pipe = "VibeCast.Remote";
    private const int MostClients = 4, LongestLine = 100, LingerMs = 120000;

    private readonly SecurityIdentifier _user;
    private readonly object _lock = new(), _changing = new(); // The second while listening begins or ends. Never taken inside the others.
    private readonly Timer _leaving;
    private readonly List<BlockingCollection<string>> _clients = new();
    private readonly Packets _packets;
    private readonly Func<Action<byte, byte[]>, Func<bool>, IDisposable> _listen;
    private IDisposable? _trace;
    private volatile bool _closed;

    public Server(SecurityIdentifier user, Func<Action<byte, byte[]>, Func<bool>, IDisposable> listen)
    {
        (_user, _listen) = (user, listen);
        _packets = new Packets(Say);
        _leaving = new Timer(_ => End());
    }

    private static long Now => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

    public void Start() => new Thread(Accept) { IsBackground = true }.Start();

    public void Stop()
    {
        _closed = true;
        End();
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
        lock (_changing)
        {
            _leaving.Change(Timeout.Infinite, Timeout.Infinite);
            if (_trace is null && !_closed)
                try { _trace = _listen((kind, data) => { lock (_packets) _packets.Read(kind, data, Now); }, () => { lock (_packets) return _packets.Busy(Now); }); }
                catch (Win32Exception e) { lines.TryAdd($"error {e.NativeErrorCode}"); return; }
            lock (_packets) // So that nothing is said between the two.
            {
                lines.TryAdd("ready");
                foreach (var line in _packets.Followed()) lines.TryAdd(line);
                lock (_lock) _clients.Add(lines);
            }
        }
    }

    private void Leave(BlockingCollection<string> lines)
    {
        lock (_changing)
        {
            bool last;
            lock (_lock) last = _clients.Remove(lines) && _clients.Count == 0;
            if (last && !_closed) _leaving.Change(LingerMs, Timeout.Infinite);
        }
    }

    /// <summary>Nobody came back, or the service ends.</summary>
    private void End()
    {
        lock (_changing)
        {
            lock (_lock) if (_clients.Count > 0 && !_closed) return; // Came back just now.
            _trace?.Dispose(); // Waits for the last packet, which may want to say something.
            _trace = null;
            lock (_packets) _packets.Forget();
        }
    }

    private void Obey(string line)
    {
        // The only thing it can be asked: "remote 003B 0048 label", the range of attributes with the buttons of the remote that is about to be greeted, and a name to say back.
        var words = line.Split(' ');
        if (words.Length is not (3 or 4) || words[0] != "remote") return;
        if (!int.TryParse(words[1], NumberStyles.HexNumber, null, out var first) || !int.TryParse(words[2], NumberStyles.HexNumber, null, out var last) || first < 1 || last < first) return;
        lock (_packets) _packets.Expect(first, last, Now, words.Length > 3 ? words[3] : "");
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
