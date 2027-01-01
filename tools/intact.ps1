<#
Whether files are what they should be, for release.ps1 and plugin.ps1. VibeCast 0.1.325 went out with two libraries that held only zeros: they had been
written half a minute before this PC stopped with a blue screen, and the release took them over from the build of the day before.

Every function throws when something is wrong, and names the files.
#>
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
Add-Type -ReferencedAssemblies System.IO.Compression, System.IO.Compression.FileSystem, System.Core -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
public static class Intact
{
    static readonly uint[] Table = Enumerable.Range(0, 256).Select(i => { var c = (uint)i; for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1; return c; }).ToArray();
    static uint Crc(byte[] b) { var c = uint.MaxValue; var t = Table; for (var i = 0; i < b.Length; i++) c = t[(byte)(c ^ b[i])] ^ (c >> 8); return ~c; }
    static string Name(string s) { return Uri.UnescapeDataString(s.Replace('\\', '/')); }
    static readonly ParallelOptions Some = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(6, Environment.ProcessorCount / 2)) };

    /// What is wrong with a file by itself, or null.
    static string Look(string name, byte[] b)
    {
        var end = Path.GetExtension(name).ToLowerInvariant();
        var program = end == ".dll" || end == ".exe";
        if (b.Length == 0) return program ? "is empty" : null;
        if (Array.TrueForAll(b, x => x == 0)) return "holds only zeros";
        if (!program) return null;
        if (b.Length < 64 || b[0] != 'M' || b[1] != 'Z') return "is not a program or library";
        var pe = BitConverter.ToInt32(b, 60);
        if (pe < 64 || pe + 24 > b.Length || b[pe] != 'P' || b[pe + 1] != 'E' || b[pe + 2] != 0 || b[pe + 3] != 0) return "is not a program or library";
        int parts = BitConverter.ToUInt16(b, pe + 6), at = pe + 24 + BitConverter.ToUInt16(b, pe + 20);
        if (parts == 0 || at + parts * 40 > b.Length) return "has a damaged header";
        for (var i = 0; i < parts; i++, at += 40)
        {
            uint size = BitConverter.ToUInt32(b, at + 16), start = BitConverter.ToUInt32(b, at + 20);
            if (size == 0) continue;
            if ((long)start + size > b.Length) return "is cut off";
            var used = Math.Min(size, Math.Max(1, BitConverter.ToUInt32(b, at + 8)));
            var code = (BitConverter.ToUInt32(b, at + 36) & 0x20) != 0;
            if (!code) continue;
            var any = false;
            for (var k = start; k < start + used && !any; k++) any = b[k] != 0;
            if (!any) return "has a part with only zeros";
        }
        return null;
    }

    static string[] Each<T>(IEnumerable<T> all, Func<T, string> look)
    {
        var wrong = new List<string>();
        Parallel.ForEach(all, Some, x => { string w; try { w = look(x); } catch (Exception e) { w = x + ": " + e.Message; } if (w != null) lock (wrong) wrong.Add(w); });
        wrong.Sort(StringComparer.Ordinal);
        return wrong.ToArray();
    }

    public static string[] Files(string folder)
    {
        return Each(Directory.GetFiles(folder, "*", SearchOption.AllDirectories), f => { var w = Look(f, File.ReadAllBytes(f)); return w == null ? null : f.Substring(folder.Length).TrimStart('\\') + " " + w; });
    }

    static readonly System.Reflection.FieldInfo Sum = typeof(ZipArchiveEntry).GetField("_crc32", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    /// Every file of a zip file, unpacked, by its name. Each has to have the checksum that the zip says.
    static Dictionary<string, byte[]> Unpack(string zip, string under)
    {
        var all = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var z = ZipFile.OpenRead(zip))
            foreach (var e in z.Entries)
            {
                var name = Name(e.FullName);
                if (name.EndsWith("/") || !name.StartsWith(under, StringComparison.OrdinalIgnoreCase)) continue;
                using (var s = e.Open()) using (var m = new MemoryStream((int)e.Length)) {
                    s.CopyTo(m);
                    var b = m.ToArray();
                    if (b.Length != e.Length || Crc(b) != (uint)Sum.GetValue(e)) throw new InvalidDataException(name + " in " + zip + " is damaged."); // Reading alone does not notice.
                    all.Add(name.Substring(under.Length), b);
                }
            }
        return all;
    }
    public static string[] Zip(string zip) { return Each(Unpack(zip, ""), p => { var w = Look(p.Key, p.Value); return w == null ? null : p.Key + " " + w; }); }

    /// The files under a folder of a zip file against those of a folder on the disk.
    public static string[] ZipIs(string zip, string under, string folder, string[] but)
    {
        var packed = Unpack(zip, under);
        return Compare(Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => f.Substring(folder.Length).TrimStart('\\').Replace('\\', '/')), packed.Keys, but, n => packed[n].SequenceEqual(File.ReadAllBytes(Path.Combine(folder, n))));
    }
    public static string[] Same(string one, string other, string[] but)
    {
        Func<string, IEnumerable<string>> list = d => Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => f.Substring(d.Length).TrimStart('\\').Replace('\\', '/'));
        return Compare(list(one), list(other), but, n => File.ReadAllBytes(Path.Combine(one, n)).SequenceEqual(File.ReadAllBytes(Path.Combine(other, n))));
    }
    static string[] Compare(IEnumerable<string> one, IEnumerable<string> other, string[] but, Func<string, bool> same)
    {
        var skip = new HashSet<string>(but, StringComparer.OrdinalIgnoreCase);
        var a = new HashSet<string>(one.Where(n => !skip.Contains(n)), StringComparer.OrdinalIgnoreCase);
        var b = new HashSet<string>(other.Where(n => !skip.Contains(n)), StringComparer.OrdinalIgnoreCase);
        return a.Except(b, StringComparer.OrdinalIgnoreCase).Select(n => n + " is missing").Concat(b.Except(a, StringComparer.OrdinalIgnoreCase).Select(n => n + " is too much"))
            .Concat(Each(a.Intersect(b, StringComparer.OrdinalIgnoreCase), n => same(n) ? null : n + " is different")).ToArray();
    }

    /// The files of a package that lie unpacked in a cache against the package itself.
    public static string[] Unpacked(string package, string folder)
    {
        var want = new List<KeyValuePair<string, KeyValuePair<long, uint>>>();
        using (var z = ZipFile.OpenRead(package))
        {
            var crc = typeof(ZipArchiveEntry).GetField("_crc32", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            foreach (var e in z.Entries)
            {
                var n = Name(e.FullName);
                if (n.EndsWith("/") || n.StartsWith("_rels/") || n.StartsWith("package/") || n == "[Content_Types].xml" || n == ".signature.p7s" || n.EndsWith(".nuspec")) continue;
                want.Add(new KeyValuePair<string, KeyValuePair<long, uint>>(n, new KeyValuePair<long, uint>(e.Length, (uint)crc.GetValue(e))));
            }
        }
        return Each(want, w =>
        {
            var f = Path.Combine(folder, w.Key);
            if (!File.Exists(f)) return null; // Some are left out when it is unpacked. What a build needs of them would be missed there.
            var b = File.ReadAllBytes(f);
            return b.Length == w.Value.Key && Crc(b) == w.Value.Value ? null : f + " is not the one of its package";
        });
    }

    /// Where the package lies inside the installer, which is the installer's own program with the package behind it.
    public static bool EndsWith(string file, string with)
    {
        using (var a = File.OpenRead(file)) using (var b = File.OpenRead(with)) using (var sa = SHA256.Create()) using (var sb = SHA256.Create())
        {
            if (a.Length <= b.Length) return false;
            a.Position = a.Length - b.Length;
            return sa.ComputeHash(a).SequenceEqual(sb.ComputeHash(b));
        }
    }
}
'@

function Stop-Wrong([string[]]$Wrong, [string]$What) {
    if ($Wrong) { throw "$What`: $($Wrong.Count) of its files are not as they should be.`n  $(($Wrong | Select-Object -First 20) -join "`n  ")" }
}
# Every program and library in a folder or a zip file can be read as one, and no file holds only zeros.
function Confirm-Intact([string]$Path) {
    $p = (Resolve-Path -LiteralPath $Path).ProviderPath
    Stop-Wrong $(if (Test-Path -LiteralPath $p -PathType Container) { [Intact]::Files($p.TrimEnd('\')) } else { [Intact]::Zip($p) }) $Path
}
# Two folders hold the same files, byte for byte.
function Confirm-Same([string]$One, [string]$Other, [string[]]$But = @()) { Stop-Wrong ([Intact]::Same((Resolve-Path $One).ProviderPath, (Resolve-Path $Other).ProviderPath, $But)) "$One and $Other" }
# The packaging tool adds three files of its own, and leaves out what only those who write programs need.
$NotPacked = 'sq.version', 'Squirrel.exe', 'VibeCast_ExecutionStub.exe', 'createdump.exe', 'VibeCast.pdb', 'VibeCast.Core.pdb', 'VibeCast.Sdk.pdb'
# Apart from those, a package of VibeCast holds exactly the files of a folder.
function Confirm-Package([string]$Package, [string]$App) { Stop-Wrong ([Intact]::ZipIs((Resolve-Path $Package).ProviderPath, 'lib/app/', (Resolve-Path $App).ProviderPath, $NotPacked)) $Package }

# What NuGet says a package's checksum is. It never changes, so it is asked for once.
function Get-Published([string]$Id, [string]$Version, [string]$Kept) {
    $key = "$Id/$Version".ToLowerInvariant()
    if (Test-Path $Kept) { foreach ($l in [IO.File]::ReadAllLines($Kept)) { $k, $h = $l -split ' ', 2; if ($k -eq $key -and $h) { return $h } } }
    $curl = "$env:SystemRoot\System32\curl.exe"
    $leaf = (& $curl -sSfL --retry 3 --compressed "https://api.nuget.org/v3/registration5-gz-semver2/$key.json") -join "`n" | ConvertFrom-Json
    $about = (& $curl -sSfL --retry 3 --compressed $leaf.catalogEntry) -join "`n" | ConvertFrom-Json
    if ($about.packageHashAlgorithm -ne 'SHA512' -or -not $about.packageHash) { throw "NuGet does not say the checksum of $Id $Version." }
    [IO.File]::AppendAllText($Kept, "$key $($about.packageHash)`n")
    $about.packageHash
}
# Everything that a project takes from packages: each package is the one that NuGet has, and what lies unpacked on this PC is what is in it.
function Confirm-Packages([string]$Assets, [string]$Kept, [string[]]$More = @()) {
    $a = [IO.File]::ReadAllText($Assets) | ConvertFrom-Json
    $caches = @($a.packageFolders.PSObject.Properties.Name)
    $all = @($a.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object Name)
    foreach ($f in $a.project.frameworks.PSObject.Properties.Value) { $all += @($f.downloadDependencies | Where-Object { $_ } | ForEach-Object { "$($_.name)/$(($_.version -replace '[\[\]() ]', '').Split(',')[0])" }) }
    $all += $More
    $wrong = @()
    foreach ($p in ($all | Sort-Object -Unique)) {
        $id, $version = $p.ToLowerInvariant().Split('/')
        $dir = $caches | ForEach-Object { Join-Path $_ "$id\$version" } | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $dir) { $wrong += "$p is not on this PC"; continue }
        $file = "$dir\$id.$version.nupkg"
        $sha = [Security.Cryptography.SHA512]::Create(); $in = [IO.File]::OpenRead($file)
        try { $is = [Convert]::ToBase64String($sha.ComputeHash($in)) } finally { $in.Dispose(); $sha.Dispose() }
        if ($is -ne (Get-Published $id $version $Kept)) { $wrong += "$file is not the one that NuGet has"; continue }
        $wrong += [Intact]::Unpacked($file, $dir)
    }
    Stop-Wrong $wrong 'The packages'
    Write-Host "$(@($all | Sort-Object -Unique).Count) packages are those that NuGet has."
}
# Built files of a run before are never taken over into what is published. They may be damaged, and nothing compares them.
function Clear-Built([string]$Dir) {
    foreach ($p in Get-ChildItem "$Dir\src" -Directory) { foreach ($k in 'obj\Release', 'bin\Release') { $at = Join-Path $p.FullName $k; if (Test-Path $at) { Remove-Item $at -Recurse -Force } } }
}
