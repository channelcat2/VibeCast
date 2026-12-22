using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VibeCast;

/// <summary>
/// The button with the logo on a controller: Xbox, PS or Home. Windows opens its Game Bar with it. While VibeCast is in front it asks Windows, by way
/// of GameInput, to give this button to nobody else. That ends by itself when another window comes to the front, or VibeCast ends.
/// See https://learn.microsoft.com/gaming/gdk/docs/reference/input/gameinput-v0/enums/gameinputfocuspolicy-v0.
/// </summary>
internal sealed unsafe class LogoButton : IDisposable
{
    private const int Release = 2, RegisterSystemButtonCallback = 10, UnregisterCallback = 13, SetFocusPolicy = 21; // Where they are in IGameInput, version 0.
    private const int ExclusiveForegroundGuideButton = 8, GuideButton = 1;
    private const ulong Wait = 5_000_000; // In microseconds, for a call that is under way.

    private nint _input;
    private ulong _token;
    private GCHandle _self;
    private readonly Action _pressed;

    /// <summary>What came of it, for the report.</summary>
    public string Status { get; private set; } = "not asked";

    /// <param name="pressed">Comes from a thread of Windows.</param>
    public LogoButton(Action pressed) => _pressed = pressed;

    public void Start()
    {
        // A part of Windows, that older ones don't have. Only from the system folder.
        if (!NativeLibrary.TryLoad("GameInput.dll", typeof(LogoButton).Assembly, DllImportSearchPath.System32, out var library)
            || !NativeLibrary.TryGetExport(library, "GameInputCreate", out var create)) { Status = "this Windows has no GameInput"; return; }
        nint made;
        var result = ((delegate* unmanaged[Stdcall]<nint*, int>)create)(&made);
        if (result < 0 || made == 0) { Status = $"GameInput did not start: {result:X8}"; return; }
        _input = made;
        _self = GCHandle.Alloc(this);
        ulong token;
        // It is only kept from others for a program that listens to it.
        result = ((delegate* unmanaged[Stdcall]<nint, nint, int, nint, delegate* unmanaged[Stdcall]<ulong, nint, nint, ulong, int, int, void>, ulong*, int>)Function(RegisterSystemButtonCallback))
            (_input, 0, GuideButton, GCHandle.ToIntPtr(_self), &Changed, &token);
        if (result >= 0) _token = token;
        ((delegate* unmanaged[Stdcall]<nint, int, void>)Function(SetFocusPolicy))(_input, ExclusiveForegroundGuideButton);
        Status = result >= 0 ? "asked for while in front" : $"asked for, but can't be heard: {result:X8}";
    }

    private nint Function(int at) => (*(nint**)_input)[at];

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static void Changed(ulong token, nint context, nint device, ulong time, int now, int before)
    {
        if ((now & GuideButton) != 0 && (before & GuideButton) == 0 && GCHandle.FromIntPtr(context).Target is LogoButton b) b._pressed();
    }

    public void Dispose()
    {
        if (_input == 0) return;
        var ended = _token == 0 || ((delegate* unmanaged[Stdcall]<nint, ulong, ulong, byte>)Function(UnregisterCallback))(_input, _token, Wait) != 0;
        ((delegate* unmanaged[Stdcall]<nint, int, void>)Function(SetFocusPolicy))(_input, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint>)Function(Release))(_input);
        _input = 0;
        if (ended) _self.Free(); // Otherwise Windows may still call it.
    }
}

/// <summary>
/// The setting of Windows that lets the logo button open the Game Bar, for when asking is not enough. It counts for all programs, so it is only changed
/// when somebody turns that on, and goes back to what it was when it is turned off or VibeCast is removed.
/// </summary>
internal static class GameBar
{
#if DEBUG
    private const string Path = @"Software\VibeCast test\GameBar"; // Checks leave the PC they run on alone.
#else
    private const string Path = @"Software\Microsoft\GameBar";
#endif
    private const string Name = "UseNexusForGameBarEnabled";
    private const int Nothing = -1; // There was no value, which counts as on.

    public static bool IsOff { get { using var key = Registry.CurrentUser.OpenSubKey(Path); return key?.GetValue(Name) is 0; } }

    /// <summary>Keeps the Game Bar away from the button, or gives it back. Says whether it worked.</summary>
    public static bool Keep(Settings settings, bool away)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Path);
            if (away)
            {
                if (settings.GameBarBefore is null) { settings.GameBarBefore = key.GetValue(Name) is int before ? before : Nothing; settings.Save(); } // First, so that it is never lost.
                key.SetValue(Name, 0, RegistryValueKind.DWord);
                return true;
            }
            if (settings.GameBarBefore is not { } was) return true;
            // Somebody may have turned it on again in Windows since, and then that stays.
            if (key.GetValue(Name) is 0) { if (was == Nothing) key.DeleteValue(Name, false); else key.SetValue(Name, was, RegistryValueKind.DWord); }
            settings.GameBarBefore = null;
            settings.Save();
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException) { return false; }
    }

    /// <summary>VibeCast is being removed.</summary>
    public static void Leave() { try { Keep(Settings.Load(), false); } catch (Exception) { /* Nothing may stop the removal. */ } }
}
