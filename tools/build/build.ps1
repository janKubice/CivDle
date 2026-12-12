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

.PARAMETER Sign
    Podepsat CivDle.exe a vlastní knihovny (signtool z Windows SDK). Certifikát
    jen z proměnných prostředí, nikdy z repozitáře — jedno z:
      CIVDLE_SIGN_THUMBPRINT  otisk certifikátu v úložišti Windows,
      CIVDLE_SIGN_CERT        soubor .pfx (+ CIVDLE_SIGN_PASSWORD),
      CIVDLE_SIGN_DLIB        Azure Trusted Signing (+ CIVDLE_SIGN_METADATA),
      CIVDLE_SIGN_AUTO=1      nejlepší certifikát, který signtool najde sám (/a).
    Časové razítko: CIVDLE_SIGN_TIMESTAMP (výchozí http://timestamp.digicert.com).
    Postup a ceny certifikátů: docs\steam\code-signing.md.

.PARAMETER Upload
    Nahrát build přes SteamCMD; hodnota je větev, na kterou build patří (do
    popisu buildu). Na větev se nasazuje ručně ve Steamworks (setlive je prázdné).
    Jen Release. Přihlašuješ se ty — skript heslo nezná ani neukládá.

.PARAMETER SteamAccount
    Účet pro SteamCMD (jinak $env:CIVDLE_STEAM_ACCOUNT).

.PARAMETER SteamCmd
    Cesta k steamcmd.exe (jinak $env:CIVDLE_STEAMCMD nebo PATH).

.PARAMETER UnityPath
    Cesta k Unity.exe, když autodetekce nestačí (jinak $env:CIVDLE_UNITY nebo Unity Hub).

.EXAMPLE
    tools\build\build.ps1
.EXAMPLE
    tools\build\build.ps1 -Edition demo -Smoke -Zip
.EXAMPLE
    tools\build\build.ps1 -Smoke -Sign -Upload beta -SteamAccount muj_build_ucet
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

    [switch] $Sign,
    [string] $Upload,
    [string] $SteamAccount,
    [string] $SteamCmd,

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

function Find-SignTool {
    if ($env:CIVDLE_SIGNTOOL) {
        return $env:CIVDLE_SIGNTOOL
    }

    $command = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    # Windows SDK: nejnovější verze, 64bitová.
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (Test-Path $kits) {
        $found = Get-ChildItem $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1
        if ($found) {
            return $found.FullName
        }
    }

    return $null
}

function Find-SteamCmd {
    if ($SteamCmd) {
        return $SteamCmd
    }

    if ($env:CIVDLE_STEAMCMD) {
        return $env:CIVDLE_STEAMCMD
    }

    $command = Get-Command steamcmd.exe -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    return $null
}

# --- 0) Volby podpisu a Steamu: chyby nastavení hned, ne po buildu --------------
if ($Upload) {
    if ($Configuration -ne 'Release') {
        Fail 'Do Steamu se nahrává jen Release build (Development má profiler a steam_appid.txt).' $null
    }

    if (-not (Find-SteamCmd)) {
        Fail 'Nenašel jsem steamcmd.exe. Stáhni SteamCMD (https://developer.valvesoftware.com/wiki/SteamCMD) a předej -SteamCmd nebo nastav $env:CIVDLE_STEAMCMD.' $null
    }

    if (-not $SteamAccount) {
        $SteamAccount = $env:CIVDLE_STEAM_ACCOUNT
    }

    if (-not $SteamAccount) {
        Fail 'Chybí účet pro SteamCMD: předej -SteamAccount nebo nastav $env:CIVDLE_STEAM_ACCOUNT. Heslo zadáš do SteamCMD sám.' $null
    }
}

if ($Sign) {
    if (-not (Find-SignTool)) {
        Fail 'Nenašel jsem signtool.exe. Nainstaluj Windows SDK nebo nastav $env:CIVDLE_SIGNTOOL.' $null
    }

    if (-not ($env:CIVDLE_SIGN_THUMBPRINT -or $env:CIVDLE_SIGN_CERT -or $env:CIVDLE_SIGN_DLIB -or $env:CIVDLE_SIGN_AUTO)) {
        Fail 'Chybí certifikát: nastav CIVDLE_SIGN_THUMBPRINT, CIVDLE_SIGN_CERT, CIVDLE_SIGN_DLIB nebo CIVDLE_SIGN_AUTO (viz Get-Help tools\build\build.ps1 -Parameter Sign).' $null
    }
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
    # Verze pro hráče je v souboru VERSION v kořeni repa (menu ji ukazuje); commit jde do build-info.json.
    $versionFile = Join-Path $repo 'VERSION'
    if (Test-Path $versionFile) {
        $Version = (Get-Content $versionFile -Raw).Trim()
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

# Modování z vydané hry vypadlo (12/2026): složka mods nepatří do žádné edice.
if (Test-Path (Join-Path $Out 'mods')) {
    Fail 'Výstup obsahuje složku mods — hra mody nenačítá.' $buildLog
}

if ($Upload -and (Test-Path (Join-Path $Out 'steam_appid.txt'))) {
    Fail 'Výstup obsahuje steam_appid.txt — do Steamu nepatří (každý hráč by si App ID mohl přepsat).' $null
}

# --- 5b) Podpis -----------------------------------------------------------------
# Hned po kontrole: smoke, nástroje i zip pak běží nad tím, co se vydá.
if ($Sign) {
    Step 'Podpis (signtool)'
    $signTool = Find-SignTool
    $timestamp = if ($env:CIVDLE_SIGN_TIMESTAMP) { $env:CIVDLE_SIGN_TIMESTAMP } else { 'http://timestamp.digicert.com' }
    $signArguments = @('sign', '/fd', 'sha256', '/td', 'sha256', '/tr', $timestamp)
    if ($env:CIVDLE_SIGN_THUMBPRINT) {
        $signArguments += @('/sha1', $env:CIVDLE_SIGN_THUMBPRINT)
    }
    elseif ($env:CIVDLE_SIGN_CERT) {
        $signArguments += @('/f', $env:CIVDLE_SIGN_CERT)
        if ($env:CIVDLE_SIGN_PASSWORD) {
            $signArguments += @('/p', $env:CIVDLE_SIGN_PASSWORD)
        }
    }
    elseif ($env:CIVDLE_SIGN_DLIB) {
        $signArguments += @('/dlib', $env:CIVDLE_SIGN_DLIB, '/dmdf', $env:CIVDLE_SIGN_METADATA)
    }
    else {
        $signArguments += '/a'
    }

    # CivDle.exe povinně, vlastní knihovny doporučeně (docs/steam/code-signing.md);
    # knihovny Unity podepisuje Unity.
    $toSign = @($exe) + @(Get-ChildItem (Join-Path $Out 'CivDle_Data\Managed') -Filter 'CivDle*.dll' | ForEach-Object { $_.FullName })
    & $signTool @signArguments @toSign
    if ($LASTEXITCODE -ne 0) {
        Fail "signtool sign skončil kódem $LASTEXITCODE." $null
    }

    & $signTool verify /pa $exe
    if ($LASTEXITCODE -ne 0) {
        Fail 'Podpis CivDle.exe se neověřil (signtool verify /pa).' $null
    }
    Write-Host "Podepsáno: $($toSign.Count) souborů."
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

# Zpráva nástroje: stará pryč předem a když nová nevznikne, je to chyba, ne
# tichý výpis staré. (28. 10. hra existující zprávu přepsat nesměla — „Access
# denied", nejspíš ochrana složek antiviru proti čerstvě sestavenému exe —
# nový soubor vytvořit smí.)
function Show-ToolReport([string] $name, [string] $report) {
    if (-not (Test-Path $report)) {
        Fail "$name nezapsal zprávu $report." (Join-Path $logs "tool-$name-$Edition.log")
    }

    Get-Content $report -Encoding UTF8 | ForEach-Object { Write-Host "  $_" }
}

if ($SmokeRun) {
    $tourReport = Join-Path $logs "smoke-run-$Edition.txt"
    Remove-Item $tourReport -Force -ErrorAction SilentlyContinue
    Invoke-PlayerTool 'smoke' "--smoke `"$tourReport`""
    Show-ToolReport 'smoke' $tourReport
}

if ($Perf) {
    $perfReport = Join-Path $logs "perf-$Edition.txt"
    Remove-Item $perfReport -Force -ErrorAction SilentlyContinue
    Invoke-PlayerTool 'perf' "--perf `"$perfReport`""
    Show-ToolReport 'perf' $perfReport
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

# --- 8) Steam (SteamCMD) ----------------------------------------------------------
# Publikace: spouští ji jen člověk a přihlašuje se sám (heslo, Steam Guard).
if ($Upload) {
    Step "Steam: nahrání buildu (větev $Upload)"
    $steamDir = Join-Path $repo 'dist\unity\steam'
    New-Item -ItemType Directory -Force -Path $steamDir | Out-Null
    $template = Join-Path $PSScriptRoot "steam\app_build_$Edition.vdf"
    $vdfPath = Join-Path $steamDir "app_build_$Edition.vdf"

    # VDF chce v řetězcích zdvojená zpětná lomítka.
    $vdf = Get-Content $template -Raw -Encoding UTF8
    $vdf = $vdf.Replace('{{DESC}}', "CivDle $Version ($Edition) pro vetev $Upload")
    $vdf = $vdf.Replace('{{CONTENTROOT}}', $Out.Replace('\', '\\'))
    $vdf = $vdf.Replace('{{BUILDOUTPUT}}', (Join-Path $steamDir 'output').Replace('\', '\\'))
    [IO.File]::WriteAllText($vdfPath, $vdf, (New-Object Text.UTF8Encoding($false)))
    Write-Host "Skript SteamPipe: $vdfPath"
    Write-Host "SteamCMD se přihlásí jako $SteamAccount — heslo a Steam Guard zadáš sám." -ForegroundColor Yellow

    & (Find-SteamCmd) +login $SteamAccount +run_app_build $vdfPath +quit
    if ($LASTEXITCODE -ne 0) {
        Fail "SteamCMD skončil kódem $LASTEXITCODE." (Join-Path $steamDir 'output')
    }

    Write-Host "Nahráno. Ve Steamworks → SteamPipe → Builds přiřaď build k větvi '$Upload' a publikuj (setlive je záměrně prázdné)." -ForegroundColor Green
}

$total = [int]((Get-Date) - $started).TotalSeconds
Write-Host ''
Write-Host "HOTOVO za $total s: $exe" -ForegroundColor Green
if ($Edition -eq 'demo') {
    Write-Host 'Edice: DEMO (bez modů, define DEMO).'
}
exit 0
