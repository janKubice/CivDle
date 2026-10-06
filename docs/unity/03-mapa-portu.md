# 03 — Mapa převodu: co kam patří

**Stav:** schváleno 4. 10. 2026. Navazuje na [02](02-architektura.md)
(idiomatický přepis prezentace, jádro jako DLL).

Dokument říká o **každém** souboru herní vrstvy (`src/CivDle`, 227 souborů),
kam se přesune a jakou podobu dostane v Unity. Jádro (`src/CivDle.Core`) se
nepřevádí — jen se přeloží pro `netstandard2.1`.

## Značky cílů

| Značka | Kam | Co se děje s kódem |
|---|---|---|
| **L** | `src/CivDle.Logic` (.NET knihovna) | přenos logiky beze změny chování; `Color` → `Rgba`, `Rectangle` → `RectI`, `Vector2` → `System.Numerics`; C# 12 a xUnit testy zůstávají |
| **A** | `src/CivDle.Art` (.NET knihovna) | procedurální kresba; algoritmy beze změny (ověřeno bit po bitu), výstup `SpriteImage` → v Unity `Texture2D`/`Sprite` |
| **W** | `CivDle.World` | **nová podoba**: synchronizátor + prefab pohledu (`SpriteRenderer`, Tilemap, TextMeshPro) |
| **FX** | Unity nástroj | `ParticleSystem`, Shader Graph materiál, `Light2D`, URP Volume, `LineRenderer` |
| **UI** | `CivDle.UI` | UXML + USS + controller; texty, stav a reakce zachovány |
| **App** | `CivDle.App` | kompoziční kořen, vstup, audio, Steam, nastavení |
| **T** | `CivDle.Tools` | focení, video, smoke, perf |
| **E** | `CivDle.Editor` | editorový nástroj |
| **✗** | odpadá | Unity to řeší samo |

---

## 1. Převod API

### 1.1 Smyčka a okno

| MonoGame | Unity |
|---|---|
| `Game.Run`, `Update/Draw(GameTime)` | `MonoBehaviour.Update` / `LateUpdate`, `Time.unscaledDeltaTime` |
| `IsFixedTimeStep` (60 FPS) | `Application.targetFrameRate = 60` |
| `GraphicsDeviceManager` | `Screen.SetResolution`, `FullScreenMode`, `QualitySettings.vSyncCount` |
| `Window.Title`, resizable, ikona | Player Settings |
| `Game.Exiting`, `Exit()` | `Application.wantsToQuit`, `Application.Quit(kód)` |
| `AppContext.BaseDirectory` | `ContentPaths` (editor: repo, player: složka exe) |
| zásobník `IScreen` | scény (`Boot`, `Menu`, `Game`, `Galaxy`) + `ScreenStack` v UI Toolkit |

### 1.2 Kreslení

| MonoGame (immediate mode) | Unity (scéna) |
|---|---|
| `SpriteBatch.Draw` budovy, stromu, chodce | `SpriteRenderer` na pohledu z poolu; pozice z jádra v `LateUpdate` |
| kreslení dlaždic silnic/zón/hrdel | `Tilemap` + vlastní `TileBase` |
| pečený chunk terénu (`Texture2D` + `SetData`) | `Texture2D` + `Sprite.Create` na `SpriteRenderer` chunku |
| vlastní pool částic | `ParticleSystem` prefab |
| průsvitný obdélník přes obraz (mlha, mraky, paprsky) | čtyřúhelník se Shader Graph materiálem |
| `RenderTarget2D` + složení scény | URP: Global Light 2D, Bloom, Vignette, Color Adjustments, Full Screen Pass |
| aditivní sprite okna | emisivní sprite (*Sprite-Unlit*, aditivní) + Bloom |
| `DrawString` ve světě | TextMeshPro |
| řazení od severu k jihu | Transparency Sort Mode *Custom Axis (0,1,0)*, pivot na jižní hraně |
| `SamplerState.PointClamp` | `FilterMode.Point` na runtime texturách |
| `Texture2D.SaveAsPng` | `AsyncGPUReadback` + `ImageConversion.EncodeToPNG` |

### 1.3 Ostatní

| MonoGame / knihovna | Unity |
|---|---|
| `Keyboard`, `Mouse`, `GamePad` | Input System (`.inputactions`, generovaná třída) |
| `Keys` v profilu | `Key` + jednorázový převod jmen |
| `SoundEffect` z PCM, `SoundEffectInstance` | `AudioClip.Create` + `SetData`, `AudioSource`, `AudioMixer` |
| `SoundEffect.MasterVolume` | skupina Master v mixeru |
| Myra (`Desktop`, widgety, tooltipy) | UI Toolkit (UXML, USS, `TooltipManipulator`) |
| FontStashSharp | `FontAsset` (UI Toolkit) + TMP font asset |
| Steamworks.NET (NuGet) | Steamworks.NET (Unity balíček) |
| `-p:GameEdition=Demo` → `DEMO` | `extraScriptingDefines` → `DEMO` |

---

## 2. Soubory herní vrstvy

### 2.1 Kořen

| Soubor | Řádků | Cíl | Podoba v Unity |
|---|---:|---|---|
| `Program.cs` | 150 | **App** + **L** | `GameBootstrap` (scéna Boot); parsování přepínačů `CommandLine` (L) |
| `CivDleGame.cs` | 422 | **App** | `GameBootstrap`, `GameServices`, `GraphicsSettingsApplier` |
| `Edition.cs` | 35 | **App** | beze změny, define `DEMO` |
| `StartupAlert.cs` | 61 | **UI** | `ErrorScreen` v Boot (místo Win32 okna) |
| `StartupConsole.cs` | 49 | **✗** | stderr + `Player.log` |
| `StartupDiagnosis.cs` | 75 | **L** | katalog rad + chyby Unity (data vedle exe, grafika) |

### 2.2 Audio

| Soubor | Řádků | Cíl | Podoba v Unity |
|---|---:|---|---|
| `GameSounds.cs` | 221 | **L** + **App** | syntéza → L; `AudioService` přehrává přes pool `AudioSource` |
| `AmbientMusic.cs` | 105 | **L** + **App** | syntéza padu → L; smyčka ve skupině Music |
| `AmbientSoundscape.cs` | 228 | **L** + **App** | syntéza a výběr kulisy → L; prolínání ve skupině Ambience |
| `SpatialSoundscape.cs` | 222 | **L** + **App** | výběr hlasů → L; 2D zdroje s `panStereo` |
| `SpatialMix.cs` | 114 | **L** | beze změny |
| `CarillonPlayer.cs` | 109 | **L** | beze změny |

### 2.3 Vstup

| Soubor | Řádků | Cíl | Podoba v Unity |
|---|---:|---|---|
| `GameAction.cs` | 63 | **L** | beze změny (+ odpovídající akce v `.inputactions`) |
| `KeyMap.cs` | 165 | **L** + **App** | výchozí rozložení a převod jmen MonoGame → Unity (L); přemapování přes Input System (App) |
| `GamePadMap.cs` | 99 | **L** | nad vlastní `PadState` |
| `InputManager.cs` | 191 | **L** + **App** | `InputTracker` (klik vs. tažení, kolečko) → L; `InputService` čte zařízení |

### 2.4 Platforma

| Soubor | Řádků | Cíl | Podoba v Unity |
|---|---:|---|---|
| `SteamPlatformServices.cs` | 215 | **App** | téměř beze změny |
| `SteamFriendsSource.cs` | 120 | **App** | téměř beze změny |
| `WorkshopUpload.cs` | 258 | **App** | téměř beze změny |
| `FriendRoster.cs` | 107 | **App** | avatary → `Texture2D` |
| `SteamAppId.cs` | 18 | **App** | beze změny |
| `Clipboard.cs` | 92 | **App** | `GUIUtility.systemCopyBuffer` |

### 2.5 Focení a nástroje

| Cíl | Soubory |
|---|---|
| **L** (plánování, scény, čísla) | `CameraTake` 137, `CapsuleSpec` 41, `CaptureFormat` 73, `CheatMode` 102, `CityFixture` 601, `CityShowcaseShot` 175, `ITrailerShot` 24, `ShowcaseTown` 409, `SpriteParadeShot` 270, `StoreShot` 97, `TownPlan` 55, `TownPlanner` 465, `VideoTiming` 59 |
| **T** (render do `RenderTexture`, PNG, řízení běhu) | `CaptureDirector` 264, `CapsuleDirector` 171, `ChroniclePage` 224 (stránka jako UXML vyrenderované do textury), `FrameSequence` 79, `PerfRun` 109, `ShareCard` 171, `SmokeRun` 891 (+ PlayMode test), `TrailerCanvas` 150, `TrailerDirector` 130, `VideoRender` 165, `WorldScene` 187 (sada vrstev pro fotky → konfigurace kamery a vrstev) |

### 2.6 Render → svět (`Rendering/`)

| Soubor | Řádků | Cíl | Podoba v Unity |
|---|---:|---|---|
| `TerrainRenderer.cs` | 364 | **W** | `TerrainChunkSync`: pool chunků, pečení s rozpočtem, přepečení při revizi/období |
| `TerrainPainter.cs` | 401 | **A** | beze změny (biomy, dithering, pěna, hloubka, stínování sklonu) |
| `WaterRenderer.cs` | 106 | **FX** | maska vody v chunku + Shader Graph (odlesky) |
| `RoadRenderer.cs` | 422 | **W** | `RoadSync` → Tilemap + `RoadTile` (sousedé, povrch podle éry, křižovatky) |
| `BuildingRenderer.cs` | 1 039 | **W** | `BuildingSync` + prefab `BuildingView` (tělo, stín, sníh, okna, staveniště, jeřáb, lešení, balon, velké dílo, odraz ve vodě) |
| `BuildingVariation.cs` | 118 | **L** | zrcadlení a odstín z hashe |
| `ProsperityLook.cs` | 84 | **L** | |
| `DecorationRenderer.cs` | 258 | **W** | `DecorationSync`, pool sprite u kamery |
| `HarvestableRenderer.cs` | 323 | **W** | `HarvestableSync`, animace kácení, pád + částice |
| `LandmarkRenderer.cs` | 118 | **W** | pool, jen zblízka |
| `PoiRenderer.cs`, `DiscoveryRenderer.cs` | 160, 65 | **W** | pool značek |
| `NpcCityRenderer.cs` | 235 | **W** | pool + TMP jmenovky |
| `DistrictRenderer.cs` | 234 | **W** | nádech čtvrtí jako Tilemap/překryv + TMP cedule |
| `CityScaleRenderer.cs` | 157 | **W** | `AggregateViewSync` + jmenovky z výšky |
| `DensityMap.cs`, `BakeExtras.cs` | 471, 233 | **A** + **W** | pečení hustoty (den/noc, čtvrti, stíny, tahy) beze změny; zobrazení v `AggregateViewSync` |
| `MinimapRenderer.cs` | 197 | **A** + **UI** | pečení → `Image` v HUD |
| `ZoneRenderer.cs` | 85 | **W** | Tilemap překryv |
| `StallOverlayRenderer.cs` | 229 | **W** | Tilemap/ikony hrdel |
| `PowerOverlayRenderer.cs`, `SubseaRenderer.cs`, `NetworkGroundRenderer.cs` | 140, 102, 221 | **W** + **FX** | překryvové textury po chuncích + materiál (dosah, stopa sítě na zemi) |
| `UrbanGroundRenderer.cs` | 193 | **W** | překryv zpevněné země |
| `PollutionRenderer.cs`, `FogRenderer.cs` | 95, 83 | **W** + **FX** | hrubá mřížka → textura s bilineárním filtrem |
| `WornPathRenderer.cs` | 113 | **W** | textura stezek z `FootfallMap` (L) |
| `HazardRenderer.cs` | 493 | **W** | `HazardSync`: pás bouře, kopečky písku/sněhu, zasažené budovy |
| `LavaRenderer.cs` | 171 | **W** + **FX** | Shader Graph (žhnutí, kůra) + `Point Light 2D` u kamery |
| `TideRenderer.cs` | 165 | **FX** | čára přílivu v materiálu vody |
| `FloraRenderer.cs` | 163 | **W** + **FX** | překryv flóry, pulzování v materiálu |
| `CloudSeaRenderer.cs` | 227 | **FX** | vrstvy oblačného oceánu s paralaxou |
| `CloudLayerRenderer.cs`, `CloudShadowRenderer.cs` | 105, 129 | **FX** | čtyřúhelníky nad šumem, posun větrem |
| `CloudNoise.cs` | 128 | **A** | pečený šum |
| `ValleyMistRenderer.cs` | 261 | **A** + **FX** | pečená maska nížin + materiál |
| `ParchmentOverlay.cs` | 135 | **FX** | materiál z výšky |
| `GodRayRenderer.cs` | 114 | **FX** | materiál paprsků za soumraku |
| `AtmosphereLayer.cs` | 93 | **FX** | částice atmosféry (`ParticleSystem`), polární záře (materiál) |
| `WeatherRenderer.cs` | 150 | **FX** | `ParticleSystem` u kamery + váha Volume |
| `LightsRenderer.cs` | 291 | **W** | emisivní okna (maska z `PixelCanvas.Window`) a lampy |
| `DayNightCycle.cs` | 311 | **L** + **W** | barvy světla, bloom, noc/soumrak (L); `LightingController` (Global Light 2D, Volume) |
| `SceneLight.cs`, `SeasonGround.cs`, `AmbientWind.cs`, `DetailLevel.cs` | 119, 51, 70, 201 | **L** | beze změny chování |
| `SceneComposer.cs` | 264 | **✗** → **FX** | URP Volume (Bloom, Color Adjustments) + Global Light 2D |
| `TiltShift.cs` / `TiltShiftOptions.cs` | 257 / 59 | **FX** / **L** | Full Screen Pass ve fotorežimu |
| `VignetteRenderer.cs` | 48 | **FX** | URP Vignette |
| `SoftShadow.cs` | 74 | **A** | sprite stínu |
| `Camera2D.cs` | 137 | **L** + **W** | logika kamery (L), `CameraController` |
| `ColorExtensions.cs` | 10 | **✗** | |
| `PlanetRenderer.cs` | 300 | **A** + **FX** | pečení povrchu z mapy světa (A), koule s terminátorem a světly měst v Shader Graph (scéna Galaxy) |
| `CaravanSystem.cs` / `CaravanRun.cs` | 250 / 140 | **W** / **L** | pohledy karavan / trasa |
| `GoldenSpawnSystem.cs` | 207 | **L** + **W** | rozhodování (L), třpyt a klik (W) |
| `FestivalRenderer.cs`, `MarketRenderer.cs` | 268, 100 | **W** + **FX** | sprity stánků + částice |
| `FrontierRenderer.cs` | 151 | **W** | útočníci a poškození |
| `GuideRenderer.cs` | 145 | **W** | ukazatel průvodce ve vrstvě `WorldUI` |
| `HistoryPlayback.cs` | 193 | **W** | přehrávání časosběru |
| `RaftRenderer.cs`, `UfoRenderer.cs`, `BubbleSystem.cs` | 64, 85, 163 | **W** / **FX** | vory, UFO; bubliny jako částice |
| `AmbientLifeRenderer.cs` | 274 | **W** + **FX** | kouř z komínů (částice), ptáci (pool) |
| `ToastRenderer.cs` | 152 | **UI** | toasty |

**`Rendering/Effects/`:**

| Soubor | Řádků | Cíl | Podoba v Unity |
|---|---:|---|---|
| `AgentSystem.cs` | 964 | **L** + **W** | mozek chodců (cíle, silnice, denní rytmus, dav) → L; pohledy → `AmbientLifeSync` |
| `FaunaSystem.cs` | 692 | **L** + **W** | stáda, plachost → L; pohledy |
| `TrafficSystem.cs`, `AirTrafficSystem.cs` | 416, 226 | **L** + **W** | |
| `DayRhythm.cs`, `FootfallMap.cs`, `MarketEvent.cs` | 106, 146, 120 | **L** | beze změny |
| `ParticleSystem.cs` | 103 | **✗** | Unity `ParticleSystem` |
| `AmbientMotes.cs` | 200 | **FX** | částice období |
| `FireworksRenderer.cs` | 227 | **FX** | částice + krátká světla |
| `LaserRenderer.cs` | 105 | **FX** | `LineRenderer` + částice |
| `CityPulseRenderer.cs` | 299 | **FX** | jiskry výroby, naskakující stavby |
| `SpectacleRenderer.cs` | 234 | **W** + **FX** | starty raket, spektákly |
| `FloatingTextRenderer.cs` | 98 | **W** | „+2" jako TMP z poolu |
| `CelebrationRenderer.cs` | 103 | **UI** | oslava milníku |

**`Rendering/Sprites/` — A** (algoritmy beze změny): `PixelCanvas` 299,
`SpriteLibrary` 4 280 (→ `SpriteCatalog` + atlas; PNG z modů přes
`ImageConversion.LoadImage`), `LookPainter` 958, `FaunaSprites` 1 304,
`FieldSprite` 129, `GamePalette` 124.

### 2.7 Obrazovky (`Screens/`)

**L — čistá logika:** `BuildingSummary` 301, `ChallengeRewardNames` 56,
`CostFormat` 21, `DurationFormat` 29, `EventChoiceSummary` 108, `GameSpeed` 54,
`GovernorPlanText` 35, `GovernorStatusText` 66, `HudLayout` 101,
`IntroFlight` 62, `MapTools` 1 000, `OnboardingGuide` 341,
`PlacementMessage` 65, `RoadPath` 81, `RollingNumbers` 82, `SearchIndex` 132,
`TechGraphLayout` 380, `TemplateSummary` 101, `TipLine` 119, `UiPalette` 89
(barvy → L, téma → USS), `WorldInfo` 7, `WorldLauncher` 60, `WorldTravel` 65.

**UI — kostra:**

| Soubor | Řádků | Podoba v Unity |
|---|---:|---|
| `IScreen.cs`, `ScreenManager.cs` | 31, 401 | `IScreen` nad UXML + `ScreenStack`; sdílené závislosti v `GameServices` |
| `UiFactory.cs`, `PanelBrush.cs` | 397, 117 | USS třídy a téma (`.tss`), šablony UXML |
| `RichTooltip.cs`, `HoverTooltip.cs` | 64, 128 | `TooltipManipulator`, tooltip dlaždice |
| `ProgressBar.cs`, `CycleSelector.cs`, `ScrollMemory.cs` | 55, 54, 53 | vlastní elementy / pomocníci |
| `PurchaseBatch.cs` | 65 | logika → L, element → UI |
| `LineChart.cs`, `RadialMenu.cs` | 152, 173 | `Painter2D` elementy, geometrie → L |
| `MightBanner.cs`, `MomentBanner.cs` | 149, 105 | UXML bannery s animací (USS transitions) |
| `ObjectiveTracker.cs` | 320 | UXML panel cílů |
| `MenuBackground.cs` | 239 | scéna `Menu`: malá simulace + `WorldPresenter` |

**UI — obrazovky** (UXML + USS + controller; v závorce co se kreslí
jinak než widgety):

Achievements 143, Archive 96, Ascension 689, BuildingInfo 565 (náhled budovy
= `Image` se spritem), Carillon 145, Chains 361, ChroniclePage 157,
Chronicle 178, City 385, Controls 272 (přemapování Input System),
DailyReward 106, Debug 731, DemoFinale 157, Doctrines 229, Election 162,
Ending 420 (průlet kamerou ve světě), Event 148, Expedition 163, Figures 165,
Frontier 227, GrandWork 140, HowToPlay 124, Leaderboard 195, Legacy 373,
Loading 250, MainMenu 325, ModEditor 561, ModManager 326, Museum 158,
NewGamePlus 138, NewGame 136, OfflineSummary 123, OnlineStatus 151, Pause 144,
Policies 614, Prayer 220, Quests 553, RunSummary 174, Scenarios 246,
Settings 319, SettlementPlan 187, Settlements 357, SpriteEditor 293
(kreslení do `Texture2D`), Stats 268 (grafy), Tech 753 (graf technologií),
Templates 263, TimelapseList 187, Timelapse 333 (`HistoryPlayback` ve světě),
VideoRender 106.

**Scéna `Galaxy`** (UI + svět): Galaxy 655 (hvězdné pole s paralaxou,
planety v Shader Graph, karty světů, trasy), Landing 180 (náhled míst
přistání), Warp 124 (přechod), Orbit 290 (planeta).

**`GameplayScreen.cs` (5 908 řádků) → rozdělení:**

| Nová třída | Assembly | Co převezme |
|---|---|---|
| `GameplayScreen` | UI | kompozice, životní cyklus |
| `HudController` | UI | pruh surovin, souhrn, odznaky, přepínač světů, stavové řádky (období, jev, obrana, nástroje, znečištění, štěstí) |
| `BuildMenuController` | UI | kategorie, tlačítka budov, vyhledávání, dostupnost, ceny |
| `ToolMenuController` | UI | nástroje, sázení, terraformace, šablony, hromadná stavba |
| `OverlayController` | World | hrdla, proud a sítě, podmoří, legendy a počty |
| `WorldInteraction` | App | myš/gamepad → `MapTools` → simulace; sklizeň, laser, modlitby, duchové nástrojů |
| `NotificationPresenter` | UI | toasty, momenty, události, denní odměna, achievementy, kronika, muzeum |
| `JuiceController` | World | částice, „+2", ohňostroj, třes, zvuky akcí |
| `PhotoModeController` | Tools | F11 (fotorežim, tilt-shift), F12 (sdílecí karta), záznam kamery |

> **Skutečnost po F3 (6. 10. 2026):** kompozici a smyčku převzal `GameScene`
> (App). Texty a pravidla HUD jsou v logice (`CivDle.Logic.Ui.Hud`), takže
> controllery jsou tenké: `HudController` s pohledy (`BuildMenuView` místo
> `BuildMenuController`, `ToolBarView` místo `ToolMenuController`,
> `ScreenButtonsView`, `ObjectivesView`, `MinimapView`, `LegendsView`…),
> přepínače překryvů `OverlayToggles` (stav světa drží `WorldOverlays`),
> oznámení a profil `GameNotifications` + `ProfileSync`, vstup
> `WorldInteraction`, duchové a průvodce `InteractionSync` (World) nad
> malíři `ToolGhostPainter` a `GuidePainter` (Art). `JuiceController`
> a `PhotoModeController` čekají na F4/F7 (F11 už HUD schová).

---

## 3. Testy

| Dnes | Po převodu |
|---|---|
| `CivDle.Core.Tests` (222 souborů, xUnit) | **beze změny**, `dotnet test` |
| `CivDle.Ui.Tests` (84 souborů, xUnit) | rozdělí se podle cíle (níže); testy logiky a kresby zůstanou v **xUnit** v `tests/CivDle.Art.Tests` (jen záměna typů), testy Unity strany budou NUnit (Unity Test Framework) |

**Přenesou se (logika a kresba zůstávají):**

* **Logic** (EditMode): AgentErrand, AnomalyReach, Atmosphere, BuildingSummary,
  BuildingVariation, CameraTake, CapsuleSpec, CaptureFormat, CaravanRun,
  ChainSearch, ChallengeText, DayRhythm, DetailLevel, EventChoiceSummary,
  FirstFiveMinutes, Footfall, GamePadMap, GovernorPlanText, GovernorStatusText,
  HudLayout, KeyMap (+ převod jmen), LineChart, MapTools, MarketEvent,
  OnboardingGuide, PlacementMessage, PowerLegend, ProsperityLook, RadialMenu,
  Reflection, ResourceFlowFormat, RoadPath, RollingNumbers, SceneLight (2×),
  SearchIndex, SeasonGround, ShowcaseTown, SpatialMix, StartupDiagnosis,
  SubseaOnRealTerrain, TallBuilding, TechGraphLayout, TemplateSummary, TipLine,
  TownPlanner, TrafficSystem, TutorialFocus, UiPalette, Wildlife.
* **Art** (EditMode): AgentSprite, Cliff, CloudNoise, DensityMap, FaunaSprite,
  FieldSprite, FlatSprite, GamePalette, Hillshade, LookPainter, Outline,
  PaletteAffinity, Parchment, RoadLook, SpriteCoverage, TerrainPainter,
  ValleyMist, WindowLight.
* **App** (EditMode): SteamPlatform, WorkshopUpload.

**Napíšou se znovu nad novou podobou** (mechanismus se mění): AgentPool,
AmbientLife, AmbientMotes, CloudSea, ColorGrade, Festival, Fireworks, GalaxyUi,
GodRay, PanelBrush, StallOverlay, TiltShift, WaterShimmer — jako testy
synchronizátorů a pohledů (EditMode) nebo vizuální kontrola (referenční
snímky). `LookPreview` → editorové okno Galerie spritů.

**Nové:** EditMode — `TileSpace`, pooly (nic neuniká, strop drží), každý
synchronizátor (simulace → správné pohledy), `RoadTile` (sousedé), atlas
(okraje, ID → sprite), `ContentPaths`, sestavení každé obrazovky z UXML
bez výjimky, `LocLabel` (každý klíč v UXML existuje v jazycích).
PlayMode — boot → menu → nová hra → 600 tiků → uložit → načíst; smoke všech
nástrojů; strop alokací za snímek; výkon referenčního města.

---

## 4. Ostatní soubory repozitáře

| Co | Co s tím |
|---|---|
| `data/`, `mods/` | beze změny; build je kopíruje vedle exe |
| `publish.cmd`, `publish.sh`, `publish-*.bat` | nahradí `tools/build/build.ps1` + `build-*.cmd` ([05](05-build.md)); staré zůstanou do smazání MonoGame verze |
| `trailer.cmd`, `trailer.sh`, `trailer-*.bat` | přepnout na Unity player (`--trailer` zůstává) |
| `tools/*.py` | beze změny (zpracují výstup `--capsules` a ikonu) |
| `tools/CivDle.Balance` | beze změny (jádro) |
| `src/CivDle/Icon.*` | ikona v Player Settings |
| `src/CivDle/steam_appid.txt` | editor + Development build |
| `README.md`, `CLAUDE.md`, `tech-stack.md` | aktualizovat ve F8 |
| `CivDle.bundle`, `aplikuj-civdle.cmd`, `potential_upgrades.md` (nesledované) | s převodem nesouvisí; bundle je už aplikovaný (stejný HEAD) |
