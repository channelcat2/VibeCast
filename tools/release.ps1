<#
Tests, builds and publishes a VibeCast release from this PC. Installed copies then update themselves to it.

  .\tools\release.ps1              the next small version, such as 0.1.2 after 0.1.1
  .\tools\release.ps1 0.2.0        this version
  .\tools\release.ps1 -DryRun      everything except pushing and publishing
  .\tools\release.ps1 -Busy        for a PC that other work keeps full: with normal priority, and less at a time. See turn.ps1
  .\tools\release.ps1 -Again       runs the tests also when exactly these files have passed them, as after a release that failed later

The files go to GitHub while the tests still run, as a draft that nobody else can see. It is made public when the tests and the journeys have passed, and
deleted when they have not.

Before that, what GitHub holds is fetched back and tried as people get it: installed and started, and put in by the version before as an update. Every file
in it is checked too, see intact.ps1 and starts.ps1. When one of these checks fails, nothing is published, and there is no way around them.

Write what people will notice under "## Next" in CHANGES.md first. The app shows it, and so does the release page.
Needs the .NET 10 SDK, and a Git sign-in that may write to the repository (or a token in GITHUB_TOKEN).
#>
param([string]$Version, [switch]$DryRun, [switch]$Again, [switch]$Busy)

$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/channelcat2/VibeCast'
Set-Location (Split-Path $PSScriptRoot)
$env:VIBECAST_BUSY = if ($Busy) { '1' } else { $null } # For turn.ps1 and the journeys.
. "$PSScriptRoot\turn.ps1"
. "$PSScriptRoot\again.ps1"
. "$PSScriptRoot\upload.ps1"
. "$PSScriptRoot\intact.ps1"
. "$PSScriptRoot\starts.ps1"
. "$PSScriptRoot\back.ps1"
Enter-Turn 'Release'
Enter-Turn 'Public' # Until this version is out. A plugin that is ready meanwhile comes after it, as it may need it.
$clock = [Diagnostics.Stopwatch]::StartNew()

function Invoke-Step([string]$Name, [scriptblock]$Do, [string]$Otherwise = 'Nothing was published.') {
    Write-Host ('== {0} ({1:0} s)' -f $Name, $clock.Elapsed.TotalSeconds) -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    & $Do
    if ($LASTEXITCODE -ne 0) { throw "$Name failed. $Otherwise" }
}

# What is published must be what is committed, and must contain everything already on GitHub.
if (git status --porcelain) { throw 'There are changes that are not committed. Commit them first.' }
Invoke-Step 'Read GitHub' { git fetch --quiet --tags origin main }
git merge-base --is-ancestor origin/main HEAD
if ($LASTEXITCODE -ne 0) { throw 'GitHub has newer commits on main. Pull or rebase first.' }

$last = git ls-remote --tags origin | ForEach-Object { if ($_ -match 'refs/tags/v(\d+\.\d+\.\d+)$') { [version]$Matches[1] } } | Sort-Object | Select-Object -Last 1
if ($LASTEXITCODE -ne 0) { throw 'Could not read the released versions.' }
if (-not $last) { $last = [version]'0.0.0' }
$list = Join-Path (Get-Location) 'CHANGES.md'
$changes = [IO.File]::ReadAllText($list) -replace "`r`n", "`n"
# A release puts its number in the list on main minutes before its tag exists. Until then that number is taken.
$listed = [regex]::Matches($changes, '(?m)^## (\d+\.\d+\.\d+) *$') | ForEach-Object { [version]$_.Groups[1].Value } | Sort-Object | Select-Object -Last 1
if ($listed -gt $last -and (-not $Version -or [version]$Version -le $listed)) {
    throw "$listed is being published right now, or its upload failed. Look at $repo/releases, and try again once it is there. If it never comes, give a higher version yourself."
}
if (-not $Version) { $Version = "$($last.Major).$($last.Minor).$($last.Build + 1)" }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "'$Version' is not a version such as 0.2.0." }
if ([version]$Version -le $last) { throw "$Version is not higher than the last release, $last." }
Write-Host "VibeCast $Version, after $last"

if ($changes -notmatch '(?ms)^## Next *\n(?:(?!^## ).)*?^- \S') {
    throw 'CHANGES.md has nothing under "## Next". Write what people will notice there, one line each starting with "- ", and commit it.'
}

# Asked for now, so a missing sign-in shows before the long part. Never printed.
$token = if ($DryRun) { $env:GITHUB_TOKEN } else { Get-SignIn }

$out = Join-Path (Get-Location) 'build\release'
# The version that people have, which has to find and put in this one. One that was withdrawn, by marking it as a pre-release, does not count, and neither does
# one with damaged files. It is usually still here from the last time.
$keep = Join-Path (Get-Location) 'build\last'
$old = $null
if ($last -gt [version]'0.0.0') { Invoke-Step 'Get the last good version' { $script:old = Get-GoodRelease $repo $keep $token "$out\packages" } }
if ($old) {
    Write-Host "The last good version is $($old.version)."
    if (-not (Test-OwnNames $old.file)) { Confirm-Free } # It is started further below, and can't be beside another one. Now, and not after everything else is done.
}
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

# What was Next is this version from here on. Put back below if anything fails.
$changes = $changes -replace '(?m)^## Next *\n', "## Next`n`n## $Version`n"
[IO.File]::WriteAllText($list, $changes)
$committed = $false
$tests = $null
$draft = $null
# These files, without the new number in the list of changes, which is the only thing that a release adds.
$state = Get-TestedState (Get-Location)
try {
# A merge that was not finished must never go out. The pages' scripts are only text to the compiler, so it would not notice.
if (git grep -lE '^(<{7}|>{7}) ') { throw 'A file still has the marks of an unfinished merge.' }
Enter-Turn 'Tests'
# Once, on a full PC, it failed without naming an error. Then build.log has more.
New-Item -ItemType Directory -Force $out | Out-Null
Clear-Built (Get-Location)
Invoke-Step 'Build what is tested' { dotnet build tools/build.proj --nologo -v q "-p:Version=$Version" "-flp:LogFile=$out\build.log;Verbosity=detailed" }
# A test that hangs ends the run and is named, instead of holding it up for good. The longest one took seven minutes on a full PC.
$how = '--blame-hang --blame-hang-timeout 15m --blame-hang-dump-type none'
$few = if ($Busy) { '-- xUnit.MaxParallelThreads=4' } else { '' }
if (-not $Again -and (Test-Tested (Get-Location) "tests $state")) { Write-Host 'Exactly these files passed all tests already.' -ForegroundColor Green }
else {
    # The tests run while everything is built and packed. Nobody can get anything of it before they have passed, see below.
    Write-Host '== Test, beside the next steps' -ForegroundColor Cyan
    $tests = Start-Beside 'Test' dotnet "test tests/VibeCast.Tests -c Release --nologo --no-build --logger `"trx;LogFileName=first.trx`" --results-directory `"$out\tests`" $how $few"
}
# Self-contained: brings .NET along, so a PC without it works too. Twice, each time from nothing but the source and the packages, because a PC that makes
# mistakes makes them in another place the second time. The compiler gives the same files for the same source.
foreach ($to in 'twice\', '') {
    Clear-Built (Get-Location)
    Invoke-Step 'Build' { dotnet publish src/VibeCast -c Release --self-contained -o "$out\${to}app" "-p:Version=$Version" }
    if ($to -eq '') { Confirm-Packages 'src\VibeCast\obj\project.assets.json' (Join-Path (git rev-parse --path-format=absolute --git-common-dir) 'vibecast-packages.txt') @("vpk/$(((Get-Content dotnet-tools.json -Raw) | ConvertFrom-Json).tools.vpk.version)") }
    # The server for a NAS or another PC that is always on: runs on anything with .NET, and fetches later versions of itself from the releases. And the same as
    # one file with .NET inside, which installs itself on Windows.
    Invoke-Step 'Build the server' { dotnet publish src/VibeCast.Server -c Release --nologo -v q -o "$out\${to}server" "-p:Version=$Version" -p:UseAppHost=false }
    if ($to -eq '') { Confirm-Packages 'src\VibeCast.Server\obj\project.assets.json' (Join-Path (git rev-parse --path-format=absolute --git-common-dir) 'vibecast-packages.txt') }
    Invoke-Step 'Build the installer of the server' { dotnet publish src/VibeCast.Server -c Release --nologo -v q -o "$out\${to}server-win" "-p:Version=$Version" -p:ServerSetup=true }
}
Invoke-Step 'Compare the two builds' { foreach ($d in 'app', 'server', 'server-win') { Confirm-Same "$out\twice\$d" "$out\$d"; Confirm-Intact "$out\$d" } }
Remove-Item "$out\twice" -Recurse -Force
# What an update compares its files with, see QuickPackage.cs.
[IO.File]::WriteAllLines("$out\app\files.sha256", @(Get-ChildItem "$out\app" -Recurse -File | ForEach-Object { @{ name = $_.FullName.Substring("$out\app\".Length).Replace('\', '/'); file = $_.FullName } } | Where-Object { $_.name -notin $NotPacked } |
    ForEach-Object { "$((Get-FileHash -LiteralPath $_.file -Algorithm SHA256).Hash) $($_.name)" }))
Compress-Archive "$out\server\*" "$out\VibeCast.Server.zip"
Confirm-Intact "$out\VibeCast.Server.zip"
Copy-Item "$out\server-win\VibeCast.Server.exe" "$out\VibeCastServer-win-Setup.exe"
Invoke-Step 'Get the packaging tool' { dotnet tool restore }
New-Item -ItemType Directory -Force "$out\packages" | Out-Null
# With the last release at hand, the new one includes a small update holding only what changed. Not after a version that was withdrawn: some PCs have that one,
# and a small update would be put together from its files. All of them fetch the whole version then.
$small = $old -and $old.version -eq $last
if ($small) { Copy-Item $old.file "$out\packages" } else { Write-Host 'Without a small update: everybody fetches the whole version.' -ForegroundColor Yellow }
# The last ten versions, because someone may have skipped a few.
$notes = [regex]::Matches($changes, '(?ms)^## \d.*?(?=^## |\z)') | Select-Object -First 10 | ForEach-Object { $_.Value.TrimEnd() }
[IO.File]::WriteAllText("$out\notes.md", ($notes -join "`n`n") + "`n")
Invoke-Step 'Build the installer' {
    # The id names the install folder. It must differ from the settings folder, VibeCast, which removal would delete.
    dotnet vpk pack --packId VibeCastApp --packTitle VibeCast --packVersion $Version --packDir "$out\app" --mainExe VibeCast.exe `
        --icon src/VibeCast/VibeCast.ico --framework webview2 --noPortable --releaseNotes "$out\notes.md" -o "$out\packages" `
        --signTemplate "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\starter.ps1`" {{file}}" --signExclude '^(?!.*_ExecutionStub\.exe$)'
}
# The starter beside the app is our own, and the same in every version.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead("$out\packages\VibeCastApp-$Version-full.nupkg")
try {
    $starters = @($zip.Entries | Where-Object Name -like '*_ExecutionStub.exe')
    if ($starters.Count -ne 1) { throw "The package has $($starters.Count) starters instead of one." }
    $stream = $starters[0].Open()
    try { $packed = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
}
finally { $zip.Dispose() }
if ($packed -ne (Get-FileHash src/VibeCast.Starter/VibeCast.exe -Algorithm SHA256).Hash) { throw 'The package does not have our own starter.' }
Invoke-Step 'Look at every file in the package' {
    Confirm-Intact "$out\packages\VibeCastApp-$Version-full.nupkg"
    Confirm-Package "$out\packages\VibeCastApp-$Version-full.nupkg" "$out\app"
    if (-not [Intact]::EndsWith("$out\packages\VibeCastApp-win-Setup.exe", "$out\packages\VibeCastApp-$Version-full.nupkg")) { throw 'The installer does not hold the package.' }
}

# What the updater looks for: the list of the files of this version alone. Those in the folder name the version before too.
$feed = [IO.File]::ReadAllText("$out\packages\releases.win.json") | ConvertFrom-Json
$feed.Assets = @($feed.Assets | Where-Object Version -eq $Version)
$full = "VibeCastApp-$Version-full.nupkg"
if (@($feed.Assets | Where-Object FileName -eq $full).Count -ne 1) { throw 'The list of files does not name the new version.' }
if (@($feed.Assets | Where-Object Type -eq 'Delta').Count -ne [int]$small) { throw 'The small update is missing, or there is one that must not be.' }
foreach ($f in $feed.Assets) { if ((Get-FileHash "$out\packages\$($f.FileName)" -Algorithm SHA256).Hash -ne $f.SHA256) { throw "$($f.FileName) is not what the list says." } }
$send = Join-Path $out 'send'
New-Item -ItemType Directory $send | Out-Null
[IO.File]::WriteAllText("$send\releases.win.json", ($feed | ConvertTo-Json -Depth 5 -Compress))
[IO.File]::WriteAllLines("$send\RELEASES", @([IO.File]::ReadAllLines("$out\packages\RELEASES") | Where-Object { $_ -like "* $full *" }), [Text.UTF8Encoding]::new($true))

if (-not $DryRun) {
    # What to download comes first on the page of the release. The app has its own copy of the changes.
    $get = "$repo/releases/download/v$Version"
    $page = "**VibeCast for Windows**: [VibeCastApp-win-Setup.exe]($get/VibeCastApp-win-Setup.exe)`n**VibeCast server**: [for Windows]($get/VibeCastServer-win-Setup.exe), [for a NAS, Docker or Linux](https://channelcat2.github.io/VibeCast/server-install.html)`n`n$([IO.File]::ReadAllText("$out\notes.md"))"
    Invoke-Step 'Send a draft to GitHub, beside the next steps' { $script:draft = New-Draft $token 'channelcat2/VibeCast' "v$Version" "VibeCast $Version" $page }
    # Small ones first. The list comes last, so that it never names what is not there.
    $update = @($feed.Assets | Sort-Object Size | ForEach-Object { @{ name = $_.FileName; file = "$out\packages\$($_.FileName)" } }) + 'RELEASES', 'releases.win.json' | ForEach-Object { if ($_ -is [string]) { @{ name = $_; file = "$send\$_" } } else { $_ } }
    $forUpdates = Start-Upload $draft 'Send the update' $update
    $forInstalls = Start-Upload $draft 'Send the installer' @(@{ name = 'VibeCastApp-win-Setup.exe'; file = "$out\packages\VibeCastApp-win-Setup.exe" })
}
if (-not $DryRun) { $forServers = Start-Upload $draft 'Send the server' @('VibeCast.Server.zip', 'VibeCastServer-win-Setup.exe' | ForEach-Object { @{ name = $_; file = "$out\$_" } }) }

if ($tests) {
    Invoke-Step 'Wait for the tests' { }
    $code = Wait-Beside $tests
    # Building and packing are over by now, so a test that only failed for want of time has the PC for itself. See again.ps1.
    Confirm-Tests $code "$out\tests\first.trx" "$out\tests\second.trx" {
        param($Filter, $File)
        dotnet test tests/VibeCast.Tests -c Release --nologo --no-build --filter $Filter --logger "trx;LogFileName=$(Split-Path $File -Leaf)" --results-directory (Split-Path $File) $how.Split(' ') | Out-Host
        $LASTEXITCODE
    }
    Add-Tested (Get-Location) "tests $state"
}
# The tests look at parts. This starts the app itself, on a desktop that nobody sees, and goes through it. Nothing else is computed meanwhile, as it is about what a person would notice.
if (-not $Again -and (Test-Tested (Get-Location) "journeys $state")) { Write-Host 'Exactly these files passed all journeys already.' -ForegroundColor Green }
else {
    Invoke-Step 'Go through the app' { & .\tools\Journeys\bin\Release\net10.0\Journeys.exe again $(if ($Busy) { 'beside=2' }) }
    Add-Tested (Get-Location) "journeys $state"
}

# As people get it. What is tried is what GitHub holds, and not what lies here.
$tried = $send
if ($DryRun) { foreach ($f in @($feed.Assets.FileName) + 'VibeCastApp-win-Setup.exe') { Copy-Item "$out\packages\$f" $send } }
else {
    foreach ($l in $forUpdates, $forInstalls, $forServers) { Invoke-Step 'Wait for the files to arrive at GitHub' { Complete-Beside $l 'Nothing was published.' } }
    $tried = Join-Path $out 'back'
    $all = @{ 'RELEASES' = "$send\RELEASES"; 'releases.win.json' = "$send\releases.win.json"; 'VibeCastApp-win-Setup.exe' = "$out\packages\VibeCastApp-win-Setup.exe"; 'VibeCast.Server.zip' = "$out\VibeCast.Server.zip"; 'VibeCastServer-win-Setup.exe' = "$out\VibeCastServer-win-Setup.exe" }
    foreach ($f in $feed.Assets) { $all[$f.FileName] = "$out\packages\$($f.FileName)" }
    Invoke-Step 'Fetch it back from GitHub' { Get-Back $draft $all $tried }
}
Invoke-Step 'Install it, start it, and update to it' { Confirm-Release $tried $Version "$out\app" $old "$out\tried" }
# The next version may be one that does not open, whatever is checked here. So this one has to come back by itself then.
Invoke-Step 'Follow it with a broken version, and see it come back' { Confirm-Back "$tried\VibeCastApp-$Version-full.nupkg" $Version "$out\app" "$out\back-again" }
Exit-Turn 'Tests'

if ($DryRun) { Write-Host ("Dry run: VibeCast $Version is in $out\packages after {0:0} s. Nothing was published." -f $clock.Elapsed.TotalSeconds) -ForegroundColor Green; return }

Invoke-Step 'Commit the list of changes' { git commit --quiet -m "Release $Version" -- CHANGES.md }
$commit = git rev-parse HEAD
# Fails if someone pushed in the meantime, before anything is published.
git push --quiet origin "${commit}:refs/heads/main"
if ($LASTEXITCODE -ne 0) {
    git reset --quiet --soft HEAD~1
    throw 'Push to main failed. Nothing was published.'
}
$committed = $true
# From here on every VibeCast finds it, and new installs get it.
Publish-Draft $draft $commit $true
Exit-Turn 'Public'
}
finally {
    Stop-Beside $tests
    Close-Draft $draft
    if (-not $committed) { git reset --quiet -- CHANGES.md; git checkout --quiet -- CHANGES.md }
}
Write-Host ("Published after {0:0} s: $repo/releases/tag/v$Version" -f $clock.Elapsed.TotalSeconds) -ForegroundColor Green
