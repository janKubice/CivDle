# 04 — Roadmapa převodu do Unity

**Stav:** schváleno 4. 10. 2026. Idiomatický přepis prezentace, jádro
jako DLL, Unity 6000.5.1f1, UI Toolkit, Windows x64. Jednotka odhadu je
**člověkoden soustředěné práce** (jako v `plan-vylepseni.md`).

## Zásady

* **Svislé řezy.** Každá fáze končí něčím, co jde spustit a ověřit.
* **Jádro se nemění.** Chyby nalezené v jádru se opraví zvlášť, s testem,
  vlastním commitem.
* **Parita před novinkami.** Do konce F8 žádné nové funkce ani změny dat.
  Výjimka je vzhled: ten se v Unity ladí znovu (Light2D, Bloom, Shader
  Graph), sprity dostanou lepší pixel art (F4b) a o směru rozhoduješ ty
  na kontrolních bodech.
* **MonoGame verze zůstává** jako reference chování a pořád vydatelná hra;
  smazání navrhnu až po M4 a jen s tvým souhlasem.
* **Hotovo = zelený build a testy** (`dotnet test` + Unity EditMode/PlayMode)
  a splněné kritérium fáze. Hotovost hlásím s výpisem testů.
* **Malé tematické commity** v lokální větvi `unity-port` (rozhodnuto
  4. 10. 2026). Nic se nepushuje — to dělá člověk.

## Přehled

| Fáze | Obsah | Odhad | Milník |
|---|---|---:|---|
| F0 | Základy a spiky: Unity projekt, jádro pro netstandard2.1, JSON v Unity, determinismus, savy, kostra build skriptu | 3–4 | — |
| F1 | Kresba a kostra světa: `CivDle.Logic`, `CivDle.Art` (malíři, atlas), kamera, scény, terén, načtení savu | 6–8 | — |
| F2 | Svět: silnice (Tilemap), budovy, dekorace, objekty, popisky, agregátní pohled, překryvy, výběr myší | 12–16 | **M1: Unity ukazuje moje město** |
| F3 | Hratelnost: vstup, nástroje, kostra UI Toolkit, HUD, menu, ukládání | 8–10 | **M2: začátek hry je hratelný v Unity** |
| F4 | Atmosféra a život: světlo, Bloom, počasí, období, částice, ambientní život, jevy světů | 14–20 | — |
| F4b | Lepší pixel art: stylová příručka, společné nástroje malířů, nové sprity po kategoriích | 8–12 | — |
| F5 | Všechny obrazovky (~50) + scéna Galaxy | 14–18 | **M3: všechno je dostupné** |
| F6 | Audio, Steam, gamepad | 4–6 | — |
| F7 | Nástroje: focení, kapsle, trailer, video, smoke, perf | 5–7 | — |
| F8 | Release: build skript finálně, výkon, ladění vzhledu, dokumentace | 6–9 | **M4: vydatelné z Unity** |
| | **Celkem** | **80–110** | |

F4b, F6 a F7 na sobě ani na F5 nezávisí — jdou prohodit nebo prokládat
(F4b žije celá v `CivDle.Art`).

---

## F0 — Základy a spiky (3–4 dny)

**Cíl:** ověřit předpoklady, na kterých plán stojí, dřív než vznikne první
pohled.

1. Unity projekt `unity/`: 6000.5.1f1, URP + 2D Renderer, Linear, HDR, Mono,
   .NET Standard 2.1, Run In Background, Custom Axis řazení, Force Text,
   `.gitignore`, balíčky ([02 §5.2](02-architektura.md#52-balíčky)),
   asmdefy, prázdné scény `Boot`, `Menu`, `Game`, `Galaxy`.
2. `CivDle.Core` → `netstandard2.1;net8.0`, polyfilly, 5 úprav API.
3. `tools/build/sync-unity-plugins.ps1`, `open-unity.cmd`.
4. **Spike JSON:** v editoru i v hotovém playeru načíst obsah Domoviny,
   všech 6 světů, jazyky a ukázkový mod. Zjistit, které závislosti STJ
   vynechat. Když to do půl dne nejde, **rovnou** přejít na Newtonsoft
   (+2–3 dny; rozhodnuto, jen napíšu proč).
5. **Spike determinismu:** 6 000 tiků na pevném seedu v Unity (Mono)
   a v `dotnet test` (CoreCLR) → porovnat otisk stavu. Případný rozdíl
   v posledních bitech se **přijímá** (rozhodnuto) — jen se zapíše, jak velký
   je, aby bylo jasné, co testy jádra ve hře ověřují a co ne.
6. **Spike savu:** načíst tvůj `%APPDATA%\CivDle\saves\save.civdle` v Unity,
   uložit, načíst v MonoGame verzi — oběma směry.
7. Kostra `build.ps1`: Windows player, data vedle exe, `--smoke-boot`
   (načíst obsah, odtikat 1 000 tiků, zapsat do logu, skončit 0).

**Hotovo, když:** `tools\build\build.ps1` vyrobí `CivDle.exe`, který s daty
vedle sebe nastartuje, odtiká a skončí 0; `dotnet test` je zelený (1 942);
výsledky spiků jsou zapsané sem.

> **Výsledky F0 (4. 10. 2026)**
>
> * **Jádro pro netstandard2.1:** přeloženo bez chyb i varování. Kromě
>   předpokládaných 5 míst chyběla ještě `Array.Clear(pole)` (34×),
>   `Math.Tau` (4×), generické `Enum.GetNames/GetValues/IsDefined` a
>   `File.Move(…, overwrite)` — nahrazeno významově shodným kódem.
>   Testy po změně: 1 942 + 714 zelených.
> * **JSON v Unity: funguje.** Unity 6000.5 (Mono 6.13) vzalo System.Text.Json
>   8.0.5 se **všemi** závislostmi bez konfliktu; žádnou DLL není potřeba
>   vynechat, Newtonsoft není potřeba. Obsah Domoviny i všech 6 světů se
>   načte za ~0,4 s.
> * **Determinismus: bit po bitu shodný.** Sonda (Duna, seed 20261004,
>   6 000 tiků) dává v Unity i na .NET 8 stejný otisk
>   (`pop=12d6befcd0541a16 zasoby=03c2026cb00267e1 budovy=433df6d4c6a33757
>   silnice=69dd3c8d221d3490`). Testy jádra tedy ověřují přesně to, co běží
>   ve hře.
> * **Savy oběma směry: fungují.** Save uložený v Unity se načte v .NET 8
>   se stejným otiskem; Unity načte hráčovy savy z MonoGame verze (výzva,
>   archiv — mj. město Riga se 7 445 budovami a 75 420 obyvateli).
> * **Nalezená chyba (mimo převod):** hlavní save hráče má v hlavičce svět
>   „dune" a terén „xeno", takže ho nenačte ani MonoGame verze. Vznikl
>   v MonoGame hře (zápis savu v galaxii); oprava je samostatný úkol, převod
>   na ní nezávisí.
> * **Build:** `build.ps1` postaví plnou hru (101 MB) i demo (bez modů,
>   define `DEMO`), smoke test hotového exe projde; inkrementální build
>   trvá ~20–40 s.

## F1 — Kresba a kostra světa (6–8 dní)

1. `CivDle.Logic`: první várka čisté logiky (barvy světla, `DetailLevel`,
   kamera, `SceneLight`, `AmbientWind`, `BuildingVariation`, formátovače).
2. `CivDle.Art`: `PixelCanvas` (→ `Color32[]`), `SpriteLibrary` jako
   `SpriteCatalog`, `LookPainter`, `FaunaSprites`, `FieldSprite`,
   `GamePalette`, `TerrainPainter`, `CloudNoise`, `SoftShadow`; runtime atlas;
   sprity z modů.
3. Editor: **Galerie spritů** (všechny sprity a vzhledy, export PNG).
4. `GameBootstrap` → `Game`, `GameServices`, `SimulationRunner`,
   `TileSpace`, `CameraController` (posun, zoom ke kurzoru) s provizorním
   vstupem, `TerrainChunkSync` (pečení s rozpočtem, cache, přepečení).
5. Přenesené testy kresby (Art) a první testy Logic jako EditMode.

**Hotovo, když:** výstup malířů je **bit po bitu stejný** jako v MonoGame
(export z Galerie vs. dnešní `LOOK_PREVIEW_DIR` — kresba je deterministická,
takže se to dá ověřit přesně); tvůj save se načte a je vidět terén, po kterém
jde jezdit a zoomovat.

> **Výsledky F1 (4. 10. 2026)**
>
> * **Knihovny bez enginu** (rozhodnutí Q16): `src/CivDle.Logic` (`Rgba`,
>   `RectI`, `MathUtil`, `Camera2D`, `SceneLight`, `SeasonGround`)
>   a `src/CivDle.Art` (`SpriteCatalog`, `LookPainter`, `FaunaSprites`,
>   `FieldSprite`, `GamePalette`, `PixelCanvas`, `TerrainPainter`,
>   `TerrainChunkBaker`).
> * **Shoda s MonoGame:** `Rgba`/`RectI` = `Color`/`Rectangle` na 20 000
>   náhodných vstupech; **všech 516 spritů bit po bitu stejných** (reference
>   z MonoGame přes nový přepínač `--dump-sprites`). Testy `CivDle.Art.Tests`:
>   166 zelených (z toho 15 souborů přenesených z `CivDle.Ui.Tests`).
> * **Unity:** `GameBootstrap` → `GameServices` → scéna `Game` (`GameScene`),
>   `SimulationRunner`, `TileSpace`, `CameraRig`, `TerrainChunkSync` (pool,
>   pečení, přepékání po období, strop 400), provizorní ovládání kamery,
>   editorové okno *Galerie spritů* (náhled + export PNG), vrstvy řazení
>   vytvářené kódem. Spuštění: `--load <save>`, `--new-game [seed]`, `--shot`.
> * **Testy Unity:** EditMode 4/4 (souřadnice, převrácení textury, chunky,
>   chunk pixel po pixelu = pekař), PlayMode 2/2 (nová hra a archivované
>   město Riga se načtou, tikají a vykreslí terén; snímky v `dist/unity/logs`).
> * **Antivirus:** Avast po spuštění okenního buildu dal `CivDle.exe`
>   do karantény a blokuje jeho zápis do `dist\unity\win64`. Vizuální
>   kontroly proto běží jako PlayMode testy v editoru; spouštění buildu
>   vyžaduje výjimku v antiviru (nastavuje člověk).

## F2 — Svět (12–16 dní) → M1

1. `RoadSync`: Tilemap + `RoadTile` (sousedé, povrch podle éry, křižovatky).
2. `BuildingSync` + prefab `BuildingView`: tělo, pivot na jižní hraně
   a falešná výška, stín podle slunce, staveniště (lešení, jeřáb, prach),
   doplňky (balon, velké dílo po stupních), odraz ve vodě, tinty (styl čtvrti,
   prosperita, hrdla), stavy (zasypaná, zamrzlá, zaplavená…), sníh.
3. `DecorationSync`, `HarvestableSync` (bez animací — ty jsou ve F4),
   landmarky, POI, nálezy, cizí města, karavany (statické).
4. `LabelSync` (TextMeshPro): sídla podle hodnosti, čtvrti, cizí města.
5. `AggregateViewSync` (pečená hustota den/noc) + `WorldLodController`.
6. `OverlaySync`: zóny, hrdla, proud a sítě, podmoří, znečištění, mlha války.
7. Výběr myší podle toho, co je vidět (vysoké budovy — dnešní `TryPickTall`).
8. **Výkon:** referenční město (`PerfRun.BuildScene`) a město s 25 000
   budovami — Unity Profiler, stropy poolů, rozpočet pečení.
9. **Kontrolní bod vzhledu A:** pár záběrů s prvním nastavením Global Light
   a Bloom — shodneme se na směru dřív, než se ladí všechno ostatní.

**Hotovo, když:** tvůj save v Unity ukazuje celé město (zblízka i z výšky,
s překryvy), výběr budovy kliknutím funguje, 60 FPS na referenčním městě;
EditMode testy synchronizátorů a poolů zelené.

> **Průběh F2**
>
> * **Budovy (bod 2) — 5. 10. 2026.** `BuildingSync` (jen viditelné přes
>   prostorový index, výřez dole prodloužený o nejvyšší přerůstání, klíč =
>   dlaždice počátku, pool) a `BuildingView` — věrný převod
>   `BuildingRenderer`: tělo s variací (odstín, zrcadlení, posun o pixel,
>   přístavky), nádech prosperity a stylu čtvrti, falešná výška, měkký stín
>   (i od druhého slunce), odraz ve vodě, sníh na střechách, staveniště
>   (základy, růst ze země nebo fáze divu, lešení, jeřáb, prach, ukazatel),
>   balon, velké dílo po stupních; z dálky barevné obdélníky, pod
>   přiblížením 0,5 nic (přebírá pohled z výšky). Řazení: `SortingGroup` na
>   jižní hraně budovy ve vrstvě `Objects`, stíny a odrazy v nové vrstvě
>   `Shadows` pod ní.
> * **Atlas:** převádí předvynásobenou alfu kresby na přímou (poloprůhledné
>   okraje by jinak vyšly dvakrát ztmavené), k budovám rovnou přibalí
>   sněhové čepice a pamatuje si výřezy staveniště. Atlas je služba hry
>   (`GameServices.Atlas`), ne scény.
> * **Oproti MonoGame:** sníh patří k budově (v MonoGame samostatný průchod
>   nad všemi budovami — prosvítal přes věž před ní) a stín staveniště leží
>   ve vrstvě stínů jako u hotové budovy. Stavy budov (zasypaná, zamrzlá,
>   zaplavená) kreslí v MonoGame `HazardRenderer`, přijdou s jevy světů (F4).
> * **Past při focení:** nově vzniklé `SortingGroup` Unity registruje až
>   v herní smyčce; ruční `Camera.Render()` (fotky, testy) musí napřed
>   zavolat `SortingGroup.UpdateAllSortingGroups()`, jinak budovy na okraji
>   fotky chybí.
> * **Silnice, zem, objekty, překryvy, pohled z výšky (body 1, 3, 5, 6) —
>   5. 10. 2026.** Malíři scény bez enginu v `CivDle.Art/Scene` (silnice,
>   dekorace, stromy a kameny, zpevněná zem, landmarky, značky, zóny,
>   podmoří, sítě, čtvrti, cizí města, znečištění, hrdla, mlha, pečení
>   hustoty) kreslí do `IQuadSink`; Unity z toho skládá sítě —
>   `ChunkMeshLayer` (čtverce 32×32, kreslí se při změně, s rozpočtem za
>   snímek) a `ImmediateLayer` (překryvy a animované značky, za snímek).
>   **Oproti návrhu:** silnice nejsou Tilemap — dlažba má vzorek podle
>   hashe každé dlaždice (tisíce různých dlaždic), síť po čtvercích kreslí
>   pixel po pixelu totéž co MonoGame jedním vykreslením. Popisky půjdou
>   přes UI Toolkit (jako HUD), ne TextMeshPro.
> * **Shoda s MonoGame** (`ScenePainterParityTests`): pečení hustoty bajt po
>   bajtu, barvy hrdel a sítí, krytí čtvrtí, barva denního světla ve všech
>   obdobích a atmosférách (`DayNightCycle` a `AmbientWind` přeneseny do
>   Logic).
> * **Lineární prostor:** barvy vrcholů sítí se převádějí do lineárního
>   prostoru (Unity je sám nepřevádí); míchání průsvitných vrstev v
>   lineárním prostoru dává o něco světlejší stíny a překryvy než MonoGame
>   (gamma) — doladí se v kontrolním bodu vzhledu.
> * **Popisky, výběr, výkon (body 4, 7, 8) — 5. 10. 2026.** Popisky světa
>   (`LabelSync`: sídla podle hodnosti, čtvrti, cizí města, z výšky populace
>   a ikony divů) jsou prvky UI Toolkit ve vrstvě panelu — ne TextMeshPro:
>   jsou v obrazovkových pixelech jako v MonoGame a panel je stejně potřeba
>   pro HUD. `UiHost` (jeden `UIDocument` přes celou hru, vrstvy popisky →
>   HUD → obrazovky → vyskakovací), téma a panel zakládá nastavení projektu.
>   Písmo: Noto Sans (OFL, v repu od 28. 10. 2026 — viz průběh F3). Výběr myší: `BuildingGeometry.TryPick`
>   (fasáda vysoké budovy, pak dlaždice) a `CameraRig.TileUnderScreen`.
>   V editoru se nastavení a savy zapisují do `dist/unity/editor-profile`,
>   skutečný profil hráče se jen čte.
> * **Výkon** (`WorldPerformanceTests`, 22 500 budov, 17 500 silnic, 1920×1080,
>   CPU): synchronizace 0,4–3,7 ms, render kamery 0,5–8,9 ms; nejtěžší je
>   přiblížení 1,2 (~3 500 budov s detailem, 11 000 rendererů) — 12,6 ms.
>   Budovy z dálky (0,5–1) kreslí síť po čtvercích místo pohledů: z 22 000
>   objektů ~100. Zbývá: ~14 alokací za snímek (výčty měst, znečištění,
>   značek) — úkol pro F4 „žádné alokace za snímek".
> * **Kontrolní bod vzhledu A (bod 9) — 6. 10. 2026, čeká na schválení.**
>   `LightingController`: Global Light 2D z `DayNightCycle` (barva převedená
>   do lineárního prostoru), URP Bloom (síla podle denní doby) a jemná
>   vinětace. Záběry poledne / zlatá hodina / noc zblízka i z dálky dělá
>   `LookCheckpointTests` do `dist/unity/logs/look-a-*.png`. Okna a lampy
>   v noci přijdou ve F4 — noc je zatím jen tónem světla.
> * **Testy:** `CivDle.Art.Tests` 225 (+ přenesené testy odrazu, vysokých
>   budov, vzhledu silnic, hrdel a mapy hustoty; malíř silnic, měkký stín,
>   práh pohledu z výšky, výběr budovy); Unity EditMode 19/19
>   (`BuildingSyncTests`: pohled ke každé budově, pool bez nových objektů,
>   klíč přežije bourání, obdélníky z dálky, staveniště, přímá alfa,
>   sněhové čepice, výřezy), PlayMode 2/2 — archivované město (7 445 budov)
>   se vykreslí se stíny, odrazy a sněhem.

## F3 — Hratelnost (8–10 dní) → M2

1. Input System: `CivDle.inputactions`, `InputService`, `InputTracker`,
   výchozí `KeyMap`, převod jmen kláves ze starých profilů.
2. `WorldInteraction` + `MapTools`: stavba, silnice, bourání, přesun,
   sklizeň, duchové nástrojů (červeně, co se nepostaví).
3. UI Toolkit kostra: `ScreenStack`, téma (`.tss`, USS z `UiPalette`),
   font, `LocLabel`/`LocButton`, `TooltipManipulator`, katalog obrazovek.
4. Obrazovky: MainMenu (scéna `Menu` s živým městem a devlogem), NewGame,
   Loading, Pause, Settings (grafika se aplikuje), HowToPlay, ErrorScreen.
5. `HudController`, `BuildMenuController`, `ToolMenuController`,
   `ObjectiveTracker`, toasty, průvodce (`OnboardingGuide`), minimapa.
6. Ukládání: autosave, ruční, při zavření okna; Pokračovat z menu;
   offline souhrn po návratu.

**Hotovo, když:** bez MonoGame jde z menu založit hru, projít úvod a dojít
k prvnímu Vzestupu; uložit a načíst; nastavení přežije restart.

> **Průběh F3**
>
> * **Vstup (bod 1) — 6. 10. 2026.** `InputService` čte Input System
>   (klávesy podle jmen MonoGame, takže přemapování z profilu platí),
>   `CameraControl` a `KeyMap` jsou v logice. Oproti návrhu zatím bez
>   `.inputactions` — mapa akcí přijde s gamepadem (F6).
> * **Kostra UI a obrazovky (body 3, 4).** `ScreenStack`, katalog UXML,
>   `LocLabel`/`LocButton`, tooltipy s barevnými řádky, téma z `UiPalette`;
>   hlavní menu nad živým městem (`MenuTown` v logice), vlastní svět,
>   načítání s dohnáním offline po dávkách, pauza, nastavení, návod,
>   chybová obrazovka. **Písmo (28. 10. 2026):** Noto Sans Regular + Bold
>   (váha 700) se záložními Noto Sans Symbols 2 a Math pro ★ ✓ ▸ 🔒 → ≥;
>   TTF a OFL.txt v `UI/Fonts`, FontAssety s dynamickým atlasem zakládá
>   nastavení projektu. Glyfy dopečené v editoru se po konci hry zahodí
>   (`FontAtlasReset`), build je nepřibalí — assety v gitu se nemění.
> * **HUD (bod 5).** Celý převod HUD MonoGame (viz 02-architektura §8):
>   suroviny s dojížděním a bilancí, stav světa, katalog budov s hledáním,
>   nástroje s podmenu a proužkem stavu, odbočky s odznaky a písmeny
>   zkratek, panel „co teď", zprávy, nápisy průvodce, oslavy, minimapa,
>   legendy překryvů, bublina dlaždice. Duchové nástrojů a průvodce (táborák,
>   kroužky, šipka) se kreslí do světa.
> * **Obrazovky přetažené z F5:** úvod hry potřebuje výzkum (krok „research")
>   a úkoly, první Vzestup jeho obrazovku — proto jsou ve F3 Výzkum
>   (souhvězdí přes `Painter2D`, rozvržení `TechGraphLayout` v logice),
>   Úkoly, Vzestup s bilancí běhu, detail budovy, událost, souhrn offline
>   a denní odměna. Odbočky, jejichž obrazovky ještě nejsou (sídla, řetězce,
>   kronika…), HUD zatím nenabízí — `HudScreens` je jediné místo, kam je F5
>   přidá.
> * **Ukládání (bod 6).** Autosave po 120 s, ruční z pauzy, při zavření okna,
>   Pokračovat z menu; před uložením se zapíše kronika do profilu.
> * **Oproti MonoGame:** efekty klikání (třísky, „+2", paprsek, ohňostroj,
>   zvuky), bubliny, karavany a zlaté úlovky jsou F4/F6 — pravidla (sklizeň,
>   kácení stromu, paprsek) fungují už teď. Minimapa počítá dlaždice
>   zaokrouhlením dolů (MonoGame k nule — sloupec u středu byl dvojitý).
> * **Testy:** logika HUD a obrazovek v `CivDle.Art.Tests` (423 zelených);
>   EditMode: každá šablona v katalogu, klíče textů ve všech jazycích, každá
>   obrazovka se otevře bez chybějícího textu, HUD se sestaví a ovládá;
>   PlayMode `GameFlowTests`: menu → nová hra s HUD → výzkum → první
>   Vzestup → uložit → menu → Pokračovat → nastavení přežije restart.

## F4 — Atmosféra a život (14–20 dní)

1. **Světlo:** `LightingController` (Global Light 2D z `DayNightCycle`,
   Volume per atmosféra světa), emisivní okna a lampy, `Point Light 2D`
   z poolu (ohně, láva, maják), Bloom, Vignette.
2. **Nebe a vzduch:** mraky nad městem, stíny mraků, mlha v nížinách,
   paprsky, polární záře, pergamen z výšky — Shader Graph nad pečeným šumem,
   jeden vítr.
3. **Voda a terén:** odlesky a pěna (materiál chunku), období (přepečení
   barev, sníh na střechách, plátky/listí/sníh jako částice).
4. **Počasí:** déšť, sníh, písečná bouře (`ParticleSystem` u kamery,
   váha Volume).
5. **Juice:** třísky a pád stromu, prach staveb, „+2", třes kamery,
   oslava milníku, ohňostroj, laser (`LineRenderer`), pulz města.
6. **Ambientní život:** mozky do `Logic` (chodci s cílem a denním rytmem,
   stáda a plachost, provoz, letadla, karavany, trh po karavaně, festival,
   vyšlapané stezky), kouř z komínů, ptáci.
7. **Světy:** oblačný oceán s paralaxou, láva, příliv, flóra, pásy bouří,
   stopa sítí na zemi, kopečky písku/sněhu, UFO, vory, obrana.
8. Fotorežim (F11) s tilt-shiftem (Full Screen Pass).
9. **Kontrolní bod vzhledu B:** referenční sada ~20 záběrů (každý svět;
   den, zlatá hodina, noc; zima; zblízka i z výšky) — MonoGame vedle Unity.
   Cíl není shoda pixelů, ale „stejná hra, hezčí světlo"; schvaluješ ty.
   Patří sem i čísla „na oko" z `plan-vylepseni.md` §9.4 (hustota mraků,
   tma noci, hustota lesů).

**Hotovo, když:** schválíš sadu záběrů; žádné alokace za snímek ve světě
(PlayMode test); 60 FPS na referenčním městě i se vším zapnutým.

> **Průběh F4 (7.–16. 10. 2026) — hotovo**, kontrolní bod B schválen 16. 10. 2026.
>
> * **Světlo — okna a lampy (bod 1).** `NightLightsPainter` (Art) převádí
>   `LightsRenderer`; okna se mapují na tělo budovy i s falešnou výškou
>   a zrcadlením (MonoGame je mačkal na půdorys). V Unity se zář, lampy
>   a okna se stálým jasem **pečou do aditivních sítí po čtvercích**
>   (`NightLightsSync`) a hloubku noci dodá shader (`_Intensity`,
>   `noc^4,4` = MonoGame `(a × noc)²` převedené gamou); mihotání oken až od
>   přiblížení 1,6. Noc na středním oddálení: 20–47 ms → pod 0,4 ms za snímek
>   (`perf-world.txt` se teď měří v noci). Aditivní sítě přičítají totéž co
>   `BlendState.Additive`, v lineárním prostoru a plovoucí čárce.
>   `Point Light 2D` (ohně, láva, maják) zatím ne — přijdou se světy (bod 7).
> * **Nebe a vzduch (bod 2).** Pravidla v `Logic` (`CloudNoise`,
>   `CloudLayers` — výřez opakující se textury s větrem a paralaxou,
>   `ValleyMist`, `Parchment`, směr větru v `AmbientWind`), malíři v Art
>   (`ValleyMistPainter`, `GodRayPainter`, `AuroraPainter`, `AmbientMotes`),
>   v Unity `SkySync`: stíny mraků a mraky nad městem jsou jeden obdélník
>   s posuvnými UV (bez Shader Graphu — stačí opakující se textura), papír
>   z výšky násobicím shaderem `CivDle/SpriteMultiply`, mlha a drobnosti
>   okamžitými vrstvami, záře a paprsky aditivně. Měkké efekty (mlha,
>   paprsek) mají vlastní bilineární textury (`FxImages`), atlas pixel artu
>   vzorkuje bodově. Vzduch běží herním časem — při pauze stojí.
> * **Voda (bod 3).** Třpyt na hladině (`WaterShimmerPainter`,
>   `WaterShimmerSync`); pěna a hloubka se pečou s terénem od F2, sníh na
>   střechách od F2, drobnosti období výše.
> * **Oproti MonoGame (záměrně):** textury mraků, mlhy a paprsků jsou
>   předvynásobené — MonoGame je nepředvynásoboval, takže barva mraků se
>   přičítala přes celý obraz (mléčný závoj i za jasna) a mlha kreslila
>   čtvercové skvrny. Poletující drobnosti se po velké změně přiblížení
>   rozsypou znovu (v MonoGame zůstaly shluknuté ve starém výřezu).
>   Drobnosti a mraky ztmaví noc (lit materiál); v MonoGame drobnosti v noci
>   svítily plnou barvou.
> * **Testy:** `NightLightsPainterTests`, `SkyTests` (Art), paritní
>   `SkyParityTests` a `WindowsFlickerTheSameAsMonoGame` (Ui.Tests),
>   EditMode `WorldLayersTests` (aditivní barvy, noční světla, nebe, třpyt).
> * **Počasí (bod 4).** `WeatherParticles` (závoj + déšť, sníh, písek
>   s náběhem a doběhem jevu) jako pevný bazén v Art místo Unity
>   `ParticleSystem` — stejný pohyb jako MonoGame, opakovatelný test, bez
>   alokací.
> * **Juice (bod 5).** `JuiceEffects` (Art) sjednocuje spouštěče z MonoGame
>   `GameplayScreen`: třísky a „+2" po kliku (krit, úlovek, kombo, pád
>   stromu), zásahy paprsku, prach nových staveb, hlína po přetvoření,
>   pulz města z událostí simulace (`CityPulse`), ohňostroj při milníku
>   (`Fireworks`), orbitální paprsek (`OrbitalLaser`), podívané
>   megastruktur (`SpectaclePainter`), myšlenky obyvatel, doprovod
>   karavany. Plovoucí popisky jsou popisky UI Toolkitu ve vrstvě popisků
>   světa (`JuiceSync`). Paprsek je obdélník jako v MonoGame
>   (`LineRenderer` není potřeba). Třes kamery a oslava milníku zůstaly
>   z F3 (`Camera2D`, `Celebration`).
> * **Ambientní život (bod 6).** Mozky v `CivDle.Logic.Life` (bez enginu,
>   testované): `Agents` (pochůzky podle `DayRhythm`, postávání, rybáři,
>   loďky, vozíky, dav u události, stopy do `FootfallMap`), `Traffic`,
>   `AirTraffic`, `Fauna` (stáda, plachost před lidmi a šelmami),
>   `Bubbles`, `GoldenSpawn`, `Caravans` + `Market`, `Festival`. Kresba
>   v Art (`AgentPainter`, `WornPathPainter`, `TrafficPainter`,
>   `AirTrafficPainter`, `FaunaPainter`, `AmbientLifePainter` — kouř,
>   chvění, ptáci —, `TownEventsPainter`, `FestivalPainter`), vrstvy
>   v `LifeSync`. Sebrání bubliny a úlovku a výplatu karavany zapisuje do
>   simulace herní scéna, ne render. Viděná zvěř jde do Muzea světů.
>   Oproti MonoGame: náhoda ze seedu, budovy se hledají indexem ve výřezu,
>   chodec postává pod půdorysem větší budovy, ne v ní. Kamarád za
>   volantem karavany (Steam) — hotovo v F6.
> * **Světy (bod 7).** `FeaturesSync`: stopa sítí na zemi
>   (`NetworkGroundPainter`), jevy (`HazardPainter` — kopečky, jinovatka,
>   voda po okna, ztuhlá láva, úponky, klesání, pás bouře s blesky),
>   láva s předpovědí, příliv s pěnou, flóra, oblačný oceán s palubou
>   a paralaxou, obrana, UFO, klády na řece. Jádro dostalo
>   `Simulation.DebugDisable` (náhledy a testy vzhledu výpadku)
>   a čtení klád bez alokace. `Point Light 2D` (ohně, láva, maják) zatím
>   ne — světlo z lávy a záře dělá aditivní kresba; vrátit se k nim při
>   kontrolním bodu B, pokud bude noc chudá.
> * **Fotorežim (bod 8).** F11 skryje HUD a zapne tilt-shift: vlastní
>   renderer feature 2D rendereru (`TiltShiftFeature`, RenderGraph blit
>   se shaderem `CivDle/TiltShift`), který se mimo fotorežim vůbec
>   nezařadí. Křivka rozostření je `TiltShiftOptions` v Logic (parita
>   s MonoGame); MonoGame míchal zmenšeniny po pruzích, shader vzorkuje
>   dvěma kruhy. Feature přidá do `Renderer2D` nastavení projektu.
> * **Alokace:** `perf-world.txt` měří i bajty jen z `Present` (dřívějších
>   „14 alokací" byl celý snímek včetně testu) a nový PlayMode test
>   `TheWorldDoesNotAllocateInSteadyState` hlídá nulu v ustáleném stavu.
>   Halda Mono roste po 4 KB stránkách, proto vrstvy po jedné měří na bajt
>   `SteadyAllocationTests` (Art.Tests, .NET). Našly se: iterátory cizích
>   měst a znečištění (jádro má teď `CollectCitiesNear` a `PollutionGrid.Cells`
>   bez alokace), klíč spritu landmarku skládaný při každém čtení, řazení
>   s delegátem v Mono (`ReusableComparer`) a růst slovníku stezek a druhů
>   zvěře (kapacita předem). Paměť terénu po blocích se plní líně, jak zvěř
>   bloudí — to je ohraničený rozjezd, testy ji nahřejí předem.
> * **Výkon (16. 10. 2026).** `perf-world.txt` rozepisuje čas po vrstvách.
>   Tři zásahy podle něj:
>   * *okna* mihotá shader (fáze ve vrcholech, `IFlickerSink`) — zblízka se
>     dřív kreslila za snímek (3,3–6,7 ms);
>   * *kouř* se překresluje po čtvrtinách komínů (2,3–3,1 ms → ~1 ms);
>   * *hotové budovy* jsou upečené po řádcích dlaždic (`BuildingRows`) místo
>     tisíců pohledů — při přiblížení 1,2 bylo ve scéně 11 400 rendererů
>     a render stál 10 ms, teď ~300 objektů a 0,7 ms. Řádek se řadí podle
>     jižní hrany jako pohled, takže věž zakryje, co stojí za ní; přes
>     hranici sloupce se budova ořízne. Přepeče se jen čtverec, jehož
>     otisk (poloha, typ, výsledný nádech, ozdoba) se změnil; změna zástavby
>     kontroluje všechno hned, jinak po čtvrtinách řádků. Pohyblivé budovy
>     (staveniště, balon, velké dílo) zůstaly pohledy; kresbu sdílí obojí
>     přes `BuildingPainter`.
>
>   Referenční město v noci (22 500 budov, 1920×1080): synchronizace
>   0,5–2,0 ms a render 0,6–1,1 ms na všech přiblíženích (dřív až 22 ms).
>   Špičky do ~7 ms jsou první snímky po změně přiblížení (pečení).
> * **Kontrolní bod B (bod 9) — schválen 16. 10. 2026.** Unity strana:
>   `LookCheckpointBTests` (ruční, `dist/unity/logs/look-b/`). MonoGame
>   strana: `CivDle.exe --look <složka>` (`LookCheckpointDirector`) nafotí
>   tytéž scény — stejné archivní město, kolonie se stejným seedem, stejná
>   kamera a denní doba. Profil se v tom režimu přesměruje do dočasné složky
>   (`CIVDLE_PROFILE_DIR`), archiv se jen čte. MonoGame fotí svou scénou pro
>   fotky (`WorldScene`), která nikdy nekreslila stromy, lidi, provoz ani
>   počasí — lesy na koloniích proto vidí jen Unity strana.

## F4b — Lepší pixel art (8–12 dní)

**Cíl:** zůstat u pixel artu, ale udělat ho lepší (rozhodnuto 4. 10. 2026).
Sprity se dál malují **v kódu** — obsah je data-driven (vzhled budov z JSON,
mody), takže vznikat musí za běhu. Zlepšuje se malíř, ne data.

1. **Stylová příručka** (`docs/unity/pixel-art.md`): rozlišení (návrh:
   budova 1×1 = 32 px zůstává, ale s víc detailem; zvážit 48 px pro velké
   budovy), směr světla zleva shora, **barevné rampy** (3–5 odstínů na
   materiál místo jedné barvy s ztmavením), čistý obrys (selektivní —
   tmavší odstín výplně, ne černá), žádné osamělé pixely, dithering jen
   na přechodech, sjednocená paleta (`GamePalette`).
2. **Společné nástroje malířů** v `PixelCanvas`: rampy, stínování podle
   tvaru (krychle, válec, kopule, sedlová střecha), textury materiálů
   (cihla, kámen, dřevo, došky, sklo, kov), okna s rámem a odleskem,
   selektivní obrys, okrajový odlesk.
3. **Ukázka ke schválení (kontrolní bod C):** ~12 sprité napříč
   kategoriemi (chalupa, cihlový dům, věžák, farma, dílna, megastruktura,
   strom, kámen, chodec, zvíře, ikona suroviny, budova kolonie) — staré
   vedle nových, v Galerii spritů i ve hře za dne a v noci.
4. **Rozjezd po kategoriích:** `LookPainter` (31 tvarů, 26 prvků — jedním
   zásahem zlepší všechny budovy bodů B, C, D a kolonií), budovy Domoviny
   ze `SpriteLibrary`, stromy a dekorace, fauna, agenti, ikony surovin
   a UI, planety.
5. Testy kresby se aktualizují (nové referenční obrázky schválené v bodě 3);
   test pokrytí spritů hlídá, že nic nezůstalo bez kresby.

**Hotovo, když:** schválíš ukázku i výsledek ve hře; Galerie spritů
neukazuje žádný sprite ve starém stylu; testy Art zelené.

> **Průběh F4b (16. 10. 2026)**
>
> * **Stylová příručka** `docs/unity/pixel-art.md` (bod 1): světlo zleva
>   shora, rampy materiálů s posunem odstínu, selektivní obrys, textury,
>   okna s rámem a odleskem.
> * **Paleta ramp** `SpritePalette` + `Materials` (16 materiálů po 4–6
>   stupních). Sprity se na konci srovnávají na ni; terén zůstává na
>   `GamePalette`, aby se nerozešel s MonoGame. Zvěř ověřuje rampy srsti
>   proti nové paletě.
> * **Nástroje** `PixelBrush` (bod 2): zeď s texturou (omítka, cihla,
>   kvádr, prkna, srub, plech), sedlová a plochá střecha, okno, dveře,
>   komín, válec, kopule, selektivní obrys. `LookPainter` je používá ve
>   společných pomocnících, takže se zlepšily všechny vzhledy z dat
>   (body B, C, D, kolonie) naráz.
> * **Ukázka kontrolního bodu C** (bod 3): `SpritePreview` (Art.Tests)
>   vykreslí 12 spritů ve dne i v noci a galerii všech spritů do PNG.
> * **Reference kresby:** `SpriteParityTests` (shoda s MonoGame) nahradil
>   `SpriteReferenceTests` se schválenou sadou `Fixtures/sprites.tsv`,
>   přegenerovatelnou po záměrné změně.
> * **Rozjezd (bod 4):** `PixelCanvas.AutoShade` posunul celou knihovnu
>   (budovy, místa, dekorace, uzly, ikony surovin, agenti, vozidla)
>   k jednomu rukopisu — plné plochy dostávají světlo zleva shora ze
>   sousedních stupňů své rampy. Ručně překreslené nástroji štětce:
>   domy a chalupy, městské a řadové domy, věžáky, arkologie, dílna,
>   nástrojárna, škola, svatyně, sklad, sýpka, tržiště, dřevorubec, pila,
>   lom, mlýn, depo, pole, strom, kámen, chodec, ikona dřeva. Ikony
>   rozhraní zůstávají ploché (čitelnost); zvěř má vlastní rampy srsti.
>   Škola a svatyně v noci svítí (okna dřív nebyla zapsaná).
> * **Ve hře:** kontrolní záběry (`LookCheckpointBTests`) s novou kresbou.
>   Hotovo podle plánu čeká na tvoje schválení výsledku ve hře; další
>   ruční doladění jednotlivých spritů jde kdykoli na požádání.

## F5 — Všechny obrazovky (14–18 dní) → M3

| Skupina | Obrazovky |
|---|---|
| Progrese | Tech (graf `Painter2D`), Ascension, Legacy, Doctrines, Policies, GrandWork, Prayer, Carillon, Figures, Election |
| Město | BuildingInfo, City, Settlements, SettlementPlan, Chains, Stats (grafy), Templates, Quests, Achievements, Leaderboard, Frontier, Expedition, Event, DailyReward, OfflineSummary, RunSummary |
| Galaxie a konec | scéna **Galaxy** (hvězdné pole, planety v Shader Graph, karty světů, obchodní trasy), Landing, Warp, Orbit, Museum, Ending (průlet + sekvence), ChroniclePage, Chronicle, Timelapse (+ List), Archive, NewGamePlus, Scenarios, DemoFinale |
| Meta a nástroje | Controls (přemapování), OnlineStatus, ModManager, ModEditor, SpriteEditor, Debug (Ctrl+Shift+D, včetně sekce Galaxie), VideoRender |

Zbytek z `GameplayScreen`: legendy překryvů, kruhová nabídka, modlitby
s cílením, šablony (+ schránka), hromadná stavba, slučování, přepínač světů,
`OverlayController`, `NotificationPresenter`, `JuiceController`.

**Hotovo, když:** každá obrazovka je dosažitelná a funkční; EditMode test
sestaví každou obrazovku z UXML bez výjimky a ověří klíče `LocLabel`;
obdoby `FeatureReachabilityTests` a `HudLayoutTests` zelené; přepnutí světa
v galaxii (načtení `Game` s jinou simulací) do 2 s jako dnes.

> **Průběh F5 (16.–22. 10. 2026)**
>
> * **Obrazovky:** všechny ze čtyř skupin kromě tří, které patří k pozdějším
>   fázím — Zvonohra (bez zvuku nemá smysl, F6 — hotová), kruhová nabídka
>   (ovladač, F6) a VideoRender (zachytávání, F7). Většina je `DialogScreen` se
>   společnými stavebními kameny (řádek, buňka, karta, čip přepínače, dávka
>   nákupu); celoobrazovkové pohledy (galaxie, přelet, přistání, orbita,
>   časosběr, konec) stojí na prázdné šabloně `Blank`.
> * **Logika do Logic/Art s testy:** kronika (`ChronicleText`), čekající
>   modlitba (`PrayerTargeting`), šablony (`TemplateCapture`), grafy
>   (`StatsCharts`), texty galaxie (`GalaxyText`), klíče pravidel výzev
>   (`ScenarioText`), cheaty na natáčení (`CheatMode`); povrch a kotouč
>   planety (`PlanetSurface`, `PlanetDiskPainter`) a snímek časosběru
>   (`HistoryFramePainter`) v Art.
> * **Oproti plánu:** galaxie není vlastní scéna s planetami v Shader Graph,
>   ale obrazovka UI nad hrou — kotouč maluje Art stejně jako MonoGame, takže
>   planeta je ověřitelná testem. Časosběr má terén pečený jako mapa (1 px na
>   dlaždici přes `TerrainChunkBaker`), ne texturami dlaždic.
> * **Přechody hry** (`IGameFlow`): cestování mezi světy (přelet, nebo
>   načítání při dlouhé nepřítomnosti), přistání kolonie, výzvy (vlastní slot
>   savu, pokračování bez dohánění), Nová hra+ (archivace města) a návrat
>   z archivu. Konec kapitoly: průlet kamery nad bránou/Souhvězdím a pak
>   sekvence; z menu znovu, jakmile ji hráč viděl.
> * **Oprava cestou:** tmavé průhledné panely zakrývaly v lineárním
>   barevném prostoru jen jako alfa 0,5 v gammě — dialogy prosvítaly. Alfa
>   tmavých ploch je přepočtená (`UiKit.LinearBlendAlpha`, hodnoty v USS);
>   ověřeno sondou do textury panelu.
> * **Testy:** EditMode sestaví a projde každou obrazovku (i celou sekvenci
>   konce a všechny páky ladicího menu), galaxii od brány po přistání
>   a ověří, že každá odbočka HUD vede na obrazovku; explicitní PlayMode
>   `ScreenShotTests` vyfotí každou obrazovku nad rozehranou hrou.
> * **Přepnutí světa** (`GalaxyTravelTests`, PlayMode): brána → loď →
>   přistání na Duně za 0,29 s, návrat na Domovinu za 0,21 s (bez přeletu,
>   limit 2 s). Test našel dvě chyby: stará scéna při odletu ukládala
>   kroniku Domoviny proti obsahu kolonie (`ProfileSync` teď čte obsah své
>   simulace) a během přeletu dál tikala (scéna se zastaví, jakmile tok hry
>   hraje jinou simulaci).

## F6 — Audio, Steam, gamepad (4–6 dní)

1. `AudioService`: všechny syntetizované zvuky, hudba, kulisa podle biomu
   a počasí, prostorový mix, zvonohra; `AudioMixer`, hlasitost z nastavení.
2. Steamworks.NET: achievementy, statistiky, Workshop (seznam, upload),
   přátelé s avatary pro karavany; `steam_appid.txt` jen v Development.
3. Gamepad: kurzor stickem (virtuální myš), zoom spouštěmi, navigace v UI
   Toolkit, handheld měřítko. Steam Deck k dispozici není (rozhodnuto) —
   ověřuje se běžným ovladačem na Windows a handheld měřítko oknem 1280×800.

**Hotovo, když:** v buildu spuštěném přes Steam se odemkne achievement
a načtou mody z Workshopu; prvních 10 minut jde dohrát jen ovladačem.

> **Průběh F6 (22. 10. 2026)**
>
> * **Zvuk:** syntéza všech zvuků je v Logic (`SoundSynth` — seknutí,
>   žuchnutí, cinknutí, zvony, hudební smyčka, kulisy z `ambience.json`,
>   smyčky budov; šum kulis má seed ze stabilního hashe ID, ne
>   z `string.GetHashCode`). Co a jak hlasitě zní, rozhodují mixy bez enginu:
>   `AmbienceMixer` (biom a počasí, prolínání), `CityAudioMixer`
>   (prostorový mix kolem kamery přes `SpatialMix`) a `CarillonPlayer`
>   (melodie tón po tónu, „právě znějící tón" pro editor).
> * **Unity:** `GameAudio` (služba na celou hru — klipy, bazén 12 hlasů,
>   zvony, hudba, smyčky na objednávku, jeden posluchač) a `GameSoundscape`
>   (se scénou — promítá mixy do smyček, líně syntetizuje). Zvuky akcí
>   spouští `JuiceEffects` ve stejných chvílích jako MonoGame (sklizeň, krit,
>   pád stromu, nové stavby, přetvoření krajiny jednou za dávku, modlitba,
>   odměny); cinknutí i u oznámení, výzkumu a okamžiků průvodce.
>   Zvonohra má notový editor (`CarillonScreen`, odbočka HUD).
> * **Oproti plánu:** žádný asset `AudioMixer` — hlasitost celé hry je
>   `AudioListener.volume` z nastavení, víc sběrnic hra nemá. Zvuk běží
>   reálným časem i v pauze a nad dialogy (ukázka zvonohry je slyšet
>   s otevřeným editorem).
> * **Ovladač:** mapování v Logic (`PadState`, `GamePadMap`, `RadialMenu`
>   — převod MonoGame s jeho testy). Ovladač se vlévá do vstupu myši
>   (`InputService`): pravý stick vede systémový kurzor, A = levé tlačítko,
>   B = pravé a Escape, X = Tab; levý stick a kříž posouvají kameru, spouště
>   zoomují ke středu, Start pauza, Y stavební menu. Kruhová nabídka na
>   levou spoušť (`RadialMenuView`, položky jako lišta) — dokud je otevřená,
>   stick ani spouště kameru nehýbou (v MonoGame levá spoušť zároveň
>   oddalovala). A nad prvkem UI ho stiskne (`UiHost.SubmitAt`: tlačítkům
>   potvrzení, plochám jen pro ukazatel — graf výzkumu, planety — krátký
>   klik). Handheld měřítko UI už počítá jádro (`UiScaleFor`). PlayMode test
>   s virtuálním gamepadem z Input Systemu.
> * **Steam (28. 10. 2026):** Steamworks.NET jako Unity balíček (git URL,
>   tag 2024.8.0 — s nativní `steam_api64.dll`). `SteamPlatformServices`
>   (App) je obálka nad lokální platformou jako v MonoGame: zapisuje do obou,
>   čte lokálně, selhání Steamu spolkne. Navíc proti MonoGame: achievementy
>   čekají ve frontě, než Steam pošle statistiky (SDK 1.60 je dřív nepřijme),
>   a achievementy odemčené dřív mimo Steam se doženou. Steam se zapíná
>   před načtením obsahu — **mody odebrané z Workshopu se opravdu načtou**
>   (`ModCatalog.Discover(mods, workshop)`: napřed Workshop, pak vlastní
>   složka, stejné ID ze složky `mods/` vyhraje). Cestou opraveno: správce
>   modů bral složku položky Workshopu jako složku *se* mody. Kamarádi
>   (`SteamFriendsSource`): jména a obrázky jako sprity knihovny, karavanu
>   veze kamarád (obličej nad vozem, „Doprovod pro Petra!"). Správce modů
>   publikuje do Workshopu (`SteamWorkshopUpload` za rozhraním UI
>   `IWorkshopUpload`, tlačítko jen se Steamem a v plné hře). V dávkovém
>   režimu a nástrojích se Steam nezapíná; `unity/steam_appid.txt` (editor)
>   a Development build mají App ID edice.
> * **Zbývá (na tobě):** ověřit přes Steam klienta — achievement v overlayi,
>   mod z Workshopu se načte, publikace modu — a „prvních 10 minut jen
>   ovladačem" s ovladačem v ruce. Bez Steamu ověřeno testy (EditMode
>   `SteamPlatformTests`, publikace s falešným nahráváním, Core a Art testy).

## F7 — Nástroje (5–7 dní)

1. `RenderTexture` + `AsyncGPUReadback` + PNG.
2. `--capture` (+ `--druha`), `--capsules`, `--trailer` (+ `--nahled`),
   sdílecí karta (F12), záznam kamery → video, stránka kroniky jako obrázek.
3. `--smoke` a `--perf` v hotovém playeru; smoke jako PlayMode test.

**Hotovo, když:** `build.ps1 -Capture` vyrobí sadu snímků do obchodu,
trailer PNG sekvence s příkazem pro ffmpeg, smoke a perf v playeru projdou.

> **Průběh F7 (22. 10. 2026)**
>
> * **Společný základ:** `GameScene.RenderTo` kreslí svět vlastní kamerou
>   snímku (plný detail, tilt-shift, bez ducha nástroje a šipky průvodce),
>   `RenderOther` kreslí druhý, schovaný svět (kopie simulace pro video).
>   `FrameImage` čte render textury, skládá vrstvu UI (předvynásobená alfa)
>   a ukládá PNG synchronně; `OffscreenPanel` kreslí UI do textury.
>   `WaitForEndOfFrame` se nepoužívá — v dávkovém režimu nepřijde.
> * **Sdílecí karta (F12):** svět v rozlišení z nastavení + proužek se
>   zlatou linkou, jménem města a čísly (`ShareCardStrip`, texty
>   `ShareCardText`); se Shiftem bez LOD.
> * **`--capture` [`--druha`]:** sady záběrů a příprava světa v Logic
>   (`StoreShots`, `CityFixture`), `StoreCapture` vejde do vypěstovaného
>   města jako hráč, otevře panel záběru a složí svět s HUD (1920×1080).
>   **`--capsules`:** kapsle Steamu v přesných rozměrech bez HUD se
>   ztmavenými okraji. Nástroje běží v **dočasném profilu**
>   (`ContentPaths.ForTool`) — hráčovy savy a profil se neotevřou k zápisu —
>   anglicky a bez zpráv a uvítacích oken.
> * **Video (F9):** jízda kamery (`CameraTake`) se při ukončení renderuje
>   nad kopií světa (přes save) po snímcích (`VideoTiming`, 60 fps) do
>   `frame-%06d.png` s příkazem pro ffmpeg; obrazovka průběhu jde přerušit.
>   F8 přepíná cheaty pro natáčení.
> * **Stránka kroniky jako obrázek:** půdorys z časosběru a věty kroniky
>   (`ChroniclePageLayout`, `ChroniclePageView`), uloží ji obrazovka kroniky
>   přes `PanelImageExporter` (panel UI do textury, posouvá `FramePump`).
> * **`--trailer` [`--nahled`]:** co je na snímku, kreslí jádro bez enginu
>   (`TrailerCanvas`, `SpriteParade`, `CityShowcase` v Art, s testy);
>   engine dodá písmo (nápisy jednou vykreslené panelem UI a zmenšované
>   plátnem) a svět ukázkových městeček (`ShowcaseTown`, schovaný druhý
>   svět). Snímky vlastní kamerou (karta, video, trailer) kreslí svět po
>   jednotlivcích i z výšky (`WorldLod.Individuals`) jako MonoGame
>   `WorldScene`; fotky do obchodu si mapu hustoty z výšky nechávají.
> * **`--smoke`, `--perf` v playeru** (a jako PlayMode testy): průjezd
>   nástroji, odbočkami HUD, kartou, videem a uložením; měření snímku při
>   devíti přiblíženích a tiku simulace. `build.ps1` umí `-SmokeRun`,
>   `-Perf`, `-Capture` a `-Trailer` nad hotovým exe.
> * **Zjištění z měření (pro F8):** svět v ustáleném stavu nealokuje, ale
>   celá hra s HUD alokuje stovky bajtů až jednotky KB za snímek — k
>   dohledání ve F8 (výkon a paměť).
> * **Ověřeno v hotovém exe (27.–28. 10.):** `build.ps1 -Smoke -SmokeRun
>   -Perf -Capture` prošel — smoke-boot, průjezd 34 kroky, měření (601
>   budov: 1,2–5,7 ms/snímek, tik 4,4 ms) a 10 snímků do obchodu.
>   Opraveno cestou: UI kreslené do textury se nečistilo (pod HUD prosvítal
>   panel z minulého záběru).
> * **Našel smoke-boot:** hráčův hlavní save z 28. 9. (MonoGame) má
>   v hlavičce svět `dune`, ale typ terénu `xeno` — zapsala ho tehdejší
>   verze nekonzistentně a jádro ho nenačte. Hra by pak při nové hře save
>   přepsala; teď ho napřed odloží vedle (`save.necitelny-…civdle`).
> * **Pro F8 (vzhled):** „noční" záběry do obchodu (denní doba 0,90–0,98)
>   jsou podle křivky dne spíš soumrak, v létě skoro den — doladit s tebou
>   spolu se světlem; jména sídel se při velkém oddálení překrývají.
> * **Poznámka:** `WorldPerformanceTests.TheWorldDoesNotAllocateInSteadyState`
>   měří velikost haldy Mono (ne počítadlo vlákna) a po testu velkého města
>   občas nahlásí 4 KB stránku; samotný projde — měřidlo je křehké, svět ne
>   (`SteadyAllocationTests` v Art měří po bajtech a jsou zelené).

## F8 — Release (6–9 dní) → M4

1. Build skript finálně ([05](05-build.md)): plná hra + demo, `build-info.json`,
   zip, volitelně podpis a SteamCMD.
2. Výkon a paměť: 25 000 budov, cache chunků, pooly, alokace.
3. Závěrečné ladění vzhledu s tebou (světla, Bloom, barvy světů).
4. Dokumentace: `README.md`, `CLAUDE.md`, `tech-stack.md`, Steam návody.
5. Kontrolní seznam parity (níže) projdeme spolu.
6. MonoGame verze zůstává (rozhodnuto). Smazání `src/CivDle`,
   `tests/CivDle.Ui.Tests` a starých `publish.*` jen navrhnu — udělá se
   až na tvůj pokyn, samostatným commitem.

**Hotovo, když:** seznam parity je celý ✔, schválíš to, a build z Unity
jde nahrát do Steamu (nahráváš ty — je to publikace).

> **Průběh F8 (28.–31. 10. 2026)**
>
> * **Build (bod 1):** `build.ps1 -Sign` podepíše `CivDle.exe` a vlastní
>   knihovny (certifikát jen z proměnných prostředí: otisk, `.pfx`, Azure
>   Trusted Signing nebo `/a`) hned po kontrole výstupu — smoke i zip pak
>   běží nad tím, co se vydá. `-Upload <větev>` vyplní šablony
>   `tools/build/steam/app_build_{full,demo}.vdf` a spustí SteamCMD; jen
>   Release, bez `steam_appid.txt`, přihlašuješ se ty, `setlive` prázdné.
>   Zprávy nástrojů se před během mažou — 28. 10. hra existující zprávu
>   přepsat nesměla (Access denied) a skript vypisoval starou.
>   **Neověřeno:** podpis (není certifikát) a nahrání (je to publikace).
> * **Výkon a paměť (bod 2):** `PerfRun` měří každé přiblížení i v pauze.
>   Přesný rozpad dává explicitní PlayMode test `FrameAllocationTests`
>   (Profiler s callstacky alokací → `dist/unity/logs/alloc-frame.txt`).
>   Pozastavená hra nad městem: **561 → 82 B/snímek** (zbytek je testovací
>   runner a pomalé obnovení textů HUD ~4× za s, ne per-snímkový odpad).
>   Opraveno: `CanResearch` a `UnlockedFeatureCount` v jádru (boxovaný výčet,
>   pole ceny jen kvůli kontrole skladu — test alokací po bajtech),
>   lišta surovin přepisovala číslo stojící na půlce každý snímek, closure
>   v `GameScene.UpdateGateFlight` se zakládala každý snímek, ikony
>   landmarků skládaly ID za snímek, popisek populace se přeřazoval.
>   Svět sám je čistý. Za běhu přibývá tik simulace (~860 B/tik, v rozpočtu
>   jádra 2 KB). Cestou: pád `LoopVoice.Dispose` při ukončení hry.
> * **Dokumentace (bod 4):** `README.md`, `tech-stack.md` a `CLAUDE.md`
>   (dodatek níže) popisují Unity verzi; menu **CivDle ▸ Přeložit jádro**.
> * **Popisky (z bodu 3 to, co je vada, ne vkus):** jména se kladou bez
>   překryvu (`LabelPlacer` v Logic — populace, sídla od nejvyšší hodnosti,
>   čtvrti, cizí města; co by zakrylo dřív položené, ustoupí) a nejdou pod
>   panely HUD (`HudController.CollectPanels`) — dřív prosvítala
>   poloprůhledným panelem surovin mezi čísly.
> * **Návrh smazání MonoGame (bod 6 — jen návrh, smaže se na tvůj pokyn
>   samostatným commitem):** `src/CivDle` (244 souborů .cs),
>   `tests/CivDle.Ui.Tests` (94), `publish.cmd`, `publish.sh`,
>   `publish-plna-hra.bat`, `publish-demo.bat`, `trailer.cmd`, `trailer.sh`
>   a oba projekty v `CivDle.sln`. Zůstává jádro, Logic, Art, jejich testy
>   a `tools/CivDle.Balance` (odkazuje jen na jádro). Kód, který MonoGame
>   sdílí jen kopií (převody do Logic), tím přestane mít dvojče.
> * **Zbývá:** ladění vzhledu s tebou (bod 3 — noc v záběrech do obchodu
>   je spíš soumrak; na snímcích do obchodu zabírá lišta surovin pět řádků
>   a vidět je úvodní úkol „Zasaď strom"), kontrolní seznam parity spolu
>   (bod 5), smazání MonoGame jen na tvůj pokyn (bod 6).

---

## Kontrolní seznam parity

- [ ] Nová hra (seed, velikost, typ světa), Pokračovat, výzvy, Nová hra+, archiv měst
- [ ] Ruční sklizeň s juice, stavba, silnice, bourání, přesun, zóny, sázení, terraformace, šablony (+ schránka), slučování, hromadná stavba, undo
- [ ] Auto-stavba, guvernér, politiky, sídla, čtvrti a jejich styly, kontrakty, události s volbou, úkoly, achievementy, kronika
- [ ] Vzestup, Odkaz, doktríny, velké dílo, projekty (Hvězdná brána, Souhvězdí), konec kapitoly, epilog galaxie
- [ ] Galaxie: kolonizace, přistání, přepínání světů, obchodní trasy, všech 6 světů a jejich jevy, Muzeum
- [ ] Obrana, orbita, podmoří, cizí města, karavany, festivaly, zvonohra, modlitby, osobnosti, výpravy
- [ ] Překryvy: hrdla, proud a sítě, podmoří; minimapa; mlha války
- [ ] Den/noc, období, počasí, fauna, chodci, provoz, světla, mraky, Bloom, fotorežim
- [ ] Zvuk: akce, hudba, kulisa, prostorový mix, zvonohra; hlasitost
- [ ] 5 jazyků, jazyk podle systému, měřítko UI, omezení pohybu, barevné nápovědy
- [ ] Přemapování kláves (staré profily převedené), gamepad, handheld měřítko
- [ ] Lepší pixel art: žádný sprite ve starém stylu (F4b)
- [ ] Steam: achievementy, statistiky, Workshop, přátelé; běh bez Steamu
- [ ] Mody: načtení, editor modů, editor spritů, Workshop upload; demo bez modů
- [ ] Demo: meze z dat, odznak, finále dema
- [ ] Savy, nastavení a profil z MonoGame verze se načtou beze ztráty
- [ ] Offline dohánění, denní odměna, souhrn po návratu
- [ ] Nástroje: capture, capsules, trailer, video, sdílecí karta, kronika jako obrázek, smoke, perf, ladicí menu
- [ ] Chybová obrazovka při rozbitých datech, `crash.log`
- [ ] Výkon: 60 FPS na referenčním městě, žádné alokace za snímek ve světě a HUD
- [ ] Testy: Core (xUnit) + Unity EditMode + PlayMode zelené

## Navrhovaný dodatek do `CLAUDE.md` (ve F8)

* Projekt je **Unity 6 (URP 2D) + simulační jádro v .NET Standard 2.1**.
* Jádro (`src/CivDle.Core`) platí beze změny pravidel: data-oriented,
  deterministické, bez `UnityEngine`, testy xUnit.
* Unity strana (`unity/`): `CivDle.Logic` (bez UnityEngine) → `Art` →
  `World` / `UI` → `App`. Prezentace simulaci jen čte; GameObjecty jen pro
  to, co je vidět; pooly; žádné alokace za snímek; herní čísla nikdy
  v Inspectoru.
* Unity strana je C# 9; testy NUnit (Unity Test Framework).
* Po změně jádra: `tools\build\sync-unity-plugins.ps1` (nebo menu
  CivDle ▸ Přeložit jádro). Build: `tools\build\build.ps1`.
