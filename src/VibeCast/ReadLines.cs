using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Subtitles that were pictures, as they were read. Reading them takes a while, so the last ones are kept on this PC.</summary>
internal static class ReadLines
{
    private const int Most = 60;
    private static string Folder => Path.Combine(Settings.Folder, "read-subtitles");
    // The address of a file on the server has the time of its last change in it.
    private static string Of(string file, string stream) => Path.Combine(Folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"1 {file} {stream}")))[..32] + ".txt");

    public static async Task<List<SubtitleLine>?> Get(string file, string stream)
    {
        try
        {
            var path = Of(file, stream);
            if (!File.Exists(path)) return null;
            var lines = new List<SubtitleLine>();
            foreach (var line in await File.ReadAllLinesAsync(path).ConfigureAwait(false))
                if (line.IndexOf('\t') is > 0 and var tab && long.TryParse(line.AsSpan(0, tab), NumberStyles.None, CultureInfo.InvariantCulture, out var ms)) lines.Add(new(TimeSpan.FromMilliseconds(ms), line[(tab + 1)..]));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return lines.Count > 0 ? lines : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static async Task Keep(string file, string stream, IReadOnlyList<SubtitleLine> lines)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Of(file, stream);
            await File.WriteAllLinesAsync(path + ".new", lines.Select(l => $"{(long)l.At.TotalMilliseconds}\t{l.Text.ReplaceLineEndings(" ")}")).ConfigureAwait(false);
            File.Move(path + ".new", path, true);
            foreach (var old in new DirectoryInfo(Folder).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).Skip(Most)) old.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
