<#
Tests, builds and publishes a VibeCast release from this PC. Installed copies then update themselves to it.

  .\tools\release.ps1              the next small version, such as 0.1.2 after 0.1.1
  .\tools\release.ps1 0.2.0        this version
  .\tools\release.ps1 -DryRun      everything except pushing and publishing

Needs the .NET 10 SDK, and a Git sign-in that may write to the repository (or a token in GITHUB_TOKEN).
#>
param([string]$Version, [switch]$DryRun)

$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/channelcat2/VibeCast'
Set-Location (Split-Path $PSScriptRoot)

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
$commit = git rev-parse HEAD

$last = git ls-remote --tags origin | ForEach-Object { if ($_ -match 'refs/tags/v(\d+\.\d+\.\d+)$') { [version]$Matches[1] } } | Sort-Object | Select-Object -Last 1
if ($LASTEXITCODE -ne 0) { throw 'Could not read the released versions.' }
if (-not $last) { $last = [version]'0.0.0' }
if (-not $Version) { $Version = "$($last.Major).$($last.Minor).$($last.Build + 1)" }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "'$Version' is not a version such as 0.2.0." }
if ([version]$Version -le $last) { throw "$Version is not higher than the last release, $last." }
Write-Host "VibeCast $Version, after $last"

# Asked for now, so a missing sign-in shows before the long part. Handed to the upload through the environment, never printed.
$token = $env:GITHUB_TOKEN
if (-not $token -and -not $DryRun) {
    $answer = "protocol=https`nhost=github.com`n" | git credential fill
    $token = ($answer | Where-Object { $_ -like 'password=*' }) -replace '^password=', ''
    if (-not $token) { throw 'No GitHub sign-in found. Push to the repository once, or set GITHUB_TOKEN.' }
}

$out = Join-Path (Get-Location) 'build\release'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }

Invoke-Step 'Test' { dotnet test tests/VibeCast.Tests -c Release }
# Self-contained: brings .NET along, so a PC without it works too.
Invoke-Step 'Build' { dotnet publish src/VibeCast -c Release --self-contained -o "$out\app" "-p:Version=$Version" }
Invoke-Step 'Get the packaging tool' { dotnet tool restore }
if ($last -gt [version]'0.0.0') {
    # With the last release at hand, the new one includes a small update holding only what changed.
    Invoke-Step 'Download the last release' { dotnet vpk download github --repoUrl $repo -o "$out\packages" }
}
Invoke-Step 'Build the installer' {
    # The id names the install folder. It must differ from the settings folder, VibeCast, which removal would delete.
    dotnet vpk pack --packId VibeCastApp --packTitle VibeCast --packVersion $Version --packDir "$out\app" --mainExe VibeCast.exe `
        --icon src/VibeCast/VibeCast.ico --framework webview2 --noPortable -o "$out\packages"
}

if ($DryRun) { Write-Host "Dry run: VibeCast $Version is in $out\packages. Nothing was published." -ForegroundColor Green; return }

# Fails if someone pushed in the meantime, before anything is published.
Invoke-Step 'Push to main' { git push --quiet origin "${commit}:refs/heads/main" }
try {
    $env:VPK_TOKEN = $token
    Invoke-Step 'Publish' {
        dotnet vpk upload github --repoUrl $repo --publish --releaseName "VibeCast $Version" --tag "v$Version" --targetCommitish $commit -o "$out\packages"
    } "Look at $repo/releases for a half-finished release before trying again."
}
finally { Remove-Item Env:VPK_TOKEN -ErrorAction SilentlyContinue }
Write-Host "Published: $repo/releases/tag/v$Version" -ForegroundColor Green
