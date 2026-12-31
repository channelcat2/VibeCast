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
# Now everybody can see it. $Latest: also what the links to the newest release lead to, so only once all files are there and were tried.
function Publish-Draft($Draft, [string]$Commit, [bool]$Latest) {
    [void](Invoke-GitHub $Draft.token "repos/$($Draft.repo)/releases/$($Draft.id)" Patch @{ tag_name = $Draft.tag; target_commitish = $Commit; draft = $false; make_latest = "$Latest".ToLowerInvariant() })
    $Draft.public = $true
}
# Downloads what the draft holds, and compares it with what was sent. $Files: the name of each and where it is here. There must be no others.
function Get-Back($Draft, [hashtable]$Files, [string]$To) {
    New-Item -ItemType Directory -Force $To | Out-Null
    $assets = @((Invoke-GitHub $Draft.token "repos/$($Draft.repo)/releases/$($Draft.id)").assets)
    if (Compare-Object @($assets.name) @($Files.Keys)) { throw "GitHub holds $($assets.name -join ', ') instead of $($Files.Keys -join ', ')." }
    $before = $env:GITHUB_TOKEN
    try {
        $env:GITHUB_TOKEN = $Draft.token
        foreach ($a in $assets) {
            $want = (Get-FileHash -LiteralPath $Files[$a.name] -Algorithm SHA256).Hash
            & "$env:SystemRoot\System32\curl.exe" -sSfL --retry 3 --max-time 1200 -o "$To\$($a.name)" --variable '%GITHUB_TOKEN' --expand-header 'Authorization: Bearer {{GITHUB_TOKEN}}' -H 'Accept: application/octet-stream' $a.url
            if ($LASTEXITCODE -ne 0) { throw "$($a.name) could not be fetched back." }
            if ($a.digest -ne "sha256:$want" -or (Get-FileHash -LiteralPath "$To\$($a.name)" -Algorithm SHA256).Hash -ne $want) { throw "GitHub does not hold the $($a.name) that was built." }
        }
    }
    finally { $env:GITHUB_TOKEN = $before }
}
# The newest version of VibeCast that is public, was not withdrawn (a pre-release) and has no damaged files: its number, and its package in $Keep.
function Get-GoodRelease([string]$Repo, [string]$Keep, [string]$Token, [string]$Packages = '') {
    New-Item -ItemType Directory -Force $Keep | Out-Null
    $asked = @{ Uri = ($Repo -replace '^https://github\.com/', 'https://api.github.com/repos/') + '/releases?per_page=30'; Headers = if ($Token) { @{ Authorization = "Bearer $Token" } } else { @{} } }
    $all = Invoke-RestMethod @asked
    foreach ($r in ($all | Where-Object { -not $_.draft -and -not $_.prerelease -and $_.tag_name -match '^v\d+\.\d+\.\d+$' } | Sort-Object { [version]$_.tag_name.Substring(1) } -Descending | Select-Object -First 5)) {
        $version = [version]$r.tag_name.Substring(1)
        $name = "VibeCastApp-$version-full.nupkg"
        $a = $r.assets | Where-Object name -eq $name
        if (-not $a) { continue }
        $file = Join-Path $Keep $name
        $here = @($file; if ($Packages) { Join-Path $Packages $name }) | Where-Object { (Test-Path $_) -and "sha256:$((Get-FileHash $_ -Algorithm SHA256).Hash)" -eq $a.digest } | Select-Object -First 1
        if (-not $here) {
            & "$env:SystemRoot\System32\curl.exe" -sSfL --retry 3 --max-time 1200 -o $file $a.browser_download_url
            if ($LASTEXITCODE -ne 0 -or "sha256:$((Get-FileHash $file -Algorithm SHA256).Hash)" -ne $a.digest) { throw "$name could not be fetched." }
        }
        elseif ($here -ne $file) { Copy-Item $here $file -Force }
        try { Confirm-Intact $file } catch { Write-Host "$version is damaged: $($_.Exception.Message)" -ForegroundColor Yellow; continue }
        Get-ChildItem $Keep -Filter '*.nupkg' | Where-Object Name -ne $name | Remove-Item
        return @{ version = $version; file = $file }
    }
    throw 'No good version was found among the releases.'
}
# For the end, however it came. A draft that was not made public is of no use to anybody: it holds what this run built.
function Close-Draft($Draft) {
    if (-not $Draft) { return }
    foreach ($l in $Draft.lanes) { Stop-Beside $l; Remove-Item $l.list -ErrorAction SilentlyContinue }
    if ($Draft.public) { return }
    try { [void](Invoke-GitHub $Draft.token "repos/$($Draft.repo)/releases/$($Draft.id)" Delete) }
    catch { Write-Host "An unpublished draft of $($Draft.tag) is left at https://github.com/$($Draft.repo)/releases. Delete it there." -ForegroundColor Yellow }
}
