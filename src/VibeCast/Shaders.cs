using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace VibeCast;

/// <summary>Makes programs for the graphics card.</summary>
internal static unsafe class Shaders
{
    /// <summary>Made the first time, and kept for the next.</summary>
    /// <param name="folder">Where they are kept, or null.</param>
    public static byte[] Made(string name, string source, string entry, string profile, string? folder)
    {
        var text = Encoding.UTF8.GetBytes(source.Replace("\r", ""));
        var kept = folder is null ? null : Path.Combine(folder, $"{name}-{entry}-{Convert.ToHexString(SHA256.HashData(text))[..16]}.cso");
        try { if (kept is not null && File.Exists(kept) && File.ReadAllBytes(kept) is { Length: > 64 } made && made.AsSpan(0, 4).SequenceEqual("DXBC"u8)) return made; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        nint code = 0, errors = 0;
        try
        {
            var hr = D3DCompile(text, (nuint)text.Length, name + ".hlsl", 0, 0, entry, profile, 1 << 15, 0, &code, &errors);
            if (hr < 0) throw new COMException($"{name}.hlsl {entry}: " + (errors == 0 ? "" : Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, nint>)(*(void***)errors)[3])(errors))), hr);
            var result = new byte[(int)((delegate* unmanaged<nint, nuint>)(*(void***)code)[4])(code)];
            Marshal.Copy(((delegate* unmanaged<nint, nint>)(*(void***)code)[3])(code), result, 0, result.Length);
            try
            {
                if (kept is not null)
                {
                    Directory.CreateDirectory(folder!);
                    foreach (var old in Directory.GetFiles(folder!, $"{name}-{entry}-*.cso")) File.Delete(old);
                    File.WriteAllBytes(kept, result);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return result;
        }
        finally { if (code != 0) Marshal.Release(code); if (errors != 0) Marshal.Release(errors); }
    }

    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte[] source, nuint size, string? name, nint defines, nint include, string entry, string profile, uint flags, uint more, nint* code, nint* errors);
}
