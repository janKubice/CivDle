# 05 — Build skript

**Stav:** implementováno (F0 kostra, F7 nástroje, F8 podpis a SteamCMD).
Podpis a nahrání do Steamu nejsou ověřené naostro (certifikát, publikace). Cíl: **Windows x64** (rozhodnuto 4. 10. 2026). Nahradí
`publish.cmd`, `publish.sh` a `publish-*.bat`.

## 1. Co má umět

* **Jeden příkaz** vyrobí hratelnou distribuci: Unity player + `data/`
  (+ `mods/` v plné hře) vedle exe, stejně jako dnešní `dist/`.
* Edice **plná** a **demo** (define `DEMO`), každá do vlastní složky.
* Před buildem přeloží jádro pro Unity a pustí testy (dá se přeskočit).
* Selže nahlas a srozumitelně (nenulový návratový kód, cesta k logu, hláška
  s radou), nikdy „tiše něco vyrobí".
* Dvojklik funguje (pauza na konci jen při dvojkliku — stejný trik jako
  dnešní `publish.cmd`).
* Volitelné kroky: smoke test hotového exe, zip, podpis (`signtool`), sada
  snímků do obchodu a nahrání do Steamu (SteamCMD).

## 2. Soubory

| Soubor | Účel |
|---|---|
| `tools/build/build.ps1` | hlavní skript (PowerShell 5.1+) |
| `tools/build/build-plna-hra.cmd` | dvojklik: plná hra |
| `tools/build/build-demo.cmd` | dvojklik: demo |
| `tools/build/sync-unity-plugins.ps1` | přeloží `CivDle.Core` (`netstandard2.1`) do `unity/Assets/CivDle/Plugins` |
| `tools/build/open-unity.cmd` | synchronizuje pluginy a otevře projekt ve správné verzi Unity |
| `tools/build/steam/*.vdf` | šablony SteamPipe (aplikace, depot Windows, demo) |
| `unity/Assets/CivDle/Scripts/Editor/BuildScript.cs` | vstup pro Unity (`-executeMethod`), menu **CivDle ▸ Build** |
| `unity/Assets/CivDle/Scripts/Editor/CopyGameData.cs` | `IPostprocessBuildWithReport`: `data/`, `mods/`, `build-info.json`, úklid |

Hlášky v `.cmd` **bez diakritiky** (cmd.exe neběží v UTF-8 — důvod popsaný
v `publish.cmd`); `build.ps1` si nastaví UTF-8 výstup.

## 3. Rozhraní

```powershell
tools\build\build.ps1 [-Edition full|demo] [-Configuration Release|Development]
                      [-Version 0.9.0] [-Out <složka>] [-SkipTests] [-SkipSync]
                      [-Clean] [-Smoke] [-SmokeRun] [-Perf] [-Zip] [-Sign]
                      [-Capture <složka>] [-Trailer <složka>]
                      [-Upload <větev>] [-UnityPath <cesta k Unity.exe>]
```

| Parametr | Výchozí | Význam |
|---|---|---|
| `-Edition` | `full` | `demo` přidá define `DEMO` a nepřibalí `mods/` |
| `-Configuration` | `Release` | `Development` = development build (profiler, `steam_appid.txt` s App ID edice) |
| `-Version` | `git describe --tags --always` | verze do Player Settings a `build-info.json` |
| `-Out` | `dist/unity/win64[-demo]` | výstup (před buildem se smaže) |
| `-SkipTests` | vypnuto | nespouštět `dotnet test` ani Unity EditMode testy |
| `-SkipSync` | vypnuto | nepřekládat jádro (když se neměnilo) |
| `-Clean` | vypnuto | smazat i `unity/Library` (čistý import, pomalé) |
| `-Smoke` | vypnuto | po buildu spustit exe s `--smoke-boot` a zkontrolovat návratový kód |
| `-Zip` | vypnuto | `dist/unity/CivDle-<verze>-win64[-demo].zip` |
| `-Sign` | vypnuto | podepsat `CivDle.exe` (certifikát z proměnných prostředí) |
| `-SmokeRun` | vypnuto | po buildu projet hotovou hru (`--smoke`: nástroje, odbočky HUD, karta, video, save) |
| `-Perf` | vypnuto | po buildu změřit výkon (`--perf`), zpráva do `dist/unity/logs/perf-<edice>.txt` |
| `-Capture` | — | po buildu spustit `--capture <složka>` (snímky do obchodu) |
| `-Trailer` | — | po buildu natočit záběry traileru (`--trailer <složka>`, sekvence PNG + příkaz pro ffmpeg v logu) |
| `-Upload` | — | nahrát přes SteamCMD do zadané větve (nikdy ne automaticky) |
| `-UnityPath` | autodetekce | cesta k editoru, když autodetekce nestačí |

Skript odmítne neznámou hodnotu parametru s výpisem povolených (stejně jako
dnešní `publish.cmd` u edice).

## 4. Postup

```
1. Kontroly
   • dotnet (SDK 8+), git
   • Unity: -UnityPath → $env:CIVDLE_UNITY → verze z unity/ProjectSettings/ProjectVersion.txt
     → C:\Program Files\Unity\Hub\Editor\<verze>\Editor\Unity.exe
   • modul Windows Build Support (…\Editor\Data\PlaybackEngines\windowsstandalonesupport)
   • projekt není otevřený v editoru (unity/Temp/UnityLockfile) — jinak batchmode spadne;
     skript řekne „zavři Unity" místo kryptické chyby
2. Jádro          sync-unity-plugins.ps1 (dotnet publish src/CivDle.Core -f netstandard2.1 -c Release → Plugins/)
3. Testy          dotnet test tests/CivDle.Core.Tests -c Release
                  Unity.exe -batchmode -projectPath unity -runTests -testPlatform EditMode
                            -testResults dist/unity/logs/editmode.xml -logFile dist/unity/logs/editmode.log
4. Build          Unity.exe -batchmode -nographics -quit -projectPath unity -buildTarget Win64
                            -executeMethod CivDle.Editor.BuildScript.BuildFromCommandLine
                            -civdleEdition <e> -civdleConfiguration <c> -civdleVersion <v>
                            -civdleOut <absolutní cesta>
                            -logFile dist/unity/logs/build-win64-<e>.log
5. BuildScript    • scény Boot, Menu, Game, Galaxy
                  • BuildPlayerOptions: StandaloneWindows64, Development podle konfigurace
                  • extraScriptingDefines = ["DEMO"] u dema
                  • PlayerSettings.bundleVersion = verze
                  • BuildPipeline.BuildPlayer → při neúspěchu vypsat chyby z BuildReport
                    a EditorApplication.Exit(1)
6. Po buildu      (CopyGameData, uvnitř Unity)
                  • <repo>/data → <out>/data
                  • <repo>/mods → <out>/mods          (jen plná hra)
                  • build-info.json: verze, commit, větev, datum UTC, edice, verze Unity
                  • steam_appid.txt jen v Development
                  • smazat *_BurstDebugInformation_DoNotShip, pokud vznikne
7. Ověření        (build.ps1) CivDle.exe existuje, data/buildings.json existuje;
                  s -Smoke: CivDle.exe --smoke-boot -logFile … → návratový kód 0
8. Volitelně      podpis → smoke a nástroje v hotové hře → zip → SteamCMD upload
                  (podpis hned po kontrole: smoke i zip běží nad tím, co se vydá)
```

Každý krok vypíše, co dělá a jak dlouho trval; při chybě skript skončí
kódem 1 a napíše, který log otevřít a co v něm hledat (řádky `error`,
`BuildFailedException`, chybějící modul, otevřený editor).

## 5. Výstup

```
dist/unity/
├─ win64/                    plná hra
│  ├─ CivDle.exe
│  ├─ CivDle_Data/           Unity data (assembly, scény, Plugins)
│  ├─ MonoBleedingEdge/
│  ├─ UnityPlayer.dll, UnityCrashHandler64.exe
│  ├─ data/                  obsah (JSON) — editovatelný jako dnes
│  ├─ mods/                  ukázkový mod + README
│  └─ build-info.json
├─ win64-demo/               bez mods/, s define DEMO
├─ logs/                     build-*.log, editmode.xml, smoke-*.log
└─ CivDle-0.9.0-win64.zip    (s -Zip)
```

Dnešní `dist/win-x64` z MonoGame zůstává vedle, dokud MonoGame verzi
nesmažeme — obě distribuce jdou spustit a porovnat.

## 6. Menu v editoru

**CivDle ▸ Přeložit jádro** · **CivDle ▸ Build ▸ Plná hra** · **Demo** ·
**Otevřít složku buildu**. Volají stejný `BuildScript` jako příkazová řádka —
žádné dvě různé cesty k buildu.

## 7. Podpis a Steam

* **Podpis** (`-Sign`): `signtool sign /fd sha256 /tr <timestamp URL> /td sha256`
  na `CivDle.exe` a vlastní knihovny (`CivDle_Data/Managed/CivDle*.dll`),
  pak `signtool verify /pa`. Certifikát jen z proměnných prostředí, nikdy
  z repozitáře: `CIVDLE_SIGN_THUMBPRINT` (otisk v úložišti Windows),
  `CIVDLE_SIGN_CERT` + `CIVDLE_SIGN_PASSWORD` (`.pfx`), `CIVDLE_SIGN_DLIB`
  + `CIVDLE_SIGN_METADATA` (Azure Trusted Signing) nebo `CIVDLE_SIGN_AUTO=1`
  (`/a`). Razítko `CIVDLE_SIGN_TIMESTAMP` (výchozí DigiCert), signtool
  `CIVDLE_SIGNTOOL` nebo Windows SDK. Chybějící nastavení skript ohlásí
  před buildem. Postup a ceny certifikátů: `docs/steam/code-signing.md`.
  Knihovny Unity jsou podepsané Unity.
* **Steam** (`-Upload <větev>`): vyplní šablony `tools/build/steam/*.vdf`
  a spustí `steamcmd +login <účet> +run_app_build …`. App ID: **plná hra
  5045220**, **demo 5262680** — `-Edition` určí, kam se nahrává (depot
  Windows = App ID + 1 podle zvyklosti Steamworks; skutečná čísla depotů se
  doplní do šablon). Přihlášení do SteamCMD dělá člověk — skript hesla nezná
  ani neukládá. `setlive` je prázdné: na větev nasazuješ ručně ve Steamworks.
  Účet `-SteamAccount` nebo `CIVDLE_STEAM_ACCOUNT`, SteamCMD `-SteamCmd`,
  `CIVDLE_STEAMCMD` nebo PATH. Jen Release a bez `steam_appid.txt`; vyplněný
  skript leží v `dist/unity/steam/`.
* **Volba spuštění ve Steamworks** (*Instalace → Obecné*, obě aplikace):
  spustitelný soubor `CivDle.exe` — depot má obsah buildu přímo v kořeni
  (`DepotPath "."`), vedle exe leží `CivDle_Data` a `UnityPlayer.dll`; OS
  Windows, 64bit. MonoGame verze se nahrávala do podsložky
  (`win-x64-demo\CivDle.exe`) a s Unity buildem pak Steam hlásil „Chybí
  spustitelný soubor“ (opraveno a zveřejněno 3. 11. 2026).

## 8. Předpoklady na stroji

* **Unity 6000.5.1f1** s modulem Windows Build Support (Mono) — nainstalováno.
* **Aktivovaná licence Unity** (Personal přes Hub stačí) — bez ní batchmode
  nepoběží.
* **.NET SDK 8+** — nainstalované je 10.0.100, stačí.
* Volitelně Windows SDK (`signtool`) a SteamCMD.

## 9. CI (volitelně, později)

GitHub Actions: `dotnet test` jádra + kontrolní build `netstandard2.1` jde
hned, bez Unity. Build Unity v CI potřebuje licenci Unity v secrets —
rozhodne se po F8.

## 10. Časy

První build po klonu importuje projekt do `unity/Library` (jednotky minut);
další jsou rychlejší. `-Clean` vrací k pomalému prvnímu buildu — jen když je
`Library` rozbitá.
