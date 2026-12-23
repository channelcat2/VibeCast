<#
Tests, builds and publishes a version of a plugin, and puts it in plugins/registry.json. The version is the one in its plugin.json.

  .\tools\plugin.ps1 ..\VibeCast-plugin-filters "One line that says what is new"
  .\tools\plugin.ps1 ..\VibeCast-plugin-filters -DryRun      everything except publishing. The file is in its build folder

The plugin's repository is its folder name, on the same GitHub account. Everything in it must be committed. Commit and push registry.json
afterwards: every VibeCast sees the new version once it is on main.
#>
param([Parameter(Mandatory)][string]$Plugin, [Parameter(ValueFromRemainingArguments)][string[]]$Changes = @(), [switch]$DryRun)

$ErrorActionPreference = 'Stop'
$here = Split-Path $PSScriptRoot
$dir = (Resolve-Path $Plugin).Path.TrimEnd('\')
$owner = 'channelcat2'
$name = Split-Path $dir -Leaf
$repo = "https://github.com/$owner/$name"
$m = [IO.File]::ReadAllText("$dir\plugin.json") | ConvertFrom-Json
$version = $m.version
$tag = "v$version"

if (git -C $dir status --porcelain) { throw "$name has changes that are not committed." }
if (Test-Path "$dir\tests") {
    dotnet test "$dir\tests" -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'A test failed. Nothing was published.' }
}
dotnet build "$dir\src" -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed. Nothing was published.' }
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
$zip = [IO.Compression.ZipFile]::Open($file, 'Create')
try {
    $all = Get-ChildItem $bin.FullName -Recurse -File | Where-Object { $_.Name -notmatch '\.(pdb|runtimeconfig\.json)$' }
    foreach ($f in $all) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $f.FullName.Substring($bin.FullName.Length + 1).Replace('\', '/'), 'Optimal') }
    foreach ($f in 'LICENSE', 'README.md') { if (Test-Path "$dir\$f") { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, "$dir\$f", $f, 'Optimal') } }
}
finally { $zip.Dispose() }
$hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $file).Length
Write-Host "$file, $size bytes, $hash"
if ($DryRun) { Write-Host 'Dry run: nothing was published.' -ForegroundColor Green; return }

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
# A draft until the file is there, so that nobody ever sees a release without it.
$up = "https://uploads.github.com/repos/$owner/$name/releases/$($release.id)/assets?name=$($m.id)-$version.zip"
[void](Invoke-RestMethod $up -Method Post -Headers $head -InFile $file -ContentType 'application/zip')
[void](Invoke-RestMethod "$api/releases/$($release.id)" -Method Patch -Headers $head -Body '{"draft":false}' -ContentType 'application/json')

# What people get is what was tested here.
$url = "$repo/releases/download/$tag/$($m.id)-$version.zip"
$check = "$file.check"
Invoke-WebRequest $url -OutFile $check -UseBasicParsing
$same = (Get-FileHash $check -Algorithm SHA256).Hash -eq $hash
Remove-Item $check
if (-not $same) { throw "$url is not the file that was built. It was not put in the list." }

python -X utf8 "$PSScriptRoot\register.py" "$here\plugins\registry.json" "$dir\plugin.json" $repo $url $hash $size @Changes
if ($LASTEXITCODE -ne 0) { throw 'registry.json was not changed.' }
Write-Host "$repo/releases/tag/$tag is out. Now commit plugins/registry.json and push it to main." -ForegroundColor Green
