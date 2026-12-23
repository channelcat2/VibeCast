using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace VibeCast;

/// <summary>
/// Notes in web.log how long a streaming app took to open, and what went wrong in VibeCast's screen over it. Never what was looked at: no titles,
/// searches or addresses of pages.
/// </summary>
internal static class WebLog
{
    private static string LogFile => Path.Combine(Settings.Folder, "web.log");
    private static readonly Lock Turn = new();

    public static void Say(string app, string what)
    {
        lock (Turn)
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                if (new FileInfo(LogFile) is { Exists: true, Length: > 1 << 18 }) File.Delete(LogFile);
                File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {app}: {what}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>What the time was spent on between choosing a streaming app and seeing it.</summary>
internal sealed class WebSteps(string app)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<string> _steps = [];
    private long _last;

    private static string Seconds(long ms) => (ms / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);

    public void Next(string step)
    {
        var now = _clock.ElapsedMilliseconds;
        _steps.Add($"{step} {Seconds(now - _last)}");
        _last = now;
    }

    public void Say() => WebLog.Say(app, $"in sight after {Seconds(_clock.ElapsedMilliseconds)} s ({string.Join(", ", _steps)})");
}
