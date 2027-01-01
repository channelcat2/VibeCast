using System.Diagnostics;
using System.IO.Compression;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What tools/intact.ps1 refuses, so that no version goes out with damaged files, as 0.1.325 did.</summary>
public class ReleaseIntactTests
{
    [Fact]
    public async Task Damaged_files_are_refused()
    {
        var dir = Directory.CreateTempSubdirectory("vibecast-intact").FullName;
        try
        {
            var good = File.ReadAllBytes(typeof(ReleaseIntactTests).Assembly.Location);
            (string Name, string File, byte[] Bytes, bool Fine)[] every =
            [
                ("whole", "a.dll", good, true),
                ("zeros", "a.dll", new byte[good.Length], false), // As it was with 0.1.325: the right size, and nothing in it.
                ("cut", "a.dll", good[..(good.Length / 2)], false),
                ("empty", "a.exe", [], false),
                ("text", "a.dll", "not a library, but long enough to be looked at as if it were one"u8.ToArray(), false),
                ("data", "a.json", new byte[100], false),
                ("nothing", "a.txt", [], true),
            ];
            var script = $"$ErrorActionPreference = 'Stop'\n. '{Path.GetFullPath(Path.Combine(AppScreenTests.Source(), "..", "..", "tools", "intact.ps1"))}'\n";
            foreach (var e in every)
            {
                Directory.CreateDirectory(Path.Combine(dir, e.Name, "lib"));
                File.WriteAllBytes(Path.Combine(dir, e.Name, "lib", e.File), e.Bytes);
                ZipFile.CreateFromDirectory(Path.Combine(dir, e.Name), Path.Combine(dir, e.Name + ".zip"));
                foreach (var what in new[] { e.Name, e.Name + ".zip" }) script += $"try {{ Confirm-Intact '{Path.Combine(dir, what)}'; '{what} fine' }} catch {{ if ($_.Exception.Message -match 'not as they should be') {{ '{what} refused' }} else {{ $_ }} }}\n";
            }
            File.WriteAllText(Path.Combine(dir, "all.ps1"), script);
            using var run = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(dir, "all.ps1")]) { RedirectStandardOutput = true, CreateNoWindow = true })!;
            var said = await run.StandardOutput.ReadToEndAsync();
            await run.WaitForExitAsync();
            Assert.Equal(every.SelectMany(e => new[] { e.Name, e.Name + ".zip" }.Select(w => $"{w} {(e.Fine ? "fine" : "refused")}")), said.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));
        }
        finally { Directory.Delete(dir, true); }
    }
}
