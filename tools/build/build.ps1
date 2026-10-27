<#
.SYNOPSIS
    Sestaví CivDle (Unity) pro Windows x64 — plnou hru nebo demo.

.DESCRIPTION
    Jeden příkaz od zdrojáků k hratelné složce (docs/unity/05-build.md):

      1. kontroly (dotnet, Unity ve verzi projektu, modul Windows, zavřený editor),
      2. přeložení simulačního jádra pro Unity (sync-unity-plugins.ps1),
      3. testy jádra (dotnet test) a Unity EditMode testy,
      4. Unity build v batchmode (CivDle.Editor.BuildScript),
      5. kontrola výstupu (exe, data vedle něj),
      6. volitelně: smoke test hotového exe, nástroje v hotové hře (průjezd hrou,
         měření výkonu, snímky do obchodu, trailer), zip.

    Výstup: dist\unity\win64 (plná hra) nebo dist\unity\win64-demo, logy v dist\unity\logs.
    Při chybě skončí kódem 1 a řekne, který log otevřít.

.PARAMETER Edition
    full (výchozí) nebo demo. Demo má define DEMO a nepřibaluje mody.

.PARAMETER Configuration
    Release (výchozí) nebo Development (profiler, steam_appid.txt).

.PARAMETER Version
    Verze do Player Settings a build-info.json. Výchozí: git describe.

.PARAMETER Out
    Výstupní složka. Výchozí dist\unity\win64[-demo]. Před buildem se smaže.

.PARAMETER SkipTests
    Nespouštět testy.

.PARAMETER PlayModeTests
    Spustit i Unity PlayMode testy (hra v editoru, kontrolní snímky do dist\unity\logs).

.PARAMETER SkipSync
    Nepřekládat jádro (když se od minula neměnilo).

.PARAMETER Clean
    Smazat i unity\Library (čistý import — pomalé, jen když je Library rozbitá).

.PARAMETER Smoke
    Po buildu spustit hotové exe s --smoke-boot a ověřit návratový kód.

.PARAMETER SmokeRun
    Po buildu projet hotovou hru (--smoke: nástroje, odbočky, karta, video, save).

.PARAMETER Perf
    Po buildu změřit výkon hotové hry (--perf) — zpráva do dist\unity\logs.

.PARAMETER Capture
    Po buildu nafotit sadu snímků do obchodu (--capture) do dané složky.

.PARAMETER Trailer
    Po buildu natočit záběry traileru (--trailer) do dané složky jako sekvence PNG.

.PARAMETER Zip
    Zabalit výstup do dist\unity\CivDle-<verze>-win64[-demo].zip.

.PARAMETER UnityPath
    Cesta k Unity.exe, když autodetekce nestačí (jinak $env:CIVDLE_UNITY nebo Unity Hub).

.EXAMPLE
    tools\build\build.ps1
.EXAMPLE
    tools\build\build.ps1 -Edition demo -Smoke -Zip
#>
[CmdletBinding()]
param(
    [ValidateSet('full', 'demo')]
    [string] $Edition = 'full',

    [ValidateSet('Release', 'Development')]
    [string] $Configuration = 'Release',

    [string] $Version,
    [string] $Out,
    [switch] $SkipTests,
    [switch] $PlayModeTests,
    [switch] $SkipSync,
    [switch] $Clean,
    [switch] $Smoke,
    [switch] $Zip,
    [switch] $SmokeRun,
    [switch] $Perf,
    [string] $Capture,
    [string] $Trailer,

    # Rozhraní je navržené celé (05-build.md); tyhle kroky přibudou ve fázi F8.
    [switch] $Sign,
    [string] $Upload,

    [string] $UnityPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$unityProject = Join-Path $repo 'unity'
$logs = Join-Path $repo 'dist\unity\logs'
$started = Get-Date

function Step([string] $text) {
    $elapsed = [int]((Get-Date) - $started).TotalSeconds
    Write-Host ''
    Write-Host "== [$elapsed s] $text" -ForegroundColor Cyan
}

function Fail([string] $text, [string] $log) {
    Write-Host ''
    Write-Host "SESTAVENÍ SELHALO: $text" -ForegroundColor Red
    if ($log) {
        Write-Host "Podrobnosti: $log" -ForegroundColor Red
    }
    exit 1
}

function Find-Unity {
    if ($UnityPath) {
        return $UnityPath
    }

    if ($env:CIVDLE_UNITY) {
        return $env:CIVDLE_UNITY
    }

    $versionFile = Join-Path $unityProject 'ProjectSettings\ProjectVersion.txt'
    $line = Get-Content $versionFile | Where-Object { $_ -match '^m_EditorVersion:' } | Select-Object -First 1
    $unityVersion = ($line -split ':', 2)[1].Trim()
    return "C:\Program Files\Unity\Hub\Editor\$unityVersion\Editor\Unity.exe"
}

function Invoke-Unity([string[]] $arguments, [string] $log) {
    $quoted = $arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
    $process = Start-Process -FilePath $script:unity -ArgumentList ($quoted -join ' ') -Wait -PassThru -NoNewWindow
    return $process.ExitCode
}

# --- 0) Volby, které ještě nejsou ---------------------------------------------
if ($Sign -or $Upload) {
    Fail 'Volby -Sign a -Upload přibudou ve fázi F8 (docs/unity/05-build.md).' $null
}

$suffix = if ($Edition -eq 'demo') { '-demo' } else { '' }
if (-not $Out) {
    $Out = Join-Path $repo "dist\unity\win64$suffix"
}
$Out = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Force -Path $logs | Out-Null

# --- 1) Kontroly ----------------------------------------------------------------
Step "Kontroly ($Edition, $Configuration)"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail 'Chybí příkaz dotnet. Nainstaluj .NET SDK 8 nebo novější (https://dotnet.microsoft.com/download).' $null
}

$script:unity = Find-Unity
if (-not (Test-Path $script:unity)) {
    Fail "Nenašel jsem Unity: $script:unity. Nainstaluj verzi z unity\ProjectSettings\ProjectVersion.txt přes Unity Hub, nebo předej -UnityPath." $null
}

$windowsModule = Join-Path (Split-Path $script:unity) 'Data\PlaybackEngines\windowsstandalonesupport'
if (-not (Test-Path $windowsModule)) {
    Fail 'Unity nemá modul Windows Build Support (Mono). Doinstaluj ho přes Unity Hub (Installs → Add modules).' $null
}

$lockFile = Join-Path $unityProject 'Temp\UnityLockfile'
if (Test-Path $lockFile) {
    try {
        $stream = [IO.File]::Open($lockFile, 'Open', 'ReadWrite', 'None')
        $stream.Close()
    }
    catch {
        Fail 'Projekt je otevřený v Unity editoru. Zavři editor a spusť build znovu.' $null
    }
}

if (-not $Version) {
    $Version = (& git -C $repo describe --tags --always --dirty 2>$null)
    if (-not $Version) {
        $Version = '0.0.0-dev'
    }
}
$commit = (& git -C $repo rev-parse --short HEAD 2>$null)
if (-not $commit) {
    $commit = ''
}
Write-Host "Unity: $script:unity"
Write-Host "Verze: $Version ($commit)"
Write-Host "Výstup: $Out"

# --- 2) Jádro pro Unity ---------------------------------------------------------
if (-not $SkipSync) {
    Step 'Jádro pro Unity'
    & (Join-Path $PSScriptRoot 'sync-unity-plugins.ps1')
}

# --- 3) Testy -------------------------------------------------------------------
if (-not $SkipTests) {
    Step 'Testy jádra (dotnet test)'
    & dotnet test (Join-Path $repo 'tests\CivDle.Core.Tests\CivDle.Core.Tests.csproj') -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        Fail 'Testy jádra neprošly — build se nespouští.' $null
    }

    $editModeTests = Join-Path $unityProject 'Assets\CivDle\Tests\EditMode'
    if (Test-Path $editModeTests) {
        Step 'Unity EditMode testy'
        $results = Join-Path $logs 'editmode.xml'
        $testLog = Join-Path $logs 'editmode.log'
        $code = Invoke-Unity @('-batchmode', '-projectPath', $unityProject, '-runTests', '-testPlatform', 'EditMode',
            '-testResults', $results, '-logFile', $testLog) $testLog
        if ($code -ne 0) {
            Fail "Unity EditMode testy neprošly (kód $code). Výsledky: $results" $testLog
        }
    }

    # PlayMode testy spouštějí hru v editoru (boot → scéna → render) a ukládají
    # kontrolní snímky do dist\unity\logs\playmode-*.png. Trvají déle, proto jen na přání.
    $playModeTestFolder = Join-Path $unityProject 'Assets\CivDle\Tests\PlayMode'
    if ($PlayModeTests -and (Test-Path $playModeTestFolder)) {
        Step 'Unity PlayMode testy'
        $results = Join-Path $logs 'playmode.xml'
        $testLog = Join-Path $logs 'playmode.log'
        $code = Invoke-Unity @('-batchmode', '-projectPath', $unityProject, '-runTests', '-testPlatform', 'PlayMode',
            '-testResults', $results, '-logFile', $testLog) $testLog
        if ($code -ne 0) {
            Fail "Unity PlayMode testy neprošly (kód $code). Výsledky: $results" $testLog
        }
    }
}

# --- 4) Unity build -------------------------------------------------------------
if ($Clean) {
    Step 'Mažu unity\Library (čistý import)'
    Remove-Item (Join-Path $unityProject 'Library') -Recurse -Force -ErrorAction SilentlyContinue
}

if (Test-Path $Out) {
    Remove-Item $Out -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $Out) {
        Write-Host "[POZOR] Nejde smazat $Out — neběží hra z té složky? Nové soubory staré přepíšou." -ForegroundColor Yellow
    }
}

Step 'Unity build'
$buildLog = Join-Path $logs "build-win64-$Edition.log"
$code = Invoke-Unity @('-batchmode', '-nographics', '-quit', '-projectPath', $unityProject, '-buildTarget', 'Win64',
    '-executeMethod', 'CivDle.Editor.BuildScript.BuildFromCommandLine',
    '-civdleEdition', $Edition, '-civdleConfiguration', $Configuration,
    '-civdleVersion', $Version, '-civdleCommit', $commit, '-civdleOut', $Out,
    '-logFile', $buildLog) $buildLog
if ($code -ne 0) {
    Fail "Unity build skončil kódem $code. V logu hledej řádky 'error', 'CivDle build:' a 'BuildFailedException'." $buildLog
}

# --- 5) Kontrola výstupu --------------------------------------------------------
Step 'Kontrola výstupu'
$exe = Join-Path $Out 'CivDle.exe'
foreach ($required in @($exe, (Join-Path $Out 'data\buildings.json'), (Join-Path $Out 'build-info.json'))) {
    if (-not (Test-Path $required)) {
        Fail "Ve výstupu chybí $required." $buildLog
    }
}

if ($Edition -eq 'full' -and -not (Test-Path (Join-Path $Out 'mods'))) {
    Fail 'Plná hra nemá složku mods.' $buildLog
}

if ($Edition -eq 'demo' -and (Test-Path (Join-Path $Out 'mods'))) {
    Fail 'Demo nesmí přibalit mody.' $buildLog
}

# --- 6) Smoke test hotového exe ---------------------------------------------------
if ($Smoke) {
    Step 'Smoke test hotového exe (--smoke-boot)'
    $report = Join-Path $logs "smoke-boot-$Edition.txt"
    $playerLog = Join-Path $logs "smoke-player-$Edition.log"
    # Výstupy minulého běhu pryč: zpráva, otisk determinismu, zkušební save.
    foreach ($old in @($report, (Join-Path $logs 'determinism-mono.txt'), (Join-Path $logs 'spike-unity.civdle'))) {
        Remove-Item $old -Force -ErrorAction SilentlyContinue
    }
    # Standardní výstup playeru (nastavení paměti Unity) do souboru — do konzole patří jen zpráva.
    $process = Start-Process -FilePath $exe -ArgumentList "-batchmode -nographics --smoke-boot --smoke-report `"$report`" -logFile `"$playerLog`"" `
        -Wait -PassThru -NoNewWindow `
        -RedirectStandardOutput (Join-Path $logs "smoke-stdout-$Edition.txt") `
        -RedirectStandardError (Join-Path $logs "smoke-stderr-$Edition.txt")
    if (Test-Path $report) {
        Get-Content $report -Encoding UTF8 | ForEach-Object { Write-Host "  $_" }
    }

    if ($process.ExitCode -ne 0) {
        Fail "Smoke test skončil kódem $($process.ExitCode)." $playerLog
    }
}

# --- 6b) Nástroje v hotové hře -------------------------------------------------
# Běží v dočasném profilu (hra si ho založí sama), hráčovy savy ani profil
# nevidí. Bez -nographics: snímky a trailer potřebují grafiku.
function Invoke-PlayerTool([string] $name, [string] $arguments) {
    Step "Hotová hra: $name"
    $playerLog = Join-Path $logs "tool-$name-$Edition.log"
    $process = Start-Process -FilePath $exe -ArgumentList "-batchmode $arguments -logFile `"$playerLog`"" `
        -Wait -PassThru -NoNewWindow `
        -RedirectStandardOutput (Join-Path $logs "tool-$name-stdout.txt") `
        -RedirectStandardError (Join-Path $logs "tool-$name-stderr.txt")
    if ($process.ExitCode -ne 0) {
        Fail "$name skončil kódem $($process.ExitCode)." $playerLog
    }
}

if ($SmokeRun) {
    $tourReport = Join-Path $logs "smoke-run-$Edition.txt"
    Invoke-PlayerTool 'smoke' "--smoke `"$tourReport`""
    Get-Content $tourReport -Encoding UTF8 | ForEach-Object { Write-Host "  $_" }
}

if ($Perf) {
    $perfReport = Join-Path $logs "perf-$Edition.txt"
    Invoke-PlayerTool 'perf' "--perf `"$perfReport`""
    Get-Content $perfReport -Encoding UTF8 | ForEach-Object { Write-Host "  $_" }
}

if ($Capture) {
    $captureDir = [IO.Path]::GetFullPath($Capture)
    Invoke-PlayerTool 'capture' "--capture `"$captureDir`""
    Write-Host "Snímky do obchodu: $captureDir"
}

if ($Trailer) {
    $trailerDir = [IO.Path]::GetFullPath($Trailer)
    Invoke-PlayerTool 'trailer' "--trailer `"$trailerDir`""
    Write-Host "Trailer: $trailerDir (příkaz pro ffmpeg je v logu tool-trailer-$Edition.log)"
}

# --- 7) Zip ---------------------------------------------------------------------
if ($Zip) {
    Step 'Zip'
    $zipPath = Join-Path $repo "dist\unity\CivDle-$Version-win64$suffix.zip"
    Remove-Item $zipPath -ErrorAction SilentlyContinue
    Compress-Archive -Path (Join-Path $Out '*') -DestinationPath $zipPath
    Write-Host "Zip: $zipPath"
}

$total = [int]((Get-Date) - $started).TotalSeconds
Write-Host ''
Write-Host "HOTOVO za $total s: $exe" -ForegroundColor Green
if ($Edition -eq 'demo') {
    Write-Host 'Edice: DEMO (bez modů, define DEMO).'
}
exit 0
