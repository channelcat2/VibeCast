<#
Tests, builds and publishes a version of a plugin, and puts it in plugins/registry.json. The version is the one in its plugin.json.

  .\tools\plugin.ps1 ..\VibeCast-plugin-filters "One line that says what is new"
  .\tools\plugin.ps1 ..\VibeCast-plugin-filters -Busy        for a PC that other work keeps full: with normal priority, and less at a time. See turn.ps1
  .\tools\plugin.ps1 ..\VibeCast-plugin-filters -DryRun      everything except publishing. The files are in its build folder, with a registry.json
                                                             to try them with: VIBECAST_PLUGINS=<that file>
  .\tools\plugin.ps1 ..\VibeCast-plugin-filters -Only 1a2b...   publishes only when the package is exactly the one with this SHA-256, such as one that
                                                             was tried after a dry run

Every file is checked, see intact.ps1. Then what GitHub holds is fetched back, and started in the VibeCast that people have, see starts.ps1. That VibeCast
also updates the last public version with it by itself, with the small update if there is one. When one of these checks fails, nothing is published, and
there is no way around them.

Large files, such as emulators, are also put on GitHub one by one, once for all versions that have the same ones. An update then only fetches what is new.

The plugin's repository is the origin of its folder, so any worktree will do. Everything in it must be committed. Run it from a checkout of VibeCast
that is on the newest main without commits of its own: registry.json is committed and pushed to main from there, and every VibeCast sees the new version.
#>
[CmdletBinding(PositionalBinding = $false)]
param([Parameter(Mandatory, Position = 0)][string]$Plugin, [Parameter(ValueFromRemainingArguments)][string[]]$Changes = @(), [switch]$DryRun, [switch]$Busy, [string]$Only)

$ErrorActionPreference = 'Stop'
$env:VIBECAST_BUSY = if ($Busy) { '1' } else { $null } # For turn.ps1 and test.ps1.
$here = Split-Path $PSScriptRoot
$dir = (Resolve-Path $Plugin).Path.TrimEnd('\')
$owner = 'channelcat2'
$repo = (git -C $dir remote get-url origin) -replace '\.git$', ''
if ($repo -notmatch "^https://github\.com/$owner/([^/]+)$") { throw "$dir does not come from a repository of $owner." }
$name = $Matches[1]
. "$PSScriptRoot\turn.ps1"
. "$PSScriptRoot\upload.ps1"
. "$PSScriptRoot\intact.ps1"
. "$PSScriptRoot\starts.ps1"
Confirm-Free # The plugin is started in the released VibeCast before it goes out.
Enter-Turn "Release.$name" # VibeCast and other plugins can be on their way at the same time. Tests still take turns, and so does what changes main, see below.
$m = [IO.File]::ReadAllText("$dir\plugin.json") | ConvertFrom-Json
$version = $m.version
$tag = "v$version"

if ($Changes -match '"') { throw 'No double quotes in the lines that say what is new: they would be torn apart on the way.' }
if (-not $DryRun) {
    # The list goes to main by itself, so nothing else may go along. Looked at again before that, as a release of VibeCast may be changing this folder now.
    if (git -C $here status --porcelain -- plugins/registry.json) { throw "registry.json in $here has changes that are not committed." }
    $token = Get-SignIn
}
if (git -C $dir status --porcelain) { throw "$name has changes that are not committed." }
# From nothing but the source. What an earlier build left may be damaged, see intact.ps1.
foreach ($k in 'obj\Release', 'bin\Release') { if (Test-Path "$dir\src\$k") { Remove-Item "$dir\src\$k" -Recurse -Force } }
dotnet build "$dir\src" -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed. Nothing was published.' }
$tests = $null
$draft = $null
try {
if (Test-Path "$dir\tests") {
    # They need the same files, so they are built before anything is packed. This does not change what was built above.
    dotnet build "$dir\tests" -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'The tests do not build. Nothing was published.' }
    # The tests run while it is packed. Nothing leaves this PC before they have passed, see below. Not again when exactly these files passed them already.
    $tests = Start-Beside 'Test' powershell "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\test.ps1`" `"$dir`" -Built$(if ($Busy) { ' -Busy' })"
}
$bin = Get-ChildItem "$dir\src\bin\Release" -Directory | Where-Object { Test-Path "$($_.FullName)\$($m.assembly)" } | Sort-Object { (Get-Item "$($_.FullName)\$($m.assembly)").LastWriteTime } | Select-Object -Last 1
if (-not $bin) { throw "$($m.assembly) was not built." }
if (-not (Test-Path "$($bin.FullName)\plugin.json")) { throw 'plugin.json is not copied beside the built files.' }
# A folder of an older target framework can still be there, with an old build in it.
$built = ([IO.File]::ReadAllText("$($bin.FullName)\plugin.json") | ConvertFrom-Json).version
if ($built -ne $version) { throw "$($bin.Name) holds version $built, not $version. Delete src\bin\Release and try again." }
Confirm-Intact $bin.FullName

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
Confirm-Intact $file
if ($Only -and $hash -ne $Only) { throw "This is not the package $Only. Nothing was published." }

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

    Confirm-Intact $less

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

# The name of each file of the release, and where it is here.
$sent = @{ "$($m.id)-$version.zip" = $file }
if ($small) { $sent[(Split-Path $less -Leaf)] = $less; foreach ($n in $new) { $sent[$n.name] = $n.file } }

# In the VibeCast that people have, from the finished files, on a desktop nobody sees.
function Confirm-Runs([hashtable]$Files) {
    $work = Join-Path ([IO.Path]::GetTempPath()) "vibecast-plugin-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $work | Out-Null
    try { Confirm-Plugin $Files["$($m.id)-$version.zip"] "$here\plugins\registry.json" (Get-GoodRelease "https://github.com/$owner/VibeCast" "$here\build\last" $token) $work $small $Files }
    finally { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Host "$($m.name) $version starts in the released VibeCast."
}

if ($DryRun) {
    if ($tests) { Complete-Beside $tests 'Nothing was published.' }
    # The same list as it will be, but with the files on this PC.
    Copy-Item "$here\plugins\registry.json" "$dir\build\registry.json" -Force
    $local = [IO.File]::ReadAllText($smallFile)
    foreach ($n in $new) { $local = $local.Replace("$repo/releases/download/$tag/$($n.name)", $n.file.Replace('\', '/')) }
    if ($small) { $local = $local.Replace($small.url, $less.Replace('\', '/')) }
    [IO.File]::WriteAllText($smallFile, $local)
    python -X utf8 "$PSScriptRoot\register.py" "$dir\build\registry.json" "$dir\plugin.json" $repo $file.Replace('\', '/') $hash $size $smallFile @Changes
    try { Confirm-Runs $sent } catch { throw "Nothing was published, and as it is it would be refused. When it needs a VibeCast that is not out yet, release that first. $($_.Exception.Message)" }
    Write-Host 'Dry run: nothing was published.' -ForegroundColor Green
    return
}

# The files go up while the tests still run, as a draft that nobody else can see.
$draft = New-Draft $token "$owner/$name" $tag "$($m.name) $version" (($Changes | ForEach-Object { "- $_" }) -join "`n")
$whole = Start-Upload $draft 'Send the whole package' @(@{ name = "$($m.id)-$version.zip"; file = $file })
$first = if ($small) { Start-Upload $draft 'Send the update' (@($new) + @{ name = (Split-Path $less -Leaf); file = $less }) } else { $whole }
if ($tests) { Complete-Beside $tests 'Nothing was published.' }
Complete-Beside $first 'Nothing was published.'
if ($small) { Complete-Beside $whole 'Nothing was published.' }

# One at a time from here. A release of VibeCast that began before is out first, as this version may need it.
Enter-Turn 'Public'
git -C $here fetch --quiet origin main
if ($LASTEXITCODE -ne 0) { throw 'GitHub cannot be reached. Nothing was published.' }
git -C $here merge --quiet --ff-only origin/main
if ($LASTEXITCODE -ne 0 -or (git -C $here rev-parse HEAD) -ne (git -C $here rev-parse origin/main)) { throw "$here is not on the newest main. Bring it there first. Nothing was published." }
if (git -C $here status --porcelain -- plugins/registry.json) { throw "registry.json in $here has changes that are not committed. Nothing was published." }
# As people get it: what GitHub holds, and not what lies here.
$back = Join-Path $dir 'build\back'
if (Test-Path $back) { Remove-Item $back -Recurse -Force }
Get-Back $draft $sent $back
$got = @{}
foreach ($n in $sent.Keys) { $got[$n] = "$back\$n" }
Confirm-Runs $got
git -C $dir push --quiet origin HEAD:refs/heads/main
if ($LASTEXITCODE -ne 0) { throw "The push to $repo failed. Nothing was published." }
Publish-Draft $draft (git -C $dir rev-parse HEAD) $true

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
Exit-Turn 'Public'
if ($unlisted) { throw "$version is not in the list yet, see above." }
Write-Host "$repo/releases/tag/$tag is out, and in the list." -ForegroundColor Green
}
finally { Stop-Beside $tests; Close-Draft $draft }
