using System.Runtime.InteropServices;
using VibeCast.Core;

namespace VibeCast;

/// <summary>Tells VLC whether to turn the next film without HDR into HDR10 itself. See <see cref="FilmLight"/>.</summary>
internal static class VlcLight
{
    private const string Mode = "d3d11-hdr-mode";
    private const int Text = 0x40; // VLC_VAR_STRING

    /// <summary>VLC reads this when it makes the picture for the screen, so it has to be told before the film opens. Only this player is told, not the small previews.</summary>
    /// <param name="player">VLC's own, from LibVLCSharp.</param>
    public static void Use(nint player, bool lit)
    {
        var how = Marshal.StringToCoTaskMemUTF8(lit ? "always" : "auto");
        try
        {
            _ = var_Create(player, Mode, Text);
            if (var_SetChecked(player, Mode, Text, how) != 0) VlcEngine.Log("the light of films can't be set");
        }
        finally { Marshal.FreeCoTaskMem(how); } // VLC keeps a copy.
    }

    [DllImport("libvlccore", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern int var_Create(nint player, string name, int type);
    [DllImport("libvlccore", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] private static extern int var_SetChecked(nint player, string name, int type, nint value);
}
