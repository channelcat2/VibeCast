using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace VibeCast;

/// <summary>
/// The names by which the VibeCasts of one Windows user find each other. One with settings of its own (VIBECAST_DATA), such as a check of a release, has
/// names of its own too, so that it neither keeps the person's VibeCast from opening nor brings it to the front. Part of VibeCast and of VibeCast.Updating.
/// </summary>
internal static class Names
{
    private static readonly string Own = After(Environment.GetEnvironmentVariable("VIBECAST_DATA"));

    /// <summary>This one has nothing to do with the VibeCast that the person uses.</summary>
    public static bool Apart => Own != "";

    public static string Of(string name) => name + Own;

    /// <summary>What comes after the names for a folder of settings. tools/starts.ps1 finds the text in here to know that a version can do this, and makes the same.</summary>
    internal static string After(string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return "";
        var whole = Path.GetFullPath(folder).TrimEnd('\\', '/').ToUpperInvariant();
        using var sha = SHA256.Create();
        return "." + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes("Names of a VibeCast apart: " + whole)), 0, 8).Replace("-", "");
    }

    /// <summary>The programs of this name that run from a folder or one in it.</summary>
    /// <param name="unknown">Also those that do not say where they run from, as one that was started as administrator.</param>
    public static IEnumerable<Process> From(string folder, string name, bool unknown = false)
    {
        var start = folder.TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcessesByName(name))
            if (FileOf(p) is { } file ? file.StartsWith(start, StringComparison.OrdinalIgnoreCase) : unknown) yield return p;
            else p.Dispose();
    }

    private static string? FileOf(Process p)
    {
        try { return p.MainModule?.FileName; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { return null; }
    }
}
