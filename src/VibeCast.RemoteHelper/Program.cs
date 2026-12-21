using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;

namespace VibeCast.RemoteHelper;

/// <summary>
/// Windows throws away the button presses of many Chromecast remotes, because they are shorter than the remote announced. They can only be seen in the
/// messages of Windows' Bluetooth driver, which takes an administrator. So this small program runs as a service, and does nothing but that.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            switch (args.FirstOrDefault())
            {
                case "service": ServiceBase.Run(new Helper()); return 0;
                case "install" when args.Length == 3: Setup.Install(args[1], args[2]); return 0;
                case "remove": Setup.Remove(false); return 0;
#if DEBUG
                case "etl": File.WriteAllText(args[2], Trace.ReadFile(args[1])); return 0;
                case "trace": using (var t = new Trace((_, _) => { }, () => true)) t.Start(); return 0; // Refused unless an administrator asks.
                case "above": File.WriteAllLines(args[2], new[] { args[1] }.Concat(Wake.Above(args[1])).Select(id => $"{id} {Wake.Get(id)?.ToString() ?? "no switch"}")); return 0;
                case "launch": return Launch.Start(WindowsIdentity.GetCurrent(TokenAccessLevels.MaximumAllowed).Token, args[1]) > 0 ? 0 : 1; // The same way as the service, for whoever asks.
                case "play": // After the time it lasts come the settings it begins with, such as "Home starts=1".
                    // Pretends that Windows reported the packets in a file, once a remote is expected.
                    var server = new Server(WindowsIdentity.GetCurrent().User!, (got, _) => { new Thread(() => Play(args[1], got)) { IsBackground = true }.Start(); return new MemoryStream(); },
                        new Keep(new InMemory(args.Skip(3))), _ => File.AppendAllText(args[1] + ".started", "started\n"), (_, _) => 1);
                    server.Start();
                    Thread.Sleep(int.Parse(args[2]));
                    return 0;
#endif
                default: return 87;
            }
        }
        catch (Win32Exception e) { return e.NativeErrorCode; }
        catch (Exception e) when (e is InvalidOperationException { InnerException: Win32Exception }) { return ((Win32Exception)e.InnerException!).NativeErrorCode; }
        catch (Exception e) { return e.HResult; }
    }

#if DEBUG
    private sealed class InMemory : Dictionary<string, string>, IStore
    {
        public InMemory(IEnumerable<string> begin) { foreach (var b in begin.Select(b => b.Split('='))) this[b[0]] = b[1]; }
        public string? Read(string name) { lock (this) return TryGetValue(name, out var v) ? v : null; }
        public void Write(string name, string? value) { lock (this) if (value is null) Remove(name); else this[name] = value; }
        public IEnumerable<string> Names { get { lock (this) return Keys.ToList(); } }
    }

    private static void Play(string file, Action<byte, byte[]> got)
    {
        foreach (var words in File.ReadAllLines(file).Select(l => l.Split(' ')))
        {
            Thread.Sleep(int.Parse(words[0]));
            got(byte.Parse(words[1]), words[2].Split('-').Select(h => Convert.ToByte(h, 16)).ToArray());
        }
    }
#endif

    private sealed class Helper : ServiceBase
    {
        private Server? _server;
        private readonly ManualResetEvent _end = new(false);

        public Helper() => ServiceName = Setup.Service;

        protected override void OnStart(string[] args)
        {
            if (Setup.User is not { } user) throw new InvalidOperationException("Not set up.");
            _server = new Server(user, (got, busy) => { var t = new Trace(got, busy); t.Start(); return t; },
                new Keep(new Setup.Stored()), gone => { if (Setup.Anchor is { } anchor) Launch.VibeCast(user, anchor, gone); }, Wake.Allow);
            _server.Start();
            new Thread(Watch) { IsBackground = true }.Start();
        }

        /// <summary>When VibeCast was removed without turning this off, it goes too, and puts Windows' settings back.</summary>
        private void Watch()
        {
            for (var gone = 0; gone < 3;)
            {
                if (_end.WaitOne(TimeSpan.FromMinutes(2))) return;
                if (Setup.Anchor is not { } anchor || File.Exists(anchor)) { if (_end.WaitOne(TimeSpan.FromHours(6))) return; gone = 0; }
                else gone++;
            }
            try { Setup.Remove(true); }
            catch (Exception) { return; } // Tried again at the next start.
            Stop();
        }

        protected override void OnStop() { _end.Set(); _server?.Stop(); }
    }
}
