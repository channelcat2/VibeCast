<#
Builds what plugins are made against, and puts it in the lib folder of each plugin given.

  .\tools\sdk.ps1 ..\VibeCast-plugin-reelhound ..\VibeCast-plugin-filters
#>
param([Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Plugins)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
dotnet build "$repo\src\VibeCast.Sdk" -c Release -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
$from = "$repo\src\VibeCast.Sdk\bin\Release\net10.0-windows10.0.19041.0"
foreach ($p in $Plugins) {
    if (-not (Test-Path "$p\plugin.json")) { throw "$p has no plugin.json." }
    New-Item -ItemType Directory -Force "$p\lib" | Out-Null
    foreach ($f in 'VibeCast.Sdk.dll', 'VibeCast.Sdk.xml', 'VibeCast.Core.dll') { Copy-Item "$from\$f" "$p\lib\$f" -Force }
    Write-Host "Updated $p\lib"
}
