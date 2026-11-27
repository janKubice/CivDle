<#
.SYNOPSIS
    Natočí filmové záběry traileru (CivDle.exe --cinematic) do promo\raw\trailer.

.DESCRIPTION
    Záběry jsou v src/CivDle.Logic/Capture/CinematicShots.cs. Plná verze má
    1920×1080 a 60 fps (pár tisíc PNG, desítky minut), náhled (-Preview)
    polovinu rozlišení a 30 fps do promo\raw\trailer-nahled. Pak:

        python tools/promo/music.py
        python tools/promo/trailer.py [--nahled]
        python tools/promo/sections.py

.EXAMPLE
    tools\promo\cinematic.ps1 -Preview -Shots 04-svetla,06-duna
    tools\promo\cinematic.ps1 -NoBuild
#>
param(
    [switch] $Preview,
    [string[]] $Shots,
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$exe = Join-Path $repo 'dist\unity\win64\CivDle.exe'
$logs = Join-Path $repo 'dist\unity\logs'
$out = Join-Path $repo ($(if ($Preview) { 'promo\raw\trailer-nahled' } else { 'promo\raw\trailer' }))

if (-not $NoBuild) {
    & (Join-Path $repo 'tools\build\sync-unity-plugins.ps1') | Out-Null
    & (Join-Path $repo 'tools\build\build.ps1') -SkipTests -SkipSync | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Build selhal (log v $logs)." }
}

New-Item -ItemType Directory -Force $out | Out-Null
$arguments = "-batchmode --cinematic `"$out`""
if ($Preview) { $arguments += ' --nahled' }
if ($Shots) {
    $arguments += " --zabery $($Shots -join ',')"
    foreach ($shot in ($Shots -join ',').Split(',')) { Remove-Item -Recurse -Force (Join-Path $out $shot) -ErrorAction SilentlyContinue }
} else {
    Get-ChildItem $out -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
}
$arguments += " -logFile `"$logs\tool-cinematic.log`""
$process = Start-Process -FilePath $exe -ArgumentList $arguments -Wait -PassThru -NoNewWindow
if ($process.ExitCode -ne 0) { throw "Natáčení skončilo kódem $($process.ExitCode) (log $logs\tool-cinematic.log)." }
Write-Host "Natočeno: $out"
