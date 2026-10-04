# 01 — Audit: co dnes existuje

**Stav:** podklad pro migraci do Unity, sepsáno 4. 10. 2026 nad commitem
`21ca85c6b` (větev `claude/map-generator-game-qsv1yp`).

Dokument popisuje hru **tak, jak je**, aby se při převodu nic neztratilo.
Čísla jsou naměřená (`wc`, `grep`, `dotnet test`), ne odhadnutá.

---

## 1. Rozsah v číslech

| Část | Souborů `.cs` | Řádků | Poznámka |
|---|---:|---:|---|
| `src/CivDle.Core` (jádro) | 229 | 55 763 | čisté C#, bez MonoGame |
| `src/CivDle` (hra: render, UI, audio, vstup, Steam, focení) | 227 | 58 796 | MonoGame 3.8.5 + Myra 1.5.11 + Steamworks.NET |
| `tests/CivDle.Core.Tests` | 222 | 40 476 | xUnit, **1 942 prošlo, 8 přeskočeno, 0 selhalo** (21 s) |
| `tests/CivDle.Ui.Tests` | 84 | 10 943 | xUnit, **714 prošlo, 0 selhalo** (7 s) |
| `tools/CivDle.Balance` | 4 | 894 | headless měření balancu (`civdle-balance`) |
| `data/` | 145 souborů | ~45 800 řádků JSON | 49 souborů Domoviny + 6 světů + 5 jazyků |
| `mods/priklad` | 3 | — | ukázkový mod (vypnutý) |

Další obsah repozitáře: návrhové dokumenty (kořen + `docs/`), Steam podklady
(`docs/steam`, `store/`), Python skripty na ikony a kapsle (`tools/*.py`),
publikační skripty (`publish.*`, `trailer.*`).

**Žádné binární herní assety.** Všechny sprity, ikony, planety, terén i zvuky
se generují v kódu při startu. V repu jsou jen ikony aplikace
(`src/CivDle/Icon.*`) a obrázky do obchodu (`store/`).

---

## 2. Vrstvy a závislosti

```
            data/*.json, data/worlds/<id>/, mods/<mod>/
                              │ (ContentLoader, fail-fast)
                              ▼
┌──────────────────────── CivDle.Core (net8.0) ────────────────────────┐
│ Content  WorldGen  World  Sim (Simulation + ~60 systémů)  Galaxy      │
│ Save (binární v17, gzip)  Config (settings/profil)  Platform (rozhraní)│
│ Závislosti: jen BCL + System.Text.Json (inbox v .NET 8)               │
└───────────────────────────────▲──────────────────────────────────────┘
                                │ čte stav, zapisuje JEN příkazy hráče
┌──────────────────────── CivDle (net8.0-windows) ─────────────────────┐
│ Program/CivDleGame (kompoziční kořen)   ScreenManager (zásobník)      │
│ Rendering (~85 vrstev, SpriteBatch)   Sprites (procedurální kresba)   │
│ Screens (Myra UI, ~60 obrazovek)   Audio (syntéza)   Input            │
│ Platform (Steamworks.NET)   Capture (focení, video, trailer, smoke)   │
└──────────────────────────────────────────────────────────────────────┘
```

Pravidla, která kód dodržuje a která musí přežít převod (viz `CLAUDE.md`):

* render **nikdy nezapisuje** do simulace; příkazy hráče jdou přes veřejné
  metody `Simulation`,
* simulace je **deterministická** (seed + tiky, žádná vlákna, žádná náhoda bez
  seedu) — `grep` nenašel jediné `Thread`, `Task.Run` ani `Parallel` v jádru
  ani ve hře,
* obsah je **data-driven**, validovaný při načtení,
* instance odkazují na definice přes `int` index.

---

## 3. Jádro — `CivDle.Core`

| Složka | Řádků | Co dělá |
|---|---:|---|
| `Sim/` | 31 092 | `Simulation` (partial, 10 931 + 361 řádků), ~60 systémů: výroba, populace, auto-stavba, guvernér (cíle, role, plán), silnice, sídla, čtvrti, sítě (proud/voda/teplo/vztlak), přírodní jevy, obrana, orbita, Odkaz, Vzestup, kontrakty, úkoly, výzvy, offline dohánění… |
| `Content/` | 14 733 (+1 065 DTO, +1 404 mody) | `ContentLoader` (7 617 řádků) načte JSON do registrů, validuje odkazy, lokalizace, mody (overlay JSON), rozsah světů (`WorldScope`) |
| `Save/` | 2 870 | binární verzovaný save (v17, gzip), atomický zápis, časosběry, archiv měst |
| `Galaxy/` | 2 296 | stav galaxie, souhrnná simulace neaktivních světů, obchodní trasy, kodek do savu |
| `Config/` | 803 | `GameSettings`, `PlayerProfile`, ukládání (rozbitý soubor = výchozí hodnoty) |
| `World/`, `WorldGen/` | 1 016 | nekonečný procedurální terén jako čistá funkce, Perlin/fBm, SplitMix64 |
| `Platform/` | 394 | `IPlatformServices` + lokální implementace (achievementy, statistiky, žebříčky bez Steamu) |

**Tik:** `Simulation.TicksPerSecond = 10`. Převod času snímků na tiky dělá
`FixedStepLoop` (akumulátor, strop 5 tiků na snímek proti „spirále smrti").

### 3.1 Kompatibilita jádra s Unity

Unity (Mono i IL2CPP) nabízí API **.NET Standard 2.1** a kompilátor **C# 9**.
Jádro je psané v C# 12 pro .NET 8. Prohledání kódu ukázalo, že logika je
překvapivě přenositelná — mimo .NET Standard 2.1 leží jen tohle:

| Použití | Výskytů | Kde | Náhrada |
|---|---:|---|---|
| `IReadOnlySet<T>` (.NET 5+) | 11 | `BuildingLook`, `ProjectRule`, `WorldDef`, `NetworkTypeDef`, `AtmosphereProfile`, `ContentLoader`, `WorldScope` | polyfill rozhraní nebo `ISet`/vlastní read-only obal |
| `.Order()` (.NET 7) | 2 | `ContentLoader` (texty chyb) | `OrderBy(x => x, StringComparer.Ordinal)` |
| `Random.Shared` (.NET 6) | 1 | `WorldGen/SeedUtil.cs` | statická instance `Random` |
| `Enum.GetValues<T>()` (.NET 5) | 1 | `Sim/GovernorGoals.cs` | `Enum.GetValues(typeof(T)).Length` |
| `StringSplitOptions.TrimEntries` (.NET 5) | 1 | `Content/Mods/ModEntry.cs` | `Split` + `Trim` |
| `required` člen (C# 11) | ≤1 | ověřit | polyfill atributů |
| `record`, `record struct`, `init` (C# 9/10) | 399 / 55 / 19 | všude | jde přeložit pro netstandard2.1 s polyfillem `IsExternalInit` |
| `System.Text.Json` (`JsonSerializer`, `JsonNode`, `JsonDocument`) | 11 souborů | loader, mody, nastavení, profil, lokální platforma | NuGet balík pro netstandard2.0 (viz [02](02-architektura.md#32-json)) |

Všechno ostatní (`Span<T>`, `stackalloc`, `Math.Clamp`, `HashCode`,
`Array.Fill`, `GZipStream`, `MemoryMarshal`, rozsahy `[..]`/`^1`) v .NET
Standard 2.1 je.

**Důsledek:** jádro se dá přeložit pro `netstandard2.1` s řádově **desítkou
drobných úprav** a sadou polyfillů — bez zásahu do herní logiky a bez ztráty
testů.

---

## 4. Hra — `CivDle`

### 4.1 Start a smyčka

* `Program.cs` načte obsah **před** vytvořením okna (chyba v datech pak nemá
  okno, které by spadlo podruhé), objeví mody (v demu ne), založí
  `GalaxyContent` a spustí `CivDleGame`.
* Chyba při startu → `crash.log` do `%APPDATA%\CivDle` (záloha vedle exe),
  hláška do konzole a okno `StartupAlert` (kromě automatických režimů).
  `StartupDiagnosis` přidá radu podle druhu pádu (ovladače, blokace, data).
* `CivDleGame` = kompoziční kořen: nastavení, profil, grafika
  (`GraphicsDeviceManager`), `SpriteLibrary`, `GameSounds`, Myra,
  `Localization`, `SaveStore`, platforma (Steam jako obálka nad lokální),
  `ScreenManager`. Režimy příkazové řádky (viz 4.9).
* `GameplayScreen.Update` pustí `FixedStepLoop.Advance(dt × rychlost hry)` a
  odtiká simulaci; render běží 60 FPS.

### 4.2 Obrazovky (`Screens/`, 93 souborů, 26 531 řádků)

`ScreenManager` je zásobník `IScreen` (Update jen vrchní, Draw od nejvyšší
ne-overlay obrazovky) a zároveň nosič sdílených závislostí (DI bez singletonů).

`GameplayScreen` má **5 908 řádků** — HUD, nástroje, overlaye, juice,
focení, obsluha notifikací a celé pořadí kreslení. Při převodu je to největší
jednotlivá položka a přirozený kandidát na rozdělení (viz [03](03-mapa-portu.md)).

Ostatní obrazovky (abecedně): Achievements, Archive, Ascension, BuildingInfo,
Carillon, Chains, ChroniclePage, Chronicle, City, Controls, DailyReward, Debug
(Ctrl+Shift+D), DemoFinale, Doctrines, Election, Ending, Event, Expedition,
Figures, Frontier, Galaxy, GrandWork, HowToPlay, Landing, Leaderboard, Legacy,
Loading, MainMenu (živé město na pozadí + devlog), ModEditor, ModManager,
Museum, NewGamePlus, NewGame, OfflineSummary, OnlineStatus, Orbit, Pause,
Policies, Prayer, Quests, RunSummary, Scenarios, Settings, SettlementPlan,
Settlements, SpriteEditor, Stats, Tech (graf technologií), Templates,
TimelapseList, Timelapse, VideoRender, Warp.

Pomocné části HUD: `ObjectiveTracker`, `RadialMenu`, `HoverTooltip`,
`RichTooltip`, `MomentBanner`, `MightBanner`, `TipLine`, `LineChart`,
`ProgressBar`, `PanelBrush`, `UiFactory`, `UiPalette`, `MapTools` (1 000 řádků
logiky nástrojů: stavba, silnice, bourání, zóny, sázení, terraformace,
šablony, slučování, hromadná stavba).

**Myra v číslech:** `new Label` 438×, `VerticalStackPanel` 140×, `Panel` 75×,
`HorizontalStackPanel` 68×, `ScrollViewer` 30×, `Button` 22×, `ProgressBar`
11×, `TextBox` 7×, `Grid` 1× — UI se staví **v kódu**, žádné XML/MML.
Tooltipy kreslí Myra u kurzoru, `RichTooltip` barví řádky.

### 4.3 Render (`Rendering/`, 88 souborů, 24 097 řádků)

* **Kamera** `Camera2D`: pozice, zoom (min/max), třes, `Transform` matice,
  `ScreenToWorld`/`WorldToScreen`, `VisibleWorldBounds`.
* **Měřítko:** dlaždice = 16 world px (`TerrainRenderer.TileSize`), sprity
  kreslené v 32×32, ikony 24×24, logo 96, planeta 128.
* **Terén:** chunky 32×32 dlaždic se líně pečou do textur (barva biomu,
  dithering hranic, pěna, hloubka vody, stínování sklonu), strop 400 chunků
  v cache, přepečení při změně období nebo terraformaci (`TerrainRevision`).
* **Pořadí kreslení** (z `GameplayScreen.Draw`), zhruba 45 vrstev:
  terén → voda → pergamen (z dálky) → dekorace → mlha v nížinách → zpevněná
  zem → stopa sítí → oblačný oceán → flóra → příliv → láva → zóny → podmoří
  → proud → čtvrti → landmarky → cizí města → *(zblízka:)* stezky, těžitelné
  objekty, nálezy, POI, silnice, provoz, vory, trh, **budovy** (řazené od
  severu k jihu kvůli falešné výšce), kouř/ptáci, chodci, obrana, jevy,
  fauna, letadla, bubliny, karavany, zlaté objekty, průvodce, spektákly,
  festival, ohňostroj, laser *(z dálky místo toho:)* silnice + agregátní mapa
  hustoty → znečištění → inspektor hrdel → cedule čtvrtí → UFO → částice →
  pulz města → stíny mraků → **složení scény** → plátky/sníh → částice
  atmosféry → mraky nad městem → polární záře → paprsky → **noční světla**
  → duchové nástrojů → počasí → mlha války → viněta → HUD (Myra) → minimapa,
  banner, létající texty, jmenovky sídel, tooltip dlaždice, toasty, kruhová
  nabídka, oslava.
* **`SceneComposer`** — svět se kreslí do render targetu a skládá se: denní
  světlo jako **násobení** barvou, **bloom bez shaderu** (zmenšení + dvojí
  umocnění `src×src` + rozmazání), viněta, tilt-shift ve fotorežimu. Žádný
  vlastní shader v celé hře (nulová závislost na MGCB).
* **Míchání barev:** textury se nahrávají s **přímou alfou** (`SetData`
  bez předvynásobení) a kreslí se výchozím `BlendState.AlphaBlend` MonoGame,
  který je **předvynásobený** (`One, InvSrcAlpha`); tinty typu
  `Color.White * 0.35f` jsou předvynásobené. Na tom stojí dnešní vzhled
  průsvitných pixelů (jsou o něco světlejší). Výchozí sprite materiály Unity
  míchají s přímou alfou — poloprůhledné okraje proto budou v Unity nepatrně
  tmavší; patří to do ladění vzhledu (kontrolní body v [04](04-roadmapa.md)).
* **LOD a culling:** `DetailLevel` (prahy podle nastavení kvality),
  `BuildingIndex` (chunky 32×32 v jádru, render se ptá jen na viditelné),
  `DensityMap`/`CityScaleRenderer` pro velké oddálení (pečené textury,
  denní/noční), minimapa.
* **`Effects/`** — „ambientní život" čistě v renderu: chodci s cílem a denním
  rytmem (`AgentSystem`, `DayRhythm`), stáda a plachá zvěř (`FaunaSystem`),
  provoz, letadla, částice (pool), létající čísla, ohňostroj, laser, pulz
  města, trh. Nic z toho se neukládá.
* **Text ve světě** (jmenovky sídel, čtvrti, „+2", oslavy) jde přes
  FontStashSharp (`SpriteFontBase`) z Myry.

### 4.4 Procedurální kresba (`Rendering/Sprites/`, 7 094 řádků)

* `PixelCanvas` — softwarové plátno (`Color[]`), alfa blending, čáry,
  obdélníky, okna (zapamatovaná pro noční světla), `IsFlat` (sníh), srovnání
  na paletu (`GamePalette`).
* `SpriteLibrary` (4 280 řádků) — ikony surovin a UI, budovy, těžitelné
  objekty, agenti, planety; masky (siluety) na vyžádání; sprity z modů
  přebíjejí procedurální.
* `LookPainter` — vzhled budov **z dat** (`BuildingLook`: 31 tvarů, 26 prvků,
  4 barvy) se společným rukopisem.
* `FaunaSprites`, `FieldSprite`, `GamePalette`.

Kresba používá z MonoGame jen typy `Color`, `Rectangle`, `Texture2D` (na konci).
Je to **čistý výpočet pixelů** — přenese se beze změny algoritmu.

### 4.5 Audio (`Audio/`, 999 řádků)

Všechno **syntetizované** (22 050 Hz, `SoundEffect` z PCM bufferů): sek,
žuch, cinknutí, zvony zvonohry (laděné z dat), ambientní hudba (bezešvá
8s smyčka), kulisa podle biomu a počasí (`ambience.json`), prostorový mix
podle vzdálenosti (`SpatialMix`, jeden hlas na druh zdroje). Bez zvukového
zařízení se vrstva tiše vypne.

### 4.6 Vstup (`Input/`)

`InputManager` (snímkový stav, klik vs. tažení, kolečko), `KeyMap`
(přemapovatelné klávesy ukládané do profilu jako **jména** kláves MonoGame),
`GamePadMap` (Steam Deck: pravý stick = kurzor, A = klik, spouště = zoom,
mrtvá zóna 0,22), akce `GameAction` (16 akcí).

### 4.7 Platforma (`Platform/`)

`SteamPlatformServices` jako **obálka** nad lokální implementací (zapisuje do
obou, čte lokálně), App ID **5045220** (`steam_appid.txt` jen v Debug),
achievementy, statistiky, Workshop (seznam + upload), přátelé pro karavany
(jména + avatary). Žebříčky jsou lokální (online záměrně vypnuté). Když Steam
neběží nebo chybí nativní knihovna, hra jede dál.

### 4.8 Edice

Demo = překladová konstanta `DEMO` (`-p:GameEdition=Demo`), `Edition.IsDemo`.
Meze dema jsou v datech (`content.EnableDemoEdition()`); demo nenačítá mody
ani sprity z modů.

### 4.9 Režimy příkazové řádky a nástroje (`Capture/`, 5 049 řádků)

| Přepínač | Co dělá |
|---|---|
| `--capture <složka>` (+ `--druha`) | nafotí sadu snímků do obchodu (1920×1080, anglicky) a skončí |
| `--capsules <složka>` | vyrobí podklady kapslí do Steamu |
| `--trailer <složka>` (+ `--nahled`) | natočí záběry do traileru jako PNG sekvenci, vypíše příkaz pro ffmpeg |
| `--smoke` | projede všechny nástroje herní obrazovky (chytá pády mimo dosah testů) |
| `--perf` | změří dobu snímku při různém přiblížení a alokace |

Ve hře navíc: fotorežim (F11, tilt-shift), sdílecí karta (F12), záznam
kamery → render videa po snímcích (`VideoRender`, PNG sekvence), stránka
kroniky jako obrázek, časosběr, ladicí menu (Ctrl+Shift+D, včetně sekce
Galaxie), cheat režim pro focení, editor modů a spritů, nahrání na Workshop.

---

## 5. Data a mody

* `data/` — 49 souborů Domoviny (budovy 113 kB, technologie 40 kB, …),
  `data/worlds/<id>/` pro 6 světů (Duna, Mráz, Souostroví, Výheň, Nebesa,
  Xeno; každý ~16 souborů včetně `world.json`, `hazards.json`,
  `networks.json`), `data/lang/` — cs, en, de, pl, es, každý **3 576 klíčů**
  (úplnost hlídá loader).
* Obsah: ~140 budov Domoviny + ~33 záznamů budov na svět, 160 technologií
  Domoviny, 32 surovin Domoviny.
* **Mody** (`mods/<mod>/mod.json` + soubory) se slévají přes `data/`
  (pole podle `id`, objekty do hloubky), abecedně; plus složky odebírané
  z Workshopu.
* Data i mody se dnes kopírují **vedle exe** — schválně, aby byla vidět
  a editovatelná.

## 6. Ukládání a profil

Všechno v `%APPDATA%\CivDle\` (Linux `~/.config/CivDle/`):

| Soubor | Formát | Kdo |
|---|---|---|
| `settings.json` | JSON | `SettingsStore` (jazyk, rozlišení, okno, VSync, hlasitost, měřítko UI, omezení pohybu, barevné nápovědy, detail, focení, stíny) |
| `profile.json` | JSON | `ProfileStore` (achievementy, výzvy, kronika, galaktická sbírka, přemapované klávesy) |
| `saves/save.civdle` | binární v17, gzip | `SaveStore` (hlavní slot, atomický zápis) |
| `saves/challenge.civdle` | totéž | rozehraná výzva |
| `saves/platform.json` | JSON | lokální achievementy/statistiky/žebříčky |
| `saves/obrazky/`, `saves/casosbery/`, `saves/archiv/` | PNG / vlastní / save | sdílecí karty, časosběry, archiv měst |
| `crash.log` | text | pád při startu |

Save terén **neukládá** (je to funkce seedu), drží budovy, silnice,
technologie, Vzestup, galaxii atd. Kompatibilitu savů hlídají testy.

## 7. Build a distribuce dnes

* `publish.cmd` / `publish.sh [rid] [full|demo]` →
  `dotnet publish -c Release -r <rid> --self-contained -p:PublishSingleFile=true`
  do `dist/<rid>[-demo]` (Windows build ~171 MB včetně runtime).
* Grafika: Windows = DirectX 11 (`MonoGame.Framework.WindowsDX`), jinde OpenGL.
* Dvojklikové zkratky `publish-plna-hra.bat`, `publish-demo.bat`,
  `trailer-*.bat`; podepisování popsané v `docs/steam/code-signing.md`
  (zatím ruční `signtool`); nahrání do Steamu ručně přes SteamCMD
  (`docs/steam/setup-guide.md`).

## 8. Herní vrstva podle závislostí

Klasifikace všech 227 souborů `src/CivDle` (podrobně v [03](03-mapa-portu.md)):

| Závislost | Souborů |
|---|---:|
| bez MonoGame (čistý C#) | 40 |
| `SpriteBatch` (kreslení) | 118 |
| Myra (UI) | 63 |
| `RenderTarget2D` | 12 |
| `SetData`/`GetData` (pečení textur, čtení snímků) | 21 |
| audio (`SoundEffect`) | 5 |
| Steamworks | 5 |

Volání `Draw`/`DrawString` je v herní vrstvě 433.

## 9. Co z auditu plyne

1. **Jádro (≈ 48 % kódu) se nepřepisuje.** Přeloží se pro .NET Standard 2.1
   a Unity ho dostane jako knihovnu; 1 942 testů běží dál přes `dotnet test`.
2. **Procedurální kresba a zvuk jsou čistá matematika** — nevadí jim engine,
   jen typ barvy a místo, kam se výsledek nahraje.
3. **Render je „immediate mode"** (SpriteBatch, ~45 vrstev, pevné pořadí,
   nic nedrží stav mezi snímky). Idiomatický Unity přepis (rozhodnuto
   4. 10. 2026) z něj udělá scénu: pohledy z poolů synchronizované se
   simulací, Tilemap, částice, `Light2D`, URP post-processing — viz
   [02](02-architektura.md). Logika uvnitř rendererů (ambientní život,
   kresba, denní světlo) se přitom dá přenést beze změny chování.
4. **UI se staví v kódu** — v UI Toolkit se z toho stane UXML + USS +
   controller; tooltipy a pár ovládacích prvků se musí dopsat.
5. **Žádné assety = žádný asset pipeline.** Unity projekt bude téměř celý
   kód + pár scén, materiálů a nastavení.
