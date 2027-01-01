using System.Diagnostics;
using Xunit;

namespace VibeCast.Tests;

/// <summary>A VibeCast with settings of its own stays apart from the one that the person uses.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class NamesTests
{
    [Fact]
    public void Without_a_folder_of_its_own_the_names_stay_as_every_version_has_them()
    {
        Assert.Equal("", Names.After(null));
        Assert.Equal("", Names.After(""));
    }

    /// <summary>The same ones as Get-OwnName in tools/starts.ps1 gives, which looks for them.</summary>
    [Fact]
    public void Each_folder_has_its_own_however_it_is_written()
    {
        var one = Names.After(@"C:\Checks\data");
        Assert.Matches(@"^\.[0-9A-F]{16}$", one);
        Assert.Equal(one, Names.After(@"c:\checks\DATA\"));
        Assert.Equal(one, Names.After(@"C:\Checks\other\..\data"));
        Assert.NotEqual(one, Names.After(@"C:\Checks\data2"));
        Assert.Equal(one, Ask(@". .\tools\starts.ps1; Get-OwnName '' 'C:\Checks\data\'"));
    }

    private static string Ask(string command)
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "tools", "starts.ps1"))) at = Path.GetDirectoryName(at)!;
        using var p = Process.Start(new ProcessStartInfo("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", command]) { WorkingDirectory = at, RedirectStandardOutput = true, CreateNoWindow = true })!;
        return p.StandardOutput.ReadToEnd().Trim();
    }

    [Fact]
    public void Only_programs_of_the_same_folder_are_found()
    {
        using var me = Process.GetCurrentProcess();
        var at = Path.GetDirectoryName(me.MainModule!.FileName)!;
        Assert.Contains(Names.From(at, me.ProcessName), p => p.Id == me.Id);
        Assert.Contains(Names.From(at.ToUpperInvariant() + "\\", me.ProcessName), p => p.Id == me.Id);
        Assert.DoesNotContain(Names.From(at[..^1], me.ProcessName), p => p.Id == me.Id); // One whose name only begins the same.
        Assert.DoesNotContain(Names.From(Path.GetTempPath(), me.ProcessName), p => p.Id == me.Id);
    }

    [Fact]
    public void The_helper_is_only_for_the_one_that_the_person_uses()
    {
        Assert.True(HelperService.IsOurs(apart: false, there: true));
        Assert.False(HelperService.IsOurs(apart: true, there: true));
        Assert.False(HelperService.IsOurs(apart: false, there: false));
    }
}
