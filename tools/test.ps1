<#
Runs all tests of a plugin, one plugin after another, and notes which files passed. plugin.ps1 then does not run them again for the same files.

  .\tools\test.ps1 ..\VibeCast-plugin-retro-mybranch
  .\tools\test.ps1 ..\VibeCast-plugin-retro-mybranch -Again      also when these files passed already
  .\tools\test.ps1 ..\VibeCast-plugin-retro-mybranch -Built      they are built already, as plugin.ps1 does it

What counts is what is committed. With changes that are not, the tests run, but nothing is noted.
A plugin can have a tests\parts.txt. Its tests then run in several processes at once: see the one of Retro games.
#>
param([Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Folders, [switch]$Again, [switch]$Built)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\turn.ps1"

# When no test has ended for five minutes, one hangs. .NET then ends the run and names it.
$Hang = '--blame-hang', '--blame-hang-timeout', '5m', '--blame-hang-dump-type', 'none'

# Every test is in exactly one part: in the first line that names it, or in the last part, which has all that no line names.
function Read-Parts([string]$File) {
    $before = @()
    foreach ($line in [IO.File]::ReadAllLines($File)) {
        $names = @($line -split '\s+' | Where-Object { $_ })
        if (-not $names -or $line.StartsWith('#')) { continue }
        $any = '(' + (($names | ForEach-Object { "FullyQualifiedName~$_" }) -join '|') + ')'
        @{ name = $names -join ' '; filter = (@($any) + $before) -join '&' }
        $before += $names | ForEach-Object { "FullyQualifiedName!~$_" }
    }
    if ($before) { @{ name = 'all others'; filter = $before -join '&'; last = $true } }
}

function Invoke-Parts([string]$Dir, [object[]]$Parts) {
    if (-not $Built) {
        dotnet build "$Dir\tests" -c Release --nologo -v q
        if ($LASTEXITCODE -ne 0) { throw 'The tests do not build.' }
    }
    $out = Join-Path ([IO.Path]::GetTempPath()) "vibecast-tests-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $out | Out-Null
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try {
        $i = 0
        foreach ($p in $Parts) {
            $i++
            $p.log = "$out\$i.txt"; $p.trx = "$out\$i.trx"
            $given = "test `"$Dir\tests`" -c Release --nologo --no-build --filter `"$($p.filter)`" --logger `"trx;LogFileName=$($p.trx)`" $Hang --results-directory `"$out\$i`""
            $p.run = Start-Process dotnet $given -NoNewWindow -PassThru -RedirectStandardOutput $p.log -RedirectStandardError "$out\$i.err.txt"
            [void]$p.run.Handle # Without it there is no exit code later.
            # Whoever uses the PC goes first. Then the parts that watch the clock, and last the one with the most to compute.
            try { $p.run.PriorityClass = if ($p.last) { 'Idle' } else { 'BelowNormal' } } catch { }
        }
        foreach ($p in $Parts) { $p.run.WaitForExit() }
        $ids = @(); $failed = @()
        foreach ($p in $Parts) {
            $results = @()
            if (Test-Path $p.trx) { $results = @(([xml][IO.File]::ReadAllText($p.trx)).TestRun.Results.UnitTestResult | Where-Object { $_ }) }
            $passed = @($results | Where-Object outcome -eq 'Passed').Count
            Write-Host ('{0,4} of {1,4} passed in {2,3:0} s: {3}' -f $passed, $results.Count, ($p.run.ExitTime - $p.run.StartTime).TotalSeconds, $p.name)
            if (-not $results) { Write-Host "Nothing is called $($p.name) any more. Correct tests\parts.txt." -ForegroundColor Yellow }
            if ($p.run.ExitCode -ne 0) { $failed += $p.name; Get-Content $p.log, ($p.log -replace '\.txt$', '.err.txt') -Encoding utf8 | Write-Host }
            $ids += $results | ForEach-Object { $_.testId }
        }
        if (-not $failed -and ($ids | Select-Object -Unique).Count -ne $ids.Count) { throw 'A test was in two parts.' }
        if ($failed) { throw "A test failed in: $($failed -join ', ')." }
        Write-Host "All $($ids.Count) tests passed in $([math]::Round($clock.Elapsed.TotalSeconds)) seconds." -ForegroundColor Green
    }
    finally {
        if ($env:VIBECAST_KEEP_TRX) { Copy-Item "$out\*" $env:VIBECAST_KEEP_TRX }
        # Also when it was stopped by hand: what was started here does not go on alone.
        foreach ($p in $Parts) { if ($p.run -and -not $p.run.HasExited) { taskkill /pid $p.run.Id /t /f | Out-Null } }
        Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
    }
}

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
        if (Test-Path "$dir\tests\parts.txt") { Invoke-Parts $dir @(Read-Parts "$dir\tests\parts.txt") }
        else {
            if ($Built) { dotnet test "$dir\tests" -c Release --nologo --no-build @Hang } else { dotnet test "$dir\tests" -c Release --nologo @Hang }
            if ($LASTEXITCODE -ne 0) { throw "A test of $name failed." }
        }
        # Building can change files, such as compiled shaders. Then what passed is not what is committed.
        if ($clean -and -not (git -C $dir status --porcelain)) { [IO.File]::AppendAllText($list, "$state`n") }
    }
    finally { Exit-Turn 'Tests' }
}
