<#
Starts a released VibeCast.exe, exactly as it is, and says whether it gets as far as a drawn window and closes again by itself. For release.ps1 and plugin.ps1.

  . .\tools\starts.ps1; Confirm-Starts <folder>\VibeCast.exe <empty data folder>

It runs on a Windows desktop that is never shown, with settings of its own, and with everything off that would change something on this PC: controllers,
the TV, voice search and casting. An installed VibeCast and its settings are not touched, and can be open meanwhile. Only a version up to 0.1.326 has the same
names as that one (see Names.cs). Before such a version is started, this waits until no other one is open, and gives up after 20 minutes.
#>
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
public static class VibeCastStart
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
    [DllImport("kernel32")] static extern uint ResumeThread(IntPtr t);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);

    /// Null when all went well, or what went wrong. The time is only a limit for what never comes.
    public static string Run(string exe, string crash, int seconds, int stays, string arrives, Func<bool> after)
    {
        var id = "check" + Guid.NewGuid().ToString("N");
        var desktop = CreateDesktopW("VibeCastStart" + id, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        var job = CreateJobObjectW(IntPtr.Zero, null); // Whatever it started, such as browsers, ends with this.
        var limits = new byte[144]; BitConverter.GetBytes(0x2000).CopyTo(limits, 16);
        SetInformationJobObject(job, 9, limits, limits.Length);
        var i = new Info();
        try
        {
            // VibeCast sets this once its window is drawn, for the update screen. It also does when it stops over an error, which is told apart by crash.txt.
            using (var shown = new EventWaitHandle(false, EventResetMode.ManualReset, "VibeCast.Shown." + id))
            {
                var s = new Startup { Desktop = "WinSta0\\VibeCastStart" + id };
                s.Size = Marshal.SizeOf(typeof(Startup));
                if (!CreateProcessW(exe, new StringBuilder("\"" + exe + "\" --updated " + id), IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, System.IO.Path.GetDirectoryName(exe), ref s, out i))
                    return "it can't be started: " + new System.ComponentModel.Win32Exception().Message;
                AssignProcessToJobObject(job, i.Process);
                ResumeThread(i.Thread);
                for (var clock = System.Diagnostics.Stopwatch.StartNew(); !shown.WaitOne(100); )
                {
                    var wrong = Wrong(i, crash); if (wrong != null) return wrong;
                    if (clock.Elapsed.TotalSeconds > seconds) return "no window was drawn in " + seconds + " seconds. Open: " + Windows(desktop, i.Id, false);
                }
            }
            // What comes right after the first picture belongs to the start too.
            for (var n = 0; n < stays * 10; n++) { var wrong = Wrong(i, crash); if (wrong != null) return wrong; Thread.Sleep(100); }
            // An update that is on its way has this name once it is complete.
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); arrives != null; Thread.Sleep(200))
            {
                var wrong = Wrong(i, crash); if (wrong != null) return wrong;
                if (System.IO.File.Exists(arrives)) { Thread.Sleep(3000); break; }
                if (clock.Elapsed.TotalSeconds > seconds) return arrives + " did not come in " + seconds + " seconds";
            }
            if (Windows(desktop, i.Id, false).IndexOf("[VibeCast|HwndWrapper", StringComparison.Ordinal) < 0) return "its window is not there. Open: " + Windows(desktop, i.Id, false);
            Windows(desktop, i.Id, true);
            if (WaitForSingleObject(i.Process, 120000) != 0) return "it did not close.";
            if (System.IO.File.Exists(crash)) return Crash(crash);
            uint code; GetExitCodeProcess(i.Process, out code);
            if (code != 0) return "it ended with code " + code.ToString("X8");
            // The updater works on after VibeCast is gone, and would end with the job.
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); after != null && !after(); Thread.Sleep(200))
                if (clock.Elapsed.TotalSeconds > seconds) return "the update did not go in";
            return null;
        }
        finally { if (i.Thread != IntPtr.Zero) CloseHandle(i.Thread); if (i.Process != IntPtr.Zero) CloseHandle(i.Process); CloseHandle(job); CloseDesktop(desktop); }
    }

    static string Wrong(Info i, string crash)
    {
        if (System.IO.File.Exists(crash)) { Thread.Sleep(500); return Crash(crash); }
        if (WaitForSingleObject(i.Process, 0) != 0) return null;
        uint code; GetExitCodeProcess(i.Process, out code);
        return "it ended by itself with code " + code.ToString("X8");
    }
    static string Crash(string file) { return "it stopped with an error: " + System.IO.File.ReadAllText(file); }

    static string Windows(IntPtr desktop, int process, bool close)
    {
        var all = new List<string>();
        EnumDesktopWindows(desktop, (w, _) =>
        {
            int of; GetWindowThreadProcessId(w, out of);
            if (of != process || !IsWindowVisible(w)) return true;
            StringBuilder title = new StringBuilder(200), kind = new StringBuilder(200);
            GetWindowTextW(w, title, 200); GetClassNameW(w, kind, 200);
            all.Add("[" + title + "|" + kind + "]");
            if (close && title.ToString() == "VibeCast" && kind.ToString().StartsWith("HwndWrapper")) PostMessageW(w, 0x10, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
        return all.Count == 0 ? "nothing" : string.Join(" ", all);
    }
}
'@

# Up to 0.1.326 only one released VibeCast could be open at a time, and several threads work on this PC. So whoever starts one takes a turn for as long as it needs it, see turn.ps1.
if (-not (Get-Command Enter-Turn -ErrorAction SilentlyContinue)) { . "$PSScriptRoot\turn.ps1" } # Once: it holds the turns that are taken.
function Use-Released([scriptblock]$What) {
    if ($script:turns['released app']) { & $What; return }
    Enter-Turn 'released app' 45
    try { & $What } finally { Exit-Turn 'released app' }
}
# The name that a VibeCast has with these settings, see Names.cs, which makes the same.
function Get-OwnName([string]$Name, [string]$Data) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $sum = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes('Names of a VibeCast apart: ' + [IO.Path]::GetFullPath($Data).TrimEnd('\', '/').ToUpperInvariant()))
    $sha.Dispose()
    "$Name." + [BitConverter]::ToString($sum, 0, 8).Replace('-', '')
}
# Whether a version, as a folder with the app or as a package, has names of its own when it has settings of its own. Read from its files, as starting one that
# has not would already get in the way of the person's VibeCast. In both programs that use the names.
function Test-Marked([byte[]]$Bytes) {
    $one = [Text.Encoding]::GetEncoding(28591) # One letter for each byte, so that text can be looked for.
    $one.GetString($Bytes).IndexOf($one.GetString([Text.Encoding]::Unicode.GetBytes('Names of a VibeCast apart: ')), [StringComparison]::Ordinal) -ge 0
}
function Test-OwnNames([string]$App) {
    $zip = if (Test-Path $App -PathType Leaf) { [IO.Compression.ZipFile]::OpenRead((Resolve-Path $App).ProviderPath) }
    try {
        foreach ($f in 'VibeCast.dll', 'VibeCast.Updating.exe') {
            if ($zip) {
                $e = $zip.GetEntry("lib/app/$f"); if (-not $e) { return $false }
                $m = [IO.MemoryStream]::new(); $s = $e.Open(); try { $s.CopyTo($m) } finally { $s.Dispose() }
                $bytes = $m.ToArray()
            }
            elseif (Test-Path "$App\$f") { $bytes = [IO.File]::ReadAllBytes("$App\$f") } else { return $false }
            if (-not (Test-Marked $bytes)) { return $false }
        }
        $true
    }
    finally { if ($zip) { $zip.Dispose() } }
}
function Test-Name([string]$Name) { $one = $null; if (-not [Threading.Mutex]::TryOpenExisting($Name, [ref]$one)) { return $false }; $one.Dispose(); $true }
# While one with the settings in $Data is open: it has its own name, and nobody has the common one, unless the person's VibeCast is open.
function Confirm-Apart([string]$Data, [string]$Root) {
    if (-not (Test-Name (Get-OwnName 'VibeCast.SingleInstance' $Data))) { throw 'The VibeCast that is open does not have a name of its own.' }
    if ((Test-Name 'VibeCast.SingleInstance') -and -not (Get-Process VibeCast -ErrorAction SilentlyContinue | Where-Object { $_.Path -notlike "$Root\*" })) { throw 'The VibeCast that is open has the name that only the one of the person may have.' }
}
# Waits until no released VibeCast is open, such as the one another release tries out right now. It never closes one: somebody may be using it.
# $Name is only another one for checks of this.
function Confirm-Free([int]$Seconds = 1200, [string]$Name = 'VibeCast.SingleInstance') {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    for ($said = $false; ; Start-Sleep -Seconds 3) {
        $one = $null
        if (-not [Threading.Mutex]::TryOpenExisting($Name, [ref]$one)) { if ($said) { Write-Host "It is closed after $([int]$clock.Elapsed.TotalSeconds) s." }; return }
        $one.Dispose() # Or it would seem to be open for as long as this runs.
        if ($clock.Elapsed.TotalSeconds -ge $Seconds) { throw 'A released VibeCast is open on this PC. Only one can run at a time, and this has to start the new one, so close it first.' }
        if (-not $said) { Write-Host "Waiting for the released VibeCast that is open on this PC to close, for up to $([math]::Ceiling($Seconds / 60)) minutes. Only one can run at a time."; $said = $true }
    }
}
# Throws when it does not start. $Plugins: folders of plugins that are to load with it, each with its plugin.json. $Runs: those that are in $Data already and
# have to load, as id = version. $List: where it finds new versions of plugins, instead of the public list. $AnyPlugins: whether they load does not matter.
function Confirm-Starts([string]$Exe, [string]$Data, [string[]]$Plugins = @(), [int]$Seconds = 300, [string]$Updates, [string]$Arrives, [scriptblock]$After, [hashtable]$Runs = @{}, [string]$List, [switch]$AnyPlugins) {
    New-Item -ItemType Directory -Force $Data | Out-Null
    $crash = Join-Path $Data 'crash.txt'
    if (Test-Path $crash) { throw "$Data has a crash.txt already." }
    $settings = Join-Path $Data 'settings.json'
    if (-not (Test-Path $settings)) { [IO.File]::WriteAllText($settings, '{"PadsMove":false,"VoiceSearch":false,"Casting":false,"HomeStarts":false,"RemoteWakes":false,"AutoUpdate":' + $(if ($Updates) { 'true' } else { 'false' }) + ',"AutoSurround":false,"Fullscreen":false}') }
    $states = [ordered]@{}
    foreach ($p in $Plugins) {
        $m = [IO.File]::ReadAllText("$p\plugin.json") | ConvertFrom-Json
        $to = Join-Path $Data "plugins\$($m.id)\$($m.version)"
        New-Item -ItemType Directory -Force $to | Out-Null
        Copy-Item "$p\*" $to -Recurse -Force
        $states[$m.id] = @{ version = $m.version; enabled = $true }
    }
    if ($Plugins) { [IO.File]::WriteAllText((Join-Path $Data 'plugins\plugins.json'), (@{ plugins = $states } | ConvertTo-Json -Depth 5)) }
    $before = @{ TEMP = $env:TEMP; TMP = $env:TMP }
    foreach ($n in @([Environment]::GetEnvironmentVariables().Keys | Where-Object { $_ -like 'VIBECAST_*' })) { $before[$n] = [Environment]::GetEnvironmentVariable($n); [Environment]::SetEnvironmentVariable($n, $null) }
    try {
        $env:VIBECAST_DATA = $Data
        if (-not $Updates) { $Updates = Join-Path $Data 'no-updates'; New-Item -ItemType Directory -Force $Updates | Out-Null } # Never those on GitHub.
        $env:VIBECAST_UPDATES = $Updates
        if ($List) { $env:VIBECAST_PLUGINS = $List }
        # The update screen lies in the temporary folder, by a name that an installed one may have too, and deletes those of other versions.
        $env:TEMP = $env:TMP = (New-Item -ItemType Directory -Force "$Data-temp").FullName
        $wrong = Use-Released { if (-not (Test-OwnNames (Split-Path $Exe))) { Confirm-Free }; [VibeCastStart]::Run((Resolve-Path $Exe).Path, $crash, $Seconds, 5, $(if ($Arrives) { $Arrives } else { [NullString]::Value }), $After) }
    }
    finally { $env:VIBECAST_DATA = $null; $env:VIBECAST_UPDATES = $null; $env:VIBECAST_PLUGINS = $null; foreach ($n in $before.Keys) { [Environment]::SetEnvironmentVariable($n, $before[$n]) } }
    if ($wrong) { throw "$Exe does not start: $wrong" }
    if ($AnyPlugins) { return }
    foreach ($id in $states.Keys) { $Runs[$id] = $states[$id].version }
    foreach ($id in $Runs.Keys) {
        $log = if (Test-Path "$Data\plugins.log") { [IO.File]::ReadAllText("$Data\plugins.log") } else { '' }
        if ($log -notmatch "(?m)\b$id\b.* $([regex]::Escape($Runs[$id])) started in \d+ ms" -or $log -match "(?m)\b$id\b.*(did not start|stopped over an error)") { throw "The plugin $id does not run in $Exe`: $log" }
    }
}

# What the installer leaves on a PC, made from the package that is in it. With the mark for a copy without an installation, so that the updater leaves the
# start menu, the desktop and the list of installed programs of this PC alone.
function New-Install([string]$Package, [string]$Root) {
    if (Test-Path $Root) { throw "$Root is there already." }
    New-Item -ItemType Directory "$Root\packages" | Out-Null
    [IO.File]::WriteAllText("$Root\.portable", '')
    $z = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $Package).ProviderPath)
    try {
        foreach ($e in $z.Entries) {
            $n = [uri]::UnescapeDataString($e.FullName.Replace('\', '/'))
            if (-not $n.StartsWith('lib/app/') -or $n.EndsWith('/')) { continue }
            $n = $n.Substring(8)
            $to = if ($n -eq 'Squirrel.exe') { "$Root\Update.exe" } elseif ($n -eq 'VibeCast_ExecutionStub.exe') { "$Root\VibeCast.exe" } else { "$Root\current\$n" }
            New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $to)
        }
    }
    finally { $z.Dispose() }
    Copy-Item $Package "$Root\packages"
}
# The installed version in $Root finds the new one among the files in $Feed, fetches it and puts it in as it closes, all by itself. Then the new one has to
# hold exactly the files of $App and to start, with the settings of the old one.
function Confirm-Updates([string]$Root, [string]$Data, [string]$Feed, [string]$Version, [string]$App) {
    $mark = "<version>$Version</version>"
    $about = "$Root\current\sq.version"
    if ([IO.File]::ReadAllText($about).Contains($mark)) { throw "$Root has $Version already." }
    $after = { try { [IO.File]::ReadAllText($about).Contains($mark) -and -not (Get-Process Update -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Root\*" }) } catch { $false } }.GetNewClosure()
    Confirm-Starts "$Root\current\VibeCast.exe" $Data -Updates $Feed -Arrives "$Root\packages\VibeCastApp-$Version-full.nupkg" -After $after
    Confirm-Same $App "$Root\current" $NotPacked
    $was = ([IO.File]::ReadAllText("$Data\settings.json") | ConvertFrom-Json).ClientId
    Confirm-Starts "$Root\current\VibeCast.exe" $Data
    if (-not $was -or ([IO.File]::ReadAllText("$Data\settings.json") | ConvertFrom-Json).ClientId -ne $was) { throw 'The settings did not stay.' }
}

# What people get, tried in every way it comes to them. $Files is a folder with the downloads, $App what was built, $Old the version before.
function Confirm-Release([string]$Files, [string]$Version, [string]$App, $Old, [string]$Work) {
    $package = "$Files\VibeCastApp-$Version-full.nupkg"
    Confirm-Intact $package
    if (-not [Intact]::EndsWith("$Files\VibeCastApp-win-Setup.exe", $package)) { throw 'The installer does not hold the package.' }
    # A new install.
    New-Install $package "$Work\new"
    Confirm-Same $App "$Work\new\current" $NotPacked
    Confirm-Starts "$Work\new\current\VibeCast.exe" "$Work\new-data"
    if (-not $Old) { return }
    # The version before fetches it by itself, from the same list. With the small update if there is one, and otherwise the whole version.
    New-Install $Old.file "$Work\old"
    $feed = "$Work\feed"
    New-Item -ItemType Directory $feed | Out-Null
    $list = [IO.File]::ReadAllText("$Files\releases.win.json") | ConvertFrom-Json
    foreach ($f in $list.Assets) { Copy-Item "$Files\$($f.FileName)" $feed }
    Copy-Item "$Files\releases.win.json" $feed
    $small = $list.Assets | Where-Object Type -eq 'Delta'
    # The whole package is held back, so that the small update can't fail without anybody noticing.
    if ($small) { Remove-Item "$feed\VibeCastApp-$Version-full.nupkg" }
    Confirm-Updates "$Work\old" "$Work\old-data" $feed $Version $App
    if (-not $small) { return }
    Copy-Item $package $feed
    $list.Assets = @($list.Assets | Where-Object Type -ne 'Delta')
    [IO.File]::WriteAllText("$feed\releases.win.json", ($list | ConvertTo-Json -Depth 5 -Compress))
    New-Install $Old.file "$Work\whole"
    Confirm-Updates "$Work\whole" "$Work\whole-data" $feed $Version $App
}

# A version from the list of plugins, unpacked into a folder.
function Expand-Listed([string]$Id, $Version, [string]$Zip, [string]$To) {
    & "$env:SystemRoot\System32\curl.exe" -sSfL --retry 3 -o $Zip $Version.url
    if ($LASTEXITCODE -ne 0 -or (Get-FileHash $Zip -Algorithm SHA256).Hash -ne $Version.sha256) { throw "$Id $($Version.version) could not be fetched." }
    [IO.Compression.ZipFile]::ExtractToDirectory($Zip, $To)
}
# The newest version of a plugin in the list that is older than $Than, or null.
function Get-Listed($List, [string]$Id, [string]$Than = '9999.0.0') {
    ($List | Where-Object id -eq $Id).versions | Where-Object { $_ -and [version]$_.version -lt [version]$Than } | Sort-Object { [version]$_.version } | Select-Object -Last 1
}
# Puts a list of plugins on the disk in which $Id has one version only, the new one. Its files are those on this PC: $Files has the name of each and where it
# is. When there is a small update, the whole package is nowhere to be found, so that the small update can't fail without anybody noticing.
function New-PluginList($List, $Manifest, [string]$Package, $Small, [hashtable]$Files, [string]$To) {
    $new = [ordered]@{ version = $Manifest.version; api = $Manifest.api; url = $Files[$Package]; sha256 = (Get-FileHash $Files[$Package] -Algorithm SHA256).Hash; size = (Get-Item $Files[$Package]).Length; requires = $(if ($Manifest.requires) { $Manifest.requires } else { @{} }); changes = @() }
    if ($Small) {
        $new.url = "$To.held-back.zip"
        $here = { param($url) $name = ($url -split '/')[-1]; if ($Files[$name]) { $Files[$name] } else { $url } } # The others are public since an earlier version.
        $new.small = [ordered]@{ url = & $here $Small.url; sha256 = $Small.sha256; size = $Small.size
            parts = @($Small.parts | ForEach-Object { [ordered]@{ path = $_.path; url = & $here $_.url; sha256 = $_.sha256; size = $_.size; packed = $_.packed } }) }
    }
    $all = foreach ($p in $List) { if ($p.id -ne $Manifest.id) { $p } else { $one = [ordered]@{}; foreach ($k in $p.PSObject.Properties) { $one[$k.Name] = $k.Value }; $one.versions = @($new); $one } }
    [IO.File]::WriteAllText($To, (ConvertTo-Json @{ plugins = @($all) } -Depth 10))
}
# What an update left in $Data: exactly the files of $Whole, put to use, and by the way that was to be tried.
function Confirm-Came([string]$Data, [string]$Id, [string]$Version, [string]$Whole, [bool]$Small) {
    $log = if (Test-Path "$Data\plugins.log") { [IO.File]::ReadAllText("$Data\plugins.log") } else { '' }
    if ($Small -and ($log -match 'only the changes did not work' -or $log -notmatch "(?m)\b$Id\b.* $([regex]::Escape($Version)): fetched ")) { throw "The small update of $Id to $Version did not work: $log" }
    Confirm-Same $Whole "$Data\plugins\$Id\$Version"
    $is = ([IO.File]::ReadAllText("$Data\plugins\plugins.json") | ConvertFrom-Json).plugins.$Id
    if ($is.version -ne $Version -or -not $is.enabled) { throw "$Id $Version is there, but not in use: $log" }
}

# A packed plugin, with the plugins it needs from the list, in the VibeCast that people have: as a new one, and as an update of the version before, which
# that VibeCast finds, fetches and puts in by itself. $Files: the name of each file of the release and where it is on this PC. $Small: as in the list.
function Confirm-Plugin([string]$Zip, [string]$Registry, $Released, [string]$Work, $Small, [hashtable]$Files) {
    New-Install $Released.file "$Work\app"
    $exe = "$Work\app\current\VibeCast.exe"
    $list = ([IO.File]::ReadAllText($Registry) | ConvertFrom-Json).plugins
    $plugin = "$Work\plugin"
    [IO.Compression.ZipFile]::ExtractToDirectory($Zip, $plugin)
    Confirm-Intact $plugin
    $m = [IO.File]::ReadAllText("$plugin\plugin.json") | ConvertFrom-Json
    $known = @{ $m.id = $true }
    # Those that $Folder needs and that are not here yet, and what they need.
    function Get-Needs([string]$Folder) {
        $n = [IO.File]::ReadAllText("$Folder\plugin.json") | ConvertFrom-Json
        foreach ($need in @($n.requires.PSObject.Properties.Name | Where-Object { $_ -and -not $known[$_] })) {
            $known[$need] = $true
            $v = Get-Listed $list $need
            if (-not $v) { throw "$($n.id) needs $need, which is not in the list." }
            Expand-Listed $need $v "$Work\$need.zip" "$Work\need-$need"
            "$Work\need-$need"
            Get-Needs "$Work\need-$need"
        }
    }
    $needs = @(Get-Needs $plugin)
    Confirm-Starts $exe "$Work\data" (@($plugin) + $needs)

    $old = Get-Listed $list $m.id $m.version
    if (-not $old) { Write-Host "There is no older $($m.id), so no update was tried."; return }
    Expand-Listed $m.id $old "$Work\old.zip" "$Work\old"
    $needs += @(Get-Needs "$Work\old")
    New-PluginList $list $m (Split-Path $Zip -Leaf) $Small $Files "$Work\list.json"
    $data = "$Work\old-data"
    New-Item -ItemType Directory "$Work\no-updates" | Out-Null # Of VibeCast itself.
    # Whether the old one still loads does not matter: the new one may be there to repair just that.
    try { Confirm-Starts $exe $data (@("$Work\old") + $needs) -Updates "$Work\no-updates" -List "$Work\list.json" -Arrives "$data\plugins\$($m.id)\$($m.version)\plugin.json" -AnyPlugins }
    catch { throw "$($m.id) $($old.version) does not update to $($m.version): $($_.Exception.Message)`n$(if (Test-Path "$data\plugins.log") { [IO.File]::ReadAllText("$data\plugins.log") })" }
    Confirm-Came $data $m.id $m.version $plugin ([bool]$Small)
    Move-Item "$data\plugins.log" "$data\plugins-before.log" # So that the next one only tells of the next start.
    Confirm-Starts $exe $data -Runs @{ $m.id = $m.version } -List "$Work\list.json"
    Write-Host "$($m.id) $($old.version) updates itself to $($m.version)$(if ($Small) { ' with the small update' })."
}
