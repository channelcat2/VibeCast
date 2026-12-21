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

/// <summary>Talks to VibeCast, one short line at a time. Windows' Bluetooth is listened to while VibeCast is there, and for a moment after, because it may be restarting into a new version.
/// When Home is to start VibeCast, it goes on listening for the remotes it knows, and tells nobody about anything else.</summary>
public sealed class Server
{
    /// <summary>Goes up when the lines change. VibeCast then offers to replace an older helper.</summary>
    public const int Version = 4;
    public const string Pipe = "VibeCast.Remote";
    private const int MostClients = 4, LongestLine = 100, LingerMs = 120000, AgainMs = 3000;

    private readonly SecurityIdentifier _user;
    private readonly object _lock = new(), _changing = new(); // The second while listening begins or ends. Never taken inside the others.
    private readonly Timer _leaving;
    private readonly List<BlockingCollection<string>> _clients = new();
    private readonly Packets _packets;
    private readonly Func<Action<byte, byte[]>, Func<bool>, IDisposable> _listen;
    private IDisposable? _trace;
    private volatile bool _closed, _starts;
    private readonly Keep _keep;
    private readonly Action<Func<bool>>? _start;
    private readonly Func<IReadOnlyCollection<string>, Action<string>, int> _allow;
    private readonly object _waking = new();
    private long _started = -AgainMs - 1;

    /// <param name="start">Starts VibeCast, unless what it is given says that this is no longer wanted.</param>
    /// <param name="allow">Lets the remotes with these addresses wake the PC, and says which devices could not before.</param>
    public Server(SecurityIdentifier user, Func<Action<byte, byte[]>, Func<bool>, IDisposable> listen, Keep keep, Action<Func<bool>>? start, Func<IReadOnlyCollection<string>, Action<string>, int> allow)
    {
        (_user, _listen, _keep, _start, _allow) = (user, listen, keep, start, allow);
        _packets = new Packets(Say, Learned);
        foreach (var r in keep.Remotes) _packets.Remember(r);
        _starts = keep.Starts;
        _leaving = new Timer(_ => End());
    }

    private static long Now => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

    public void Start()
    {
        new Thread(Accept) { IsBackground = true }.Start();
        ListenAlone();
        LetWake();
    }

    /// <summary>Listens although VibeCast is not there, if that is wanted.</summary>
    private void ListenAlone()
    {
        lock (_changing)
            if (_starts && _trace is null && !_closed && _keep.Remotes.Count > 0)
                try { Listen(); }
                catch (Win32Exception) { /* VibeCast hears about it when it comes. */ }
    }

    // With nobody there, only Home matters, and a quarter of a second does not. That spares the processor.
    private void Listen() => _trace = _listen((kind, data) => { lock (_packets) _packets.Read(kind, data, Now); }, () => { if (Alone) return false; lock (_packets) return _packets.Busy(Now); });

    private bool Alone { get { lock (_lock) return _clients.Count == 0; } }

    private void Learned(KnownRemote r) => ThreadPool.QueueUserWorkItem(_ =>
    {
        _keep.Add(r);
        LetWake();
    });

    /// <summary>Not on the thread that asks, because Windows takes its time.</summary>
    public void LetWake() => ThreadPool.QueueUserWorkItem(_ =>
    {
        lock (_waking)
        {
            if (_closed) return;
            if (_keep.Wakes) Tell($"wake {_allow(_keep.Remotes.Select(r => r.Label).ToList(), _keep.AddChanged)}");
            else foreach (var id in _keep.Changed) if (Wake.Set(id, false)) _keep.RemoveChanged(id);
        }
    });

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
                try { Listen(); }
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
            if (_starts && !_closed && _keep.Remotes.Count > 0) return; // Home is still wanted.
            _trace?.Dispose(); // Waits for the last packet, which may want to say something.
            _trace = null;
            lock (_packets) _packets.Forget();
        }
    }

    private void Obey(string line)
    {
        // What it can be asked: "start 1" and "wake 1", or 0, for its two settings. "forget label", when a remote is removed. And "remote 003B 0048 label", the range of attributes with the buttons of the remote that is about to be greeted, and a name to say back.
        var words = line.Split(' ');
        switch (words[0])
        {
            case "start" when words.Length == 2: _keep.Starts = _starts = words[1] == "1"; return;
            case "wake" when words.Length == 2: _keep.Wakes = words[1] == "1"; LetWake(); return;
            case "forget" when words.Length == 2: _keep.Forget(words[1]); lock (_packets) _packets.Drop(words[1]); return;
        }
        if (words.Length is not (3 or 4) || words[0] != "remote") return;
        if (!int.TryParse(words[1], NumberStyles.HexNumber, null, out var first) || !int.TryParse(words[2], NumberStyles.HexNumber, null, out var last) || first < 1 || last < first) return;
        lock (_packets) _packets.Expect(first, last, Now, words.Length > 3 ? words[3] : "");
    }

    private void Say(string line)
    {
        // VibeCast itself knows what to do with Home while it is there.
        if (_starts && _start is not null && Packets.IsHome(line) && Alone && Now - _started > AgainMs)
        {
            _started = Now;
            new Thread(() =>
            {
                try { _start(() => !Alone); }
                catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException) { /* The next press tries again. */ }
            }) { IsBackground = true }.Start();
        }
        Tell(line);
    }

    private void Tell(string line)
    {
        BlockingCollection<string>[] all;
        lock (_lock) all = _clients.ToArray();
        foreach (var c in all)
            try { c.TryAdd(line); }
            catch (InvalidOperationException) { /* Just left. */ }
    }
}
