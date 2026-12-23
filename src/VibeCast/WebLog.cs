using System.IO;

namespace VibeCast;

/// <summary>
/// Notes in web.log how long a streaming app took to open, and what went wrong in its TV layout. Never what was looked at: no titles,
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
