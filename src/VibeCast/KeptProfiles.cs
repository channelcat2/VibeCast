using System.Diagnostics;
using Microsoft.Web.WebView2.Core;

namespace VibeCast;

/// <summary>
/// Keeps the sign-ins of the browser open for as long as VibeCast runs, with an empty page that has no window. Without it, the browser closes
/// them with its last page. A page that opens a moment later can come too early then: it finds no sign-in at all, in any service, until
/// VibeCast is started again. That happened when the film of a party went into the corner.
/// </summary>
internal static class KeptProfiles
{
    private static readonly nint Nowhere = -3; // HWND_MESSAGE. Such a window is never shown.
    private static readonly Dictionary<string, Held> All = [];
    private sealed class Held { public CoreWebView2Controller? Page; }

    /// <summary>Keeps the sign-ins under this name open from now on. Null is the name of those from before there were profiles.</summary>
    public static async Task Hold(CoreWebView2Environment browser, string? login)
    {
        var name = login ?? "";
        if (All.ContainsKey(name)) return;
        var held = All[name] = new();
        try
        {
            var options = browser.CreateCoreWebView2ControllerOptions();
            if (login is not null) options.ProfileName = login;
            var page = await browser.CreateCoreWebView2ControllerAsync(Nowhere, options);
            if (All.GetValueOrDefault(name) != held) { page.Close(); return; } // Let go meanwhile.
            held.Page = page;
            page.IsVisible = false;
            page.CoreWebView2.IsMuted = true;
            page.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            page.CoreWebView2.ProcessFailed += (_, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Drop(name, held); }; // The next page brings a new one.
            await page.CoreWebView2.TrySuspendAsync();
        }
        catch (Exception e) when (Gone(e))
        {
            Debug.WriteLine(e);
            if (held.Page is null) Drop(name, held); // Tried again with the next page.
        }
    }

    /// <summary>Lets go of them, because the profile is deleted.</summary>
    public static void Release(string? login)
    {
        if (!All.Remove(login ?? "", out var held)) return;
        try { held.Page?.Close(); } catch (Exception e) when (Gone(e)) { Debug.WriteLine(e); } // Closed with its profile.
    }

    /// <summary>Lets go of everything, before VibeCast closes.</summary>
    public static void ReleaseAll() { foreach (var name in All.Keys.ToList()) Release(name); }

    private static void Drop(string name, Held held) { if (All.GetValueOrDefault(name) == held) All.Remove(name); }
    private static bool Gone(Exception e) => e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException or ArgumentException or NotImplementedException;
}
