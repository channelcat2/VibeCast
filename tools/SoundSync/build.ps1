<# Builds SoundSync into a folder: VLC's own files, VibeCast's part, a receiver that only keeps time, and films. Needs the C++ tools of Visual Studio 2022 and Python with Pillow. #>
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$app = "$here\..\..\src\VibeCast"
$version = ([xml](Get-Content "$app\VibeCast.csproj")).SelectSingleNode("//PackageReference[@Include='VideoLAN.LibVLC.Windows']").Version
$vlc = "$env:USERPROFILE\.nuget\packages\videolan.libvlc.windows\$version\build\x64"
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
New-Item -ItemType Directory -Force "$Out\plugins" | Out-Null
$Out = (Resolve-Path $Out).Path
Copy-Item "$vlc\libvlc.dll", "$vlc\libvlccore.dll" $Out
Copy-Item "$vlc\plugins\*" "$Out\plugins" -Recurse -Force
Remove-Item "$Out\plugins\plugins.dat" -ErrorAction SilentlyContinue
Copy-Item "$app\vlc\libvibecast_plugin.dll" $Out -Force
$c = "cl /nologo /std:c11 /experimental:c11atomics /O2 /MT /DNDEBUG /I`"$vlc\include\vlc\plugins`" /I`"$vlc\include`" /Fo`"$Out\\`""
$lines = "@call `"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul",
    "@$c /LD `"$here\receiver.c`" /Fe`"$Out\plugins\audio_output\libreceiver_plugin.dll`" /link `"$vlc\libvlccore.lib`" || exit 1",
    "@$c `"$here\main.c`" /Fe`"$Out\SoundSync.exe`" /link `"$vlc\libvlc.lib`""
[IO.File]::WriteAllText("$Out\build.cmd", ($lines -join "`r`n") + "`r`n")
& "$Out\build.cmd"
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
python "$here\make_films.py" "$Out\films"
if ($LASTEXITCODE -ne 0) { throw 'The films could not be made.' }
