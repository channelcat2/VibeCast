using System;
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
                case "play": // Pretends that Windows reported the packets in a file, once a remote is expected.
                    var server = new Server(WindowsIdentity.GetCurrent().User!, (got, _) => { new Thread(() => Play(args[1], got)) { IsBackground = true }.Start(); return new MemoryStream(); });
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
            _server = new Server(user, (got, busy) => { var t = new Trace(got, busy); t.Start(); return t; });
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
