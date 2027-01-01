param([string]$Registry,[string]$Work,[string]$View='room',[string]$Script,[int]$Seconds=240,[switch]$Again)
# A Debug copy of 0.1.326, on a desktop of its own that nobody sees, with its own data and no sound.
$ErrorActionPreference='Stop'
if (-not $Again -and (Test-Path $Work)) { throw "$Work is there already" }
$data="$Work\data"; if(-not $Again){ New-Item -ItemType Directory "$data\plugin-data\retro","$Work\games" | Out-Null
Copy-Item C:\VibeCast\retro-1.98.3\game\games\Stripes.dol "$Work\games"
[IO.File]::WriteAllText("$data\settings.json",'{"PadsMove":false,"VoiceSearch":false,"Casting":false,"HomeStarts":false,"RemoteWakes":false,"AutoUpdate":false,"AutoSurround":false,"Fullscreen":false}')
[IO.File]::WriteAllText("$data\plugin-data\retro\settings.json",(@{Folder="$Work\games";Covers=$false;Shared=$false;View=$View;PadsMove=$false}|ConvertTo-Json)) }
$env:VIBECAST_DATA=$data; $env:VIBECAST_WINDOW='1280x720'; $env:VIBECAST_PLUGINS=$Registry; $env:VIBECAST_RETRO_QUIET='1'; $env:VIBECAST_RETRO_PADS='1'; $env:VIBECAST_SCRIPT=$Script; $env:SDL_AUDIO_DRIVER='disk'; $env:SDL_AUDIO_DISK_OUTPUT_FILE="$Work\sound-$(Get-Random).raw"
$exe='C:\VibeCast\retro-1.98.3\debug-326\src\VibeCast\bin\Debug\net10.0-windows10.0.19041.0\win-x64\VibeCast.exe'
$p=Start-Process $exe -PassThru -WindowStyle Hidden; $null=$p.Handle
try{$p.PriorityClass='BelowNormal'}catch{}
if(-not $p.WaitForExit($Seconds*1000)){ $p.Kill(); "stopped after $Seconds s" } else {"exit $($p.ExitCode)"}
Get-ChildItem $data -Filter *.txt | % { "--- $($_.Name)"; Get-Content $_.FullName -Encoding utf8 -Tail 60 }
"--- plugins.log"; Get-Content "$data\plugins.log" -Encoding utf8 -Tail 40
