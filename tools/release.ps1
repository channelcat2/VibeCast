<#
Tests, builds and publishes a VibeCast release from this PC. Installed copies then update themselves to it.

  .\tools\release.ps1              the next small version, such as 0.1.2 after 0.1.1
  .\tools\release.ps1 0.2.0        this version
  .\tools\release.ps1 -DryRun      everything except pushing and publishing

Write what people will notice under "## Next" in CHANGES.md first. The app shows it, and so does the release page.
Needs the .NET 10 SDK, and a Git sign-in that may write to the repository (or a token in GITHUB_TOKEN).
#>
param([string]$Version, [switch]$DryRun)

$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/channelcat2/VibeCast'
Set-Location (Split-Path $PSScriptRoot)
. "$PSScriptRoot\turn.ps1"
. "$PSScriptRoot\again.ps1"
Enter-Turn 'Release'

function Invoke-Step([string]$Name, [scriptblock]$Do, [string]$Otherwise = 'Nothing was published.') {
    Write-Host "== $Name" -ForegroundColor Cyan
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

# Asked for now, so a missing sign-in shows before the long part. Handed to the upload through the environment, never printed.
$token = $env:GITHUB_TOKEN
if (-not $token -and -not $DryRun) {
    $answer = "protocol=https`nhost=github.com`n" | git credential fill
    $token = ($answer | Where-Object { $_ -like 'password=*' }) -replace '^password=', ''
    if (-not $token) { throw 'No GitHub sign-in found. Push to the repository once, or set GITHUB_TOKEN.' }
}

$out = Join-Path (Get-Location) 'build\release'
# The package of the last release is needed again, for the small update. It is usually still here.
$before = "VibeCastApp-$last-full.nupkg"
$keep = Join-Path (Get-Location) 'build\last'
New-Item -ItemType Directory -Force $keep | Out-Null
Get-ChildItem $keep | Where-Object Name -ne $before | Remove-Item
if (Test-Path "$out\packages\$before") { Move-Item "$out\packages\$before" "$keep\$before" -Force }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

# What was Next is this version from here on. Put back below if anything fails.
$changes = $changes -replace '(?m)^## Next *\n', "## Next`n`n## $Version`n"
[IO.File]::WriteAllText($list, $changes)
$committed = $false
$tests = $null
try {
# A merge that was not finished must never go out. The pages' scripts are only text to the compiler, so it would not notice.
if (git grep -lE '^(<{7}|>{7}) ') { throw 'A file still has the marks of an unfinished merge.' }
Enter-Turn 'Tests'
Invoke-Step 'Build the tests' { dotnet build tests/VibeCast.Tests -c Release --nologo -v q "-p:Version=$Version" }
# The tests run while everything is built and packed. Nothing leaves this PC before they have passed, see below.
Write-Host '== Test, beside the next steps' -ForegroundColor Cyan
$tests = Start-Beside 'Test' dotnet "test tests/VibeCast.Tests -c Release --nologo --no-build --logger `"trx;LogFileName=first.trx`" --results-directory `"$out\tests`""
# Self-contained: brings .NET along, so a PC without it works too.
Invoke-Step 'Build' { dotnet publish src/VibeCast -c Release --self-contained -o "$out\app" "-p:Version=$Version" }
# For a NAS or another PC that is always on. Runs on anything with .NET, and fetches later versions of itself from the releases.
Invoke-Step 'Build the server' { dotnet publish src/VibeCast.Server -c Release -o "$out\server" "-p:Version=$Version" "-p:UseAppHost=false" }
Compress-Archive "$out\server\*" "$out\VibeCast.Server.zip"
# The same as one file with .NET inside, which installs itself on Windows.
Invoke-Step 'Build the installer of the server' { dotnet publish src/VibeCast.Server -c Release -o "$out\server-win" "-p:Version=$Version" "-p:ServerSetup=true" }
Copy-Item "$out\server-win\VibeCast.Server.exe" "$out\VibeCastServer-win-Setup.exe"
Invoke-Step 'Get the packaging tool' { dotnet tool restore }
if ($last -gt [version]'0.0.0') {
    # With the last release at hand, the new one includes a small update holding only what changed.
    $same = $false
    if (Test-Path "$keep\$before") {
        # Only when it is exactly the file that people got.
        try {
            $asked = @{ Uri = "https://api.github.com/repos/channelcat2/VibeCast/releases/tags/v$last"; Headers = if ($token) { @{ Authorization = "Bearer $token" } } else { @{} } }
            $sum = ((Invoke-RestMethod @asked).assets | Where-Object name -eq $before).digest
            $same = $sum -eq "sha256:$((Get-FileHash "$keep\$before" -Algorithm SHA256).Hash)"
        }
        catch { Write-Host "The checksum of the last release could not be read: $($_.Exception.Message)" }
    }
    if ($same) {
        Write-Host '== The last release is still here' -ForegroundColor Cyan
        New-Item -ItemType Directory -Force "$out\packages" | Out-Null
        Copy-Item "$keep\$before" "$out\packages"
    }
    else { Invoke-Step 'Download the last release' { dotnet vpk download github --repoUrl $repo -o "$out\packages" } }
}
# The last ten versions, because someone may have skipped a few.
$notes = [regex]::Matches($changes, '(?ms)^## \d.*?(?=^## |\z)') | Select-Object -First 10 | ForEach-Object { $_.Value.TrimEnd() }
[IO.File]::WriteAllText("$out\notes.md", ($notes -join "`n`n") + "`n")
Invoke-Step 'Build the installer' {
    # The id names the install folder. It must differ from the settings folder, VibeCast, which removal would delete.
    dotnet vpk pack --packId VibeCastApp --packTitle VibeCast --packVersion $Version --packDir "$out\app" --mainExe VibeCast.exe `
        --icon src/VibeCast/VibeCast.ico --framework webview2 --noPortable --releaseNotes "$out\notes.md" -o "$out\packages"
}

Write-Host '== Wait for the tests' -ForegroundColor Cyan
$code = Wait-Beside $tests
# Building and packing are over by now, so a test that only failed for want of time has the PC for itself. See again.ps1.
Confirm-Tests $code "$out\tests\first.trx" "$out\tests\second.trx" {
    param($Filter, $File)
    dotnet test tests/VibeCast.Tests -c Release --nologo --no-build --filter $Filter --logger "trx;LogFileName=$(Split-Path $File -Leaf)" --results-directory (Split-Path $File) | Out-Host
    $LASTEXITCODE
}
# The tests look at parts. This starts the app itself, on a desktop that nobody sees, and goes through it. Alone, as it is about what a person would notice.
Invoke-Step 'Build the app for the journeys' { dotnet build src/VibeCast -c Debug --nologo -v q; if ($LASTEXITCODE -eq 0) { dotnet build tools/Journeys -c Release --nologo -v q } }
Invoke-Step 'Go through the app' { & .\tools\Journeys\bin\Release\net10.0\Journeys.exe again }
Exit-Turn 'Tests'

if ($DryRun) { Write-Host "Dry run: VibeCast $Version is in $out\packages. Nothing was published." -ForegroundColor Green; return }

Invoke-Step 'Commit the list of changes' { git commit --quiet -m "Release $Version" -- CHANGES.md }
$commit = git rev-parse HEAD
# Fails if someone pushed in the meantime, before anything is published.
git push --quiet origin "${commit}:refs/heads/main"
if ($LASTEXITCODE -ne 0) {
    git reset --quiet --soft HEAD~1
    throw 'Push to main failed. Nothing was published.'
}
$committed = $true
}
finally {
    Stop-Beside $tests
    if (-not $committed) { git reset --quiet -- CHANGES.md; git checkout --quiet -- CHANGES.md }
}
try {
    $env:VPK_TOKEN = $token
    Invoke-Step 'Publish' {
        dotnet vpk upload github --repoUrl $repo --publish --releaseName "VibeCast $Version" --tag "v$Version" --targetCommitish $commit -o "$out\packages"
    } "Look at $repo/releases for a half-finished release before trying again."
    $release = Invoke-RestMethod "https://api.github.com/repos/channelcat2/VibeCast/releases/tags/v$Version" -Headers @{ Authorization = "Bearer $token" }
    foreach ($file in 'VibeCast.Server.zip', 'VibeCastServer-win-Setup.exe') {
        Invoke-RestMethod "https://uploads.github.com/repos/channelcat2/VibeCast/releases/$($release.id)/assets?name=$file" -Method Post -Headers @{ Authorization = "Bearer $token" } -ContentType 'application/octet-stream' -InFile "$out\$file" | Out-Null
    }
    # What to download comes first on the page of the release. The app has its own copy of the changes.
    $get = "$repo/releases/download/v$Version"
    $page = "**VibeCast for Windows**: [VibeCastApp-win-Setup.exe]($get/VibeCastApp-win-Setup.exe)`n**VibeCast server**: [for Windows]($get/VibeCastServer-win-Setup.exe), [for a NAS, Docker or Linux](https://channelcat2.github.io/VibeCast/server-install.html)`n`n$($release.body)"
    Invoke-RestMethod "https://api.github.com/repos/channelcat2/VibeCast/releases/$($release.id)" -Method Patch -Headers @{ Authorization = "Bearer $token" } -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes((@{ body = $page } | ConvertTo-Json))) | Out-Null
}
finally { Remove-Item Env:VPK_TOKEN -ErrorAction SilentlyContinue }
Write-Host "Published: $repo/releases/tag/v$Version" -ForegroundColor Green
