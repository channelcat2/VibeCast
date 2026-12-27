# Releases on GitHub for release.ps1 and plugin.ps1. A release begins as a draft, which nobody but the owner of the repository can see. Its files go up
# while the tests still run, and it is only made public when they have passed. When they fail, the draft is deleted. Needs turn.ps1 too.
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'

# From the environment, or the one that git uses. Never printed.
function Get-SignIn {
    if ($env:GITHUB_TOKEN) { return $env:GITHUB_TOKEN }
    # Started with "powershell -File", PowerShell puts a byte order mark in front of what it pipes to a program, and git then does not know the first word.
    $before = [Console]::InputEncoding
    try {
        [Console]::InputEncoding = New-Object Text.UTF8Encoding $false
        $answer = "protocol=https`nhost=github.com`n" | git credential fill
    }
    finally { [Console]::InputEncoding = $before }
    $token = ($answer | Where-Object { $_ -like 'password=*' }) -replace '^password=', ''
    if (-not $token) { throw 'No GitHub sign-in found. Push to a repository once, or set GITHUB_TOKEN.' }
    $token
}
function Invoke-GitHub([string]$Token, [string]$Path, [string]$Method = 'Get', $Body) {
    $asked = @{ Uri = "https://api.github.com/$Path"; Method = $Method; Headers = @{ Authorization = "Bearer $Token"; Accept = 'application/vnd.github+json'; 'User-Agent' = 'VibeCast-tool' } }
    if ($Body) { $asked.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json)); $asked.ContentType = 'application/json; charset=utf-8' }
    Invoke-RestMethod @asked
}
function New-Draft([string]$Token, [string]$Repo, [string]$Tag, [string]$Name, [string]$Body) {
    $r = Invoke-GitHub $Token "repos/$Repo/releases" Post @{ tag_name = $Tag; name = $Name; body = $Body; draft = $true }
    @{ token = $Token; repo = $Repo; id = $r.id; tag = $Tag; public = $false; lanes = @() }
}
# The files of one call go one after the other, and those of several calls at the same time.
function Start-Upload($Draft, [string]$Name, [object[]]$Files) {
    $list = [IO.Path]::GetTempFileName()
    [IO.File]::WriteAllText($list, (ConvertTo-Json @($Files)))
    $before = $env:GITHUB_TOKEN
    try {
        $env:GITHUB_TOKEN = $Draft.token
        $lane = Start-Beside $Name powershell "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\send.ps1`" -Repo $($Draft.repo) -Release $($Draft.id) -List `"$list`""
    }
    finally { $env:GITHUB_TOKEN = $before }
    $lane.list = $list
    $Draft.lanes += $lane
    $lane
}
# Now everybody can see it. $Latest: also what the links to the newest release lead to, so only once all files are there.
function Publish-Draft($Draft, [string]$Commit, [bool]$Latest) {
    [void](Invoke-GitHub $Draft.token "repos/$($Draft.repo)/releases/$($Draft.id)" Patch @{ tag_name = $Draft.tag; target_commitish = $Commit; draft = $false; make_latest = "$Latest".ToLowerInvariant() })
    $Draft.public = $true
}
function Set-Latest($Draft) { [void](Invoke-GitHub $Draft.token "repos/$($Draft.repo)/releases/$($Draft.id)" Patch @{ make_latest = 'true' }) }
# For the end, however it came. A draft that was not made public is of no use to anybody: it holds what this run built.
function Close-Draft($Draft) {
    if (-not $Draft) { return }
    foreach ($l in $Draft.lanes) { Stop-Beside $l; Remove-Item $l.list -ErrorAction SilentlyContinue }
    if ($Draft.public) { return }
    try { [void](Invoke-GitHub $Draft.token "repos/$($Draft.repo)/releases/$($Draft.id)" Delete) }
    catch { Write-Host "An unpublished draft of $($Draft.tag) is left at https://github.com/$($Draft.repo)/releases. Delete it there." -ForegroundColor Yellow }
}
