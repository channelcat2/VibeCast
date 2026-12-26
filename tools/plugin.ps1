<#
Tests, builds and publishes a version of a plugin, and puts it in plugins/registry.json. The version is the one in its plugin.json.

  .\tools\plugin.ps1 ..\VibeCast-plugin-filters "One line that says what is new"
  .\tools\plugin.ps1 ..\VibeCast-plugin-filters -DryRun      everything except publishing. The files are in its build folder, with a registry.json
                                                             to try them with: VIBECAST_PLUGINS=<that file>

Large files, such as emulators, are also put on GitHub one by one, once for all versions that have the same ones. An update then only fetches what is new.

The plugin's repository is the origin of its folder, so any worktree will do. Everything in it must be committed. Run it from a checkout of VibeCast
that is on the newest main without commits of its own: registry.json is committed and pushed to main from there, and every VibeCast sees the new version.
#>
param([Parameter(Mandatory)][string]$Plugin, [Parameter(ValueFromRemainingArguments)][string[]]$Changes = @(), [switch]$DryRun)

$ErrorActionPreference = 'Stop'
$here = Split-Path $PSScriptRoot
$dir = (Resolve-Path $Plugin).Path.TrimEnd('\')
$owner = 'channelcat2'
$repo = (git -C $dir remote get-url origin) -replace '\.git$', ''
if ($repo -notmatch "^https://github\.com/$owner/([^/]+)$") { throw "$dir does not come from a repository of $owner." }
$name = $Matches[1]
. "$PSScriptRoot\turn.ps1"
Enter-Turn 'Release'
$m = [IO.File]::ReadAllText("$dir\plugin.json") | ConvertFrom-Json
$version = $m.version
$tag = "v$version"

if ($Changes -match '"') { throw 'No double quotes in the lines that say what is new: they would be torn apart on the way.' }
if (-not $DryRun) {
    # The list goes to main by itself, so nothing else may go along.
    git -C $here fetch --quiet origin main
    if ($LASTEXITCODE -ne 0) { throw 'GitHub cannot be reached.' }
    if (git -C $here status --porcelain -- plugins/registry.json) { throw "registry.json in $here has changes that are not committed." }
    if ((git -C $here rev-parse HEAD) -ne (git -C $here rev-parse origin/main)) { throw "$here is not on the newest main. Bring it there first." }
}
if (git -C $dir status --porcelain) { throw "$name has changes that are not committed." }
dotnet build "$dir\src" -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed. Nothing was published.' }
$tests = $null
try {
if (Test-Path "$dir\tests") {
    # They need the same files, so they are built before anything is packed. This does not change what was built above.
    dotnet build "$dir\tests" -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'The tests do not build. Nothing was published.' }
    # The tests run while it is packed. Nothing leaves this PC before they have passed, see below. Not again when exactly these files passed them already.
    $tests = Start-Beside 'Test' powershell "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\test.ps1`" `"$dir`" -Built"
}
$bin = Get-ChildItem "$dir\src\bin\Release" -Directory | Where-Object { Test-Path "$($_.FullName)\$($m.assembly)" } | Sort-Object { (Get-Item "$($_.FullName)\$($m.assembly)").LastWriteTime } | Select-Object -Last 1
if (-not $bin) { throw "$($m.assembly) was not built." }
if (-not (Test-Path "$($bin.FullName)\plugin.json")) { throw 'plugin.json is not copied beside the built files.' }
# A folder of an older target framework can still be there, with an old build in it.
$built = ([IO.File]::ReadAllText("$($bin.FullName)\plugin.json") | ConvertFrom-Json).version
if ($built -ne $version) { throw "$($bin.Name) holds version $built, not $version. Delete src\bin\Release and try again." }

# One zip with the files at its top, and the licence.
New-Item -ItemType Directory -Force "$dir\build" | Out-Null
$file = "$dir\build\$($m.id)-$version.zip"
if (Test-Path $file) { Remove-Item $file }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$files = [ordered]@{}
Get-ChildItem $bin.FullName -Recurse -File | Where-Object { $_.Name -notmatch '\.(pdb|runtimeconfig\.json)$' } | ForEach-Object { $files[$_.FullName.Substring($bin.FullName.Length + 1).Replace('\', '/')] = $_.FullName }
foreach ($f in 'LICENSE', 'NOTICES.md', 'README.md') { if (Test-Path "$dir\$f") { $files[$f] = "$dir\$f" } }
$sums = @{}
foreach ($f in $files.Keys) { $sums[$f] = (Get-FileHash $files[$f] -Algorithm SHA256).Hash }
# Most of it, such as the emulators, is the same as last time. Then it is taken over as it was packed, from a copy that all worktrees share.
$pack = Join-Path (git -C $dir rev-parse --path-format=absolute --git-common-dir) 'vibecast-pack'
New-Item -ItemType Directory -Force $pack | Out-Null
$had = @{}
if ((Test-Path "$pack\last.zip") -and (Test-Path "$pack\last.json")) {
    ([IO.File]::ReadAllText("$pack\last.json") | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $had[$_.Name] = $_.Value }
    Copy-Item "$pack\last.zip" $file
}
$zip = [IO.Compression.ZipFile]::Open($file, 'Update')
try {
    foreach ($e in @($zip.Entries)) { if ($sums[$e.FullName] -ne $had[$e.FullName] -or -not $sums[$e.FullName]) { $e.Delete() } }
    foreach ($f in $files.Keys) { if (-not $zip.GetEntry($f)) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $files[$f], $f, 'Optimal') } }
}
finally { $zip.Dispose() }
# Whatever way it came together: each file in it is the one that was built, and there are no others.
$zip = [IO.Compression.ZipFile]::OpenRead($file)
try {
    if ($zip.Entries.Count -ne $files.Count) { throw "$file holds $($zip.Entries.Count) files, not $($files.Count)." }
    $sha = [Security.Cryptography.SHA256]::Create()
    foreach ($e in $zip.Entries) {
        $s = $e.Open()
        try { $sum = [BitConverter]::ToString($sha.ComputeHash($s)).Replace('-', '') } finally { $s.Dispose() }
        if ($sum -ne $sums[$e.FullName]) { Remove-Item "$pack\last.*"; throw "$($e.FullName) in $file is not the file that was built. Try again." }
    }
}
finally { $zip.Dispose() }
Copy-Item $file "$pack\last.zip" -Force
[IO.File]::WriteAllText("$pack\last.json", ($sums | ConvertTo-Json))
$hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $file).Length
Write-Host "$file, $size bytes, $hash"

# ---- For updates: the same without its large files, and those one by one ----
$url = "$repo/releases/download/$tag/$($m.id)-$version.zip"
$small = $null
$new = @() # The large files that are not on GitHub yet.
$large = @()
$zip = [IO.Compression.ZipFile]::OpenRead($file)
try { $large = @($zip.Entries | Where-Object { $_.CompressedLength -ge 300KB -and $_.FullName -ne $m.assembly } | ForEach-Object { @{ path = $_.FullName; size = $_.Length } }) }
finally { $zip.Dispose() }
if ($large) {
    $less = "$dir\build\$($m.id)-$version-update.zip"
    Copy-Item $file $less -Force
    $zip = [IO.Compression.ZipFile]::Open($less, 'Update')
    try { foreach ($f in $large) { $zip.GetEntry($f.path).Delete() } } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($less)
    try { if ($zip.Entries.Count + $large.Count -ne $files.Count) { throw "$less does not hold what it should." } } finally { $zip.Dispose() }

    # Where the ones are that an earlier version brought. Only what GitHub still has, in the size it should have.
    $known = @{}
    $list = [IO.File]::ReadAllText("$here\plugins\registry.json") | ConvertFrom-Json
    foreach ($v in ($list.plugins | Where-Object id -eq $m.id).versions) { foreach ($p in $v.small.parts) { if ($p -and -not $known[$p.sha256]) { $known[$p.sha256] = $p } } }
    $assets = @{}
    foreach ($t in @($known.Values | ForEach-Object { ($_.url -split '/')[-2] } | Select-Object -Unique)) {
        (Invoke-RestMethod "https://api.github.com/repos/$owner/$name/releases/tags/$t" -Headers @{ 'User-Agent' = 'VibeCast-plugin-tool' }).assets | ForEach-Object { $assets["$t/$($_.name)"] = $_.size }
    }
    $parts = foreach ($f in $large) {
        $sum = $sums[$f.path].ToLowerInvariant()
        $k = $known[$sum]
        if ($k -and $assets[(($k.url -split '/')[-2, -1] -join '/')] -eq $k.packed) { [ordered]@{ path = $f.path; url = $k.url; sha256 = $sum; size = $f.size; packed = $k.packed }; continue }
        $as = "$(Split-Path $f.path -Leaf).$($sum.Substring(0, 12)).gz"
        $gz = "$pack\$as"
        if (-not (Test-Path $gz)) {
            $in = [IO.File]::OpenRead($files[$f.path]); $out = [IO.File]::Create("$gz.tmp")
            try { $z = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionLevel]::Optimal); try { $in.CopyTo($z) } finally { $z.Dispose() } } finally { $in.Dispose(); $out.Dispose() }
            Move-Item "$gz.tmp" $gz -Force
        }
        $in = [IO.File]::OpenRead($gz)
        try { $z = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress); $is = [BitConverter]::ToString($sha.ComputeHash($z)).Replace('-', '') } finally { $in.Dispose() }
        if ($is -ne $sum) { Remove-Item $gz; throw "$as is not the file that was built. Try again." }
        $new += @{ name = $as; file = $gz }
        [ordered]@{ path = $f.path; url = "$repo/releases/download/$tag/$as"; sha256 = $sum; size = $f.size; packed = (Get-Item $gz).Length }
    }
    $small = [ordered]@{ url = "$repo/releases/download/$tag/$(Split-Path $less -Leaf)"; sha256 = (Get-FileHash $less -Algorithm SHA256).Hash.ToLowerInvariant(); size = (Get-Item $less).Length; parts = @($parts) }
    Write-Host "An update without new large files: $($small.size) bytes. Large files: $($large.Count), new on GitHub: $($new.Count)"
}
$smallFile = "$dir\build\small.json"
[IO.File]::WriteAllText($smallFile, $(if ($small) { $small | ConvertTo-Json -Depth 5 } else { 'null' }))

if ($tests) { Complete-Beside $tests 'Nothing was published.' }
}
finally { Stop-Beside $tests }

if ($DryRun) {
    # The same list as it will be, but with the files on this PC.
    Copy-Item "$here\plugins\registry.json" "$dir\build\registry.json" -Force
    $local = [IO.File]::ReadAllText($smallFile)
    foreach ($n in $new) { $local = $local.Replace("$repo/releases/download/$tag/$($n.name)", $n.file.Replace('\', '/')) }
    if ($small) { $local = $local.Replace($small.url, $less.Replace('\', '/')) }
    [IO.File]::WriteAllText($smallFile, $local)
    python -X utf8 "$PSScriptRoot\register.py" "$dir\build\registry.json" "$dir\plugin.json" $repo $file.Replace('\', '/') $hash $size $smallFile @Changes
    Write-Host 'Dry run: nothing was published.' -ForegroundColor Green
    return
}

# Asked for here and handed on in memory, never printed.
$token = $env:GITHUB_TOKEN
if (-not $token) {
    $answer = "protocol=https`nhost=github.com`n" | git credential fill
    $token = ($answer | Where-Object { $_ -like 'password=*' }) -replace '^password=', ''
    if (-not $token) { throw 'No GitHub sign-in found. Push to a repository once, or set GITHUB_TOKEN.' }
}
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
$head = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json'; 'User-Agent' = 'VibeCast-plugin-tool' }
$api = "https://api.github.com/repos/$owner/$name"

git -C $dir push --quiet origin HEAD:refs/heads/main
if ($LASTEXITCODE -ne 0) { throw "The push to $repo failed. Nothing was published." }
$commit = git -C $dir rev-parse HEAD
$body = @{ tag_name = $tag; target_commitish = $commit; name = "$($m.name) $version"; body = (($Changes | ForEach-Object { "- $_" }) -join "`n"); draft = $true } | ConvertTo-Json
$release = Invoke-RestMethod "$api/releases" -Method Post -Headers $head -Body ([Text.Encoding]::UTF8.GetBytes($body)) -ContentType 'application/json'
# Puts files at the release and makes sure that GitHub holds exactly them. What people get is what was tested here.
function Send-Files($Files) {
    foreach ($s in $Files) {
        $want = (Get-FileHash $s.file -Algorithm SHA256).Hash
        for ($i = 1; ; $i++) {
            try {
                # A try before may have left a part of it.
                (Invoke-RestMethod "$api/releases/$($release.id)" -Headers $head).assets | Where-Object name -eq $s.name | ForEach-Object { [void](Invoke-RestMethod "$api/releases/assets/$($_.id)" -Method Delete -Headers $head) }
                $a = Invoke-RestMethod "https://uploads.github.com/repos/$owner/$name/releases/$($release.id)/assets?name=$($s.name)" -Method Post -Headers $head -InFile $s.file -ContentType 'application/octet-stream'
                # GitHub says the checksum of what it holds.
                if ($a.digest -ne "sha256:$want") { throw "$($s.name) on GitHub is not the file that was built." }
                break
            }
            catch { if ($i -ge 3) { throw }; Write-Host "$($s.name) did not arrive, once more: $($_.Exception.Message)" -ForegroundColor Yellow; Start-Sleep 5 }
        }
    }
}
$whole = @{ name = "$($m.id)-$version.zip"; file = $file }
# A draft until the files are there, so that nobody ever sees a release without them. An update needs the small package and what is new, so those go
# first. The whole package, for new installs, follows when the version is in the list. Until then VibeCast puts a new install together from the parts.
if ($small) { Send-Files ($new + @{ name = (Split-Path $less -Leaf); file = $less }) } else { Send-Files @($whole) }
[void](Invoke-RestMethod "$api/releases/$($release.id)" -Method Patch -Headers $head -Body '{"draft":false}' -ContentType 'application/json')

python -X utf8 "$PSScriptRoot\register.py" "$here\plugins\registry.json" "$dir\plugin.json" $repo $url $hash $size $smallFile @Changes
if ($LASTEXITCODE -ne 0) { throw 'registry.json was not changed.' }
git -C $here commit --quiet -m "$($m.name) $version" -- plugins/registry.json
if ($LASTEXITCODE -ne 0) { throw "$version is on GitHub, but registry.json could not be committed." }
for ($i = 0; ; $i++) {
    git -C $here push --quiet origin HEAD:refs/heads/main
    if ($LASTEXITCODE -eq 0) { break }
    if ($i -ge 3) { Write-Host "$version is on GitHub, but registry.json could not be pushed. Push main of $here." -ForegroundColor Red; $unlisted = $true; break }
    git -C $here fetch --quiet origin main
    git -C $here rebase --quiet origin/main
    if ($LASTEXITCODE -ne 0) { git -C $here rebase --abort; Write-Host "registry.json was changed elsewhere meanwhile. Bring it together in $here and push main." -ForegroundColor Red; $unlisted = $true; break }
}
if ($small) {
    if (-not $unlisted) { Write-Host "Updates to $version are out. The whole package follows." -ForegroundColor Green }
    try { Send-Files @($whole) }
    catch { throw "The whole package is missing at $repo/releases/tag/$tag, and older VibeCasts can't add the plugin. Upload exactly this file there: $file ($($_.Exception.Message))" }
}
if ($unlisted) { throw "$version is not in the list yet, see above." }
Write-Host "$repo/releases/tag/$tag is out, and in the list." -ForegroundColor Green
