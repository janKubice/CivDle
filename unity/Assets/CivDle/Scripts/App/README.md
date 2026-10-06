# CivDle.App

Kompoziční kořen a běh hry (docs/unity/02-architektura.md §6).

| Soubor | Zodpovědnost |
|---|---|
| `GameBootstrap` | scéna Boot: přepínače, cesty, obsah, služby, výběr hry, načtení scény Game |
| `GameServices` | sdílené služby (obsah, galaxie, sprity, savy) — předávají se scénám, žádný singleton |
| `IGameSceneEntry` | vstup scény: převezme služby od Boot |
| `GameLaunch` | co se hraje (simulace + údaje pro save) |
| `GameScene` | scéna Game: tiká simulaci, ovládá kameru, promítá svět; `RenderTo` pro fotky a testy |
| `SimulationRunner` | 10 tiků/s přes `FixedStepLoop` (ne `FixedUpdate`) |
| `ContentPaths` | data/mody: editor z repa, build vedle exe; profil v `%APPDATA%\CivDle` |
| `CommandLine` | `--smoke-boot`, `--load`, `--new-game`, `--shot` |
| `SmokeBoot` | kontrola startu: obsah všech světů, sonda determinismu, savy |
| `Edition` | plná hra / demo (`DEMO`), Steam App ID |
| `InputService` | vstup za snímek z Input Systemu pro logiku (klávesy podle profilu, myš s Y dolů, kolečko 120 na zub) |
| `ProfileService` | profil hráče (achievementy, rekordy, přemapování kláves) |
| `SettingsService` | nastavení hráče (jazyk, okno, detail, stíny) |
| `UiHost` | jeden panel UI Toolkit přes celou hru s vrstvami |
| `DevShot` | kontrolní snímek obrazovky (`--shot`) |
