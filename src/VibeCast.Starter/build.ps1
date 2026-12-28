<#
Builds VibeCast.exe, the starter that stands beside the "current" folder of an installed VibeCast. It takes the place of the one that the
packaging tool makes, see tools/starter.ps1. The file is kept in the repository, so that every release has exactly the same one: build it again only after
a change here, and raise its version in starter.rc and starter.manifest. Needs the C++ tools of Visual Studio.
#>
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'The C++ tools of Visual Studio were not found.' }
$out = Join-Path ([IO.Path]::GetTempPath()) "vibecast-starter-$PID"
New-Item -ItemType Directory -Force $out | Out-Null
$both = '/nologo /utf-8 /W4 /WX /O2 /MT /DNDEBUG /DUNICODE /D_UNICODE'
$link = 'user32.lib /SUBSYSTEM:WINDOWS /MANIFEST:NO /RELEASE'
[IO.File]::WriteAllText("$out\build.cmd", (@(
    "@call `"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul 2>nul"
    "@cd /d `"$here`""
    "@rc /nologo /fo `"$out\starter.res`" starter.rc || exit /b 1"
    "@cl $both starter.c /Fo`"$out\starter.obj`" /Fe`"$out\VibeCast.exe`" /link `"$out\starter.res`" $link || exit /b 1"
    "@cl $both probe.c /Fo`"$out\probe.obj`" /Fe`"$out\probe.exe`" /link $link || exit /b 1") -join "`r`n") + "`r`n")
try {
    & "$out\build.cmd"
    if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
    # Tried with a stand-in that shows nothing: the arguments arrive as they were, and the start waits for an update that is putting the folder back.
    foreach ($late in $false, $true) {
        foreach ($given in '', '--updated "a b\\" c""d') {
            $root = "$out\folder $([Guid]::NewGuid())"
            New-Item -ItemType Directory "$root\current" | Out-Null
            Copy-Item "$out\VibeCast.exe" $root
            if (-not $late) { Copy-Item "$out\probe.exe" "$root\current\VibeCast.exe" }
            $start = [Diagnostics.ProcessStartInfo]::new("$root\VibeCast.exe", $given)
            $start.UseShellExecute = $false
            $start.WorkingDirectory = $out
            $p = [Diagnostics.Process]::Start($start)
            if ($late) { Start-Sleep 1; Copy-Item "$out\probe.exe" "$root\current\new.exe"; Rename-Item "$root\current\new.exe" 'VibeCast.exe' }
            if (-not $p.WaitForExit(30000)) { $p.Kill(); throw 'The starter did not end.' }
            for ($i = 0; $i -lt 100 -and -not (Test-Path "$root\seen.txt"); $i++) { Start-Sleep -Milliseconds 100 }
            $seen = [IO.File]::ReadAllText("$root\seen.txt")
            if ($p.ExitCode -ne 0 -or $seen -ne "$root\current|$given") { throw "Started wrongly: $seen" }
        }
    }
    Copy-Item "$out\VibeCast.exe" $here -Force
}
finally { Start-Sleep -Milliseconds 300; Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host "Built $((Get-FileHash "$here\VibeCast.exe" -Algorithm SHA256).Hash)" -ForegroundColor Green
