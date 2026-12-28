<#
Puts VibeCast's own starter (src/VibeCast.Starter) where the packaging tool has just made one. vpk calls this for the files it would have signed, before
it packs them. Its newer versions can leave theirs out (--noStub). Once that is in a finished version, this script can go and the file be packed as it is.
#>
param([Parameter(Mandatory)][string]$File)
$ErrorActionPreference = 'Stop'
if ((Split-Path $File -Leaf) -eq 'VibeCast_ExecutionStub.exe') { Copy-Item "$PSScriptRoot\..\src\VibeCast.Starter\VibeCast.exe" $File -Force }
