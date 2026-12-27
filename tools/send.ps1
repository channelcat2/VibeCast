<#
Puts files at a release on GitHub, one after the other, and makes sure that GitHub holds exactly them. For release.ps1 and plugin.ps1, which start it
beside their other work, see upload.ps1. The sign-in comes in GITHUB_TOKEN.

  send.ps1 -Repo channelcat2/VibeCast -Release 123 -List files.json        [{ "name": "...", "file": "..." }, ...]
#>
param([Parameter(Mandatory)][string]$Repo, [Parameter(Mandatory)][long]$Release, [Parameter(Mandatory)][string]$List)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
$head = @{ Authorization = "Bearer $env:GITHUB_TOKEN"; Accept = 'application/vnd.github+json'; 'User-Agent' = 'VibeCast-tool' }
$at = "repos/$Repo/releases"
foreach ($s in ([IO.File]::ReadAllText($List) | ConvertFrom-Json)) {
    $want = "sha256:$((Get-FileHash -LiteralPath $s.file -Algorithm SHA256).Hash)"
    for ($i = 1; ; $i++) {
        try {
            $clock = [Diagnostics.Stopwatch]::StartNew()
            # A try before may have left a part of it.
            if ($i -gt 1) { (Invoke-RestMethod "https://api.github.com/$at/$Release" -Headers $head).assets | Where-Object name -eq $s.name | ForEach-Object { [void](Invoke-RestMethod "https://api.github.com/$at/assets/$($_.id)" -Method Delete -Headers $head) } }
            # curl sends it from the disk, without holding 200 MB in memory. It takes the sign-in from the environment itself, so that no list of programs shows it.
            $said = & "$env:SystemRoot\System32\curl.exe" -sS --max-time 1200 -X POST -T $s.file --variable '%GITHUB_TOKEN' --expand-header 'Authorization: Bearer {{GITHUB_TOKEN}}' -H 'Content-Type: application/octet-stream' -H 'Expect:' "https://uploads.github.com/$at/$Release/assets?name=$([uri]::EscapeDataString($s.name))"
            if ($LASTEXITCODE -ne 0) { throw "curl ended with $LASTEXITCODE" }
            if (-not $said) { throw 'GitHub said nothing' }
            $a = ($said -join "`n") | ConvertFrom-Json
            # GitHub says the checksum of what it holds.
            if ($a.digest -ne $want) { throw "GitHub does not hold the file that was built. $($a.message)" }
            Write-Host ('{0}: {1:0.0} MB in {2:0} s' -f $s.name, ((Get-Item -LiteralPath $s.file).Length / 1MB), $clock.Elapsed.TotalSeconds)
            break
        }
        catch { if ($i -ge 3) { Write-Host "$($s.name) did not arrive: $($_.Exception.Message)"; exit 1 }; Write-Host "$($s.name) did not arrive, once more: $($_.Exception.Message)"; Start-Sleep 5 }
    }
}
exit 0
