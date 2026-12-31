<#
Puts several finished branches into one release: merges them, runs all tests once on the result, and publishes it.

  .\tools\ship.ps1 -Plugin ..\VibeCast-plugin-retro -Version 1.59.0 -Branches real-labels, room-sounds -Changes 'One line', 'Another line'
  .\tools\ship.ps1 -Branches season-bar, party-panel            VibeCast itself. What is new comes from CHANGES.md of the branches
  ... -DryRun                                                   everything except publishing
  ... -Busy                                                     for a PC that other work keeps full: with normal priority, and less at a time. See turn.ps1

Run it in the main VibeCast folder, on main. Name commits rather than branches (-Branches 28ae54d, 4b27296): a
branch can move on between the decision and the release. Branches are taken from this PC, or from GitHub as origin/name. The merge is made in a folder of its own beside
the repository, <name>-merge, which stays, so the next build there is short. When a merge needs a decision, the script stops: settle and commit it there,
then run the same line again with -Continue.
#>
param([string]$Plugin, [string]$Version, [Parameter(Mandatory)][string[]]$Branches, [string[]]$Changes = @(), [switch]$Continue, [switch]$DryRun, [switch]$Busy)

$ErrorActionPreference = 'Stop'
$env:VIBECAST_BUSY = if ($Busy) { '1' } else { $null } # For turn.ps1 and what is run from here.
$app = Split-Path $PSScriptRoot
. "$PSScriptRoot\turn.ps1"

function Invoke-Git([string]$In, [Parameter(ValueFromRemainingArguments)][string[]]$Rest) {
    git -C $In @Rest
    if ($LASTEXITCODE -ne 0) { throw "git $($Rest -join ' ') failed in $In." }
}

# The manifest without its version, which every branch changes.
function Read-Manifest([string]$In, [string]$At) { ((git -C $In show "${At}:plugin.json") -join "`n") -replace '"version": *"[^"]*"', '' }

$from = if ($Plugin) { (Resolve-Path $Plugin).Path.TrimEnd('\') } else { $app }
if ($Plugin) {
    if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'A plugin needs its new -Version, such as 1.59.0.' }
    if (-not $Changes -and -not $DryRun) { throw 'Say what is new with -Changes.' }
}

# The release before may still be changing files here. A plugin does not wait for one of VibeCast: plugin.ps1 brings this folder to the newest main when it needs it.
$name = ((git -C $from remote get-url origin) -replace '\.git$', '') -replace '^.*/', ''
Enter-Turn $(if ($Plugin) { "Release.$name" } else { 'Release' })
if ((git -C $app rev-parse --abbrev-ref HEAD) -ne 'main') { throw "$app is not on main." }
if (-not $Plugin -and (git -C $app status --porcelain)) { throw "$app has changes that are not committed." }
Invoke-Git $from fetch --quiet --tags origin
if ($Plugin -and (git -C $from ls-remote --tags origin "v$Version")) { throw "$Version is out already." }

# ---- Merge ----
$root = Split-Path (git -C $from rev-parse --path-format=absolute --git-common-dir)
$dir = "$root-merge"
if (-not (Test-Path $dir)) { Invoke-Git $from worktree add --quiet --detach $dir origin/main }
if (git -C $dir status --porcelain) { throw "$dir has changes that are not committed. Finish the merge there and commit it, then use -Continue." }
if (-not $Continue) { Invoke-Git $dir checkout --quiet --detach origin/main }

# What each name means now holds for the whole run, and is said.
foreach ($b in $Branches) { Write-Host (git -C $dir log -1 --format="$b is %h, %cr: %s" $b); if ($LASTEXITCODE -ne 0) { throw "There is no $b." } }
$commits = @('origin/main') + ($Branches | ForEach-Object { git -C $dir rev-parse "$_^{commit}" })
foreach ($b in $commits) {
    git -C $dir merge --no-edit --quiet $b
    if ($LASTEXITCODE -eq 0) { Write-Host "merged $b"; continue }
    $open = @(git -C $dir diff --name-only --diff-filter=U)
    if (-not $open) { throw "$b could not be merged." }
    foreach ($f in $open) {
        # Compiled shaders are made again below, from the merged source.
        if ($f -like 'src/Room/shaders/compiled/*') {
            git -C $dir checkout --quiet --ours -- $f
            if ($LASTEXITCODE -ne 0) { git -C $dir checkout --quiet --theirs -- $f }
            Invoke-Git $dir add -- $f
        }
        elseif ($f -eq 'plugin.json') {
            $base, $ours, $theirs = (git -C $dir merge-base HEAD $b), 'HEAD', $b | ForEach-Object { Read-Manifest $dir $_ }
            $side = if ($theirs -eq $base) { '--ours' } elseif ($ours -eq $base) { '--theirs' } else { $null }
            if ($side) { Invoke-Git $dir checkout --quiet $side -- $f; Invoke-Git $dir add -- $f }
        }
    }
    $open = @(git -C $dir diff --name-only --diff-filter=U)
    if ($open) { throw "$b needs a decision in $dir`: $($open -join ', '). Settle and commit it there, then run this again with -Continue." }
    Invoke-Git $dir commit --quiet --no-edit
    Write-Host "merged $b"
}
if (git -C $dir grep -lE '^(<{7}|>{7}) ') { throw 'A file still has the marks of an unfinished merge.' }

# ---- VibeCast itself ----
if (-not $Plugin) {
    $commit = git -C $dir rev-parse HEAD
    if ($DryRun) {
        & "$dir\tools\release.ps1" -DryRun -Busy:$Busy
        return
    }
    # release.ps1 tests what was merged before anything of it leaves this PC.
    Invoke-Git $app merge --quiet --ff-only $commit
    if ($Version) { & "$app\tools\release.ps1" $Version -Busy:$Busy } else { & "$app\tools\release.ps1" -Busy:$Busy }
    return
}

# ---- A plugin ----
$manifest = "$dir\plugin.json"
$text = [IO.File]::ReadAllText($manifest)
$new = [regex]::Replace($text, '("version": *")[^"]*"', "`${1}$Version`"")
if ($new -ne $text) { [IO.File]::WriteAllText($manifest, $new); Invoke-Git $dir commit --quiet -m "Version $Version" -- plugin.json }
dotnet build "$dir\src" -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "What was merged does not build. Fix and commit it in $dir, then run this again with -Continue." }
$made = @(git -C $dir status --porcelain | ForEach-Object { $_.Substring(3) })
if ($made) {
    if ($made | Where-Object { $_ -notlike 'src/Room/shaders/compiled/*' }) { throw "Building changed $($made -join ', ') in $dir." }
    Invoke-Git $dir add -- src/Room/shaders/compiled
    Invoke-Git $dir commit --quiet -m 'Shaders of the merged source'
}
if ($DryRun) { & "$PSScriptRoot\plugin.ps1" $dir -DryRun -Busy:$Busy; return }
& "$PSScriptRoot\plugin.ps1" $dir @Changes -Busy:$Busy

$id = ($new | ConvertFrom-Json).name
Write-Host "$id $Version is out, with $($Branches -join ', ')." -ForegroundColor Green
