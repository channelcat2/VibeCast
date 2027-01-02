using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading.Channels;
using System.Windows.Threading;

namespace VibeCast;

/// <summary>
/// The connection to the remote helper, a Windows service of VibeCast's own that sees the button presses Windows throws away (see src/VibeCast.RemoteHelper).
/// It is only there when somebody turned it on. Everything happens on the thread that made this.
/// </summary>
public sealed class RemoteHelper
{
    /// <summary>The version that comes with this VibeCast.</summary>
    public const int Newest = 4; // Older ones work too. 1 loses the press that wakes a remote, 2 forgets the remote when VibeCast restarts, and 3 cannot start VibeCast or let the remote wake the PC.
    private const string Pipe = "VibeCast.Remote", Program = "VibeCast.RemoteHelper.exe";

    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private CancellationTokenSource? _wanted;
    private NamedPipeClientStream? _pipe;
    private bool _starts, _wakes;
    private bool _ready, _old, _labels, _settable, _busy;
    private int _error;

    /// <summary>It is on this PC.</summary>
    public bool Installed { get; private set; } = Find();
    /// <summary>Windows still hides the presses. It reads its settings when the Bluetooth adapter is plugged in, or at a start.</summary>
    public bool NeedsRestart { get; private set; }
    /// <summary>It listens, and can be told about a remote.</summary>
    public bool Ready => _ready;
    public bool Old => _old;
    /// <summary>The version of the one that answered last. Null until then.</summary>
    public int? Running { get; private set; }
    /// <summary>It is being installed or removed, or Windows is asking about that.</summary>
    public bool Busy => _busy;
    /// <summary>How many parts of the remotes can wake the PC as far as Windows knows. Null until the helper has looked.</summary>
    public int? Wakers { get; private set; }

    public string Status => _busy ? "Please wait…" : !Installed ? "Off" : NeedsRestart ? "Action needed" : _error != 0 ? $"Error {_error}" : _wanted is not null && !_ready ? "Not responding" : _old ? "Update available" : "On";

    public event Action? Changed;
    /// <summary>Something it said, such as "button 010 07".</summary>
    public event Action<string>? Said;

    /// <summary>How many milliseconds a press waited here until somebody had time for it.</summary>
    public event Action<long>? Waited;

    private static bool Find()
    {
#if DEBUG
        if (Dev.Size is not null) return false; // A test copy has nothing to do with the real one.
#endif
        return HelperService.IsOurs(Names.Apart, HelperService.IsThere);
    }

    // ---- Turning it on and off ----

    /// <summary>Sets it up. Windows asks for an administrator. Says what went wrong, or nothing.</summary>
    public async Task<string?> TurnOn()
    {
        // Velopack keeps Update.exe as long as VibeCast is installed. The folder beside it is replaced with every update.
        var update = Path.Combine(AppContext.BaseDirectory, "..", "Update.exe");
        var anchor = Path.GetFullPath(File.Exists(update) ? update : Environment.ProcessPath!);
        using var me = WindowsIdentity.GetCurrent();
        var fresh = !Installed;
        var wrong = await Run(Path.Combine(AppContext.BaseDirectory, Program), $"install {me.User!.Value} \"{anchor}\"");
        if (wrong is null) (Running, _old) = (null, false); // The new one says so itself.
        if (wrong is null && fresh) NeedsRestart = true; // Until the first press says otherwise.
        Changed?.Invoke();
        return wrong;
    }

    /// <summary>Takes it away, with everything it changed.</summary>
    public async Task<string?> TurnOff()
    {
        var wrong = await Run(Placed, "remove");
        if (wrong is null) (NeedsRestart, _old, _error) = (false, false, 0);
        Changed?.Invoke();
        return wrong;
    }

    /// <summary>VibeCast is being removed. The helper asks for an administrator by itself, and is gone later on even if nobody agrees.</summary>
    public static void Leave()
    {
        if (!Find()) return;
        try { Process.Start(new ProcessStartInfo(Placed, "remove") { UseShellExecute = true, Verb = "runas" })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { /* It notices by itself that VibeCast is gone. */ }
    }

    private static string Placed => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VibeCast Remote Helper", Program);

    private const string Refused = "Administrator permission is required. Nothing was changed.";

#if DEBUG
    /// <summary>How often Windows would have asked for an administrator, and whether the answer is no.</summary>
    internal int Prompts { get; private set; }
    internal bool Refuses { get; set; }
    internal void PretendOld(int version) { (Installed, Running, _old) = (true, version, version < Newest); Changed?.Invoke(); }
#endif
    private async Task<string?> Run(string program, string arguments)
    {
        if (_busy) return "A change is already in progress.";
#if !DEBUG
        if (Names.Apart) return "This VibeCast has its own settings folder, so it leaves the helper alone.";
#endif
        _busy = true;
        Changed?.Invoke();
#if DEBUG
        // A test never installs anything, and Windows never asks anybody.
        Prompts++;
        await Task.Delay(200);
        _busy = false;
        if (!Refuses) Installed = arguments != "remove";
        return Refuses ? Refused : null;
#else
        try
        {
            using var p = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = true, Verb = "runas" });
            if (p is null) return "Windows couldn't start it.";
            await p.WaitForExitAsync();
            return p.ExitCode == 0 ? null : $"It ended with error {p.ExitCode}: {new Win32Exception(p.ExitCode).Message}";
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? Refused : e.Message; }
        finally
        {
            _busy = false;
            Installed = Find();
        }
#endif
    }

    // ---- Talking to it ----

    /// <summary>Stays in touch with it as long as there is a remote. It listens to Bluetooth only during that time.</summary>
    public void Connect()
    {
        if (_wanted is not null) return;
        _wanted = new CancellationTokenSource();
        _ = Stay(_wanted.Token);
    }

    public void Disconnect()
    {
        _wanted?.Cancel();
        _wanted = null;
        _pipe?.Dispose();
        _pipe = null;
        _ready = false;
    }

    private async Task Stay(CancellationToken end)
    {
        for (var tries = 1; !end.IsCancellationRequested; tries++)
        {
#if DEBUG
            if (Dev.Size is null ? Installed : !HelperService.IsThere) // A check only has one that plays packets or is pretended, and the real one would answer by the same name.
#else
            if (Installed)
#endif
                try
                {
                    using var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
                    await pipe.ConnectAsync(500, end);
                    _pipe = pipe;
                    using var reader = new StreamReader(pipe, Encoding.ASCII);
                    // Read on another thread, so that it is known how long a press waited for this one.
                    var lines = Channel.CreateUnbounded<(string Line, long At)>();
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            while (await reader.ReadLineAsync(end) is { } line) lines.Writer.TryWrite((line, Environment.TickCount64));
                            lines.Writer.TryComplete();
                        }
                        catch (Exception e) { lines.Writer.TryComplete(e); } // Comes out below.
                    }, CancellationToken.None);
                    await foreach (var (line, at) in lines.Reader.ReadAllAsync(end))
                    {
                        if (_pipe != pipe) continue;
                        if (line.StartsWith("button", StringComparison.Ordinal)) Waited?.Invoke(Environment.TickCount64 - at);
                        Hear(line);
                    }
                }
                catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException or InvalidOperationException) { Debug.WriteLine(e.Message); }
            if (end.IsCancellationRequested) return;
            if (_ready) { _ready = false; tries = 0; Said?.Invoke("gone"); Changed?.Invoke(); }
            try { await Task.Delay(tries < 6 ? 400 : 3000, end); } catch (OperationCanceledException) { return; }
        }
    }

    private void Hear(string line)
    {
        var words = line.Split(' ');
        switch (words[0])
        {
            case "helper":
                var version = words.Length > 1 && int.TryParse(words[1], out var v) ? v : 0;
                Running = version;
                (_old, _labels, _settable) = (version < Newest, version >= 3, version >= 4);
                break;
            case "ready": (_ready, _error) = (true, 0); Tell(); break;
            case "wake": Wakers = words.Length > 1 && int.TryParse(words[1], out var parts) ? parts : null; break;
            case "error": _error = words.Length > 1 && int.TryParse(words[1], out var e) ? e : 1; _pipe?.Dispose(); break; // Tried again in a moment.
            case "hidden": NeedsRestart = true; break;
            case "button" when NeedsRestart: NeedsRestart = false; break;
            case "button": Said?.Invoke(line); return; // Nothing about the helper changed.
        }
        Said?.Invoke(line);
        Changed?.Invoke();
    }

    /// <summary>Windows has just read its settings again. If it still hides the presses, the first one will say so.</summary>
    public void AdapterArrived()
    {
        if (!NeedsRestart) return;
        NeedsRestart = false;
        Changed?.Invoke();
    }

    /// <summary>Tells it which attributes have the buttons of the remote that is greeted next. It says the label back with that remote, also to the next VibeCast.</summary>
    public Task Expect(int first, int last, string label) => Send($"remote {first:X4} {last:X4}{(_labels ? " " + label : "")}");

    /// <summary>What it does while VibeCast is closed: start it when Home is pressed, and let the remote wake the PC.</summary>
    public void Set(bool starts, bool wakes)
    {
        if ((starts, wakes) == (_starts, _wakes)) return;
        (_starts, _wakes) = (starts, wakes);
        Tell();
    }

    private void Tell() { if (_settable) _ = Send($"start {(_starts ? 1 : 0)}\nwake {(_wakes ? 1 : 0)}"); }

    /// <summary>The remote was removed from this PC.</summary>
    public Task Forget(string label) => _settable ? Send("forget " + label) : Task.CompletedTask;

    private async Task Send(string line)
    {
        if (_pipe is not { } pipe || !_ready) return;
        try { await pipe.WriteAsync(Encoding.ASCII.GetBytes(line + "\n")); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { Debug.WriteLine(e.Message); }
    }

#if DEBUG
    internal void Pretend(bool installed, bool restart) { (Installed, NeedsRestart) = (installed, restart); Changed?.Invoke(); }
#endif
}
