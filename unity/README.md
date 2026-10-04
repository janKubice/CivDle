# CivDle — Unity projekt

Unity 6 (6000.5.1f1, URP s 2D Rendererem) verze hry. Plán převodu, architektura
a rozhodnutí jsou v [`docs/unity/`](../docs/unity/README.md).

## Jak začít

1. **Otevřít projekt:** `tools\build\open-unity.cmd` — přeloží simulační jádro
   do `Assets/CivDle/Plugins/Core` a otevře projekt ve správné verzi Unity.
   (DLL jádra nejsou v gitu; bez nich by Unity otevřel projekt v Safe Mode.)
2. **Po změně jádra** (`src/CivDle.Core`): `tools\build\sync-unity-plugins.ps1`.
3. **Build:** `tools\build\build-plna-hra.cmd` nebo `build-demo.cmd` (dvojklik),
   případně `tools\build\build.ps1 -Smoke -Zip` (viz `docs/unity/05-build.md`).
4. **Nastavení projektu** je kód (`Scripts/Editor/ProjectSetup.cs`, menu
   *CivDle ▸ Nastavit projekt*). Ručně v Project Settings se nemění.

## Struktura

| Složka | Co tam je |
|---|---|
| `Assets/CivDle/Plugins/Core/` | vygenerované DLL jádra (netstandard2.1) + System.Text.Json |
| `Assets/CivDle/Scripts/App/` | `CivDle.App` — kompoziční kořen, cesty k datům, edice, smoke test |
| `Assets/CivDle/Scripts/Editor/` | `CivDle.Editor` — nastavení projektu, build, kopie dat k exe |
| `Assets/CivDle/Rendering/` | URP: pipeline, 2D renderer, volume profil, globální nastavení |
| `Assets/CivDle/Scenes/` | `Boot` (start), `Menu`, `Game`, `Galaxy` |

Herní obsah (`data/`) a mody (`mods/`) se nekopírují do projektu: editor je čte
přímo z kořene repozitáře, build je přidá vedle `CivDle.exe`.

## Pravidla

Platí `CLAUDE.md` v kořeni a dodatek pro Unity v `docs/unity/04-roadmapa.md`:
simulace je v DLL a Unity ji jen čte; skripty na Unity straně jsou C# 9;
herní čísla nikdy v Inspectoru, vždy v JSON.
