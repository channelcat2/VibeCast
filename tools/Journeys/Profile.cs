using System.Diagnostics;
using System.Text;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

/// <summary>Looks a thousand times a second at what the thread of the page is doing, from the start of the app to its end, and tells what held it up in each of the longest waits.</summary>
internal static class Profile
{
    private const double Long = 80; // Milliseconds.

    public static async Task<string> Watch(string data)
    {
        DiagnosticsClient? client = null;
        for (var clock = Stopwatch.StartNew(); client is null && clock.Elapsed < TimeSpan.FromSeconds(20); await Task.Delay(5))
            foreach (var id in DiagnosticsClient.GetPublishedProcesses())
            {
                try
                {
                    using var p = Process.GetProcessById(id);
                    if (p.ProcessName != "VibeCast") continue;
                    var c = new DiagnosticsClient(id);
                    if (c.GetProcessEnvironment() is var e && e.GetValueOrDefault("VIBECAST_DATA") == data && Parent(p) == "VibeCast") client = c;
                }
                catch (Exception) { } // It is just starting or ending.
                if (client is not null) break;
            }
        if (client is null) return "The app was not found to look at.";
        var file = Path.Combine(data, "profile.nettrace");
        using (var session = client.StartEventPipeSession([new("Microsoft-DotNETCore-SampleProfiler", System.Diagnostics.Tracing.EventLevel.Informational),
            new("Microsoft-Windows-DotNETRuntime", System.Diagnostics.Tracing.EventLevel.Verbose, (long)(ClrTraceEventParser.Keywords.Jit | ClrTraceEventParser.Keywords.Loader | ClrTraceEventParser.Keywords.NGen))], true, 512))
        await using (var f = File.Create(file)) await session.EventStream.CopyToAsync(f);
        return Tell(file);
    }

    private static string? Parent(Process p)
    {
        using var q = Process.Start(new ProcessStartInfo("powershell", $"-NoProfile -Command \"(Get-Process -Id (Get-CimInstance Win32_Process -Filter 'ProcessId={p.Id}').ParentProcessId).ProcessName\"") { RedirectStandardOutput = true, UseShellExecute = false })!;
        return q.StandardOutput.ReadToEnd().Trim();
    }

    private static string Tell(string file)
    {
        var said = new StringBuilder();
        using var log = new TraceLog(TraceLog.CreateFromEventPipeDataFile(file));
        // The thread of the page is the one whose stacks begin at Main.
        var samples = log.Events.Where(e => e.ProviderName == "Microsoft-DotNETCore-SampleProfiler" && e.CallStack() is not null)
            .Select(e => (e.ThreadID, At: e.TimeStampRelativeMSec, Stack: Frames(e.CallStack()))).Where(s => s.Stack.Any(f => f.Contains("VibeCast.Program.Main"))).ToList();
        said.AppendLine($"{samples.Count} looks at the page");
        // One piece of work is what lies between two looks at which it waited for the next.
        var pieces = new List<List<(double At, List<string> Stack)>>();
        List<(double, List<string>)>? now = null;
        foreach (var s in samples)
        {
            var at = s.Stack.FindIndex(f => f.Contains("DispatcherOperation.Invoke") || f.Contains("Dispatcher.WndProc"));
            var rests = s.Stack[^1].Contains("GetMessage") || at < 0;
            if (rests) { now = null; continue; }
            if (now is null) pieces.Add(now = []);
            now.Add((s.At, s.Stack));
        }
        foreach (var p in pieces.Where(p => p[^1].At - p[0].At > Long).OrderByDescending(p => p[^1].At - p[0].At).Take(8))
        {
            said.AppendLine($"\n{p[^1].At - p[0].At:0} ms at {p[0].At / 1000:0.0} s");
            Branch(said, [.. p.Select(s => s.Stack)], 0, p.Count, 0);
        }
        return said.ToString();
    }

    private static void Branch(StringBuilder said, List<List<string>> stacks, int depth, int all, int indent)
    {
        if (indent > 26) return;
        foreach (var g in stacks.Where(s => s.Count > depth).GroupBy(s => s[depth]).Where(g => g.Count() > all * 0.08).OrderByDescending(g => g.Count()))
        {
            var ours = g.Key.StartsWith("VibeCast") || depth == g.Max(s => s.Count) - 1;
            // Only our own code, and where it goes from there.
            var shows = ours || g.Any(s => s.Count > depth + 1) && depth > 0 && stacks[0][depth - 1].StartsWith("VibeCast");
            if (shows) said.AppendLine($"{new string(' ', indent)}{g.Count() * 100 / all,3}% {g.Key}");
            Branch(said, [.. g], depth + 1, all, indent + (shows ? 1 : 0));
        }
    }

    private static List<string> Frames(TraceCallStack? s)
    {
        var all = new List<string>();
        for (; s is not null; s = s.Caller) all.Add(s.CodeAddress.FullMethodName is { Length: > 0 } m ? m.Split('(')[0] : s.CodeAddress.ModuleName);
        all.Reverse();
        return all;
    }
}
