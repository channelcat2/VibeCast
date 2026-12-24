using System.IO;
using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>
/// The look of subtitles in films. VLC draws those that are text itself, and vlc/vibecast.c has it take up a new look at the next line. Styled ones
/// (ASS) are drawn by another part of VLC and pictures are shown as they are, so neither is changed.
/// </summary>
internal static unsafe class FilmSubtitles
{
    /// <summary>The part of VLC that draws text, by the name it has in vibecast.c. Without it VLC takes its own.</summary>
    public const string Option = "--text-renderer=vibecast_text";

    /// <summary>The part that puts subtitles into the right place while the black bars of a film are left out.</summary>
    public const string PlaceOption = "--sub-filter=vibecast_place";

    private static delegate* unmanaged[Cdecl]<nint, byte*, int, int, int, int, int, float, int, void> s_use;
    private static bool s_tried;

    /// <summary>A line of text subtitles is drawn. It comes from a thread of VLC, and more than once for the same line.</summary>
    public static event Action<string>? Drawn;
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void OnDrawn(byte* text)
    {
        // Nothing may get out of here into VLC.
        try { if (Marshal.PtrToStringUTF8((nint)text) is { } line) Drawn?.Invoke(line); }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
    }

    /// <param name="player">VLC's own, from LibVLCSharp.</param>
    public static void Use(nint player, SubtitleStyle style)
    {
        if (!Load()) return;
        var font = Marshal.StringToCoTaskMemUTF8(style.Family);
        // It makes the shadow from the outline, so that has a width even when it is not drawn.
        // VLC's own size is 1/16 of the picture's height, a little large for a TV.
        try
        {
            s_use(player, (byte*)font, style.Rgb, (int)Math.Round(style.Scale * 84), style.Outlined ? 235 : 0, style.Outlined ? 5 : 2, style.Shadowed ? 150 : 0, 0.045f, (int)(style.Cover * 255));
        }
        finally { Marshal.FreeCoTaskMem(font); }
    }

    /// <summary>VLC has to be there already, because this part needs a library of it.</summary>
    private static bool Load()
    {
        if (s_tried) return s_use is not null;
        s_tried = true;
        try
        {
            var dll = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64", "plugins", "audio_filter", "libvibecast_plugin.dll"));
            s_use = (delegate* unmanaged[Cdecl]<nint, byte*, int, int, int, int, int, float, int, void>)NativeLibrary.GetExport(dll, "vibecast_subtitles");
            ((delegate* unmanaged[Cdecl]<delegate* unmanaged[Cdecl]<byte*, void>, void>)NativeLibrary.GetExport(dll, "vibecast_lines"))(&OnDrawn);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { VlcEngine.Log($"no subtitle styles: {e.Message}"); }
        return s_use is not null;
    }
}
