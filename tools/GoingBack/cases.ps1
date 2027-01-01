<#
Updates an installed VibeCast to versions that are broken on purpose, each in its own way, and looks whether the one before comes back by itself.
Confirm-Back in tools/back.ps1 is the one of these that every release runs. This is the whole list, for when something about it changes.

  .\tools\GoingBack\cases.ps1 -Prepare                    builds the trial versions into build\going-back, about 5 minutes. Starts nothing
  .\tools\GoingBack\cases.ps1 -List                       the names of the cases
  .\tools\GoingBack\cases.ps1 zeros-exit,missing          runs these, one after the other, one to two minutes each. Without names: all
  .\tools\GoingBack\cases.ps1 -Dry                        only makes the install and the broken version of each case, and starts nothing

It starts released copies, on a desktop that is never shown, with folders of their own for the app, its settings and temporary files. With settings of their
own they also have names of their own (Names.cs), so the person's VibeCast can be open, and opened, meanwhile. Nothing is started when the trial version has not
got that, and each case looks at the names of what is open. The released versions up to 0.1.326 have not. None of them is started here.
A power cut is only played: all that the case started is ended in the middle of it.
#>
param([string[]]$Only, [switch]$Prepare, [switch]$List, [switch]$Dry)
$ErrorActionPreference = 'Stop'
$here = Split-Path (Split-Path $PSScriptRoot)
$built = "$here\build\going-back"
$from = '0.1.327'; $to = '0.1.328' # Only names of the trial versions. They never leave this PC.
. "$here\tools\turn.ps1"; . "$here\tools\upload.ps1"; . "$here\tools\intact.ps1"; . "$here\tools\starts.ps1"; . "$here\tools\back.ps1"
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

# What is put in before the main window is made, in a copy of the source.
$faults = [ordered]@{
    hang     = 'Thread.Sleep(-1);'
    slow     = 'Thread.Sleep(50000);'
    second   = 'if (Watching.Last?.Unproven() is { Worked: 1 }) throw new InvalidOperationException("on purpose, the second time");'
    scramble = 'System.IO.File.WriteAllText(System.IO.Path.Combine(Settings.Folder, "settings.json"), "{ not readable"); throw new InvalidOperationException("on purpose");'
    exit0    = 'Environment.Exit(0);'
    late     = 'new Thread(() => { Thread.Sleep(9000); throw new InvalidOperationException("on purpose, after the window"); }).Start();'
}
function Invoke-Built([string[]]$Given) { & dotnet @Given --nologo -v q | Out-Host; if ($LASTEXITCODE) { throw "dotnet $($Given -join ' ') failed." } }

if ($Prepare) {
    if (Test-Path $built) { Remove-Item $built -Recurse -Force }
    New-Item -ItemType Directory "$built\faults" | Out-Null
    $old = Get-GoodRelease 'https://github.com/channelcat2/VibeCast' "$here\build\last" '' "$here\build\packages"
    if (-not $old) { throw 'There is no released version to take the updater from.' }
    Invoke-Built 'publish', "$here\src\VibeCast", '-c', 'Release', '--self-contained', '-o', "$built\app", "-p:Version=$from"
    python -X utf8 "$PSScriptRoot\pack.py" $old.file "$built\app" $from "$built\base.nupkg"; if ($LASTEXITCODE) { throw 'The trial version could not be packed.' }
    Invoke-Built 'build', "$PSScriptRoot\Bad", '-c', 'Release', '-o', "$built\bad", "-p:App=$built\app"
    # The source as it is committed, so commit first. Git's own copy, so that nothing in this folder is touched.
    git -C $here archive --format=zip -o "$built\source.zip" HEAD; if ($LASTEXITCODE) { throw 'git archive failed.' }
    [IO.Compression.ZipFile]::ExtractToDirectory("$built\source.zip", "$built\source")
    $main = "$built\source\src\VibeCast\Program.cs"; $text = [IO.File]::ReadAllText($main); $mark = 'var window = _window = new MainWindow();'
    if (($text -split [regex]::Escape($mark)).Count -ne 2) { throw "Program.cs has no single '$mark' any more, where the faults go in." }
    foreach ($f in $faults.Keys) {
        Write-Host "Building the fault '$f'"
        [IO.File]::WriteAllText($main, "#pragma warning disable CS0162`n" + $text.Replace($mark, "$($faults[$f])`n        $mark"))
        Invoke-Built 'publish', "$built\source\src\VibeCast", '-c', 'Release', '--self-contained', '-o', "$built\out", "-p:Version=$to"
        Copy-Item "$built\out\VibeCast.dll" "$built\faults\$f.dll"
    }
    # One that plugins can ask more of, and that breaks: a plugin that came with it has to go back too.
    $sdk = "$built\source\src\VibeCast.Sdk\Plugin.cs"; $s = [IO.File]::ReadAllText($sdk)
    if ($s -notmatch 'const int Version = (\d+);') { throw 'Plugin.cs does not say its version where it did.' }
    $api = [int]$Matches[1]
    [IO.File]::WriteAllText($sdk, $s.Replace("const int Version = $api;", "const int Version = $($api + 1);"))
    [IO.File]::WriteAllText($main, $text.Replace($mark, "$($faults.late)`n        $mark"))
    Invoke-Built 'publish', "$built\source\src\VibeCast", '-c', 'Release', '--self-contained', '-o', "$built\newer", "-p:Version=$to"
    foreach ($f in 'VibeCast', 'VibeCast.Sdk', 'VibeCast.Core') { Copy-Item "$built\newer\$f.dll" "$built\faults\newer-$f.dll" }
    [IO.File]::WriteAllText("$built\api.txt", "$api")
    Remove-Item "$built\source", "$built\source.zip", "$built\out", "$built\newer" -Recurse -Force
    Write-Host "The trial versions are in $built." -ForegroundColor Green
    return
}

$cases = [ordered]@{}
function Add-Case([string]$Name, [scriptblock]$Broken, [scriptblock]$Steps, [switch]$Damaged, $With) { $script:cases[$Name] = @{ broken = $Broken; steps = $Steps; damaged = [bool]$Damaged; with = $With } }
function Get-Empty([string[]]$Files) { $h = @{}; foreach ($f in $Files) { $h[$f] = New-Object byte[] (Get-Item "$built\app\$f").Length }; $h }
function Get-Fault([string]$Name) { @{ 'VibeCast.dll' = [IO.File]::ReadAllBytes("$built\faults\$Name.dll") } }
function Confirm-Settings([string]$d) { $id = ([IO.File]::ReadAllText("$d\settings.json") | ConvertFrom-Json).ClientId; if ($id -ne 'kept-1234') { throw "The settings are lost: $id" } }
function Confirm-Installed([string]$r, [string]$Version) { if ((Get-Installed $r) -ne $Version) { throw "$(Get-Installed $r) is installed instead of $Version." } }
function Test-Kept([string]$r) { Test-Path "$r\last\state.txt" }
function Add-Plugin([string]$d, [string]$Mode, [string]$Version = '1.0.0', [int]$Api = [int][IO.File]::ReadAllText("$built\api.txt")) {
    $p = "$d\plugins\bad\$Version"; New-Item -ItemType Directory -Force $p | Out-Null
    Copy-Item "$built\bad\Bad.dll" $p
    [IO.File]::WriteAllText("$p\mode.txt", "$Mode $to")
    [IO.File]::WriteAllText("$p\plugin.json", '{"id":"bad","name":"Bad one","description":"For a check","version":"' + $Version + '","api":' + $Api + ',"assembly":"Bad.dll","requires":{},"icon":"M4 5H20V16H4Z"}')
}
function Set-Plugins([string]$d, [string]$More = '') { [IO.File]::WriteAllText("$d\plugins\plugins.json", '{"plugins":{"bad":{"version":"1.0.0","enabled":true}}' + $More + '}') }
function Get-Plugin([string]$d) { ([IO.File]::ReadAllText("$d\plugins\plugins.json") | ConvertFrom-Json).plugins.bad }
# It went in, it does not open, and the one before is back with everything.
$comesBack = { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to; Confirm-Installed $r $to; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
$two = { Get-Empty 'Microsoft.Windows.SDK.NET.dll', 'WinRT.Runtime.dll' } # What 0.1.325 had.

Add-Case good { @{} } {
    param($desk, $r, $d, $f)
    Step-Update $desk $r $d $f $to; Confirm-Installed $r $to
    foreach ($i in 1, 2, 3) { if (-not (Test-Kept $r)) { throw "The one before was gone before start $i." }; [void](Step-Open $desk $r $to); Step-Close $desk $r }
    [void](Step-Open $desk $r $to); Wait-Until 'the one before is gone' 30 { -not (Test-Path "$r\last") }; Step-Close $desk $r; Confirm-Settings $d
}
Add-Case zeros-exit $two {
    param($desk, $r, $d, $f)
    & $comesBack $desk $r $d $f
    Confirm-Same "$built\app" "$r\current" ($NotPacked + 'files.sha256')
    # It is not put in again.
    [void](Step-Open $desk $r $from); Start-Sleep 25
    if (Test-Path "$r\packages\VibeCastApp-$to-full.nupkg") { throw 'The broken version was fetched again.' }
    Step-Close $desk $r; Start-Sleep 3; Confirm-Installed $r $from
}
Add-Case zeros-restart $two { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to -AtStart; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
Add-Case missing { @{ 'WinRT.Runtime.dll' = $null } } $comesBack
# These do not even get as far as Main, so they have to be gone when VibeCast has closed.
Add-Case nomain { Get-Empty 'VibeCast.dll' } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to; Confirm-Installed $r $from; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
Add-Case nomain-restart { Get-Empty 'coreclr.dll' } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to -AtStart; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
# Without this one, .NET shows an error box, and the program stays open behind it until somebody presses OK.
Add-Case nohost { @{ 'hostfxr.dll' = $null } } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to; Confirm-Installed $r $from; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
Add-Case nohost-restart { @{ 'hostfxr.dll' = $null } } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to -AtStart; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
Add-Case download $two { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to -Refused; Start-Sleep 2; Confirm-Installed $r $from } -Damaged
Add-Case exit0 { Get-Fault exit0 } $comesBack
Add-Case scramble { Get-Fault scramble } $comesBack
Add-Case second { Get-Fault second } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to; [void](Step-Open $desk $r $to); Step-Close $desk $r; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
Add-Case late { Get-Fault late } $comesBack
Add-Case hang { Get-Fault hang } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to; $env:VIBECAST_HANGS = '15000'; [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r }
Add-Case slow { Get-Fault slow } { param($desk, $r, $d, $f) Step-Update $desk $r $d $f $to; [void](Step-Open $desk $r $to); if (@(Get-Content "$d\updates.log").Count -ne 1) { throw 'It did not just wait.' }; Confirm-Settings $d; $desk.Cut() }
foreach ($m in 'ends', 'throws', 'later', 'quiet', 'hangs') {
    Add-Case "plugin-$m" { @{} } {
        param($desk, $r, $d, $f, $m)
        Add-Plugin $d $m; Set-Plugins $d
        Step-Update $desk $r $d $f $to; Confirm-Installed $r $to
        if ($m -eq 'hangs') { $env:VIBECAST_HANGS = '15000' }
        [void](Step-Open $desk $r $to); Start-Sleep 1
        # One that only throws while it starts is caught by VibeCast itself.
        if ((Get-Plugin $d).enabled -ne ($m -eq 'throws')) { throw "The plugin is $(if ((Get-Plugin $d).enabled) { 'still on' } else { 'off' })." }
        Confirm-Settings $d; Step-Close $desk $r
    } -With $m
}
Add-Case plugin-back { @{ 'VibeCast.dll' = [IO.File]::ReadAllBytes("$built\faults\newer-VibeCast.dll"); 'VibeCast.Sdk.dll' = [IO.File]::ReadAllBytes("$built\faults\newer-VibeCast.Sdk.dll"); 'VibeCast.Core.dll' = [IO.File]::ReadAllBytes("$built\faults\newer-VibeCast.Core.dll") } } {
    param($desk, $r, $d, $f)
    Add-Plugin $d none; Add-Plugin $d none '2.0.0' ([int][IO.File]::ReadAllText("$built\api.txt") + 1); Set-Plugins $d ',"coming":{"bad":{"version":"2.0.0"}}'
    Step-Update $desk $r $d $f $to; [void](Step-Open $desk $r $from)
    $p = Get-Plugin $d; if ($p.version -ne '1.0.0' -or -not $p.enabled) { throw "The plugin did not go back: $($p | ConvertTo-Json -Compress)" }
    Step-Close $desk $r
}
# The copy that is kept is damaged too. Then nothing must be made worse, and it has to say so.
Add-Case lastdamaged $two {
    param($desk, $r, $d, $f)
    Step-Update $desk $r $d $f $to; [IO.File]::WriteAllBytes("$r\last\app\WinRT.Runtime.dll", (New-Object byte[] 100))
    [void]$desk.Start("$r\current\VibeCast.exe", '')
    Wait-Until 'it says so' 90 { (Test-Path "$d\updates.log") -and [IO.File]::ReadAllText("$d\updates.log").Contains('Nothing is left') }
    Start-Sleep 2; Write-Host "       $($desk.Windows() -join '  ')"; Confirm-Installed $r $to
}
# The power fails at some moment of the first start or of going back. Whatever was there then, the next start ends in the one before.
foreach ($ms in 300, 1500, 2600, 3400, 3800, 4200, 5000) {
    Add-Case "cut-$ms" $two {
        param($desk, $r, $d, $f, $ms)
        Step-Update $desk $r $d $f $to
        [void]$desk.Start("$r\current\VibeCast.exe", ''); Start-Sleep -Milliseconds $ms; $desk.Cut(); Start-Sleep 1
        Write-Host "       after the cut: $(Get-Installed $r), the one before is there: $(Test-Kept $r)"
        [void](Step-Open $desk $r $from); Confirm-Settings $d; Step-Close $desk $r
    } -With $ms
}

if ($List) { $cases.Keys; return }
$names = @(if ($Only) { $Only -split ',' } else { $cases.Keys }); foreach ($n in $names) { if (-not $cases.Contains($n)) { throw "There is no case $n. -List says which there are." } }
if (-not (Test-Path "$built\api.txt")) { throw 'The trial versions are not built yet. Run this with -Prepare first.' }
if (-not $Dry) {
    if (-not (Test-OwnNames "$built\base.nupkg")) { throw 'The trial version has no names of its own, so the VibeCast of the person would not open while a case runs. Nothing was started.' }
    foreach ($f in @($faults.Keys) + 'newer-VibeCast') { if (-not (Test-Marked ([IO.File]::ReadAllBytes("$built\faults\$f.dll")))) { throw "$f.dll has no names of its own. Nothing was started." } }
}
$work = "$built\work-$([guid]::NewGuid().ToString('N').Substring(0, 6))"
$temp = $env:TEMP, $env:TMP
$failed = @()
try {
    foreach ($n in $names) {
        $r = "$work\$n\app"; $d = "$work\$n\data"; $f = "$work\$n\feed"; $clock = [Diagnostics.Stopwatch]::StartNew(); $c = $cases[$n]
        New-Item -ItemType Directory -Force $d, "$work\$n\temp" | Out-Null
        New-Install "$built\base.nupkg" $r
        New-Feed "$built\base.nupkg" $to (& $c.broken) $f -Damaged:$c.damaged
        if ($Dry) { Write-Host "made $n, $([int]$clock.Elapsed.TotalSeconds) s: $(Get-Installed $r), $((Get-Item "$f\*.nupkg").Name)"; Remove-Item "$work\$n" -Recurse -Force; continue }
        # One turn for each case, so that a release that waits gets in between.
        Use-Released {
            $desk = [VibeCastDesk]::new()
            # The watcher is put into the temporary folder, by a name that an installed one may have too.
            $env:TEMP = $env:TMP = "$work\$n\temp"
            try { & $c.steps $desk $r $d $f $c.with | Out-Null; Write-Host "OK   $n, $([int]$clock.Elapsed.TotalSeconds) s" -ForegroundColor Green }
            catch { $script:failed += $n; Write-Host "FAIL $n, $([int]$clock.Elapsed.TotalSeconds) s: $($_.Exception.Message) Installed: $(Get-Installed $r). Open: $($desk.Windows() -join '  ')" -ForegroundColor Red }
            finally { $desk.Dispose(); $env:TEMP, $env:TMP = $temp; $env:VIBECAST_DATA = $env:VIBECAST_UPDATES = $env:VIBECAST_HANGS = $null }
        }
        foreach ($l in 'updates.log', 'crash.txt') { if (Test-Path "$d\$l") { Get-Content "$d\$l" -TotalCount 12 | ForEach-Object { Write-Host "       $_" } } }
        Start-Sleep 1
        if ($n -notin $failed) { Remove-Item "$work\$n" -Recurse -Force -ErrorAction SilentlyContinue } # What failed stays, to look at.
    }
}
finally { if (-not $failed) { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue } }
if ($failed) { throw "These did not end as they should: $($failed -join ', '). What they left is in $work." }
