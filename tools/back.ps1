<#
Breaks a version on purpose and looks whether the one before it comes back by itself. For release.ps1, after starts.ps1, which it uses.
Everything runs on a desktop that is never shown, and ends with this.
#>
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
public sealed class VibeCastDesk : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Startup { public int Size; public string Reserved, Desktop, Title; public int X, Y, W, H, Cols, Rows, Fill, Flags; public short Show, R2; public IntPtr R3, In, Out, Err; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr Process, Thread; public int Id, ThreadId; }
    delegate bool Each(IntPtr window, IntPtr with);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr a, IntPtr b, int flags, uint access, IntPtr c);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr d);
    [DllImport("user32")] static extern bool EnumDesktopWindows(IntPtr desktop, Each each, IntPtr with);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr w, StringBuilder text, int most);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr w, StringBuilder text, int most);
    [DllImport("user32")] static extern bool PostMessageW(IntPtr w, uint m, IntPtr a, IntPtr b);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr env, string dir, ref Startup s, out Info i);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr a, string name);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] info, int size);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32")] static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32")] static extern uint ResumeThread(IntPtr t);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);

    readonly string _name = "VibeCastBack" + Guid.NewGuid().ToString("N");
    readonly IntPtr _desktop;
    IntPtr _job;
    public VibeCastDesk() { _desktop = CreateDesktopW(_name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); if (_desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(); Job(); }
    void Job() { _job = CreateJobObjectW(IntPtr.Zero, null); var l = new byte[144]; BitConverter.GetBytes(0x2000).CopyTo(l, 16); SetInformationJobObject(_job, 9, l, l.Length); }

    public int Start(string exe, string arguments)
    {
        var s = new Startup { Desktop = "WinSta0\\" + _name }; s.Size = Marshal.SizeOf(typeof(Startup)); Info i;
        if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\" " + arguments), IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, System.IO.Path.GetDirectoryName(exe), ref s, out i)) throw new System.ComponentModel.Win32Exception();
        AssignProcessToJobObject(_job, i.Process); ResumeThread(i.Thread); CloseHandle(i.Thread); CloseHandle(i.Process);
        return i.Id;
    }
    /// Everything stops in the middle of what it does, as when the power fails.
    public void Cut() { TerminateJobObject(_job, 1); CloseHandle(_job); Job(); }
    /// The visible windows, as "name of the program|title|kind".
    public string[] Windows(bool close = false)
    {
        var all = new List<string>();
        EnumDesktopWindows(_desktop, (w, _) =>
        {
            if (!IsWindowVisible(w)) return true;
            int of; GetWindowThreadProcessId(w, out of);
            StringBuilder title = new StringBuilder(200), kind = new StringBuilder(200); GetWindowTextW(w, title, 200); GetClassNameW(w, kind, 200);
            string name; try { name = System.Diagnostics.Process.GetProcessById(of).ProcessName; } catch (Exception) { return true; }
            all.Add(name + "|" + title + "|" + kind);
            if (close && name == "VibeCast" && title.ToString() == "VibeCast" && kind.ToString().StartsWith("HwndWrapper")) PostMessageW(w, 0x10, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        return all.ToArray();
    }
    public bool Open { get { return Windows().Any(w => w.StartsWith("VibeCast|VibeCast|HwndWrapper")); } }
    public void Dispose() { CloseHandle(_job); CloseDesktop(_desktop); }
}
'@

# A folder that has a version as the newest: the files of a package, with some changed. $Change is the name of a file in the app with its new content, or $null
# to leave it out. The list of files is made to fit, as it would be when a release went wrong, unless -Damaged: then it is as when the download went wrong.
function New-Feed([string]$Package, [string]$Version, [hashtable]$Change, [string]$Feed, [switch]$Damaged) {
    New-Item -ItemType Directory -Force $Feed | Out-Null
    $name = "VibeCastApp-$Version-full.nupkg"; $to = "$Feed\$name"
    Copy-Item $Package $to
    $zip = [IO.Compression.ZipFile]::Open($to, 'Update')
    try {
        $put = { param($entry, [byte[]]$bytes) $e = $zip.GetEntry($entry); if ($e) { $e.Delete() }; if ($null -ne $bytes) { $s = $zip.CreateEntry($entry, 'Fastest').Open(); $s.Write($bytes, 0, $bytes.Length); $s.Dispose() } }
        $read = { param($entry) $r = [IO.StreamReader]::new($zip.GetEntry($entry).Open()); try { $r.ReadToEnd() } finally { $r.Dispose() } }
        foreach ($n in @($zip.Entries | Where-Object { $_.FullName -like '*.nuspec' -or $_.Name -eq 'sq.version' } | ForEach-Object FullName)) { $t = (& $read $n) -replace '<version>[^<]*</version>', "<version>$Version</version>"; & $put $n ([Text.Encoding]::UTF8.GetBytes($t)) }
        $sums = @((& $read 'lib/app/files.sha256') -split "`r?`n" | Where-Object { $_ })
        foreach ($f in $Change.Keys) {
            & $put "lib/app/$f" $Change[$f]
            if ($Damaged) { continue }
            $sums = @($sums | Where-Object { $_.Substring(65) -ne $f })
            if ($null -ne $Change[$f]) { $sums += [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([byte[]]$Change[$f])).Replace('-', '') + " $f" }
        }
        & $put 'lib/app/files.sha256' ([Text.Encoding]::UTF8.GetBytes(($sums -join "`n") + "`n"))
    }
    finally { $zip.Dispose() }
    $asset = @{ PackageId = 'VibeCastApp'; Version = $Version; Type = 'Full'; FileName = $name; Size = (Get-Item $to).Length; SHA1 = (Get-FileHash $to -Algorithm SHA1).Hash; SHA256 = (Get-FileHash $to -Algorithm SHA256).Hash }
    [IO.File]::WriteAllText("$Feed\releases.win.json", (@{ Assets = @($asset) } | ConvertTo-Json -Depth 5 -Compress))
}

function Wait-Until([string]$What, [int]$Seconds, [scriptblock]$Is) {
    for ($c = [Diagnostics.Stopwatch]::StartNew(); -not (& $Is); Start-Sleep -Milliseconds 200) { if ($c.Elapsed.TotalSeconds -gt $Seconds) { throw "In $Seconds seconds this did not happen: $What" } }
}
function Get-Installed([string]$Root) { try { [regex]::Match([IO.File]::ReadAllText("$Root\current\sq.version"), '<version>([^<]*)').Groups[1].Value } catch { '' } }
# The update screen runs from the temporary folder, so that has to be one of its own. Otherwise this takes the person's for it.
function Test-Runs([string]$Root, [string]$Name) { $from = if ($Name -eq 'VibeCast.Updating*') { $env:TEMP } else { $Root }; [bool](Get-Process $Name -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$from\*" }) }

# As when the power fails. Windows needs a moment to end a program that draws, and until then its name is there: the next one would take it for open and end at once.
function Step-Cut($Desk, [string]$Root) {
    $name = Get-OwnName 'VibeCast.SingleInstance' $env:VIBECAST_DATA; $clock = [Diagnostics.Stopwatch]::StartNew()
    $Desk.Cut()
    Wait-Until 'all of it is gone after the cut' 60 { -not (Test-Name $name) -and -not (Test-Runs $Root VibeCast) -and -not (Test-Runs $Root Update) -and -not (Test-Runs $Root 'VibeCast.Updating*') }
    Write-Host "       all of it was gone $($clock.ElapsedMilliseconds) ms after the cut"
}

# An installed version finds the one in the feed, and it goes in at the end, or with -AtStart at the next start with the update screen.
function Step-Update($Desk, [string]$Root, [string]$Data, [string]$Feed, [string]$Version, [switch]$AtStart, [switch]$Refused) {
    New-Item -ItemType Directory -Force $Data | Out-Null
    if (-not (Test-Path "$Data\settings.json")) { [IO.File]::WriteAllText("$Data\settings.json", '{"ClientId":"kept-1234","PadsMove":false,"VoiceSearch":false,"Casting":false,"HomeStarts":false,"RemoteWakes":false,"AutoUpdate":true,"AutoSurround":false,"Fullscreen":false}') }
    $env:VIBECAST_DATA = $Data; $env:VIBECAST_UPDATES = $Feed
    [void]$Desk.Start("$Root\current\VibeCast.exe", '')
    Wait-Until 'VibeCast opens' 120 { $Desk.Open }
    if ($Refused) { Wait-Until 'the download is refused' 180 { (Test-Path "$Data\updates.log") -and [IO.File]::ReadAllText("$Data\updates.log").Contains('was not taken') } }
    else { Wait-Until 'the update arrives' 180 { Test-Path "$Root\packages\VibeCastApp-$Version-full.nupkg" }; Start-Sleep 4 }
    if ($AtStart) { Step-Cut $Desk $Root; return }
    [void]$Desk.Windows($true)
    Wait-Until 'VibeCast closes' 60 { -not (Test-Runs $Root VibeCast) }
    if (-not $Refused) { Wait-Until 'the update goes in' 120 { (Get-Installed $Root) -and -not (Test-Runs $Root Update) -and -not (Test-Runs $Root VibeCast) -and -not (Test-Runs $Root 'VibeCast.Updating*') } }
}

# Opened as from the shortcut. Ends well when this version is open and nothing watches it any more.
function Step-Open($Desk, [string]$Root, [string]$Version, [int]$Seconds = 180) {
    [void]$Desk.Start("$Root\current\VibeCast.exe", '')
    Wait-Until "version $Version is open" $Seconds { (Get-Installed $Root) -eq $Version -and $Desk.Open -and -not (Test-Runs $Root 'VibeCast.Updating*') }
    Confirm-Apart $env:VIBECAST_DATA $Root
    $Desk.Windows() -join '  '
}
function Step-Close($Desk, [string]$Root) { [void]$Desk.Windows($true); Wait-Until 'VibeCast closes' 60 { -not (Test-Runs $Root VibeCast) } ; Wait-Until 'nothing is left open' 60 { -not (Test-Runs $Root 'VibeCast.Updating*') } }

# Whether this very version would be back after a next one that does not open. The same two files are emptied that kept 0.1.325 from opening.
function Confirm-Back([string]$Package, [string]$Version, [string]$App, [string]$Work) {
    Use-Released {
        if (-not (Test-OwnNames $Package)) { throw "$Version has no names of its own, so it would get in the way of the person's VibeCast." }
        $v = [version]$Version; $next = "$($v.Major).$($v.Minor).$($v.Build + 1)"
        New-Install $Package "$Work\app"
        $empty = @{}; foreach ($f in 'Microsoft.Windows.SDK.NET.dll', 'WinRT.Runtime.dll') { $empty[$f] = New-Object byte[] (Get-Item "$Work\app\current\$f").Length }
        New-Feed $Package $next $empty "$Work\feed"
        $desk = [VibeCastDesk]::new()
        $temp = $env:TEMP, $env:TMP
        $env:TEMP = $env:TMP = (New-Item -ItemType Directory -Force "$Work\temp").FullName
        try {
            Step-Update $desk "$Work\app" "$Work\data" "$Work\feed" $next
            if ((Get-Installed "$Work\app") -ne $next) { throw 'The broken version did not go in, so this check proves nothing.' }
            [void](Step-Open $desk "$Work\app" $Version)
            Confirm-Same $App "$Work\app\current" $NotPacked
            if (([IO.File]::ReadAllText("$Work\data\settings.json") | ConvertFrom-Json).ClientId -ne 'kept-1234') { throw 'The settings did not stay.' }
            Step-Close $desk "$Work\app"
        }
        catch { throw "Going back from a broken version: $($_.Exception.Message) $(if (Test-Path "$Work\data\updates.log") { [IO.File]::ReadAllText("$Work\data\updates.log") })" }
        finally { $desk.Dispose(); $env:TEMP, $env:TMP = $temp; $env:VIBECAST_DATA = $null; $env:VIBECAST_UPDATES = $null }
    }
}
