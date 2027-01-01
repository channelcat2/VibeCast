using System.Diagnostics;
using System.Threading;

namespace VibeCast;

/// <summary>
/// VibeCast is off the screen some time before its process ends, because it still saves. Somebody who opens it again in that time gets it
/// as soon as the first one is done, and one that never gets done is ended.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class GoodBye
{
    private const string Leaving = "VibeCast.Leaving", Next = "VibeCast.Next";
    private static EventWaitHandle? _said;

    /// <summary>This one is on its way out, and has so long for it.</summary>
    public static void Begin(int patienceMs, Action? end = null, string name = "")
    {
        _said = new EventWaitHandle(true, EventResetMode.ManualReset, Names.Of(Leaving) + name);
        new Thread(() => { Thread.Sleep(patienceMs); (end ?? Process.GetCurrentProcess().Kill)(); }) { IsBackground = true, Name = "GoodBye" }.Start();
    }

    /// <summary>Another one waits for this one to end.</summary>
    public static bool Awaited => IsAwaited("");
    internal static bool IsAwaited(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(Names.Of(Next) + name, out var next)) return false;
        next.Dispose();
        return true;
    }

    /// <summary>Whether the one that is open was on its way out, and is gone now, so that this one has <paramref name="single"/>.</summary>
    public static bool WaitFor(Mutex single, int patienceMs, string name = "")
    {
        if (!EventWaitHandle.TryOpenExisting(Names.Of(Leaving) + name, out var leaving)) return false;
        leaving.Dispose(); // It must not stay because of this one.
        using var next = new EventWaitHandle(true, EventResetMode.ManualReset, Names.Of(Next) + name, out var first);
        if (!first) return false; // One is enough.
        try { return single.WaitOne(patienceMs); }
        catch (AbandonedMutexException) { return true; } // The way it always ends.
    }
}
