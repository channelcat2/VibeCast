<#
Builds libvibecast_plugin.dll, the part of the sound modes that VLC loads. Only needed after a change to vibecast.c or to the
version of VideoLAN.LibVLC.Windows. Needs the C++ tools of Visual Studio 2022.
#>
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$version = ([xml](Get-Content "$here\..\VibeCast.csproj")).SelectSingleNode("//PackageReference[@Include='VideoLAN.LibVLC.Windows']").Version
$vlc = "$env:USERPROFILE\.nuget\packages\videolan.libvlc.windows\$version\build\x64"
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'The C++ tools of Visual Studio were not found.' }
$out = Join-Path ([IO.Path]::GetTempPath()) "vibecast-vlc-$PID"
New-Item -ItemType Directory -Force $out | Out-Null
$cl = "cl /nologo /std:c11 /experimental:c11atomics /O2 /MT /LD /DNDEBUG `"$here\vibecast.c`" /I`"$vlc\include\vlc\plugins`" /I`"$vlc\include`" /Fo`"$out\\`" /Fe`"$out\libvibecast_plugin.dll`" /link `"$vlc\libvlccore.lib`" /Brepro"
[IO.File]::WriteAllText("$out\build.cmd", "@call `"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul`r`n@$cl`r`n")
& "$out\build.cmd"
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
Copy-Item "$out\libvibecast_plugin.dll" $here -Force
Remove-Item $out -Recurse -Force
