<#
Runs all tests of a plugin, one plugin after another, and notes which files passed. plugin.ps1 then does not run them again for the same files.

  .\tools\test.ps1 ..\VibeCast-plugin-retro-mybranch
  .\tools\test.ps1 ..\VibeCast-plugin-retro-mybranch -Again      also when these files passed already

What counts is what is committed. With changes that are not, the tests run, but nothing is noted.
#>
param([Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Folders, [switch]$Again)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\turn.ps1"
foreach ($folder in $Folders) {
    $dir = (Resolve-Path $folder).Path.TrimEnd('\')
    $name = Split-Path $dir -Leaf
    if (-not (Test-Path "$dir\tests")) { continue }
    Enter-Turn 'Tests'
    try {
        # The same files, tested by the same .NET.
        $state = "$(git -C $dir rev-parse 'HEAD^{tree}') $(dotnet --version)"
        $clean = -not (git -C $dir status --porcelain)
        $list = Join-Path (git -C $dir rev-parse --path-format=absolute --git-common-dir) 'vibecast-tested.txt'
        if ($clean -and -not $Again -and (Test-Path $list) -and [IO.File]::ReadAllLines($list) -contains $state) {
            Write-Host "$name passed all tests with exactly these files already." -ForegroundColor Green
            continue
        }
        dotnet test "$dir\tests" -c Release --nologo
        if ($LASTEXITCODE -ne 0) { throw "A test of $name failed." }
        # Building can change files, such as compiled shaders. Then what passed is not what is committed.
        if ($clean -and -not (git -C $dir status --porcelain)) { [IO.File]::AppendAllText($list, "$state`n") }
    }
    finally { Exit-Turn 'Tests' }
}
