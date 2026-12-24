using System.Runtime.InteropServices;

namespace VibeCast;

/// <summary>How fast the graphics card runs just now. It only asks, and only cards of NVIDIA answer. A card with little to do runs slowly, and then the same picture takes longer.</summary>
internal static class CardClock
{
    private static nint _card;
    private static bool _asked;

    /// <summary>In MHz, or 0 when nobody says it.</summary>
    public static int Now
    {
        get
        {
            try
            {
                if (!_asked)
                {
                    _asked = true;
                    if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out _card) != 0) _card = 0;
                }
                return _card != 0 && nvmlDeviceGetClockInfo(_card, 0, out var clock) == 0 ? (int)clock : 0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return 0; }
        }
    }

    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlInit_v2();
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint card);
    [DllImport("nvml"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetClockInfo(nint card, int kind, out uint clock);
}
