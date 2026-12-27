using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VibeCast;

/// <summary>
/// The button with the logo on a controller: Xbox, PS or Home. Windows opens its Game Bar with it. While VibeCast is in front it asks Windows, by way
/// of GameInput, to give this button to nobody else. That ends by itself when another window comes to the front, or VibeCast ends.
/// The Game Bar does not care about that, so <see cref="GameBar"/> keeps it away.
/// See https://learn.microsoft.com/gaming/gdk/docs/reference/input/gameinput-v0/enums/gameinputfocuspolicy-v0.
/// </summary>
internal sealed unsafe class LogoButton : IDisposable
{
    private const int Release = 2, RegisterSystemButtonCallback = 10, UnregisterCallback = 13, SetFocusPolicy = 21; // Where they are in IGameInput, version 0.
    private const int ExclusiveForegroundGuideButton = 8, EnableBackgroundInput = 0x40, EnableBackgroundGuideButton = 0x80, GuideButton = 1;
    private const ulong Wait = 5_000_000; // In microseconds, for a call that is under way.

    private nint _input;
    private ulong _token;
    private GCHandle _self;
    private readonly Action _pressed;
    private volatile bool _down, _tells;
    /// <summary>It is down now. Never true until Windows has said once that it was let go, which it may not do for every controller.</summary>
    public bool Held => _down && _tells;

    /// <summary>What came of it, for the report.</summary>
    public string Status { get; private set; } = "not asked";
    private Task? _start;

    /// <param name="pressed">Comes from a thread of Windows.</param>
    public LogoButton(Action pressed) => _pressed = pressed;

    /// <summary>Asks Windows on a thread of its own: when its service does not answer, the controllers have to work all the same.</summary>
    public Task Start() => _start = Task.Factory.StartNew(Ask, TaskCreationOptions.LongRunning);

    private void Ask()
    {
        Status = "Windows has not answered";
#if DEBUG
        if (Environment.GetEnvironmentVariable("VIBECAST_LOGO") == "stuck") Thread.Sleep(Timeout.Infinite); // For checks: as when its service hangs.
#endif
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
        // This counts for the whole process, so also for the controllers that SDL reads through GameInput. While the keyboard is in a streaming app, Windows
        // takes the browser's process for the one in front, and without these VibeCast hears nothing. By itself, as an older Windows may not know them.
        ((delegate* unmanaged[Stdcall]<nint, int, void>)Function(SetFocusPolicy))(_input, ExclusiveForegroundGuideButton | EnableBackgroundInput | EnableBackgroundGuideButton);
        Status = result >= 0 ? "asked for while in front" : $"asked for, but can't be heard: {result:X8}";
    }

    private nint Function(int at) => (*(nint**)_input)[at];

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static void Changed(ulong token, nint context, nint device, ulong time, int now, int before)
    {
        if (GCHandle.FromIntPtr(context).Target is not LogoButton b) return;
        b._down = (now & GuideButton) != 0;
        if (!b._down) b._tells = true;
        else if ((before & GuideButton) == 0) b._pressed();
    }

    public void Dispose()
    {
        if (_start is { } s) try { if (!s.Wait(500)) return; } catch (AggregateException) { } // It may still be asking, and VibeCast ends anyway.
        if (_input == 0) return;
        var ended = _token == 0 || ((delegate* unmanaged[Stdcall]<nint, ulong, ulong, byte>)Function(UnregisterCallback))(_input, _token, Wait) != 0;
        ((delegate* unmanaged[Stdcall]<nint, int, void>)Function(SetFocusPolicy))(_input, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint>)Function(Release))(_input);
        _input = 0;
        if (ended) _self.Free(); // Otherwise Windows may still call it.
    }
}

/// <summary>
/// The setting of Windows that lets the logo button open the Game Bar, which looks at it at every press. It counts for all programs, so it is only
/// changed while VibeCast is in front. What it was is kept on the disk until it is put back: when another window comes to the front, when VibeCast ends
/// or is removed, and at the next start if it could not be done at the end.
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
        if (!away && settings.GameBarBefore is null) return true;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Path);
            if (away)
            {
                if (settings.GameBarBefore is null && key.GetValue(Name) is 0) return true; // It is off already, and stays so.
                if (settings.GameBarBefore is null) { settings.GameBarBefore = key.GetValue(Name) is int before ? before : Nothing; settings.Save(); } // First, so that it is never lost.
                key.SetValue(Name, 0, RegistryValueKind.DWord);
                return true;
            }
            var was = settings.GameBarBefore!.Value;
            // Somebody may have turned it on again in Windows since, and then that stays.
            if (key.GetValue(Name) is 0) { if (was == Nothing) key.DeleteValue(Name, false); else key.SetValue(Name, was, RegistryValueKind.DWord); }
            settings.GameBarBefore = null;
            settings.Save();
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException) { return false; }
    }

    /// <summary>VibeCast is being removed, or has stopped with an error.</summary>
    public static void Leave() { try { Keep(Settings.Load(), false); } catch (Exception) { /* Nothing may stop the removal. */ } }
}
