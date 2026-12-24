using System.Diagnostics;
using System.Security;
using System.Text;
using Xunit;

namespace VibeCast.Tests;

/// <summary>What tools/release.ps1 does when tests fail, with pretended results. Nothing is built, tested or released here.</summary>
public class ReleaseAgainTests
{
    private const string Busy = "Some.Tests.Busy", Slow = "Some.Tests.Slow", One = "Some.Tests.Case(id: \"one|1\")", Two = "Some.Tests.Case(id: \"two\")", Fine = "Some.Tests.Fine";

    /// <param name="First">Which tests failed at first. Null for a run without results.</param>
    /// <param name="Second">Which failed the second time.</param>
    /// <param name="Asked">The filter of the second run, or nothing when there must be none.</param>
    private sealed record Case(string Name, int Code, string? First, string Second, int SecondCode, string Asked, bool GoesOn);

    [Fact]
    public async Task Only_a_few_failures_get_one_more_try()
    {
        const string busy = "FullyQualifiedName=Some.Tests.Busy", cases = "FullyQualifiedName=Some.Tests.Case";
        string all = Run([Fine]), cut = Run([Fine], Busy)[..400];
        Case[] every =
        [
            new("all passed", 0, all, "", 0, "", true),
            new("one, then passed", 1, Run([Fine], Busy), Run([Busy]), 0, busy, true),
            new("three, then passed", 1, Run([Fine], Busy, One, Two), Run([Busy, One, Two]), 0, busy + "|" + cases, true),
            new("four", 1, Run([Fine], Busy, Slow, One, Two), "", 0, "", false),
            new("one fails again", 1, Run([Fine], Busy, One), Run([Busy, Two], One), 1, busy + "|" + cases, false),
            new("another case fails", 1, Run([Fine, Two], One), Run([One], Two), 1, cases, false),
            new("no tests the second time", 1, Run([Fine], Busy), Run([]), 0, busy, false),
            new("no results the second time", 1, Run([Fine], Busy), "", 0, busy, false),
            new("one is missing the second time", 1, Run([Fine], Busy, One), Run([Busy]), 0, busy + "|" + cases, false),
            new("no results", 1, null, "", 0, "", false),
            new("results that are cut off", 1, cut, "", 0, "", false),
            new("a crash after one failure", 1, Run([Fine], Busy).Replace("<RunInfos>", "<RunInfos><RunInfo outcome=\"Error\"><Text>The active test run was aborted.</Text></RunInfo>"), "", 0, "", false),
            new("fewer results than tests", 1, Run([Fine], Busy).Replace("total=\"2\"", "total=\"9\""), "", 0, "", false),
            new("failed without a failed test", 1, all, "", 0, "", false),
        ];
        var dir = Directory.CreateTempSubdirectory("vibecast-again").FullName;
        try
        {
            var script = new StringBuilder($"$ErrorActionPreference = 'Stop'\n. '{Path.GetFullPath(Path.Combine(AppScreenTests.Source(), "..", "..", "tools", "again.ps1"))}'\n");
            for (var i = 0; i < every.Length; i++)
            {
                var c = every[i];
                if (c.First is not null) File.WriteAllText(Path.Combine(dir, $"{i}-first.trx"), c.First);
                if (c.Second != "") File.WriteAllText(Path.Combine(dir, $"{i}-given.trx"), c.Second);
                File.WriteAllText(Path.Combine(dir, $"{i}-second.trx"), Run([Busy, Slow, One, Two])); // Of an earlier release. It must not count.
                script.Append($$"""
                    $asked = ''; $end = 'goes on'
                    try { Confirm-Tests {{c.Code}} '{{dir}}\{{i}}-first.trx' '{{dir}}\{{i}}-second.trx' { param($Filter, $File) $script:asked += $Filter; if (Test-Path '{{dir}}\{{i}}-given.trx') { Copy-Item '{{dir}}\{{i}}-given.trx' $File }; {{c.SecondCode}} } 6> '{{dir}}\{{i}}-said.txt' } catch { $end = 'stops' }
                    "{{i}};$end;$asked"

                    """);
            }
            File.WriteAllText(Path.Combine(dir, "all.ps1"), script.ToString());
            using var run = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(dir, "all.ps1")]) { RedirectStandardOutput = true, CreateNoWindow = true })!;
            var said = await run.StandardOutput.ReadToEndAsync();
            await run.WaitForExitAsync();
            Assert.Equal(every.Select((c, i) => $"{c.Name}: {(c.GoesOn ? "goes on" : "stops")};{c.Asked}"),
                said.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim().Split(';', 2)).Select(l => $"{every[int.Parse(l[0])].Name}: {l[1]}"));
            // Whoever releases sees which ones they were.
            var told = File.ReadAllText(Path.Combine(dir, "2-said.txt"));
            Assert.Contains("PASSED ONLY ON THE SECOND TRY", told);
            Assert.All([Busy, One, Two], name => Assert.Contains(name, told));
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>A file of results as "dotnet test" writes it.</summary>
    private static string Run(string[] passed, params string[] failed)
    {
        var all = passed.Select(n => (Name: n, How: "Passed")).Concat(failed.Select(n => (Name: n, How: "Failed"))).ToArray();
        string X(string s) => SecurityElement.Escape(s);
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>{string.Concat(all.Select((t, i) => $"<UnitTestResult testId=\"{i}\" testName=\"{X(t.Name)}\" outcome=\"{t.How}\" />"))}</Results>
              <TestDefinitions>{string.Concat(all.Select((t, i) => $"<UnitTest name=\"{X(t.Name)}\" id=\"{i}\"><TestMethod className=\"Some.Tests\" name=\"{X(t.Name["Some.Tests.".Length..].Split('(')[0])}\" /></UnitTest>"))}</TestDefinitions>
              <ResultSummary outcome="{(failed.Length > 0 ? "Failed" : "Completed")}"><Counters total="{all.Length}" failed="{failed.Length}" />
                <RunInfos>{string.Concat(failed.Select(n => $"<RunInfo outcome=\"Error\"><Text>{X(n)} [FAIL]</Text></RunInfo>"))}</RunInfos></ResultSummary>
            </TestRun>
            """;
    }
}
