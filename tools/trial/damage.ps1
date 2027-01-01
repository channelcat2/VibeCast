# Each way a package can be damaged has to stop it. Only copies are changed.
$ErrorActionPreference='Stop'
. C:\VibeCast\retro-1.98.3\VibeCast\tools\intact.ps1
. C:\VibeCast\retro-1.98.3\VibeCast\tools\starts.ps1
$w='C:\VibeCast\retro-1.98.3\trial\damage'; if(Test-Path $w){throw 'there'}; New-Item -ItemType Directory $w | Out-Null
$good='C:\VibeCast\retro-1.98.3\checked\retro-1.98.3.zip'
function Change($name,[scriptblock]$how){ $z="$w\$name.zip"; Copy-Item $good $z; $a=[IO.Compression.ZipFile]::Open($z,'Update'); try{ & $how $a } finally{$a.Dispose()}; $z }
function Put($a,$n,[byte[]]$b){ $a.GetEntry($n).Delete(); $s=$a.CreateEntry($n).Open(); $s.Write($b,0,$b.Length); $s.Dispose() }
function Bytes($a,$n){ $s=$a.GetEntry($n).Open(); $m=New-Object IO.MemoryStream; $s.CopyTo($m); $s.Dispose(); ,$m.ToArray() }
function Expect($what,[scriptblock]$do){ try{ & $do; "NOT REFUSED: $what" }catch{ "refused, $what`: $($_.Exception.Message -replace '\s+',' ')" } }
Confirm-Intact $good; Confirm-Intact ($good -replace '\.zip$','-update.zip'); 'good ones: accepted'
$z=Change zeros { param($a) Put $a 'VibeCast.Retro.dll' (New-Object byte[] (Bytes $a 'VibeCast.Retro.dll').Length) }; Expect 'library of zeros' { Confirm-Intact $z }
$z=Change empty { param($a) Put $a 'retro_player.exe' (New-Object byte[] 0) }; Expect 'empty program' { Confirm-Intact $z }
$z=Change cut { param($a) $b=Bytes $a 'retro_player.exe'; Put $a 'retro_player.exe' ([byte[]]$b[0..([int]($b.Length/2))]) }; Expect 'program cut off' { Confirm-Intact $z }
$z="$w\flip.zip"; Copy-Item $good $z; $f=[IO.File]::Open($z,'Open','ReadWrite'); $f.Position=[long]($f.Length/2); $f.Write((New-Object byte[] 4096),0,4096); $f.Dispose(); Expect 'hole in the zip file' { Confirm-Intact $z }
# Readable, but the plugin's own library is another one: only the start can find this.
$z=Change lacks { param($a) Put $a 'VibeCast.Retro.dll' (Bytes $a 'SharpCompress.dll') }; Confirm-Intact $z
. C:\VibeCast\retro-1.98.3\VibeCast\tools\upload.ps1
$rel=@{version=[version]'0.1.326'; file=(Get-ChildItem C:\VibeCast\retro-1.98.3\VibeCast\build\last\*.nupkg | Select-Object -First 1).FullName}
$rel.file
Expect 'wrong library, start in the released VibeCast' { Confirm-Plugin $z C:\VibeCast\retro-1.98.3\VibeCast\plugins\registry.json $rel "$w\run" }
Remove-Item $w -Recurse -Force
