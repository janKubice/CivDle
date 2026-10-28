# 02 — Cílová architektura v Unity

**Stav:** schváleno 4. 10. 2026. Rozhodnutí: **idiomatický přepis**
prezentace, **Unity 6000.5.1f1**, **UI Toolkit**, build pro **Windows x64**;
všechny otázky jsou uzavřené ([06 §3](06-testy-rizika-otazky.md#3-otázky-a-rozhodnutí)).

---

## 0. Rozhodnutí v kostce

| Téma | Rozhodnutí / doporučení | Proč |
|---|---|---|
| Přístup ✔ | **idiomatický Unity přepis všeho viditelného**; simulace (jádro) zůstává | herní logika je engine-agnostická, otestovaná (1 942 testů) a data-oriented — přesně jak chce `CLAUDE.md`; prezentace se staví „po unitovsku" |
| Verze Unity ✔ | **6000.5.1f1** | nejnovější nainstalovaná |
| Platforma ✔ | **Windows x64** (Steam Deck přes Proton) | jediný cíl build skriptu |
| UI ✔ | **UI Toolkit**: UXML + USS na obrazovku, C# controller, vlastní `LocLabel` | doporučené runtime UI Unity 6, editovatelné v UI Builderu |
| Render pipeline | **URP s 2D Rendererem**, **Linear** barevný prostor, **HDR** | `Light2D` (denní světlo), řazení podle osy Y, Bloom z emisivních oken |
| Svět | GameObjecty + `SpriteRenderer` z poolů, **Tilemap** pro silnice a dlaždicové překryvy, chunky terénu jako pečené sprity, **Shader Graph** pro vodu, mraky, mlhu, lávu | idiomatické nástroje Unity tam, kde sedí; žádný GameObject pro neviditelné |
| Částice a počasí | **ParticleSystem** (prefaby) | |
| Světlo | **Global Light 2D** = denní doba; okna a lampy jako emisivní sprity + Bloom; `Point Light 2D` jen pro pár velkých zdrojů u kamery | tisíce `Light2D` by výkon nevydržel |
| Text ve světě | **TextMeshPro** (součást `com.unity.ugui` v Unity 6), pool | jmenovky sídel, čtvrtí, „+2" |
| Kresba | procedurální malíři se přenesou do Unity, vyrábí `Texture2D` + `Sprite` do runtime atlasu | obsah je data-driven (vzhled budov z JSON, mody) — sprity musí vznikat za běhu |
| Jádro v Unity | **předkompilovaná DLL** (`netstandard2.1`) | Unity umí C# 9, jádro je C# 12 a jeho testy musí běžet dál |
| JSON | `System.Text.Json` jako NuGet DLL (ověřit ve F0); záloha Newtonsoft | jádro se nemusí přepisovat |
| Obsah | **zůstává v JSON** (ne ScriptableObjecty) | mody, fail-fast validace a testy obsahu stojí na JSON; ScriptableObjecty jen pro konfiguraci Unity strany (materiály, prefaby, katalogy UXML) |
| Vstup | **Input System**, `.inputactions` + generovaná C# třída | přemapování, gamepad |
| Audio | syntéza → `AudioClip`, prefaby `AudioSource`, `AudioMixer` | zvuk je syntéza z dat, assety nejsou |
| Steam | **Steamworks.NET** (Unity balíček, 2024.8.0) | |
| Data, mody, savy | `data/`/`mods/` v repu, build je kopíruje vedle exe; savy dál v `%APPDATA%\CivDle` | jeden zdroj pravdy, existující savy a nastavení bez migrace |

### Zamítnutá alternativa: věrný port

Vlastní dávkovač čtyřúhelníků místo `SpriteRenderer`, renderery přenesené
téměř beze změny do knihovny bez enginu (~44–63 člověkodnů). Zamítnuto
4. 10. 2026 ve prospěch idiomatického přepisu: hra má být „opravdová" Unity
hra, ladit se v editoru a dál růst s nástroji Unity. Cena: vzhled se ladí
znovu a většina testů render logiky se píše znovu.

---

## 1. Principy

Platí `CLAUDE.md` beze změny, přeloženo do Unity:

1. **Data-oriented jádro, OOP kolem.** Simulace = `CivDle.Core.dll`
   (struktury v plochých polích, deterministický tik). Unity strana jsou
   třídy s jednou zodpovědností; `MonoBehaviour` tam, kde je potřeba
   životní cyklus nebo místo ve scéně.
2. **Simulace nezná render.** Unity vrstva simulaci **čte**; zapisuje jen
   příkazy hráče přes veřejné metody `Simulation`. Žádný MonoBehaviour
   nedrží herní stav — jen jeho **zobrazení**.
3. **Nikdy nerenderovat miliony.** GameObjecty existují jen pro to, co je
   u kamery vidět (pooly s horním stropem podle detailu); z výšky pečené
   textury hustoty, ne objekty.
4. **Data-driven.** Herní obsah z JSON. Unity assety (prefaby, materiály,
   UXML) říkají **jak** to vypadá, nikdy **co** ve hře je.
5. **Žádné alokace za snímek** v prezentaci světa (pooly, znovupoužité
   seznamy, žádné LINQ v `Update`).
6. **DI bez singletonů.** Jeden kompoziční kořen (`GameBootstrap`),
   služby předávané dál; žádné `FindObjectOfType`, žádné `Instance`.
7. **Test + implementace + dokumentace pohromadě.**

---

## 2. Struktura repozitáře

```
Civdle/
├─ CivDle.sln                    Core, Logic, Art, testy, Balance (+ MonoGame)
├─ data/  mods/                  jediný zdroj pravdy pro obsah (beze změny)
├─ src/
│  ├─ CivDle.Core/               netstandard2.1 + net8.0 — simulace (beze změny)
│  ├─ CivDle.Logic/              netstandard2.1 + net8.0 — čistá logika prezentace, Rgba/RectI
│  ├─ CivDle.Art/                netstandard2.1 + net8.0 — procedurální kresba (SpriteCatalog)
│  ├─ Shared/Polyfills/          polyfilly pro netstandard2.1 (IsExternalInit)
│  └─ CivDle/                    MonoGame — reference (zůstává)
├─ tests/
│  ├─ CivDle.Core.Tests/         beze změny
│  ├─ CivDle.Art.Tests/          kresba + logika (xUnit), shoda spritů s MonoGame
│  └─ CivDle.Ui.Tests/           testy MonoGame verze (+ shoda Rgba s MonoGame Color)
├─ tools/
│  ├─ CivDle.Balance/
│  └─ build/                     build.ps1, *.cmd, sync pluginů, šablony Steamu (viz 05)
├─ unity/                        Unity projekt
│  ├─ Assets/CivDle/
│  │  ├─ Plugins/Core/           vygenerované DLL (Core, Logic, Art, STJ) — v .gitignore
│  │  ├─ Scripts/
│  │  │  ├─ World/               CivDle.World.asmdef
│  │  │  ├─ UI/                  CivDle.UI.asmdef
│  │  │  ├─ App/                 CivDle.App.asmdef
│  │  │  ├─ Tools/               CivDle.Tools.asmdef
│  │  │  └─ Editor/              CivDle.Editor.asmdef
│  │  ├─ Tests/EditMode/, Tests/PlayMode/
│  │  ├─ Scenes/                 Boot, Menu, Game, Galaxy
│  │  ├─ Prefabs/                pohledy (budova, strom, chodec…), částice, světla, popisky
│  │  ├─ Rendering/              URP asset, 2D Renderer, Volume profily, materiály, Shader Graphy
│  │  ├─ UI/                     UXML, USS, téma (.tss), PanelSettings, font asset
│  │  ├─ Audio/                  AudioMixer, prefaby zdrojů
│  │  ├─ Input/                  CivDle.inputactions (+ generovaná třída)
│  │  └─ Config/                 ScriptableObjecty Unity strany (katalogy, pooly, vrstvy)
│  ├─ Packages/manifest.json
│  └─ ProjectSettings/
└─ docs/unity/
```

`Library/`, `Temp/`, `Obj/`, `Logs/`, `UserSettings/`, `Build/` a
`Assets/CivDle/Plugins/*.dll` jdou do `.gitignore`. Serializace **Force
Text**, meta soubory commitované. Git LFS zatím není potřeba (binárních
assetů je minimum; fonty a pár textur se vejdou do běžného gitu).

---

## 3. Jádro v Unity

### 3.1 Multi-targeting a polyfilly

* `CivDle.Core.csproj` → `<TargetFrameworks>netstandard2.1;net8.0</TargetFrameworks>`.
  net8.0 pro testy, Balance a MonoGame verzi; netstandard2.1 pro Unity.
  `LangVersion` 12 zůstává (syntaxe se přeloží do IL, které Mono spustí).
* `src/CivDle.Core/Polyfills/` pod `#if NETSTANDARD2_1`, ručně psané:
  `IsExternalInit`, atributy pro `required` (pokud se používá),
  `IReadOnlySet<T>` (polyfill nebo náhrada v 11 místech).
* Přímé úpravy 5 míst: `.Order()`, `Random.Shared`, `Enum.GetValues<T>()`,
  `StringSplitOptions.TrimEntries` (viz [01 §3.1](01-audit.md#31-kompatibilita-jádra-s-unity)).
* Testy běží dál proti net8.0; build netstandard2.1 hlídá, že se do jádra
  nedostane API, které Unity nemá.

### 3.2 JSON

`System.Text.Json` (NuGet, 8.x) pro netstandard2.1. `dotnet publish -f
netstandard2.1` vydá DLL jádra se závislostmi; synchronizační skript je
zkopíruje do `Plugins/`. Spike ve F0 zjistí, které závislosti Unity už má
(`System.Memory`, `System.Buffers`…) a vynechají se. Scripting backend
**Mono** (reflexní serializace bez problémů; IL2CPP pro Windows není ani
nainstalované). Záloha: Newtonsoft (`com.unity.nuget.newtonsoft-json`),
přepis 11 souborů, 2–3 dny.

### 3.3 Jak se DLL dostane do Unity

* `tools/build/sync-unity-plugins.ps1` — `dotnet publish src/CivDle.Core
  -f netstandard2.1 -c Release` → `*.dll` + `*.pdb` do `Plugins/`.
* Build skript ho volá jako první krok; v editoru menu
  **CivDle ▸ Přeložit jádro**.
* Čerstvý klon: `tools/build/open-unity.cmd` (synchronizuje, pak otevře
  editor) — bez DLL by Unity projekt otevřelo v Safe Mode.
* PDB vedle DLL → krokování do jádra z Rideru/VS při ladění v Unity.

Proč ne zdrojáky jádra v Unity: Unity podporuje C# 9, jádro je C# 10–12
(55 000 řádků) a jeho xUnit testy běží v .NET. DLL překládá stejný .NET SDK,
kterým jdou testy — žádné dvě verze pravdy.

---

## 4. Knihovny a assembly

**Rozhodnuto 4. 10. 2026 (změna proti první verzi plánu):** čistá logika
prezentace a procedurální kresba nejsou Unity asmdefy, ale **.NET knihovny
vedle jádra** — stejný princip jako jádro (C# 12, `netstandard2.1` + `net8.0`,
xUnit, DLL do Unity přes `sync-unity-plugins.ps1`). Důvod: kresba (~7 700
řádků) se přenese jen přejmenováním typů, většina testů z `CivDle.Ui.Tests`
zůstane v xUnit a shodu nových spritů se starými ověří přímo test. Vykreslování
samotné zůstává idiomaticky v Unity.

| Knihovna / asmdef | Obsah | Závisí na |
|---|---|---|
| `CivDle.Logic` (.NET) | `Rgba`, `RectI`, `MathUtil` (sémantika MonoGame); čistá logika prezentace: formátovače, rozvržení HUD, vyhledávání, rozvržení grafu technologií, logika nástrojů (`MapTools`), průvodce, denní světlo, denní rytmus a „mozky" ambientního života, syntéza zvuku (`float[]`), prostorový mix, mapování vstupu, plánování focení | Core |
| `CivDle.Art` (.NET) | procedurální malíři (`PixelCanvas`, `SpriteCatalog`, `LookPainter`, `FaunaSprites`, terén, planety, šumy) → `SpriteImage` (pixely, okna, plochost) | Core, Logic |
| `CivDle.World` (asmdef) | `WorldPresenter` a pohledy (terén, silnice, budovy, dekorace, agenti, fauna, provoz, jevy, překryvy), kamera, osvětlení, počasí, částice, popisky, **runtime atlas** (`SpriteImage` → `Texture2D` + `Sprite`) | Core, Logic, Art |
| `CivDle.UI` (asmdef) | UI Toolkit: `ScreenStack`, obrazovky (UXML + controller), `LocLabel`, tooltipy, vlastní elementy (graf technologií, grafy, kruhová nabídka, minimapa) | Core, Logic, Art |
| `CivDle.App` (asmdef) | `GameBootstrap`, `GameServices`, `SimulationRunner`, nastavení grafiky, vstup, audio, Steam, cesty k datům, edice | všechno výše |
| `CivDle.Tools` (asmdef) | focení, kapsle, trailer, video, `--smoke`, `--perf` | App |
| `CivDle.Editor` (asmdef) | `BuildScript`, `CopyGameData`, `ProjectSetup`, galerie spritů | App, Tools |
| `CivDle.Tests.EditMode` / `.PlayMode` | testy Unity strany (NUnit, Unity Test Framework) | podle potřeby |

Knihovny bez enginu nesmí odkazovat `UnityEngine` (nemají ho kde vzít —
jsou to běžné .NET projekty). Unity strana je C# 9 (bez file-scoped
namespaces, kolekčních výrazů, primárních konstruktorů); nullable přes
`#nullable enable`.

---

## 5. Unity projekt

### 5.1 Nastavení

* **Unity 6000.5.1f1**, scripting backend **Mono**, API **.NET Standard 2.1**.
* **URP + 2D Renderer**, **Linear**, **HDR** zapnuté (Bloom z emisivních
  oken nad 1,0).
* Transparency Sort Mode **Custom Axis (0, 1, 0)** — objekty se řadí podle
  Y; budovy mají pivot na jižní hraně, takže věž s falešnou výškou zakryje
  to, co stojí za ní (dnešní „řazení od severu k jihu").
* **Run In Background** zapnuto (idle hra tiká i bez fokusu, MonoGame běží
  dál i v neaktivním okně), `Application.targetFrameRate = 60` (MonoGame
  má pevných 60 FPS), VSync podle nastavení.
* Resizable window, rozlišení z `GameSettings` (ne z Unity `PlayerPrefs`),
  splash screen vypnutý (Unity 6 Personal ho nevyžaduje), ikona z
  `src/CivDle/Icon.png`, product name **CivDle**, company **Star Software**
  (Unity log hráče pak leží v `%USERPROFILE%\AppData\LocalLow\Star Software\CivDle\Player.log`).

### 5.2 Balíčky

| Balíček | K čemu |
|---|---|
| `com.unity.render-pipelines.universal` | URP, 2D Renderer, `Light2D`, Volume |
| `com.unity.2d.sprite`, `com.unity.2d.tilemap` | sprity, Sprite Atlas, Tilemap |
| `com.unity.shadergraph` | materiály vody, mraků, mlhy, lávy, planet, tilt-shiftu |
| `com.unity.ugui` | TextMeshPro (popisky ve světě) |
| `com.unity.inputsystem` | vstup, gamepad, přemapování |
| `com.unity.test-framework` | EditMode/PlayMode testy |
| `com.rlabrecque.steamworks.net` (git URL, tag 2024.8.0) | Steam |
| *(záloha)* `com.unity.nuget.newtonsoft-json` | jen pokud neprojde STJ |

Vědomě ne: Addressables (assety se vyrábí za běhu), Unity Localization
(lokalizace je data-driven v jádru, s kontrolou úplnosti), DOTS/Entities
(simulace už data-oriented je), Cinemachine (2D kamera s vlastní logikou
přiblížení ke kurzoru), DOTween (pár vlastních tweenů stačí — „no balast").

### 5.3 Scény

| Scéna | Obsah |
|---|---|
| `Boot` | `GameBootstrap`: nastavení, obsah (fail-fast), služby (`DontDestroyOnLoad`), chybová obrazovka při rozbitých datech |
| `Menu` | hlavní menu (UI Toolkit) a živé město na pozadí (vlastní malá simulace + `WorldPresenter`) |
| `Game` | svět (`WorldPresenter`, kamera, světla, počasí), HUD a všechny herní obrazovky jako zásobník nad ním |
| `Galaxy` | mapa galaxie, přistání, přechod (warp); přepnutí světa = nové načtení `Game` s jinou simulací |

---

## 6. Kompoziční kořen a herní smyčka

```
GameBootstrap (Boot, DontDestroyOnLoad)
  ├─ CommandLine.Parse(Environment.GetCommandLineArgs())     --smoke, --perf, --capture…
  ├─ ContentPaths.Resolve()                                   data/, mods/, profil
  ├─ SettingsStore / ProfileStore (jádro) → GraphicsSettingsApplier
  ├─ ModCatalog.Discover + ContentLoader.LoadFrom (fail-fast → ErrorScreen)
  ├─ GalaxyContent, Localization, SaveStore
  ├─ SpriteCatalog (malíři → atlas → Sprite)                 může běžet po dávkách s ukazatelem
  ├─ AudioService (syntéza → AudioClip, mixer)
  ├─ InputService (generovaná třída akcí, přemapování z profilu)
  ├─ Platform: LocalPlatformServices → SteamPlatformServices.TryCreate
  └─ GameServices → předá se každé scéně (SceneContext)
Game
  ├─ SimulationRunner     Update: FixedStepLoop.Advance(Time.unscaledDeltaTime × rychlost) → Tick
  ├─ WorldInteraction     vstup → MapTools → příkazy simulace
  ├─ WorldPresenter       LateUpdate: synchronizace pohledů se simulací
  ├─ LightingController   Global Light 2D, Volume (Bloom, Color Adjustments) podle denní doby a období
  └─ ScreenStack (UI)     HUD + obrazovky
```

* Tik přes `FixedStepLoop` v `Update`, ne `FixedUpdate` — krok 10 Hz a strop
  5 tiků na snímek jsou dnešní, determinismus se nemění.
* `Time.unscaledDeltaTime`: rychlost hry řídí `GameSpeed`, ne `Time.timeScale`
  (ten zůstává 1, aby animace UI a částice nezamrzly v pauze).
* Ukončení: `Application.wantsToQuit` → uložit.

---

## 7. Svět

### 7.1 Souřadnice a měřítko

* **1 Unity jednotka = 1 dlaždice.** Dlaždice (x, y) jádra leží na
  `(x, −y)` — Y jádra roste „na jih" (dolů po obrazovce), Unity Y nahoru.
  Převod je na jednom místě (`TileSpace`).
* Sprity se kreslí v 32×32 (ikony 24×24) → `pixelsPerUnit` podle půdorysu
  (budova 1×1 = 32 PPU, terén 16 PPU na dlaždici).
* **Přesnost na nekonečné mapě:** `float` drží přesnost na úrovni pixelu
  zhruba do 10⁵ dlaždic od počátku. Dál je potřeba **plovoucí počátek**
  (posun kořene světa, když kamera odjede daleko). Implementuje se, až by
  hráč takovou vzdálenost reálně potkal (měřit ve F2), rozhraní `TileSpace`
  s tím počítá od začátku.

### 7.2 `WorldPresenter` — jak se simulace promítne do scény

Jeden MonoBehaviour v `LateUpdate`, rozdělený na **synchronizátory**
(obyčejné třídy, každá jedna zodpovědnost):

| Synchronizátor | Zdroj v jádru | Unity |
|---|---|---|
| `TerrainChunkSync` | `ITerrain`, přepisy biomů, `TerrainRevision`, období | chunky 32×32 dlaždic: pečený `Texture2D` (malíř terénu) + `SpriteRenderer` z poolu; pečení s rozpočtem na snímek, aby odhalování mapy neškubalo |
| `RoadSync` | silnice, éra (povrch) | **Tilemap** se silnicemi; vlastní `RoadTile : TileBase` volí sprite podle sousedů a povrchu éry |
| `BuildingSync` | `BuildingsIn(meze kamery)`, `BuildingRevision`, stav budov | **hotové budovy upečené po řádcích dlaždic** (`BuildingRows`: síť těl řazená podle jižní hrany + síť stínů, přepeče se jen čtverec, jehož otisk se změnil); **pohyblivé** (staveniště, balon, velké dílo) jako pool `BuildingView` s klíčem = dlaždice počátku (index se při bourání přečíslovává); obojí kreslí týž `BuildingPainter` |
| `DecorationSync` | hash terénu (dekorace nejsou entity) | pool `SpriteRenderer` u kamery, strop podle `DetailLevel`, na obsazených dlaždicích se nekreslí |
| `HarvestableSync` | uzly surovin, `NodeLedger` | stromy a kameny s animací kácení (Animator nebo vlastní tween), pád stromu + částice |
| `AmbientLifeSync` | `Logic`: chodci, stáda, provoz, letadla, karavany | pooly pohledů, pohyb počítají „mozky" v `Logic` |
| `OverlaySync` | zóny, hrdla, proud a sítě, podmoří, znečištění, mlha války | Tilemapy s barevnými dlaždicemi (zóny, hrdla), hrubé mřížky jako textury s bilineárním filtrem (znečištění, mlha války, sítě) |
| `HazardSync` | jevy světů (bouře, erupce, příliv, flóra, vztlak) | překryvové textury po chuncích + Shader Graph (láva žhne, příliv, pulzující flóra), kopečky písku/sněhu na budovách |
| `LabelSync` | sídla, čtvrti, cizí města | pool TextMeshPro, velikost podle hodnosti, skrývání z výšky |
| `AggregateViewSync` | `DensityMap` (pečení hustoty, doplňky) | z výšky místo objektů pečené chunky hustoty (den/noc), přepínání podle zoomu |

Pravidla synchronizace:

* **Jen viditelné.** Každý synchronizátor se ptá na meze kamery (+ okraj)
  a vrací pohledy mimo zpátky do poolu.
* **Jen změny.** Pohled si drží otisk stavu (sprite, tint, příznaky) a
  vlastnosti `SpriteRendereru` nastavuje jen při změně.
* **Revize jádra** (`BuildingRevision`, `TerrainRevision`, …) říkají,
  kdy přestavět víc než viditelný výřez.
* **Strop poolů** z `DetailLevel` (nastavení kvality) — stejné prahy jako dnes.

### 7.3 Kamera a LOD

`CameraController` (MonoBehaviour) nad čistou logikou kamery (pozice,
zoom ke kurzoru, třes, `ScreenToWorld`, viditelné meze). Ortografická kamera,
plynulý zoom (bez Pixel Perfect Camera — ta vynucuje celočíselné měřítko).
`WorldLodController` přepíná kořeny „detail" a „agregát" podle prahu zoomu
(`CityScaleRenderer.ThresholdZoom` dnes) a zapíná/vypíná landmarky, faunu,
chodce podle `DetailLevel`.

### 7.4 Řazení (Sorting Layers)

`Ground` (terén, stopa sítí, zpevněná zem) → `GroundOverlay` (zóny, sítě,
podmoří, čtvrti) → `Roads` → `Shadows` (měkké stíny a odrazy ve vodě —
pod všemi objekty, aby stín nepadal na sousední střechy) → `Objects`
(budovy, stromy, chodci, fauna, řazeno podle Y) → `Air` (ptáci, letadla,
balony, UFO) → `Weather` (stíny mraků, déšť, mraky nad městem) → `Lights`
(emisivní okna a lampy) → `WorldUI` (popisky, duchové nástrojů, ukazatel
průvodce).

Budova (a cokoli složeného z víc dílů) je `SortingGroup` na jižní hraně
půdorysu, takže se řadí jako celek. Pořadí vrstev drží
`ProjectSetup.SortingLayers` — nastavení projektu ho vynucuje, ne jen
doplňuje chybějící.

**Alfa:** kresba (`PixelCanvas`) ukládá poloprůhledné pixely
předvynásobeně jako MonoGame; sprite materiály Unity míchají s přímou
alfou. Převod je na jednom místě (`RuntimeTextures.ToStraight`, používá ho
terén, atlas i galerie) a průsvitné barvy rendererů se píšou jako
`WorldDraw.Faded` (MonoGame `barva * krytí`).

### 7.5 Světlo, den a noc

| Dnes | Unity |
|---|---|
| denní světlo jako násobení scény barvou | **Global Light 2D**: barva a intenzita z `DayNightCycle.LightColor` (logika přenesená do `Logic`/`World`) |
| bloom bez shaderu | URP **Bloom** (HDR): svítí emisivní okna, lampy, láva, ohňostroj |
| noční okna (zaznamenaná v kresbě `PixelCanvas.Window`) | maska oken jako druhý sprite budovy, materiál *Sprite-Unlit* aditivně, jas = noční faktor (+ mírné blikání) |
| zář ohňů, lávy, majáku | `Point Light 2D` z poolu, strop počtu, jen u kamery |
| stíny budov (měkká skvrna, falešná výška) | dceřiný `SpriteRenderer` se stínem, nakloněný podle slunce |
| sníh na střechách (silueta, horní třetina) | dceřiný sprite ze siluety (maska se peče líně jako dnes) |
| viněta, zlatá hodina | URP **Vignette**, **Color Adjustments** (nádech podle atmosféry světa) |
| tilt-shift ve fotorežimu | vlastní **Full Screen Pass** (Shader Graph Fullscreen), jen ve fotorežimu |

> **Stav (kontrolní bod A, 6. 10. 2026):** `LightingController` (World) drží
> globální `Light2D` a běhový `Volume` s Bloom a Vignette; herní scéna i menu
> ho srovnají s denní dobou každý snímek. Terén, budovy i sítě kreslí výchozí
> lit materiál 2D rendereru, takže je globální světlo násobí jako MonoGame;
> záře (aditivní shader) a UI světlo neovlivní. **Past:** Light2D násobí
> barvou v lineárním prostoru tak, jak ji dostane — gama barvu z
> `DayNightCycle` je nutné převést (`Color.linear`), jinak noc vyjde na 75 %
> jasu místo 56 % (`LightingProbeTests`). Bloom: síla z `BloomStrength`
> × 3, práh 0,8 — první nastavení ke schválení.

### 7.6 Atmosféra a pohyb

* **Mraky nad městem, stíny mraků, mlha v nížinách, pergamen z výšky,
  paprsky, polární záře** → velké čtyřúhelníky s Shader Graph materiály nad
  pečeným šumem (`CloudNoise`), posun podle **jednoho** větru (`AmbientWind`).
* **Voda** → maska vody v chunku terénu + Shader Graph (odlesky, pěna,
  čára přílivu); **oblačný oceán** Nebes → vrstvy s paralaxou.
* **Částice** → `ParticleSystem` prefaby z poolu: třísky a listí při kácení,
  prach staveb, jiskry výroby (pulz města), ohňostroj, laser, festival,
  plátky/listí/sníh podle období, částice atmosféry světa (písek, popel,
  spory), počasí (déšť, sníh, písečná bouře) přilepené ke kameře.
* **Ambientní život** (chodci s cílem a denním rytmem, stáda a plachá zvěř,
  provoz, letadla, trh po karavaně, vyšlapané stezky) — chování se přenese
  do `Logic` (mozky), Unity jen hýbe sprity.

### 7.7 Kresba a atlas

* Malíři (`PixelCanvas` → `SpriteImage`) se nejdřív přenesou do `CivDle.Art`
  s algoritmy beze změny (ověří se bit po bitu proti MonoGame) a teprve
  pak se ve fázi F4b udělají **lepší** — stále pixel art (rozhodnuto),
  zlepšují se společné nástroje malířů a `LookPainter`.
* `SpriteCatalog` při startu namaluje všechno, co obsah potřebuje (ikony,
  budovy podle `look`, fauna, objekty, agenti), zabalí do **runtime atlasu**
  (stránky 2048×2048, okraj 1 px) a vytvoří `Sprite.Create` pro každé ID.
  Sprity z modů (PNG) přebijí procedurální jako dnes; obsah kolonie se
  domaluje při přepnutí světa.
* **Editor:** okno *CivDle ▸ Galerie spritů* vykreslí všechny sprity a
  vzhledy (náhrada `LOOK_PREVIEW_DIR`) a umí je exportovat do PNG — pro
  kontrolu i pro případné ruční přemalování v budoucnu.

---

## 8. UI — UI Toolkit

* **UXML + USS na obrazovku** (`UI/Screens/<Jmeno>.uxml`), C# controller
  (`<Jmeno>Screen`) jen naváže data a akce. Statická struktura se kreslí
  v UI Builderu, dynamické seznamy (budovy, technologie, suroviny) generuje
  controller ze šablon (`VisualTreeAsset`).
* **Téma:** `.tss` + USS proměnné z `UiPalette` (akcent, panely, dobré/špatné…),
  společné třídy (`.panel`, `.button-primary`, `.chip`, `.badge`); svislý
  přechod panelů jako `background-image`.
* **Lokalizace v UXML:** vlastní `[UxmlElement] LocLabel` / `LocButton`
  s atributem `key` (`<civ:LocLabel key="menu.continue"/>`); při změně
  jazyka se obnoví všechny. Texty dál z `Localization` jádra.
* **`ScreenStack`** (obdoba `ScreenManager`): overlay se přidá nad předchozí,
  ne-overlay ho skryje, vstup jen do vrchní. Katalog obrazovek
  (ScriptableObject) drží odkazy na UXML.
* **Tooltipy:** `TooltipManipulator` (prodleva 260 ms, posun 16/18 px,
  barevné řádky přes rich text) — runtime UI Toolkit je sám nezobrazuje.
* **Vlastní elementy** (`generateVisualContent` / `Painter2D`): graf
  technologií (nad `TechGraphLayout`), spojnicové grafy, kruhová nabídka,
  minimapa (`Image` s texturou pečenou z mapy), ukazatele průběhu.
* **HUD**: pruh surovin, souhrn, stavební menu, nástroje, cíle, toasty,
  bannery, oslava milníku. Čísla se nastavují jen při změně (otisk), ne
  každý snímek; runtime data binding Unity 6 se použije tam, kde zjednoduší
  formuláře (nastavení).
* Vstup do světa jen když kurzor není nad UI (`panel.Pick`).
* Měřítko UI = `GameSettings.UiScaleFor(výška okna)` přes `PanelSettings`.
* **Font:** Noto Sans (OFL, rozhodnuto) jako `FontAsset` pro UI Toolkit
  i TextMeshPro — latinka včetně češtiny, polštiny, němčiny a španělštiny;
  soubor licence `OFL.txt` vedle fontu v repu.

`GameplayScreen` (5 908 řádků) se nepřevádí jako celek — rozpadl se na
(stav F3, viz [03](03-mapa-portu.md)):

* **logiku HUD bez enginu** (`CivDle.Logic.Ui.Hud`): texty a barvy řádků
  (`HudText`), bubliny surovin (`ResourceTooltip`), přírůstky a plné sklady
  (`ResourceRates`), řádek guvernéra, proužek nástrojů (`ToolStatus`),
  stavební katalog (`BuildCatalog`), která tlačítka patří do HUD
  (`HudButtons`), panel cílů (`Objectives`), zprávy, nápisy a oslavy
  (`ToastFeed`, `MomentBanner`, `Celebration`), bublina dlaždice
  (`TileHover`) a obrázek minimapy (`MinimapImage`) — vše testované v
  `CivDle.Art.Tests`;
* **`HudController`** (`CivDle.UI.Hud`, šablona `Hud.uxml` + `hud.uss`)
  s pohledy `ResourceBarView`, `WorldInfoView`, `BuildMenuView`,
  `ToolBarView`, `ScreenButtonsView`, `ObjectivesView`, `ToastsView`,
  `BannersView`, `MinimapView`, `LegendsView`, `HoverView`; přepínače
  překryvů (`OverlayToggles`), odbočky do obrazovek (`HudScreens`),
  oznámení ze simulace (`GameNotifications`) a zápisy do profilu
  (`ProfileSync`);
* **`WorldInteraction`** (App): Escape, zkratky, kamera, nástroje, klik do
  mapy; **`InteractionSync`** (World): duchové nástrojů a průvodce ve světě
  (malíři `ToolGhostPainter` a `GuidePainter` v `CivDle.Art`);
* **`GameScene`** (App) to skládá: tik podle `GameSpeed`, obrazovka nad
  hrou hru zastaví (jako MonoGame, kde tikala jen vrchní obrazovka),
  ředitel obsahu, průvodce, úvodní nálet, autosave.

Efekty (`JuiceController`: třísky, „+2", ohňostroj) a fotorežim s
tilt-shiftem přijdou ve F4.

---

## 9. Vstup, audio, Steam

### 9.1 Vstup

* `CivDle.inputactions` (mapy *Camera*, *World*, *Shortcuts* se 16
  `GameAction`), generovaná C# třída, schémata klávesnice+myš a gamepad.
* Přemapování: `PerformInteractiveRebinding` na obrazovce Ovládání,
  uložení přepsání do `PlayerProfile.KeyBindings`. Staré profily mají
  **jména kláves MonoGame** (`Up`, `OemTilde`…) → jednorázový převod na
  Unity, aby hráčům zůstalo jejich nastavení (test).
* Klik vs. tažení, kolečko po zářezech, zoom ke kurzoru → `InputTracker`
  v `Logic`; čtení zařízení v `App`.
* Gamepad / Steam Deck (přes Proton): pravý stick = kurzor (virtuální myš),
  A = klik, spouště = zoom, navigace v UI Toolkit; `GamePadMap` (mrtvá zóna,
  rychlost) zůstává v `Logic`.
* Schránka (šablony): `GUIUtility.systemCopyBuffer`.

### 9.2 Audio

* Syntéza v `Logic` (`float[]`, 22 050 Hz) → `AudioClip.Create` + `SetData`
  při startu (zvony až po naladění z `carillon.json`, kulisy z `ambience.json`).
* `AudioMixer` (Master / Music / Ambience / SFX), prefaby `AudioSource`
  z poolu pro jednorázové zvuky (náhodný pitch), smyčky s prolínáním pro
  hudbu a kulisu, hlasitost z nastavení.
* Prostorový mix (`SpatialMix`: jeden hlas na druh zdroje podle vzdálenosti
  od kamery) → hlasitost + `panStereo` 2D zdrojů.
* Bez zvukového zařízení se audio tiše vypne (pravidlo zůstává).

### 9.3 Steam

* Steamworks.NET (Unity balíček) — nativní knihovna pro Windows se přibalí sama.
* `SteamPlatformServices`, `SteamFriendsSource`, `SteamWorkshopUpload`
  (`App/Platform`) jsou převody z MonoGame; UI zná jen `IPlatformServices`
  a `IWorkshopUpload`. Avatary přátel jsou sprity knihovny (`friend.<i>`),
  ne zvláštní `Texture2D` — atlas je složí s ostatními.
* `SteamAPI.RunCallbacks()` každý snímek (`GameBootstrap.Update`).
* Steam se zapíná před načtením obsahu, aby se načetly mody z Workshopu.
* App ID: plná hra **5045220**, demo **5262680** (podle define `DEMO`);
  `steam_appid.txt` jen v editoru a Development buildu.
* V režimech nástrojů a v dávkovém režimu (testy) se Steam nezapíná.

---

## 10. Data, mody a cesty

| Prostředí | `data/` | `mods/` |
|---|---|---|
| Editor | `<repo>/data` (`Application.dataPath/../../data`) | `<repo>/mods` |
| Player (Windows) | `<složka exe>/data` | `<složka exe>/mods` (+ Workshop) |

Build (`IPostprocessBuildWithReport`) zkopíruje `data/` (a v plné hře
`mods/`) vedle `CivDle.exe` — stejné rozložení jako dnešní `dist/`, takže
`mods/README.md` platí dál. V editoru se čte rovnou z repa: změna JSON =
nové spuštění Play, žádná kopie.

---

## 11. Ukládání, nastavení, edice, diagnostika

* **Profil** dál `Environment.GetFolderPath(ApplicationData)/CivDle`
  (`%APPDATA%\CivDle`), ne `Application.persistentDataPath` — existující
  savy, nastavení i Steam Cloud zůstanou, kde jsou.
* **Save** (v17) beze změny — dělá ho jádro.
* **Grafika** z `GameSettings`: `Screen.SetResolution`, `FullScreenMode`
  (Windowed / FullScreenWindow = borderless / ExclusiveFullScreen),
  `vSyncCount`, detail → stropy poolů + kvalita URP, stíny → stíny budov.
* **Demo**: define `DEMO` přes `BuildPlayerOptions.extraScriptingDefines`,
  `Edition.IsDemo`, `content.EnableDemoEdition()`; demo nenačítá mody.
* **Chyby při startu**: rozbitá data v `Boot` → chybová obrazovka (souhrn,
  rada z `StartupDiagnosis`, cesta ke `crash.log`, tlačítko Konec);
  v automatických režimech stderr + `Application.Quit(1)`. Ostatní pády
  zachytí Unity (`Player.log`, crash handler). Problém MonoGame s OpenGL 1.1
  odpadá — Unity na Windows jede na D3D11/12.

---

## 12. Nástroje

* Přepínače `--capture` (+ `--druha`), `--capsules`, `--trailer`
  (+ `--nahled`), `--smoke`, `--perf` zůstávají (`Environment.GetCommandLineArgs()`).
* Snímky: kamera → `RenderTexture` (1920×1080, 4K pro video) →
  `AsyncGPUReadback` → `ImageConversion.EncodeToPNG`. Video dál jako PNG
  sekvence + vypsaný příkaz pro ffmpeg (žádný kodek navíc).
* V editoru navíc může natáčet **Unity Recorder** (jen editor, pro rychlé
  záběry) — hráčské nástroje ale musí jít i v hotovém buildu.
* Ladicí menu (Ctrl+Shift+D), cheat režim, editor modů a spritů, Workshop
  upload → obrazovky UI Toolkit.

---

## 13. Konvence

* Namespace `CivDle.<Assembly>.<Složka>`; PascalCase / `_camelCase`.
* MonoBehaviour je tenký: životní cyklus a odkazy na assety; logika
  v obyčejných třídách s konstruktorovými závislostmi.
* `[SerializeField]` jen pro odkazy na Unity assety a pro vizuální ladění
  (barvy materiálů, velikosti poolů). **Herní čísla nikdy** — ta jsou v JSON.
* XML doc komentáře, README v každé složce skriptů (vrstva, zodpovědnost).
* Žádné alokace za snímek ve světě a v HUD (PlayMode test alokací).

## 14. Co se vědomě nedělá

* Simulace se nepřepisuje do MonoBehaviourů ani do ECS.
* Obsah se nepřevádí do ScriptableObjectů (mody, validace, testy).
* Žádné nové herní funkce ani změny dat a formátu savu během převodu;
  chyby jádra nalezené cestou se opraví zvlášť, s testem.
* Žádný `Light2D` na okno nebo budovu, žádný GameObject pro objekt mimo
  obraz, žádná fyzika ani kolidéry.
