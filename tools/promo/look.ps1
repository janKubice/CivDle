<#
.SYNOPSIS
    Přeloží hru a nafotí kontrolní sadu vzhledu (--capture --look) do promo\porovnani\<Name>.

.DESCRIPTION
    Na ladění vizuálu: po každé změně se nafotí šest stejných scén (den, noc,
    pobřeží, Duna, Výheň, Xeno) a tools/promo/compare.py je postaví vedle
    snímků před změnou. Scény jsou deterministické (semínko, čas), takže
    rozdíl na obrázku je opravdu ta změna.

.EXAMPLE
    tools\promo\look.ps1 -Name 01-teren
    tools\promo\look.ps1 -Name 01-teren -NoBuild -Promo
#>
param(
    [Parameter(Mandatory)] [string] $Name,
    [switch] $NoBuild,
    [switch] $Promo
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$out = Join-Path $repo "promo\porovnani\$Name"
$exe = Join-Path $repo 'dist\unity\win64\CivDle.exe'
$logs = Join-Path $repo 'dist\unity\logs'

if (-not $NoBuild) {
    & (Join-Path $repo 'tools\build\sync-unity-plugins.ps1') | Out-Null
    & (Join-Path $repo 'tools\build\build.ps1') -SkipTests -SkipSync | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Build selhal (log v $logs)." }
}

New-Item -ItemType Directory -Force $out | Out-Null
Get-ChildItem $out -Filter *.png -ErrorAction SilentlyContinue | Remove-Item -Force
$set = if ($Promo) { '--promo' } else { '--look' }
$process = Start-Process -FilePath $exe -ArgumentList "-batchmode --capture `"$out`" $set -logFile `"$logs\tool-look-$Name.log`"" -Wait -PassThru -NoNewWindow
if ($process.ExitCode -ne 0) { throw "Focení skončilo kódem $($process.ExitCode) (log $logs\tool-look-$Name.log)." }
Write-Host "Nafoceno: $out ($((Get-ChildItem $out -Filter *.png).Count) snímků)"
