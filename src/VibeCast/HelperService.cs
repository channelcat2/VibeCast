using Microsoft.Win32;

namespace VibeCast;

/// <summary>The remote helper as Windows knows it. There is one for the whole PC, and it takes its settings from whoever talks to it.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class HelperService
{
    public static bool IsThere
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\VibeCastRemote");
            return key is not null;
        }
    }

    /// <summary>One with settings of its own, such as a check, would turn off "Home opens VibeCast" for the VibeCast that the person uses. To it there is no helper.</summary>
    public static bool IsOurs(bool apart, bool there) => there && !apart;
}
